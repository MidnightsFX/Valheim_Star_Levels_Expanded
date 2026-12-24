using JetBrains.Annotations;
using Jotunn;
using Jotunn.Entities;
using Jotunn.Managers;
using MonoMod.Utils;
using StarLevelSystem.Data;
using StarLevelSystem.modules;
using StarLevelSystem.modules.LevelSystem;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Formatters.Binary;
using System.Security.Policy;
using System.Text;
using UnityEngine;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;
using static StarLevelSystem.Data.CreatureModifiersData;

namespace StarLevelSystem.common
{
    public class DataObjects
    {

        // ProtectionRuleYamlConverter is registered on both so a protection entry can be written and
        // read as either a bare action scalar or a full mapping; it only claims ProtectionRule, so no
        // other config type is affected.
        public static IDeserializer yamlDeserializer = new DeserializerBuilder().WithCaseInsensitivePropertyMatching().WithTypeConverter(new ProtectionRuleYamlConverter()).Build();
        // DisableAliases as in YamlFormat: an object reused by reference would otherwise come out as &a1 / *a1 anchors, which tends to confuse people
        public static ISerializer yamlSerializer = new SerializerBuilder().WithNamingConvention(PascalCaseNamingConvention.Instance).DisableAliases().ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitDefaults).WithTypeConverter(new ProtectionRuleYamlConverter()).Build();

        // For payloads another peer sent. A message that does not parse is logged instead of thrown out of the RPC
        // coroutine that received it, and an empty one comes back as false rather than as a null the handler then
        // dereferences. value is null whenever this returns false.
        internal static bool TryDeserialize<T>(string yaml, string what, out T value) where T : class {
            value = null;
            if (string.IsNullOrWhiteSpace(yaml)) {
                Logger.LogWarning($"Received an empty {what}.");
                return false;
            }
            try {
                value = yamlDeserializer.Deserialize<T>(yaml);
            } catch (Exception e) {
                Logger.LogWarning($"Could not read a received {what}: {e.Message}");
                return false;
            }
            if (value == null) {
                Logger.LogWarning($"Received an empty {what}.");
                return false;
            }
            return true;
        }

        //public static IDeserializer yamlDeserializerMinified = new DeserializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).Build();
        public static ISerializer yamlSerializerJsonCompat = new SerializerBuilder().WithNamingConvention(PascalCaseNamingConvention.Instance).JsonCompatible().Build();

        public static BinaryFormatter binFormatter = new BinaryFormatter();

        public static readonly string SLS_NAME = "SLS_NAME";
        public static readonly string SLS_DAMAGE_MODIFIER = "SLS_DMOD";
        public static readonly string SLS_DAMAGE_BONUSES = "SLS_DBON";
        public static readonly string SLS_SPAWN_MULT = "SLS_MULT";
        // Pre-V2 modifier storage, a BinaryFormatter dictionary; only read, and replaced by SLS_MODSV2 by the owner.
        public static readonly string SLS_MODIFIERS = "SLS_MODS";
        // The creature's modifier set, in the compact form StoredModifierFormat writes (older saves hold JSON text).
        public static readonly string SLS_MODSV2 = "SLS_MODV2";
        // The creature's own modifier values, see ModifierConfigOverride. Only on creatures that were given some.
        public static readonly string SLS_MODCFG = "SLS_MODCFG";
        public static readonly string SLS_CHARNAME = "SLS_CHARNAME";
        public static readonly string SLS_TREE = "SLE_Tree";
        public static readonly string SLS_FISH = "SLE_Fish";
        public static readonly string SLS_BIRD = "SLE_Bird";
        public static readonly string SLS_INFERTILE = "SLS_Infertile";
        public static readonly string SLS_SOULEATER = "SLS_SoulEater";
        public static readonly string SLS_EVOLVE = "SLS_Evolve";
        // How much of the Small modifier's full effect this creature rolled (0-1). See Modifiers/Small.cs.
        public static readonly string SLS_SMALL = "SLS_Small";
        // A Shielded creature's remaining shield in hit points; -1 until its owner first fills it (Modifiers/Shielded.cs).
        public static readonly string SLS_SHIELD = "SLS_Shield";
        public static readonly string SLS_SIZE = "SLS_SIZE";
        public static readonly string SLS_NEMESIS_SCORE = "SLS_NEM_SCORE";
        public static readonly string SLS_NEMESIS_SCOREDATA = "SLS_NEM_SCOREDATA";
        public static readonly string SLS_RAIDS_ACTIVE = "SLS_RAIDS_ACTIVE";
        public static readonly string SLS_CUSTOM_LOOT = "SLS_CUSTOM_LOOT";
        public static readonly string SLS_NEMESIS_BOSS = "SLS_NEM_BOSS";
        public static readonly string SLS_NEMESIS_PIN = "SLS_NEM_PIN";
        // Set on every creature a Nemesis spawn made (bosses, minions and reactive spawns), so sls-nemesis-cleanup can
        // find them, and so a minion from before the flag can be told apart (see LootSystemData.GetCustomLoot).
        public static readonly string SLS_NEMESIS_SPAWN = "SLS_NEM_SPAWN";
        // The CreatureBaseValueModifiers / CreaturePerLevelValueModifiers a spawn definition (NemesisSpawn,
        // NemesisMinion) gave one creature, serialized like SLS_MODSV2. They used to live only in the session
        // cache entry built at spawn time, so a remote Nemesis boss lost its 4x health and 1.5x damage the first
        // time that entry was rebuilt: on every restart, on ownership handoff, and whenever the hud refreshed its
        // modifier list. See CompositeLazyCache.SetStatOverrides. The API's attribute setters write here too
        // (CompositeLazyCache.PersistStatOverrides), for the same reason.
        public static readonly string SLS_BASE_STATS = "SLS_BASESTATS";
        public static readonly string SLS_PERLEVEL_STATS = "SLS_LVLSTATS";
        // The DamageRecievedModifiers / CreatureDamageBonus values another mod set through the API. Applied when
        // the cache entry is built, before modifier setup, so a Resist or Flame modifier stacks on top of them.
        public static readonly string SLS_DMGRECV_STATS = "SLS_DRSTATS";
        public static readonly string SLS_DMGBONUS_STATS = "SLS_DBSTATS";
        // A creature another mod spawned and owns the existence and level of (an EpicLoot bounty target, say).
        // SLS still gives it stats, modifiers and colour, but never deletes or multiplies it for spawn-rate or
        // disabled-spawn rules, and never rerolls or clamps its level. See APIReciever.SetCreatureSpawnManaged.
        public static readonly string SLS_SPAWN_MANAGED = "SLS_EXTMGD";
        // The parts of SLS another mod keeps away from this creature (API.SetCreatureExcluded or a registered predicate).
        // See CreatureExclusion.
        public static readonly string SLS_EXCLUDE = "SLS_EXCLUDE";
        // Marks a creature SLS spawned awake on purpose. MonsterAI.m_fallAsleepDistance isn't networked, so a
        // client that later takes ownership re-instantiates from the prefab and would put the creature back to
        // sleep; this flag is what survives handoff and reload. See CreatureSleepPatches.
        public static readonly string SLS_NO_SLEEP = "SLS_NOSLEEP";
        public static readonly string SLS_MOD_CAP = "EffectCap";
        // ZDOIDs of the minions a BossSummoner creature currently has alive, comma-joined "userID:id".
        // Persisted so the summon cap survives ownership handoff and the creature streaming out and back
        // in - it used to live only on the runtime SLSSummoner component, so every reload handed the boss
        // a fresh empty list and let it summon another full batch. See Modifiers/Summoner.cs.
        public static readonly string SLS_SUMMONED = "SLS_SUMMONED";
        // Unix seconds of the last Location Reset applied to a location, stored on its surviving
        // LocationProxy ZDO so the timer outlives the SavedData state file.
        public static readonly string SLS_LOC_RESET = "SLS_LOC_RESET";
        // Zone coordinates of the location that created this ZDO, packed as
        // ((long)zone.x << 32) | (uint)zone.y. Written at ZDO birth for every object a location spawn
        // produces, so a reset can destroy exactly its own content instead of everything standing in
        // a radius. A ZDOID would not survive a reload and the LocationProxy is replaced on every
        // reset, so the zone is the only stable identity a location has. See LocationOwnership.
        public static readonly string SLS_LOC_OWNER = "SLS_LOC_OWNER";
        // The spawner that created this creature. Two halves because neither survives alone: the ZDOID
        // is the fast path within a session and is meaningless after a reload (raw ZDOIDs are
        // session-scoped, which is why vanilla persists its own spawner links as ZDOConnectionHashData),
        // while the position is the durable identity a spawner never loses because it never moves.
        // Rebuilt into a live index by SpawnerLinks.ReconnectRoutine at world load.
        public static readonly string SLS_SPAWNER = "SLS_SPAWNER";
        public static readonly string SLS_SPAWNER_POS = "SLS_SPAWNER_POS";
        // The level a multi-phase boss's first phase died at, kept on each later phase so the next one comes back at it
        // whatever that phase's own level became. See modules/BossPhases.cs.
        public static readonly string SLS_PHASE_LEVEL = "SLS_PHASE_LVL";
        // Set on a corpse SLS recoloured: 1, or 2 when the colour is emissive. The colour itself is stored in vanilla's
        // s_hue/s_saturation/s_value on the same ZDO. Only the peer the creature died on recolours its corpse, so every
        // other peer applies the colour from these when its copy loads. See SizePatches.ApplyStoredRagdollLook.
        public static readonly string SLS_RAGDOLL_COLOR = "SLS_RDCOLOR";
        // The level the loot of the creature that left these remains scales at, kept on the remains and on what they break
        // into, so the Gammeltroll's petrified gold vein can scale its ore by the troll's stars. See
        // modules/Loot/CreatureRemains.cs.
        public static readonly string SLS_REMAINS_LEVEL = "SLS_REMAINS_LVL";

        public enum CreatureBaseAttribute {
            BaseHealth = 0,
            BaseDamage = 1,
            AttackSpeed = 2,
            Speed = 3,
            Size = 4,
        }

        public static List<CreatureBaseAttribute> CreatureBaseAttributes = new List<CreatureBaseAttribute> {
            CreatureBaseAttribute.BaseHealth,
            CreatureBaseAttribute.BaseDamage,
            CreatureBaseAttribute.Speed,
            CreatureBaseAttribute.AttackSpeed,
            CreatureBaseAttribute.Size
        };

        public enum CreaturePerLevelAttribute
        {
            HealthPerLevel = 0,
            DamagePerLevel = 1,
            SpeedPerLevel = 2,
            AttackSpeedPerLevel = 3,
            SizePerLevel = 4,
        }

        public enum DamageType
        {
            Blunt = 0,
            Slash = 1,
            Pierce = 2,
            Fire = 3,
            Frost = 4,
            Lightning = 5,
            Poison = 6,
            Spirit = 7,
            Chop = 8,
            Pickaxe = 9,
        }

        public enum NameSelectionStyle
        {
            RandomFirst = 0,
            RandomLast = 1,
            RandomBoth = 2,
        }

        public enum VisualEffectStyle
        {
            objectCenter = 0,
            top = 1,
            bottom = 2,
        }

        public static List<CreaturePerLevelAttribute> CreaturePerLevelAttributes = new List<CreaturePerLevelAttribute> {
            CreaturePerLevelAttribute.HealthPerLevel,
            CreaturePerLevelAttribute.DamagePerLevel,
            CreaturePerLevelAttribute.SpeedPerLevel,
            CreaturePerLevelAttribute.SizePerLevel,
        };

        public enum ModifierType
        {
            Major = 0,
            Minor = 1,
            Boss = 2
        }

        public enum DropType {
            Tree,
            Rock,
            Destructible,
            None,
            Item
        }

        public enum LootFactorType {
            PerLevel,
            Exponential,
            ChancePerLevel
        }

        public enum DamageEstimateType {
            Average,
            Highest,
            Lowest
        }

        public enum AI {
            HuntPlayer,
            Alerted,
            AgitatedByBuild,
        }

        public enum Music {
            Zrespawn,
            Zintro,
            Zmenu,
            Zcombat,
            ZCombatEventL1,
            ZCombatEventL2,
            ZCombatEventL3,
            ZCombatEventL4,
            Zboss_eikthyr,
            Zboss_gdking,
            Zboss_bonemass,
            Zboss_moder,
            Zboss_goblinking,
            Zboss_queen,
            Zboss_queen_ambience,
            Zboss_fader,
            Zmorning,
            Zevening,
            Zsailing,
            Zsailing_ashlands,
            Zblackforest,
            Zmeadows,
            Zswamp,
            Zmountain,
            Zplains,
            Zplainstower,
            Zmistlands,
            Zashlands,
            Zforestcrypt,
            Zforestcrypthildir,
            Zfrostcaves,
            Zfrostcaveshildir,
            Zhome,
            Zlocation_forest,
            Zlocation_haldor,
            Zlocation_dvergrtower,
            Zlocation_dvergrexc,
            Zlocation_ashlands_ruins,
            Zboss_frozenking,
            Zdeepnorth,
            ZJotunInvasion
        }

        // Music members carry a leading 'Z' that vanilla track names do not have (combat, boss_eikthyr, ...).
        // MusicMan.FindMusic matches the exact name's stable hash, so the 'Z' must come off before a value is handed
        // to MusicMan or compared with its current track. The members keep their names because RaidSettings.yaml
        // and the music RPC hold them by name.
        public static string VanillaMusicName(Music music) {
            return music.ToString().Substring(1);
        }

        public enum Environment {
            Clear,
            Misty,
            Darklands_dark,
            DeepForest_Mist,
            Heath_clear,
            InfectedMine,
            GDKing,
            Rain,
            LightRain,
            ThunderStorm,
            Eikthyr,
            Fader,
            GoblinKing,
            nofogts,
            SwampRain,
            Bonemass,
            Snow,
            SnowStorm,
            Twilight_Clear,
            Twilight_Snow,
            Twilight_SnowStorm,
            Moder,
            Crypt,
            CryptHildir,
            Ghosts,
            Queen,
            SunkenCrypt,
            Mistlands_clear,
            Mistlands_rain,
            Mistlands_thunder,
            Ashlands_ashrain,
            Ashlands_ashrain_clear,
            Ashlands_CinderRain,
            Ashlands_meteorshower,
            Ashlands_misty,
            Ashlands_SeaStorm,
            Ashlands_storm,
            Caves,
            CavesHildir,
        }

        public enum NemesisAction {
            ChangeLevel,
            AddModifier,
            RemoveModifier,
            Spawn,
            SpawnMiniboss
        }

        public enum ModifierDisplayStyle {
            Icons,
            Stars,
            None
        }

        public enum LevelupCalculationStyle {
            Gaussian,
            Exponential,
            Linear,
            Table,
        }

        // Which clock zone level decay is measured against. RealTime is wall-clock unix seconds and
        // keeps running while nobody is playing; GameTime is ZNet's net time, which only advances
        // while the world is actually being played and is persisted with the world save.
        // The ConfigEntry is deliberately named ZoneDecayClock rather than matching this type:
        // Config.cs has a 'using static DataObjects', so a same-named member would shadow it.
        public enum ZoneDecayClockSource {
            RealTime,
            GameTime,
        }

        // Which clock raid cooldowns are measured against. WorldTime is ZNet's net time: real seconds,
        // but only counted while somebody is playing the world, shared by everyone on it, and jumped
        // forward whenever anyone sleeps through a night. PlayerTime is each player's own accumulated
        // time in this world, so a cooldown only burns down while that player is actually online.
        // Named RaidCooldownClockSource rather than matching the ConfigEntry name for the same reason
        // as ZoneDecayClockSource: Config.cs has a 'using static DataObjects'.
        public enum RaidCooldownClockSource {
            WorldTime,
            PlayerTime,
        }

        public class DNum {
            private static readonly Dictionary<int, string> _enumReverseLookup = new Dictionary<int, string>();
            private static readonly Dictionary<string, int> _enumData = new Dictionary<string, int>();

            public DNum() { }

            public DNum(Array modnames)
            {
                foreach(int enumValue in modnames)
                {
                    string name = Enum.GetName(typeof(ModifierNames), enumValue);
                    _enumData[name] = enumValue;
                    _enumReverseLookup[enumValue] = name;
                }
            }
            public DNum(Dictionary<string, int> initialValues) {
                _enumData.AddRange(initialValues);
                foreach (var pair in initialValues) {
                    _enumReverseLookup[pair.Value] = pair.Key;
                }
            }

            public void AddValue(string name, int id)
            {
                if (_enumData.ContainsKey(name)) {
                    Logger.LogWarning($"Tried to add duplicate enum name {name} to DNum, skipping.");
                }
                _enumData[name] = id;
                _enumReverseLookup[id] = name;
            }

            [CanBeNull]
            public string GetValue(int id) {
                return _enumReverseLookup.TryGetValue(id, out string value) ? value : null;
            }

            public int GetValue(string name) {
                return _enumData.TryGetValue(name, out int id) ? id : -1;
            }
            public bool ContainsName(string name) {
                return _enumData.ContainsKey(name);
            }
            public bool ContainsID(int id) {
                return _enumReverseLookup.ContainsKey(id);
            }
        }

        public class LevelGenerator {
            public string PrefabName { get; set; }
            // [DefaultValue] and the initializer have to agree. Where they did not, the serializer omitted
            // the value an admin had written and the initializer supplied a different one on the next read
            // -- NightMultiplier was the worst of them, round-tripping a written 1 back to 0.
            [DefaultValue(1)]
            public int MaxLevel { get; set; } = 1;
            [DefaultValue(1)]
            public int MinLevel { get; set; } = 1;
            [DefaultValue(0f)]
            public float LevelUpChance { get; set; }
            [DefaultValue(1f)]
            public float NightMultiplier { get; set; } = 1f;
            [DefaultValue(LevelupCalculationStyle.Linear)]
            public LevelupCalculationStyle LevelupCalculationStyle { get; set; } = LevelupCalculationStyle.Linear;
            [DefaultValue(0f)]
            public float GaussianOffset { get; set; } = 0f;

            // Expands this generator into a level -> threshold table on the 0-100 roll scale consumed by
            // LevelSelection.DetermineLevelRollResult (which selects the first level whose threshold <= roll, so
            // thresholds must be strictly decreasing). LevelUpChance is authored as a 0-1 fraction (0.25 == 25%).
            public SortedDictionary<int, float> GetLevelUpDefinition() {
                return GetLevelUpDefinition(null);
            }

            // preferredTables is what a Table style generator reads before the settings-wide LevelupChanceTablesBySpan:
            // the boss curve passes BossLevelupChanceTablesBySpan. Ignored by every other style.
            public SortedDictionary<int, float> GetLevelUpDefinition(Dictionary<int, SortedDictionary<int, float>> preferredTables) {
                SortedDictionary<int, float> chances = new SortedDictionary<int, float>();
                int min = MinLevel;
                int max = MaxLevel;
                if (max < min) { (max, min) = (min, max); }

                // Single-level range always resolves to that level.
                if (max == min) {
                    chances.Add(min, 0f);
                    return chances;
                }

                const float epsilon = 0.01f;
                float start = Mathf.Clamp(LevelUpChance * 100f, epsilon, 100f); // threshold at MinLevel
                int span = max - min;

                switch (this.LevelupCalculationStyle) {
                    case LevelupCalculationStyle.Linear: {
                        // Threshold ramps linearly from 'start' at MinLevel down to ~0 at MaxLevel.
                        for (int lvl = min; lvl <= max; lvl++) {
                            float t = (float)(max - lvl) / span; // 1 at min, 0 at max
                            float threshold = start * t;
                            chances.Add(lvl, lvl == max ? epsilon : Mathf.Max(threshold, epsilon));
                        }
                        break;
                    }
                    case LevelupCalculationStyle.Gaussian: {
                        // Build bell-shaped per-level weights, then convert to the descending threshold curve via
                        // the survival function (threshold[k] = 100 * P(level > k)) so the roller actually favors
                        // mid levels. LevelUpChance controls peak; GaussianOffset shifts the center.
                        float center = Mathf.Clamp(GaussianOffset, -1f, 1f);
                        float sigma = Mathf.Max(0.05f, 1f - Mathf.Clamp01(LevelUpChance));
                        double twoSigmaSq = 2.0 * sigma * sigma;
                        int count = span + 1;
                        double[] weights = new double[count];
                        double total = 0.0;
                        for (int i = 0; i < count; i++) {
                            float x = -1f + 2f * i / span; // normalized level position in [-1, 1]
                            double w = Math.Exp(-((x - center) * (x - center)) / twoSigmaSq);
                            weights[i] = w;
                            total += w;
                        }
                        double cumulative = 0.0;
                        for (int i = 0; i < count; i++) {
                            cumulative += weights[i] / total;                       // P(level <= k)
                            float threshold = (float)((1.0 - cumulative) * 100.0);  // P(level > k) * 100
                            int lvl = min + i;
                            chances.Add(lvl, lvl == max ? epsilon : Mathf.Max(threshold, epsilon));
                        }
                        break;
                    }
                    case LevelupCalculationStyle.Table: {
                        // Looks up a hand-authored threshold table by span (level count from MinLevel to MaxLevel
                        // inclusive) in the settings-wide LevelupChanceTablesBySpan. Entries map by key, not by
                        // position: key 1 lands on MinLevel, key 2 on MinLevel + 1, so one table serves every
                        // generator with the same span. LevelUpChance/GaussianOffset are only used by the fallback.
                        int spanCount = span + 1;
                        SortedDictionary<int, float> table = null;
                        preferredTables?.TryGetValue(spanCount, out table);
                        if (table == null || table.Count == 0) {
                            LevelSystemData.SLE_Level_Settings?.LevelupChanceTablesBySpan?.TryGetValue(spanCount, out table);
                        }
                        if (table != null) {
                            foreach (KeyValuePair<int, float> kvp in table) {
                                if (kvp.Key < 1 || kvp.Key > spanCount) { continue; }
                                chances.Add(min + kvp.Key - 1, kvp.Value);
                            }
                        }
                        if (chances.Count > 0) { break; }
                        // Without a usable table every spawn would pin to MinLevel, so fall back to the default
                        // curve instead. Warned once: raids and nemesis spawns expand generators on every roll.
                        WarnOnce($"table:{spanCount}", $"A Table style level generator covers levels {min}-{max} ({spanCount} levels) but LevelupChanceTablesBySpan has no usable '{spanCount}' entry; using the Exponential curve for it instead.");
                        AddExponentialCurve(chances, min, max, start, epsilon);
                        break;
                    }
                    case LevelupCalculationStyle.Exponential:
                    default: {
                        AddExponentialCurve(chances, min, max, start, epsilon);
                        break;
                    }
                }
                return chances;
            }

            // Geometric decay of the threshold from 'start' at MinLevel to ~0 at MaxLevel.
            private static void AddExponentialCurve(SortedDictionary<int, float> chances, int min, int max, float start, float epsilon) {
                int span = max - min;
                float decay = Mathf.Pow(epsilon / start, 1f / span); // start * decay^span == epsilon at max
                for (int lvl = min; lvl <= max; lvl++) {
                    float threshold = start * Mathf.Pow(decay, lvl - min);
                    chances.Add(lvl, lvl == max ? epsilon : Mathf.Max(threshold, epsilon));
                }
            }

            private static readonly HashSet<string> warned = new HashSet<string>();

            private static void WarnOnce(string key, string message) {
                if (warned.Add(key)) { Logger.LogWarning(message); }
            }

            // Called when level settings are applied, so a fixed or newly broken table is reported again.
            internal static void ClearWarnings() {
                warned.Clear();
            }

            public int RollAndDetermineLevel() {
                float levelup_roll = UnityEngine.Random.Range(0f, 100f);
                return LevelSelection.DetermineLevelRollResult(levelup_roll, MaxLevel, GetLevelUpDefinition(), new SortedDictionary<int, float>(), 1f, LevelGeneratorResolver.NightFactor(NightMultiplier));
            }
        }

        [Description("Fixed levels for a biome once a boss is defeated, keyed under that boss's global key.")]
        public class ConditionalLevelupChance {
            [Description("Level generators whose curve replaces the biome's level chances and minimum level when the owning boss is defeated, and whose MaxLevel can raise the biome's cap past MaxLevel.")]
            [DefaultValue(null)]
            public List<LevelGenerator> LevelupGenerators { get; set; }

            [Description("Names of generator lists in CreatureLevelSettings.CustomLevelupGenerators to include alongside any inline LevelupGenerators.")]
            [DefaultValue(null)]
            public List<string> LevelupGeneratorRefs { get; set; }
        }

        [Description("What a biome gets for each boss-kill difficulty increase it has earned. A biome with three increases gets it three times.")]
        public class ConditionalIncreaseBonus {
            // No initializers: OmitDefaults leaves out a member at default(T), and an initializer would bring back its own
            // value in place of the 0 an admin wrote.
            [Description("Stars each increase adds to the biome's star cap, never past MaxLevel. 0 leaves the cap alone. -1 moves the cap an equal step toward MaxLevel per boss instead, reaching it with the last boss.")]
            public int ExtraStars { get; set; }

            [Description("Added to the multiplier on the biome's level-up chances per increase. 0.1 is 1.1 times the chances after one increase and 1.2 times after two.")]
            public float ChanceIncrease { get; set; }

            [Description("Level -> percent added to the chance to roll past that level, per increase, the way a DistanceLevelBonus ring adds it. Level 1 is the chance of at least 1 star, level 3 of at least 3.")]
            public SortedDictionary<int, float> LevelBonus { get; set; }
        }

        [Description("Controls overhaul creature levels")]
        public class CreatureLevelSettings {
            [Description("Keyed lists of level generators that can be referenced elsewhere")]
            public Dictionary<string, List<LevelGenerator>> CustomLevelupGenerators { get; set; }

            [Description("Controls biome specific configuration, the 'All' biome can be used to set the default for everything.")]
            public Dictionary<Heightmap.Biome, BiomeSpecificSetting> BiomeConfiguration { get; set; }

            [Description("Which biome's settings a custom biome uses when it has no entry of its own, by the custom biome's name. Applies to every SLS config file. None means no fallback, even with UseTerrainAsBiomeFallback.")]
            public Dictionary<string, Heightmap.Biome> BiomeFallbacks { get; set; }

            [Description("Custom biomes not listed in BiomeFallbacks use the settings of the biome their Expand World terrain is built from.")]
            public bool UseTerrainAsBiomeFallback { get; set; }

            [Description("Creature specific configuration.")]
            public Dictionary<string, CreatureSpecificSetting> CreatureConfiguration { get; set; }

            [Description("Levelup chance for all creatures, this is modified by distance level bonuses and can be overridden by biome-specific settings or creature specific settings.")]
            public SortedDictionary<int, float> DefaultCreatureLevelUpChance { get; set; }

            [Description("Inline level generators whose expanded curve overwrites DefaultCreatureLevelUpChance on load. Merged with DefaultLevelupGeneratorRefs.")]
            [DefaultValue(null)]
            public List<LevelGenerator> DefaultLevelupGenerators { get; set; }

            [Description("Names of generator lists in CustomLevelupGenerators to include when building DefaultCreatureLevelUpChance. When any generators are present, the generated curve overwrites DefaultCreatureLevelUpChance.")]
            [DefaultValue(null)]
            public List<string> DefaultLevelupGeneratorRefs { get; set; }

            [Description("Levelup chance for boss creatures, replacing the chances above for anything Valheim counts as a boss. Left out, bosses roll from the same chances as everything else. Overwritten on load by BossLevelupGenerators when those are set.")]
            [DefaultValue(null)]
            public SortedDictionary<int, float> BossCreatureLevelUpChance { get; set; }

            [Description("Inline level generators whose expanded curve overwrites BossCreatureLevelUpChance on load. Merged with BossLevelupGeneratorRefs. A boss curve outranks the default, conditional and biome chances; a creature-specific entry naming that boss still wins.")]
            [DefaultValue(null)]
            public List<LevelGenerator> BossLevelupGenerators { get; set; }

            [Description("Names of generator lists in CustomLevelupGenerators to include when building BossCreatureLevelUpChance.")]
            [DefaultValue(null)]
            public List<string> BossLevelupGeneratorRefs { get; set; }

            [Description("Globally disables the distance scaling system.")]
            public bool EnableDistanceLevelBonus { get; set; } = false;

            [Description("Distance scaling system, each entry is a distance threshold and its corresponding level bonus. These are added to DefaultCreatureLevelUpChance, when a distance bucket is selected.")]
            public SortedDictionary<int, SortedDictionary<int, float>> DistanceLevelBonus { get; set; }

            [Description("Enables boss-reactive, biome-specific levelup chances based on the world's defeated bosses (global keys).")]
            public bool EnableConditionalCreatureLevelupChance { get; set; } = false;

            [Description("How many biomes back a defeated boss raises difficulty. At 1, a boss raises the biomes before its own but not its own. At 0, a boss raises its own biome too.")]
            [DefaultValue(1)]
            public int ConditionalBiomeDelay { get; set; } = 1;

            [Description("How many difficulty increases a biome can get, one per boss, at least 1. Each one gives the biome ConditionalIncreaseBonus once more. At 1 a biome goes up once; at the number of bosses every boss raises its own biome and all the biomes before it.")]
            [DefaultValue(7)]
            public int ConditionalDifficultyIncreases { get; set; } = 7;

            [Description("What a biome gets for each difficulty increase it has earned: extra stars on its cap, a higher multiplier on its level chances, and chance added per level. Left out, the cap moves in equal steps toward MaxLevel and the chances reach 4 times with the last boss.")]
            [DefaultValue(null)]
            public ConditionalIncreaseBonus ConditionalIncreaseBonus { get; set; }

            // Files written before ConditionalIncreaseBonus. Read only while the file has no such block, and never written back.
            [YamlMember(Alias = "ConditionalFullChanceMultiplier")]
            public float? ConditionalFullChanceMultiplier_Legacy {
                get => null;
                set => LegacyFullChanceMultiplier = value;
            }
            internal float? LegacyFullChanceMultiplier;

            // Files written while LevelSettings.yaml was migrated on load still hold this. Read so they load without a warning.
            [YamlMember(Alias = "ConditionalTierVersion")]
            public int? ConditionalTierVersion_Legacy {
                get => null;
                set { }
            }

            [Description("Fixed levels in place of a biome's difficulty increases: defeated-boss global key -> biome -> level generator. The latest defeated key in ConditionalBossKeyOrder that has an entry applies (file order does not matter), and its generator replaces the biome's levelup curve and Min/Max. The 'All' biome acts as a fallback within an entry.")]
            public Dictionary<string, Dictionary<Heightmap.Biome, ConditionalLevelupChance>> ConditionalCreatureLevelupChance { get; set; }

            [Description("Boss global keys from earliest to latest progression. Difficulty increases count bosses along this list, and the latest defeated key here that has a ConditionalCreatureLevelupChance entry applies. Keys not listed rank below every listed key. Leave empty to use the vanilla boss order.")]
            [DefaultValue(null)]
            public List<string> ConditionalBossKeyOrder { get; set; }

            [Description("Levelup chance tables for the 'Table' LevelupCalculationStyle, keyed by span (MaxLevel - MinLevel + 1). Inside a table, key 1 is the generator's MinLevel, key 2 is MinLevel + 1, and so on; each value is the % chance to roll past that level, so values must decrease.")]
            [DefaultValue(null)]
            public Dictionary<int, SortedDictionary<int, float>> LevelupChanceTablesBySpan { get; set; }

            [Description("Levelup chance tables only the boss curve reads, keyed by span like LevelupChanceTablesBySpan. A Table style generator in BossLevelupGenerators or BossLevelupGeneratorRefs looks here first and falls back to LevelupChanceTablesBySpan when its span has no entry here, so bosses can have their own chances at the same length as any other curve.")]
            [DefaultValue(null)]
            public Dictionary<int, SortedDictionary<int, float>> BossLevelupChanceTablesBySpan { get; set; }

            // Runtime only, never serialized: the NightMultiplier of the generators that built
            // DefaultCreatureLevelUpChance (1 when there are none). Set by LevelSystemData.ApplyLevelupGenerators,
            // because merging the generators into one table loses which multiplier belonged to it.
            internal float DefaultGeneratorNightMultiplier = 1f;
            // The same, for the boss curve.
            internal float BossGeneratorNightMultiplier = 1f;
        }

        [Description("Controls Night-time specific settings")]
        public class NightSettings {
            [Description("Modifies the spawn rate of creatures during the night time 1.0 = no change, 2.0 = 2x spawns, 0.5 = 50% reduced spawns.")]
            [DefaultValue(1f)]
            public float SpawnRateModifier { get; set; } = 1f;

            [Description("A level up chance scalar that is only applied at night. 1.0 = no change. 2.0 = all levels are 2x more likely (typically mostly impacts higher levels)")]
            [DefaultValue(1f)]
            public float NightLevelUpChanceScaler { get; set; } = 1f;

            [Description("Disables this creatures spawn during the night time.")]
            [DefaultValue(false)]
            public bool CreatureSpawnsDisabled { get; set; } = false;
        }

        [Description("Controls biome-specific Night-time specific settings")]
        public class BiomeNightSettings {
            [Description("Modifies the spawn rate of creatures during the night time 1.0 = no change, 2.0 = 2x spawns, 0.5 = 50% reduced spawns.")]
            [DefaultValue(1f)]
            public float SpawnRateModifier { get; set; } = 1f;

            [Description("A level up chance scalar that is only applied at night. 1.0 = no change. 2.0 = all levels are 2x more likely (typically mostly impacts higher levels)")]
            [DefaultValue(1f)]
            public float NightLevelUpChanceScaler { get; set; } = 1f;

            [Description("Disables this creatures spawn during the night time.")]
            public List<string> CreatureSpawnsDisabled { get; set; } = new List<string>();
        }

        [Description("Biome specific settings.")]
        public class BiomeSpecificSetting {
            [Description("Custom creature levelup chances that will replace default chances for any creature spawned in this biome.")]
            public SortedDictionary<int, float> CustomCreatureLevelUpChance { get; set; }

            [Description("Inline level generators whose expanded curve overwrites this biome's CustomCreatureLevelUpChance on load. Merged with LevelupGeneratorRefs.")]
            public List<LevelGenerator> LevelupGenerators { get; set; }

            [Description("Names of generator lists in CreatureLevelSettings.CustomLevelupGenerators to include when building this biome's levelup chances. When any generators are present, the generated curve overwrites CustomCreatureLevelUpChance.")]
            public List<string> LevelupGeneratorRefs { get; set; }

            [Description("Minimum level override for creatures in this biome.")]
            [DefaultValue(0)]
            public int BiomeMinLevelOverride { get; set; }

            [Description("Star cap for creatures in this biome, replacing MaxLevel here. Bosses use MaxBossLevel instead, and an active boss-conditional tier can raise this cap but never lowers it.")]
            public int BiomeMaxLevelOverride { get; set; }

            [Description("How strong distance effects are in this biome. 1.0 = no change, 2.0 = 2x stronger, 0.5 = 50% weaker.")]
            [DefaultValue(1f)]
            public float DistanceScaleModifier { get; set; } = 1f;

            [Description("Spawn rate modifier for creatures in this biome. 1.0 = no change, 2.0 = 2x spawns, 0.5 = 50% reduced spawns.")]
            [DefaultValue(1f)]
            public float SpawnRateModifier { get; set; } = 1f;

            [Description("Creature base value modifiers for all creatures spawned in this biome.")]
            public Dictionary<CreatureBaseAttribute, float> CreatureBaseValueModifiers { get; set; }

            [Description("Creature per-level value modifiers for all creatures spawned in this biome.")]
            public Dictionary<CreaturePerLevelAttribute, float> CreaturePerLevelValueModifiers { get; set; }

            [Description("Damage type and modifiers for all creatures spawned in this biome. This can be used to make creatures weak to, or immune to, certain damage types.")]
            [YamlMember(Alias = "DamageReceivedModifiers")]
            public Dictionary<DamageType, float> DamageRecievedModifiers { get; set; }

            // Backwards compatibility: accept the previously misspelled "DamageRecievedModifiers" key on
            // read. Getter returns null so OmitDefaults never serializes it back out.
            [YamlMember(Alias = "DamageRecievedModifiers")]
            public Dictionary<DamageType, float> DamageRecievedModifiers_Legacy {
                get => null;
                set => DamageRecievedModifiers = value;
            }

            [Description("List of creature spawns which are disabled in this biome.")]
            public List<string> CreatureSpawnsDisabled { get; set; }

            [Description("Night-time specific settings for this biome.")]
            public BiomeNightSettings NightSettings { get; set; }

            // Runtime only: NightMultiplier of this biome's LevelupGenerators (see CreatureLevelSettings).
            internal float GeneratorNightMultiplier = 1f;
        }

        [Description("Creature-specific settings.")]
        public class CreatureSpecificSetting {
            [Description("How strong distance effects are for this creature. 1.0 = no change, 2.0 = 2x stronger, 0.5 = 50% weaker.")]
            [DefaultValue(1f)]
            public float DistanceScaleModifier { get; set; } = 1f;

            [Description("Custom creature levelup chances that will replace default chances for this creature.")]
            public SortedDictionary<int, float> CustomCreatureLevelUpChance { get; set; }

            [Description("Inline level generators whose expanded curve overwrites this creature's CustomCreatureLevelUpChance on load. Merged with LevelupGeneratorRefs.")]
            public List<LevelGenerator> LevelupGenerators { get; set; }

            [Description("Names of generator lists in CreatureLevelSettings.CustomLevelupGenerators to include when building this creature's levelup chances. When any generators are present, the generated curve overwrites CustomCreatureLevelUpChance.")]
            public List<string> LevelupGeneratorRefs { get; set; }

            [Description("Creature specific minimum level.")]
            [DefaultValue(-1)]
            public int CreatureMinLevelOverride { get; set; } = -1;

            [Description("Creature specific maximum level.")]
            [DefaultValue(-1)]
            public int CreatureMaxLevelOverride { get; set; } = -1;

            [Description("Creature specific cap on its size multiplier, replacing MaximumCreatureScale for this creature. 2.0 = never more than twice its normal size. -1 uses MaximumCreatureScale.")]
            [DefaultValue(-1f)]
            public float MaxSizeScale { get; set; } = -1f;

            [Description("Whether this creature gets the size fixes for rideable creatures when it carries a saddle: full speed at any size, saddle reach and aiming, dismounting, camera and feet on the ground. False keeps it as the game, or the mod that added it, made it. EnableRidableCreatureSizeFixes turns them off for every creature.")]
            [DefaultValue(true)]
            public bool RideableSizeFixes { get; set; } = true;

            [Description("Creature specific limit to the number of major modifiers.")]
            [DefaultValue(-1)]
            public int MaxMajorModifiers { get; set; } = -1;

            [Description("Creature specific chance for major modifiers.")]
            [DefaultValue(-1f)]
            public float ChanceForMajorModifier { get; set; } = -1f;

            [Description("Creature specific limit to the number of minor modifiers.")]
            [DefaultValue(-1)]
            public int MaxMinorModifiers { get; set; } = -1;

            [Description("Creature specific chance for minor modifiers.")]
            [DefaultValue(-1f)]
            public float ChanceForMinorModifier { get; set; } = -1f;

            [Description("Creature specific limit to the number of boss modifiers.")]
            [DefaultValue(-1)]
            public int MaxBossModifiers { get; set; } = -1;

            [Description("Creature specific chance for boss modifiers.")]
            [DefaultValue(-1f)]
            public float ChanceForBossModifier { get; set; } = -1f;

            [Description("Modifiers that this creature will always spawn with.")]
            public Dictionary<string, ModifierType> RequiredModifiers { get; set; }

            [Description("Spawn rate modifier for this creature. 1.0 = no change, 2.0 = 2x spawns, 0.5 = 50% reduced spawns.")]
            [DefaultValue(1f)]
            public float SpawnRateModifier { get; set; } = 1f;

            [Description("Night-time specific settings for this creature.")]
            public NightSettings NightSettings { get; set; }

            [Description("Base value modifiers for this creature.")]
            public Dictionary<CreatureBaseAttribute, float> CreatureBaseValueModifiers { get; set; }

            [Description("Per-level value modifiers for this creature.")]
            public Dictionary<CreaturePerLevelAttribute, float> CreaturePerLevelValueModifiers { get; set; }

            [Description("Damage received modifiers for this creature.")]
            [YamlMember(Alias = "DamageReceivedModifiers")]
            public Dictionary<DamageType, float> DamageRecievedModifiers { get; set; }

            // Backwards compatibility: accept the previously misspelled "DamageRecievedModifiers" key on
            // read. Getter returns null so OmitDefaults never serializes it back out.
            [YamlMember(Alias = "DamageRecievedModifiers")]
            public Dictionary<DamageType, float> DamageRecievedModifiers_Legacy {
                get => null;
                set => DamageRecievedModifiers = value;
            }

            // Runtime only: NightMultiplier of this creature's LevelupGenerators (see CreatureLevelSettings).
            internal float GeneratorNightMultiplier = 1f;
        }

        [DataContract]
        public class CreatureColorizationSettings {
            public Dictionary<string, Dictionary<int, ColorDef>> CharacterSpecificColorization { get; set; }
            public Dictionary<int, ColorDef> DefaultLevelColorization { get; set; }
            public Dictionary<string, List<ColorRangeDef>> CharacterColorGenerators { get; set; }
        }

        public class LootSettings {
            public Dictionary<string, List<ExtendedCharacterDrop>> CharacterSpecificLoot { get; set; }
            public Dictionary<string, List<ExtendedObjectDrop>> NonCharacterSpecificLoot { get; set; }
            public bool EnableDistanceLootModifier { get; set; } = false;
            public SortedDictionary<int, DistanceLootModifier> DistanceLootModifier { get; set; }
            public Dictionary<Heightmap.Biome, LootSpecificSetting> BiomeConfiguration { get; set; }
            public Dictionary<string, LootSpecificSetting> CreatureConfiguration { get; set; }
        }

        public class LootSpecificSetting {
            public int? LootScalingStartLevel { get; set; }
        }

        public class LootEntry {
            public int Amount { get; set; }
            public GameObject Prefab { get; set; }
            public int MaxAmountPerDrop { get; set; } = 1;
            public int ReferenceIndex { get; set; } = 0;
        }

        public class DistanceLootModifier {
            [DefaultValue(0f)]
            public float MinAmountScaleFactorBonus { get; set; } = 0f;
            [DefaultValue(0f)]
            public float MaxAmountScaleFactorBonus { get; set; } = 0f;
            [DefaultValue(0f)]
            public float ChanceScaleFactorBonus { get; set; } = 0f;
        }

        public class ProbabilityEntry {
            public string Name { get; set; }
            [DefaultValue(1f)]
            public float SelectionWeight { get; set; } = 1f;
        }

        public class CreatureModifierConfiguration
        {
            [DefaultValue(true)]
            public bool Enabled { get; set; } = true;
            [DefaultValue(1f)]
            public float SelectionWeight { get; set; } = 1f;
            public CreatureModConfig Config { get; set; } = new CreatureModConfig();
            public List<string> AllowedCreatures { get; set; }
            public List<string> UnallowedCreatures { get; set; }
            public List<Heightmap.Biome> AllowedBiomes { get; set; }
        }

        public class CreatureModifierDefinition
        {
            public bool Enabled { get; set; } = true;
            public NameSelectionStyle NamingConvention { get; set; } = NameSelectionStyle.RandomBoth;
            public string NamePrefix { get; set; }
            public string NameSuffix { get; set; }
            public string StarVisual { get; set; }
            public string VisualEffect { get; set; }
            public string SecondaryEffect { get; set; }
            public VisualEffectStyle VisualEffectStyle { get; set; } = VisualEffectStyle.objectCenter;
            public Delegate SetupEvent { get; set; } = null;
            public Delegate RunOnceEvent { get; set; } = null;
            public Delegate TeardownEvent { get; set; } = null;
            public bool FromAPI { get; set; } = false;
            public Sprite StarVisualAPI { get; set; }
            public GameObject VisualEffectAPI { get; set; }
            public GameObject SecondaryEffectAPI { get; set; }

            // TODO: Add fallbacks to load prefabs that are not in the embedded resource bundle
            public void LoadAndSetGameObjects(string modifierName) {
                if (FromAPI) {
                    LoadAPIGameObjects();
                    return;
                }
                if (StarLevelSystem.EmbeddedResourceBundle == null) {
                    Logger.LogDebug("Embedded asset bundle is unavailable; skipping modifier asset load.");
                    return;
                }
                if (StarVisual != null && !CreatureModifiersData.LoadedModifierSprites.ContainsKey(StarVisual)) {
                    string path = $"assets/custom/starlevels/icons/{StarVisual}.png";
                    if (CreatureModifiersData.SelectedModifierDisplayStyle == ModifierDisplayStyle.Stars) { path = $"assets/custom/starlevels/icons2/{StarVisual}.png"; }
                    Sprite game_obj = StarLevelSystem.EmbeddedResourceBundle.LoadAsset<Sprite>(path);
                    // Kept out of the cache when missing: the hud only swaps in sprites it finds there, so the
                    // modifier keeps the default star instead of an Image with no sprite, which draws as a white box.
                    if (game_obj == null) {
                        Logger.LogWarning($"Modifier {modifierName} has no icon at '{path}', showing the default star instead.");
                    } else {
                        CreatureModifiersData.LoadedModifierSprites.Add(StarVisual, game_obj);
                    }
                }
                if (VisualEffect != null && !CreatureModifiersData.LoadedModifierEffects.ContainsKey(VisualEffect)) {
                    GameObject game_obj = StarLevelSystem.EmbeddedResourceBundle.LoadAsset<GameObject>(VisualEffect);
                    // A name the bundle does not have (an asset not built into it yet) costs the creature its effect,
                    // not the whole modifier: CustomPrefab throws on a null prefab, and that threw out of the load.
                    if (game_obj == null) {
                        Logger.LogWarning($"Modifier {modifierName} has no visual effect '{VisualEffect}' in the asset bundle; it will show none.");
                        CreatureModifiersData.LoadedModifierEffects.Add(VisualEffect, null);
                    } else {
                        CustomPrefab prefab_obj = new CustomPrefab(game_obj, true);
                        PrefabManager.Instance.AddPrefab(prefab_obj);
                        FixMocksIfAddedLate(prefab_obj);
                        // Stored even when null: SetupCreatureVFX reads this by key and skips a null effect.
                        GameObject mockFixedGO = PrefabLookup.FindOrWarn(VisualEffect, "a modifier visual effect");
                        CreatureModifiersData.LoadedModifierEffects.Add(VisualEffect, mockFixedGO);
                    }
                }
                if (SecondaryEffect != null && !CreatureModifiersData.LoadedSecondaryEffects.ContainsKey(SecondaryEffect)) {
                    GameObject game_obj = StarLevelSystem.EmbeddedResourceBundle.LoadAsset<GameObject>(SecondaryEffect);
                    if (game_obj == null) {
                        Logger.LogWarning($"Modifier {modifierName} has no secondary effect '{SecondaryEffect}' in the asset bundle; it will do nothing that needs it.");
                        CreatureModifiersData.LoadedSecondaryEffects.Add(SecondaryEffect, null);
                    } else {
                        CustomPrefab prefab_obj = new CustomPrefab(game_obj, true);
                        PrefabManager.Instance.AddPrefab(prefab_obj);
                        FixMocksIfAddedLate(prefab_obj);
                        GameObject mockFixedGO = PrefabLookup.FindOrWarn(SecondaryEffect, "a modifier secondary effect");
                        CreatureModifiersData.LoadedSecondaryEffects.Add(SecondaryEffect, mockFixedGO);
                    }
                }
            }

            // Jotunn resolves a fixReference CustomPrefab's JVLmock_ references only in its ZNetScene.Awake
            // pass. A modifier first loaded after that -- Modifiers.yaml hot-reloaded, or synced from the
            // server once in-world -- would keep its mocks until the next world load; for the death novas
            // that is an AudioSource still on the bundled mock mixer, which ignores the volume sliders.
            // Do what that pass does, now.
            private static void FixMocksIfAddedLate(CustomPrefab prefab) {
                if (ZNetScene.instance == null || prefab.Prefab == null || prefab.FixReference == false) { return; }
                prefab.Prefab.FixReferences(true);
                prefab.FixReference = false;
            }

            public void LoadAPIGameObjects() {
                if (StarVisualAPI != null && !CreatureModifiersData.LoadedModifierSprites.ContainsKey(StarVisual)) {
                    CreatureModifiersData.LoadedModifierSprites.Add(StarVisual, StarVisualAPI);
                }
                if (VisualEffectAPI != null && !CreatureModifiersData.LoadedModifierEffects.ContainsKey(VisualEffect)) {
                    CreatureModifiersData.LoadedModifierEffects.Add(VisualEffect, VisualEffectAPI);
                }
                if (SecondaryEffectAPI != null && !CreatureModifiersData.LoadedSecondaryEffects.ContainsKey(SecondaryEffect)) {
                    CreatureModifiersData.LoadedSecondaryEffects.Add(SecondaryEffect, SecondaryEffectAPI);
                }
            }

            public void RunOnceMethodCall(Character chara, CreatureModConfig cfg, CharacterCacheEntry scd)
            {
                if (RunOnceEvent == null) { return; }
                RunOnceEvent.DynamicInvoke(chara, cfg, scd);
            }

            public void SetupMethodCall(Character chara, CreatureModConfig cfg, CharacterCacheEntry scd) {
                if (SetupEvent == null) { return; }
                SetupEvent.DynamicInvoke(chara, cfg, scd);
            }

            // Called when the modifier is taken off a creature, for modifiers whose Setup leaves something
            // running behind (a component, an InvokeRepeating). Takes only the Character: teardown needs
            // neither the config nor the cache entry, and making RemoveCreatureModifier resolve a config it
            // does not otherwise need just to match the signature above only adds a way to fail.
            public void TeardownMethodCall(Character chara) {
                if (TeardownEvent == null) { return; }
                TeardownEvent.DynamicInvoke(chara);
            }
        }

        public class CreatureModConfig {
            public float PerlevelPower { get; set; }
            public float BasePower { get; set; }
            public Dictionary<Heightmap.Biome, List<string>> BiomeObjects { get; set; }
            public Dictionary<string, float> Config { get; set; }
        }

        // One creature's own values for one modifier. Whatever is set replaces the Modifiers.yaml value for that
        // creature only; the rest stays configured. Set through the API and by the ModifierOverrides of Nemesis and raid
        // spawns, stored in SLS_MODCFG, and applied by CreatureModifierOverrides.GetEffectiveConfig.
        public class ModifierConfigOverride {
            [DefaultValue(null)]
            public float? BasePower { get; set; }
            [DefaultValue(null)]
            public float? PerlevelPower { get; set; }
            [DefaultValue(null)]
            public Dictionary<string, float> Config { get; set; }

            internal bool IsEmpty() {
                return BasePower.HasValue == false && PerlevelPower.HasValue == false && (Config == null || Config.Count == 0);
            }

            internal ModifierConfigOverride Copy() {
                return new ModifierConfigOverride() {
                    BasePower = BasePower,
                    PerlevelPower = PerlevelPower,
                    Config = Config != null ? new Dictionary<string, float>(Config) : null,
                };
            }
        }

        public class CreatureModifierCollection
        {
            // Which set of built-in modifiers this file has been checked against (CreatureModifiersData.
            // CurrentModifiersVersion). Absent, and so 0, in every file written before the field existed.
            public int ModifiersVersion { get; set; }
            public GlobalModifierSettings ModifierGlobalSettings { get; set; } = new GlobalModifierSettings();
            public Dictionary<string, CreatureModifierConfiguration> MajorModifiers { get; set; }
            public Dictionary<string, CreatureModifierConfiguration> MinorModifiers { get; set; }
            public Dictionary<string, CreatureModifierConfiguration> BossModifiers { get; set; }
        }

        public class GlobalModifierSettings {
            public List<string> GlobalIgnorePrefabList = new List<string>();
        }

        public class PlayerRaidData {
            public RaidDefinition ActiveRaid { get; set; } = null;
            public List<string> PlayerPrivatekeys { get; set; } = new List<string>();
            public List<RaidDefinition> PlayerAvailableRaids { get; set; } = new List<RaidDefinition>();
            public double NextRaidableTime { get; set; } = 0f;
            public SerializableVector3 CurrentRaidPosition { get; set; }
            public Dictionary<string, double> LastRaidByName { get; set; } = new Dictionary<string, double>();
            // Seconds this player has actually spent in this world, accrued by the raid check tick and
            // persisted with the rest of their raid state. This is the clock NextRaidableTime and
            // LastRaidByName are expressed in under RaidCooldownClockSource.PlayerTime; it is kept up to
            // date in either mode so switching clocks has a real value to re-base onto.
            public double PlayedTime { get; set; } = 0d;
        }

        // The whole of a world's raid schedule as it is written to ServerRaidSavedData.<world>.yaml.
        //
        // Files written before this wrapper existed are a bare platformID -> PlayerRaidData map; the
        // loader reads that shape too and treats it as WorldName-less WorldTime data (see
        // RaidControl.ParseRegistry). WorldName exists because ValConfig.PerWorldStatePath seeds every
        // new world's file by copying the legacy shared one, so without a recorded owner one world's
        // cooldowns end up loaded as every other world's.
        public class RaidSaveState {
            public string WorldName { get; set; }
            // The global raid-check schedule. Session-local before this was persisted, which handed
            // every login a fresh raid check roughly 30 seconds after the world loaded.
            public double NextRaidCheckTime { get; set; } = 0d;
            // Which clock the stamps in this file ARE, not the configured one -- writing the configured
            // value while the stamps are still in the other clock is what would make the next load trust
            // them. A plain settable string so an unparseable scalar cannot throw the round-trip; absent
            // in pre-wrapper files, which deserializes to null and is read as WorldTime, correct for them.
            public string CooldownClock { get; set; }
            public Dictionary<string, PlayerRaidData> Players { get; set; } = new Dictionary<string, PlayerRaidData>();
        }

        public class PlayerPrivatekeys {
            public List<string> PrivateKeys { get; set; } = new List<string>();
            public double LastUpdatedAt { get; set; } = 0f;
        }

        public class PlayerRaidHistory {
            public double NextRaidableTime { get; set; }
            public Dictionary<string, double> LastRaidByName { get; set; }
        }

        public class RaidConfiguration {
            // Schema stamp, same contract as NemesisVersion: a file whose value is missing (reads as 0) or does
            // not match RaidsData.DefaultConfiguration.RaidVersion is backed up and reset to the defaults on load.
            public int RaidVersion { get; set; }
            public GlobalRaidSettings GlobalSettings { get; set; } = new GlobalRaidSettings();
            public List<RaidDefinition> Raids { get; set; } = new List<RaidDefinition>();
        }

        // These initializers are what a file without the line means. OmitDefaults left every one of them out of the
        // files already on servers, so they must stay the values those files were written at. What a new file ships
        // with is set in RaidsData.DefaultConfiguration and differs on purpose: changing an initializer here would
        // silently move every existing server, and for RaidCreatureDensity would mislabel the counts its file holds.
        public class GlobalRaidSettings {
            [DefaultValue(false)]
            public bool DisableAllRaids { get; set; } = false;
            [DefaultValue(true)]
            public bool PlayerBasedRaids { get; set; } = true;
            [DefaultValue(1f)]
            public float GlobalRaidIntervalScalar { get; set; } = 1f;
            [DefaultValue(1f)]
            public float GlobalRaidChanceScalar { get; set; } = 1f;
            // How crowded every raid in this file is, 1 (vanilla sized) to 6 (not meant to be survivable),
            // 3 being the numbers the shipped raids are written with (new files ship them at 2). This is a record of where the Spawns
            // entries below already sit, not a runtime multiplier: the quick configure panel rewrites each
            // entry's SpawnGroupSize and MaxSpawned when the density moves and stamps the new value here, so
            // the next move scales from the file as written (counts still as shipped, from the designed ones)
            // rather than compounding on the last one.
            [DefaultValue(3)]
            public int RaidCreatureDensity { get; set; } = 3;
            // Seconds a raid stays active once its Duration has elapsed, so players can finish off what it spawned;
            // killing the last of them ends it at once. Raids with RaidActiveTillDefeated use
            // RaidActiveTillDefeatedMaxSeconds instead. 0 ends a raid as soon as its Duration elapses.
            [DefaultValue(30)]
            public int PauseBeforeCompleted { get; set; } = 30;
        }

        public class NetworkRaidRequest {
            public SerializableVector3 RaidPostion { get; set; } = Vector3.zero;
            public RaidDefinition Raid { get; set; }
        }

        // ------------------------------------------------------------------------------------------
        // Location Reset
        // ------------------------------------------------------------------------------------------

        // What to do when a protected object is found inside a reset radius.
        public enum ProtectionAction {
            // Abort the reset for this target and re-stamp its timer. Safest.
            Block = 0,
            // Keep the object, reset everything else around it.
            Preserve = 1,
            // Treat the object as ordinary resettable content.
            Ignore = 2,
        }

        // Categories of player-owned object the protection scan recognises. Detection runs against
        // unloaded ZDOs so a rejected zone never has to be loaded.
        public enum ProtectionCategory {
            PlayerBuiltPiece = 0,
            Tombstone = 1,
            Ward = 2,
            Portal = 3,
            Bed = 4,
            Container = 5,
            TamedCreature = 6,
            DroppedItem = 7,
            // Not a kind of object but a zone check: the chunk lies inside the vanilla PlayerBase
            // EffectArea of a piece a player built -- the area that stops monsters spawning. Shares
            // PlayerBuiltPiece's ignore list, so clutter written off there projects no base either.
            PlayerBaseEffect = 8,
        }

        // How much of a location gets reset.
        public enum LocationResetMode {
            // Clear + regenerate the location, then reset terrain if configured.
            Full = 0,
            // Only reset terrain in the radius; never touch the location's objects. Boss altars.
            TerrainOnly = 1,
        }

        // What one protection category does, plus the prefabs exempt from it.
        //
        // Serialized in two interchangeable shapes (see ProtectionRuleYamlConverter):
        //
        //   PlayerBuiltPiece: Block              # shorthand, the only shape before Ignored existed
        //
        //   PlayerBuiltPiece:                    # expanded
        //     Action: Block
        //     Ignored:
        //     - fire_pit
        //
        // The shorthand is what every existing config on disk contains, so it has to keep working.
        public class ProtectionRule {
            [DefaultValue(ProtectionAction.Block)]
            public ProtectionAction Action { get; set; } = ProtectionAction.Block;
            // Prefabs exempt from THIS category: they neither block a chunk from resetting nor survive
            // a regeneration. The exemption is per-category, so listing a prefab under PlayerBuiltPiece
            // cannot accidentally make it ignorable as a Tombstone -- and it only reaches objects that
            // classify as that category in the first place, which for a player category means they
            // carry a creator. A world-generated copy of an ignored prefab was never protected as
            // player property and is not exposed by the listing.
            public List<string> Ignored { get; set; }

            public ProtectionRule() { }
            public ProtectionRule(ProtectionAction action) { Action = action; }

            // The protection scan sees prefab hashes, not names, and runs against every ZDO in every
            // candidate chunk, so the name list is resolved to hashes once per rule object. A config
            // reload builds fresh rules, so this never goes stale.
            private HashSet<int> ignoredHashes;

            internal bool IgnoresHash(int prefabHash) {
                if (Ignored == null || Ignored.Count == 0) { return false; }
                if (ignoredHashes == null) {
                    ignoredHashes = new HashSet<int>();
                    for (int i = 0; i < Ignored.Count; i++) {
                        if (string.IsNullOrWhiteSpace(Ignored[i])) { continue; }
                        ignoredHashes.Add(Ignored[i].Trim().GetStableHashCode());
                    }
                }
                return ignoredHashes.Contains(prefabHash);
            }
        }

        // Lets a ProtectionRule be written and read as either a bare action scalar or a full mapping.
        // Without this, adding Ignored would be a breaking schema change: the deserializer has no
        // IgnoreUnmatchedProperties, so every existing `PlayerBuiltPiece: Block` would throw and the
        // whole file would be rejected.
        public class ProtectionRuleYamlConverter : YamlDotNet.Serialization.IYamlTypeConverter {
            public bool Accepts(Type type) { return type == typeof(ProtectionRule); }

            public object ReadYaml(YamlDotNet.Core.IParser parser, Type type, ObjectDeserializer rootDeserializer) {
                // Shorthand: PlayerBuiltPiece: Block
                if (parser.Accept<YamlDotNet.Core.Events.Scalar>(out YamlDotNet.Core.Events.Scalar scalar)) {
                    parser.MoveNext();
                    ProtectionAction parsed = ProtectionAction.Block;
                    if (Enum.TryParse(scalar.Value, true, out ProtectionAction fromScalar)) { parsed = fromScalar; }
                    return new ProtectionRule(parsed);
                }

                ProtectionRule rule = new ProtectionRule();
                parser.Consume<YamlDotNet.Core.Events.MappingStart>();
                while (parser.TryConsume<YamlDotNet.Core.Events.Scalar>(out YamlDotNet.Core.Events.Scalar key)) {
                    if (string.Equals(key.Value, "Action", StringComparison.OrdinalIgnoreCase)) {
                        YamlDotNet.Core.Events.Scalar value = parser.Consume<YamlDotNet.Core.Events.Scalar>();
                        if (Enum.TryParse(value.Value, true, out ProtectionAction action)) { rule.Action = action; }
                        continue;
                    }
                    if (string.Equals(key.Value, "Ignored", StringComparison.OrdinalIgnoreCase)) {
                        rule.Ignored = new List<string>();
                        parser.Consume<YamlDotNet.Core.Events.SequenceStart>();
                        while (parser.TryConsume<YamlDotNet.Core.Events.Scalar>(out YamlDotNet.Core.Events.Scalar item)) {
                            if (string.IsNullOrWhiteSpace(item.Value) == false) { rule.Ignored.Add(item.Value.Trim()); }
                        }
                        parser.Consume<YamlDotNet.Core.Events.SequenceEnd>();
                        continue;
                    }
                    // Unknown key: skip whatever it holds rather than throwing, so a typo costs one
                    // setting instead of the entire config file.
                    parser.SkipThisAndNestedEvents();
                }
                parser.Consume<YamlDotNet.Core.Events.MappingEnd>();
                return rule;
            }

            public void WriteYaml(YamlDotNet.Core.IEmitter emitter, object value, Type type, ObjectSerializer serializer) {
                ProtectionRule rule = value as ProtectionRule ?? new ProtectionRule();
                // Collapse back to the shorthand when there is nothing extra to say, so generated files
                // stay as readable as they were before this existed.
                if (rule.Ignored == null || rule.Ignored.Count == 0) {
                    emitter.Emit(new YamlDotNet.Core.Events.Scalar(rule.Action.ToString()));
                    return;
                }
                emitter.Emit(new YamlDotNet.Core.Events.MappingStart());
                emitter.Emit(new YamlDotNet.Core.Events.Scalar("Action"));
                emitter.Emit(new YamlDotNet.Core.Events.Scalar(rule.Action.ToString()));
                emitter.Emit(new YamlDotNet.Core.Events.Scalar("Ignored"));
                emitter.Emit(new YamlDotNet.Core.Events.SequenceStart(null, null, false, YamlDotNet.Core.Events.SequenceStyle.Block));
                for (int i = 0; i < rule.Ignored.Count; i++) {
                    emitter.Emit(new YamlDotNet.Core.Events.Scalar(rule.Ignored[i]));
                }
                emitter.Emit(new YamlDotNet.Core.Events.SequenceEnd());
                emitter.Emit(new YamlDotNet.Core.Events.MappingEnd());
            }
        }

        // A named set of reset targets that share settings, and the primary way this feature is
        // configured.
        //
        // A group both ENABLES its members and gives them their timers, and stands on its own: a
        // member resolves whether or not Locations/Vegetation carries a key for it. That is what lets
        // the generated config ship with those lists empty instead of one key per prefab in the world
        // (300+ of them, in registration order), where "all ore on a 48h timer" meant hunting down
        // eight scattered keys and editing each. Null fields fall through to Defaults exactly as a
        // per-entry value does, and an explicit per-entry value still wins over the group.
        public class LocationResetGroup {
            // Nullable on purpose. A plain bool with [DefaultValue(true)] would be OMITTED from the
            // generated file whenever it is true, hiding the switch from anyone who never reads the
            // docs; a plain bool without the attribute would omit `false` instead and silently
            // re-enable a disabled group on the next rewrite. Nullable serializes both states, and
            // absent still means enabled.
            public bool? Enabled { get; set; } = true;
            public float? ResetHours { get; set; }
            // A cron expression, as an alternative to ResetHours. See CronSchedule. Where a single
            // level sets both, the schedule wins; the two are resolved as one unit, so a per-entry
            // ResetHours still overrides a group's ResetSchedule.
            [DefaultValue(null)]
            public string ResetSchedule { get; set; } = null;
            public bool? ResetTerrain { get; set; }
            public float? TerrainRadius { get; set; }
            public float? ExtraTerrainRadius { get; set; }
            public Dictionary<ProtectionCategory, ProtectionRule> Protection { get; set; }

            // Optional distance scope, in metres from the same centre DistanceBands measure from.
            // MaxDistance 0 = no outer limit. A scoped group applies only to chunks inside the range;
            // outside it, its members fall through to whatever unscoped group covers them, so
            // "flint every 6h within 3000m" does not stop flint resetting everywhere else.
            public float? MinDistance { get; set; }
            public float? MaxDistance { get; set; }

            // Prefab names, or a category token ($Mineable / $Pickable) that expands to everything the
            // world places carrying that component. A named member can be any prefab at all; a token
            // deliberately reaches no further than the placement lists. Names that match nothing are
            // warned about at config load, never fatal.
            public List<string> Members { get; set; } = new List<string>();
        }

        // One concentric band measured from the reset centre. Outer = 0 means "no outer limit", the
        // same 0-as-sentinel convention LocationResetEntry.TerrainRadius already uses.
        public class LocationResetBand {
            [DefaultValue(0f)]
            public float Inner { get; set; } = 0f;
            [DefaultValue(0f)]
            public float Outer { get; set; } = 0f;
            // Scales every reset timer inside this band. 0 excludes the band from the sweep entirely.
            [DefaultValue(1f)]
            public float Multiplier { get; set; } = 1f;
        }

        public class LocationResetConfiguration {
            // Nullable for the same reason LocationResetGroup.Enabled is: a plain bool would be
            // omitted from the generated file at its default and leave the master switch invisible in
            // a file whose entire header talks about turning it on. Absent means off here -- this one
            // has to fail closed. Read it through LocationResetData.ConfigEnabled.
            public bool? Enabled { get; set; } = false;
            // Metres from a zone centre within which a player's presence defers the in-place refresh
            // and vegetation regrowth of that zone. Locations have their own rule, below.
            [DefaultValue(256f)]
            public float PlayerSafeRadius { get; set; } = 256f;
            // Metres from a location within which a player on the surface holds back the reset of its
            // surface. A player inside a dungeon holds back only that dungeon's interior.
            [DefaultValue(120f)]
            public float LocationPlayerRadius { get; set; } = 120f;
            // First time a zone is seen, record its census and stamp it rather than resetting it.
            // Prevents a world-wide reset the moment the mod is installed.
            [DefaultValue(true)]
            public bool StampOnFirstSight { get; set; } = true;
            [DefaultValue(10f)]
            public float MaxZoneLoadWaitSeconds { get; set; } = 10f;

            // Null by default so an untouched section is omitted from the generated file rather than
            // written as `Throughput: {}`. Every value inside carries its own [DefaultValue], so a
            // present-but-all-default object would serialize as an empty mapping and read as noise.
            // Read them through LocationResetData.Throughput / .InPlaceRefresh, never directly.
            [DefaultValue(null)]
            public LocationResetThroughput Throughput { get; set; } = null;
            // Defaults deliberately stays non-null: its Protection block is real content admins need
            // to see and edit, not a section of hidden knobs.
            public LocationResetDefaults Defaults { get; set; } = new LocationResetDefaults();
            [DefaultValue(null)]
            public LocationResetInPlace InPlaceRefresh { get; set; } = null;

            // Per-prefab OVERRIDES. Reset groups stand on their own, so these only need an entry for a
            // prefab whose settings should differ from whatever group covers it (or for one no group
            // covers at all). Generated empty; sls-loc-dump writes the full catalogue.
            public Dictionary<string, LocationResetEntry> Locations { get; set; } = new Dictionary<string, LocationResetEntry>();
            public Dictionary<string, LocationResetEntry> Vegetation { get; set; } = new Dictionary<string, LocationResetEntry>();

            // Extra prefabs treated as protected regardless of category detection.
            [DefaultValue(null)]
            public List<string> ProtectedPrefabs { get; set; } = null;

            // Named groups of targets that share settings, so a whole set can be enabled and timed in
            // one block instead of editing hundreds of individual entries.
            public Dictionary<string, LocationResetGroup> ResetGroups { get; set; } = new Dictionary<string, LocationResetGroup>();

            // Per-biome rate multiplier applied on top of each target's own ResetHours. Biome.All is
            // the fallback for biomes not listed, matching the CreatureLevelSettings.BiomeConfiguration
            // convention. 0 excludes a biome from the sweep entirely.
            public Dictionary<Heightmap.Biome, float> BiomeRates { get; set; } = new Dictionary<Heightmap.Biome, float>();

            // Concentric bands measured from the reset centre, evaluated in order; the first band
            // containing a chunk wins. A chunk matching no band is unaffected (rate 1.0), so a partial
            // list never accidentally disables the rest of the world.
            [DefaultValue(null)]
            public List<LocationResetBand> DistanceBands { get; set; } = null;
        }

        public class LocationResetThroughput {
            // Primary throttle. Work is processed until this much frame time is spent, then yields.
            // Self-tunes to the hardware rather than fixing a zone count.
            [DefaultValue(4f)]
            public float SweepBudgetMillisecondsPerFrame { get; set; } = 4f;
            // Fast lane: pure ZDO refresh, no zone loading.
            [DefaultValue(200)]
            public int MaxZonesPerSecondFastLane { get; set; } = 200;
            // Slow lane: requires poke-loading the zone for a live Heightmap and colliders.
            [DefaultValue(2)]
            public int MaxZonesPerSecondSlowLane { get; set; } = 2;
            // If the server's average frame time exceeds this, halve the budget next tick.
            [DefaultValue(50f)]
            public float AdaptiveBackoffFrameMs { get; set; } = 50f;
            // A true restore grows a chunk by exactly what was missing and came back. Growth past that
            // counts towards the cumulative drift figure, and above this tolerance is reported in the
            // log, but does not defer the zone -- the reset itself completed, and suppressing the
            // zone's bookkeeping over a drift reading is what previously left its census permanently
            // stale.
            [DefaultValue(0)]
            public int ZdoGrowthTolerance { get; set; } = 0;
        }

        public class LocationResetDefaults {
            [DefaultValue(72f)]
            public float ResetHours { get; set; } = 72f;
            // Fallback cron expression for every target that sets neither ResetHours nor
            // ResetSchedule of its own. Null (the default) leaves everything on ResetHours.
            [DefaultValue(null)]
            public string ResetSchedule { get; set; } = null;
            [DefaultValue(false)]
            public bool ResetTerrain { get; set; } = false;
            // 0 = use the location's own m_exteriorRadius.
            [DefaultValue(0f)]
            public float TerrainRadius { get; set; } = 0f;
            // Metres of terrain reset BEYOND the radius above, for the ramps and moats players dig
            // around the OUTSIDE of a dungeon. Additive, and clamped at reset time.
            [DefaultValue(0f)]
            public float ExtraTerrainRadius { get; set; } = 0f;
            // How far from a chunk's centre a player build has to be before it stops protecting that
            // chunk's in-place refresh and vegetation, in metres. The scan always reads the chunk and
            // its 8 neighbours, so 96m is the most it can ever see and anything at or above that means
            // "the whole 3x3 block blocks". Locations are judged by LocationBuffer instead.
            [DefaultValue(48f)]
            public float ProtectionRadius { get; set; } = 48f;
            // Metres beyond everything a location reset touches -- its radius, its reset terrain and
            // any of its own objects standing further out -- within which a blocking player object
            // holds back the reset of that location's surface.
            [DefaultValue(10f)]
            public float LocationBuffer { get; set; } = 10f;
            public Dictionary<ProtectionCategory, ProtectionRule> Protection { get; set; } = DefaultProtection();

            public static Dictionary<ProtectionCategory, ProtectionRule> DefaultProtection() {
                return new Dictionary<ProtectionCategory, ProtectionRule>() {
                    // fire_pit ships ignored: abandoned campfires are the single most common reason a
                    // chunk never resets. The protection scan covers a chunk AND its 8 neighbours, so
                    // one forgotten campfire can freeze a crypt three chunks away indefinitely.
                    { ProtectionCategory.PlayerBuiltPiece, new ProtectionRule(ProtectionAction.Block) {
                        Ignored = new List<string>() { "fire_pit" },
                    } },
                    { ProtectionCategory.Tombstone, new ProtectionRule(ProtectionAction.Block) },
                    { ProtectionCategory.Ward, new ProtectionRule(ProtectionAction.Block) },
                    { ProtectionCategory.Portal, new ProtectionRule(ProtectionAction.Block) },
                    { ProtectionCategory.Bed, new ProtectionRule(ProtectionAction.Block) },
                    { ProtectionCategory.Container, new ProtectionRule(ProtectionAction.Block) },
                    { ProtectionCategory.TamedCreature, new ProtectionRule(ProtectionAction.Block) },
                    { ProtectionCategory.DroppedItem, new ProtectionRule(ProtectionAction.Preserve) },
                    { ProtectionCategory.PlayerBaseEffect, new ProtectionRule(ProtectionAction.Block) },
                };
            }
        }

        // Tier 1: in-place ZDO state refresh. Never destroys anything and never loads a zone.
        public class LocationResetInPlace {
            [DefaultValue(true)]
            public bool Pickables { get; set; } = true;
            [DefaultValue(true)]
            public bool MineRocks { get; set; } = true;
            // Re-roll a container's default loot by clearing addedDefaultItems. Only ever applied to
            // containers with no creator. Off by default: it is the one refresh that grants new items.
            [DefaultValue(false)]
            public bool ContainerDefaultLoot { get; set; } = false;
        }

        // One configurable location or vegetation target. Null-valued members fall back to Defaults.
        public class LocationResetEntry {
            [DefaultValue(false)]
            public bool Enabled { get; set; } = false;
            // Hours of real time between resets. Null = use the group's, then Defaults.ResetHours.
            public float? ResetHours { get; set; }
            // A cron expression, as an alternative to ResetHours. See CronSchedule. Setting either
            // one here takes this target off whatever its group says about timing.
            [DefaultValue(null)]
            public string ResetSchedule { get; set; } = null;
            [DefaultValue(LocationResetMode.Full)]
            public LocationResetMode Mode { get; set; } = LocationResetMode.Full;
            public bool? ResetTerrain { get; set; }
            public float? TerrainRadius { get; set; }
            // Locations only: metres of terrain reset beyond the location's own radius. Null = use
            // Defaults.ExtraTerrainRadius.
            public float? ExtraTerrainRadius { get; set; }
            // Locations only. Setting this false on a location that HAS an interior skips that
            // location entirely rather than resetting only its surface, because Valheim's own
            // SpawnLocation always re-runs DungeonGenerator.Generate -- so a half reset would stack a
            // fresh interior on the old one every single cycle. Terrain is still handled per
            // ResetTerrain. On a location with no interior this does nothing.
            [DefaultValue(true)]
            public bool ResetInterior { get; set; } = true;
            // Overrides for individual protection categories; unset categories use Defaults.Protection.
            public Dictionary<ProtectionCategory, ProtectionRule> Protection { get; set; }
        }

        // Sent server -> a client so that client instantiates and owns the dormant Nemesis remote-boss
        // placeholder (mirrors EpicLoot's client-owned AdventureSpawnController). A dedicated server can't
        // own/drive the placeholder itself (no local player, so its ZNetScene never loads that area), so it
        // delegates instantiation to the nearest ready peer. See NemesisRemoteSpawnControl.PlaceSpawner.
        public class NemesisRemotePlacementRequest {
            public NemesisMiniboss Boss { get; set; }
            public int Biome { get; set; }
            public string PinId { get; set; }
            public string BossName { get; set; }
            public SerializableVector3 PlacePos { get; set; } = Vector3.zero;
        }

        [Serializable]
        public class RaidDefinition {
            public string Name { get; set; }
            [DefaultValue(true)]
            public bool Enabled { get; set; } = true;
            [DefaultValue(60f)]
            public float Duration { get; set; } = 60f;
            // Off unless a raid sets it: after its Duration a raid waits GlobalSettings.PauseBeforeCompleted for its
            // creatures to die. On, it waits for them for up to RaidActiveTillDefeatedMaxSeconds from the main .cfg.
            // Files written while this defaulted to true omit it, so those raids now read false too.
            [DefaultValue(false)]
            public bool RaidActiveTillDefeated { get; set; } = false;
            [DefaultValue(12)]
            public int SpawnPoints { get; set; } = 12;
            // Written files omit this while it sits at the default, so raising the default reaches existing
            // RaidSettings.yaml files without a RaidVersion reset; only a hand-set cooldown keeps its value.
            [DefaultValue(240f)]
            public float RaidCoolDownMinutes { get; set; } = 240f;
            public RaidActivation Activation { get; set; } = new RaidActivation();
            public List<RaidSpawnEntry> Spawns { get; set; } = new List<RaidSpawnEntry>();
            [DefaultValue(96f)]
            public float EventRange { get; set; } = 96f;
            [DefaultValue("")]
            public string StartMessage { get; set; } = "";
            [DefaultValue("")]
            public string EndMessage { get; set; } = "";
            [DefaultValue(Environment.Clear)]
            public Environment ForceEnvironment { get; set; } = Environment.Clear;
            [DefaultValue(Music.Zcombat)]
            public Music ForceMusic { get; set; } = Music.Zcombat;

            public RandomEvent ToRaid(Vector3 position) {
                RandomEvent raid = new RandomEvent {
                    m_name = Name,
                    m_duration = Duration
                };
                if (Activation != null) {
                    if (Activation.RequiredGlobalKeys != null) {
                        raid.m_requiredGlobalKeys = Activation.RequiredGlobalKeys;
                    }
                    if (Activation.NotRequiredGlobalKeys != null) {
                        raid.m_notRequiredGlobalKeys = Activation.NotRequiredGlobalKeys;
                    }
                    if (Activation.RequiredPlayerKeys != null) {
                        raid.m_altRequiredPlayerKeysAll = Activation.RequiredPlayerKeys;
                    }
                    if (Activation.NotRequiredPlayerKeys != null) {
                        raid.m_altNotRequiredPlayerKeys = Activation.NotRequiredPlayerKeys;
                    }
                    if (Activation.AnyRequiredPlayerKeys != null) {
                        raid.m_altRequiredPlayerKeysAny = Activation.AnyRequiredPlayerKeys;
                    }

                    raid.m_standaloneChance = Activation.Chance;
                    raid.m_standaloneInterval = 100f;
                    raid.m_pauseIfNoPlayerInArea = Activation.PauseIfNoPlayerInArea;
                    raid.m_nearBaseOnly = Activation.NearBaseOnly;
                }
                raid.m_spawnerDelay = 0f;
                raid.m_eventRange = EventRange;
                raid.m_startMessage = Localization.instance.Localize(StartMessage);
                raid.m_endMessage = Localization.instance.Localize(EndMessage);
                raid.m_forceEnvironment = ForceEnvironment.ToString();
                raid.m_biome = BiomeLookup.AtPosition(position);
                raid.m_forceMusic = VanillaMusicName(ForceMusic);
                raid.m_random = true;
                raid.m_time = 0; // This is used to track event times
                raid.m_pos = position;

                return raid;
            }
        }

        [Serializable]
        public class RaidActivation {
            public List<Heightmap.Biome> Biomes { get; set; }
            // Was [DefaultValue(true)] against a false initializer, which inverted it: a written
            // "NearBaseOnly: true" was dropped on the next rewrite and came back false, and every raid
            // block carried a pointless "NearBaseOnly: false".
            [DefaultValue(false)]
            public bool NearBaseOnly { get; set; } = false;
            [DefaultValue(true)]
            public bool PauseIfNoPlayerInArea { get; set; } = true;
            [DefaultValue(100f)]
            public float Chance { get; set; } = 100f;
            public List<string> RequiredGlobalKeys { get; set; }
            public List<string> NotRequiredGlobalKeys { get; set; }
            public List<string> RequiredPlayerKeys { get; set; }
            public List<string> NotRequiredPlayerKeys { get; set; }
            public List<string> AnyRequiredPlayerKeys { get; set; }
        }

        [Serializable]
        public class RaidSpawnEntry {
            public string PrefabName { get; set; }
            // The attribute MUST match the initializer. The serializer runs OmitDefaults (YamlFormat.cs), so a
            // mismatch makes the round-trip lossy: with the pair on Alerted, every shipped raid's HuntPlayer was
            // written out and read back as Alerted, silently downgrading every raid. Files written before the
            // attribute existed have no CreatureAI key at all and land on whatever this says.
            [DefaultValue(AI.HuntPlayer)]
            public AI CreatureAI { get; set; } = AI.HuntPlayer;
            // Raised 30% from 10 in 1.14.0 along with every shipped raid, so creatures pile up a little slower.
            // A file written before then omits this key for any entry that sat at the old default, so those
            // entries pick the new pace up too; explicit values are kept as written.
            [DefaultValue(13f)]
            public float SpawnInterval { get; set; } = 13f;
            [DefaultValue(100f)]
            public float SpawnChance { get; set; } = 100f;
            [DefaultValue(0f)]
            public float InitalSpawnDelay { get; set; } = 0f;
            [DefaultValue(0)]
            public int MaxSpawned { get; set; } = 0;
            [DefaultValue(0)]
            public int MaxSpawnTriggers { get; set; } = 0;
            [DefaultValue(1)]
            public int SpawnGroupSize { get; set; } = 1;
            [DefaultValue(Character.Faction.TrainingDummy)]
            public Character.Faction Faction { get; set; } = Character.Faction.TrainingDummy;
            [DefaultValue(1)]
            public int LevelMin { get; set; } = 1;
            // 0 = no raid-specific cap: RaidRunner uses the MaxLevel setting instead. A constant, so [DefaultValue] can
            // match it for OmitDefaults; initializing from ValConfig.MaxLevel froze whatever MaxLevel was at parse time.
            [DefaultValue(0)]
            public int LevelMax { get; set; } = 0;
            [DefaultValue(true)]
            public bool UseRaidLevelSystem { get; set; } = true;
            public Dictionary<string, ModifierType> RequiredModifiers { get; set; } = null;
            public List<string> ModifiersNotAllowed { get; set; } = null;
            // This spawn's own values for modifiers its creatures carry or may roll, by modifier name: BasePower,
            // PerlevelPower and Config entries in place of the Modifiers.yaml ones. See ModifierConfigOverride.
            [DefaultValue(null)]
            public Dictionary<string, ModifierConfigOverride> ModifierOverrides { get; set; } = null;
            [DefaultValue(null)]
            public SortedDictionary<int, float> CustomCreatureLevelUpChance { get; set; } = null;
            [DefaultValue(null)]
            public List<LevelGenerator> LevelupGenerators { get; set; } = null;
            [DefaultValue(null)]
            public List<string> LevelupGeneratorRefs { get; set; } = null;
        }

        [Serializable]
        public class RaidMonitor {
            public RaidSpawnEntry RaidSpawnDef { get; set; }
            public double NextSpawn { get; set; } = 0;
            [DefaultValue(0)]
            public int TriggerCount { get; set; } = 0;
            public List<string> SpawnedCreatures { get; set; } = new List<string>();

            public List<ZDOID> GetSpawnedZDOIDs() {
                List<ZDOID> connected = new List<ZDOID>();
                foreach(var creature in SpawnedCreatures) {
                    var parts = creature.Split(':');
                    connected.Add(new ZDOID(long.Parse(parts[0]), uint.Parse(parts[1])));
                }
                return connected;
            }

            public void StoreZDOIDS(List<ZDOID> connected) {
                SpawnedCreatures.Clear();
                foreach (var creature in connected) {
                    SpawnedCreatures.Add(creature.ToString());
                }
            }
        }

        public class NemesisConfiguration {
            public int NemesisVersion { get; set; }
            [DefaultValue(10f)]
            public float NemesisActionCooldownSeconds { get; set; } = 10f;
            [DefaultValue(300f)]
            public float NemesisInfluenceRadius { get; set; } = 300f;
            [DefaultValue(20f)]
            public float NemesisMinSpawnDistance { get; set; } = 20f;
            [DefaultValue(true)]
            public bool CreateMinibossFromPlayerKiller { get; set; } = true;
            [DefaultValue(true)]
            public bool CreationRemovesSourceCreature { get; set; } = true;
            [DefaultValue(0.1f)]
            public float NemesisBossChance { get; set; } = 0.1f;
            [DefaultValue(0.40f)]
            public float NemesisBossMaxLevelBonus { get; set; } = 0.40f;
            [DefaultValue(0.20f)]
            public float NemesisBossMinLevelBonus { get; set; } = 0.20f;

            public NemesisScore ScoreSystem { get; set; } = new NemesisScore();
            public NemesisGaurenteedChanges GaurenteedChanges { get; set; } = new NemesisGaurenteedChanges();
            public NemesisChanceChanges ChanceChanges { get; set; } = new NemesisChanceChanges();
            public List<NemesisMiniboss> AvailableMiniBosses { get; set; } = new List<NemesisMiniboss>();
            public Dictionary<Heightmap.Biome, List<NemesisMinion>> NemesisMinionTemplatesByBiome = new Dictionary<Heightmap.Biome, List<NemesisMinion>>();

            [Description("Global keys the world must have, or must not have, before a biome's Nemesis minibosses can be picked. Covers the ones made from player killers and BossCandidatesByBiome, for remote spawns and SpawnMiniboss events alike. All covers every biome without its own entry.")]
            public Dictionary<Heightmap.Biome, NemesisKeyRequirements> MinibossKeysByBiome { get; set; }

            [Description("Server-driven ambient remote spawning of Nemesis minibosses across the world.")]
            public RemoteNemesisSpawnSettings RemoteSpawning { get; set; } = new RemoteNemesisSpawnSettings();

            [Description("Biome-keyed extra loot granted to remotely-spawned Nemesis bosses (their minions keep their normal drops). Merged onto the boss's per-instance loot table.")]
            public Dictionary<Heightmap.Biome, List<ExtendedCharacterDrop>> NemesisBossLootTables { get; set; } = new Dictionary<Heightmap.Biome, List<ExtendedCharacterDrop>>();
        }

        public class RemoteNemesisSpawnSettings {
            [Description("Enables remote spawning. Also gated by the 'EnableNemesisRemoteSpawning' server config.")]
            [DefaultValue(true)]
            public bool Enabled { get; set; } = true;

            [Description("Minutes between server checks that scout and place remote bosses.")]
            [DefaultValue(30f)]
            public float CheckIntervalMinutes { get; set; } = 30f;

            [Description("Maximum number of new remote bosses that can be placed in a single interval.")]
            [DefaultValue(3)]
            public int MaxSpawnsPerInterval { get; set; } = 3;

            [Description("Maximum number of live remote bosses server-wide across all biomes.")]
            [DefaultValue(10)]
            public int MaxConcurrentTotal { get; set; } = 10;

            [Description("How many live remote bosses each biome keeps: the spawner places more until a biome reaches its number. A biome left out gets none.")]
            public Dictionary<Heightmap.Biome, int> MaxConcurrentPerBiome { get; set; }

            // Retired: MaxConcurrentPerBiome is now the number each biome is filled to. Still accepted because the
            // deserializer rejects unknown keys, and used only by a file that has no MaxConcurrentPerBiome, which
            // would otherwise get no remote bosses at all. The getter returns null so OmitDefaults never writes it back.
            public Dictionary<Heightmap.Biome, int> TargetPerBiome {
                get => null;
                set { if (MaxConcurrentPerBiome == null) { MaxConcurrentPerBiome = value; } }
            }

            [Description("Distance band from the world center (Min, Max in metres; Max 0 is the world edge) that a biome's remote bosses are placed in. A biome without an entry can have them anywhere it is found.")]
            public Dictionary<Heightmap.Biome, BiomeSpawnRadius> BiomeRadiusRanges { get; set; }

            [Description("NemesisSpawn boss archetypes generated per biome when the AvailableMiniBosses pool has no biome-appropriate entry. Weighted by SelectionWeight; level comes from ForcedLevel/LevelupGenerators.")]
            public Dictionary<Heightmap.Biome, List<NemesisSpawn>> BossCandidatesByBiome { get; set; }

            [Description("Show a map pin at each remote boss location.")]
            [DefaultValue(true)]
            public bool ShowMapPin { get; set; } = true;

            [Description("Radius (meters) of the red circular EventArea overlay drawn under each boss pin.")]
            [DefaultValue(60f)]
            public float MapPinAreaRadius { get; set; } = 60f;

            [Description("Name of the pin sprite in the embedded asset bundle. Empty uses the fallback vanilla pin type.")]
            [DefaultValue("")]
            public string MapPinSpriteAsset { get; set; } = "";

            [Description("Vanilla pin type used when no custom sprite is configured or the sprite is missing.")]
            [DefaultValue(Minimap.PinType.Boss)]
            public Minimap.PinType FallbackPinType { get; set; } = Minimap.PinType.Boss;

            [Description("Label the map pin with the boss name.")]
            [DefaultValue(true)]
            public bool PinShowsBossName { get; set; } = true;

            [Description("Remote bosses hunt the nearest player once they materialize, the way their minions do, instead of only standing alerted. Off: each boss uses the CreatureAI of its BossCandidatesByBiome entry.")]
            [DefaultValue(true)]
            public bool BossesHuntPlayers { get; set; } = true;
        }

        public class NemesisKeyRequirements {
            public List<string> RequiredGlobalKeys { get; set; }
            public List<string> NotRequiredGlobalKeys { get; set; }
        }

        public class BiomeSpawnRadius {
            public float Min { get; set; }
            public float Max { get; set; }
        }

        public class NemesisMinion {
            public string PrefabName { get; set; }
            public int MinAmount { get; set; }
            public int MaxAmount { get; set; }
            public Dictionary<CreatureBaseAttribute, float> CreatureBaseValueModifiers { get; set; }
            public Dictionary<CreaturePerLevelAttribute, float> CreaturePerLevelValueModifiers { get; set; }
            // As on NemesisSpawn.
            [DefaultValue(null)]
            public Dictionary<string, ModifierConfigOverride> ModifierOverrides { get; set; } = null;
        }

        public class NemesisChanceChanges {
           public Dictionary<string, NemesisChanceEntry> CreatureOps { get; set; } = new Dictionary<string, NemesisChanceEntry>();
        }

        public class NemesisChanceEntry {
            public List<string> RequiredGlobalKeys { get; set; }
            public List<string> NotRequiredGlobalKeys { get; set; }
            public List<string> RequiredPrivateKeys { get; set; }
            [DefaultValue(true)]
            public bool Enabled { get; set; } = true;
            [DefaultValue(0.5f)]
            public float Chance { get; set; } = 0.5f;
            [DefaultValue(0)]
            public int LevelBonus { get; set; } = 0;
            public List<Heightmap.Biome> DeniedBiomes { get; set; } = new List<Heightmap.Biome>() { Heightmap.Biome.None };
            public List<Heightmap.Biome> AllowedBiomes { get; set; } = new List<Heightmap.Biome>() { };
            [DefaultValue(0f)]
            public float ScoreThreshold { get; set; } = 0f;
            public NemesisAction Action { get; set; } = NemesisAction.ChangeLevel;
            [DefaultValue(0f)]
            public float ScoreChange { get; set; } = 0f;
            public float ExtraCooldownSeconds { get; set; } = 0f;
            public List<NemesisSpawn> SpawnConfig { get; set; }
            public NemesisPlayerStateRequirements PlayerReqs { get; set; }
        }

        public class NemesisPlayerStateRequirements {
            [DefaultValue(Heightmap.Biome.None)]
            public Heightmap.Biome PlayerCurrentBiome { get; set; } = Heightmap.Biome.None;
            [DefaultValue(0)]
            public int MinBiomeHistory { get; set; } = 0;
            [DefaultValue(0f)]
            public float PlayerHealthPercentAbove { get; set; } = 0f;
            public float PlayerHealthPercentBelow { get; set; } = 0f;
        }

        public class NemesisSpawn {
            public string Prefab { get; set; }
            // Keep the attribute and the initializer in lockstep -- see the note on RaidSpawnEntry.CreatureAI.
            [DefaultValue(AI.HuntPlayer)]
            public AI CreatureAI { get; set; } = AI.HuntPlayer;
            [DefaultValue(0)]
            public int ForcedLevel { get; set; } = 0;
            [DefaultValue(null)]
            public List<LevelGenerator> LevelupGenerators { get; set; } = null;
            [DefaultValue(null)]
            public List<string> LevelupGeneratorRefs { get; set; } = null;
            [DefaultValue(false)]
            public bool DespawnIfNotAlerted { get; set; } = false;
            [DefaultValue(false)]
            public bool IsBoss { get; set; } = false;
            // Gates a boss (BossCandidatesByBiome, or the BossSpawn of an AvailableMiniBosses entry) when one is picked, and a
            // SpawnConfig entry when its event fires. Not read on minions, which come with their boss.
            [DefaultValue(null)]
            public List<string> RequiredGlobalKeys { get; set; } = null;
            [DefaultValue(null)]
            public List<string> NotRequiredGlobalKeys { get; set; } = null;
            // Relative weight when this spawn is used as a remote boss archetype in BossCandidatesByBiome.
            [DefaultValue(1f)]
            public float SelectionWeight { get; set; } = 1f;
            [DefaultValue(1)]
            public int SpawnGroupSize { get; set; } = 1;
            [DefaultValue("")]
            public string CustomName { get; set; } = "";
            [DefaultValue(Character.Faction.TrainingDummy)]
            public Character.Faction Faction { get; set; } = Character.Faction.TrainingDummy;
            [DefaultValue(null)]
            public Dictionary<string, ModifierType> RequiredModifiers { get; set; } = null;
            // This spawn's own values for modifiers its creatures carry or may roll, by modifier name: BasePower,
            // PerlevelPower and Config entries in place of the Modifiers.yaml ones. See ModifierConfigOverride.
            [DefaultValue(null)]
            public Dictionary<string, ModifierConfigOverride> ModifierOverrides { get; set; } = null;
            public Dictionary<CreatureBaseAttribute, float> CreatureBaseValueModifiers { get; set; }
            public Dictionary<CreaturePerLevelAttribute, float> CreaturePerLevelValueModifiers { get; set; }
            [DefaultValue(null)]
            public List<ExtendedCharacterDrop> CustomLoot { get; set; } = null;
        }

        public class NemesisMiniboss {
            public bool BossCreatedFromKillingPlayer { get; set; }
            public string KilledPlayerName { get; set; }
            public NemesisSpawn BossSpawn { get; set; }
            public List<NemesisSpawn> Minions { get; set; }
            public Heightmap.Biome Biome { get; set; }
        }

        public class NemesisGaurenteedChanges {
            [DefaultValue(true)]
            public bool FirstBossSetLevel { get; set; } = true;
            public int FirstBossLevel { get; set; } = 0;
        }

        // A shared world map pin marking a remote Nemesis boss location. Broadcast server -> clients.
        public class NemesisBossPin {
            public string Id { get; set; }
            public SerializableVector3 Position { get; set; }
            public Heightmap.Biome Biome { get; set; }
            public string Name { get; set; }
        }

        public class NemesisScore {
            // These three were mismatched: NeutralScore: 0 and MaxScore: 0 were being dropped on write and
            // read back as 600 and 1000.
            [DefaultValue(600f)]
            public float NeutralScore { get; set; } = 600f;
            [DefaultValue(0f)]
            public float MinScore { get; set; } = 0f;
            [DefaultValue(1000f)]
            public float MaxScore { get; set; } = 1000f;
            [DefaultValue(500f)]
            public float DeathScoreReduction { get; set; } = 500f;
            [DefaultValue(30f)]
            public float DecayPerUpdate { get; set; } = 30f;
            [DefaultValue(30f)]
            public float ScoreIntervalSeconds { get; set; } = 30f;
            [DefaultValue(25f)]
            public float NearbyPlayerRadius { get; set; } = 25f;
            [DefaultValue(0.05f)]
            public float NearbyAveragingWeight { get; set; } = 0.05f;
            [DefaultValue(0.5f)]
            public float MeleeDamageDealtFactor { get; set; } = 0.5f;
            [DefaultValue(0.25f)]
            public float RangedDamageDealtFactor { get; set; } = 0.25f;
            [DefaultValue(0.3f)]
            public float MagicDamageDealtFactor { get; set; } = 0.3f;
            [DefaultValue(1f)]
            public float DamageTakenFactor { get; set; } = 1f;
            [DefaultValue(250f)]
            public float BossKillBonus { get; set; } = 250f;
            [DefaultValue(100f)]
            public float BossKillRadius { get; set; } = 100f;
            // int, not float: 5f.Equals(5) is false, so this was never omitted.
            [DefaultValue(5)]
            public int RecentBiomeHistoryLength { get; set; } = 5;
            [DefaultValue(3)]
            public int DamageScoreHistoryLength { get; set; } = 3;
        }

        [Serializable]
        public class ScoreData {
            public float DamageDealtMelee { get; set; } = 0f;
            public float DamageDealtRanged { get; set; } = 0f;
            public float DamageDealtMagic { get; set; } = 0f;
            public float DamageTaken { get; set; } = 0f;
            public int BossKills { get; set; } = 0;
            public Dictionary<string, int> BossKillsHistory { get; set; } = new Dictionary<string, int>();
            public double LastDeath { get; set; } = 0f;
            public List<DamageScoreData> DamageScoreHistory { get; set; } = new List<DamageScoreData>();
        }

        [Serializable]
        public class DamageScoreData {
            public float DamageDealtMelee { get; set; } = 0f;
            public float DamageDealtRanged { get; set; } = 0f;
            public float DamageDealtMagic { get; set; } = 0f;
            public float DamageTaken { get; set; } = 0f;
            public int BossKills { get; set; } = 0;
        }

        [Serializable]
        public class CharacterCacheEntry
        {
            public int Level { get; set; }
            public ZDO ZDO { get; set; } = null;
            public bool ShouldDelete { get; set; } = false;
            public string CreatureNameLocalizable { get; set; } = null;
            public string RefCreatureName { get; set; } = null;
            public ColorDef Colorization { get; set; } = null;
            public Heightmap.Biome Biome { get; set; }
            [DefaultValue(1f)]
            public float SpawnRateModifier { get; set; } = 1f;
            public bool RunOnceDone { get; set; } = false;
            public Dictionary<string, ModifierType> CreatureModifiers { get; set; } = new Dictionary<string, ModifierType>();
            public Dictionary<string, ModifierType> ModifiersRequired { get; set; } = null;
            public List<string> ModifiersNotAllowed { get; set; } = null;
            public Dictionary<DamageType, float> DamageRecievedModifiers { get; set; } = new Dictionary<DamageType, float>() {
                { DamageType.Blunt, 1f },
                { DamageType.Pierce, 1f },
                { DamageType.Slash, 1f },
                { DamageType.Fire, 1f },
                { DamageType.Frost, 1f },
                { DamageType.Lightning, 1f },
                { DamageType.Poison, 1f },
                { DamageType.Spirit, 1f },
                { DamageType.Chop, 1f },
                { DamageType.Pickaxe, 1f },
            };
            public Dictionary<CreatureBaseAttribute, float> CreatureBaseValueModifiers { get; set; } = new Dictionary<CreatureBaseAttribute, float>() {
                { CreatureBaseAttribute.BaseDamage, 1f },
                { CreatureBaseAttribute.BaseHealth, 1f },
                { CreatureBaseAttribute.Size, 1f },
                { CreatureBaseAttribute.Speed, 1f },
                { CreatureBaseAttribute.AttackSpeed, 1f },
            };
            public Dictionary<CreaturePerLevelAttribute, float> CreaturePerLevelValueModifiers { get; set; } = new Dictionary<CreaturePerLevelAttribute, float>() {
                { CreaturePerLevelAttribute.DamagePerLevel, 0f },
                { CreaturePerLevelAttribute.HealthPerLevel, 0f },
                { CreaturePerLevelAttribute.SizePerLevel, 0f },
                { CreaturePerLevelAttribute.SpeedPerLevel, 0f },
                { CreaturePerLevelAttribute.AttackSpeedPerLevel, 0f },
            };
            public CreatureSpecificSetting CreatureSettings { get; set; } = null;
            public Dictionary<DamageType, float> CreatureDamageBonus { get; set; } = new Dictionary<DamageType, float>() { };

            // Attack animation speed multiplier, built from AttackSpeed/AttackSpeedPerLevel by
            // SpeedModifications.GetAttackSpeedMultiplier for the level it records. A level of -1 means rebuild it.
            public float AttackSpeedMultiplier { get; set; } = 1f;
            public int AttackSpeedMultiplierLevel { get; set; } = -1;

            public string GetDamageBonusDescription()
            {
                StringBuilder sb = new StringBuilder();
                foreach (KeyValuePair<DamageType, float> bonusD in CreatureDamageBonus)
                {
                    if (bonusD.Value > 0f) { sb.Append($"|{bonusD.Key}-{bonusD.Value}"); }
                }
                return sb.ToString();
            }
        }

        [DataContract]
        public class ExtendedCharacterDrop
        {
            // Use fractional scaling for decaying drop increases
            public Drop Drop { get; set; }
            // Resolved at load by AttachLootPrefabs, never written by an admin, and it reaches a live
            // Unity object. Without [YamlIgnore] any re-serialization of the LOADED settings -- a restore
            // to defaults, or answering a client's initial sync -- would try to walk a Unity object graph.
            [YamlIgnore]
            public CharacterDrop.Drop GameDrop { get; private set; }
            [DefaultValue(0f)]
            public float AmountScaleFactor { get; set; } = 0f;
            [DefaultValue(0f)]
            public float ChanceScaleFactor { get; set; } = 0f;
            public bool UseChanceAsMultiplier { get; set; } = false;
            // Scale amount dropped from the base amount to max, based on level
            public bool ScalebyMaxLevel { get; set; } = false;
            public bool DoesNotScale { get; set; } = false;
            [DefaultValue(0)]
            public int MaxScaledAmount { get; set; } = 0;
            // Modify drop amount based on creature stars
            public bool UntamedOnlyDrop { get; set; } = false;
            public bool TamedOnlyDrop { get; set; } = false;
            public void ToCharacterDrop() {
                GameDrop = Drop.ToCharDrop();
            }
        }

        [DataContract]
        public class ExtendedObjectDrop {
            public Drop Drop { get; set; }
            // See ExtendedCharacterDrop.GameDrop -- resolved at load, holds a Unity object, never serialized.
            [YamlIgnore]
            public GameObject DropGo { get; private set; }
            public float AmountScaleFactor { get; set; } = 0f;
            [DefaultValue(0f)]
            public float ChanceScaleFactor { get; set; } = 0f;
            public bool UseChanceAsMultiplier { get; set; } = false;
            [DefaultValue(0)]
            public int MaxScaledAmount { get; set; } = 0;

            public void ResolveDropPrefab() {
                // Null leaves the drop unresolved; LootStyles skips it.
                DropGo = PrefabLookup.FindOrWarn(Drop.Prefab, "a loot drop");
            }
        }

        [DataContract]
        public class Drop
        {
            public string Prefab { get; set; }
            [DefaultValue(1)]
            public int Min { get; set; } = 1;
            [DefaultValue(1)]
            public int Max { get; set; } = 1;
            [DefaultValue(1f)]
            public float Chance { get; set; } = 1f;
            [DefaultValue(false)]
            public bool OnePerPlayer { get; set; } = false;
            [DefaultValue(true)]
            public bool LevelMultiplier { get; set; } = true;
            [DefaultValue(false)]
            public bool DontScale { get; set; } = false;

            public CharacterDrop.Drop ToCharDrop()
            {
                return new CharacterDrop.Drop
                {
                    // Null leaves the drop unresolved; LootStyles skips it.
                    m_prefab = PrefabLookup.FindOrWarn(Prefab, "a loot drop"),
                    m_amountMin = Min,
                    m_amountMax = Max,
                    m_chance = Chance,
                    m_onePerPlayer = OnePerPlayer,
                    m_levelMultiplier = LevelMultiplier,
                    m_dontScale = DontScale
                };
            }
        }

        [DataContract]
        [Serializable]
        public class ColorDef
        {
            public float Hue { get; set; } = 0f;
            public float Saturation { get; set; } = 0f;
            public float Value { get; set; } = 0f;
            public bool IsEmissive { get; set; } = false;

            public ColorDef() { }
            public ColorDef(float hue = 0f, float saturation = 0f, float value = 0f, bool is_emissive = false)
            {
                this.Hue = hue;
                this.Saturation = saturation;
                this.Value = value;
                this.IsEmissive = is_emissive;
            }

            public LevelEffects.LevelSetup ToLevelEffect()
            {
                return new LevelEffects.LevelSetup()
                {
                    m_scale = 1f,
                    m_hue = Hue,
                    m_saturation = Saturation,
                    m_value = Value,
                    m_setEmissiveColor = IsEmissive,
                    m_emissiveColor = new Color(Hue, Saturation, Value)
                };
            }
        }

        [DataContract]
        public class ColorRangeDef
        {
            [DefaultValue(true)]
            public bool CharacterSpecific { get; set; } = true;
            [DefaultValue(false)]
            public bool OverwriteExisting { get; set; } = false;
            public ColorDef StartColorDef { get; set; }
            public ColorDef EndColorDef { get; set; }
            public int RangeStart { get; set; }
            public int RangeEnd { get; set; }
        }


        public abstract class ZNetProperty<T>
        {
            public string Key { get; private set; }
            public T DefaultValue { get; private set; }
            protected readonly ZNetView zNetView;

            protected ZNetProperty(string key, ZNetView zNetView, T defaultValue)
            {
                Key = key;
                DefaultValue = defaultValue;
                this.zNetView = zNetView;
            }

            // Whether the backing ZNetView still exists and holds a ZDO. Long-running coroutines
            // (raid spawn-point search) must check this before writing: their host object can be
            // destroyed while they run, and Set/ForceSet against a dead view throws.
            public bool IsHostValid()
            {
                return zNetView != null && zNetView.IsValid();
            }

            private void ClaimOwnership()
            {
                if (!zNetView.IsOwner())
                {
                    zNetView.ClaimOwnership();
                }
            }

            public void Set(T value)
            {
                SetValue(value);
            }

            public void ForceSet(T value)
            {
                ClaimOwnership();
                Set(value);
            }

            public abstract T Get();

            protected abstract void SetValue(T value);
        }

        [Serializable]
        public struct SerializableVector3 {
            public float x;
            public float y;
            public float z;

            public SerializableVector3(float rX, float rY, float rZ) {
                x = rX;
                y = rY;
                z = rZ;
            }

            public override readonly string ToString() {
                return String.Format("[{0}, {1}, {2}]", x, y, z);
            }

            public static implicit operator Vector3(SerializableVector3 rValue) {
                return new Vector3(rValue.x, rValue.y, rValue.z);
            }

            public static implicit operator SerializableVector3(Vector3 rValue) {
                return new SerializableVector3(rValue.x, rValue.y, rValue.z);
            }
        }

        public class ListStringZNetProperty : ZNetProperty<List<string>>
        {
            readonly BinaryFormatter binFormatter = new BinaryFormatter();
            public ListStringZNetProperty(string key, ZNetView zNetView, List<string> defaultValue) : base(key, zNetView, defaultValue)
            {
            }

            public override List<string> Get()
            {
                var stored = zNetView.GetZDO().GetByteArray(Key);
                // we can't deserialize a null buffer
                if (stored == null) { return new List<string>(); }
                var mStream = new MemoryStream(stored);
                return (List<String>)binFormatter.Deserialize(mStream);
            }

            protected override void SetValue(List<string> value)
            {
                var mStream = new MemoryStream();
                binFormatter.Serialize(mStream, value);
                zNetView.GetZDO().Set(Key, mStream.ToArray());
            }
        }

        public class CreatureModifiersZNetProperty : ZNetProperty<Dictionary<string, ModifierType>>
        {
            public CreatureModifiersZNetProperty(string key, ZNetView zNetView, Dictionary<string, ModifierType> defaultValue) : base(key, zNetView, defaultValue)
            {
            }
            public override Dictionary<string, ModifierType> Get()
            {
                var stored = zNetView.GetZDO().GetByteArray(Key);
                // we can't deserialize a null buffer
                if (stored == null) { return new Dictionary<string, ModifierType>(); }
                var mStream = new MemoryStream(stored);
                var deserializedDictionary = (Dictionary<int, ModifierType>)binFormatter.Deserialize(mStream);
                Dictionary<string, ModifierType> modifierNamesToTypes =  new Dictionary<string, ModifierType>();
                foreach (var kvp in deserializedDictionary) {
                    string key = CreatureModifiersData.ModifierNamesLookupTable.GetValue(kvp.Key);
                    if (key == null) { continue; }
                    modifierNamesToTypes.Add(key, kvp.Value);
                }
                return modifierNamesToTypes;
            }
            protected override void SetValue(Dictionary<string, ModifierType> value)
            {
                Dictionary<int, ModifierType> serializableModifiers = new Dictionary<int, ModifierType>();
                foreach (var kvp in value) {
                    int key = CreatureModifiersData.ModifierNamesLookupTable.GetValue(kvp.Key);
                    if (key == -1) { continue; }
                    serializableModifiers.Add(key, kvp.Value);
                }
                var mStream = new MemoryStream();
                binFormatter.Serialize(mStream, serializableModifiers);
                zNetView.GetZDO().Set(Key, mStream.ToArray());
            }
        }

        public class ListIntZNetProperty : ZNetProperty<List<int>>
        {
            public ListIntZNetProperty(string key, ZNetView zNetView, List<int> defaultValue) : base(key, zNetView, defaultValue)
            {
            }
            public override List<int> Get()
            {
                var stored = zNetView.GetZDO().GetByteArray(Key);
                // we can't deserialize a null buffer
                if (stored == null) { return new List<int>(); }
                MemoryStream mStream = new MemoryStream(stored);
                return (List<int>)binFormatter.Deserialize(mStream);
            }
            protected override void SetValue(List<int> value)
            {
                var mStream = new MemoryStream();
                binFormatter.Serialize(mStream, value);
                zNetView.GetZDO().Set(Key, mStream.ToArray());
            }
        }

        public class ListModifierZNetProperty : ZNetProperty<List<ModifierNames>>
        {
            public ListModifierZNetProperty(string key, ZNetView zNetView, List<ModifierNames> defaultValue) : base(key, zNetView, defaultValue)
            {
            }

            public override List<ModifierNames> Get()
            {
                var stored = zNetView.GetZDO().GetByteArray(Key);
                // we can't deserialize a null buffer
                if (stored == null) { return new List<ModifierNames>(); }
                var mStream = new MemoryStream(stored);
                return (List<ModifierNames>)binFormatter.Deserialize(mStream);
            }

            protected override void SetValue(List<ModifierNames> value)
            {
                var mStream = new MemoryStream();
                binFormatter.Serialize(mStream, value);

                zNetView.GetZDO().Set(Key, mStream.ToArray());
            }
        }

        public class DictionaryDmgNetProperty : ZNetProperty<Dictionary<DamageType, float>>
        {
            public DictionaryDmgNetProperty(string key, ZNetView zNetView, Dictionary<DamageType, float> defaultValue) : base(key, zNetView, defaultValue)
            {
            }

            public override Dictionary<DamageType, float> Get()
            {
                var stored = zNetView.GetZDO().GetByteArray(Key);
                // we can't deserialize a null buffer
                if (stored == null) { return new Dictionary<DamageType, float>(); }
                var mStream = new MemoryStream(stored);
                return (Dictionary<DamageType, float>)binFormatter.Deserialize(mStream);
            }

            protected override void SetValue(Dictionary<DamageType, float> value)
            {
                var mStream = new MemoryStream();
                binFormatter.Serialize(mStream, value);
                zNetView.GetZDO().Set(Key, mStream.ToArray());
            }
        }

        public class CreatureDetailsZNetProperty : ZNetProperty<CharacterCacheEntry>
        {
            public CreatureDetailsZNetProperty(string key, ZNetView zNetView, CharacterCacheEntry defaultValue) : base(key, zNetView, defaultValue)
            {
            }

            public override CharacterCacheEntry Get()
            {
                var stored = zNetView.GetZDO().GetByteArray(Key);
                // we can't deserialize a null buffer
                if (stored == null) { return new CharacterCacheEntry(); }
                MemoryStream mStream = new MemoryStream(stored);
                return (CharacterCacheEntry)binFormatter.Deserialize(mStream);
            }

            protected override void SetValue(CharacterCacheEntry value)
            {
                MemoryStream mStream = new MemoryStream();
                binFormatter.Serialize(mStream, value);

                zNetView.GetZDO().Set(Key, mStream.ToArray());
            }
        }

        public class RaidZNetProperty : ZNetProperty<RaidDefinition> {
            public RaidZNetProperty(string key, ZNetView zNetView, RaidDefinition defaultValue) : base(key, zNetView, defaultValue) {
            }

            public override RaidDefinition Get() {
                var stored = zNetView.GetZDO().GetByteArray(Key);
                // we can't deserialize a null buffer
                if (stored == null) { return null; }
                MemoryStream mStream = new MemoryStream(stored);
                return (RaidDefinition)binFormatter.Deserialize(mStream);
            }

            protected override void SetValue(RaidDefinition value) {
                MemoryStream mStream = new MemoryStream();
                binFormatter.Serialize(mStream, value);

                zNetView.GetZDO().Set(Key, mStream.ToArray());
            }
        }

        public class IntZNetProperty : ZNetProperty<int> {
            public IntZNetProperty(string key, ZNetView zNetView, int defaultValue) : base(key, zNetView, defaultValue) {
            }

            public override int Get() {
                return zNetView.GetZDO().GetInt(Key, DefaultValue);
            }

            protected override void SetValue(int value) {
                zNetView.GetZDO().Set(Key, value);
            }
        }

        public class DoubleZNetProperty : ZNetProperty<double> {
            public DoubleZNetProperty(string key, ZNetView zNetView, double defaultValue) : base(key, zNetView, defaultValue) {
            }

            public override double Get() {
                var stored = zNetView.GetZDO().GetByteArray(Key);
                // we can't deserialize a null buffer
                if (stored == null) { return 0; }
                MemoryStream mStream = new MemoryStream(stored);
                return (double)binFormatter.Deserialize(mStream);
            }

            protected override void SetValue(double value) {
                MemoryStream mStream = new MemoryStream();
                binFormatter.Serialize(mStream, value);

                zNetView.GetZDO().Set(Key, mStream.ToArray());
            }
        }

        // Persisted to SavedData/ZoneData.<world>.yaml and read back through the STRICT
        // deserializer (no IgnoreUnmatchedProperties). A get-only computed property is therefore a
        // trap: the serializer writes it, and reading it back throws and rejects the whole file --
        // which silently rebuilt every zone at level 1. Any computed member added here needs
        // [YamlIgnore] (see ExtendedCharacterDrop.GameDrop).
        [Serializable]
        public class ZoneData : ILeveledArea {
            public int ZoneId { get; set; }
            public float MinX { get; set; }
            public float MaxX { get; set; }
            public float MinZ { get; set; }
            public float MaxZ { get; set; }
            public int ZoneLevel { get; set; } = 1;
            public int TotalKills { get; set; } = 0;
            public double LastDecayTimestamp { get; set; } = 0;

            // Explicit, so that YAML never sees them.
            int ILeveledArea.AreaLevel { get => ZoneLevel; set => ZoneLevel = value; }
            int ILeveledArea.AreaKills { get => TotalKills; set => TotalKills = value; }
            double ILeveledArea.AreaDecayStamp { get => LastDecayTimestamp; set => LastDecayTimestamp = value; }

            public bool ContainsPosition(Vector3 pos) {
                // Half-open on the max edges so a point on a shared grid edge resolves to exactly
                // one zone (the cell to the +X/+Z is the owner), keeping lookups unambiguous.
                return pos.x >= MinX && pos.x < MaxX && pos.z >= MinZ && pos.z < MaxZ;
            }

            internal float GetLevelBonus() {
                return LeveledAreas.BonusFor(ZoneLevel, ValConfig.ZoneLevelBonusPerLevel.Value);
            }
        }



        // One section of the region map. Persisted to SavedData/RegionData.<world>.yaml through the same strict deserializer as
        // ZoneData, so the note above that applies here too: no computed members. The interface is implemented explicitly so
        // that YAML never sees its members.
        public class RegionData : ILeveledArea {
            public int Id { get; set; }
            public bool Mountain { get; set; }
            // Land only, not the shallows the grid also labels.
            public int Cells { get; set; }
            [DefaultValue(1)]
            public int Level { get; set; } = 1;
            public int TotalKills { get; set; }
            public double LastDecayTimestamp { get; set; }

            int ILeveledArea.AreaLevel { get => Level; set => Level = value; }
            int ILeveledArea.AreaKills { get => TotalKills; set => TotalKills = value; }
            double ILeveledArea.AreaDecayStamp { get => LastDecayTimestamp; set => LastDecayTimestamp = value; }
        }

        public class RegionSystemSaveData {
            public List<RegionData> Regions { get; set; } = new List<RegionData>();
            // Base64 of the deflated cell grid.
            public string Grid { get; set; }
            public int GridDim { get; set; }
            public float CellSize { get; set; }
            // The world radius this map covers, in real metres. A different one makes it the wrong map.
            public float BuildRadius { get; set; }
            // The settings it was cut with. A difference only warns: cutting it again resets every level.
            public float BuildTargetSize { get; set; }
            public float BuildMinSize { get; set; }
            public float BuildMountainMinSize { get; set; }
            public string WorldName { get; set; }
            public long WorldUid { get; set; }
            // Which clock the stamps are in, as ZoneSystemSaveData.DecayClock.
            public string DecayClock { get; set; }
        }

        public class ZoneSystemSaveData {
            public List<ZoneData> Zones { get; set; } = new List<ZoneData>();
            // The world radius this map covers, when it is not vanilla's. Omitted while 0, which is every vanilla world.
            public float BuildRadius { get; set; }
            // MinZoneSize when the map was cut. Omitted while 0, which is every file from before this: those use the setting. The
            // cell size needs no such thing, since the zones themselves show it.
            public float BuildMinSize { get; set; }
            // Goes up with each rebuild, for clients to know that the server's map has changed. Omitted while 0.
            public int Generation { get; set; }
            public string WorldName { get; set; }
            // Which world this geometry and these levels belong to. The name above cannot answer that on
            // its own (see ValConfig.CurrentWorldStateKey) and was all that used to stand between two
            // same-named worlds sharing one set of zone levels. Omitted while 0, which is every file
            // written before this existed -- those fall back to the name check.
            public long WorldUid { get; set; }
            // Which clock the LastDecayTimestamp values in this file are expressed in. A plain
            // settable string on purpose: a get-only computed member here is what broke the whole
            // round-trip once already (see the note above ZoneData), and a string cannot throw the
            // way an unparseable enum scalar would. Absent in files written before this existed,
            // which deserializes to null and is read as RealTime -- correct for those files.
            public string DecayClock { get; set; }
        }

        public class RaidMonitorListZNetProperty : ZNetProperty<List<RaidMonitor>> {
            public RaidMonitorListZNetProperty(string key, ZNetView zNetView, List<RaidMonitor> defaultValue) : base(key, zNetView, defaultValue) {
            }

            public override List<RaidMonitor> Get() {
                var stored = zNetView.GetZDO().GetByteArray(Key);
                // we can't deserialize a null buffer
                if (stored == null) { return new List<RaidMonitor>(); }
                MemoryStream mStream = new MemoryStream(stored);
                return (List<RaidMonitor>)binFormatter.Deserialize(mStream);
            }

            protected override void SetValue(List<RaidMonitor> value) {
                MemoryStream mStream = new MemoryStream();
                binFormatter.Serialize(mStream, value);

                zNetView.GetZDO().Set(Key, mStream.ToArray());
            }
        }

        public class ListVectorZNetProperty : ZNetProperty<List<SerializableVector3>> {
            public ListVectorZNetProperty(string key, ZNetView zNetView, List<SerializableVector3> defaultValue)
                : base(key, zNetView, defaultValue) {
            }

            public override List<SerializableVector3> Get() {
                byte[] bytes = zNetView.GetZDO().GetByteArray(Key);
                if (bytes is null) { return null; }
                
                List<SerializableVector3> result = new List<SerializableVector3>();

                int length = bytes.Length / 12;

                for (int i = 0; i < length; ++i) {
                    result.Add(new SerializableVector3(
                        BitConverter.ToSingle(bytes, i * 12 + 0), 
                        BitConverter.ToSingle(bytes, i * 12 + 4), 
                        BitConverter.ToSingle(bytes, i * 12 + 8)
                        ));
                }
                return result;
            }

            protected override void SetValue(List<SerializableVector3> value) {
                byte[] bytes = new byte[value.Count * 12];

                for (int i = 0; i < value.Count; ++i) {
                    BitConverter.GetBytes(value[i].x).CopyTo(bytes, i * 12 + 0);
                    BitConverter.GetBytes(value[i].y).CopyTo(bytes, i * 12 + 4);
                    BitConverter.GetBytes(value[i].z).CopyTo(bytes, i * 12 + 8);
                }

                zNetView.GetZDO().Set(Key, bytes);
            }
        }

        public class BoolZNetProperty : ZNetProperty<bool> {
            public BoolZNetProperty(string key, ZNetView zNetView, bool defaultValue) : base(key, zNetView, defaultValue) {
            }

            public override bool Get() {
                return zNetView.GetZDO().GetBool(Key, DefaultValue);
            }

            protected override void SetValue(bool value) {
                zNetView.GetZDO().Set(Key, value);
            }
        }

    }
}
