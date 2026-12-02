using MonoMod.Utils;
using StarLevelSystem.common;
using StarLevelSystem.Data;
using StarLevelSystem.modules.CreatureSetup;
using StarLevelSystem.modules.Exclusion;
using StarLevelSystem.modules.NemesisSystem;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Analytics;
using static StarLevelSystem.common.DataObjects;

namespace StarLevelSystem.modules.LevelSystem {
    internal static class LevelSelection {

        // The highest legal ZDO level for a creature. Levels are stored as stars + 1 (1 star is level 2),
        // so a creature at its configured maximum sits at maxStars + 1.
        // Both the reroll gate in DetermineLevel and the over-level correction in
        // CompositeLazyCache.StartZOwnerCreatureRoutines MUST use this same bound. If they drift, a creature
        // sitting at exactly the maximum re-rolls a fresh random level on every cache build while nothing
        // ever writes the correction back to its ZDO - which turns the per-frame EnemyHud cache check into
        // a permanent invalidate/rebuild loop. Every caller therefore passes the creature's biome too: the active
        // conditional tier for that biome is part of the bound.
        //
        // Bosses are capped by MaxBossLevel wherever they stand. A biome cap or a conditional tier describes that
        // biome's own creatures, the same way a boss curve outranks the biome and conditional curves. Everything
        // else starts at MaxLevel, which BiomeMaxLevelOverride replaces, which the active conditional tier can
        // only raise (see ConditionalScaleSystem.RaiseCap). A creature entry's CreatureMaxLevelOverride beats all of them.
        // asBoss measures a creature against the boss cap before it is one (a Nemesis promotion).
        public static int GetMaxCreatureLevel(Character character, CreatureSpecificSetting creature_settings, BiomeSpecificSetting biome_settings, Heightmap.Biome biome, bool? asBoss = null) {
            bool boss = asBoss ?? (character != null && character.IsBoss());
            int max_level = (boss ? ValConfig.MaxBossLevel.Value : ValConfig.MaxLevel.Value) + 1;
            if (boss == false) {
                if (biome_settings != null && biome_settings.BiomeMaxLevelOverride != 0) { max_level = biome_settings.BiomeMaxLevelOverride + 1; }
                max_level = ConditionalScaleSystem.RaiseCap(biome, creature_settings, max_level);
            }
            if (creature_settings != null && creature_settings.CreatureMaxLevelOverride > -1) { max_level = creature_settings.CreatureMaxLevelOverride + 1; }
            return max_level;
        }

        // Whether this creature's level may be rerolled/corrected when it is loaded above the maximum.
        // Tames have their own gate so lowering the max level cannot strip stars from bred pets.
        // Like the bound above, the reroll gate in DetermineLevel and the over-level correction in
        // CompositeLazyCache.StartZOwnerCreatureRoutines MUST both use this same check: if the
        // correction is gated off while the roll gate is not, an over-level creature re-rolls a fresh
        // level on every cache build while nothing ever writes the correction back to its ZDO.
        // A spawn-managed creature's level belongs to the mod that spawned it (a bounty's level is part of the
        // bounty), so it is never rerolled or clamped - through this same shared gate, so both sites agree.
        public static bool OverLevelRerollEnabled(Character character) {
            if (CreatureExclusion.Has(character, Excluded.Level)) { return false; }
            if (CompositeLazyCache.IsSpawnManaged(character)) { return false; }
            if (KeepVanillaLevelForPlayerSummon(character)) { return false; }
            if (character != null && character.m_nview != null && character.IsTamed()) {
                return ValConfig.OverLevelTamesGetRerolledOnLoad.Value;
            }
            return ValConfig.OverLevelCreaturesGetRerolledOnLoad.Value;
        }

        // Tames with no stored level stay at level 1 instead of rolling. Inherited levels never reach the roll
        // (they arrive as a level override or an already-written s_level), and over-level rerolls stay under
        // OverLevelTamesGetRerolledOnLoad.
        public static bool SkipRandomLevelForTame(Character character) {
            return ValConfig.TamesSkipRandomLevelRoll.Value && character != null && character.m_nview != null && character.IsTamed();
        }

        // Summons keep the level the game or their mod gave them: the roll, the over-level reroll and the ability-spawn
        // takeover all skip them, and one that arrives with no level stays at level 1. Matched on faction, not IsTamed:
        // the nature staff roots have no Tameable, only Dead Raiser skeletons do.
        public static bool KeepVanillaLevelForPlayerSummon(Character character) {
            return ValConfig.PlayerSummonsKeepVanillaLevel.Value && character != null && character.IsPlayer() == false && character.m_faction == Character.Faction.Players;
        }

        public static int DetermineLevel(Character character, ZDO cZDO, CreatureSpecificSetting creature_settings, BiomeSpecificSetting biome_settings, Heightmap.Biome biome, int leveloverride = 0, bool allowRoll = true) {
            if (character == null || cZDO == null) {
                Logger.LogWarning($"Creature null or nview null, cannot set level.");
                return 1;
            }
            // Never 0, so a non-owner does not wait for an owner's roll that never comes.
            if ((CreatureExclusion.Get(character, cZDO) & Excluded.Level) != 0) { return Mathf.Max(1, character.GetLevel()); }
            int clevel = cZDO.GetInt(ZDOVars.s_level, 0);
            if (leveloverride > 0) {
                Logger.LogDebug($"Level override provided, setting level to {leveloverride}");
                return leveloverride;
            }

            // Already includes the +1 star offset, so this is directly comparable to the stored ZDO level.
            int max_level = GetMaxCreatureLevel(character, creature_settings, biome_settings, biome);
            if (clevel <= 0 || (OverLevelRerollEnabled(character) && clevel > max_level)) {
                // Strict ZDO-owner authority: only the roller (the ZDO owner) ever rolls a level.
                // A non-owner must never invent a value - it reads the synced ZDO and waits. Returning
                // the synced level, or 0 when it hasn't replicated yet, signals "not ready" to the caller.
                if (allowRoll == false) {
                    return clevel <= 0 ? 0 : clevel;
                }
                // Returned level 1 is persisted to s_level by StartZOwnerCreatureRoutines, so this only happens once.
                if (clevel <= 0 && (SkipRandomLevelForTame(character) || KeepVanillaLevelForPlayerSummon(character))) { return 1; }
                SortedDictionary<int, float> conditional_levelup = ConditionalScaleSystem.GetConditionalLevelupChance(biome);

                // Stars + 1, like the bound above, and resolved the same way: the biome floor and the active conditional
                // tier's floor describe the biome's own creatures, so bosses skip both as they skip the matching caps.
                int min_level = 1;
                if (character.IsBoss() == false) {
                    if (biome_settings != null && biome_settings.BiomeMinLevelOverride > 0) { min_level = biome_settings.BiomeMinLevelOverride + 1; }
                    if (ConditionalScaleSystem.TryGetConditionalLevelRange(biome, creature_settings, out int conditionalMin, out _)) { min_level = conditionalMin; }
                }
                if (creature_settings != null && creature_settings.CreatureMinLevelOverride > -1) { min_level = creature_settings.CreatureMinLevelOverride + 1; }
                // A floor above the cap would write a level the over-level correction then takes back on every load.
                min_level = Math.Min(min_level, max_level);

                float levelup_roll = UnityEngine.Random.Range(0f, 100f);
                float distance_level_modifier = 1;
                SortedDictionary<int, float> distance_levelup_bonuses = DetermineDistanceBonus(character.transform.position);
                SortedDictionary<int, float> levelup_chances = DetermineLevelupChance(creature_settings, biome_settings, conditional_levelup, ConditionalScaleSystem.GetConditionalNightMultiplier(biome), character.IsBoss(), out float generatorNightMultiplier);
                int bossIncreases = ConditionalScaleSystem.GetIncreases(biome, creature_settings, character.IsBoss());
                levelup_chances = ConditionalScaleSystem.ApplyIncreases(levelup_chances, ConditionalScaleSystem.Bonus, bossIncreases, max_level);

                if (biome_settings != null) {
                    distance_level_modifier = biome_settings.DistanceScaleModifier;
                }
                if (creature_settings != null && creature_settings.DistanceScaleModifier != 1f) {
                    distance_level_modifier = creature_settings.DistanceScaleModifier;
                }

                // Apply Night level scalers, only while it is night. The All biome's default 1.5 is merged into every
                // biome, so without the check it raised level odds everywhere, all day.
                float nightScaleBonus = 1f;
                if (EnvMan.IsNight()) {
                    if (biome_settings != null && biome_settings.NightSettings != null && biome_settings.NightSettings.NightLevelUpChanceScaler != 1) {
                        nightScaleBonus = biome_settings.NightSettings.NightLevelUpChanceScaler;
                    }
                    if (creature_settings != null && creature_settings.NightSettings != null && creature_settings.NightSettings.NightLevelUpChanceScaler != 1) {
                        nightScaleBonus = creature_settings.NightSettings.NightLevelUpChanceScaler;
                    }
                }
                // The NightMultiplier of the generators that built the chosen table, applied only while it is night.
                nightScaleBonus *= LevelGeneratorResolver.NightFactor(generatorNightMultiplier);

                float zoneScaleBonus = 1f;
                if (ValConfig.EnableZoneScalingBonus.Value) {
                    ZoneData zone = ZoneScaleSystemData.GetZoneForPosition(character.transform.position);
                    if (zone != null) {
                        zoneScaleBonus = zone.GetLevelBonus();
                    }
                }

                float regionScaleBonus = RegionScaleSystemData.LevelBonusAt(character.transform.position);
                float conditionalBonus = ConditionalScaleSystem.ChanceMultiplier(ConditionalScaleSystem.Bonus, bossIncreases);

                int level = LevelSelection.DetermineLevelRollResult(levelup_roll, max_level, levelup_chances, distance_levelup_bonuses, distance_level_modifier, nightScaleBonus, zoneScaleBonus, regionScaleBonus, conditionalBonus);
                if (min_level > 0 && level < min_level) { level = min_level; }
                if (ValConfig.EnableNemesisSystem.Value) {
                    level = NemesisActions.LevelSystemDetermineNemesisInfluence(character, min_level, max_level, level);
                }
                return level;
            }
            return clevel;
        }

        // For non-character levelups
        public static int DetermineLevel(GameObject creature, string creature_name, DataObjects.CreatureSpecificSetting creature_settings, BiomeSpecificSetting biome_settings, int maxLevel) {
            if (creature == null) {
                Logger.LogWarning($"Creature is null, cannot determine level, set 1.");
                return 1;
            }

            float levelup_roll = UnityEngine.Random.Range(0f, 100f);
            maxLevel += 1;
            Vector3 p = creature.transform.position;
            float distance_from_center = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(DistanceScaleSystem.center.x, DistanceScaleSystem.center.z));
            SortedDictionary<int, float> distance_levelup_bonuses = new SortedDictionary<int, float>() { };
            SortedDictionary<int, float> levelup_chances = LevelSystemData.SLE_Level_Settings.DefaultCreatureLevelUpChance;
            if (levelup_chances == null) { levelup_chances = LevelSystemData.DefaultConfiguration.DefaultCreatureLevelUpChance; }

            if (ValConfig.EnableDistanceLevelScalingBonus.Value && LevelSystemData.SLE_Level_Settings.DistanceLevelBonus != null) {
                distance_levelup_bonuses = DistanceScaleSystem.SelectDistanceFromCenterLevelBonus(distance_from_center);
            }

            float distance_level_modifier = 1;
            if (biome_settings != null) { distance_level_modifier = biome_settings.DistanceScaleModifier; }
            if (creature_settings != null && creature_settings.DistanceScaleModifier != 1) { distance_level_modifier = creature_settings.DistanceScaleModifier; }
            if (LevelSystemData.SLE_Level_Settings.CreatureConfiguration != null && LevelSystemData.SLE_Level_Settings.CreatureConfiguration.ContainsKey(creature_name)) {
                if (creature_settings.CustomCreatureLevelUpChance != null) {
                    if (creature_settings.CreatureMaxLevelOverride > -1) { maxLevel = creature_settings.CreatureMaxLevelOverride; }
                    if (creature_settings.CustomCreatureLevelUpChance != null) { levelup_chances = creature_settings.CustomCreatureLevelUpChance; }
                    return DetermineLevelRollResult(levelup_roll, maxLevel, levelup_chances, distance_levelup_bonuses, distance_level_modifier);
                }
            }

            if (biome_settings != null) {
                if (biome_settings.BiomeMaxLevelOverride > 0) { maxLevel = biome_settings.BiomeMaxLevelOverride; }
                if (biome_settings.CustomCreatureLevelUpChance != null) { levelup_chances = biome_settings.CustomCreatureLevelUpChance; }
                return DetermineLevelRollResult(levelup_roll, maxLevel, levelup_chances, distance_levelup_bonuses, distance_level_modifier);
            }
            return DetermineLevelRollResult(levelup_roll, maxLevel, levelup_chances, distance_levelup_bonuses, distance_level_modifier);
        }

        public static SortedDictionary<int, float> DetermineLevelupChance(CreatureSpecificSetting creature_settings = null, BiomeSpecificSetting biome_settings = null, SortedDictionary<int, float> customLevelup = null) {
            return DetermineLevelupChance(creature_settings, biome_settings, customLevelup, 1f, false, out _);
        }

        // As above, also returning the generator NightMultiplier that belongs to whichever table won, so it follows the
        // same precedence. customNightMultiplier is the multiplier of customLevelup.
        public static SortedDictionary<int, float> DetermineLevelupChance(CreatureSpecificSetting creature_settings, BiomeSpecificSetting biome_settings, SortedDictionary<int, float> customLevelup, float customNightMultiplier, bool isBoss, out float generatorNightMultiplier) {
            SortedDictionary<int, float> levelup_chances = LevelSystemData.SLE_Level_Settings.DefaultCreatureLevelUpChance;
            generatorNightMultiplier = LevelSystemData.SLE_Level_Settings.DefaultGeneratorNightMultiplier;
            if (levelup_chances == null) {
                levelup_chances = LevelSystemData.DefaultConfiguration.DefaultCreatureLevelUpChance;
                generatorNightMultiplier = 1f;
            }
            if (biome_settings != null && biome_settings.CustomCreatureLevelUpChance != null) {
                levelup_chances = biome_settings.CustomCreatureLevelUpChance;
                generatorNightMultiplier = biome_settings.GeneratorNightMultiplier;
            }
            // The active conditional tier replaces the biome's curve, so it is applied after it. Biome curves include
            // the 'All' biome's, which is merged into every biome, so the other order let one curve on 'All' switch
            // the whole conditional system off.
            if (customLevelup != null) {
                levelup_chances = customLevelup;
                generatorNightMultiplier = customNightMultiplier;
            }
            // A boss curve is a statement about bosses wherever they stand, so it outranks the biome (and conditional)
            // table of whatever biome the boss happens to be in. A creature-specific entry still wins: it names this
            // boss outright.
            SortedDictionary<int, float> bossChances = LevelSystemData.SLE_Level_Settings?.BossCreatureLevelUpChance;
            if (isBoss && bossChances != null && bossChances.Count > 0) {
                levelup_chances = bossChances;
                generatorNightMultiplier = LevelSystemData.SLE_Level_Settings.BossGeneratorNightMultiplier;
            }
            if (creature_settings != null && creature_settings.CustomCreatureLevelUpChance != null) {
                levelup_chances = creature_settings.CustomCreatureLevelUpChance;
                generatorNightMultiplier = creature_settings.GeneratorNightMultiplier;
            }
            return levelup_chances;
        }

        public static SortedDictionary<int, float> DetermineDistanceBonus(Vector3 pos) {
            SortedDictionary<int, float> distance_levelup_bonuses = new SortedDictionary<int, float>() { };
            if (ValConfig.EnableDistanceLevelScalingBonus.Value == false || LevelSystemData.SLE_Level_Settings.EnableDistanceLevelBonus == false) {
                return distance_levelup_bonuses;
            }

            float distance_from_center = Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(DistanceScaleSystem.center.x, DistanceScaleSystem.center.z));
            if (LevelSystemData.SLE_Level_Settings.DistanceLevelBonus != null) {
                distance_levelup_bonuses = DistanceScaleSystem.SelectDistanceFromCenterLevelBonus(distance_from_center);
            }
            return distance_levelup_bonuses;
        }

        public static void SetAndUpdateCharacterLevel(Character character, int level) {
            if (character == null) { return; }
            character.m_level = level;
            // s_level and the max health SetupMaxHealth writes are ZDO values, which only the owner writes. The API
            // replays a non-owner's call on the owner (APIOwnerRelay), so here a non-owner only updates its own view.
            if (character.m_nview == null || character.m_nview.GetZDO() == null || character.m_nview.IsOwner() == false) { return; }
            character.SetupMaxHealth();
            character.m_nview.GetZDO().Set(ZDOVars.s_level, level);
        }

        // Consider decision tree for levelups to reduce iterations
        // The levelup chances with a distance ring's bonus added, which is the table DetermineLevelRollResult walks. Also
        // what the quick configure panel previews a ring with, so the two cannot drift apart.
        public static SortedDictionary<int, float> ApplyLevelupBonus(SortedDictionary<int, float> creature_levelup_chance, SortedDictionary<int, float> levelup_bonus, float distance_influence) {
            SortedDictionary<int, float> LevelUpWithBonus = new SortedDictionary<int, float>() { };
            LevelUpWithBonus.AddRange<int, float>(creature_levelup_chance);
            if (levelup_bonus != null) {
                // A bonus below the table's lowest level is not added as a new level: it would be the first key walked,
                // so a generator starting at MinLevel 3 could roll level 1 near a distance ring. Bonuses still raise the
                // table's own levels and can still extend it upward.
                int lowestLevel = LevelUpWithBonus.Count > 0 ? LevelUpWithBonus.Keys.First() : int.MinValue;
                foreach (KeyValuePair<int, float> kvp in levelup_bonus) {
                    if (LevelUpWithBonus.ContainsKey(kvp.Key)) {
                        LevelUpWithBonus[kvp.Key] += (kvp.Value * distance_influence);
                    } else if (kvp.Key > lowestLevel) {
                        LevelUpWithBonus[kvp.Key] = (kvp.Value * distance_influence);
                    }
                }
            }
            return LevelUpWithBonus;
        }

        public static int DetermineLevelRollResult(float roll, int maxLevel, SortedDictionary<int, float> creature_levelup_chance, SortedDictionary<int, float> levelup_bonus, float distance_influence, float nightBonus = 1f, float zoneBonus = 1f, float regionBonus = 1f, float conditionalBonus = 1f) {
            int selected_level = 0;
            SortedDictionary<int, float> LevelUpWithBonus = ApplyLevelupBonus(creature_levelup_chance, levelup_bonus, distance_influence);
            // The world's Combat modifier raises the odds of every level the way vanilla raises its spawners' chance.
            float worldRate = WorldRates.LevelUpRate;

            int index = 0;
            foreach (KeyValuePair<int, float> kvp in LevelUpWithBonus) {
                float levelup_req = kvp.Value * nightBonus * zoneBonus * regionBonus * conditionalBonus * worldRate;
                index++;
                if (roll >= levelup_req || kvp.Key >= maxLevel || index == LevelUpWithBonus.Count) {
                    // Stopping at the cap is not enough: a table that starts above it (or skips past it) would hand
                    // back a level the caller forbade. A maxLevel of 0 or less means no cap was given.
                    selected_level = maxLevel > 0 ? Math.Min(kvp.Key, maxLevel) : kvp.Key;
                    if (ValConfig.EnableDebugOutputLevelRolls.Value) {
                        float bonus = 0;
                        if (levelup_bonus != null && levelup_bonus.ContainsKey(kvp.Key)) { bonus = levelup_bonus[kvp.Key]; }
                        float baseval = 0;
                        if (creature_levelup_chance.ContainsKey(kvp.Key)) { baseval = creature_levelup_chance[kvp.Key]; }
                        Logger.LogDebug($"Level Roll: {roll} >= {levelup_req} = [ {baseval}(base) + {bonus}(distanceBonus) * {distance_influence}(DistanceInfluence)] * {nightBonus}(Night) * {zoneBonus}(Zone) * {regionBonus}(Region) * {conditionalBonus}(Conditional) * {worldRate}(WorldLevelUpRate) | max-level used: {maxLevel} Selected Level: {selected_level}");
                    }
                    break;
                }
            }
            return selected_level;
        }

        // The chance (0-1) of each level DetermineLevelRollResult picks from this table when no distance bonus applies.
        // Mirrors its walk: a level is picked by any roll at or above its threshold that no lower level already took, and
        // the cap level (or the last level) takes every roll that is left. Keys are levels, so stars + 1. Includes the
        // world's level-up rate, as the roll does. chanceMultiplier stands for every multiplier the roll takes on top: zones,
        // regions and boss kills.
        public static SortedDictionary<int, float> ComputeLevelDistribution(SortedDictionary<int, float> table, int maxLevel, float nightBonus = 1f, float chanceMultiplier = 1f) {
            SortedDictionary<int, float> distribution = new SortedDictionary<int, float>();
            if (table == null || table.Count == 0) { return distribution; }

            float worldRate = WorldRates.LevelUpRate;
            float unclaimed = 100f;   // rolls below every threshold walked so far
            int index = 0;
            foreach (KeyValuePair<int, float> kvp in table) {
                index++;
                if (kvp.Key >= maxLevel || index == table.Count) {
                    // Clamped the same way the roller clamps its result.
                    distribution[maxLevel > 0 ? Math.Min(kvp.Key, maxLevel) : kvp.Key] = unclaimed / 100f;
                    break;
                }
                float threshold = Mathf.Clamp(kvp.Value * nightBonus * chanceMultiplier * worldRate, 0f, 100f);
                distribution[kvp.Key] = Mathf.Max(0f, unclaimed - threshold) / 100f;
                unclaimed = Mathf.Min(unclaimed, threshold);
            }
            return distribution;
        }

        public static int DeterministicDetermineRockLevel(Vector3 pos) {
            if (ValConfig.EnableRockLevels.Value == false) { return 1; }
            float distance_from_center = Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(DistanceScaleSystem.center.x, DistanceScaleSystem.center.z));
            return LevelForDistance(distance_from_center, ValConfig.RockMaxLevel.Value);
        }

        public static int DetermineisticDetermineObjectLevel(Vector3 pos) {
            float distance_from_center = Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(DistanceScaleSystem.center.x, DistanceScaleSystem.center.z));
            return LevelForDistance(distance_from_center, ValConfig.DestructibleMaxLevel.Value);
        }

        // Objects reach their maximum level at the edge of the land. In a world resized by another mod the distance can run
        // well past that edge, so it also holds to the maximum there. A vanilla-sized world keeps what it has always done.
        private static int LevelForDistance(float distance, int maxLevel) {
            int level = Mathf.RoundToInt(distance / (WorldSize.Radius / maxLevel));
            if (level < 1) { level = 1; }
            return WorldSize.IsResized && level > maxLevel ? maxLevel : level;
        }

        internal static void SetCharacterLevelControl(Character chara, int fallbackLevel) {
            if (chara == null) { return; }
            // The spawner delegates pass vanilla's own roll, which vanilla applies only above 1. The 1 that SpawnSystem's
            // post-Instantiate delegate passes is no vanilla call, and that rule leaves it out.
            if (CreatureExclusion.Has(chara, Excluded.Level)) {
                if (fallbackLevel > 1) { chara.SetLevel(fallbackLevel); }
                return;
            }
            if (ValConfig.ControlSpawnerLevels.Value) {
                CreatureSetupControl.CreatureSpawnerSetup(chara, delay: 1f);
                return;
            }
            // Fallback
            Logger.LogDebug($"Setting creature level from fallback provided {fallbackLevel}");
            chara.m_nview.GetZDO().Set(ZDOVars.s_level, fallbackLevel);
        }

        // Each biome's settings merged over the 'All' biome's, built once per loaded settings object. Setting up one
        // creature resolves its biome settings two or three times, and every merge built a fresh copy of the levelup
        // table, three dictionaries and two lists. Shared like the unmerged settings this hands out when only one of
        // the two exists, so callers must not write to the result, and none do.
        private static readonly Dictionary<Heightmap.Biome, BiomeSpecificSetting> MergedBiomeSettings = new Dictionary<Heightmap.Biome, BiomeSpecificSetting>();
        private static CreatureLevelSettings mergedBiomeSettingsSource;

        // ApplyLevelupGenerators fills in the biome tables after the new settings object is assigned, so this runs
        // once they are complete rather than relying on the object changing.
        internal static void ClearMergedBiomeSettings() {
            MergedBiomeSettings.Clear();
            mergedBiomeSettingsSource = null;
        }

        public static void SelectCreatureBiomeSettings(GameObject creature, out string creature_name, out DataObjects.CreatureSpecificSetting creature_settings, out BiomeSpecificSetting biome_settings, out Heightmap.Biome creature_biome) {
            Vector3 p = creature.transform.position;
            creature_name = Utils.GetPrefabName(creature.gameObject);
            Heightmap.Biome biome = ValConfig.DomeBiomeSetsCreatureLevels.Value ? BiomeLookup.AtPosition(p) : BiomeLookup.World(p);
            creature_biome = biome;
            biome_settings = BiomeSettingsFor(biome);
            creature_settings = null;
            CreatureLevelSettings settings = LevelSystemData.SLE_Level_Settings;
            if (settings?.CreatureConfiguration != null && settings.CreatureConfiguration.TryGetValue(creature_name, out var creatureConfig)) {
                creature_settings = creatureConfig;
            }
        }

        // The biome's settings merged over the 'All' biome's, or whichever of the two exists. Null with neither.
        internal static BiomeSpecificSetting BiomeSettingsFor(Heightmap.Biome biome) {
            CreatureLevelSettings settings = LevelSystemData.SLE_Level_Settings;
            if (settings?.BiomeConfiguration == null) { return null; }
            bool hasAll = settings.BiomeConfiguration.TryGetValue(Heightmap.Biome.All, out var allBiomeConfig);
            if (BiomeRegistry.TryGetEntry(settings.BiomeConfiguration, biome, out var biomeConfig) == false) {
                return hasAll ? allBiomeConfig : null;
            }
            if (hasAll == false) { return biomeConfig; }
            if (ReferenceEquals(mergedBiomeSettingsSource, settings) == false) {
                MergedBiomeSettings.Clear();
                mergedBiomeSettingsSource = settings;
            }
            if (MergedBiomeSettings.TryGetValue(biome, out BiomeSpecificSetting merged) == false) {
                merged = SLSExtensions.MergeBiomeConfigs(biomeConfig, allBiomeConfig);
                MergedBiomeSettings[biome] = merged;
            }
            return merged;
        }

    }
}
