using Jotunn.Managers;
using StarLevelSystem.Data;
using StarLevelSystem.modules;
using System.Collections.Generic;
using static StarLevelSystem.common.DataObjects;

namespace StarLevelSystem.common {

    // Star Level System's yaml config files. Loading, watching, validating and syncing them is handled by
    // Common/Config; this is the whole of the mod-specific half.
    //
    // RpcName is set explicitly on every file to the channel names this mod already shipped. The framework
    // would otherwise derive PluginName + "_" + file name, which is a different string on the wire -- and
    // while VersionStrictness.Patch would refuse a mismatched connection anyway, there is no reason to
    // change a working wire format during a refactor this size.
    internal static partial class YamlConfigManager {

        internal static YamlConfigFile<CreatureLevelSettings> LevelSettings;
        internal static YamlConfigFile<CreatureColorizationSettings> ColorSettings;
        internal static YamlConfigFile<LootSettings> LootSettingsFile;
        internal static YamlConfigFile<CreatureModifierCollection> ModifierSettings;
        internal static YamlConfigFile<RaidConfiguration> RaidSettings;
        internal static YamlConfigFile<NemesisConfiguration> NemesisSettings;
        internal static YamlConfigFile<LocationResetConfiguration> LocationResetSettings;

        private static void RegisterConfigFiles() {
            // The ProtectionRule shorthand converter has to be in place before anything parses. It is the
            // only reason `PlayerBuiltPiece: Block` still works alongside the expanded mapping form.
            YamlFormat.AddTypeConverter(new ProtectionRuleYamlConverter());
            YamlFormat.AddTypeConverter(new BiomeYamlConverter());
            // Enums whose zero member is not a harmless fallback for a misspelled value. Faction's is Players, which
            // put raid and nemesis creatures on the player's side; TrainingDummy is the "keep the creature's own
            // faction" value those spawns already default to. LevelupCalculationStyle's is Gaussian; Linear is what an
            // omitted style means.
            TolerantEnumConverter.SetFallback(typeof(Character.Faction), Character.Faction.TrainingDummy);
            TolerantEnumConverter.SetFallback(typeof(LevelupCalculationStyle), LevelupCalculationStyle.Linear);

            LevelSettings = Register(new YamlConfigFile<CreatureLevelSettings>(ValConfig.LevelSettingsFileName) {
                RpcName = "SLS_LevelsRPC",
                Header = LevelSettingsHeader,
                Defaults = () => LevelSystemData.DefaultConfiguration,
                Apply = LevelSystemData.ApplyLoaded,
                // Generators expand into the chance tables of the live settings. What the file wrote is what goes back to it.
                ValueToWrite = () => LevelSystemData.AuthoredLevelSettings,
                AllowAdminEdit = true,
            });

            ColorSettings = Register(new YamlConfigFile<CreatureColorizationSettings>(ValConfig.ColorSettingsFileName) {
                RpcName = "SLS_ColorsRPC",
                Header = ColorSettingsHeader,
                Defaults = () => Colorization.defaultColorizationSettings,
                Apply = Colorization.ApplyLoaded,
                // Colours are cosmetic and Colorization.ApplyLoaded merges in missing default keys, so a partial
                // file is workable and a broken edit reverting to built-ins matches how this behaved before.
                OnFailure = ConfigFailurePolicy.RevertToDefaults,
                AllowAdminEdit = true,
            });

            LootSettingsFile = Register(new YamlConfigFile<LootSettings>(ValConfig.LootSettingsFileName) {
                RpcName = "SLS_CreatureLootRPC",
                Header = LootSettingsHeader,
                Defaults = () => LootSystemData.DefaultDropConfiguration,
                Apply = LootSystemData.ApplyLoaded,
                NeedsPrefabs = true,
                AllowAdminEdit = true,
            });

            ModifierSettings = Register(new YamlConfigFile<CreatureModifierCollection>(ValConfig.ModifiersFileName) {
                RpcName = "SLS_ModifiersRPC",
                Header = ModifiersHeader,
                Defaults = () => CreatureModifiersData.DefaultModifiers,
                Apply = CreatureModifiersData.ApplyLoaded,
                Validate = CreatureModifiersData.ValidateModifiers,
                // Stamps ModifiersVersion when the file already has every built-in modifier. Not a SchemaVersion:
                // the framework would stamp and rewrite on load unconditionally, and a file that is missing new
                // modifiers keeps its old version so the missing names keep being logged (ModifierConfigUpdate).
                MigrateInPlace = modules.Modifiers.ModifierConfigUpdate.StampIfNothingMissing,
                OnFailure = ConfigFailurePolicy.RevertToDefaults,
                NeedsPrefabs = true,
                AllowAdminEdit = true,
            });

            RaidSettings = Register(new YamlConfigFile<RaidConfiguration>(ValConfig.RaidSettingsFileName) {
                RpcName = "SLS_RaidsRPC",
                Header = RaidSettingsHeader,
                Defaults = () => RaidsData.DefaultConfiguration,
                Apply = RaidsData.ApplyLoaded,
                OnFailure = ConfigFailurePolicy.RevertToDefaults,
                // Same contract as NemesisSettings below: a file at any other version (or with no version at
                // all) is backed up beside itself and reset to this build's defaults, on the owner only.
                SchemaVersion = RaidsData.DefaultConfiguration.RaidVersion,
                GetSchemaVersion = RaidsData.GetSchemaVersion,
                SetSchemaVersion = RaidsData.SetSchemaVersion,
                Migrate = RaidsData.MigrateToCurrent,
                AllowAdminEdit = true,
            });

            NemesisSettings = Register(new YamlConfigFile<NemesisConfiguration>(ValConfig.NemesisSettingsFileName) {
                RpcName = "SLS_NemesisRPC",
                Header = NemesisSettingsHeader,
                Defaults = () => NemesisSystemData.DefaultConfiguration,
                Apply = NemesisSystemData.ApplyLoaded,
                // The version check used to be hand-rolled inside the load path, where it wrote with a bare
                // File.WriteAllText -- losing the header -- and, because that same method is the client's
                // receive path, made a CLIENT overwrite its own file when the server sent a mismatched
                // version. The framework only rewrites on the machine that owns the file.
                SchemaVersion = NemesisSystemData.DefaultConfiguration.NemesisVersion,
                GetSchemaVersion = NemesisSystemData.GetSchemaVersion,
                SetSchemaVersion = NemesisSystemData.SetSchemaVersion,
                Migrate = NemesisSystemData.MigrateToCurrent,
                AllowAdminEdit = true,
            });

            LocationResetSettings = Register(new YamlConfigFile<LocationResetConfiguration>(ValConfig.LocationResetSettingsFileName) {
                RpcName = "SLS_LocationResetRPC",
                Header = LocationResetHeader,
                Defaults = () => LocationResetData.BuildDefaultConfig(),
                Apply = LocationResetData.ApplyLoaded,
                MigrateInPlace = LocationResetData.RemoveRetiredBerriesGroup,
                NeedsPrefabs = true,
                AllowAdminEdit = true,
            });

            // Prefab names cannot be resolved during Awake, so anything whose validator or apply reaches
            // the prefab table gets a second pass once it exists.
            PrefabManager.OnPrefabsRegistered += () => RevalidateAll();

            // SavedData files -- ZoneData.yaml, ServerRaidSavedData.yaml, NemesisRemoteState.yaml,
            // LocationResetCatalog.yaml and the binary LocationResetState.dat -- deliberately stay outside
            // this framework. They are world state, written by the game rather than by a human, and giving
            // them sync channels or a watcher would be all risk and no benefit.
        }

        private const string LevelSettingsHeader = @"#################################################
# Star Level System Expanded - Level Settings
#
# Controls how creature levels roll and how stats scale with them: the base
# levelup chances, per-biome and per-creature overrides, night settings,
# distance-from-center bonuses, and reusable level generators.
#
# This file is SERVER AUTHORITATIVE: the server's copy is synced to every
# client, so edit it on the server (or hosting player). Edits apply live.
# Levels vs stars: level 1 has no stars, level 2 = 1 star, level 3 = 2 stars.
# Star caps: MaxLevel in the main .cfg caps creatures unless their biome sets a
# BiomeMaxLevelOverride, and an active boss-conditional tier can raise that cap
# (never lower it). MaxBossLevel caps bosses wherever they stand. A creature
# entry's CreatureMaxLevelOverride beats all of these.
#
# --- Levelup chances ---
# Every chance table is 'level: chance', the percent chance for a creature to
# reach that level. Values must DECREASE as the level rises. A calculator for
# building spreads lives at https://sls-levelspreadtool.netlify.app/
#
#   DefaultCreatureLevelUpChance:
#     1: 20
#     2: 10
#     3: 5
#
# --- BiomeConfiguration ---
# Per-biome overrides. The special 'All' biome is the baseline for every biome;
# a specific biome's values win where they are set. Example:
#
#   BiomeConfiguration:
#     All:
#       SpawnRateModifier: 1.1          # 1.0 = no change, 2.0 = 2x spawns
#       DistanceScaleModifier: 1.5      # how strongly distance bonuses apply here
#       DamageReceivedModifiers:        # make everything weak to poison
#         Poison: 1.5
#       NightSettings:
#         NightLevelUpChanceScaler: 1.5 # higher levels more likely at night
#     Meadows:
#       BiomeMaxLevelOverride: 4        # star cap inside this biome (bosses use MaxBossLevel)
#       CreatureSpawnsDisabled: [ Troll ]
#
# --- Custom biomes ---
# Biomes added by other mods, such as Expand World Data, work anywhere a biome
# does, in every config file. Use the biome's name. Its number works too, but
# Expand World Data can change that when its own file is reordered. A custom
# biome with no entry uses the 'All' entry alone, unless told where else to look:
#
#   BiomeFallbacks:
#     testgrove: BlackForest            # uses Black Forest's settings in every file
#     ashforest: None                   # never borrows from another biome
#   UseTerrainAsBiomeFallback: true     # others use the biome their terrain is built from
#
# A name that is not a biome in this world does nothing and is reported once when
# the world starts. The sls-biomes command lists the biomes and where settings come from.
#
# --- CreatureConfiguration ---
# Per-prefab overrides; these beat the biome values for that creature. Prefab
# names must match exactly (find them with VNEI or the Jotunn docs).
#
#   CreatureConfiguration:
#     Troll:
#       CreatureMaxLevelOverride: 11
#       CustomCreatureLevelUpChance: { 1: 100, 2: 50, 3: 5 }
#       CreatureBaseValueModifiers:     # 1.0 = vanilla for base values
#         BaseHealth: 1.05
#       CreaturePerLevelValueModifiers: # added per level above 1 (0.05 = +5%/level)
#         SizePerLevel: 0.05
#       MaxSizeScale: 3                 # never more than 3x its normal size (replaces MaximumCreatureScale)
#       RideableSizeFixes: false        # a creature with a saddle keeps the game's or its mod's own riding when scaled
#       RequiredModifiers: { Fire: Major }
#
# --- Boss per-level health and damage ---
# For anything the game counts as a boss, BossEnemyHealthMultiplier and
# BossEnemyDamageMultiplier in the main .cfg replace the biome's HealthPerLevel
# and DamagePerLevel, the same way a boss levelup curve outranks a biome one.
# A CreatureConfiguration entry naming that boss still wins over both.
#
# --- DistanceLevelBonus ---
# Extra levelup chance by distance (metres) from the world center or starter
# temple (see DistanceBonusIsFromStarterTemple in the main .cfg). Each band's
# table is ADDED to the base chances once a spawn is past that distance;
# EnableDistanceLevelBonus and EnableDistanceLevelScalingBonus in the main .cfg
# both have to be on for these to count, and the second ships off.
#
#   DistanceLevelBonus:
#     1250: { 1: 25, 2: 15 }
#     5000: { 1: 45, 2: 25, 3: 10 }
#
# --- Level generators ---
# Instead of hand-writing chance tables, generators expand a Min/Max level plus
# a curve style (Linear, Exponential, Gaussian, Table) into a table at load.
# Name them in CustomLevelupGenerators, then reference them anywhere a
# LevelupGeneratorRefs list exists (defaults, biomes, creatures, raids,
# nemesis spawns). When present, the generated curve REPLACES that section's
# chance table.
#
#   CustomLevelupGenerators:
#     late_game:
#     - MinLevel: 1
#       MaxLevel: 25
#       LevelUpChance: 0.35             # authored as a 0-1 fraction
#       LevelupCalculationStyle: Gaussian
#       GaussianOffset: 0.25
#       NightMultiplier: 1.5            # scales these chances at night only (1 = no change)
#   DefaultLevelupGeneratorRefs: [ late_game ]
#
# --- Boss levels ---
# BossLevelupGenerators (and BossLevelupGeneratorRefs) do the same for anything the game
# counts as a boss, filling BossCreatureLevelUpChance on load. A boss curve outranks the
# default, conditional and biome chances wherever a boss stands; a creature entry naming
# that boss still wins. Leave them out and bosses roll from the same chances as everything
# else. Either way MaxBossLevel caps them.
#
#   BossLevelupGenerators:
#   - MinLevel: 1
#     MaxLevel: 11
#     LevelUpChance: 0.3
#     LevelupCalculationStyle: Gaussian
#
# --- Table calculation style ---
# Linear/Exponential/Gaussian compute a curve from LevelUpChance; Table instead
# reads a hand-written table from LevelupChanceTablesBySpan and moves it onto
# the generator's own MinLevel..MaxLevel range. LevelUpChance and GaussianOffset
# are not used by Table.
#
# The values work like DefaultCreatureLevelUpChance: each one is the % chance to
# roll PAST that level, so they must go down from one level to the next. A
# value at or above the one before it means that level can never be rolled.
#
# LevelupChanceTablesBySpan is keyed by SPAN, the number of levels the generator
# covers (MaxLevel - MinLevel + 1), not by absolute level. Inside a table, key 1
# is the generator's MinLevel, key 2 is MinLevel + 1, and so on. That lets many
# generators with different ranges (e.g. one per biome, each shifted further
# out) share one table as long as they cover the same number of levels.
# Every span you use needs keys 1..span. A generator whose span has no table
# uses the Exponential curve (from its LevelUpChance) and logs one warning.
# Raid and nemesis generators using Table read their tables from this file too.
#
# BossLevelupChanceTablesBySpan is the same thing for boss curves only. A Table
# generator in BossLevelupGenerators or BossLevelupGeneratorRefs looks there first
# and falls back to LevelupChanceTablesBySpan for a span with no entry, so bosses
# can have their own chances at the same length as any other curve.
#
#   LevelupChanceTablesBySpan:
#     4: { 1: 30, 2: 15,   3: 5,      4: 0.01 }
#     5: { 1: 30, 2: 16,   3: 6.8333, 4: 2.5,  5: 0.01 }
#     6: { 1: 30, 2: 17.5, 3: 8.5,    4: 3.0,  5: 1.0, 6: 0.01 }
#
#   BossLevelupChanceTablesBySpan:
#     4: { 1: 60, 2: 35, 3: 10, 4: 0.01 }
#
#   CustomLevelupGenerators:
#     late_game:
#     - MinLevel: 3            # levels 3..8 = 6 levels, so this uses table 6:
#       MaxLevel: 8            # 30% roll past level 3, 17.5% past level 4, ...
#       LevelupCalculationStyle: Table
#
# The tables shipped in the default file are examples; no default generator
# uses them. The quick configure panel can also edit the table for its default
# generator, and the boss curve's own table.
#
# --- Boss-conditional levelup chances ---
# With EnableConditionalCreatureLevelupChance on, older biomes get harder as
# world bosses fall, working from your own settings. ConditionalBossKeyOrder
# lists boss keys from earliest to latest progression, and the latest defeated
# one counts. Changes apply as soon as a boss key is set or removed.
#
# A biome earns one difficulty increase per boss from its own on, less
# ConditionalBiomeDelay: at 1, the Elder raises the Meadows but not the Black
# Forest; at 0, Eikthyr raises the Meadows. ConditionalDifficultyIncreases is
# the most a biome can get. Every increase gives the biome ConditionalIncreaseBonus
# once more:
#
#   ConditionalIncreaseBonus:
#     ExtraStars: 1          # stars added to the biome's cap, never past MaxLevel;
#                            # -1 = equal steps reaching MaxLevel with the last boss
#     ChanceIncrease: 0.1    # level chances x1.1 after one increase, x1.2 after two
#     LevelBonus:            # % added to the chance to roll past each level,
#       1: 2                 # like a DistanceLevelBonus ring
#       2: 1
#       3: 0.5
#
# One raise per biome when its own boss falls: ConditionalBiomeDelay: 0 and
# ConditionalDifficultyIncreases: 1. A rising tide, where every boss raises its
# own biome and all those before it: ConditionalBiomeDelay: 0 and
# ConditionalDifficultyIncreases: 8. A biome with no cap of its own, or one already
# at or above MaxLevel, keeps its cap. A creature entry with its own curve still
# wins, and bosses keep MaxBossLevel. 'sls-boss-scaling' in the console shows what
# each biome has, and the quick configure panel's Level Scaling page previews it.
#
# ConditionalCreatureLevelupChance can set fixed levels for a boss and biome
# instead: defeated-boss global key -> biome -> generator, with 'All' as that
# entry's fallback biome. The latest defeated key that has an entry applies, and
# the order of entries in the file does not matter. Those replace the biome's own
# curve AND its minimum level, and their MaxLevel can raise the biome's cap, even
# past MaxLevel.
#
#   ConditionalBossKeyOrder:
#   - defeated_eikthyr
#   - defeated_gdking
#   - defeated_bonemass
#   - defeated_dragon
#   - defeated_goblinking
#   - defeated_queen
#   - defeated_fader
#   - defeated_frozenking_p3
#
# Add modded boss keys where they fall in your progression. An entry whose key
# is not listed only applies while no listed key is defeated (a warning names
# it at load). Leaving the list out uses the vanilla order above.
#################################################";

        private const string ColorSettingsHeader = @"#################################################
# Star Level System Expanded - Creature Level Color Settings
#
# Tints creatures by their star count so higher-star creatures are readable at
# a glance. Needs EnableColorization in the main .cfg. Server authoritative;
# edits apply live.
#
# Every table here is keyed by STAR COUNT: entry 1 is a 1-star creature
# (level 2), entry 2 is 2 stars, and so on. A star with no entry keeps the
# creature's normal look.
#
# A color entry is a set of SHIFTS applied to the creature's material, each
# ranging -1 to 1 with 0 meaning unchanged:
#   Hue:        rotates the color (-1/1 = full wrap, small values shift tone)
#   Saturation: negative washes color out, positive deepens it
#   Value:      negative darkens, positive brightens
#   IsEmissive: true adds a glow of the resulting color
#
# --- DefaultLevelColorization ---
# The fallback tint per star for every creature without its own entry:
#
#   DefaultLevelColorization:
#     1: { Hue: 0,     Saturation: 0,    Value: -0.05 }
#     2: { Hue: 0.05,  Saturation: 0.1,  Value: -0.1 }
#     3: { Hue: -0.2,  Saturation: 0.2,  Value: -0.1, IsEmissive: true }
#
# --- CharacterSpecificColorization ---
# Per-prefab tints that beat the defaults. Prefab names must match exactly.
#
#   CharacterSpecificColorization:
#     Boar:
#       1: { Hue: 0,    Saturation: 0, Value: -0.05 }
#       2: { Hue: 0.1,  Saturation: 0, Value: -0.05 }
#
# --- CharacterColorGenerators ---
# Builds a per-star ramp automatically by blending between two colors across a
# star range, so long star spreads do not need hand-written entries:
#
#   CharacterColorGenerators:
#     Greydwarf:
#     - RangeStart: 1
#       RangeEnd: 15
#       StartColorDef: { Hue: 0,    Saturation: 0,   Value: 0 }
#       EndColorDef:   { Hue: -0.8, Saturation: 0.3, Value: -0.1 }
#       CharacterSpecific: true     # write into this creature's own table
#       OverwriteExisting: false    # keep any hand-written entries in the range
#
# A partial file is fine: any star the file does not define falls back to the
# built-in defaults, and a file that fails to parse reverts to them entirely.
#################################################";

        private const string LootSettingsHeader = @"#################################################
# Star Level System Expanded - Creature loot configuration
#
# Custom drop tables for creatures and world objects, with level-aware scaling
# that replaces vanilla's doubling-per-star. Server authoritative; edits apply
# live. How amounts grow with level is picked by LootDropCalculationType in the
# main .cfg: PerLevel (linear), Exponential, or ChancePerLevel (linear amounts,
# and drop chances that grow with level).
#
# The console command sls-loot-dump writes the fully resolved loot tables for
# this world out as a reference.
#
# --- CharacterSpecificLoot ---
# Keyed by creature prefab name. An entry REPLACES that creature's vanilla
# drops entirely - list everything it should drop. Creatures without an entry
# keep their vanilla drops (still level-scaled by the setting above).
#
#   CharacterSpecificLoot:
#     BlobElite:
#     - Drop:
#         Prefab: Ooze                # item or creature prefab to drop
#         Min: 2                      # base amount range at 0 stars
#         Max: 3
#         Chance: 1                   # 0-1 chance for this drop line
#       AmountScaleFactor: 0.5        # how strongly the amount scales per level
#     - Drop:
#         Prefab: TrophyBlob
#         Chance: 0.1
#       ChanceScaleFactor: 0.01       # chance grows with level instead of amount
#       MaxScaledAmount: 1            # hard cap on the scaled amount
#
# Other per-drop options:
#   DoesNotScale: true                # drop the base range at every level
#   Drop.DontScale: true              # same, expressed on the inner drop
#   ScalebyMaxLevel: true             # amount interpolates Min->Max across the
#                                     # configured MaxLevel instead of per-level
#   UseChanceAsMultiplier: true       # use the chance value as the level scale
#   UntamedOnlyDrop / TamedOnlyDrop: true
#   Drop.OnePerPlayer: true           # one copy per nearby player
#
# --- NonCharacterSpecificLoot ---
# The same idea for trees, rocks, destructibles and pickables, keyed by prefab
# name (e.g. Pickable_Turnip, MineRock_Tin). Uses the same Drop block plus
# AmountScaleFactor / ChanceScaleFactor / MaxScaledAmount.
#
# --- LootScalingStartLevel ---
# Optional. The star a creature's loot starts scaling at, drop chances included.
# Creatures with fewer stars drop what one without stars does. A creature's own
# entry comes first, then its biome's, then the biome All.
#
#   BiomeConfiguration:
#     DeepNorth:
#       LootScalingStartLevel: 5
#   CreatureConfiguration:
#     TrollFrost:
#       LootScalingStartLevel: 6      # 0-5 stars drop base loot, 6 stars scales
#                                     # as 1 star normally does, 7 as 2 stars
#
# A creature's biome is the one the game's spawn table has it in, not the one it
# dies in as in LevelSettings.yaml. When that is several, the first of them
# listed here is used. Creatures that are not in the spawn table, such as those
# of dungeons and camps, use the biome they die in.
#
# --- Distance scaling ---
# Optional extra loot the further from the world center the drop happens.
# ChanceScaleFactorBonus additionally raises sub-100% drop chances with distance:
#
#   EnableDistanceLootModifier: true
#   DistanceLootModifier:
#     2000: { MinAmountScaleFactorBonus: 0.1, MaxAmountScaleFactorBonus: 0.2 }
#     5000: { ChanceScaleFactorBonus: 0.05 }
#################################################";

        private const string ModifiersHeader = @"#################################################
# Star Level System Expanded - Creature Modifier Configuration
#
# Tunes the creature modifiers (affixes): which ones can roll, how likely each
# is, how strong it is, and which creatures/biomes it is allowed on. Server
# authoritative; edits apply live.
#
# Modifiers come in three pools: MajorModifiers, MinorModifiers and
# BossModifiers. How MANY a creature rolls (and the chance per slot) comes from
# the main .cfg (MaxMajorModifiers etc.) and can be overridden per creature in
# LevelSettings.yaml. This file configures the modifiers themselves.
#
# IMPORTANT: a NON-EMPTY pool section REPLACES the built-in list for that pool.
# If you write a MajorModifiers section, list every major you want active - a
# modifier you leave out stops rolling. An absent section keeps the defaults.
# Valid modifier names are exactly the keys in the generated default sections
# (Brutal, Fast, Big, Small, Alert, Fire, Frost, Poison, Lightning, ElementalChaos,
# Reflection, StaminaDrain, EitrDrain, Resist*, SoulEater, LifeLink, Splitter,
# Lootbags, FireNova, FrostNova, PoisonNova, LightningNova, Evolving, Stalward,
# Regenerating, Vampiric, Shielded, BossSummoner, EarthCaller, ...). New modifiers can only be
# added through the mod API, not from yaml. Big and Small never roll on the same creature.
#
# ModifiersVersion records which release's built-in modifiers this file has been checked
# against. When an update adds modifiers this file does not list, their names are logged as a
# warning. Setting it to the current number by hand keeps your own list as it is.
#
# Each entry:
#
#   MajorModifiers:
#     Fire:
#       Enabled: true
#       SelectionWeight: 10          # relative weight against the other entries
#       Config:
#         BasePower: 0.3             # meaning is per-modifier; for the damage
#         PerlevelPower: 0.01        # affixes these are fractions of the hit
#       UnallowedCreatures: [ Deer, Hare, Chicken, Hen ]
#       AllowedCreatures: []         # non-empty = ONLY these creatures
#       AllowedBiomes: []            # non-empty = ONLY these biomes (custom biome names work, see LevelSettings.yaml)
#
# Power semantics: effective power = BasePower + PerlevelPower * level. For
# damage affixes (Fire, Frost, ElementalChaos, ...) that is a fraction of the
# hit added as that element; for resists it is the damage reduction; for
# SoulEater/LifeLink/Splitter it drives their growth/split/link strength; for
# Reflection it is the chance (0-1) that a projectile hitting it is reflected;
# for Small it is the most of its size a creature can lose; for Stalward it is the
# share of stagger it ignores; for Regenerating the share of its maximum health it
# heals per second once unhurt; for Vampiric the share of the health its hits take
# that it heals; for Shielded the size of its shield as a share of maximum health;
# for the death novas and EarthCaller the damage as a multiple of the creature's own hit.
# Some modifiers read extra keys from Config (e.g. the drain modifiers accept
# BlockReduction / ParryReduction / DodgeReduction, Reflection accepts
# ReflectedDamage, the fraction of the damage a reflected shot keeps, and Small
# accepts DamageReduction, the damage lost at the full shrink, and MinimumRoll,
# the least share (0-1) of the full effect each Small creature rolls; Stalward
# accepts MaxReduction, the most stagger it can ever ignore; Regenerating accepts
# OutOfCombatDelay, the seconds without being hit before it heals; Shielded accepts
# RegenDelay, the seconds without being hit before the shield refills, and
# RegenDuration, the seconds an empty shield takes to fill; EarthCaller accepts
# FirstCastDelay, the most seconds into a fight before its first spikes,
# MinInterval and MaxInterval, the range its random wait between later spikes is drawn
# from, Delay, the seconds a spot rumbles before the spike erupts, Radius, the
# metres the spike's hit reaches around that spot, Range, how far
# from the boss players are targeted, and LaunchSpeed, how hard a spike throws them
# upward), and
# BossSummoner uses BiomeObjects to pick its summons per biome and accepts
# SummonStarLimit, the share (0-1) of the summoner's stars its summons may
# have, rounded down (default 0.5, negative = no limit):
#
#   BossModifiers:
#     BossSummoner:
#       SelectionWeight: 10
#       Config:
#         BasePower: 10              # max concurrent summons
#         PerlevelPower: 120         # seconds between summon waves
#         BiomeObjects:
#           Meadows: [ Greyling ]
#           Plains: [ Goblin, GoblinShaman ]
#         Config:
#           SummonStarLimit: 0.5     # a 4 star summoner summons at most 2 stars
#
# --- ModifierGlobalSettings ---
#   ModifierGlobalSettings:
#     GlobalIgnorePrefabList: [ piece_TrainingDummy ]   # never roll modifiers
#
# The console commands sls-mod-give and sls-mod-remove add a modifier to, or
# take one off, nearby creatures for testing.
#################################################";

        private const string RaidSettingsHeader = @"#################################################
# Star Level System Expanded - Raid Settings
#
# Defines the SLS raid events that replace vanilla random events. Per-player:
# the server checks each player's progression keys and cooldowns and starts
# raids on eligible players. Set UseVanillaRaidConfiguration in the main .cfg
# to true to disable all of this and keep vanilla events.
#
# SERVER AUTHORITATIVE: the server's copy is synced to clients; editing this
# on a client does nothing. Edits apply live.
#
# DO NOT edit RaidVersion: a version that does not match this build resets
# the whole file to the defaults on load. A file at version 2 or later is
# upgraded instead: new raids are added, shipped raids you have not changed get
# their new values and everything else is kept. The previous file is saved next
# to this one as RaidSettings.yaml.v<old version>.<date>.bak first, so your own
# raids can be copied back in.
#
# --- GlobalSettings ---
#   GlobalSettings:
#     DisableAllRaids: false
#     PlayerBasedRaids: true         # raids target individual players
#     GlobalRaidIntervalScalar: 2    # multiplies every raid's cooldown: >1 = raids less often
#     GlobalRaidChanceScalar: 0.5    # multiplies every raid's activation chance
#     RaidCreatureDensity: 2         # 1-6, how crowded the raids below already are
#     PauseBeforeCompleted: 30       # seconds a raid stays active after its Duration so its
#                                    # creatures can be finished off; killing them all ends it early
#
# The world's own Raids modifier applies on top of both scalars the way vanilla
# applies it to its events: None starts no raids, Less (1.5x) and Much less (2x)
# lengthen cooldowns and divide chances by the same amount, More and Much more
# shorten and raise them.
#
# RaidCreatureDensity is a record, not a multiplier: nothing reads it while a
# raid runs. The quick configure panel's ""Raid creature density"" slider
# rewrites every SpawnGroupSize and MaxSpawned below when you move it (never
# below 1) and stamps where it left them here. The next move rescales counts
# still as shipped from the raids' designed numbers, and counts you changed
# from the file as written, so neither compounds. 3 is those designed numbers,
# new files ship at 2, 1 is roughly vanilla sized and 6 is not meant to be
# survivable. Edit the slider rather than this number - changing it by hand
# only makes the next slider move scale by the wrong amount.
#
# --- Raids ---
# Each raid: what unlocks it, how it announces itself, and what it spawns.
#
#   Raids:
#   - Name: my_swamp_raid            # unique; also used for cooldown tracking
#     Duration: 120                  # seconds of active spawning
#     RaidActiveTillDefeated: false  # true: after Duration, stays active until its creatures die (at most
#                                    # RaidActiveTillDefeatedMaxSeconds from the main .cfg); false (default)
#                                    # waits PauseBeforeCompleted from GlobalSettings instead
#     RaidCoolDownMinutes: 240       # per-player cooldown for THIS raid
#     EventRange: 96                 # radius of the event circle
#     StartMessage: $SLS_my_raid_start   # localization tokens or plain text
#     EndMessage: $SLS_my_raid_end
#     ForceEnvironment: SwampRain    # weather while the raid runs; None leaves the weather as it is
#     ForceMusic: ZCombatEventL2     # combat music layer
#     Activation:
#       Chance: 25                   # 0-100, rolled each raid check
#       RequiredGlobalKeys: [ defeated_gdking ]    # world progression gates
#       RequiredPlayerKeys: [ KilledTroll ]        # per-player keys (all needed)
#       AnyRequiredPlayerKeys: []    # any one of these is enough
#       NotRequiredGlobalKeys: []    # blocks the raid when present
#       NearBaseOnly: false          # true: only while the player is within 30m of a base piece (workbench, fire, bed...)
#       PauseIfNoPlayerInArea: true
#     Spawns:
#     - PrefabName: Draugr
#       SpawnInterval: 13            # seconds between spawn waves
#       SpawnChance: 100             # chance per wave
#       SpawnGroupSize: 2            # creatures per wave
#       MaxSpawned: 6                # cap on this entry's living creatures
#       MaxSpawnTriggers: 0          # 0 = unlimited waves during the duration
#       InitalSpawnDelay: 0
#       CreatureAI: HuntPlayer       # HuntPlayer (default), Alerted or AgitatedByBuild
#                                    # Raid and nemesis spawns are always woken, so cave dwellers such as
#                                    # Ulv and Fenring_Cultist engage immediately instead of spawning asleep.
#       Faction: Undead
#       LevelMin: 3                  # rolled levels are raised to at least this
#       LevelMax: 10                 # and capped here; 0 or left out = MaxLevel from the main .cfg
#       UseRaidLevelSystem: true     # roll levels from the tables below
#       CustomCreatureLevelUpChance: { 3: 100, 5: 50, 10: 5 }
#       LevelupGeneratorRefs: []     # or reference LevelSettings generators
#       RequiredModifiers: { Fire: Major }
#       ModifiersNotAllowed: [ Splitter ]
#
# Raid start/end messages support localization tokens ($...), and the shipped
# raids are a good reference for working key/environment/music values.
#################################################";

        private const string NemesisSettingsHeader = @"#################################################
# Star Level System Expanded - Nemesis Settings
#
# The Nemesis system reacts to how each player is doing: a hidden per-player
# score rises as they fight well and falls when they die, and score-gated
# events (stronger spawns, ambushes, minibosses) trigger against players who
# are doing too well. Needs EnableNemesisSystem in the main .cfg. Server
# authoritative; edits apply live.
#
# DO NOT edit NemesisVersion: a version that does not match this build resets
# the whole file to the defaults on load, unless this build can update it.
#
# NOTE: AvailableMiniBosses is written by the SERVER at runtime - minibosses
# created from player killers are added and spawned ones are removed, and the
# file is rewritten each time. Treat that section as state, not hand-config.
#
# --- ScoreSystem ---
# How the hidden score moves. Score decays toward NeutralScore over time.
#
#   ScoreSystem:
#     MinScore: 0
#     NeutralScore: 600
#     MaxScore: 1000
#     ScoreIntervalSeconds: 30       # how often the score recalculates
#     DecayPerUpdate: 30
#     MeleeDamageDealtFactor: 0.5    # score gained per point of damage dealt
#     RangedDamageDealtFactor: 0.25
#     MagicDamageDealtFactor: 0.3
#     DamageTakenFactor: 1           # score LOST per point of damage taken (sign ignored)
#     BossKillBonus: 250
#     DeathScoreReduction: 500
#     NearbyPlayerRadius: 25         # players near each other share score drift
#     NearbyAveragingWeight: 0.05
#
# --- ChanceChanges ---
# Named, chance-based ops evaluated when a creature spawns near a player and
# the action cooldown allows. Actions: ChangeLevel, AddModifier,
# RemoveModifier, Spawn, SpawnMiniboss.
#
#   ChanceChanges:
#     CreatureOps:
#       Ocean Serpent Attack:
#         Enabled: true
#         Action: Spawn
#         Chance: 0.3                          # 0-1 roll each opportunity
#         ScoreThreshold: 7000                 # only above this score
#         RequiredGlobalKeys: [ defeated_gdking ]
#         AllowedBiomes: [ Ocean ]
#         ScoreChange: -1000                   # applied when the op fires
#         ExtraCooldownSeconds: 300
#         PlayerReqs:                          # optional player-state gates
#           PlayerCurrentBiome: Ocean
#           MinBiomeHistory: 2                 # time spent recently in that biome
#         SpawnConfig:
#         - Prefab: Serpent
#           CreatureAI: HuntPlayer
#           Faction: SeaMonsters
#           SpawnGroupSize: 1
#
# --- GaurenteedChanges ---
#   GaurenteedChanges:
#     FirstBossSetLevel: true        # the first time a player meets a boss...
#     FirstBossLevel: 0              # ...force it to this level (0 = base)
#
# --- Miniboss creation ---
# CreateMinibossFromPlayerKiller turns the creature that kills a player into a
# named miniboss added to the pool; NemesisMinionTemplatesByBiome defines the
# escorts spawned with a miniboss, per biome.
#
# --- Global key gates ---
# MinibossKeysByBiome holds back a biome's minibosses by world progress, both remote ones
# and those of SpawnMiniboss ops, player-made ones included. All covers every biome
# without its own entry. A boss in BossCandidatesByBiome, the BossSpawn of a pool entry
# and an op's SpawnConfig entries take the same two lists for themselves alone.
#
#   MinibossKeysByBiome:
#     Plains:
#       RequiredGlobalKeys: [ defeated_dragon ]         # all of these must be set
#       NotRequiredGlobalKeys: [ defeated_goblinking ]  # and none of these
#
# --- RemoteSpawning ---
# Server-driven ambient minibosses placed around the world (also gated by the
# EnableNemesisRemoteSpawning setting in the main .cfg):
#
#   RemoteSpawning:
#     Enabled: true
#     CheckIntervalMinutes: 30       # placement cycle
#     MaxSpawnsPerInterval: 3
#     MaxConcurrentTotal: 10         # live bosses across every biome
#     MaxConcurrentPerBiome:         # each listed biome is filled up to its number;
#       Meadows: 3                   # a biome left out gets no remote bosses.
#       Plains: 4                    # Custom biome names work, see LevelSettings.yaml
#     BiomeRadiusRanges:             # metres from the world center a biome's bosses
#       Meadows: { Min: 100, Max: 3000 }   # are placed within (Max 0 = world edge).
#                                    # A biome without one can have them anywhere it is.
#                                    # Ignored in a resized world.
#     BossCandidatesByBiome:         # archetypes used when the pool is empty.
#                                    # Ocean bosses and their minions are only
#                                    # creatures that live in water (Serpent).
#       Plains:
#       - Prefab: GoblinBrute
#         ForcedLevel: 12
#         SelectionWeight: 1
#     ShowMapPin: true
#     PinShowsBossName: true
#     BossesHuntPlayers: true        # bosses hunt the nearest player like their minions;
#                                    # false uses each candidate's own CreatureAI
#
# NemesisBossLootTables adds biome-keyed bonus loot to remote bosses (not their
# minions, which keep their normal drops), using the same drop blocks as
# LootSettings.yaml: Chance is a fraction, so 0.25 is 25% and 1 always drops.
# The console command sls-nemesis-spawn places a remote boss for testing,
# sls-nemesis-cleanup removes Nemesis spawns from the world (all of them, or
# those within a range of you), and sls-nemesis-score inspects or sets a
# player's score.
#################################################";

        private const string LocationResetHeader = @"#################################################
# Star Level System Expanded - Location Reset Settings
#
# Resets overworld locations, dungeons, vegetation, ores and pickables so they can be
# looted again. Sweeps run server-side, in the background, away from players (see 'What
# holds a reset back' below). Timers are in real-world hours. NOTHING resets until both the
# EnableLocationReset BepInEx setting and the Enabled flag below are turned on.
#
# --- Reset groups: start here ---
# ResetGroups is where the work happens. A group both ENABLES a set of targets and gives them
# their settings, in one block:
#
#   ResetGroups:
#     Ores:
#       Enabled: true
#       ResetHours: 48
#       ResetTerrain: true
#       Members: [rock4_copper, MineRock_Tin, silvervein, rock3_silver, mudpile_beacon]
#
# Groups stand on their own - a member needs no entry anywhere else in this file. To turn a whole
# category off, set its Enabled: false; to drop one target, remove it from Members. If two groups
# claim the same prefab the shorter interval wins and the other is named in a warning. A member
# name this world has nothing for is warned about at load, never fatal.
#
# A member can also be a category token, $Mineable or $Pickable, which expands to everything this
# world PLACES carrying that component, and so covers modded content too. Unlike a named member a
# token stops there: one-off pickups that only exist inside dungeons are not swept up by it, so
# name those explicitly if you want them. $Pickable includes berry bushes.
#
# MinDistance / MaxDistance limit a group to a ring around spawn (MaxDistance 0 = no outer limit).
# A scoped group applies only inside its range; outside it, its members fall back to whatever
# unscoped group covers them.
#
# --- Locations and Vegetation: overrides only ---
# Both ship EMPTY and can usually stay that way. Add a key only to override one target, or to
# enable something no group covers. Values resolve entry -> group -> Defaults, so a per-prefab
# setting always beats its group:
#
#   Locations:
#     Eikthyrnir:
#       ResetHours: 12      # BossAltars still enables it; this just retimes it
#
# For the full list of names this world can reset - including everything other mods add - run
# the console command sls-loc-dump. It writes SavedData/LocationResetCatalog.yaml as a
# reference; that file is a dump, not a config, and editing it does nothing.
#
# --- Scheduling: ResetHours or ResetSchedule ---
# ResetHours is elapsed time since a target last reset, so a 24h timer drifts a little later
# every cycle. ResetSchedule is a cron expression instead, for a fixed time of day:
#
#   ResetGroups:
#     Ores:
#       ResetSchedule: 0 3 * * *      # 03:00 every day
#     Foraging:
#       ResetSchedule: '*/30 * * * *' # every 30 minutes (quote anything starting with *)
#
# Fields are: minute hour day-of-month month day-of-week, with * , - and */n. Day-of-week is
# 0-6 (0 = Sunday) or SUN-SAT; months are 1-12 or JAN-DEC. The macros @hourly, @daily,
# @midnight, @weekly, @monthly and @yearly also work.
#
# Times are the SERVER'S LOCAL TIME, not UTC or in-game time. On the day the clocks go
# forward, a schedule inside the skipped hour runs as soon as the hour ends; on the day they
# go back it still runs once.
#
# Two gotchas worth knowing:
#   - If BOTH day-of-month and day-of-week are restricted, a day matching EITHER one fires.
#     0 0 1 * MON is the 1st of the month AND every Monday, not only Mondays that land on the
#     1st. Every cron behaves this way.
#   - BiomeRates and DistanceBands do NOT scale a cron schedule - there is no sensible way to
#     halve 'every Tuesday at 3am'. A rate of 0 still excludes the chunk entirely.
#
# ResetHours and ResetSchedule resolve as one unit, entry -> group -> Defaults: the first
# level that sets either one owns the timing, so a per-prefab ResetHours still overrides its
# group's ResetSchedule. Where a single level sets both, the schedule wins and it is logged.
# An invalid expression is logged and that target falls back to ResetHours.
#
# --- Targeting resets: BiomeRates and DistanceBands ---
# Both are multipliers applied on top of each entry's own ResetHours, so 1.0 changes
# nothing and they stack:  effective hours = ResetHours x biome rate x band rate.
# Use them to focus resets on the areas players actually strip.
#
#   BiomeRates:
#     Meadows: 0.5        # everything in the Meadows returns twice as fast
#     Mistlands: 2.0      # ...and half as fast out in the Mistlands
#     testgrove: 0.5      # custom biome names work too, see LevelSettings.yaml
#   DistanceBands:
#   - Inner: 0            # metres from spawn (or from world centre - see
#     Outer: 3000         # DistanceBonusIsFromStarterTemple in the BepInEx config)
#     Multiplier: 0.5     # the hub recovers twice as fast
#
# A rate of 0 EXCLUDES that biome or band from resets entirely - it does not mean
# 'instantly'. Outer: 0 means the band has no outer limit. A chunk matching no band is
# left at 1.0, so a partial band list never disables the rest of the world.
#
# --- What holds a reset back ---
# Ore, pickables and vegetation are judged by their CHUNK: nobody within PlayerSafeRadius
# (default 256m) of the chunk centre, and no blocking player object in the chunk or within
# ProtectionRadius of it in a neighbour.
#
# Locations are judged by their own ground instead, so a build elsewhere in the same chunk no
# longer holds one back:
#   - the surface waits while a player on the surface is within LocationPlayerRadius (default
#     120m) of the location, or while a blocking player object stands within
#     Defaults.LocationBuffer (default 10m) of everything the reset touches - the location's
#     radius, any terrain it resets, and any of its own objects standing further out;
#   - a dungeon's interior waits only while a player is inside it. If it holds a tombstone,
#     dropped item or player build, it also waits until no player is close enough to have it
#     loaded, so nothing kept inside falls out while the rooms are rebuilt;
#   - a dungeon whose surface is held back still has its INTERIOR rebuilt, and its surface is
#     left exactly as it was. Tombstones, dropped items and player builds inside are kept.
#
#   PlayerSafeRadius: 256        # top level
#   LocationPlayerRadius: 120    # top level
#   Defaults:
#     LocationBuffer: 10
#
# --- Protection: the three actions ---
# Every Protection category takes one of three actions:
#
#   Block     the reset is held back while the object is there - the chunk's ore and
#             vegetation, or a location's surface, depending on what it stands near. The
#             safest, and the default for everything except dropped items
#   Preserve  the object is kept, and the reset goes ahead around it
#   Ignore    the object is ordinary resettable content and IS DELETED
#
# DroppedItem ships as Preserve, so loot a player left on the ground survives a reset without
# holding the chunk back. If you ever see items piling up inside a location, set it to Ignore
# and they will be cleared with everything else.
#
# --- Ignored prefabs ---
# Each category can also list individual prefabs exempt from it. An ignored prefab neither
# blocks a chunk from resetting nor survives one - IT IS DELETED. fire_pit ships ignored
# because one abandoned campfire otherwise freezes a chunk (and its 8 neighbours) forever,
# and a campfire sitting on an ore spawn stops that ore ever coming back.
#
# The exemption only reaches objects that are IN that category to begin with. Every player
# category is detected by the creator stamped on the object, so ignoring wood_floor drops the
# protection from decking a PLAYER left behind and does nothing to the identical wood_floor
# that world generation put in a house - that one was never protected as player property, and
# is restored or left alone by its location's own rules.
#
#   Protection:
#     PlayerBuiltPiece:
#       Action: Block
#       Ignored:
#       - fire_pit
#
# Tombstones can never be ignored, and anything in ProtectedPrefabs wins over an ignore.
# Tamed creatures are never deleted, whatever the categories or ignore lists say.
#
# --- Per-group and per-entry Protection: scoped ignores ---
# Protection can be set at three levels: Defaults (everywhere), a reset group (chunks
# holding that group's content), and a single Locations/Vegetation entry (chunks holding
# that one target). Rules resolve entry -> group -> Defaults per CATEGORY, and an override
# replaces the whole rule for that category - Action AND Ignored list together. A group
# that writes its own PlayerBuiltPiece rule therefore no longer inherits the fire_pit
# ignore from Defaults in its chunks; re-list it if you still want it.
#
# An override applies to every protection decision for the chunks it governs: whether the
# chunk is blocked from resetting at all, and what survives the reset when it runs. This is
# how you stop player litter freezing a resource group without loosening protection
# anywhere else. Both rule forms work here, same as in Defaults - a bare action, or a
# mapping with an Ignored list:
#
#   ResetGroups:
#     Ores:
#       ResetHours: 48
#       Members: [rock4_copper, MineRock_Tin]
#       Protection:
#         PlayerBuiltPiece: Ignore        # player builds neither block ore chunks nor
#                                         #   survive their reset - they are DELETED by it
#         PlayerBaseEffect: Ignore        # nor does a base, like a workbench left on the
#                                         #   spawn (see Player bases below)
#         Container:
#           Action: Block                 # chests still block ore chunks...
#           Ignored: [piece_chest_wood]   # ...except plain wood chests, which are deleted
#
#   Locations:
#     TrollCave02:
#       Protection:
#         PlayerBuiltPiece: Ignore        # scoped to chunks holding this one location
#
# Which chunks a group governs is decided by CONTENT, not distance: a chunk is governed by
# the location recorded in it plus every configured vegetation prefab the sweep has seen
# there. A blocking object standing in a neighbouring chunk (within ProtectionRadius) is
# judged by the rules of the chunk being reset, and a chunk holding nothing configured is
# always judged by Defaults alone.
#
# Where the content of two groups shares a chunk, the stricter rule wins per object: an
# ignore takes effect only when every governing target agrees, so relaxing the Ores group
# can never expose a crypt that happens to share the chunk. A disabled target gets no vote.
# And remember that only pieces a player actually BUILT block in the first place -
# world-generated furniture never does - so these ignores exist for genuine player litter,
# like the workbench abandoned on an ore spawn.
#
# Two categories never take a group or entry override: Ward (a player's explicit claim on
# an area) and Tombstone (their dropped gear). Defaults alone govern those two, and an
# override for either is dropped with a warning at load. ProtectedPrefabs also still wins
# over every ignore, at every level.
#
# --- ProtectionRadius ---
# How far from a chunk's centre a player build still protects that chunk's ore, pickables
# and vegetation, in metres. Default 48. The scan always reads a chunk and its 8 neighbours,
# so 96 means the whole 3x3 block protects, and is the most it can ever see; values are
# clamped to 32-96. Locations do not use it - see LocationBuffer above.
#
# Lower it if too little ore and vegetation is resetting: at the full 96m one forgotten
# chest protects nine chunks. Raise it if players report builds near a chunk edge being
# cleared.
#
#   Defaults:
#     ProtectionRadius: 48
#
# --- Player bases (PlayerBaseEffect) ---
# A chunk is also blocked while any part of it lies inside a player's base: the PlayerBase
# area vanilla puts around a workbench and similar pieces, the one that stops monsters
# spawning. That area's own reach decides it, not ProtectionRadius, so a base in the next
# chunk over holds this one only if it actually extends across the line. A location's
# surface is held the same way when a base reaches its ground plus LocationBuffer. Only pieces a
# player built count, and a prefab ignored under PlayerBuiltPiece projects no base either -
# the shipped fire_pit ignore covers both. Groups and entries can override it like any
# other category.
#
# Only Block does anything for this category. Preserve and Ignore both just let the chunk
# reset; whether the base piece itself survives is still decided by its PlayerBuiltPiece rule.
#
# --- ExtraTerrainRadius ---
# Per location: metres of terrain reset BEYOND the location's own radius, for the ramps and
# moats players dig around the outside. Clamped to ProtectionRadius minus 32m (so 16m at the
# default); raising ProtectionRadius raises this ceiling with it. Whatever terrain a location
# resets is part of the ground checked for player property, plus LocationBuffer.
#
# --- Advanced sections, omitted while unused ---
# These four are left out of the generated file because their defaults are right for almost
# every server. Add the section by hand to use one; anything you leave out keeps its default.
#
#   ProtectedPrefabs: [portal_wood]   # always block a reset, whatever category detection says
#
#   DistanceBands: []                 # see the section above
#
#   InPlaceRefresh:                   # tier 1: refresh ZDO state without loading the zone
#     Pickables: true                 # regrow picked berries, mushrooms, flint
#     MineRocks: true                 # restore mined ore deposits
#     ContainerDefaultLoot: false     # re-roll chest loot. OFF: the one refresh that grants items
#
#   Throughput:                       # sweep pacing. Retune only if the server is struggling
#     SweepBudgetMillisecondsPerFrame: 4    # primary throttle (LocationResetSweepBudgetMs wins)
#     MaxZonesPerSecondFastLane: 200        # ZDO-only refreshes
#     MaxZonesPerSecondSlowLane: 2          # resets that must load the zone
#     AdaptiveBackoffFrameMs: 50            # over this frame time, halve the budget next tick
#     ZdoGrowthTolerance: 0                 # ZDOs a reset may add beyond what it restored before it is reported in the log
#
# --- Targets registered by other mods ---
# Mods can register their own reset targets through the Star Level System API - a mod that adds
# a custom dungeon can ask for it to be reset on a schedule. Those registrations never appear
# in this file, and are not written to it. Run 'sls-loc-api' to list them: it shows the target,
# which mod registered it, its schedule, and whether this file is overriding it.
#
# You always have the last word. Adding a Locations: or Vegetation: key for the same prefab
# name takes manual control of that target and replaces the mod's registration outright - which
# is how you turn one off, since you cannot edit another mod's registration the way you would
# edit a group's member list. Protection rules are yours alone and cannot be set from the API.
#
# Mods can also ask for a reset, or register a target, from a CLIENT - so that an item which
# renews a dungeon works for the player who used it. Those requests are not admin-gated, so the
# server bounds them instead, with three settings in the BepInEx config (LocationReset section):
# ClientLocationResetMaxRadius clamps how large an area one request may cover,
# ClientLocationResetMaxDistance stops a client asking about ground it is not near, and
# ClientLocationResetCooldownSeconds limits how often any one client may ask. Set the cooldown
# very high to effectively switch client requests off. Player structures are protected from
# every route regardless.
#################################################";
    }
}
