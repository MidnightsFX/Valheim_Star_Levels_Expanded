using StarLevelSystem.common;
using StarLevelSystem.Data;
using StarLevelSystem.modules.Exclusion;
using StarLevelSystem.modules.Health;
using StarLevelSystem.modules.LevelSystem;
using StarLevelSystem.modules.Sizes;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static StarLevelSystem.common.DataObjects;

namespace StarLevelSystem.modules.CreatureSetup {
    internal static class CreatureSetupQueue {

        // Keyed by the full ZDOID (not the bare uint ZDOID.ID) so setup tracking for creatures created
        // by different peers with overlapping per-peer ID counters does not collide. See CompositeLazyCache.
        // The value is the instance the running worker serves. A worker can outlive its instance by up to one
        // poll, and if the creature streams back in during that window the new instance gets its own worker; the
        // old one must then not release the new one's entry on its way out (see the finally in ProcessEntry).
        private static readonly Dictionary<ZDOID, Character> InProgress = new Dictionary<ZDOID, Character>(ZDOIDComparer.Instance);

        // Creatures whose next setup replaces the size and health they already carry, see RunSetup.
        private static readonly HashSet<ZDOID> RefreshRequested = new HashSet<ZDOID>(ZDOIDComparer.Instance);

        // How often a worker re-checks a creature it cannot set up yet (no owner, or an owner whose roll has not
        // replicated). A client keeps tens of these loaded at the edge of its area for as long as it stays there,
        // so this is a timed wait rather than a per-frame check. It is also the longest a creature this machine
        // has just been handed stays unrolled, which is under the server's own 2 s ownership pass.
        private static readonly WaitForSeconds AwaitRollPoll = new WaitForSeconds(1f);

        // How much setup work this machine does per frame, in Stopwatch ticks (2 ms). A zone loads its creatures a few
        // frames apart and every one of them waits the same InitialDelayBeforeSetup, so their setups came due together:
        // shortly after joining a world the profiler caught a 300 ms frame spent almost entirely on creature setup. A
        // worker that finds this frame's budget spent tries again next frame. The first setup of a frame always runs, so
        // a slow one still finishes, and a client's loading screen has no budget, as it hides any stutter.
        private static readonly long FrameBudgetTicks = System.Diagnostics.Stopwatch.Frequency / 500;
        private static long frameSpentTicks;
        private static int budgetFrame = -1;

        // Adds a creature to the queue. Returns false when the request is a duplicate
        // (a setup coroutine is already running for this creature) or the character is invalid.
        internal static bool Enqueue(Character chara, int levelOverride, bool spawnMultiply, float delay, Dictionary<string, ModifierType> requiredModifiers, List<string> notAllowedModifiers) {
            if (chara == null) { return false; }
            if (chara.IsPlayer()) { return false; }
            if (chara.m_nview == null || chara.m_nview.IsValid() == false) { return false; }

            ZDOID id = chara.GetZDOID();
            if (id == ZDOID.None) { return false; }
            if ((CreatureExclusion.Get(chara) & Excluded.Setup) == Excluded.Setup) { return false; }
            if (InProgress.TryGetValue(id, out Character running) && ReferenceEquals(running, chara)) { return false; }
            InProgress[id] = chara;

            TaskRunner.Run().StartCoroutine(ProcessEntry(chara, id, levelOverride, spawnMultiply, delay, requiredModifiers, notAllowedModifiers));
            return true;
        }


        // For a changed setting: call before CreatureSetup. A creature already in the queue is refreshed by the worker it has.
        internal static void MarkForRefresh(Character chara) {
            if (chara == null || chara.IsPlayer() || chara.m_nview == null || chara.m_nview.IsValid() == false) { return; }
            ZDOID id = chara.GetZDOID();
            if (id != ZDOID.None) { RefreshRequested.Add(id); }
        }

        // Whether this instance's setup has yet to finish. A worker left over from an earlier instance of the same
        // creature does not count, as it ends without setting this one up.
        internal static bool IsPending(Character chara) {
            if (chara == null) { return false; }
            ZDOID id = chara.GetZDOID();
            return id != ZDOID.None && InProgress.TryGetValue(id, out Character running) && ReferenceEquals(running, chara);
        }

        // Cleanup hook for destroyed creatures - drops all tracking.
        internal static void RemoveTracking(ZDOID id) {
            if (id == ZDOID.None) { return; }
            InProgress.Remove(id);
            RefreshRequested.Remove(id);
        }

        // Per-creature setup worker. Waits for the requested delay, then waits for a valid ZNetView, for room in this
        // frame's setup budget and for a rolled level/modifier set it may show (or its own ownership, to roll one),
        // prepares the cache, and runs CharacterSetup. Only the setup itself is retried up to
        // FallbackDelayBeforeCreatureSetup attempts.
        //
        // This never takes ownership of the creature. Owners come from the server alone: ZDOMan.ReleaseNearbyZDOS
        // hands every unowned persistent ZDO in a player's active area to that player every 2 s, in single player
        // too (the host runs it for itself). An unowned creature is invisible anyway, since Character.CustomFixedUpdate
        // calls SetVisible(zdo.HasOwner()), so waiting for the server costs nothing a player can see. Claiming here
        // used to make every client that loaded an unowned creature at the edge of its area (outside the active area,
        // where the server does not consider it present) take the creature, which the server then took back or gave
        // to someone else, and the next client to load it claimed it again.
        private static IEnumerator ProcessEntry(Character chara, ZDOID id, int levelOverride, bool spawnMultiply, float delay, Dictionary<string, ModifierType> requiredModifiers, List<string> notAllowedModifiers) {
            try {
            // At least to the next frame: with no delay this coroutine would otherwise run inside the creature's own
            // Instantiate, before the mod spawning it could call SetCreatureExcluded.
            if (delay > 0f) {
                yield return new WaitForSeconds(delay);
            } else {
                yield return null;
            }

            int maxAttempts = ValConfig.FallbackDelayBeforeCreatureSetup.Value;
            float retryDelay = 1f;
            bool success = false;
            int attempts = 0;
            bool awaitedOwner = false;

            while (success == false) {
                // ZNetScene destroys the instance when the creature leaves this machine's loaded area or dies,
                // which is what ends a worker that is still waiting below.
                if (chara == null) { break; }

                if (chara.m_nview == null || chara.m_nview.IsValid() == false) {
                    yield return new WaitForSeconds(retryDelay);
                    attempts++;
                    if (attempts >= maxAttempts) { break; }
                    continue;
                }

                if (FrameBudgetSpent()) {
                    yield return null;
                    continue;
                }
                long passStart = System.Diagnostics.Stopwatch.GetTimestamp();

                // Nothing to show until the owner has rolled, and only the owner may roll (strict ZDO-owner authority).
                // Either nobody owns the creature yet or its owner's roll has not replicated, so wait, spending no
                // attempts: the worker ends only with the instance. Re-checked every poll, so the pass after this
                // machine becomes the owner (the server assigns it, or anything else hands it over) takes the owner
                // branch below and rolls. A creature that already carries a roll skips this, owned or not, and is set
                // up from its ZDO at once.
                // Excluded since it was queued, by its mod or its owner's saved decision reaching this machine.
                Excluded excluded = CreatureExclusion.Get(chara);
                if ((excluded & Excluded.Setup) == Excluded.Setup) { break; }

                // An owner never rolls a creature whose level is left to another mod, so there is no roll to wait for.
                bool isOwner = chara.m_nview.IsOwner();
                if (isOwner == false && levelOverride <= 0 && (excluded & Excluded.Level) == 0 && AwaitsOwnerPass(chara, chara.m_nview.GetZDO())) {
                    ChargeFrameBudget(passStart);
                    awaitedOwner = true;
                    yield return AwaitRollPoll;
                    continue;
                }

                // ForceControlAllSpawns keeps its old meaning here: a non-owner still reaches the owner routines,
                // which return early for it (StartZOwnerCreatureRoutines checks IsZOwner itself).
                bool isRoller = isOwner || ValConfig.ForceControlAllSpawns.Value;
                CharacterCacheEntry cce;
                if (isRoller) {
                    cce = CompositeLazyCache.GetAndSetLocalCache(chara, levelOverride, requiredModifiers, notAllowedModifiers);
                    CompositeLazyCache.StartZOwnerCreatureRoutines(chara, cce, spawnMultiply);
                } else {
                    // Non-owner: build a read-only display cache straight from the synced ZDO. With the
                    // owner-only roll guards this never rolls or writes.
                    cce = CompositeLazyCache.GetAndSetLocalCache(chara, levelOverride, requiredModifiers, notAllowedModifiers);
                }

                success = RunSetup(chara, id, cce);
                if (success && awaitedOwner && Logger.IsDebugEnabled) {
                    Logger.LogDebug($"{cce.RefCreatureName} set up after waiting for its owner's pass ({(isOwner ? "rolled here, as the new owner" : "read from the owner's roll")}).");
                }

                if (success == false) {
                    attempts++;
                    if (attempts == maxAttempts - 1) {
                        // Fallback - force a fresh cache, and (only as the roller) the ZOwner routine, then setup.
                        CharacterCacheEntry fallback = CompositeLazyCache.GetAndSetLocalCache(chara, levelOverride, requiredModifiers, notAllowedModifiers, updateCache: true);
                        if (fallback != null) {
                            if (isRoller) {
                                CompositeLazyCache.StartZOwnerCreatureRoutines(chara, fallback, spawnMultiply);
                            }
                            success = RunSetup(chara, id, fallback);
                            if (success) { Logger.LogDebug($"{fallback.RefCreatureName} running delayed setup."); }
                        }
                    }
                }
                ChargeFrameBudget(passStart);

                if (success == false) {
                    if (attempts >= maxAttempts) { break; }
                    yield return new WaitForSeconds(retryDelay);
                }
            }
            } finally {
                // Always release tracking: a throw anywhere in the setup above (or this coroutine
                // being stopped) would otherwise leave the ZDOID in InProgress forever, and the
                // creature could never be enqueued for setup again this session. Only this worker's own
                // entry, though: a new instance of the same creature may have enqueued since this one died.
                if (id != ZDOID.None && InProgress.TryGetValue(id, out Character tracked) && ReferenceEquals(tracked, chara)) {
                    InProgress.Remove(id);
                    RefreshRequested.Remove(id);
                }
            }
        }

        // A normal setup keeps the size and health a creature already carries, and one marked for a refresh replaces them.
        // The flags are up for this one call, which does not yield. A setup can wait frames for the budget above, so flags
        // held for a whole settings reload were down again before most creatures got here, and those kept their old size.
        private static bool RunSetup(Character chara, ZDOID id, CharacterCacheEntry cce) {
            if (RefreshRequested.Contains(id) == false) { return CreatureSetupControl.RunCharacterSetup(chara, cce); }
            SizeModifications.ForceUpdateSize = true;
            HealthModifications.ForceUpdateHealth = true;
            try {
                bool success = CreatureSetupControl.RunCharacterSetup(chara, cce);
                if (success) { RefreshRequested.Remove(id); }
                return success;
            } finally {
                SizeModifications.ForceUpdateSize = false;
                HealthModifications.ForceUpdateHealth = false;
            }
        }

        // Whether this frame's setup budget is used up. The first call of a frame starts a fresh budget.
        private static bool FrameBudgetSpent() {
            if (budgetFrame != Time.frameCount) {
                budgetFrame = Time.frameCount;
                frameSpentTicks = 0;
                return false;
            }
            return frameSpentTicks >= FrameBudgetTicks && InLoadingScreen() == false;
        }

        private static void ChargeFrameBudget(long passStart) {
            frameSpentTicks += System.Diagnostics.Stopwatch.GetTimestamp() - passStart;
        }

        // ZNetScene.InLoadingScreen is also true whenever there is no local player, which on a dedicated server is always.
        private static bool InLoadingScreen() {
            return ZNet.instance != null && ZNet.instance.IsDedicated() == false && ZNetScene.instance != null && ZNetScene.instance.InLoadingScreen();
        }

        // Whether the creature still needs its owner's pass before a non-owner may set it up: no finished roll yet, or
        // a stored level over its current maximum that the owner rerolls (OverLevelCreaturesGetRerolledOnLoad). The
        // second is DetermineLevel's own reroll test with the bound StartZOwnerCreatureRoutines corrects to. Without it
        // a non-owner would set the creature up at the stale level and finish, and since a player loading a creature is
        // almost never its owner yet, nothing would correct it when this machine was handed it a moment later.
        private static bool AwaitsOwnerPass(Character chara, ZDO zdo) {
            if (CompositeLazyCache.HasRolledSetup(zdo) == false) { return true; }
            if (LevelSelection.OverLevelRerollEnabled(chara) == false) { return false; }
            LevelSelection.SelectCreatureBiomeSettings(chara.gameObject, out _, out CreatureSpecificSetting creatureSettings, out BiomeSpecificSetting biomeSettings, out Heightmap.Biome biome);
            return zdo.GetInt(ZDOVars.s_level, 0) > LevelSelection.GetMaxCreatureLevel(chara, creatureSettings, biomeSettings, biome);
        }
    }
}
