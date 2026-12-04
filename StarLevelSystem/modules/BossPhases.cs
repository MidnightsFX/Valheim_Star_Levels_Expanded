using HarmonyLib;
using StarLevelSystem.Data;
using StarLevelSystem.modules.Exclusion;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using ValheimCommunityPatch.API;
using static StarLevelSystem.common.DataObjects;

namespace StarLevelSystem.modules
{
    // The Deep North's final boss is fought as three creatures. FrozenKing's death effects spawn FrozenKing_p2, and
    // FrozenKing_p2's spawn FrozenKing_p3, so each phase is a fresh ZDO that would roll its own level and modifiers.
    // Each phase instead takes over what the one before it had, so the players fight one Kall throughout.
    //
    // Phase 2 (the summoning phase) is immune to everything but nonPlayer damage, and the only nonPlayer damage in the
    // fight is the blast each Aspect makes when it dies: a fixed 1000, spawned without an owner, from a chain of Aspects
    // each spawned by the death effects of the one before. Stars and world level raise phase 2's health past what the
    // blasts add up to, which left it immune for good, so here each Aspect's blast takes an equal share of its health.
    internal static class BossPhases
    {
        // Each boss phase, and the phase its death effects spawn.
        private static readonly Dictionary<string, string> NextPhase = new Dictionary<string, string>() {
            { "FrozenKing", "FrozenKing_p2" },
            { "FrozenKing_p2", "FrozenKing_p3" },
        };

        private static readonly HashSet<int> Phases = new HashSet<int>(NextPhase.Keys.Concat(NextPhase.Values).Select(name => name.GetStableHashCode()));

        private const string PhaseOnePrefab = "FrozenKing";

        // Handed down as they are: the name another mod gave the boss, and the stats it changed through the API.
        private static readonly string[] CarriedText = { SLS_NAME, SLS_BASE_STATS, SLS_PERLEVEL_STATS, SLS_DMGRECV_STATS, SLS_DMGBONUS_STATS };

        // Valheim Community Patch's copy of this fix, which SLS turns off so every machine runs the same one: SLS is on
        // every machine in the world, VCP need not be, and ownership of phase 2 and of each Aspect moves between players.
        private const string CommunityPatchFixId = "KallAspectPhasePatch";

        // VCP's key, so a fight saved while VCP ran the fix carries on here. On phase 2's ZDO, so a new owner carries
        // on the count and every fight starts from zero.
        private static readonly int KillsKey = "VCP_KallAspectKills".GetStableHashCode();

        private const float RescueSeconds = 60f;

        private static int summoningPhase;
        private static readonly HashSet<int> Aspects = new HashSet<int>();
        private static bool warned;
        private static bool communityPatchFixOff;

        // Set only while a boss phase's OnDeath runs on its owner: vanilla instantiates the next phase inside it, and
        // that instance's Character.Awake runs there and then, before Instantiate returns. The dying phase's ZDO is only
        // destroyed after its death effects.
        private static string pendingPhase;
        private static ZDO pendingFrom;

        internal static bool IsAspect(Character chara) {
            return Aspects.Contains(PrefabHash(chara));
        }

        internal static bool IsSummoningPhase(Character chara) {
            return summoningPhase != 0 && PrefabHash(chara) == summoningPhase;
        }

        internal static bool IsPhase(Character chara) {
            return Phases.Contains(PrefabHash(chara));
        }

        private static int PrefabHash(Character chara) {
            ZNetView nview = chara != null ? chara.m_nview : null;
            return nview != null && nview.IsValid() ? nview.GetZDO().GetPrefab() : 0;
        }

        // Called from the Character.Awake postfix, ahead of SLS's setup and its exclusion check. Writes what the dying
        // phase had onto the next one's ZDO, where setup reads it as already rolled. The phase was just instantiated on
        // this machine, so this machine owns it.
        internal static void InheritFromLastPhase(Character chara) {
            if (pendingPhase == null || chara == null || chara.m_nview == null || chara.m_nview.IsValid() == false || chara.m_nview.IsOwner() == false) { return; }
            if (Utils.GetPrefabName(chara.gameObject) != pendingPhase) { return; }
            ZDO from = pendingFrom;
            ZDO to = chara.m_nview.GetZDO();

            // First, as it decides what else is SLS's to hand over.
            int exclusion = from.GetInt(SLS_EXCLUDE, 0);
            if (exclusion != 0) { to.Set(SLS_EXCLUDE, exclusion); }
            Excluded excluded = CreatureExclusion.Get(chara, to);

            foreach (string key in CarriedText) {
                string value = from.GetString(key, "");
                if (value.Length > 0) { to.Set(key, value); }
            }
            // The same fight going on, not a spawn for spawn rates to multiply or the Nemesis spawner to join.
            to.Set(SLS_SPAWN_MULT, true);

            if ((excluded & Excluded.Level) == 0) {
                // The level the first phase died at, whatever a later phase's own level became.
                int level = from.GetInt(SLS_PHASE_LEVEL, 0);
                if (level <= 0) { level = from.GetInt(ZDOVars.s_level, 0); }
                if (level > 0) {
                    to.Set(SLS_PHASE_LEVEL, level);
                    if (to.GetInt(ZDOVars.s_level, 0) <= 0) {
                        to.Set(ZDOVars.s_level, level);
                        chara.m_level = level;
                    }
                }
            }

            if ((excluded & Excluded.Modifiers) == 0) {
                // A phase that rolled no modifiers stores a set too, so the next one does not roll its own either.
                string mods = from.GetString(SLS_MODSV2, null);
                byte[] legacyMods = mods == null ? from.GetByteArray(SLS_MODIFIERS) : null;
                if (mods != null) { to.Set(SLS_MODSV2, mods); }
                if (legacyMods != null) { to.Set(SLS_MODIFIERS, legacyMods); }
                CreatureModifierOverrides.CopyStored(from, to);

                // What the modifiers have built up. A Summoner's minions still alive keep counting against its cap. The
                // shield is left behind: each phase starts with a full one, as it starts with full health.
                float smallRoll = from.GetFloat(SLS_SMALL, -1f);
                if (smallRoll >= 0f) { to.Set(SLS_SMALL, smallRoll); }
                int souls = from.GetInt(SLS_SOULEATER, 0);
                if (souls > 0) { to.Set(SLS_SOULEATER, souls); }
                int evolveKills = from.GetInt(SLS_EVOLVE, 0);
                if (evolveKills > 0) { to.Set(SLS_EVOLVE, evolveKills); }
                string summoned = from.GetString(SLS_SUMMONED, "");
                if (summoned.Length > 0) { to.Set(SLS_SUMMONED, summoned); }
            }

            Logger.LogDebug($"{pendingPhase} takes over level {to.GetInt(ZDOVars.s_level, 0)} and modifiers '{to.GetString(SLS_MODSV2, "")}' from the phase before it.");
        }

        [HarmonyPatch(typeof(Character), nameof(Character.OnDeath))]
        public static class HandOverToNextPhase {
            // Owner only, as vanilla creates the death effects on the owner alone.
            private static void Prefix(Character __instance) {
                pendingPhase = null;
                pendingFrom = null;
                if (__instance == null || __instance.m_nview == null || __instance.m_nview.IsValid() == false || __instance.m_nview.IsOwner() == false) { return; }
                if (NextPhase.TryGetValue(Utils.GetPrefabName(__instance.gameObject), out string next) == false) { return; }
                pendingPhase = next;
                pendingFrom = __instance.m_nview.GetZDO();
            }

            // A finalizer, so a throw inside OnDeath cannot leave the next creature of that name to inherit from this one.
            private static void Finalizer() {
                pendingPhase = null;
                pendingFrom = null;
            }
        }

        // Followed through the prefabs rather than listed, so a rebalance of the summons carries over: phase 1's death
        // effects hold phase 2 and the first summon projectile, then projectile, SpawnAbility, Aspect, and the
        // projectiles in that Aspect's death effects.
        [HarmonyPatch(typeof(ZNetScene), nameof(ZNetScene.Awake))]
        public static class FindSummoningPhase {
            private static void Postfix(ZNetScene __instance) {
                summoningPhase = 0;
                Aspects.Clear();

                GameObject phaseOne = __instance.GetPrefab(PhaseOnePrefab);
                Character king = phaseOne != null ? phaseOne.GetComponent<Character>() : null;
                if (king != null) {
                    HashSet<GameObject> seen = new HashSet<GameObject>();
                    Stack<GameObject> pending = new Stack<GameObject>();

                    foreach (EffectList.EffectData effect in king.m_deathEffects.m_effectPrefabs) {
                        if (effect.m_prefab == null) { continue; }
                        if (effect.m_prefab.GetComponent<Character>() != null) {
                            summoningPhase = effect.m_prefab.name.GetStableHashCode();
                        } else {
                            pending.Push(effect.m_prefab);
                        }
                    }

                    while (pending.Count > 0) {
                        GameObject prefab = pending.Pop();
                        if (prefab == null || seen.Add(prefab) == false) { continue; }

                        Projectile projectile = prefab.GetComponent<Projectile>();
                        if (projectile != null) {
                            pending.Push(projectile.m_spawnOnHit);
                            foreach (GameObject spawn in projectile.m_randomSpawnOnHit) { pending.Push(spawn); }
                        }

                        SpawnAbility ability = prefab.GetComponent<SpawnAbility>();
                        if (ability != null && ability.m_spawnPrefab != null) {
                            foreach (GameObject spawn in ability.m_spawnPrefab) { pending.Push(spawn); }
                        }

                        Character aspect = prefab.GetComponent<Character>();
                        if (aspect != null) {
                            Aspects.Add(prefab.name.GetStableHashCode());
                            foreach (EffectList.EffectData effect in aspect.m_deathEffects.m_effectPrefabs) { pending.Push(effect.m_prefab); }
                        }
                    }
                }

                if (summoningPhase == 0 || Aspects.Count == 0) {
                    summoningPhase = 0;
                    Aspects.Clear();
                    if (warned == false) {
                        warned = true;
                        Logger.LogWarning("Could not find Kall's summoning phase in the game data; a starred Kall may not leave his second phase.");
                    }
                    return;
                }

                Logger.LogDebug($"Kall's summoning phase has {Aspects.Count} Aspects.");
                // Main thread, and long after every plugin's Awake, so VCP needs no BepInDependency to load first.
                if (communityPatchFixOff == false) {
                    communityPatchFixOff = true;
                    CommunityPatchAPI.DisableFix(CommunityPatchFixId, "StarLevelSystem runs this fix itself, for its starred Kall");
                }
            }
        }

        // Kall's side (other Aspects, the Elder Aspect's roots, Kall, and minions summoned by modifiers) kills Aspects,
        // which moves the fight on without the players. Priority.First, so later prefixes such as LifeLink see the hit
        // dropped; dropping the whole RPC also drops the stagger, push and burning or poison it would have left.
        [HarmonyPatch(typeof(Character), nameof(Character.RPC_Damage))]
        public static class DropAspectFriendlyFire {
            [HarmonyPriority(Priority.First)]
            private static bool Prefix(Character __instance, HitData hit) {
                if (Aspects.Count == 0 || hit == null || IsAspect(__instance) == false) { return true; }
                // The friend test vanilla area attacks use.
                Character attacker = hit.GetAttacker();
                return attacker == null || attacker.IsPlayer() || BaseAI.IsEnemy(attacker, __instance);
            }
        }

        [HarmonyPatch(typeof(Character), nameof(Character.RPC_Damage))]
        public static class AspectDeathTakesShare {
            // Read before the original, which scales and resists the hit in place. Priority.Last, so a prefix that
            // skips the hit is seen.
            [HarmonyPriority(Priority.Last)]
            private static void Prefix(Character __instance, HitData hit, bool __runOriginal, out bool __state) {
                __state = __runOriginal && summoningPhase != 0 && hit != null && hit.HaveAttacker() == false &&
                          hit.m_damage.m_nonPlayer > 0f && IsSummoningPhase(__instance) && __instance.m_nview.IsOwner();
            }

            // The game's own hit has landed first, so its damage number and effects stay; this only lowers health to the
            // share. Runs even when the game dropped the hit during a cutscene.
            private static void Postfix(Character __instance, bool __state) {
                if (__state == false || __instance.IsDead() || __instance.m_nview.IsValid() == false) { return; }

                ZDO zdo = __instance.m_nview.GetZDO();
                int kills = zdo.GetInt(KillsKey) + 1;
                zdo.Set(KillsKey, kills);

                int total = Aspects.Count;
                float health = __instance.GetHealth();
                float share = kills >= total ? 0f : __instance.GetMaxHealth() * (1f - (float)kills / total);

                Logger.LogDebug($"Kall's Aspect {kills} of {total} is dead; his health {health:0} -> {Mathf.Min(health, share):0}.");
                if (health <= share) { return; }

                // CheckDeath runs every owner tick, so zero health finishes the phase and spawns the next.
                __instance.SetHealth(share);
            }
        }

        // An Aspect killed while it rises drops its summon below the ground, and one removed by another mod never dies,
        // so the chain can stop short and leave phase 2 immune.
        [HarmonyPatch(typeof(Character), nameof(Character.Awake))]
        public static class RescueSummoningPhase {
            private static void Postfix(Character __instance) {
                if (IsSummoningPhase(__instance)) { __instance.StartCoroutine(EndWithoutAspects(__instance)); }
            }
        }

        // Counts on the owner only, so a new owner waits its own full time.
        private static IEnumerator EndWithoutAspects(Character phase) {
            WaitForSeconds wait = new WaitForSeconds(1f);
            float lastSeen = Time.time;
            while (true) {
                yield return wait;
                if (phase.m_nview.IsValid() == false || phase.m_nview.IsOwner() == false || AspectLoaded()) {
                    lastSeen = Time.time;
                    continue;
                }
                if (Time.time - lastSeen < RescueSeconds || phase.IsDead() || phase.GetHealth() <= 0f) { continue; }

                Logger.LogInfo($"No Aspect of Kall's has been near for {RescueSeconds:0} seconds; ending his summoning phase.");
                phase.SetHealth(0f);
                yield break;
            }
        }

        private static bool AspectLoaded() {
            foreach (Character chara in Character.GetAllCharacters()) {
                if (IsAspect(chara)) { return true; }
            }
            return false;
        }
    }
}
