using HarmonyLib;
using StarLevelSystem.common;
using StarLevelSystem.Data;
using StarLevelSystem.modules.Exclusion;
using StarLevelSystem.modules.LevelSystem;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using static StarLevelSystem.common.DataObjects;

namespace StarLevelSystem.modules.Loot {
    internal static class LootPatches {

        // Whether the drop list being made right now belongs to a creature whose loot another mod leaves to vanilla
        // (Excluded.Loot). Every death makes its list here, a ragdoll's in SaveLootList, so the delegates the transpiler
        // below calls read it. DropItems stays SLS's: it drops the same list, only stacked and spread over frames.
        internal static bool VanillaLoot;

        // The parameter list is spelled out because GrillspettAzuAutoStoreCompat hooks AccessTools.Method for every mod:
        // given none for an overloaded name, it returns the overload with the most parameters, GetDropList(int), which
        // no vanilla drop loop calls.
        private static readonly MethodInfo GetDropList = AccessTools.Method(typeof(DropTable), nameof(DropTable.GetDropList), Type.EmptyTypes);

        private const string VanillaDrops = "its drops stay vanilla";

        [HarmonyPatch(typeof(CharacterDrop), nameof(CharacterDrop.GenerateDropList))]
        [HarmonyPriority(Priority.First)]
        public static class LootContext {
            private static void Prefix(CharacterDrop __instance, out bool __state) {
                __state = VanillaLoot;
                VanillaLoot = CreatureExclusion.Has(__instance.m_character, Excluded.Loot);
            }

            // Restores rather than clears, and runs after every postfix (Lootbags reads it in one).
            private static void Finalizer(bool __state) {
                VanillaLoot = __state;
            }
        }

        [HarmonyPatch(typeof(CharacterDrop))]
        public static class DropItemsPerformancePatch {
            // effectively replace the drop items function since we need to drop things in a way that is not insane for large amounts of loot
            [HarmonyPatch(nameof(CharacterDrop.DropItems))]
            public static bool Prefix(CharacterDrop __instance, List<KeyValuePair<GameObject, int>> drops, Vector3 centerPos, float dropArea, bool cheated) {
                // Vanilla scatters creature loot over the caller's dropArea and pushes each object at up to 5 m/s.
                LootPerformanceChanges.DropSpread creatureSpread = new LootPerformanceChanges.DropSpread() { Area = dropArea, Push = 5f };
                // Pass the original drops list through so DropThat compat can map each instantiated drop back to its config.
                LootPerformanceChanges.DropItemsPreferAsync(centerPos, LootPerformanceChanges.DropItemsDetermineDropStackSize(drops), dropThatCharacterDrop: true, characterDropSource: drops, spread: creatureSpread, cheated: cheated);
                return false;
            }
        }

        [HarmonyPatch(typeof(CharacterDrop), nameof(CharacterDrop.GenerateDropList))]
        [HarmonyPriority(Priority.Last)]
        public static class ModifyLootPerLevelEffect {
            public static bool Prefix(ref List<KeyValuePair<GameObject, int>> __result, CharacterDrop __instance) {
                // Passthrough for things that are not managed by SLS, that do not have characters attached to their drops,
                // or whose loot another mod leaves to vanilla
                if (__instance.m_character == null || VanillaLoot) { return true; }
                string name = Utils.GetPrefabName(__instance.m_character.gameObject);
                // Logger.LogDebug($"Checking if character drop is managed by SLS {name}");
                // Per-creature custom loot stored on the ZDO (e.g. nemesis spawns) replaces the global table for this instance.
                List<ExtendedCharacterDrop> customLoot = LootSystemData.GetCustomLoot(__instance.m_character);
                bool hasGlobal = LootSystemData.SLS_Drop_Settings?.CharacterSpecificLoot?.ContainsKey(name) == true;
                if (customLoot == null && hasGlobal != true) { return true; }

                __result = LootStyles.ModifyCharacterDrops(__instance, name, customLoot);
                return false;
            }
        }

        [HarmonyPatch(typeof(CharacterDrop))]
        public static class CalculateLootPerLevelStyle {
            //[HarmonyEmitIL(".dumps")]
            //[HarmonyDebug]
            [HarmonyTranspiler]
            [HarmonyPatch(nameof(CharacterDrop.GenerateDropList))]
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions /*, ILGenerator generator*/) {
                var codeMatcher = new CodeMatcher(instructions);
                const string method = "CharacterDrop.GenerateDropList";
                const string effect = "creature drops scale with level the vanilla way";
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Ldarg_0),
                    new CodeMatch(OpCodes.Ldfld, AccessTools.Field(typeof(CharacterDrop), nameof(CharacterDrop.m_character))),
                    new CodeMatch(OpCodes.Call)
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "level read", effect); }
                // The 15 instructions from here are replaced by DetermineLootScale.
                int levelScale = codeMatcher.Pos + 2;
                // Chance branch: `chance *= (float)num` -> `chance *= ChanceScaleOverride(num)`.
                // Anchor on the first m_levelMultiplier load, then the unique `ldloc.1; conv.r4; mul`
                // (num -> float -> multiply); Set replaces the conv.r4 in place, preserving labels.
                codeMatcher.Advance(17).MatchStartForward(
                    new CodeMatch(OpCodes.Ldloc_3),
                    new CodeMatch(OpCodes.Ldfld, AccessTools.Field(typeof(CharacterDrop.Drop), nameof(CharacterDrop.Drop.m_levelMultiplier)))
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "chance branch", effect); }
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Ldloc_1),
                    new CodeMatch(OpCodes.Conv_R4),
                    new CodeMatch(OpCodes.Mul)
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "chance multiplier", effect); }
                int chanceScale = codeMatcher.Pos + 1;
                // Amount branch: the search resumes past the chance branch's m_levelMultiplier pair.
                codeMatcher.Advance(1).MatchStartForward(
                    new CodeMatch(OpCodes.Ldloc_3),
                    new CodeMatch(OpCodes.Ldfld, AccessTools.Field(typeof(CharacterDrop.Drop), nameof(CharacterDrop.Drop.m_levelMultiplier)))
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "amount branch", effect); }
                int amountGate = codeMatcher.Pos + 2;
                // Amount branch, second gate: `&& !drop.m_levelMultiplierNotAmount`, read once in GenerateDropList.
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Ldfld, AccessTools.Field(typeof(CharacterDrop.Drop), nameof(CharacterDrop.Drop.m_levelMultiplierNotAmount)))
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "amount-only gate", effect); }
                int amountOnlyGate = codeMatcher.Pos + 1;
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Ldloc_S),
                    new CodeMatch(OpCodes.Ldc_I4_S),
                    new CodeMatch(OpCodes.Ble)
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "drop limit", effect); }
                int dropLimit = codeMatcher.Pos;
                object amount = codeMatcher.Instruction.operand;

                // `if (amount > 100) { amount = 100; }` becomes `if (amount > 100) { amount = DropLimit(amount, 100); }`.
                codeMatcher.MoveTo(dropLimit + 3);
                codeMatcher.InsertAndAdvance(new CodeInstruction(OpCodes.Ldloc_S, amount).MoveLabelsFrom(codeMatcher.Instruction))
                    .Advance(1)
                    .InsertAndAdvance(Transpilers.EmitDelegate(DropLimit));
                codeMatcher.MoveTo(amountOnlyGate).InsertAndAdvance(
                    Transpilers.EmitDelegate(OverrideLevelMultiplierNotAmount)
                );
                codeMatcher.MoveTo(amountGate).InsertAndAdvance(
                    Transpilers.EmitDelegate(OverrideLootScalingEnabler)
                );
                codeMatcher.MoveTo(chanceScale)
                    .Set(OpCodes.Call, AccessTools.Method(typeof(CalculateLootPerLevelStyle), nameof(ChanceScaleOverride), new Type[] { typeof(int) }));
                codeMatcher.MoveTo(levelScale).RemoveInstructions(15).InsertAndAdvance(
                    Transpilers.EmitDelegate(DetermineLootScale)
                );

                return codeMatcher.Instructions();
            }

            // Vanilla caps each drop's amount; SLS lifts the cap except for loot left to vanilla.
            private static int DropLimit(int amount, int vanillaLimit) {
                return VanillaLoot ? vanillaLimit : amount;
            }

            private static bool OverrideLootScalingEnabler(bool defaultlootLevelMultiplier) {
                if (ValConfig.ScaleAllLootByLevel.Value && VanillaLoot == false) { return true; }
                return defaultlootLevelMultiplier;
            }

            // Vanilla sets m_levelMultiplierNotAmount on drops whose chance grows with level but whose amount does not,
            // such as trophies. Overriding m_levelMultiplier alone left those at one, so ScaleAllLootByLevel clears
            // this gate too.
            private static bool OverrideLevelMultiplierNotAmount(bool levelMultiplierNotAmount) {
                if (ValConfig.ScaleAllLootByLevel.Value && VanillaLoot == false) { return false; }
                return levelMultiplierNotAmount;
            }

            // Chance multiplier for the vanilla chance branch, written by DetermineLootScale at the
            // top of each GenerateDropList run and read per-drop by ChanceScaleOverride in that run.
            private static float chancePerLevelChanceMultiplier = 1f;

            // Replaces the (float)num cast in vanilla's `chance *= (float)num`. ChancePerLevel grows
            // the chance by its own configurable ramp instead of the amount multiplier; every other
            // style keeps vanilla semantics (chance scales by the same multiplier as amounts).
            private static float ChanceScaleOverride(int amountMultiplier) {
                if (LootStyles.SelectedLootFactor == LootFactorType.ChancePerLevel && VanillaLoot == false) {
                    return chancePerLevelChanceMultiplier;
                }
                return amountMultiplier;
            }

            // This determines the "level" that is used to generate loot multipled by level in vanilla configurations
            private static int DetermineLootScale(Character character) {
                // Reset first so every early return leaves vanilla chance behavior in place.
                chancePerLevelChanceMultiplier = 1f;
                // A missing character, or a base (0-star, level 1) creature, scales to 1x. This matches the
                // custom-loot path's level==1 short-circuit (MultiplyLootPerLevel/ExponentLootPerLevel) and
                // avoids a null deref inside SelectCharacterLootSettings.
                if (character == null) { return 1; }
                int char_level = character.GetLevel();
                // Vanilla's multiplier, as the instructions this replaces compute it.
                if (VanillaLoot) { return Mathf.Max(1, (int)Mathf.Pow(2f, char_level - 1)); }
                char_level = LootStyles.LootScalingLevel(character, char_level);
                LootStyles.SelectCharacterLootSettings(character, out DistanceLootModifier distance_bonus);

                if (LootStyles.SelectedLootFactor == LootFactorType.ChancePerLevel) {
                    chancePerLevelChanceMultiplier = ValConfig.ChanceBaseChancePerLevel.Value + ((ValConfig.PerLevelLootChanceScale.Value + distance_bonus.ChanceScaleFactorBonus) * char_level);
                }

                if (char_level <= 1) { return 1; }

                float min;
                float max;
                // The linear styles add their scale once per star on top of a 1x base, as MultiplyLootPerLevel does, so a
                // starred creature never multiplies its drops by less than a 0-star one. The default scale of 1 still
                // gives level x the vanilla amount.
                int stars = char_level - 1;
                if (LootStyles.SelectedLootFactor == LootFactorType.PerLevel) {
                    min = 1f + stars * (distance_bonus.MinAmountScaleFactorBonus + ValConfig.PerLevelLootScale.Value);
                    max = 1f + stars * (distance_bonus.MaxAmountScaleFactorBonus + ValConfig.PerLevelLootScale.Value);
                } else if (LootStyles.SelectedLootFactor == LootFactorType.Exponential) {
                    // Implicit 1x base plus the per-level scale, raised to the star count (level-1) so a
                    // 0-star creature stays 1x. Matches ExponentLootPerLevel's effective base of
                    // scale_factor(1) + PerLevelLootScale + bonus; defaults (scale 1.0) reproduce
                    // vanilla's 2^(level-1) doubling.
                    min = Mathf.Pow(1f + ValConfig.PerLevelLootScale.Value + distance_bonus.MinAmountScaleFactorBonus, char_level - 1);
                    max = Mathf.Pow(1f + ValConfig.PerLevelLootScale.Value + distance_bonus.MaxAmountScaleFactorBonus, char_level - 1);
                } else if (LootStyles.SelectedLootFactor == LootFactorType.ChancePerLevel) {
                    // Chance gate + linear amounts: drop amounts scale exactly like PerLevel, while the
                    // chance branch multiplies by a configurable per-level ramp instead of the amount
                    // multiplier (see ChanceScaleOverride).
                    min = 1f + stars * (distance_bonus.MinAmountScaleFactorBonus + ValConfig.PerLevelLootScale.Value);
                    max = 1f + stars * (distance_bonus.MaxAmountScaleFactorBonus + ValConfig.PerLevelLootScale.Value);
                } else {
                    // Fallback just leveled loot scale without distance bonus
                    // With a min of 1 to prevent 0 drops
                    min = 1f + stars * ValConfig.PerLevelLootScale.Value;
                    max = 1f + stars * ValConfig.PerLevelLootScale.Value;
                }
                // Clamp before rounding: Pow can reach float Infinity at very high max levels, and the
                // vanilla body multiplies drop amounts by this value in int math.
                min = Mathf.Min(min, LootStyles.MaxLootScaleResult);
                max = Mathf.Min(max, LootStyles.MaxLootScaleResult);
                // A linear multiplier rounds up with the chance of its fraction, so 1.5 per star averages 1.5 rather than
                // always rounding to 2. Exponential keeps rounding to the nearest, as ExponentLootPerLevel does.
                float roll = UnityEngine.Random.Range(min, max);
                int result = LootStyles.SelectedLootFactor == LootFactorType.Exponential ? Mathf.RoundToInt(roll) : LootStyles.RandomRound(roll);
                if (result < 1) { result = 1; }
                if (ValConfig.EnableDebugLootDetails.Value) {
                    string chanceDetail = LootStyles.SelectedLootFactor == LootFactorType.ChancePerLevel ? $" Chance multiplier {chancePerLevelChanceMultiplier}." : "";
                    Logger.LogDebug($"Loot Factor {LootStyles.SelectedLootFactor} | lvl {char_level} select {min} <-> {max} selected {result}.{chanceDetail}");
                }
                return result;
            }
        }

        [HarmonyPatch]
        public static class MineRockPerformancePatch {
            //[HarmonyEmitIL(".dumps")]
            //[HarmonyDebug]
            [HarmonyTranspiler]
            [HarmonyPatch(typeof(MineRock), nameof(MineRock.RPC_Hit))]
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator) {
                var codeMatcher = new CodeMatcher(instructions);
                // The vanilla drop loop is bracketed and removed as a span rather than as two fixed
                // instruction counts (6 then 30). 1.0.7 rewrote that loop - Instantiate is now folded into
                // the OnCreateNew argument list and carries a new `cheated` flag - so the old counts cut in
                // the wrong places, and the single check sat after both removals where it could no longer
                // catch it. Both ends are anchored on named members now, and both are found before anything
                // is mutated.
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Ldfld, AccessTools.Field(typeof(MineRock), nameof(MineRock.m_dropItems))),
                    new CodeMatch(OpCodes.Callvirt, GetDropList)
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched("MineRock.RPC_Hit", "drop loop", VanillaDrops); }
                int start = codeMatcher.Pos;

                // `if (this.m_removeWhenDestroyed && this.AllDestroyed())` is the first statement after the
                // loop, and m_removeWhenDestroyed is read exactly once in RPC_Hit.
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Ldarg_0),
                    new CodeMatch(OpCodes.Ldfld, AccessTools.Field(typeof(MineRock), nameof(MineRock.m_removeWhenDestroyed)))
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched("MineRock.RPC_Hit", "end of drop loop", VanillaDrops); }
                int end = codeMatcher.Pos;

                // The ldarg.0 ahead of `start` is left in place: it supplies `this` to the delegate below.
                codeMatcher.Start().Advance(start)
                    .RemoveInstructions(end - start)
                    .InsertAndAdvance(
                        new CodeInstruction(OpCodes.Ldarg_2), // load hitdata
                        Transpilers.EmitDelegate(ModifyMinerockDrops)
                    );

                return codeMatcher.Instructions();
            }
            internal static void ModifyMinerockDrops(MineRock instance, HitData hit) {
                // Modify Loot Drop for minerock5
                List<LootEntry> optimizeDrops = LootStyles.ModifyRockDropsOrDefault(instance.transform, instance.m_dropItems, Utils.GetPrefabName(instance.gameObject), LevelSelection.DeterministicDetermineRockLevel(instance.gameObject.transform.position));
                Vector3 position = hit.m_point - hit.m_dir * 0.2f + UnityEngine.Random.insideUnitSphere * 0.3f;
                position.y += 0.5f; // Offset the drops upwards slightly, this is primarily to fix ores which are partially in the ground
                LootPerformanceChanges.DropItemsPreferAsync(position, optimizeDrops);
            }
        }

        [HarmonyPatch(typeof(MineRock5))]
        public static class MineRock5performancePatch {
            //[HarmonyEmitIL(".dumps")]
            //[HarmonyDebug]
            [HarmonyTranspiler]
            [HarmonyPatch(nameof(MineRock5.DamageArea))]
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator) {
                var codeMatcher = new CodeMatcher(instructions, generator);
                // Span-based rather than a fixed RemoveInstructions(27), for the same reason as MineRock
                // above: 1.0.7 rewrote the drop loop and added `cheated`/`gamepadEffectsExclusiveToPlayer`
                // locals, so a hardcoded count now cuts in the wrong place. vector3 is still local slot 3 -
                // it is declared ahead of both new locals - so the Ldloc_3 below is still correct.
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Ldarg_0),
                    new CodeMatch(OpCodes.Ldfld, AccessTools.Field(typeof(MineRock5), nameof(MineRock5.m_dropItems))),
                    new CodeMatch(OpCodes.Callvirt, GetDropList)
                    );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched("MineRock5.DamageArea", "drop loop", VanillaDrops); }
                int start = codeMatcher.Advance(1).Pos;

                // `if (this.AllDestroyed())` is the first statement after the loop, and DamageArea calls it
                // exactly once. Matched by operand so it holds whether the call is emitted as call or callvirt.
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Ldarg_0),
                    new CodeMatch(i => i.Calls(AccessTools.Method(typeof(MineRock5), nameof(MineRock5.AllDestroyed), Type.EmptyTypes)))
                    );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched("MineRock5.DamageArea", "end of drop loop", VanillaDrops); }
                int end = codeMatcher.Pos;

                // The ldarg.0 ahead of `start` is left in place: it supplies `this` to the delegate below.
                codeMatcher.Start().Advance(start)
                    .RemoveInstructions(end - start)
                    .InsertAndAdvance(
                        new CodeInstruction(OpCodes.Ldloc_3),
                        Transpilers.EmitDelegate(MineDrop)
                    );
                return codeMatcher.Instructions();
            }

            internal static void MineDrop(MineRock5 instance, Vector3 vector) {
                string name = MineRock5PrefabName(instance);
                // Remains a creature left behind scale by its stars instead of the rock level (see CreatureRemains).
                int remainsLevel = CreatureRemains.CarriedLevel(instance.m_nview);
                List<LootEntry> optimizeDrops;
                if (remainsLevel > 0) {
                    optimizeDrops = LootStyles.ModifyRemainsDropsOrDefault(instance.transform, instance.m_dropItems, name, remainsLevel);
                } else {
                    optimizeDrops = LootStyles.ModifyRockDropsOrDefault(instance.transform, instance.m_dropItems, name, LevelSelection.DeterministicDetermineRockLevel(vector));
                }
                LootPerformanceChanges.DropItemsPreferAsync(vector, optimizeDrops);
            }

            // Vanilla's MineRock5.Awake renames every instance "___MineRock5 m_meshFilter" by naming the MeshFilter it
            // adds to it, so the object's name never matches a custom loot entry. The ZDO keeps the real prefab.
            private static string MineRock5PrefabName(MineRock5 instance) {
                ZDO zdo = instance.m_nview != null ? instance.m_nview.GetZDO() : null;
                GameObject prefab = zdo != null && ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(zdo.GetPrefab()) : null;
                return prefab != null ? prefab.name : Utils.GetPrefabName(instance.gameObject);
            }
        }

        [HarmonyPatch(typeof(DropOnDestroyed))]
        public static class DropItemsNonCharacterPerformancePatch {

            //[HarmonyEmitIL(".dumps")]
            //[HarmonyDebug]
            [HarmonyTranspiler]
            [HarmonyPatch(nameof(DropOnDestroyed.OnDestroyed))]
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions /*, ILGenerator generator*/) {
                var codeMatcher = new CodeMatcher(instructions);
                // The store slot is deliberately not matched. It used to be stloc.2, but 1.0.7 added a
                // `bool cheated` local ahead of dropList and pushed it to slot 3 - and because the guard
                // below used to sit after Advance/Insert, a miss would not have been caught before the
                // instructions were already spliced in at the wrong offset. Pinning m_dropWhenDestroyed
                // instead is slot-independent, and DropOnDestroyed has exactly one GetDropList call.
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Ldarg_0),
                    new CodeMatch(OpCodes.Ldfld, AccessTools.Field(typeof(DropOnDestroyed), nameof(DropOnDestroyed.m_dropWhenDestroyed))),
                    new CodeMatch(OpCodes.Callvirt, GetDropList)
                    );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched("DropOnDestroyed.OnDestroyed", "drop list", VanillaDrops); }
                codeMatcher
                    .Advance(1)
                    .InsertAndAdvance(
                        Transpilers.EmitDelegate(DropItemsOnDestroy),
                        new CodeInstruction(OpCodes.Ret)
                        );
                return codeMatcher.Instructions();
            }

            private static void DropItemsOnDestroy(DropOnDestroyed instance) {
                int level = LevelSelection.DetermineisticDetermineObjectLevel(instance.transform.position);
                LootStyles.SelectObjectDistanceBonus(instance.transform, out DistanceLootModifier distance_bonus);
                List<LootEntry> optimizeDrops = LootStyles.ModifyObjectDropsOrDefault(instance.m_dropWhenDestroyed, Utils.GetPrefabName(instance.gameObject), level, distance_bonus, DropType.Destructible);
                // Vanilla's drop point: raised to the ground if the object sat below it, then lifted once by m_spawnYOffset.
                Vector3 dropPos = instance.transform.position;
                float groundHeight = ZoneSystem.instance.GetGroundHeight(dropPos);
                if (dropPos.y < groundHeight) { dropPos.y = groundHeight + 0.1f; }
                dropPos += Vector3.up * instance.m_spawnYOffset;
                LootPerformanceChanges.DropItemsPreferAsync(dropPos, optimizeDrops);
            }
        }

        [HarmonyPatch(typeof(TreeBase))]
        public static class DropItemsTreeBasePerformancePatch {

            //[HarmonyEmitIL(".dumps")]
            //[HarmonyDebug]
            [HarmonyTranspiler]
            [HarmonyPatch(nameof(TreeBase.RPC_Damage))]
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions /*, ILGenerator generator*/) {
                var codeMatcher = new CodeMatcher(instructions);

                // Span-based rather than a fixed RemoveInstructions(54). 1.0.7 added a
                // `gamepadEffectsExclusiveToPlayer` local, changed the hit-effect Create signature and
                // introduced a whole new m_spawnOnDamage projectile block to RPC_Damage, so the old count
                // no longer lands on the end of the drop loop. Bracketing the loop also removes the need
                // for the trailing Insert(Ldarg_0): the old count deliberately overran into
                // `this.gameObject.SetActive(false)` and had to put that receiver back by hand.
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Ldarg_0),
                    new CodeMatch(OpCodes.Ldfld, AccessTools.Field(typeof(TreeBase), nameof(TreeBase.m_dropWhenDestroyed))),
                    new CodeMatch(OpCodes.Callvirt, GetDropList)
                    );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched("TreeBase.RPC_Damage", "drop loop", VanillaDrops); }
                int start = codeMatcher.Advance(1).Pos;

                // `this.gameObject.SetActive(false)` is the first statement after the loop and the only
                // SetActive call in RPC_Damage.
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Ldarg_0),
                    new CodeMatch(i => i.Calls(AccessTools.PropertyGetter(typeof(Component), nameof(Component.gameObject)))),
                    new CodeMatch(OpCodes.Ldc_I4_0),
                    new CodeMatch(i => i.Calls(AccessTools.Method(typeof(GameObject), nameof(GameObject.SetActive), new Type[] { typeof(bool) })))
                    );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched("TreeBase.RPC_Damage", "end of drop loop", VanillaDrops); }
                int end = codeMatcher.Pos;

                // The ldarg.0 ahead of `start` is left in place: it supplies `this` to the delegate below.
                codeMatcher.Start().Advance(start)
                    .RemoveInstructions(end - start)
                    .InsertAndAdvance(
                        Transpilers.EmitDelegate(TreebaseDropDestroyedItems)
                    );

                return codeMatcher.Instructions();
            }

            private static void TreebaseDropDestroyedItems(TreeBase instance) {
                List<LootEntry> optimizeDrops = LootStyles.ModifyTreeDropsOrDefault(instance);
                // Lifted once by m_spawnYOffset, as vanilla does, so the loot does not start inside the stump or the ground.
                Vector3 dropPos = instance.transform.position + Vector3.up * instance.m_spawnYOffset;
                LootPerformanceChanges.DropItemsPreferAsync(dropPos, optimizeDrops);
            }
        }

        [HarmonyPatch(typeof(Pickable))]
        public static class PickableDropPatch {
            //[HarmonyEmitIL(".dumps")]
            //[HarmonyDebug]
            [HarmonyTranspiler]
            [HarmonyPatch(nameof(Pickable.RPC_Pick))]
            static public IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator) {
                var codeMatcher = new CodeMatcher(instructions, generator);
                // Only adds a skip over the vanilla main-item drop; its amount and loop are left in place. Other mods
                // hook that span - Valheim Plus scales pickable yields with a call right after the amount is stored -
                // and this patch used to remove it whole and rebuild it in a delegate, which lost their changes
                // whichever mod patched first. Valheim Plus also re-patches on joining a server, which re-runs this
                // transpiler on top of its own, so the anchors below must hold with its call in the span.

                // End of the section: the `if (!m_extraDrops.IsEmpty())` block begins right after the drop loop.
                const string method = "Pickable.RPC_Pick";
                const string effect = "pickables ignore SLS loot tables";
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Ldarg_0),
                    new CodeMatch(OpCodes.Ldfld, AccessTools.Field(typeof(Pickable), nameof(Pickable.m_extraDrops)))
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "extra drops", effect); }
                int extraDropsPos = codeMatcher.Pos;

                // Start of the vanilla main-item drop calculation: `this.m_dontScale ? ...`
                codeMatcher.Start().MatchStartForward(
                    new CodeMatch(OpCodes.Ldarg_0),
                    new CodeMatch(OpCodes.Ldfld, AccessTools.Field(typeof(Pickable), nameof(Pickable.m_dontScale)))
                );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "drop calculation", effect); }
                int dropStart = codeMatcher.Pos;

                codeMatcher.MoveTo(extraDropsPos).CreateLabel(out Label extraDrops);
                codeMatcher.MoveTo(dropStart);
                // Any jump into the calculation is moved onto the check, so nothing reaches the drop without it.
                codeMatcher.InsertAndAdvance(
                    new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(codeMatcher.Instruction), // The pickable
                    Transpilers.EmitDelegate(DropConfiguredPickable),
                    new CodeInstruction(OpCodes.Brtrue, extraDrops)
                );

                return codeMatcher.Instructions();
            }

            // Drops a pickable that has an SLS loot table and returns true, so its vanilla drop is skipped. Returns false
            // for every other pickable, which then drops exactly as vanilla (and any other mod patching it) decides.
            internal static bool DropConfiguredPickable(Pickable instance) {
                string name = Utils.GetPrefabName(instance.gameObject);
                //Logger.LogDebug($"Checking for custom loot for {name} available: {string.Join(",", LootSystemData.SLS_Drop_Settings.NonCharacterSpecificLoot.Keys)}");
                if (LootSystemData.SLS_Drop_Settings?.NonCharacterSpecificLoot?.ContainsKey(name) != true) { return false; }

                //Logger.LogDebug($"Custom Pickable loot set for {name}");
                Vector3 dropPos = instance.transform.position + Vector3.up * instance.m_spawnOffset;
                int level = LevelSelection.DetermineisticDetermineObjectLevel(instance.transform.position);
                List<LootEntry> drops = LootStyles.ModifyPickableDropsOrDefault(instance.transform, name, level);
                LootPerformanceChanges.DropItemsPreferAsync(dropPos, drops);
                return true;
            }
        }
    }
}
