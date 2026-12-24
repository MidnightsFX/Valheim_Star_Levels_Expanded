using BepInEx.Configuration;
using StarLevelSystem.common;
using StarLevelSystem.Data;
using StarLevelSystem.modules.LevelSystem;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using static CharacterDrop;
using static StarLevelSystem.common.DataObjects;

namespace StarLevelSystem.modules.Loot {
    internal static class LootStyles {

        public static LootFactorType SelectedLootFactor = LootFactorType.PerLevel;

        // Hard ceiling on any computed loot multiplier/amount; keeps Pow results out of float
        // Infinity and the downstream int multiplies out of overflow at very high max levels.
        internal const float MaxLootScaleResult = 1_000_000f;

        internal static readonly AcceptableValueList<string> AllowedLootFactors = new AcceptableValueList<string>(new string[] {
            LootFactorType.PerLevel.ToString(),
            LootFactorType.Exponential.ToString(),
            LootFactorType.ChancePerLevel.ToString()
        });

        // Initial parse only - called once after the config binds.
        internal static void ParseLootFactor() {
            SelectedLootFactor = (LootFactorType)Enum.Parse(typeof(LootFactorType), ValConfig.LootDropCalculationType.Value);
        }

        // Live re-parse (SettingChanged / RPC / file-watch).
        internal static void LootFactorChanged(object s, EventArgs e) {
            ParseLootFactor();
        }

        internal static List<LootEntry> ModifyTreeDropsOrDefault(TreeBase treeInstance) {
            int level = CompositeLazyCache.GetOrAddCachedTreeEntry(treeInstance.m_nview);
            SelectObjectDistanceBonus(treeInstance.transform, out DistanceLootModifier distance_bonus);
            List<LootEntry> drops = ModifyObjectDropsOrDefault(treeInstance.m_dropWhenDestroyed, Utils.GetPrefabName(treeInstance.gameObject), level, distance_bonus, DropType.Tree);
            return drops;
        }

        internal static List<LootEntry> ModifyTreeDropsOrDefault(TreeLog treeInstance) {
            int level = TreeLevels.LogLevel(treeInstance.m_nview);
            SelectObjectDistanceBonus(treeInstance.transform, out DistanceLootModifier distance_bonus);
            List<LootEntry> drops = ModifyObjectDropsOrDefault(treeInstance.m_dropWhenDestroyed, Utils.GetPrefabName(treeInstance.gameObject), level, distance_bonus, DropType.Tree);
            return drops;
        }

        // Swaps each drop for what the destroying hit turns it into, as vanilla TreeLog.Destroy does through
        // Game.CheckDropConversion: a log burned down by cinder fire drops coal instead of wood.
        internal static void ApplyDropConversion(List<LootEntry> drops, HitData hitData, DropType type) {
            if (hitData == null || Game.instance == null) { return; }
            foreach (LootEntry drop in drops) {
                if (drop.Prefab == null) { continue; }
                ItemDrop itemDrop = drop.Prefab.GetComponent<ItemDrop>();
                if (itemDrop == null) { continue; }
                int multiplier = 1;
                GameObject converted = Game.instance.CheckDropConversion(hitData, itemDrop, drop.Prefab, ref multiplier);
                if (converted == drop.Prefab) { continue; }
                drop.Prefab = converted;
                drop.Amount *= multiplier;
                // The stack limit follows the new item.
                drop.MaxAmountPerDrop = LootPerformanceChanges.CheckItemStackingConfig(converted.GetComponent<ItemDrop>(), type);
            }
        }

        internal static List<LootEntry> ModifyRockDropsOrDefault(Transform tform, DropTable droptable, string name, int level) {
            SelectObjectDistanceBonus(tform, out DistanceLootModifier distance_bonus);
            List<LootEntry> drops = ModifyObjectDropsOrDefault(droptable, name, level, distance_bonus, DropType.Rock);
            return drops;
        }

        // Loot from what a creature left behind, such as the Gammeltroll's petrified gold vein (see CreatureRemains). The
        // remains are the creature's loot, so their ore grows with its stars rather than with the rock level.
        internal static List<LootEntry> ModifyRemainsDropsOrDefault(Transform tform, DropTable droptable, string name, int creatureLevel) {
            // A custom table for the remains takes over, scaled at the creature's level like any other object's.
            if (LootSystemData.SLS_Drop_Settings != null && LootSystemData.SLS_Drop_Settings.NonCharacterSpecificLoot != null && LootSystemData.SLS_Drop_Settings.NonCharacterSpecificLoot.ContainsKey(name)) {
                return ModifyRockDropsOrDefault(tform, droptable, name, creatureLevel);
            }
            if (droptable == null) { return new List<LootEntry>(); }
            List<LootEntry> drops = OptimizeToDropStacks(droptable.GetDropList(), DropType.Rock);
            int stars = creatureLevel - 1;
            float scale = 1f + stars * ValConfig.PerLevelRemainsLootScale.Value;
            if (stars <= 0 || scale <= 1f) { return drops; }

            bool logloot = ValConfig.EnableDebugLootDetails.Value;
            StringBuilder sb = logloot ? new StringBuilder() : null;
            foreach (LootEntry drop in drops) {
                string dropName = Utils.GetPrefabName(drop.Prefab);
                if (CreatureRemains.UnscaledDrops.Contains(dropName)) { continue; }
                int before = drop.Amount;
                drop.Amount = RandomRound(Mathf.Clamp(drop.Amount * scale, 0f, MaxLootScaleResult));
                // Stars can multiply the ore many times over, so it always drops in full stacks. Unstacked, a collapsing
                // vein starts one drop per area, and each drop spawns its first LootDropsPerTick pieces in the same frame.
                drop.MaxAmountPerDrop = LootPerformanceChanges.CheckItemStackingConfig(drop.Prefab.GetComponent<ItemDrop>(), DropType.None);
                if (logloot) { sb.AppendLine($"  {dropName}: {before} * {scale} (1 + stars:{stars} * PerLevelRemainsLootScale:{ValConfig.PerLevelRemainsLootScale.Value}) = {drop.Amount}"); }
            }
            if (logloot) { Logger.LogLoot($"Remains drops for {name} (creature level {creatureLevel}):\n{sb}"); }
            return drops;
        }

        internal static List<LootEntry> ModifyPickableDropsOrDefault(Transform tform, string name, int level) {
            SelectObjectDistanceBonus(tform, out DistanceLootModifier distance_bonus);
            List<LootEntry> drops = ModifyObjectDropsOrDefault(null, name, level, distance_bonus, DropType.Destructible, tform, honorOnePerPlayer: true, isPickable: true);
            return drops;
        }


        internal static List<LootEntry> ModifyObjectDropsOrDefault(DropTable defaultDrops, string lookupkey, int level, DistanceLootModifier distance_bonus, DropType type = DropType.Tree, Transform tform = null, bool honorOnePerPlayer = false, bool isPickable = false) {
            List<LootEntry> dropList = new List<LootEntry>();
            // Accumulate per-drop detail and emit one consolidated summary at the end (mirrors ModifyCharacterDrops).
            // Gate the string building on the flag directly so it costs nothing when loot debugging is disabled.
            bool logloot = ValConfig.EnableDebugLootDetails.Value;
            StringBuilder sb = new StringBuilder();
            if (LootSystemData.SLS_Drop_Settings != null && LootSystemData.SLS_Drop_Settings.NonCharacterSpecificLoot != null && LootSystemData.SLS_Drop_Settings.NonCharacterSpecificLoot.ContainsKey(lookupkey)) {
                if (logloot) { sb.AppendLine($"Custom loot table for {lookupkey} (level {level}):"); }
                foreach (ExtendedObjectDrop eod in LootSystemData.SLS_Drop_Settings.NonCharacterSpecificLoot[lookupkey]) {

                    // If chance is enabled, calculate all of the chance characteristics
                    if (eod.Drop.Chance < 1) {
                        float luck_roll = UnityEngine.Random.value;
                        float chance = eod.Drop.Chance;
                        // Per-drop chance ramp plus the distance chance bonus, plus (PerLevel and
                        // ChancePerLevel styles) the global per-level chance increase.
                        float chanceScale = eod.ChanceScaleFactor + distance_bonus.ChanceScaleFactorBonus;
                        if (SelectedLootFactor == LootFactorType.PerLevel || SelectedLootFactor == LootFactorType.ChancePerLevel) { chanceScale += ValConfig.PerLevelLootChanceScale.Value; }
                        if (chanceScale > 0f) { chance *= 1 + (chanceScale * level); }
                        // check the chance for this to be rolled
                        if (luck_roll > chance) {
                            if (logloot) { sb.AppendLine($"Drop {eod.Drop.Prefab} failed random drop chance ({luck_roll} > {chance})."); }
                            continue;
                        }
                    }

                    if (eod.DropGo == null) {
                        // Logger.LogDebug($"Drop Prefab not yet cached, updating and caching.");
                        eod.ResolveDropPrefab();
                        if (eod.DropGo == null) {
                            // PrefabLookup has already warned about the name, once per world.
                            if (logloot) { sb.AppendLine($"Skipping {eod.Drop.Prefab}: prefab not found."); }
                            continue;
                        }
                    }

                    // Determine how large the dropped stacks can be (honors the per-type stacking config)
                    int maxPerStack = LootPerformanceChanges.CheckItemStackingConfig(eod.DropGo.GetComponent<ItemDrop>(), type);

                    if (eod.Drop.DontScale == true) {
                        // Does not scale with level: just roll the configured range, optionally multiplied per player.
                        int flat_amount = UnityEngine.Random.Range(eod.Drop.Min, eod.Drop.Max);
                        if (logloot) { sb.AppendLine($"Drop {eod.Drop.Prefab}: does not scale, base {flat_amount} from range [{eod.Drop.Min}..{eod.Drop.Max})."); }
                        if (honorOnePerPlayer && eod.Drop.OnePerPlayer && tform != null) {
                            int playersNearby = Mathf.Max(1, Player.GetPlayersInRangeXZ(tform.position, 500f));
                            if (logloot) { sb.AppendLine($"  onePerPlayer: {flat_amount} * {playersNearby} players = {flat_amount * playersNearby}."); }
                            flat_amount *= playersNearby;
                        }
                        if (logloot) { sb.AppendLine($"=> {eod.Drop.Prefab} final amount {flat_amount}."); }
                        dropList.Add(new LootEntry() { Prefab = eod.DropGo, Amount = flat_amount, MaxAmountPerDrop = maxPerStack });
                        continue;
                    }

                    float scale_multiplier = 1f;
                    int drop_min = eod.Drop.Min;
                    int drop_max = eod.Drop.Max;
                    int drop_base_amount = drop_min;
                    if (drop_min != drop_max) {
                        drop_base_amount = UnityEngine.Random.Range(drop_min, drop_max);
                        if (logloot) { sb.AppendLine($"Rolling base drop {eod.Drop.Prefab} {drop_min}<->{drop_max} result:{drop_base_amount}."); }
                    }

                    // Set scale modifier for the loot drop, based on chance, if enabled
                    if (eod.UseChanceAsMultiplier) {
                        scale_multiplier = (eod.Drop.Chance * level);
                        if (logloot) { sb.AppendLine($"  chance-as-multiplier: chance {eod.Drop.Chance} * level {level} = {scale_multiplier}."); }
                    }

                    // Determine the actual amount of the drop
                    int drop = drop_base_amount;
                    float scale_factor = eod.AmountScaleFactor * scale_multiplier;
                    if (scale_factor <= 0f) { scale_factor = 1f; }
                    if (logloot) { sb.AppendLine($"  scaleFactor {scale_factor} (amountScaleFactor {eod.AmountScaleFactor} * chanceMult {scale_multiplier}); factor {SelectedLootFactor}, level {level}, distanceBonus min {distance_bonus.MinAmountScaleFactorBonus}/max {distance_bonus.MaxAmountScaleFactorBonus}."); }
                    switch (SelectedLootFactor) {
                        case LootFactorType.PerLevel:
                            drop = MultiplyLootPerLevel(drop, level, distance_bonus, scale_factor, logloot ? sb : null);
                            break;
                        case LootFactorType.Exponential:
                            drop = ExponentLootPerLevel(drop, level, distance_bonus, scale_factor, logloot ? sb : null);
                            break;
                        case LootFactorType.ChancePerLevel:
                            // Chance gate + linear amounts: occurrence chance grows in the gate at the
                            // top of the loop; amounts scale exactly like PerLevel.
                            drop = MultiplyLootPerLevel(drop, level, distance_bonus, scale_factor, logloot ? sb : null);
                            break;
                    }

                    // The world's Resources modifier, which vanilla applies to every table SLS does not replace. Before
                    // the cap, as vanilla scales before its own, so the cap stays a hard limit.
                    int beforeWorldRate = drop;
                    drop = WorldRates.ScaleDropAmount(eod.DropGo, drop);
                    if (logloot && drop != beforeWorldRate) { sb.AppendLine($"  world resource rate: {beforeWorldRate} * {WorldRates.ResourceRate} = {drop}."); }

                    // Valheim Plus's pickable yield, which it adds to every pickable SLS does not replace. Taken here
                    // with the world rate, so it skips the same non-scaling drops and stays under the cap.
                    if (isPickable) {
                        int beforeYield = drop;
                        drop = Compatibility.ValheimPlus_PickableYield(eod.DropGo, drop);
                        if (logloot && drop != beforeYield) { sb.AppendLine($"  Valheim Plus pickable yield: {beforeYield} -> {drop}."); }
                    }

                    // Enforce max drop cap
                    if (eod.MaxScaledAmount > 0 && drop > eod.MaxScaledAmount) {
                        if (logloot) { sb.AppendLine($"  capped {drop} -> {eod.MaxScaledAmount} (MaxScaledAmount)."); }
                        drop = eod.MaxScaledAmount;
                    }

                    if (honorOnePerPlayer && eod.Drop.OnePerPlayer && tform != null) {
                        int playersNearby = Mathf.Max(1, Player.GetPlayersInRangeXZ(tform.position, 500f));
                        if (logloot) { sb.AppendLine($"  onePerPlayer: {drop} * {playersNearby} players = {drop * playersNearby}."); }
                        drop *= playersNearby;
                    }

                    if (logloot) { sb.AppendLine($"=> {eod.Drop.Prefab} final amount {drop}."); }
                    dropList.Add(new LootEntry() { Prefab = eod.DropGo, Amount = drop, MaxAmountPerDrop = maxPerStack });
                }

            } else {
                // generate the default loot list for this object
                if (defaultDrops == null) { return dropList; }
                DropTable updatedDropTable = new DropTable();
                switch (type) {
                    case DropType.Tree:
                        if (logloot) { sb.AppendLine($"Default Tree drop table for {lookupkey} (level {level}):"); }
                        updatedDropTable = UpdateDropTableByLevel(defaultDrops, level, ValConfig.PerLevelTreeLootScale.Value);
                        break;
                    case DropType.Rock:
                        if (logloot) { sb.AppendLine($"Default Rock drop table for {lookupkey} (level {level}):"); }
                        updatedDropTable = UpdateDropTableByLevel(defaultDrops, level, ValConfig.PerLevelMineRockLootScale.Value);
                        break;
                    case DropType.Destructible:
                        if (logloot) { sb.AppendLine($"Default Destructible drop table for {lookupkey} (level {level}):"); }
                        updatedDropTable = UpdateDropTableByLevel(defaultDrops, level, ValConfig.PerLevelDestructibleLootScale.Value);
                        break;
                }
                dropList = OptimizeToDropStacks(updatedDropTable.GetDropList(), type);
            }

            if (logloot) {
                foreach (LootEntry le in dropList) {
                    sb.AppendLine($"  -> {Utils.GetPrefabName(le.Prefab)} x{le.Amount} (max {le.MaxAmountPerDrop}/stack)");
                }
                Logger.LogLoot($"Generated drops for {lookupkey}:\n{sb}");
            }
            return dropList;
        }

        // The level a creature's loot scales at: its own, less the stars its LootScalingStartLevel holds back.
        internal static int LootScalingLevel(Character character, int level) {
            return LootScalingLevel(character, level, out _);
        }

        private static int LootScalingLevel(Character character, int level, out int start) {
            start = 1;
            LootSettings settings = LootSystemData.SLS_Drop_Settings;
            if (character == null || level <= 1 || (settings?.BiomeConfiguration == null && settings?.CreatureConfiguration == null)) { return level; }

            string name = Utils.GetPrefabName(character.gameObject);
            start = LootScalingStart(name, character.transform);
            int scalingLevel = LevelFromStart(level, start);
            if (scalingLevel != level && ValConfig.EnableDebugLootDetails.Value) {
                Logger.LogLoot($"Loot for {name} starts scaling at {start} stars: level {level} scales as level {scalingLevel}.");
            }
            return scalingLevel;
        }

        internal static int LevelFromStart(int level, int start) {
            return Mathf.Max(1, level - start + 1);
        }

        // Where a ScalebyMaxLevel drop is in its range. The stars left after the start cover the whole range, so the drop
        // still ends at its maximum.
        internal static float RangeLevel(int scalingLevel, int start, int maxLevel) {
            return 1f + (scalingLevel - 1) * maxLevel / (float)Mathf.Max(1, maxLevel + 1 - start);
        }

        // The star a creature's loot starts scaling at: its own entry, then its biome's, then All's. At least 1, which is
        // where loot scales from without this setting. at stands in for a creature the spawn table does not have.
        internal static int LootScalingStart(string name, Transform at = null) {
            LootSettings settings = LootSystemData.SLS_Drop_Settings;
            int? start = null;
            if (settings?.CreatureConfiguration != null && settings.CreatureConfiguration.TryGetValue(name, out LootSpecificSetting creature)) {
                start = creature?.LootScalingStartLevel;
            }
            if (start == null && settings?.BiomeConfiguration != null) {
                Heightmap.Biome biome = HomeBiome(name);
                if (biome == Heightmap.Biome.None && at != null) { biome = Heightmap.FindBiome(at.position); }
                start = BiomeLootScalingStart(settings.BiomeConfiguration, biome);
            }
            return Mathf.Max(1, start ?? 1);
        }

        private static int? BiomeLootScalingStart(Dictionary<Heightmap.Biome, LootSpecificSetting> biomes, Heightmap.Biome home) {
            foreach (KeyValuePair<Heightmap.Biome, LootSpecificSetting> entry in biomes) {
                // Resolved before its bits are compared: a name that is not vanilla's is held as a token, whose bits
                // overlap vanilla biomes it has nothing to do with.
                if (entry.Key == Heightmap.Biome.All || entry.Value?.LootScalingStartLevel == null) { continue; }
                if (BiomeRegistry.Resolve(entry.Key, out Heightmap.Biome biome) && (biome & home) != 0) { return entry.Value.LootScalingStartLevel; }
            }
            // A custom biome without an entry of its own borrows one, as it does in the other config files.
            if (BiomeRegistry.TryGetEntry(biomes, home, out LootSpecificSetting borrowed) && borrowed?.LootScalingStartLevel != null) {
                return borrowed.LootScalingStartLevel;
            }
            return biomes.TryGetValue(Heightmap.Biome.All, out LootSpecificSetting all) ? all?.LootScalingStartLevel : null;
        }

        // The biomes the spawn table has a creature in, or None when it is not in it. Entries that wait for a global key
        // come second: vanilla uses those to let creatures into other biomes once a boss is dead.
        private static Heightmap.Biome HomeBiome(string name) {
            GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(name) : null;
            if (prefab == null || SpawnSystem.m_instances.Count == 0) { return Heightmap.Biome.None; }
            Heightmap.Biome gated = Heightmap.Biome.None;
            foreach (SpawnSystemList list in SpawnSystem.m_instances[0].m_spawnLists) {
                foreach (SpawnSystem.SpawnData spawn in list.m_spawners) {
                    // By reference: reading a name allocates, and this goes through the whole table on a kill.
                    if (ReferenceEquals(spawn.m_prefab, prefab) == false || spawn.m_biome == Heightmap.Biome.None) { continue; }
                    if (string.IsNullOrEmpty(spawn.m_requiredGlobalKey)) { return spawn.m_biome; }
                    if (gated == Heightmap.Biome.None) { gated = spawn.m_biome; }
                }
            }
            return gated;
        }

        internal static List<KeyValuePair<GameObject, int>> ModifyCharacterDrops(CharacterDrop cdrop, string name, List<ExtendedCharacterDrop> customLoot = null) {
            List<KeyValuePair<GameObject, int>> drop_results = new List<KeyValuePair<GameObject, int>>();
            int level = 1;
            int scalingStart = 1;
            if (cdrop.m_character != null) {
                level = LootScalingLevel(cdrop.m_character, cdrop.m_character.m_level, out scalingStart);
            }

            LootStyles.SelectCharacterLootSettings(cdrop.m_character, out DistanceLootModifier distance_bonus);
            // Logger.LogDebug($"SLS Custom drop set for {name} - level {level}");
            // Use modified loot drop settings; per-creature custom loot replaces the global table when present.
            List<ExtendedCharacterDrop> lootSet = customLoot ?? LootSystemData.SLS_Drop_Settings.CharacterSpecificLoot[name];
            StringBuilder sb = new StringBuilder();
            foreach (ExtendedCharacterDrop loot in lootSet) {
                // Skip this loop drop if it doesn't drop for tamed creatures or only drops for tamed creatures
                if (cdrop.m_character != null) {
                    // Log only when the drop is actually skipped for tame state.
                    if (loot.UntamedOnlyDrop && cdrop.m_character.IsTamed()) {
                        if (ValConfig.EnableDebugLootDetails.Value) { sb.AppendLine($"Skipping {loot.Drop.Prefab}: untamed-only drop on a tamed creature."); }
                        continue;
                    }
                    if (loot.TamedOnlyDrop && cdrop.m_character.IsTamed() != true) {
                        if (ValConfig.EnableDebugLootDetails.Value) { sb.AppendLine($"Skipping {loot.Drop.Prefab}: tamed-only drop on an untamed creature."); }
                        continue;
                    }
                }

                // Ensure the prefab is resolved; skip drops whose prefab cannot be found so we never
                // hand a null GameObject to vanilla Ragdoll.SaveLootList / ZNetScene.GetPrefabHash.
                if (loot.GameDrop == null || loot.GameDrop.m_prefab == null) {
                    loot.ToCharacterDrop();
                    if (loot.GameDrop == null || loot.GameDrop.m_prefab == null) {
                        // PrefabLookup has already warned about the name, once per world.
                        if (ValConfig.EnableDebugLootDetails.Value) { sb.AppendLine($"Skipping {loot.Drop?.Prefab}: prefab not found."); }
                        continue;
                    }
                }

                float scale_multiplier = 1f;

                // If chance is enabled, calculate all of the chance characteristics
                if (loot.Drop.Chance < 1) {
                    float luck_roll = UnityEngine.Random.value;
                    float chance = loot.Drop.Chance;
                    // Per-drop chance ramp plus the distance chance bonus, plus (PerLevel and
                    // ChancePerLevel styles) the global per-level chance increase.
                    float chanceScale = loot.ChanceScaleFactor + distance_bonus.ChanceScaleFactorBonus;
                    if (SelectedLootFactor == LootFactorType.PerLevel || SelectedLootFactor == LootFactorType.ChancePerLevel) { chanceScale += ValConfig.PerLevelLootChanceScale.Value; }
                    if (chanceScale > 0f) { chance *= 1 + (chanceScale * level); }
                    // check the chance for this to be rolled
                    if (luck_roll > chance) {
                        if (ValConfig.EnableDebugLootDetails.Value) {
                            sb.AppendLine($"Drop {loot.Drop.Prefab} failed random drop chance ({luck_roll} > {chance}).");
                        }
                        continue;
                    }
                }

                // Set scale modifier for the loot drop, based on chance, if enabled
                if (loot.UseChanceAsMultiplier) {
                    scale_multiplier = (loot.Drop.Chance * level);
                    if (ValConfig.EnableDebugLootDetails.Value) {
                        sb.AppendLine($"Drop {loot.Drop.Prefab} modified by chance and creature level (scale multiplier now: {scale_multiplier}).");
                    }
                }

                int drop_min = loot.Drop.Min;
                int drop_max = loot.Drop.Max;
                int drop_base_amount = drop_min;
                if (drop_min != drop_max) {
                    if (loot.ScalebyMaxLevel) {
                        // Float math: the old integer division truncated to 0 whenever the drop range
                        // was smaller than MaxLevel, so scaled drops produced nothing at every level.
                        int maxLevel = Mathf.Max(1, ValConfig.MaxLevel.Value);
                        drop_base_amount = Mathf.RoundToInt((drop_max - drop_min) / (float)maxLevel * RangeLevel(level, scalingStart, maxLevel));
                    } else {
                        drop_base_amount = UnityEngine.Random.Range(drop_min, drop_max);
                    }
                    if (ValConfig.EnableDebugLootDetails.Value) {
                        sb.AppendLine($"Drop {loot.Drop.Prefab} determined base drop amount: {drop_base_amount}).");
                    }
                }

                if (loot.DoesNotScale == true) {
                    // Apply Random change, and the range of the loot drop
                    if (ValConfig.EnableDebugLootDetails.Value) {
                        sb.AppendLine($"Drop {loot.Drop.Prefab} does not scale and will drop {drop_base_amount}");
                    }
                    drop_results.Add(new KeyValuePair<GameObject, int>(loot.GameDrop.m_prefab, drop_base_amount));
                    continue;
                }

                // Determine the actual amount of the drop
                int drop = drop_base_amount;
                if (loot.DoesNotScale != true && loot.Drop.DontScale != true) {
                    float scale_factor = loot.AmountScaleFactor * scale_multiplier;
                    if (scale_factor <= 0f) { scale_factor = 1f; }
                    switch (SelectedLootFactor) {
                        case LootFactorType.PerLevel:
                            drop = MultiplyLootPerLevel(drop, level, distance_bonus, scale_factor);
                            break;
                        case LootFactorType.Exponential:
                            drop = ExponentLootPerLevel(drop, level, distance_bonus, scale_factor);
                            break;
                        case LootFactorType.ChancePerLevel:
                            // Chance gate + linear amounts: occurrence chance grows in the gate above;
                            // amounts scale exactly like PerLevel.
                            drop = MultiplyLootPerLevel(drop, level, distance_bonus, scale_factor);
                            break;
                    }
                    if (ValConfig.EnableDebugLootDetails.Value) {
                        sb.AppendLine($"Drop {loot.Drop.Prefab} Using {SelectedLootFactor} factor {scale_factor} base {drop_base_amount} = {drop}");
                    }
                    // The world's Resources modifier, as on the object tables: before the cap, so it stays a hard limit.
                    int beforeWorldRate = drop;
                    drop = WorldRates.ScaleDropAmount(loot.GameDrop.m_prefab, drop);
                    if (ValConfig.EnableDebugLootDetails.Value && drop != beforeWorldRate) {
                        sb.AppendLine($"Drop {loot.Drop.Prefab} world resource rate: {beforeWorldRate} * {WorldRates.ResourceRate} = {drop}");
                    }
                    // Enforce max drop cap
                    if (loot.MaxScaledAmount > 0 && drop > loot.MaxScaledAmount) {
                        drop = loot.MaxScaledAmount;
                        Logger.LogLoot($"Drop {loot.Drop.Prefab} capped to {drop}");
                    }
                }


                // Modify the multiplier for how many this drops based on local players
                if (loot.Drop.OnePerPlayer) {
                    int playersNearby = Player.GetPlayersInRangeXZ(cdrop.transform.position, 500f);
                    drop *= Mathf.Max(1, playersNearby);
                }

                drop_results.Add(new KeyValuePair<GameObject, int>(loot.GameDrop.m_prefab, drop));
            }
            if (ValConfig.EnableDebugLootDetails.Value) {
                Logger.LogLoot($"Generated drops for {name}:\n{sb}");
            }
            return drop_results;
        }

        // Routes a derivation line either into a consolidated summary (when detail is provided) or straight to the
        // loot log (self-gated on EnableDebugLootDetails). Lets the scaling helpers contribute their full breakdown
        // to ModifyObjectDropsOrDefault's summary without double-logging.
        private static void AppendOrLog(StringBuilder detail, string msg) {
            if (detail != null) { detail.AppendLine(msg); return; }
            Logger.LogLoot(msg);
        }

        // This builds the total amount of loot from this style of loot modification
        // Loot amount x (1 + stars x PerLevelLootScale x (factor + distance bonus))
        // The 1x base is what a 0-star creature drops; each star adds to it. Scaling the whole level instead
        // (level x scale x factor) also scaled that base, so a factor under 0.5 made a 1-star creature drop less
        // than a 0-star one: the Oozer's iron scrap (factor 0.2) became 0.4 and rounded to nothing. At the
        // default scale of 1 and factor of 1 both forms are level x the amount.
        private static int MultiplyLootPerLevel(int lootDrop_amount, int level, DistanceLootModifier damageMod, float scale_factor = 1f, StringBuilder detail = null) {
            if (level <= 1) {
                // no scaling for level 1, just return the base loot amount
                if (detail != null) { detail.AppendLine($"  level 1: no per-level scaling, amount stays {lootDrop_amount}."); }
                return lootDrop_amount;
            }
            int stars = level - 1;
            float min_drop_scale = 1f + stars * ValConfig.PerLevelLootScale.Value * (scale_factor + damageMod.MinAmountScaleFactorBonus);
            float max_drop_scale = 1f + stars * ValConfig.PerLevelLootScale.Value * (scale_factor + damageMod.MaxAmountScaleFactorBonus);
            // If its the same no need to randomize
            float drop_scale = min_drop_scale == max_drop_scale ? min_drop_scale : UnityEngine.Random.Range(min_drop_scale, max_drop_scale);
            int result = RandomRound(Mathf.Clamp(drop_scale * lootDrop_amount, 0f, MaxLootScaleResult));
            AppendOrLog(detail, $"  MultiplyLootPerLevel {result} = base {lootDrop_amount} * {drop_scale} scale (picked from {min_drop_scale}..{max_drop_scale}) from 1 + (stars:{stars} * PerLevelLootScale:{ValConfig.PerLevelLootScale.Value}) * (factor:{scale_factor} + scaleFactorBonus min:{damageMod.MinAmountScaleFactorBonus}/max:{damageMod.MaxAmountScaleFactorBonus})");
            return result;
        }

        // Rounds up with the probability of the fraction, so a scaled amount averages exactly what was computed:
        // 1.2 gives 1 four times in five and 2 the fifth, where rounding to the nearest always gave 1.
        internal static int RandomRound(float value) {
            int whole = Mathf.FloorToInt(value);
            return UnityEngine.Random.value < value - whole ? whole + 1 : whole;
        }

        private static int ExponentLootPerLevel(int lootDrop_amount, int level, DistanceLootModifier damageMod, float scale_factor = 1, StringBuilder detail = null) {
            if (level == 1) {
                // no scaling for level 1, just return the base loot amount
                if (detail != null) { detail.AppendLine($"  level 1: no per-level scaling, amount stays {lootDrop_amount}."); }
                return lootDrop_amount;
            }

            float min_drop_scale = ValConfig.PerLevelLootScale.Value + damageMod.MinAmountScaleFactorBonus + scale_factor;
            float max_drop_scale = ValConfig.PerLevelLootScale.Value + damageMod.MaxAmountScaleFactorBonus + scale_factor;
            float selectedMod = UnityEngine.Random.Range(min_drop_scale, max_drop_scale);
            // Star count (level-1) as the exponent keeps a 1-star creature at exactly one factor of
            // growth; the clamp keeps huge Pow results out of int overflow.
            float loot_scale_factor = Mathf.Pow(selectedMod, level - 1);
            int result = Mathf.RoundToInt(Mathf.Min(loot_scale_factor * lootDrop_amount, MaxLootScaleResult));
            AppendOrLog(detail, $"  ExponentLootPerLevel {result} = base {lootDrop_amount} * ({selectedMod}^{level - 1} = {loot_scale_factor}); mod picked from [{min_drop_scale}..{max_drop_scale}) = (factor:{scale_factor} + distance min:{damageMod.MinAmountScaleFactorBonus}/max:{damageMod.MaxAmountScaleFactorBonus} + PerLevelLootScale:{ValConfig.PerLevelLootScale.Value})");
            return result;
        }

        internal static DropTable UpdateDropTableByLevel(DropTable dropTable, int level, float mod) {
            // Update For pure level based distance scaling on rocks
            if (level > 1) {
                DropTable newDropTable = dropTable.Clone();
                List<DropTable.DropData> dropReplacement = new List<DropTable.DropData>();
                foreach (DropTable.DropData drop in dropTable.m_drops) {
                    DropTable.DropData newDrop = drop;
                    newDrop.m_stackMin = Mathf.RoundToInt(drop.m_stackMin * (1 + (mod * level)));
                    newDrop.m_stackMax = Mathf.RoundToInt(drop.m_stackMax * (1 + (mod * level)));
                    if (Logger.IsDebugEnabled) { Logger.LogDebug($"Scaling drop {drop.m_item} from {drop.m_stackMin}-{drop.m_stackMax} to {newDrop.m_stackMin}-{newDrop.m_stackMax} for level {level}."); }
                    dropReplacement.Add(newDrop);
                }
                newDropTable.m_drops = dropReplacement;
                return newDropTable;
            }
            return dropTable;
        }

        internal static List<LootEntry> OptimizeToDropStacks(List<GameObject> drops, DropType dropType = DropType.None, float lootMultiplier = 1) {
            List<LootEntry> optimizeDrops = new List<LootEntry>();
            Dictionary<GameObject, int> dropCollect = new Dictionary<GameObject, int>();
            foreach (GameObject drop in drops) {
                if (dropCollect.ContainsKey(drop)) {
                    dropCollect[drop] += 1;
                    continue;
                }
                dropCollect.Add(drop, 1);
            }

            // Apply loot increases or decreases if we have those set, else just add to the drop list
            if (lootMultiplier != 1) {
                foreach (KeyValuePair<GameObject, int> kvp in dropCollect) {
                    int maxPerStack = LootPerformanceChanges.CheckItemStackingConfig(kvp.Key.GetComponent<ItemDrop>(), dropType);
                    int amount = Mathf.RoundToInt(kvp.Value * lootMultiplier);
                    Logger.LogDebug($"{kvp.Key} loot modified: {kvp.Value} * {lootMultiplier} = {amount}");
                    optimizeDrops.Add(new LootEntry() { Prefab = kvp.Key, Amount = amount, MaxAmountPerDrop = maxPerStack });
                }
            } else {
                foreach (KeyValuePair<GameObject, int> detailDrop in dropCollect) {
                    int maxPerStack = LootPerformanceChanges.CheckItemStackingConfig(detailDrop.Key.GetComponent<ItemDrop>(), dropType);
                    optimizeDrops.Add(new LootEntry() { Prefab = detailDrop.Key, Amount = detailDrop.Value, MaxAmountPerDrop = maxPerStack });
                }
            }
            return optimizeDrops;
        }

        public static void SelectCharacterLootSettings(Character creature, out DistanceLootModifier distance_bonus) {
            Vector3 p = creature.gameObject.transform.position;
            //creature_biome = biome;
            // Distance must be radial in the X-Z ground plane; passing Vector3s to Vector2.Distance drops z and
            // uses altitude (y) instead. Mirror LevelSelection.DetermineDistanceBonus.
            float distance_from_center = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(DistanceScaleSystem.center.x, DistanceScaleSystem.center.z));
            distance_bonus = SelectDistanceFromCenterLootBonus(distance_from_center);
            //Logger.LogDebug($"{creature.gameObject.name} {biome} {p}");
        }

        public static void SelectObjectDistanceBonus(Transform transform, out DistanceLootModifier distance_bonus) {
            Vector3 p = transform.position;
            // Radial X-Z distance (see SelectCharacterLootSettings note).
            float distance_from_center = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(DistanceScaleSystem.center.x, DistanceScaleSystem.center.z));
            distance_bonus = SelectDistanceFromCenterLootBonus(distance_from_center);
            //Logger.LogDebug($"{creature.gameObject.name} {biome} {p}");
        }

        private static DistanceLootModifier SelectDistanceFromCenterLootBonus(float distance_from_center) {
            DistanceLootModifier distance_levelup_bonuses = new DistanceLootModifier();
            // Gate on the loot-specific YAML flag (EnableDistanceLootModifier) so it is authoritative, rather than
            // borrowing the level system's EnableDistanceLevelScalingBonus toggle.
            if (LootSystemData.SLS_Drop_Settings != null && LootSystemData.SLS_Drop_Settings.EnableDistanceLootModifier && LootSystemData.SLS_Drop_Settings.DistanceLootModifier != null) {
                // Check if we are in a distance level bonus area
                foreach (KeyValuePair<int, DistanceLootModifier> kvp in LootSystemData.SLS_Drop_Settings.DistanceLootModifier) {
                    if (distance_from_center <= kvp.Key) {
                        // Logger.LogDebug($"Distance Loot area: {kvp.Key}");
                        distance_levelup_bonuses = kvp.Value;
                        break;
                    }
                }
            }
            return distance_levelup_bonuses;
        }
    }
}
