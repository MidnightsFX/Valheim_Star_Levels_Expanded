using HarmonyLib;
using StarLevelSystem.common;
using StarLevelSystem.Data;
using StarLevelSystem.modules;
using StarLevelSystem.modules.Damage;
using StarLevelSystem.modules.Exclusion;
using System.Collections.Generic;
using UnityEngine;
using static StarLevelSystem.common.DataObjects;
using static StarLevelSystem.Data.CreatureModifiersData;

namespace StarLevelSystem.Modifiers
{
    public static class LifeLink
    {
        [HarmonyPatch(typeof(Character), nameof(Character.RPC_Damage))]
        public static class LifeLinkDamageDistributionPatch {
            // Per-creature redirect cooldown (owner-local; RPC_Damage runs on the damaged creature's
            // owner). A single static float here was one GLOBAL cooldown shared by every LifeLink
            // creature in the world.
            static readonly Dictionary<ZDOID, float> NextAllowedRedirection = new Dictionary<ZDOID, float>();

            // Enum.ToString allocates, and this prefix runs for every hit on every character.
            static readonly string LifeLinkKey = ModifierNames.LifeLink.ToString();

            public static void Prefix(Character __instance, HitData hit, bool __runOriginal) {
                // Players never carry modifiers; skip the lookup for every hit they take. A hit another prefix dropped
                // has nothing to share.
                if (__runOriginal == false || __instance == null || __instance.IsPlayer()) { return; }
                if (CompositeLazyCache.TryGetCreatureModifier(__instance, LifeLinkKey, out ModifierType lifeLinkType)) {
                    //Logger.LogDebug($"Lifelink triggered for {__instance.name}");
                    CreatureModConfig cfg = CreatureModifierOverrides.GetEffectiveConfig(__instance, LifeLinkKey, lifeLinkType);
                    // Fraction of the hit the linked target keeps; the linked neighbour absorbs the rest.
                    float kept_fraction = 1 - (cfg.BasePower + (cfg.PerlevelPower * __instance.m_level));
                    kept_fraction = Mathf.Clamp(kept_fraction, 0.1f, 1f);

                    HitData transferHit = new HitData() { m_attacker = hit.m_attacker, m_damage = hit.m_damage };

                    // Minimum damage to transfer is 20
                    if (transferHit.GetTotalDamageOptions() < 20f) {
                        return;
                    }

                    // Not allowed to redirect damage more than once every second, to prevent infinite loops and excessive damage transfer
                    ZDOID cid = __instance.GetZDOID();
                    if (NextAllowedRedirection.TryGetValue(cid, out float nextAllowed) && Time.realtimeSinceStartup < nextAllowed) {
                        return;
                    }

                    // Split, not duplicate: the neighbour absorbs the redirected share and the original
                    // hit keeps the rest. Previously BOTH sides took kept_fraction x the full hit, so a
                    // LifeLink creature INCREASED the total damage dealt (up to ~2x the incoming hit).
                    transferHit.m_damage.Modify(1f - kept_fraction);
                    // The source hit already carries the attacker's bonuses. SendShare keeps the transfer out of
                    // Character.Damage, where SLS's attacker-side prefixes live; the mark keeps them off it anyway
                    // if anything routes it back through there.
                    DamageModifications.MarkSynthesized(transferHit);
                    NextAllowedRedirection[cid] = Time.realtimeSinceStartup + 1f;
                    if (NextAllowedRedirection.Count > 256) { PruneExpiredCooldowns(); }

                    List<Character> CharactersNearby = SLSExtensions.GetCharactersInRange(__instance.transform.position, 15f);
                    bool transferred = false;
                    foreach (Character character in CharactersNearby) {
                        // No players, not self, and only a creature that can take the share for the boss. With
                        // none, the boss takes the whole hit.
                        if (character.IsPlayer() || character == __instance || IsLinkTarget(character, __instance) == false) { continue; }
                        if (Logger.IsDebugEnabled) { Logger.LogDebug($"Distributing Damage to {character.m_name}"); }

                        // TODO: Improve VFX for this
                        //if (CreatureModifiersData.LoadedSecondaryEffects.ContainsKey(CreatureModifiersData.ModifierDefinitions[ModifierNames.LifeLink.ToString()].SecondaryEffect)) {
                        //    Vector3 targetTravel = __instance.transform.position - character.transform.position;
                        //    GameObject go = GameObject.Instantiate(CreatureModifiersData.LoadedSecondaryEffects[CreatureModifiersData.ModifierDefinitions[ModifierNames.LifeLink.ToString()].SecondaryEffect], targetTravel, Quaternion.identity);
                        //}
                        
                        SendShare(character, transferHit);
                        transferred = true;
                        break;
                    }

                    if (transferred) {
                        hit.m_damage.Modify(kept_fraction);
                    }
                }
            }

            // A share sent to a creature that cannot take it is lost, because the boss's own hit is reduced
            // either way. That ruled out tames (they took the player's damage), creatures already dying or dead
            // (they ignore damage), and creatures the game treats as the boss's enemies. Health is read from the
            // synced value, since only the owner of a dying creature marks it dead. A creature another mod keeps out
            // of SLS's modifiers takes no part in one. Nor does Kall's summoning phase: a share of an Aspect's death
            // blast would count there as another Aspect's death.
            private static bool IsLinkTarget(Character candidate, Character boss) {
                if (candidate.m_nview == null || candidate.m_nview.IsValid() == false) { return false; }
                if (BossPhases.IsSummoningPhase(candidate)) { return false; }
                if (candidate.IsTamed() || candidate.IsDead() || candidate.GetHealth() <= 0f) { return false; }
                if (candidate.GetBaseAI() == null) { return false; }
                if (BaseAI.IsEnemy(candidate, boss) || BaseAI.IsEnemy(boss, candidate)) { return false; }
                return CreatureExclusion.Has(candidate, Excluded.Modifiers) == false;
            }

            // Sends the share to the target's owner the way vanilla Character.Damage does, without going through
            // Character.Damage itself. That method is where outgoing-hit effects hook in, SLS's attacker bonuses
            // and ElementalChaos as well as other mods' (EpicLoot's crits, lifesteal, Mercenary and Wager costs),
            // and all of them already ran on the hit this share was split from. The attacker stays on the share
            // so kill credit and aggro still go to them.
            private static void SendShare(Character target, HitData share) {
                // Character.Damage's prefix is also where SLS applies the target's own damage-received modifiers,
                // which the share should still meet.
                CharacterCacheEntry targetEntry = CompositeLazyCache.GetCacheEntry(target);
                if (targetEntry != null) {
                    DamageModifications.ApplyDamageModifiers(share, target, targetEntry.DamageRecievedModifiers);
                }
                share.m_weakSpot = target.FindWeakSpotIndex(share.m_hitCollider);
                target.m_nview.InvokeRPC("RPC_Damage", share);
            }

            private static void PruneExpiredCooldowns() {
                float now = Time.realtimeSinceStartup;
                List<ZDOID> expired = new List<ZDOID>();
                foreach (KeyValuePair<ZDOID, float> kvp in NextAllowedRedirection) {
                    if (kvp.Value < now) { expired.Add(kvp.Key); }
                }
                foreach (ZDOID id in expired) { NextAllowedRedirection.Remove(id); }
            }
        }
    }
}
