using HarmonyLib;
using StarLevelSystem.common;
using StarLevelSystem.Data;
using StarLevelSystem.modules;
using StarLevelSystem.modules.AnimationAndSpeed;
using StarLevelSystem.modules.Damage;
using StarLevelSystem.modules.Exclusion;
using StarLevelSystem.modules.Health;
using StarLevelSystem.modules.LevelSystem;
using StarLevelSystem.modules.Modifiers;
using StarLevelSystem.modules.Sizes;
using StarLevelSystem.modules.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using static StarLevelSystem.common.DataObjects;
using static StarLevelSystem.Data.CreatureModifiersData;

namespace StarLevelSystem.Modifiers {
    internal static class Evolve {

        // Sent to the killer's owner for each kill it makes. See SoulEaterAndEvolveOnDeath.
        private const string RPC_EvolveKill = "SLS_EvolveKill";

        [HarmonyPatch(typeof(Character), nameof(Character.Awake))]
        public static class RegisterEvolveKillRPC {
            private static void Postfix(Character __instance) {
                // Same condition vanilla registers its own Character RPCs under.
                if (__instance.IsPlayer() || __instance.m_nview == null || __instance.m_nview.GetZDO() == null) { return; }
                __instance.m_nview.Register(RPC_EvolveKill, (long sender) => CountKill(__instance));
            }
        }

        [HarmonyPatch(typeof(Character), nameof(Character.OnDeath))]
        public static class SoulEaterAndEvolveOnDeath {
            private static void Prefix(Character __instance) {
                // Owner only, like vanilla's own death work: a creature with a death animation runs OnDeath from
                // the animation event on every client that plays it, which counted the kill (and could level the
                // killer) once per client.
                if (__instance == null || __instance.IsPlayer() || __instance.m_nview == null || __instance.m_nview.IsOwner() == false || __instance.m_lastHit == null) {
                    return;
                }
                Character chara = __instance.m_lastHit.GetAttacker();
                if (chara == null || chara.m_nview == null || chara.m_nview.IsValid() == false || chara.m_nview.HasOwner() == false) { return; }
                Dictionary<string, ModifierType> mods = CompositeLazyCache.GetCreatureModifiers(chara);
                if (mods != null && mods.Keys.Contains(ModifierNames.Evolving.ToString())) {
                    // This peer owns the creature that died, not necessarily its killer, and the kill count and any
                    // level-up are writes to the killer's ZDO. Its owner makes them; InvokeRPC routes there, and runs
                    // in place when that is this peer.
                    chara.m_nview.InvokeRPC(RPC_EvolveKill);
                }
            }
        }

        // Runs on the killer's owner.
        private static void CountKill(Character chara) {
            if (chara == null || chara.m_nview == null || chara.m_nview.IsValid() == false || chara.m_nview.IsOwner() == false) { return; }
            // A kill only counts towards a level-up, which is not SLS's to give a Level-excluded creature; its count holds,
            // as at the max level.
            if ((CreatureExclusion.Get(chara) & (Excluded.Modifiers | Excluded.Level)) != 0) { return; }
            Dictionary<string, ModifierType> mods = CompositeLazyCache.GetCreatureModifiers(chara);
            if (mods != null && mods.Keys.Contains(ModifierNames.Evolving.ToString())) {
                CreatureModConfig cmcfg = CreatureModifierOverrides.GetEffectiveConfig(chara, ModifierNames.Evolving.ToString(), mods[ModifierNames.Evolving.ToString()]);
                int level = chara.m_level;
                // Held at the max level wherever the over-level reroll would act on the next one: the cache rebuild below
                // rolled a fresh random level into the entry (so size and colors followed it, not the evolved level), and
                // the next load clamped the creature back to max anyway. The kill count holds too, so a raised max
                // resumes from it. Same gate and bound DetermineLevel and StartZOwnerCreatureRoutines use.
                if (LevelSelection.OverLevelRerollEnabled(chara)) {
                    LevelSelection.SelectCreatureBiomeSettings(chara.gameObject, out _, out CreatureSpecificSetting creatureSettings, out BiomeSpecificSetting biomeSettings, out Heightmap.Biome biome);
                    if (level >= LevelSelection.GetMaxCreatureLevel(chara, creatureSettings, biomeSettings, biome)) { return; }
                }
                int kills = chara.m_nview.GetZDO().GetInt(SLS_EVOLVE, 0);
                kills += 1;
                int levelup_req = Mathf.RoundToInt(cmcfg.BasePower + (cmcfg.PerlevelPower * level));
                Logger.LogDebug($"Evolve check: {kills} >= {levelup_req}");
                if (kills >= levelup_req) {
                    int newLevel = level + 1;
                    chara.m_nview.GetZDO().Set(ZDOVars.s_level, newLevel);
                    // Vanilla only copies s_level into m_level in Character.Awake, and GetAndSetLocalCache only
                    // reconciles m_level for non-owners - so on the owning client the live level stayed behind
                    // the ZDO, and everything reading it (speed/health scaling, the hud stars, the modifier
                    // name/icon budget) lagged a level. Same pairing StartZOwnerCreatureRoutines uses.
                    chara.m_level = newLevel;
                    kills = 1;
                    CharacterCacheEntry scd = CompositeLazyCache.GetAndSetLocalCache(chara, updateCache: true);
                    // The rebuilt entry has none of the modifiers' changes yet, so the re-apply below dropped them:
                    // a Big creature shrank and a Fast one slowed on every level-up. Set up again at the new level.
                    CreatureModifiers.SetupRebuiltEntry(chara, scd);
                    // Evolution modifier roll. Runs after the cache rebuild (the new modifier is set up against
                    // the fresh entry) and before the stat re-apply below, which then picks up its changes.
                    bool rolledModifier = false;
                    if (ValConfig.EvolvingCanRollNewModifiers.Value) {
                        rolledModifier = CreatureModifiers.TryRollEvolutionModifier(chara, scd, newLevel);
                        // A rolled modifier's peer refresh has replaced the entry here; re-apply from that one.
                        scd = CompositeLazyCache.GetCacheEntry(chara) ?? scd;
                    }
                    // No entry when nothing of SLS's setup is left to the creature: the speed re-apply would throw on it.
                    if (scd != null) {
                        SpeedModifications.ApplySpeedModifications(chara, scd);
                        DamageModifications.ApplyDamageModification(chara, scd);
                        SizeModifications.SetSizeModification(chara.gameObject, chara.m_nview, scd, true);
                        HealthModifications.ForceApplyHealthModifications(chara, scd);
                    }
                    chara.Heal(chara.GetMaxHealth() * 5f);
                    // Moves the hud to the new level from this entry. Left to notice the level itself, it would throw
                    // the entry away and build another.
                    UIHudControl.InvalidateCacheEntry(chara);
                    // Every other peer still shows the old level: nothing there notices s_level change. A rolled
                    // modifier's peer refresh already moves them to the new level.
                    if (rolledModifier == false) { ModifierPeerRefresh.SendLevel(chara, newLevel); }
                    Logger.LogDebug($"Evolve: {chara} level: {level} -> {newLevel}");
                }
                chara.m_nview.GetZDO().Set(SLS_EVOLVE, kills);
            }
        }
    }
}
