using HarmonyLib;
using StarLevelSystem.common;
using StarLevelSystem.Data;
using StarLevelSystem.modules.CreatureSetup;
using StarLevelSystem.modules.Exclusion;
using StarLevelSystem.modules.Loot;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;
using static StarLevelSystem.common.DataObjects;

namespace StarLevelSystem.modules.LevelSystem {
    internal static class LevelPatches {
        private static readonly MethodInfo CharacterSetLevel = AccessTools.Method(typeof(Character), nameof(Character.SetLevel), new Type[] { typeof(int) });

        [HarmonyPatch(typeof(TreeBase), nameof(TreeBase.Awake))]
        public static class RandomTreeLevelExtension {
            public static void Postfix(TreeBase __instance) {
                if (ValConfig.EnableTreeScaling.Value == false) { return; }
                // No ZDO: a ghost from vegetation pre-generation or location reset's replay, destroyed straight away without
                // passing ResetZDO, so a cache entry made for it would never be removed.
                if (__instance.m_nview == null || __instance.m_nview.GetZDO() == null) { return; }
                int level = CompositeLazyCache.GetOrAddCachedTreeEntry(__instance.m_nview);
                // Now rather than with the size: RPC_Damage falls back on m_health until the first hit saves a value.
                __instance.m_health += __instance.m_health * 0.1f * level;
                __instance.StartCoroutine(TreeLevels.SizeAfterWake(__instance));
            }
        }

        // SpawnLog runs only on the tree's owner, from RPC_Damage.
        [HarmonyPatch(typeof(TreeBase), nameof(TreeBase.SpawnLog))]
        public static class CarryTreeLevelToLog {
            static void Prefix(TreeBase __instance) {
                if (ValConfig.EnableTreeScaling.Value == false) { return; }
                TreeLevels.PendingLogLevel = CompositeLazyCache.GetOrAddCachedTreeEntry(__instance.m_nview);
            }

            static void Finalizer() {
                TreeLevels.PendingLogLevel = 0;
            }
        }

        [HarmonyPatch(typeof(TreeLog))]
        public static class SetTreeLogPassLevel {
            [HarmonyPatch(nameof(TreeLog.Destroy))]
            [HarmonyPrefix]
            static bool DropAndSpawnTreeLogs(TreeLog __instance, HitData hitData, bool cheatedTool) {
                List<LootEntry> optimizeDrops = LootStyles.ModifyTreeDropsOrDefault(__instance);
                LootStyles.ApplyDropConversion(optimizeDrops, hitData, DropType.Tree);

                __instance.m_destroyedEffect.Create(__instance.transform.position, __instance.transform.rotation);
                // Vanilla rolls every piece's spot along the log's length, up to m_spawnDistance either way. Rolling one
                // spot for the whole drop piled it all in one place. The 0.3 lift is applied once, not per piece.
                LootPerformanceChanges.DropSpread alongLog = new LootPerformanceChanges.DropSpread() {
                    Axis = __instance.transform.up,
                    AxisDistance = __instance.m_spawnDistance
                };
                Vector3 dropPos = __instance.transform.position + Vector3.up * 0.3f;
                LootPerformanceChanges.DropItemsPreferAsync(dropPos, optimizeDrops, spread: alongLog, cheated: cheatedTool);

                if (__instance.m_subLogPrefab != null) {
                    foreach (Transform transform in __instance.m_subLogPoints) {
                        // Matches vanilla TreeLog.Destroy: the sub log point's own rotation when the
                        // flag is set (both ternary branches used to read the parent's rotation).
                        Quaternion logRotation = __instance.m_useSubLogPointRotation ? transform.rotation : __instance.transform.rotation;
                        Logger.LogDebug($"Spawning Treelog at point {transform.position} rot:{logRotation}");
                        SetupTreeLog(__instance, transform, logRotation);
                    }
                }
                ZNetScene.instance.Destroy(__instance.gameObject);
                // Skip the original, we entirely rewrite it.
                return false;
            }

            // A prefix so the health is raised before vanilla's Awake saves it as the new log's s_health, which is all
            // RPC_Damage reads. m_nview is not assigned yet, but ZNetView.Awake has already run.
            [HarmonyPatch(nameof(TreeLog.Awake))]
            [HarmonyPrefix]
            static void SetupAwakeLog(TreeLog __instance) {
                if (ValConfig.EnableTreeScaling.Value == false) { return; }
                ZNetView nview = __instance.GetComponent<ZNetView>();
                int level;
                if (TreeLevels.PendingLogLevel > 0) {
                    level = TreeLevels.PendingLogLevel;
                    // Impact damage is dealt by whichever peer owns the log, so every peer needs the level.
                    nview?.GetZDO()?.Set(SLS_TREE, level);
                } else {
                    level = TreeLevels.LogLevel(nview);
                }
                __instance.m_health += __instance.m_health * 0.1f * level;
                __instance.GetComponent<ImpactEffect>()?.m_damages.Modify(1 + (0.1f * level));
            }

            internal static void SetupTreeLog(TreeLog instance, Transform tform, Quaternion qt) {
                TreeLevels.PendingLogLevel = TreeLevels.LogLevel(instance.m_nview);
                GameObject go;
                try {
                    go = GameObject.Instantiate(instance.m_subLogPrefab, tform.position, qt);
                } finally {
                    TreeLevels.PendingLogLevel = 0;
                }
                go.GetComponent<ZNetView>().SetLocalScale(instance.transform.localScale);
            }
        }

        [HarmonyPatch(typeof(RandomFlyingBird), nameof(RandomFlyingBird.Awake))]
        public static class RandomFlyingBirdExtension {
            public static void Postfix(RandomFlyingBird __instance) {
                if (ValConfig.EnableScalingBirds.Value == false) { return; }
                if (__instance.m_nview == null || __instance.m_nview.GetZDO() == null) { return; }
                int storedLevel = __instance.m_nview.GetZDO().GetInt(SLS_BIRD, 0);
                if (storedLevel == 0) {
                    LevelSelection.SelectCreatureBiomeSettings(__instance.gameObject, out string creature_name, out DataObjects.CreatureSpecificSetting creature_settings, out BiomeSpecificSetting biome_settings, out Heightmap.Biome biome);
                    storedLevel = LevelSelection.DetermineLevel(__instance.gameObject, creature_name, creature_settings, biome_settings, ValConfig.BirdMaxLevel.Value);
                    __instance.m_nview.GetZDO().Set(SLS_BIRD, storedLevel);
                }
                if (storedLevel > 1) {
                    float scale = 1 + (ValConfig.BirdSizeScalePerLevel.Value * storedLevel);
                    //Logger.LogDebug($"Setting bird size {scale}.");
                    __instance.transform.localScale *= scale;
                    TaskRunner.RequestPhysicsSync();
                    DropOnDestroyed dropondeath = __instance.gameObject.GetComponent<DropOnDestroyed>();
                    if (dropondeath != null && dropondeath.m_dropWhenDestroyed != null) {
                        List<DropTable.DropData> drops = new List<DropTable.DropData>();
                        foreach (var drop in dropondeath.m_dropWhenDestroyed.m_drops) {
                            // Copy the struct instead of rebuilding it field by field: m_weight and
                            // m_dontScale have to survive, or DropTable.GetDropList sees a zero total
                            // weight and picks index 0 every roll, losing every other item.
                            DropTable.DropData lvlupdrop = drop;
                            // Scale the amount of drops based on level
                            lvlupdrop.m_stackMin = Mathf.RoundToInt(drop.m_stackMin * (1 + ValConfig.PerLevelBirdLootScale.Value * storedLevel));
                            lvlupdrop.m_stackMax = Mathf.RoundToInt(drop.m_stackMax * (1 + ValConfig.PerLevelBirdLootScale.Value * storedLevel));
                            //Logger.LogDebug($"Scaling drop {drop.m_item.name} from {drop.m_stackMin}-{drop.m_stackMax} to {lvlupdrop.m_stackMin}-{lvlupdrop.m_stackMax} for level {storedLevel}.");
                            drops.Add(lvlupdrop);
                        }
                        dropondeath.m_dropWhenDestroyed.m_drops = drops;
                    }
                }
            }
        }

        [HarmonyPatch(typeof(Growup))]
        public static class SetGrowUpLevel {
            //[HarmonyDebug]
            [HarmonyTranspiler]
            [HarmonyPatch(nameof(Growup.GrowUpdate))]
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions /*, ILGenerator generator*/) {
                var codeMatcher = new CodeMatcher(instructions);
                codeMatcher.MatchForward(false,
                    //new CodeMatch(OpCodes.Ldloc_1),
                    new CodeMatch(OpCodes.Callvirt, AccessTools.Method(typeof(Character), nameof(Character.GetLevel), Type.EmptyTypes)),
                    new CodeMatch(OpCodes.Callvirt, CharacterSetLevel)
                    );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched("Growup.GrowUpdate", "level copy", "grown-up creatures do not inherit the young one's modifiers"); }
                codeMatcher.RemoveInstructions(2).InsertAndAdvance(
                    Transpilers.EmitDelegate(SetupGrownUp)
                    );

                return codeMatcher.Instructions();
            }

            internal static void SetupGrownUp(Character grownup, Character childChar) {
                if (grownup == null || grownup.m_nview == null || grownup.m_nview.GetZDO() == null) { return; }
                if (childChar == null) { return; }

                CharacterCacheEntry cdc_child = CompositeLazyCache.GetCacheEntry(childChar);
                ZDO childZDO = childChar.m_nview != null ? childChar.m_nview.GetZDO() : null;
                ZDO grownZDO = grownup.m_nview.GetZDO();

                // Ahead of the other keys copied below, as the grown-up's decision is read straight after.
                int childExclusion = childZDO != null ? childZDO.GetInt(SLS_EXCLUDE, 0) : 0;
                if (childExclusion != 0) { grownZDO.Set(SLS_EXCLUDE, childExclusion); }
                bool levelExcluded = (CreatureExclusion.Get(grownup, grownZDO) & Excluded.Level) != 0;

                int level;
                if (levelExcluded) {
                    level = childChar.GetLevel();
                    grownup.SetLevel(level);
                } else {
                    // Resolve the child's level: SLS cache first, then its ZDO, then the vanilla field. The cache
                    // entry can legitimately be missing - UpdateYamlConfig flushes the whole cache on a config sync -
                    // so the ZDO/m_level fallbacks are what keep the level inheritance working across that.
                    level = childZDO.GetInt(ZDOVars.s_level, 0);
                    if (level <= 0) { level = childChar.m_level; }
                    if (level < 1) { level = 1; }
                    grownZDO.Set(ZDOVars.s_level, level);
                }

                // Modifiers must be written to the ZDO before the cache is built below- GetAndSetLocalCache reads
                // them back out of the ZDO via GetCreatureModifiers, it does not take them as a parameter.
                if (cdc_child != null && cdc_child.CreatureModifiers != null && cdc_child.CreatureModifiers.Count > 0) {
                    CompositeLazyCache.SetCreatureModifiers(grownup, cdc_child.CreatureModifiers);
                }

                // Growup destroys the childs ZDO, so anything not copied here is lost with it.
                if (childZDO != null) {
                    if (childZDO.GetBool(SLS_INFERTILE, false)) { grownZDO.Set(SLS_INFERTILE, true); }
                    int evolveKills = childZDO.GetInt(SLS_EVOLVE, 0);
                    if (evolveKills > 0) { grownZDO.Set(SLS_EVOLVE, evolveKills); }
                    float smallRoll = childZDO.GetFloat(SLS_SMALL, -1f);
                    if (smallRoll >= 0f) { grownZDO.Set(SLS_SMALL, smallRoll); }
                    if (CreatureExclusion.Has(grownup, Excluded.Modifiers) == false) { CreatureModifierOverrides.CopyStored(childZDO, grownZDO); }
                }

                Logger.LogDebug($"Grown up {grownup.m_name} inheriting level {level} from child.");
                CreatureSetupControl.CreatureSpawnerSetup(grownup, levelExcluded ? 0 : level, multiply: false);
            }
        }


        [HarmonyPatch]
        public static class SetChildLevel {
            [HarmonyTranspiler]
            [HarmonyPatch(typeof(Procreation),nameof(Procreation.Procreate))]
            static IEnumerable<CodeInstruction> SetChildLevelProcreateTranspiler(IEnumerable<CodeInstruction> instructions) {
                var codeMatcher = new CodeMatcher(instructions);
                // Vanilla's `child.SetTamed(m_tameable.IsTamed()); child.SetLevel(Mathf.Max(...));` becomes
                // SetupChildCharacter(child, this). Everything from the child's load through the SetLevel call goes, so
                // nothing vanilla pushed for those calls is left on the stack for one that survives.
                const string method = "Procreation.Procreate";
                const string effect = "offspring and eggs get vanilla levels";
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Ldloc_S),
                    new CodeMatch(OpCodes.Ldarg_0),
                    new CodeMatch(OpCodes.Ldfld, AccessTools.Field(typeof(Procreation), nameof(Procreation.m_tameable))),
                    new CodeMatch(OpCodes.Callvirt, AccessTools.Method(typeof(Tameable), nameof(Tameable.IsTamed), Type.EmptyTypes)),
                    new CodeMatch(OpCodes.Callvirt, AccessTools.Method(typeof(Character), nameof(Character.SetTamed), new Type[] { typeof(bool) }))
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "child's SetTamed call", effect); }
                int start = codeMatcher.Pos;
                codeMatcher.SearchForward(instruction => instruction.Calls(CharacterSetLevel));
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "child's SetLevel call", effect); }
                int end = codeMatcher.Pos;
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Ldloc_S),
                    new CodeMatch(OpCodes.Ldarg_0),
                    new CodeMatch(OpCodes.Ldfld, AccessTools.Field(typeof(Procreation), nameof(Procreation.m_minOffspringLevel))),
                    new CodeMatch(OpCodes.Ldarg_0),
                    new CodeMatch(OpCodes.Ldfld, AccessTools.Field(typeof(Procreation), nameof(Procreation.m_character)))
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "egg's quality", effect); }

                codeMatcher.Advance(2)
                .InsertAndAdvance(
                    Transpilers.EmitDelegate(SetupEggItem)
                )
                .RemoveInstructions(13);
                codeMatcher.MoveTo(start);
                CodeInstruction loadChild = new CodeInstruction(codeMatcher.Opcode, codeMatcher.Operand).WithLabels(codeMatcher.Instruction.ExtractLabels());
                codeMatcher.RemoveInstructions(end - start + 1).InsertAndAdvance(
                    loadChild,
                    new CodeInstruction(OpCodes.Ldarg_0),
                    Transpilers.EmitDelegate(SetupChildCharacter)
                );

                return codeMatcher.Instructions();
            }

            [HarmonyTranspiler]
            [HarmonyPatch(typeof(EggGrow), nameof(EggGrow.GrowUpdate))]
            static IEnumerable<CodeInstruction> EggSetChildLevelTranspiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator) {
                var codeMatcher = new CodeMatcher(instructions, generator);
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Ldloc_1),
                    new CodeMatch(OpCodes.Ldarg_0),
                    new CodeMatch(OpCodes.Ldfld, AccessTools.Field(typeof(EggGrow), nameof(EggGrow.m_item))),
                    new CodeMatch(OpCodes.Ldfld),
                    new CodeMatch(OpCodes.Ldfld, AccessTools.Field(typeof(ItemDrop.ItemData), nameof(ItemDrop.m_itemData.m_quality)))
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched("EggGrow.GrowUpdate", "hatchling's level", "hatchlings take the egg's quality as their level"); }
                codeMatcher.Advance(2)
                .InsertAndAdvance(
                    Transpilers.EmitDelegate(ControlEggSpawnLevelInheritance)
                )
                .RemoveInstructions(4);

                return codeMatcher.Instructions();
            }
            private static void ControlEggSpawnLevelInheritance(Character spawnedChar, EggGrow egg) {
                if (CreatureExclusion.Has(spawnedChar, Excluded.Level)) {
                    spawnedChar.SetLevel(egg.m_item.m_itemData.m_quality);
                } else if (ValConfig.EggLevelDeterminedByItemQuality.Value) {
                    int qualityLevel = egg.m_item.m_itemData.m_quality;
                    Logger.LogDebug($"Setting egg spawn level based on item quality {qualityLevel}.");
                    CreatureSetupControl.CreatureSetup(spawnedChar, qualityLevel);
                } else {
                    // Don't set the level, let it be determined by the creatures configuration
                    CreatureSetupControl.CreatureSetup(spawnedChar);
                }
                CheckToMakeOffspringInfertile(spawnedChar);
            }

            private static void CheckToMakeOffspringInfertile(Character chara) {
                if (ValConfig.OffspringCanBeInfertile.Value) {
                    if (UnityEngine.Random.value <= ValConfig.OffspringChanceToBeInfertile.Value) {
                        chara.m_nview.GetZDO().Set(SLS_INFERTILE, true);
                        Logger.LogDebug($"Child is infertile.");
                    }
                }
            }

            internal static void SetupEggItem(ItemDrop item, Procreation proclass) {
                if (ValConfig.LootEggsDropIncreaseStacks.Value) {
                    int leveled_loot = Mathf.RoundToInt(1 * (1 + ValConfig.PerLevelLootScale.Value * proclass.m_character.m_level));
                    if (leveled_loot > item.m_itemData.m_shared.m_maxStackSize) { leveled_loot = item.m_itemData.m_shared.m_maxStackSize; }
                    item.m_itemData.m_stack = leveled_loot;
                    item.SetQuality(1);
                } else {
                    // This is effectively the current vanilla behavior
                    int level = Mathf.Max(proclass.m_minOffspringLevel, proclass.m_character ? proclass.m_character.GetLevel() : proclass.m_minOffspringLevel);
                    if (ValConfig.OffspringCanBeStrongerThanParents.Value == true) {
                        if (UnityEngine.Random.value <= ValConfig.OffspringGainExtraLevelChance.Value) {
                            level += 1;
                            Logger.LogDebug($"Child egg is stronger than parents and has a higher max level.");
                        }
                    }
                    item.SetQuality(level);
                }
            }

            internal static void SetupChildCharacter(Character chara, Procreation proc) {
                Logger.LogDebug($"Setting child level for {chara.m_name}");
                chara.SetTamed(true);
                CharacterCacheEntry cdc_parent = CompositeLazyCache.GetCacheEntry(proc.m_character);

                if (ValConfig.RandomizeTameChildrenModifiers.Value == false && proc.m_character != null) {
                    //// TODO: Add randomization, limits and variations to children
                    if (cdc_parent != null) {
                        CompositeLazyCache.SetCreatureModifiers(chara, cdc_parent.CreatureModifiers);
                        // With the parent's modifiers go the parent's own values for them.
                        if (proc.m_character.m_nview != null) {
                            CreatureModifierOverrides.CopyStored(proc.m_character.m_nview.GetZDO(), chara.m_nview.GetZDO());
                        }
                    }
                }

                if (ValConfig.SpawnMultiplicationAppliesToTames.Value == false && chara.m_nview.GetZDO() != null) {
                    Logger.LogDebug("Disabling spawn multiplier for tamed child.");
                    chara.m_nview.GetZDO().Set(SLS_SPAWN_MULT, true);
                }

                if (CreatureExclusion.Has(chara, Excluded.Level)) {
                    chara.SetLevel(Mathf.Max(proc.m_minOffspringLevel, proc.m_character ? proc.m_character.GetLevel() : proc.m_minOffspringLevel));
                    CheckToMakeOffspringInfertile(chara);
                    return;
                }

                // The parent's live level, not its cache entry's: Procreate runs on the parent's owner, where the live level
                // is current, while the entry keeps the level it was built with (SetCreatureLevel does not rebuild it).
                int inheritedLevel = Mathf.Max(1, proc.m_character.GetLevel());

                int level = inheritedLevel;
                if (ValConfig.RandomizeTameChildrenLevels.Value == true) {
                    // Max is exclusive for ints, +1 so the child can roll the parent's own level.
                    level = UnityEngine.Random.Range(1, inheritedLevel + 1);
                    Logger.LogDebug($"Character randomized level {level} (1-{inheritedLevel}) being used for child.");
                } else {
                    Logger.LogDebug($"Parent level {inheritedLevel} being used for child.");
                }
                if (ValConfig.OffspringCanBeStrongerThanParents.Value == true) {
                    if (UnityEngine.Random.value <= ValConfig.OffspringGainExtraLevelChance.Value) {
                        level += 1;
                        Logger.LogDebug($"Child is stronger than parents, level increased to {level}.");
                    }
                }

                // The cache and ZDO are what actually carry the child's level: the CreatureSetup call below is dropped
                // by the CreatureSetupQueue dedupe (Character.Awake already enqueued this child during Instantiate),
                // and the queued worker reads the level back from the cache/ZDO. Both must hold the final level.
                CompositeLazyCache.GetAndSetLocalCache(chara, level, updateCache: true);
                chara.m_nview.GetZDO().Set(ZDOVars.s_level, level);
                chara.m_level = level;
                CreatureSetupControl.CreatureSetup(chara, level, delay: 0.1f);
                CheckToMakeOffspringInfertile(chara);
            }
        }

        [HarmonyPatch(typeof(Procreation), nameof(Procreation.ReadyForProcreation))]
        public static class ProcreationPrevention {
            public static void Postfix(Procreation __instance, ref bool __result) {
                // Guard the SAME nview that is dereferenced below: the old check validated the
                // Character's nview but then read through the Procreation component's own.
                if (__result == true && __instance.m_nview != null && __instance.m_nview.GetZDO() != null) {
                    if (__instance.m_nview.GetZDO().GetBool(SLS_INFERTILE, false)) {
                        __result = false;
                        Logger.LogDebug($"Preventing procreation because child is infertile.");
                    }
                }
            }
        }

        [HarmonyPatch(typeof(Tameable), nameof(Tameable.GetHoverText))]
        public static class ProcreationPreventionDisplay {
            // Resolved once: this postfix runs every frame while hovering a tame, and the suffix
            // is a constant. (A language switch mid-session picks it up on next game start.)
            private static string infertileHoverSuffix;

            public static void Postfix(Tameable __instance, ref string __result) {
                // Guard the SAME nview that is dereferenced below (see ProcreationPrevention).
                if (__instance.m_nview != null && __instance.m_nview.GetZDO() != null) {
                    if (__instance.m_nview.GetZDO().GetBool(SLS_INFERTILE, false)) {
                        if (infertileHoverSuffix == null) { infertileHoverSuffix = Localization.instance.Localize("\n<color=red>$SLS_infertile</color>"); }
                        __result += infertileHoverSuffix;
                    }
                }
            }
        }

        [HarmonyPatch(typeof(CreatureSpawner))]
        public static class CreatureSpawnerSpawn {
            //[HarmonyEmitIL(".dumps")]
            [HarmonyTranspiler]
            [HarmonyPatch(nameof(CreatureSpawner.Spawn))]
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator) {
                var codeMatcher = new CodeMatcher(instructions, generator);
                const string method = "CreatureSpawner.Spawn";
                const string effect = "creatures from fixed spawners get vanilla levels";
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Callvirt, CharacterSetLevel)
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "SetLevel call", effect); }
                int setLevel = codeMatcher.Pos;
                // Vanilla sets a level only `if (i > 1)` inside `if (num2 > 1)`; both become `> 0`, so SLS's call always runs.
                codeMatcher.MatchStartBackwards(
                    new CodeMatch(OpCodes.Ldloc_S),
                    new CodeMatch(OpCodes.Ldc_I4_1)
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "level test", effect); }
                int levelTest = codeMatcher.Pos + 1;
                codeMatcher.Advance(-1).MatchStartBackwards(
                    new CodeMatch(OpCodes.Stloc_S),
                    new CodeMatch(OpCodes.Ldloc_S),
                    new CodeMatch(OpCodes.Ldc_I4_1)
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "max level test", effect); }
                int maxLevelTest = codeMatcher.Pos + 2;

                codeMatcher.MoveTo(setLevel)
                .RemoveInstructions(1)
                .InsertAndAdvance(
                    Transpilers.EmitDelegate(CreatureSpawnerCharacterLevelControl)
                );
                codeMatcher.MoveTo(levelTest)
                .RemoveInstructions(1)
                .Insert(new CodeInstruction(OpCodes.Ldc_I4, 0));
                codeMatcher.MoveTo(maxLevelTest)
                .RemoveInstructions(1)
                .InsertAndAdvance(new CodeInstruction(OpCodes.Ldc_I4, 0));

                return codeMatcher.Instructions();
            }

            private static void CreatureSpawnerCharacterLevelControl(Character chara, int providedLevel) {
                //Logger.LogDebug($"CreatureSpawner.Spawn setting {chara.m_name} {providedLevel}");
                LevelSelection.SetCharacterLevelControl(chara, providedLevel);
            }

            [HarmonyPatch(nameof(CreatureSpawner.Awake))]
            [HarmonyPostfix]
            public static void Postfix(CreatureSpawner __instance) {
                __instance.m_minLevel = 1;
            }
        }

        [HarmonyPatch(typeof(SpawnArea))]
        public static class SpawnAreaSpawnOnePatch {
            private static readonly List<string> VanillaSpawnAreaControllers = new List<string>() {
                "EvilHeart_Forest",
                "Spawner_GreydwarfNest",
                "Spawner_DraugrPile",
                "BonePileSpawner",
                "Spawner_CharredCross",
                "Spawner_CharredStone_Elite",
                "Spawner_Kvastur",
                "Spawner_CharredStone",
                "Spawner_CharredStone_event",
                "EvilHeart_Swamp"
            };

            //[HarmonyEmitIL(".dumps")]
            [HarmonyTranspiler]
            [HarmonyPatch(nameof(SpawnArea.SpawnOne))]
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator) {
                var codeMatcher = new CodeMatcher(instructions, generator);
                // Type.EmptyTypes, not null: GrillspettAzuAutoStoreCompat hooks AccessTools.Method for every mod and answers
                // a lookup with no parameter types for an overloaded name with its widest overload, GetComponent(Type).
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Callvirt, AccessTools.Method(typeof(GameObject), nameof(GameObject.GetComponent), Type.EmptyTypes, new Type[] { typeof(Character) })),
                    new CodeMatch(OpCodes.Stloc_S)
                    );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched("SpawnArea.SpawnOne", "GetComponent<Character> call", "spawner creatures roll vanilla levels"); }
                codeMatcher
                .Advance(2)
                .InsertAndAdvance(
                    new CodeInstruction(OpCodes.Ldloc_S, 5),
                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldloc_2),
                    Transpilers.EmitDelegate(SpawnAreaSetCharacterLevelControl)
                    )
                .CreateLabelOffset(out System.Reflection.Emit.Label label, offset: 28)
                .InsertAndAdvance(new CodeInstruction(OpCodes.Br, label));

                return codeMatcher.Instructions();
            }

            private static void SpawnAreaSetCharacterLevelControl(Character chara, SpawnArea spawnArea, SpawnArea.SpawnData spawndata) {
                // The transpiler branches past vanilla's whole level roll, so it is made here exactly as vanilla makes it.
                if (CreatureExclusion.Has(chara, Excluded.Level)) {
                    if (spawndata.m_maxLevel > 1) {
                        int i;
                        for (i = spawndata.m_minLevel; i < spawndata.m_maxLevel; i++) {
                            if (!(UnityEngine.Random.Range(0f, 100f) <= spawnArea.GetLevelUpChance())) { break; }
                        }
                        if (i > 1) { chara.SetLevel(i); }
                    }
                    return;
                }
                if (ValConfig.ControlSpawnerLevels.Value) {
                    // Alternatively only control this spawner if it is a vanilla spawner and control spawners is enabled
                    if (ValConfig.OnlyControlVanillaAreaSpawners.Value && VanillaSpawnAreaControllers.Contains(Utils.GetPrefabName(spawnArea.gameObject))) {
                        //Logger.LogDebug($"SpawnArea.SpawnOne (SLS Controlled) leveling {chara.m_name}");
                        CreatureSetupControl.CreatureSpawnerSetup(chara, delay: 0.1f);
                        return;
                    }

                    CreatureSetupControl.CreatureSpawnerSetup(chara, delay: 0.1f);
                } else {
                    LevelGenerator LG = new LevelGenerator() { LevelUpChance = spawnArea.GetLevelUpChance(), MaxLevel = spawndata.m_maxLevel, MinLevel = spawndata.m_minLevel, PrefabName = spawndata.m_prefab.name };
                    int level = LG.RollAndDetermineLevel();
                    Logger.LogDebug($"SpawnArea.SpawnOne using provided {chara.m_name} level {level}");
                    CreatureSetupControl.CreatureSpawnerSetup(chara, level, delay: 0.1f);
                }
            }

            [HarmonyPatch(nameof(SpawnArea.SelectWeightedPrefab))]
            [HarmonyPostfix]
            public static void Prefix(ref SpawnArea.SpawnData __result) {
                if (__result == null) { return; }
                __result.m_minLevel = 1;
            }
        }

        [HarmonyPatch(typeof(SpawnSystem))]
        public static class SpawnSystemSpawnPatch {
            //[HarmonyEmitIL(".dumps")]
            [HarmonyTranspiler]
            [HarmonyPatch(nameof(SpawnSystem.Spawn))]
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator) {
                var codeMatcher = new CodeMatcher(instructions, generator);
                const string method = "SpawnSystem.Spawn";
                const string effect = "creatures and fish from world spawns get vanilla levels";
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Ldfld, AccessTools.Field(typeof(SpawnSystem.SpawnData), nameof(SpawnSystem.SpawnData.m_prefab))),
                    new CodeMatch(OpCodes.Ldarg_2),
                    new CodeMatch(OpCodes.Call),
                    new CodeMatch(OpCodes.Call),
                    new CodeMatch(OpCodes.Stloc_0)
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "Instantiate call", effect); }
                int spawned = codeMatcher.Pos + 5;
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Callvirt, CharacterSetLevel)
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "SetLevel call", effect); }
                int setLevel = codeMatcher.Pos;
                // Vanilla's `if (i > 1)` becomes `> 0`, so level 1 creatures reach SLS too, as from the other spawners. `i`
                // is a plain local (ldloc.3 today), so any ldloc matches.
                codeMatcher.MatchStartBackwards(
                    new CodeMatch(instruction => instruction.IsLdloc()),
                    new CodeMatch(OpCodes.Ldc_I4_1),
                    new CodeMatch(instruction => instruction.opcode == OpCodes.Ble || instruction.opcode == OpCodes.Ble_S)
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "level test", effect); }
                int levelTest = codeMatcher.Pos + 1;
                codeMatcher.MoveTo(setLevel).MatchStartForward(
                    new CodeMatch(OpCodes.Callvirt, AccessTools.Method(typeof(ItemDrop), nameof(ItemDrop.SetQuality), new Type[] { typeof(int) }))
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "fish's SetQuality call", effect); }
                int setQuality = codeMatcher.Pos;

                codeMatcher.MoveTo(setQuality)
                .RemoveInstructions(1)
                .InsertAndAdvance(
                    Transpilers.EmitDelegate(SetItemLevelFish)
                );
                codeMatcher.MoveTo(setLevel)
                .RemoveInstructions(1)
                .InsertAndAdvance(
                    Transpilers.EmitDelegate(SpawnSystemSetCharacterLevelControl)
                );
                codeMatcher.MoveTo(levelTest).SetOpcodeAndAdvance(OpCodes.Ldc_I4_0);
                codeMatcher.MoveTo(spawned)
                .InsertAndAdvance(
                    new CodeInstruction(OpCodes.Ldloc_0),
                    Transpilers.EmitDelegate(SpawnSystemSetCharacterWithoutZoneLimits)
                );

                return codeMatcher.Instructions();
            }

            private static void SpawnSystemSetCharacterWithoutZoneLimits(GameObject go) {
                Character chara = go.GetComponent<Character>();
                if (chara == null) { return; }
                //Logger.LogDebug($"SpawnSystem.Spawn setting without zone control {chara.m_name}");
                LevelSelection.SetCharacterLevelControl(chara, 1);
            }

            private static void SetItemLevelFish(ItemDrop item, int providedLevel) {
                // Fish vanilla rolls at level 1 never reached this before the level test was opened up; they still don't.
                if (providedLevel <= 1) { return; }
                LevelSelection.SelectCreatureBiomeSettings(item.gameObject, out string creature_name, out DataObjects.CreatureSpecificSetting creature_settings, out BiomeSpecificSetting biome_settings, out Heightmap.Biome biome);
                int determinedLevel = LevelSelection.DetermineLevel(item.gameObject, creature_name, creature_settings, biome_settings, ValConfig.FishMaxLevel.Value);
                // not sure we need max quality set high
                item.m_itemData.m_shared.m_maxQuality = ValConfig.FishMaxLevel.Value + 1;
                // Before SetQuality, which sizes the fish from it
                item.m_itemData.m_shared.m_scaleByQuality = UpdateLevelsOnChange.FishScalePerLevel();
                item.SetQuality(determinedLevel);
                item.Save();
            }

            private static void SpawnSystemSetCharacterLevelControl(Character chara, int providedLevel) {
                //Logger.LogDebug($"SpawnSystem.Spawn setting {chara.m_name} {providedLevel}");
                LevelSelection.SetCharacterLevelControl(chara, providedLevel);
            }

            [HarmonyPatch(nameof(SpawnSystem.Spawn))]
            [HarmonyPrefix]
            public static void Prefix(ref SpawnSystem.SpawnData critter) {
                critter.m_minLevel = 1;
            }
        }

        [HarmonyPatch(typeof(TriggerSpawner))]
        public static class TriggerSpawnerSpawnPatch {
            [HarmonyTranspiler]
            [HarmonyPatch(nameof(TriggerSpawner.Spawn))]
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator) {
                var codeMatcher = new CodeMatcher(instructions, generator);
                const string method = "TriggerSpawner.Spawn";
                const string effect = "creatures from trigger spawners get vanilla levels";
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Callvirt, CharacterSetLevel)
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "SetLevel call", effect); }
                int setLevel = codeMatcher.Pos;
                // Vanilla sets a level only `if (i > 1)` inside `if (m_maxLevel > 1)`; both become `> 0`, so SLS's call always runs.
                codeMatcher.MatchStartBackwards(
                    new CodeInstruction(OpCodes.Ldloc_S),
                    new CodeMatch(OpCodes.Ldc_I4_1)
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "level test", effect); }
                int levelTest = codeMatcher.Pos + 1;
                codeMatcher.MatchStartBackwards(
                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(TriggerSpawner), nameof(TriggerSpawner.m_maxLevel))),
                    new CodeMatch(OpCodes.Ldc_I4_1)
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "max level test", effect); }
                int maxLevelTest = codeMatcher.Pos + 2;

                codeMatcher.MoveTo(setLevel)
                .RemoveInstructions(1)
                .InsertAndAdvance(
                    Transpilers.EmitDelegate(TriggerSpawnerSetCharacterLevelControl)
                );
                codeMatcher.MoveTo(levelTest)
                .RemoveInstructions(1)
                .InsertAndAdvance(new CodeInstruction(OpCodes.Ldc_I4, 0));
                codeMatcher.MoveTo(maxLevelTest)
                .RemoveInstructions(1)
                .InsertAndAdvance(new CodeInstruction(OpCodes.Ldc_I4, 0));

                return codeMatcher.Instructions();
            }

            private static void TriggerSpawnerSetCharacterLevelControl(Character chara, int providedLevel) {
                //Logger.LogDebug($"TriggerSpawner.Spawn setting {chara.m_name} {providedLevel}");
                LevelSelection.SetCharacterLevelControl(chara, providedLevel);
            }

            [HarmonyPatch(nameof(TriggerSpawner.Awake))]
            [HarmonyPostfix]
            public static void Postfix(TriggerSpawner __instance) {
                __instance.m_minLevel = 1;
            }
        }

        [HarmonyPatch(typeof(SpawnAbility))]
        public static class SpawnAbilitySpawnPatch {
            // Note: This is an IEnumerator so we need to patch the MoveNext method inside the generated class

            //[HarmonyDebug]
            [HarmonyTranspiler]
            [HarmonyPatch(nameof(SpawnAbility.Spawn), MethodType.Enumerator)]
            static IEnumerable<CodeInstruction> TranspileMoveNext(IEnumerable<CodeInstruction> instructions /*, ILGenerator generator*/) {
                var codeMatcher = new CodeMatcher(instructions);
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Callvirt, CharacterSetLevel)
                    );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched("SpawnAbility.Spawn", "SetLevel call", "summoned creatures get vanilla levels"); }
                codeMatcher.RemoveInstructions(1).InsertAndAdvance(
                    Transpilers.EmitDelegate(SetSpawnAbilityLevelControl)
                    );

                return codeMatcher.Instructions();
            }

            public static void SetSpawnAbilityLevelControl(Character chara, int providedLevel) {
                // Level-excluded creatures, tames skipping random rolls and player summons keep the vanilla skill-based summon level.
                if (ValConfig.ControlAbilitySpawnedCreatures.Value && CreatureExclusion.Has(chara, Excluded.Level) == false && LevelSelection.SkipRandomLevelForTame(chara) == false && LevelSelection.KeepVanillaLevelForPlayerSummon(chara) == false) {
                    CreatureSetupControl.CreatureSpawnerSetup(chara);
                    return;
                }
                // Fallback
                chara.SetLevel(providedLevel);
            }
        }

        // Add support for Seeker egg hatches
        [HarmonyPatch(typeof(EggHatch))]
        public static class EggHatchSpawnPatch {
            // Skip original prefix that causes levelup to trigger for seeker broods
            [HarmonyPatch(nameof(EggHatch.Hatch))]
            static bool Prefix(EggHatch __instance) {
                __instance.m_hatchEffect.Create(__instance.transform.position, __instance.transform.rotation, null, 1f, -1);
                GameObject go = UnityEngine.Object.Instantiate(__instance.m_spawnPrefab, __instance.transform.TransformPoint(__instance.m_spawnOffset), Quaternion.Euler(0f, UnityEngine.Random.Range(0, 360), 0f));
                Character chara = go.GetComponent<Character>();
                if (chara != null) {
                    CreatureSetupControl.CreatureSetup(chara);
                }
                __instance.m_nview.Destroy();
                return false;
            }
        }

        // Ensure creatures that are spawned as loot drops also get leveled
        [HarmonyPatch(typeof(ItemDrop))]
        public static class DropOnDestroyedSpawnPatch {
            [HarmonyPostfix]
            // Both parameter types are pinned because the argumentTypes array is matched exactly:
            // 1.0.7 added `bool cheated` to both OnCreateNew overloads, and a stale one-element
            // array resolves to no method at all, and the patch is not applied.
            [HarmonyPatch(nameof(ItemDrop.OnCreateNew), new Type[] { typeof(GameObject), typeof(bool) })]
            static void Postfix(GameObject go) {
                Character chara = go.GetComponent<Character>();
                if (chara != null) {
                    CreatureSetupControl.CreatureSetup(chara);
                }
            }
        }
    }
}
