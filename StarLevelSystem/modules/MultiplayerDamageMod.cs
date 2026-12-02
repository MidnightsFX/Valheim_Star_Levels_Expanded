using HarmonyLib;
using StarLevelSystem.common;
using StarLevelSystem.modules.Exclusion;
using UnityEngine;

namespace StarLevelSystem.modules
{
    // Vanilla hands the difficulty scales only a position. Character.RPC_Damage asks for its attacker's and
    // Character.ApplyDamage for the creature hit, so those two note whether that creature's stats are left to another
    // mod, and the scale patches below then let vanilla answer.
    internal static class DifficultyScaleSubject {
        internal static bool StatsExcluded;

        [HarmonyPatch(typeof(Character), nameof(Character.RPC_Damage))]
        public static class Attacker {
            private static void Prefix(HitData hit, out bool __state) {
                __state = StatsExcluded;
                StatsExcluded = hit != null && CreatureExclusion.Has(hit.GetAttacker(), Excluded.Stats);
            }

            // Restores rather than clears: ApplyDamage runs inside RPC_Damage.
            private static void Finalizer(bool __state) {
                StatsExcluded = __state;
            }
        }

        [HarmonyPatch(typeof(Character), nameof(Character.ApplyDamage))]
        public static class Target {
            private static void Prefix(Character __instance, out bool __state) {
                __state = StatsExcluded;
                StatsExcluded = CreatureExclusion.Has(__instance, Excluded.Stats);
            }

            private static void Finalizer(bool __state) {
                StatsExcluded = __state;
            }
        }
    }

    // Both patches replace vanilla's per-player difficulty outright: with SLS's scaling off a group faces solo creatures.
    // Valheim Plus's [Game] difficulty scales, when that section is on, multiply onto SLS's result (or stand alone while
    // SLS's is off) by vanilla's own formulas, since V+ only applies them by feeding the vanilla ones this skips.
    public static class MultiplayerDamageMod {
        [HarmonyPatch(typeof(Game), nameof(Game.GetDifficultyDamageScalePlayer))]
        public static class PatchPerPlayerDamageScaling {
            public static bool Prefix(Game __instance, Vector3 pos, ref float __result) {
                if (DifficultyScaleSubject.StatsExcluded) { return true; }
                __result = 1f;
                bool slsScaling = ValConfig.EnableMultiplayerEnemyDamageScaling.Value;
                bool valheimPlus = Compatibility.TryGetValheimPlusDifficulty(out float valheimPlusDamagePerPlayer, out _);
                if (slsScaling == false && valheimPlus == false) { return false; }

                int playerDifficulty = __instance.GetPlayerDifficulty(pos);
                if (slsScaling && playerDifficulty >= ValConfig.MultiplayerScalingRequiredPlayersNearby.Value) {
                    float dmgScaler = (1f + playerDifficulty) * ValConfig.MultiplayerEnemyDamageModifier.Value;
                    __result = 1f + dmgScaler;
                }
                if (valheimPlus) { __result *= ValheimPlusDamageDealt(playerDifficulty, valheimPlusDamagePerPlayer); }
                //Logger.LogDebug($"Multiplayer scaling Player receives damage increase: {__result}");
                return false;
            }
        }

        // Vanilla's GetDifficultyDamageScalePlayer with V+'s per-player damage scale.
        internal static float ValheimPlusDamageDealt(int playerDifficulty, float damagePerPlayer) {
            return Mathf.Max(0f, 1f + (playerDifficulty - 1) * damagePerPlayer);
        }
    }

    public static class MultiplayerHealthMod {
        [HarmonyPatch(typeof(Game), nameof(Game.GetDifficultyDamageScaleEnemy))]
        public static class PatchPerPlayerDamageScaling {
            public static bool Prefix(Game __instance, Vector3 pos, ref float __result) {
                if (DifficultyScaleSubject.StatsExcluded) { return true; }
                __result = 1f;
                bool slsScaling = ValConfig.EnableMultiplayerEnemyHealthScaling.Value;
                bool valheimPlus = Compatibility.TryGetValheimPlusDifficulty(out _, out float valheimPlusHealthPerPlayer);
                if (slsScaling == false && valheimPlus == false) { return false; }

                int playerDifficulty = __instance.GetPlayerDifficulty(pos);
                if (slsScaling && playerDifficulty >= ValConfig.MultiplayerScalingRequiredPlayersNearby.Value) {
                    __result = Mathf.Max(1f - (playerDifficulty * ValConfig.MultiplayerEnemyHealthModifier.Value), ValConfig.MultiplayerEnemyMinDamageTaken.Value);
                }
                // After SLS's floor: MultiplayerEnemyMinDamageTaken bounds SLS's own reduction, not V+'s.
                if (valheimPlus) { __result *= ValheimPlusDamageTaken(playerDifficulty, valheimPlusHealthPerPlayer); }
                //Logger.LogDebug($"Multiplayer scaling, Enemy damage taken: {__result}");
                return false;
            }
        }

        // Vanilla's GetDifficultyDamageScaleEnemy with V+'s per-player health scale, kept off zero and negatives.
        internal static float ValheimPlusDamageTaken(int playerDifficulty, float healthPerPlayer) {
            return 1f / Mathf.Max(0.01f, 1f + (playerDifficulty - 1) * healthPerPlayer);
        }
    }
}
