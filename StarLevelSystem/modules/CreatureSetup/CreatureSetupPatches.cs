using HarmonyLib;
using StarLevelSystem.common;
using StarLevelSystem.modules.Exclusion;
using StarLevelSystem.modules.Sizes;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static StarLevelSystem.common.DataObjects;

namespace StarLevelSystem.modules.CreatureSetup {
    internal static class CreatureSetupPatches {

        [HarmonyPatch(typeof(Character), nameof(Character.Awake))]
        public static class CreatureCharacterExtension {
            public static void Postfix(Character __instance) {
                // Re-apply persisted boss status: Character.m_boss isn't networked/saved, so without this a
                // nemesis miniboss would fall back to the narrow enemy healthbar on clients / after reload.
                // Done before EnemyHud.ShowHud picks a template so it gets the wide boss bar.
                ZDO zdo = __instance.m_nview != null ? __instance.m_nview.GetZDO() : null;
                if (zdo != null && zdo.GetBool(SLS_NEMESIS_BOSS, false)) {
                    __instance.m_boss = true;
                    // Match vanilla bosses: persist the wide boss healthbar within range even after de-alert.
                    __instance.m_dontHideBossHud = true;
                }

                // A boss phase spawned by the previous phase's death takes over its level, modifiers and exclusion before
                // anything rolls them.
                BossPhases.InheritFromLastPhase(__instance);

                // Asked first, so another mod's predicate decides before SLS changes anything about the creature.
                Excluded excluded = zdo != null ? CreatureExclusion.Get(__instance, zdo) : Excluded.None;

                // A creature sized before comes back at that size now rather than when the delayed setup below runs.
                if ((excluded & Excluded.Stats) == 0) { SizeModifications.ApplyStoredSize(__instance, zdo); }

                if ((excluded & Excluded.Setup) == Excluded.Setup) { return; }
                CreatureSetupControl.CreatureSetup(__instance, delay: ValConfig.InitialDelayBeforeSetup.Value);
            }
        }

        [HarmonyPatch(typeof(Character), nameof(Character.SetLevel))]
        public static class PreventInvalidLeveledCharacters {
            public static void Prefix(ref int level) {
                if (level <= 1) { level = 1; }
            }
        }
    }
}
