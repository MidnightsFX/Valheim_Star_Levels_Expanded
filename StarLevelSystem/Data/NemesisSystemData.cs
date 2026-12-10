using StarLevelSystem.common;
using System;
using System.Collections.Generic;
using System.IO;
using static StarLevelSystem.common.DataObjects;

namespace StarLevelSystem.Data
{
    public static class NemesisSystemData
    {
        public static NemesisConfiguration SLE_Nemesis_Settings = DefaultConfiguration;

        public static readonly NemesisConfiguration DefaultConfiguration = new NemesisConfiguration() {
            // 7: creature names that match no prefab are corrected; 5 and 6 shipped them (see MigrateToCurrent).
            // 6: loot table chances are fractions like everywhere else; 5 wrote them as percentages.
            NemesisVersion = 7,
            NemesisActionCooldownSeconds = 10,
            NemesisInfluenceRadius = 300f,
            NemesisMinSpawnDistance = 30f,
            ScoreSystem = new NemesisScore() {
                MaxScore = 10000f,
                NeutralScore = 5000f,
                MinScore = 0f,
                ScoreIntervalSeconds = 30,
                DecayPerUpdate = 250f,

                NearbyAveragingWeight = 0.05f,
                NearbyPlayerRadius = 60f,

                BossKillBonus = 500f,
                BossKillRadius = 100f,
                
                MeleeDamageDealtFactor = 0.75f,
                RangedDamageDealtFactor = 0.25f,
                MagicDamageDealtFactor = 0.5f,
                DamageTakenFactor = 0.5f,
                DeathScoreReduction = 1500f,
            },
            GaurenteedChanges = new NemesisGaurenteedChanges() {
                FirstBossSetLevel = false,
                FirstBossLevel = 1,
            },
            ChanceChanges = new NemesisChanceChanges() { 
                CreatureOps = new Dictionary<string, NemesisChanceEntry>() {
                    { "Ocean Serpent Attack", new NemesisChanceEntry() {
                        Enabled = true,
                        Chance = 0.3f,
                        AllowedBiomes = new List<Heightmap.Biome>() { Heightmap.Biome.Ocean },
                        // Blackforest/meadows level players get hunted when they go to plains
                        RequiredGlobalKeys = new List<string> { "defeated_gdking" },
                        Action = NemesisAction.Spawn,
                        ScoreChange = -1000,
                        ScoreThreshold = 7000f,
                        ExtraCooldownSeconds = 300,
                        PlayerReqs = new NemesisPlayerStateRequirements() {
                            PlayerCurrentBiome = Heightmap.Biome.Ocean,
                            MinBiomeHistory = 2,
                        },
                        SpawnConfig = new List<NemesisSpawn>(){
                            new NemesisSpawn() { Prefab = "Serpent", CreatureAI = AI.HuntPlayer, Faction = Character.Faction.SeaMonsters, SpawnGroupSize = 1 },
                    }}},
                    { "Ocean Serpent Ambush", new NemesisChanceEntry() {
                        Enabled = true,
                        Chance = 0.3f,
                        AllowedBiomes = new List<Heightmap.Biome>() { Heightmap.Biome.Ocean },
                        // Blackforest/meadows level players get hunted when they go to plains
                        RequiredGlobalKeys = new List<string> { "defeated_bonemass" },
                        Action = NemesisAction.Spawn,
                        ScoreChange = -1000,
                        ScoreThreshold = 7000f,
                        ExtraCooldownSeconds = 300,
                        PlayerReqs = new NemesisPlayerStateRequirements() {
                            PlayerCurrentBiome = Heightmap.Biome.Ocean,
                            MinBiomeHistory = 5,
                        },
                        SpawnConfig = new List<NemesisSpawn>(){
                            new NemesisSpawn() { Prefab = "Serpent", CreatureAI = AI.HuntPlayer, Faction = Character.Faction.SeaMonsters, SpawnGroupSize = 2 },
                    }}},
                    { "TreasureTrolls", new NemesisChanceEntry() {
                        Enabled = true,
                        Chance = 0.1f,
                        AllowedBiomes = new List<Heightmap.Biome>() { Heightmap.Biome.Mistlands },
                        RequiredGlobalKeys = new List<string> { "defeated_goblinking" },
                        Action = NemesisAction.Spawn,
                        LevelBonus = 5,
                        ScoreChange = -100,
                        ExtraCooldownSeconds = 60,
                        PlayerReqs = new NemesisPlayerStateRequirements() {
                            PlayerCurrentBiome = Heightmap.Biome.Plains,
                            MinBiomeHistory = 3,
                        },
                        SpawnConfig = new List<NemesisSpawn>(){
                            new NemesisSpawn() { 
                                Prefab = "Troll",
                                CreatureAI = AI.Alerted,
                                Faction = Character.Faction.Boss,
                                SpawnGroupSize = 3,
                                CustomName = "Treasure Troll",
                                CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.Size, 0.3f } },
                                CustomLoot = new List<ExtendedCharacterDrop>() {
                                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 250, Max = 750, Prefab = "Coins", Chance = 1f } },
                                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 10, Max = 15, Prefab = "Ruby", Chance = 0.25f } },
                                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 15, Max = 20, Prefab = "Amber", Chance = 0.25f } }
                                }
                            },
                    }}},
                    { "MistlandHunters", new NemesisChanceEntry() {
                        Enabled = true,
                        Chance = 0.5f,
                        AllowedBiomes = new List<Heightmap.Biome>() { Heightmap.Biome.Mistlands },
                        // Blackforest/meadows level players get hunted when they go to plains
                        NotRequiredGlobalKeys = new List<string> { "defeated_dragon", "defeated_goblinking", "defeated_queen", "defeated_fader" },
                        Action = NemesisAction.Spawn,
                        LevelBonus = 5,
                        ScoreChange = -100,
                        ExtraCooldownSeconds = 60,
                        PlayerReqs = new NemesisPlayerStateRequirements() {
                            PlayerCurrentBiome = Heightmap.Biome.Mistlands,
                            MinBiomeHistory = 3,
                        },
                        SpawnConfig = new List<NemesisSpawn>(){
                            new NemesisSpawn() { Prefab = "Seeker", CreatureAI = AI.HuntPlayer, Faction = Character.Faction.MistlandsMonsters, SpawnGroupSize = 3 },
                    }}},
                    { "PlainsDefenders", new NemesisChanceEntry() {
                        Enabled = true,
                        Chance = 0.5f,
                        AllowedBiomes = new List<Heightmap.Biome>() { Heightmap.Biome.Plains },
                        // Blackforest/meadows level players get hunted when they go to plains
                        NotRequiredGlobalKeys = new List<string> { "defeated_bonemass", "defeated_dragon", "defeated_goblinking", "defeated_queen", "defeated_fader" },
                        Action = NemesisAction.Spawn,
                        LevelBonus = 5,
                        ScoreChange = -100,
                        ExtraCooldownSeconds = 60,
                        PlayerReqs = new NemesisPlayerStateRequirements() {
                            PlayerCurrentBiome = Heightmap.Biome.Plains,
                            MinBiomeHistory = 2,
                        },
                        SpawnConfig = new List<NemesisSpawn>(){
                            new NemesisSpawn() { Prefab = "Goblin", CreatureAI = AI.HuntPlayer, Faction = Character.Faction.PlainsMonsters, SpawnGroupSize = 6 },
                    }}},
                    { "MountainDefenders", new NemesisChanceEntry() {
                        Enabled = true,
                        Chance = 0.5f,
                        AllowedBiomes = new List<Heightmap.Biome>() { Heightmap.Biome.Mountain },
                        // Blackforest/meadows level players get hunted when they go to plains
                        NotRequiredGlobalKeys = new List<string> { "defeated_gdking", "defeated_bonemass", "defeated_dragon", "defeated_goblinking", "defeated_queen", "defeated_fader" },
                        Action = NemesisAction.Spawn,
                        LevelBonus = 5,
                        ScoreChange = -100,
                        ExtraCooldownSeconds = 60,
                        PlayerReqs = new NemesisPlayerStateRequirements() {
                            PlayerCurrentBiome = Heightmap.Biome.Mountain,
                            MinBiomeHistory = 2,
                        },
                        SpawnConfig = new List<NemesisSpawn>(){
                            new NemesisSpawn() { Prefab = "Hatchling", CreatureAI = AI.HuntPlayer, Faction = Character.Faction.MountainMonsters, SpawnGroupSize = 4 },
                    }}},
                    { "CharredAttack", new NemesisChanceEntry() {
                        Enabled = true,
                        Chance = 0.3f,
                        DeniedBiomes = new List<Heightmap.Biome>() { Heightmap.Biome.DeepNorth, Heightmap.Biome.Ocean },
                        RequiredGlobalKeys = new List<string> { "defeated_fader" },
                        ScoreThreshold = 9000f,
                        Action = NemesisAction.Spawn,
                        LevelBonus = 5,
                        ScoreChange = -2000,
                        SpawnConfig = new List<NemesisSpawn>(){
                            new NemesisSpawn() { Prefab = "Charred_Melee", CreatureAI = AI.HuntPlayer, SpawnGroupSize = 1, RequiredModifiers = new Dictionary<string, ModifierType>() { { "Fire", ModifierType.Major } } },
                            new NemesisSpawn() { Prefab = "Charred_Archer", CreatureAI = AI.HuntPlayer, SpawnGroupSize = 2, RequiredModifiers = new Dictionary<string, ModifierType>() { { "Fire", ModifierType.Major } } }
                    }}},
                    { "SeekerAttack", new NemesisChanceEntry() {
                        Enabled = true,
                        Chance = 0.3f,
                        DeniedBiomes = new List<Heightmap.Biome>() { Heightmap.Biome.AshLands, Heightmap.Biome.DeepNorth, Heightmap.Biome.Ocean },
                        RequiredGlobalKeys = new List<string> { "defeated_queen" },
                        ScoreThreshold = 9000f,
                        Action = NemesisAction.Spawn,
                        LevelBonus = 5,
                        ScoreChange = -2000,
                        SpawnConfig = new List<NemesisSpawn>(){
                            new NemesisSpawn() { Prefab = "Seeker", CreatureAI = AI.HuntPlayer, Faction = Character.Faction.MistlandsMonsters, SpawnGroupSize = 3, RequiredModifiers = new Dictionary<string, ModifierType>() { { "Lightning", ModifierType.Major } } },
                    }}},
                    { "GoblinAttack", new NemesisChanceEntry() {
                        Enabled = true,
                        Chance = 0.3f,
                        DeniedBiomes = new List<Heightmap.Biome>() { Heightmap.Biome.AshLands, Heightmap.Biome.DeepNorth, Heightmap.Biome.Ocean },
                        RequiredGlobalKeys = new List<string> { "defeated_goblinking" },
                        ScoreThreshold = 9000f,
                        Action = NemesisAction.Spawn,
                        LevelBonus = 5,
                        ScoreChange = -2000,
                        SpawnConfig = new List<NemesisSpawn>(){
                            new NemesisSpawn() { Prefab = "Goblin", CreatureAI = AI.HuntPlayer, Faction = Character.Faction.PlainsMonsters, SpawnGroupSize = 3, RequiredModifiers = new Dictionary<string, ModifierType>() { { "Fire", ModifierType.Major } } },
                            new NemesisSpawn() { Prefab = "GoblinShaman", CreatureAI = AI.HuntPlayer, Faction = Character.Faction.PlainsMonsters, SpawnGroupSize = 1, RequiredModifiers = new Dictionary<string, ModifierType>() { { "Lightning", ModifierType.Major } } },
                    }}},
                    { "FenringAttack", new NemesisChanceEntry() {
                        Enabled = true,
                        Chance = 0.3f,
                        DeniedBiomes = new List<Heightmap.Biome>() { Heightmap.Biome.Mistlands, Heightmap.Biome.AshLands, Heightmap.Biome.DeepNorth, Heightmap.Biome.Ocean },
                        RequiredGlobalKeys = new List<string> { "defeated_dragon" },
                        ScoreThreshold = 9000f,
                        Action = NemesisAction.Spawn,
                        LevelBonus = 5,
                        ScoreChange = -2000,
                        SpawnConfig = new List<NemesisSpawn>(){
                            new NemesisSpawn() { Prefab = "Fenring", CreatureAI = AI.HuntPlayer, Faction = Character.Faction.MountainMonsters, SpawnGroupSize = 2, RequiredModifiers = new Dictionary<string, ModifierType>() { { "Big", ModifierType.Major } } },
                    }}},
                    { "SwampAttack", new NemesisChanceEntry() {
                        Enabled = true,
                        Chance = 0.3f,
                        DeniedBiomes = new List<Heightmap.Biome>() { Heightmap.Biome.Plains, Heightmap.Biome.Mistlands, Heightmap.Biome.AshLands, Heightmap.Biome.DeepNorth, Heightmap.Biome.Ocean },
                        RequiredGlobalKeys = new List<string> { "defeated_bonemass" },
                        ScoreThreshold = 9000f,
                        Action = NemesisAction.Spawn,
                        LevelBonus = 5,
                        ScoreChange = -2000,
                        SpawnConfig = new List<NemesisSpawn>(){
                            new NemesisSpawn() { Prefab = "Draugr_Elite", CreatureAI = AI.HuntPlayer, Faction = Character.Faction.Undead, SpawnGroupSize = 2, RequiredModifiers = new Dictionary<string, ModifierType>() { { "Poison", ModifierType.Major } } },
                    }}},
                    { "BlackForestSwarm", new NemesisChanceEntry() { 
                        Enabled = true, 
                        Chance = 0.3f, 
                        DeniedBiomes = new List<Heightmap.Biome>() { Heightmap.Biome.Mountain, Heightmap.Biome.Plains, Heightmap.Biome.Mistlands, Heightmap.Biome.AshLands, Heightmap.Biome.DeepNorth, Heightmap.Biome.Ocean }, 
                        RequiredGlobalKeys = new List<string> { "defeated_gdking" }, 
                        ScoreThreshold = 9000f,
                        Action = NemesisAction.Spawn,
                        LevelBonus = 5, 
                        ScoreChange = -2000, 
                        SpawnConfig = new List<NemesisSpawn>(){
                            new NemesisSpawn() { Prefab = "Greydwarf", CreatureAI = AI.HuntPlayer, Faction = Character.Faction.ForestMonsters, SpawnGroupSize = 6, RequiredModifiers = new Dictionary<string, ModifierType>() { { "FireNova", ModifierType.Minor } } },
                    }}},
                    // Reduce Creature levels to make things easier
                    { "ReduceCreatureLevel", new NemesisChanceEntry() {
                        Enabled = true,
                        Chance = 0.25f,
                        ScoreThreshold = 4000f,
                        Action = NemesisAction.ChangeLevel,
                        LevelBonus = -1,
                        ScoreChange = 200f
                    }},
                    { "SignificantlyReduceCreatureLevel", new NemesisChanceEntry() {
                        Enabled = true,
                        Chance = 0.5f,
                        ScoreThreshold = 2000f,
                        Action = NemesisAction.ChangeLevel,
                        LevelBonus = -3,
                        ScoreChange = 400f,
                    }},
                    // Increase Creature levels to make things harder
                    { "IncreaseCreatureLevel", new NemesisChanceEntry() {
                        Enabled = true,
                        Chance = 0.25f,
                        ScoreThreshold = 6000f,
                        Action = NemesisAction.ChangeLevel,
                        LevelBonus = 1,
                        ScoreChange = -250f
                    }},
                    { "SignificantlyIncreaseCreatureLevel", new NemesisChanceEntry() {
                        Enabled = true,
                        Chance = 0.5f,
                        ScoreThreshold = 8000f,
                        Action = NemesisAction.ChangeLevel,
                        LevelBonus = 3,
                        ScoreChange = -500f
                    }},

                    { "NemesisMiniboss1", new NemesisChanceEntry() {
                        Enabled = true,
                        Chance = 0.05f,
                        ScoreThreshold = 9500f,
                        Action = NemesisAction.SpawnMiniboss,
                        LevelBonus = 7,
                        ScoreChange = -3000f
                    }},
                },
            },
            AvailableMiniBosses = new List<NemesisMiniboss>(),
            NemesisMinionTemplatesByBiome = new Dictionary<Heightmap.Biome, List<NemesisMinion>>() {
                { Heightmap.Biome.Meadows, new List<NemesisMinion>() {
                    new NemesisMinion() { PrefabName = "Neck", MinAmount = 6, MaxAmount = 9, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "Boar", MinAmount = 3, MaxAmount = 6, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "Greyling", MinAmount = 2, MaxAmount = 5, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                }},
                { Heightmap.Biome.BlackForest, new List<NemesisMinion>() {
                    new NemesisMinion() { PrefabName = "Greydwarf", MinAmount = 6, MaxAmount = 12, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "Greydwarf_Shaman", MinAmount = 2, MaxAmount = 4, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "Skeleton", MinAmount = 4, MaxAmount = 10, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "Skeleton_Poison", MinAmount = 3, MaxAmount = 6, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                }},
                { Heightmap.Biome.Swamp, new List<NemesisMinion>() {
                    new NemesisMinion() { PrefabName = "Surtling", MinAmount = 6, MaxAmount = 12, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "Draugr", MinAmount = 4, MaxAmount = 8, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "Draugr_Ranged", MinAmount = 3, MaxAmount = 6, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "Blob", MinAmount = 6, MaxAmount = 10, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                }},
                { Heightmap.Biome.Mountain, new List<NemesisMinion>() {
                    new NemesisMinion() { PrefabName = "Wolf", MinAmount = 4, MaxAmount = 8, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "Ulv", MinAmount = 4, MaxAmount = 8, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "Bat", MinAmount = 8, MaxAmount = 20, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "Hatchling", MinAmount = 2, MaxAmount = 4, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                }},
                { Heightmap.Biome.Plains, new List<NemesisMinion>() {
                    new NemesisMinion() { PrefabName = "Deathsquito", MinAmount = 4, MaxAmount = 8, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 3f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "Goblin", MinAmount = 6, MaxAmount = 12, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "GoblinArcher", MinAmount = 5, MaxAmount = 9, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "GoblinShaman", MinAmount = 2, MaxAmount = 4, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                }},
                { Heightmap.Biome.Mistlands, new List<NemesisMinion>() {
                    new NemesisMinion() { PrefabName = "Seeker", MinAmount = 4, MaxAmount = 7, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "Dverger", MinAmount = 3, MaxAmount = 6, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "DvergerMage", MinAmount = 2, MaxAmount = 5, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "Gjall", MinAmount = 2, MaxAmount = 4, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                }},
                { Heightmap.Biome.AshLands, new List<NemesisMinion>() {
                    new NemesisMinion() { PrefabName = "Charred_Archer", MinAmount = 3, MaxAmount = 6, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "Charred_Twitcher", MinAmount = 6, MaxAmount = 10, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "Charred_Mage", MinAmount = 1, MaxAmount = 3, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "Charred_Melee", MinAmount = 3, MaxAmount = 5, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                }},
                { Heightmap.Biome.DeepNorth, new List<NemesisMinion>() {
                    new NemesisMinion() { PrefabName = "Greydwarf_Frozen", MinAmount = 6, MaxAmount = 10, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "Skeleton_DeepNorth", MinAmount = 4, MaxAmount = 8, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "Elaking", MinAmount = 3, MaxAmount = 6, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                    new NemesisMinion() { PrefabName = "ShadowPerson", MinAmount = 1, MaxAmount = 3, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                }},
                // One serpent per group: a boss gets one to four groups, and each serpent is a fight of its own.
                { Heightmap.Biome.Ocean, new List<NemesisMinion>() {
                    new NemesisMinion() { PrefabName = "Serpent", MinAmount = 1, MaxAmount = 1, CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() { { CreatureBaseAttribute.BaseHealth, 2f } }, CreaturePerLevelValueModifiers = new Dictionary<CreaturePerLevelAttribute, float>() { { CreaturePerLevelAttribute.DamagePerLevel, 0.01f } } },
                }},
            },
            RemoteSpawning = new RemoteNemesisSpawnSettings() {
                Enabled = true,
                CheckIntervalMinutes = 30f,
                MaxSpawnsPerInterval = 3,
                MaxConcurrentTotal = 10,
                ShowMapPin = true,
                MapPinAreaRadius = 60f,
                MapPinSpriteAsset = "",
                FallbackPinType = Minimap.PinType.Boss,
                PinShowsBossName = true,
                MaxConcurrentPerBiome = new Dictionary<Heightmap.Biome, int>() {
                    { Heightmap.Biome.Meadows, 3 },
                    { Heightmap.Biome.BlackForest, 3 },
                    { Heightmap.Biome.Swamp, 3 },
                    { Heightmap.Biome.Mountain, 3 },
                    { Heightmap.Biome.Plains, 4 },
                    { Heightmap.Biome.Mistlands, 3 },
                    { Heightmap.Biome.AshLands, 2 },
                    { Heightmap.Biome.DeepNorth, 4 },
                    { Heightmap.Biome.Ocean, 3 },
                },
                BiomeRadiusRanges = new Dictionary<Heightmap.Biome, BiomeSpawnRadius>() {
                    { Heightmap.Biome.Meadows, new BiomeSpawnRadius() { Min = 100f, Max = 3000f } },
                    { Heightmap.Biome.BlackForest, new BiomeSpawnRadius() { Min = 600f, Max = 4000f } },
                    { Heightmap.Biome.Swamp, new BiomeSpawnRadius() { Min = 1000f, Max = 6000f } },
                    { Heightmap.Biome.Mountain, new BiomeSpawnRadius() { Min = 1000f, Max = 6000f } },
                    { Heightmap.Biome.Plains, new BiomeSpawnRadius() { Min = 2000f, Max = 8400f } },
                },
                BossCandidatesByBiome = new Dictionary<Heightmap.Biome, List<NemesisSpawn>>() {
                    { Heightmap.Biome.Meadows, new List<NemesisSpawn>() {
                        new NemesisSpawn() {
                            Prefab = "Boar",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 2, MaxLevel = 8, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 4f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                        new NemesisSpawn() {
                            Prefab = "Neck",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 3, MaxLevel = 9, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 4f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                        new NemesisSpawn() {
                            Prefab = "Greyling",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 2, MaxLevel = 7, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 4f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                    }},
                    { Heightmap.Biome.BlackForest, new List<NemesisSpawn>() {
                        new NemesisSpawn() {
                            Prefab = "Greydwarf",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 3, MaxLevel = 10, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 4f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                        new NemesisSpawn() {
                            Prefab = "Skeleton",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 4, MaxLevel = 11, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 4f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                        new NemesisSpawn() {
                            Prefab = "Troll",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 3, MaxLevel = 8, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 2f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                    }},
                    { Heightmap.Biome.Swamp, new List<NemesisSpawn>() {
                        new NemesisSpawn() {
                            Prefab = "Draugr_Elite",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 4, MaxLevel = 11, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 4f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                        new NemesisSpawn() {
                            Prefab = "Wraith",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 4, MaxLevel = 11, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 4f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                        new NemesisSpawn() {
                            Prefab = "Abomination",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 4, MaxLevel = 8, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 4f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                    }},
                    { Heightmap.Biome.Mountain, new List<NemesisSpawn>() {
                        new NemesisSpawn() {
                            Prefab = "Fenring",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 5, MaxLevel = 10, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 4f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                        new NemesisSpawn() {
                            Prefab = "Fenring_Cultist",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 5, MaxLevel = 10, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 2f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                        new NemesisSpawn() {
                            Prefab = "StoneGolem",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 5, MaxLevel = 10, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 2f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                    }},
                    { Heightmap.Biome.Plains, new List<NemesisSpawn>() {
                        new NemesisSpawn() {
                            Prefab = "GoblinBrute",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 6, MaxLevel = 11, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 2f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                        new NemesisSpawn() {
                            Prefab = "Unbjorn",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 6, MaxLevel = 11, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 2f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                        new NemesisSpawn() {
                            Prefab = "Deathsquito",
                            SelectionWeight = 0.1f,
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 6, MaxLevel = 11, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 10f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                    }},
                    { Heightmap.Biome.Mistlands, new List<NemesisSpawn>() {
                        new NemesisSpawn() {
                            Prefab = "SeekerBrute",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 7, MaxLevel = 12, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 2f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                        new NemesisSpawn() {
                            Prefab = "Gjall",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 7, MaxLevel = 14, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 2f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                        new NemesisSpawn() {
                            Prefab = "Dverger",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 7, MaxLevel = 14, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 4f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                    }},
                    { Heightmap.Biome.AshLands, new List<NemesisSpawn>() {
                        new NemesisSpawn() {
                            Prefab = "Charred_Melee",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 8, MaxLevel = 16, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 4f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                        new NemesisSpawn() {
                            Prefab = "Charred_Mage",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 8, MaxLevel = 16, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 4f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                        new NemesisSpawn() {
                            Prefab = "FallenValkyrie",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 8, MaxLevel = 16, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 2f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                    }},
                    { Heightmap.Biome.DeepNorth, new List<NemesisSpawn>() {
                        new NemesisSpawn() {
                            Prefab = "JotunWarrior",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 9, MaxLevel = 18, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 2f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                        new NemesisSpawn() {
                            Prefab = "JotunWitch",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 9, MaxLevel = 18, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 2f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                        new NemesisSpawn() {
                            Prefab = "TrollFrost",
                            SelectionWeight = 0.5f,
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 9, MaxLevel = 18, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 2f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                    }},
                    { Heightmap.Biome.Ocean, new List<NemesisSpawn>() {
                        new NemesisSpawn() {
                            Prefab = "Serpent",
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 2, MaxLevel = 16, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 4f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                        new NemesisSpawn() {
                            Prefab = "BonemawSerpent",
                            SelectionWeight = 0.1f,
                            IsBoss = true,
                            Faction = Character.Faction.Boss,
                            CreatureAI = AI.Alerted,
                            LevelupGenerators = new List<LevelGenerator>() {
                                new LevelGenerator() { MinLevel = 2, MaxLevel = 16, LevelUpChance = 0.3f }
                            },
                            CreatureBaseValueModifiers = new Dictionary<CreatureBaseAttribute, float>() {
                                { CreatureBaseAttribute.BaseHealth, 4f },
                                { CreatureBaseAttribute.BaseDamage, 1.5f },
                            }
                        },
                    }},
                },
            },
            NemesisBossLootTables = new Dictionary<Heightmap.Biome, List<ExtendedCharacterDrop>>() {
                { Heightmap.Biome.Meadows, new List<ExtendedCharacterDrop>() {
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 50, Max = 150, Prefab = "Coins", Chance = 1f } },
                }},
                { Heightmap.Biome.BlackForest, new List<ExtendedCharacterDrop>() {
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 100, Max = 250, Prefab = "Coins", Chance = 1f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 1, Max = 3, Prefab = "Amber", Chance = 0.25f } },
                }},
                { Heightmap.Biome.Swamp, new List<ExtendedCharacterDrop>() {
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 150, Max = 300, Prefab = "Coins", Chance = 1f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 1, Max = 3, Prefab = "Ruby", Chance = 0.15f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 1, Max = 3, Prefab = "Amber", Chance = 0.25f } },
                }},
                { Heightmap.Biome.Mountain, new List<ExtendedCharacterDrop>() {
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 200, Max = 350, Prefab = "Coins", Chance = 1f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 1, Max = 3, Prefab = "Amber", Chance = 0.25f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 1, Max = 3, Prefab = "Ruby", Chance = 0.15f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 1, Max = 3, Prefab = "AmberPearl", Chance = 0.1f } },
                }},
                { Heightmap.Biome.Plains, new List<ExtendedCharacterDrop>() {
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 250, Max = 400, Prefab = "Coins", Chance = 1f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 5, Max = 10, Prefab = "Amber", Chance = 0.5f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 1, Max = 3, Prefab = "Ruby", Chance = 0.15f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 1, Max = 3, Prefab = "AmberPearl", Chance = 0.25f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 1, Max = 1, Prefab = "SilverNecklace", Chance = 0.05f } },
                }},
                { Heightmap.Biome.Mistlands, new List<ExtendedCharacterDrop>() {
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 300, Max = 500, Prefab = "Coins", Chance = 1f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 5, Max = 10, Prefab = "Amber", Chance = 0.5f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 1, Max = 3, Prefab = "Ruby", Chance = 0.15f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 1, Max = 3, Prefab = "AmberPearl", Chance = 0.25f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 1, Max = 1, Prefab = "SilverNecklace", Chance = 0.1f } },
                }},
                { Heightmap.Biome.AshLands, new List<ExtendedCharacterDrop>() {
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 400, Max = 600, Prefab = "Coins", Chance = 1f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 5, Max = 10, Prefab = "Amber", Chance = 0.6f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 1, Max = 3, Prefab = "Ruby", Chance = 0.25f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 1, Max = 3, Prefab = "AmberPearl", Chance = 0.35f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 1, Max = 1, Prefab = "SilverNecklace", Chance = 0.15f } },
                }},
                { Heightmap.Biome.DeepNorth, new List<ExtendedCharacterDrop>() {
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 450, Max = 700, Prefab = "Coins", Chance = 1f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 5, Max = 10, Prefab = "Amber", Chance = 0.65f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 1, Max = 3, Prefab = "Ruby", Chance = 0.3f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 1, Max = 3, Prefab = "AmberPearl", Chance = 0.4f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 1, Max = 1, Prefab = "SilverNecklace", Chance = 0.2f } },
                }},
                { Heightmap.Biome.Ocean, new List<ExtendedCharacterDrop>() {
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 500, Max = 800, Prefab = "Coins", Chance = 1f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 5, Max = 10, Prefab = "Amber", Chance = 0.75f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 1, Max = 3, Prefab = "Ruby", Chance = 0.5f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 1, Max = 3, Prefab = "AmberPearl", Chance = 0.3f } },
                    new ExtendedCharacterDrop() { Drop = new Drop() { DontScale = true, Min = 1, Max = 1, Prefab = "SilverNecklace", Chance = 0.25f } },
                }},
            }
        };

        internal static void UpdateNemesisLog(string data) {
            Logger.LogNemesis($"Updating Nemesis Action Log: {ValConfig.nemesisLogFilePath}");
            ValConfig.GetSavedDataSecondaryConfigDirectoryPath();
            const long maxLogSizeBytes = 1024L * 1024L * 1024L; // 1 GB
            FileInfo logInfo = new FileInfo(ValConfig.nemesisLogFilePath);
            if (logInfo.Exists && logInfo.Length > maxLogSizeBytes) {
                Logger.LogNemesis($"Nemesis log exceeded {maxLogSizeBytes} bytes, overwriting with most recent event.");
                File.WriteAllText(ValConfig.nemesisLogFilePath, data);
                return;
            }
            File.AppendAllText(ValConfig.nemesisLogFilePath, data);
        }

        // Apply hook for NemesisSettings.yaml. The version check that used to live here is now the
        // framework's SchemaVersion/Migrate pair on the registration -- which fixes two things it got
        // wrong: it wrote with a bare File.WriteAllText (destroying the documented header), and because
        // this same method is the client's receive path, a version-mismatched server payload made the
        // CLIENT overwrite its own local file.
        internal static void ApplyLoaded(NemesisConfiguration parsed) {
            Logger.LogNemesis("Loaded new Nemesis settings...");
            SLE_Nemesis_Settings = parsed;
        }

        internal static int GetSchemaVersion(NemesisConfiguration config) {
            return config != null ? config.NemesisVersion : 0;
        }

        internal static void SetSchemaVersion(NemesisConfiguration config, int version) {
            if (config != null) { config.NemesisVersion = version; }
        }

        // Any version other than the current one is replaced wholesale -- the original check was != rather
        // than <, so a newer file was discarded too, and that behaviour is preserved deliberately -- unless it is
        // version 5 or 6, whose differences are fixed in place. Same shape as RaidsData.MigrateToCurrent.
        internal static NemesisConfiguration MigrateToCurrent(NemesisConfiguration parsed) {
            if (parsed != null && (parsed.NemesisVersion == 5 || parsed.NemesisVersion == 6)) {
                if (parsed.NemesisVersion == 5) {
                    int rescaled = RescalePercentLootChances(parsed);
                    Logger.LogInfo($"Nemesis config is from version 5; converted {rescaled} loot drop chances from percentages.");
                }
                int renamed = CorrectShippedPrefabNames(parsed);
                Logger.LogInfo($"Nemesis config is from version {parsed.NemesisVersion}; corrected {renamed} creature names that match no prefab and kept everything else.");
                return parsed;
            }
            Logger.LogInfo("Nemesis config version does not match this build, resetting it to the defaults.");
            // Fresh copy: returning the shared DefaultConfiguration would make it the live, runtime-mutated
            // settings object, and the migration path also writes the returned object over the user's file.
            return YamlFormat.Default.Deserializer.Deserialize<NemesisConfiguration>(
                YamlFormat.Default.Serializer.Serialize(DefaultConfiguration));
        }

        // Version 5 shipped its Nemesis loot chances as percentages (25 for 25%), but a drop chance is a fraction and
        // anything from 1 up always drops, so every gem and necklace in those tables dropped every time. Any chance
        // above 1 in the boss loot tables and the spawn events' own loot is read as the percentage it was meant as.
        private static int RescalePercentLootChances(NemesisConfiguration config) {
            int rescaled = 0;
            if (config.NemesisBossLootTables != null) {
                foreach (List<ExtendedCharacterDrop> table in config.NemesisBossLootTables.Values) {
                    rescaled += RescalePercentLootChances(table);
                }
            }
            if (config.ChanceChanges?.CreatureOps != null) {
                foreach (NemesisChanceEntry entry in config.ChanceChanges.CreatureOps.Values) {
                    if (entry?.SpawnConfig == null) { continue; }
                    foreach (NemesisSpawn spawn in entry.SpawnConfig) {
                        rescaled += RescalePercentLootChances(spawn?.CustomLoot);
                    }
                }
            }
            return rescaled;
        }

        private static int RescalePercentLootChances(List<ExtendedCharacterDrop> loot) {
            if (loot == null) { return 0; }
            int rescaled = 0;
            foreach (ExtendedCharacterDrop drop in loot) {
                if (drop?.Drop == null || drop.Drop.Chance <= 1f) { continue; }
                drop.Drop.Chance = Math.Min(1f, drop.Drop.Chance / 100f);
                rescaled++;
            }
            return rescaled;
        }

        // Versions 5 and 6 shipped these names, which no prefab has, so every pick of one was skipped. Vanilla has no
        // archer-only skeleton (Skeleton itself rolls a bow one time in five), so that slot became Rancid remains.
        private static readonly Dictionary<string, string> ShippedPrefabNameFixes = new Dictionary<string, string>() {
            { "GreyDwarf", "Greydwarf" },
            { "GreyDwarfShaman", "Greydwarf_Shaman" },
            { "SkeletonArcher", "Skeleton_Poison" },
            { "Fuling", "Goblin" },
            { "FulingArcher", "GoblinArcher" },
            { "FulingShaman", "GoblinShaman" },
            { "DvergerRouge", "Dverger" },
            { "DraugrElite", "Draugr_Elite" },
        };

        private static int CorrectShippedPrefabNames(NemesisConfiguration config) {
            int renamed = 0;
            if (config.NemesisMinionTemplatesByBiome != null) {
                foreach (List<NemesisMinion> minions in config.NemesisMinionTemplatesByBiome.Values) {
                    if (minions == null) { continue; }
                    foreach (NemesisMinion minion in minions) {
                        if (minion != null && ShippedPrefabNameFixes.TryGetValue(minion.PrefabName ?? "", out string fixedName)) {
                            minion.PrefabName = fixedName;
                            renamed++;
                        }
                    }
                }
            }
            if (config.RemoteSpawning?.BossCandidatesByBiome != null) {
                foreach (List<NemesisSpawn> candidates in config.RemoteSpawning.BossCandidatesByBiome.Values) {
                    renamed += CorrectShippedPrefabNames(candidates);
                }
            }
            if (config.ChanceChanges?.CreatureOps != null) {
                foreach (NemesisChanceEntry entry in config.ChanceChanges.CreatureOps.Values) {
                    renamed += CorrectShippedPrefabNames(entry?.SpawnConfig);
                }
            }
            return renamed;
        }

        private static int CorrectShippedPrefabNames(List<NemesisSpawn> spawns) {
            if (spawns == null) { return 0; }
            int renamed = 0;
            foreach (NemesisSpawn spawn in spawns) {
                if (spawn != null && ShippedPrefabNameFixes.TryGetValue(spawn.Prefab ?? "", out string fixedName)) {
                    spawn.Prefab = fixedName;
                    renamed++;
                }
            }
            return renamed;
        }
    }
}
