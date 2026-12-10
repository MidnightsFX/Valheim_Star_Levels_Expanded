using HarmonyLib;
using StarLevelSystem.common;
using StarLevelSystem.Data;
using StarLevelSystem.modules.CreatureSetup;
using StarLevelSystem.modules.Sizes;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;
using static StarLevelSystem.common.DataObjects;

namespace StarLevelSystem.modules
{
    class SpawnLevelExtension
    {
        // Note: This can't be dumped due to the name containing illegal characters
        //[HarmonyEmitIL(".dumps")]
        [HarmonyPatch]
        internal static class SpawnCommandDelegate {
            [HarmonyTargetMethod]
            internal static MethodBase FindSpawnCommandDelegateMethod() {
                return AccessTools.GetDeclaredMethods(typeof(Terminal)).Where(method => method.Name.IndexOf("__spawn|", StringComparison.Ordinal) >= 0).FirstOrDefault();
            }

            [HarmonyTranspiler]
            internal static IEnumerable<CodeInstruction> SpawnCommandDelegateTranspiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator) {
                const string method = "The spawn command";
                const string effect = "it keeps vanilla's level limit";
                Type[] parameters = new Type[] { typeof(int), typeof(int) };
                MethodInfo mathfMin = AccessTools.Method(typeof(Mathf), nameof(Mathf.Min), parameters);
                var codeMatcher = new CodeMatcher(instructions, generator)
                    .Start()
                    .MatchStartForward(
                        // Both parameter types are pinned: AccessTools matches argumentTypes exactly and
                        // returns null rather than throwing when it misses, and a CodeMatch built on a null
                        // operand matches *any* Call - so a stale array silently anchors on the wrong
                        // instruction instead of missing. 1.0.7 added `bool cheated`.
                        new CodeMatch(OpCodes.Call, AccessTools.Method(typeof(ItemDrop), nameof(ItemDrop.OnCreateNew), new Type[] { typeof(GameObject), typeof(bool) })));
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "OnCreateNew call", effect); }
                // The level compare is searched for rather than assumed to sit a fixed distance from
                // the anchor: 1.0.7 inserted a `component2.m_itemData.m_durability = ...` block between
                // OnCreateNew and `if (level > 1)`, which broke the old contiguous four-instruction
                // match. Only the display-class field load is Ldarg_1-based in between, so the first
                // hit after the anchor is still the level test.
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Ldarg_1),
                    new CodeMatch(OpCodes.Ldfld),
                    new CodeMatch(OpCodes.Ldc_I4_1));
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "level test", effect); }
                int levelTest = codeMatcher.Pos + 2;
                codeMatcher.MatchStartForward(new CodeMatch(OpCodes.Call, mathfMin));
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "first Mathf.Min call", effect); }
                int firstMin = codeMatcher.Pos;
                codeMatcher.Advance(1).MatchStartForward(new CodeMatch(OpCodes.Call, mathfMin));
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "second Mathf.Min call", effect); }
                int secondMin = codeMatcher.Pos;
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Callvirt, AccessTools.Method(typeof(Character), nameof(Character.SetLevel), new Type[] { typeof(int) })));
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "SetLevel call", effect); }
                int setLevel = codeMatcher.Pos;
                codeMatcher.MatchStartForward(
                    new CodeMatch(OpCodes.Ldarg_1),
                    new CodeMatch(OpCodes.Ldc_I4_4),
                    new CodeMatch(OpCodes.Stfld));
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched(method, "level cap", effect); }
                int levelCap = codeMatcher.Pos;

                MethodInfo minDelegate = AccessTools.Method(typeof(SpawnCommandDelegate), nameof(MathfMinDelegate), parameters);
                codeMatcher.MoveTo(levelCap)
                    .SetInstructionAndAdvance(new CodeInstruction(OpCodes.Nop))
                    .SetInstructionAndAdvance(new CodeInstruction(OpCodes.Nop))
                    .SetInstructionAndAdvance(new CodeInstruction(OpCodes.Nop));
                codeMatcher.MoveTo(setLevel)
                    .RemoveInstructions(1)
                    .InsertAndAdvance(
                        new CodeInstruction(
                            OpCodes.Call, AccessTools.Method(typeof(SpawnCommandDelegate), nameof(SetCreatureSpawnLevel), new Type[] { typeof(Character), typeof(int) }))
                    );
                codeMatcher.MoveTo(secondMin).SetInstructionAndAdvance(new CodeInstruction(OpCodes.Call, minDelegate));
                codeMatcher.MoveTo(firstMin).SetInstructionAndAdvance(new CodeInstruction(OpCodes.Call, minDelegate));
                codeMatcher.MoveTo(levelTest).RemoveInstruction().InsertAndAdvance(
                    new CodeInstruction(OpCodes.Ldc_I4_0)
                );
                return codeMatcher.InstructionEnumeration();
            }

            static int MathfMinDelegate(int level, int value) {
                return level;
            }

            static void SetCreatureSpawnLevel(Character chara, int level) {
                //Logger.LogDebug($"Setting {chara.name} to lvl: {level}");
                CharacterCacheEntry cce = CompositeLazyCache.GetAndSetLocalCache(chara, level, updateCache: true);
                chara.m_nview.GetZDO().Set(ZDOVars.s_level, level);
                CreatureSetupControl.CreatureSetup(chara, leveloverride: level, multiply: false, delay: 0.01f);
            }
        }
    }
}
