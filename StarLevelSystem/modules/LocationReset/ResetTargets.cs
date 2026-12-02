using StarLevelSystem.common;
using StarLevelSystem.Data;
using StarLevelSystem.modules.Exclusion;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static StarLevelSystem.common.DataObjects;

namespace StarLevelSystem.modules.LocationReset {
    // The three reset tiers.
    //
    //  Tier 1 (RefreshZoneInPlace) mutates surviving ZDOs and never loads a zone or destroys
    //         anything, so it can never touch player property.
    //  Tier 2 (vegetation) and Tier 3 (locations) run inside RegenerateZone, which poke-loads the
    //         zone because PlaceVegetation and SpawnLocation need a live Heightmap and colliders.
    internal static class ResetTargets {

        private static readonly List<ZDO> zdoBuffer = new List<ZDO>();

        // -----------------------------------------------------------------------------------
        // Tier 1 - in-place ZDO refresh
        // -----------------------------------------------------------------------------------
        //
        // Everything here is a ZDO write that vanilla's own Awake path picks up the next time the
        // object loads. No zone is loaded, nothing is destroyed and nothing is created, so this
        // cannot duplicate items or damage a build. It is also where most of the throughput comes
        // from: harvested-but-still-present content is the common case on a busy server.
        //
        // Returns the timers this pass earned a restart on, or null when nothing changed. Nothing is
        // stamped in here: the caller hands them to StampRefreshedTimers once its whole pass is over,
        // and the comment there is why.
        internal static List<int> RefreshZoneInPlace(Vector2s zone, LocationResetConfigSnapshot cfg, bool force, ZoneResetReport report) {
            if (ZDOMan.instance == null) { return null; }
            if (cfg.RefreshPickables == false && cfg.RefreshMineRocks == false && cfg.RefreshContainerLoot == false) { return null; }

            zdoBuffer.Clear();
            dueByPrefab.Clear();
            ZoneObjects.FindObjects(zone, zdoBuffer);
            List<int> timers = null;

            for (int i = 0; i < zdoBuffer.Count; i++) {
                ZDO zdo = zdoBuffer[i];
                if (zdo == null || zdo.IsValid() == false) { continue; }
                int prefab = zdo.m_prefab;
                // A targeted reset refreshes only what it was aimed at. Without this a request to
                // reset one crypt would also re-grow every berry bush and re-fill every ore vein
                // sharing its chunk.
                if (cfg.TargetPrefabHash != 0 && prefab != cfg.TargetPrefabHash) { continue; }

                if (cfg.RefreshPickables && ZoneProtectionScan.PickableHashes.Contains(prefab)) {
                    if (DueForRefresh(zone, prefab, cfg, force, report) == false) { report.PickablesNotDue++; continue; }
                    if (RefreshPickable(zdo, report)) { report.PickablesRefreshed++; timers = NoteRefreshed(timers, prefab); }
                    continue;
                }
                if (cfg.RefreshMineRocks && ZoneProtectionScan.MineRock5Hashes.Contains(prefab)) {
                    if (DueForRefresh(zone, prefab, cfg, force, report) == false) { report.MineRocksNotDue++; continue; }
                    if (RefreshMineRock5(zdo, report)) { report.MineRocksRefreshed++; timers = NoteRefreshed(timers, prefab); }
                    continue;
                }
                if (cfg.RefreshMineRocks && ZoneProtectionScan.MineRockAreaCounts.ContainsKey(prefab)) {
                    if (DueForRefresh(zone, prefab, cfg, force, report) == false) { report.MineRocksNotDue++; continue; }
                    if (RefreshMineRock(zdo, prefab, report)) { report.MineRocksRefreshed++; timers = NoteRefreshed(timers, prefab); }
                    continue;
                }
                if (cfg.RefreshContainerLoot && ZoneProtectionScan.containerHashes.Contains(prefab)) {
                    if (DueForRefresh(zone, prefab, cfg, force, report) == false) { report.ContainersNotDue++; continue; }
                    if (RefreshContainerLoot(zdo, report)) { report.ContainersRefreshed++; timers = NoteRefreshed(timers, prefab); }
                }
            }

            zdoBuffer.Clear();
            return timers;
        }

        // The timer a refresh of this prefab restarts: its own entry's, or the Defaults timer shared by
        // everything in the zone that has no entry. Listed once however many of its ZDOs came back.
        private static List<int> NoteRefreshed(List<int> timers, int prefabHash) {
            int key = LocationResetData.TryGetVegetationEntry(prefabHash, out _) ? prefabHash : LocationResetState.DefaultsTimerKey;
            if (timers == null) { timers = new List<int>(); }
            if (timers.Contains(key) == false) { timers.Add(key); }
            return timers;
        }

        // Restart the timers a RefreshZoneInPlace pass earned, once each.
        //
        // Callers run this after the WHOLE pass -- regeneration included, and whether or not it
        // succeeded, since the in-place writes landed either way -- never between the tiers. A prefab's
        // stamp is shared with Tier 2, and NeedsRegeneration and SelectDueVegetation both read it later
        // in the same pass. Stamped first, a part-mined copper vein would restart copper's 48h clock
        // before the slow lane looked, hiding a fully mined vein in the same chunk from it; a player
        // chipping at one rock every cycle would keep the other from ever coming back.
        //
        // A tracked prefab with no record here yet -- added to the config after this zone's first
        // sight, or on a world with StampOnFirstSight off -- gets its real census first. StampEntryTime
        // alone would create the record with a baseline of 0, which SelectDueVegetation reads as
        // "nothing missing".
        internal static void StampRefreshedTimers(Vector2s zone, List<int> timers) {
            if (timers == null || ZDOMan.instance == null) { return; }
            Dictionary<int, ushort> live = null;
            for (int i = 0; i < timers.Count; i++) {
                int key = timers[i];
                if (key != LocationResetState.DefaultsTimerKey && LocationResetState.TryGetEntry(zone, key, out _) == false) {
                    if (live == null) { live = ZoneProtectionScan.CensusZone(zone); }
                    live.TryGetValue(key, out ushort present);
                    LocationResetState.SetBaseline(zone, key, present);
                }
                LocationResetState.StampEntryTime(zone, key);
            }
        }

        // One due verdict per prefab per pass. A chunk holds hundreds of ZDOs of a handful of prefabs,
        // and nothing restarts a timer until the pass is over, so the answer is the same for all of
        // them -- which also keeps the not-due detail line to one per prefab. Only touched
        // synchronously inside RefreshZoneInPlace, which is what makes sharing it safe, as for zdoBuffer.
        private static readonly Dictionary<int, bool> dueByPrefab = new Dictionary<int, bool>();

        // force skips the timers entirely. An admin asking for a reset now means now, and without this
        // sls-loc-reset would still silently honour every per-prefab timestamp.
        private static bool DueForRefresh(Vector2s zone, int prefabHash, LocationResetConfigSnapshot cfg, bool force, ZoneResetReport report) {
            if (force) { return true; }
            if (dueByPrefab.TryGetValue(prefabHash, out bool due) == false) {
                due = RefreshTimerElapsed(zone, prefabHash, cfg, report);
                dueByPrefab[prefabHash] = due;
            }
            return due;
        }

        // A prefab with its own Vegetation config entry uses that entry's timer and opt-in flag;
        // anything else falls back to Defaults, on one timer its whole zone shares.
        //
        // Intervals measure from the last refresh that actually changed something (StampRefreshedTimers).
        // The Defaults interval used to measure from ZoneStamp instead, which every examination
        // rewrites: with the shipped groups a zone is examined every 6h, so the 72h default could never
        // elapse, and nothing riding on it -- containers, any mineable rock outside Ores -- was ever
        // refreshed.
        private static bool RefreshTimerElapsed(Vector2s zone, int prefabHash, LocationResetConfigSnapshot cfg, ZoneResetReport report) {
            float rate = report.RateMultiplier;
            // Ahead of everything, so the unstamped shortcuts below cannot call an excluded chunk due.
            if (rate <= ZoneRates.Excluded) { return false; }
            long now = LocationResetState.Now;

            if (LocationResetData.TryGetVegetationEntry(prefabHash, out LocationResetData.ResolvedResetEntry entry)) {
                // A distance-scoped group can override the timer for this chunk only.
                entry = entry.ForDistance(ZoneRates.DistanceFor(zone));
                if (entry.Enabled == false) { return false; }
                // Unstamped means no record yet, or one saved before timers started at first sight (see
                // LocationResetState.SetBaseline). Due until a refresh here changes something.
                if (LocationResetState.TryGetEntry(zone, prefabHash, out LocationResetState.EntryRecord record) == false
                        || record.Stamp <= 0) { return true; }
                if (entry.IsDue(record.Stamp, now, rate)) { return true; }
                if (report.Verbose) {
                    report.Detail($"in-place '{entry.Name}' not due ({(now - record.Stamp) / 3600f:0.#}h elapsed, " +
                        $"schedule {entry.DescribeSchedule(now, rate)})");
                }
                return false;
            }

            if (LocationResetState.TryGetZone(zone, out LocationResetState.ZoneRecord zoneRecord) == false) { return false; }
            // No config entry of its own, so this one rides on Defaults - which can itself be a cron
            // schedule, hence the snapshot carrying both forms.
            if (cfg.DefaultSchedule != null) {
                // ZoneStamp is still the right anchor for cron, unlike the interval below. Cron asks
                // whether a fire has landed since the stamp, so however often the zone is examined, a
                // fire comes due at the next examination and not again after it.
                if (cfg.DefaultSchedule.HasElapsedSince(zoneRecord.ZoneStamp, now)) { return true; }
                if (report.Verbose) {
                    report.Detail($"in-place '{ZoneProtectionScan.PrefabNameFor(prefabHash)}' not due " +
                        $"(Defaults schedule {cfg.DefaultSchedule.Describe(now)})");
                }
                return false;
            }
            // Unstamped as above: a zone first seen before its Defaults timer existed.
            if (LocationResetState.TryGetEntry(zone, LocationResetState.DefaultsTimerKey, out LocationResetState.EntryRecord defaults) == false
                    || defaults.Stamp <= 0) { return true; }
            float interval = ZoneRates.ScaleSeconds(cfg.DefaultIntervalSeconds, rate);
            if (now - defaults.Stamp >= interval) { return true; }
            if (report.Verbose) {
                report.Detail($"in-place '{ZoneProtectionScan.PrefabNameFor(prefabHash)}' not due " +
                    $"(Defaults, {(now - defaults.Stamp) / 3600f:0.#}h of {interval / 3600f:0.#}h elapsed)");
            }
            return false;
        }

        // Pickables that hid instead of despawning keep their ZDO with picked=true. Clearing it is a
        // complete restore: Pickable.Awake reads both keys and re-enables m_hideWhenPicked itself.
        // Pickables with no m_hideWhenPicked destroy their ZDO on pick, so they are never seen here
        // and are handled by Tier 2 instead.
        private static bool RefreshPickable(ZDO zdo, ZoneResetReport report) {
            if (zdo.GetBool(ZDOVars.s_picked, false) == false) { return false; }
            if (KeptByMod(zdo, report)) { return false; }
            TakeOwnership(zdo);
            zdo.Set(ZDOVars.s_picked, false);
            zdo.Set(ZDOVars.s_pickedTime, 0L);
            return true;
        }

        // MineRock5 packs every hit area's health into one base64 string. LoadHealth only applies it
        // when the string is non-empty, so blanking it restores each area to its prefab default.
        private static bool RefreshMineRock5(ZDO zdo, ZoneResetReport report) {
            string health = zdo.GetString(ZDOVars.s_health, "");
            if (string.IsNullOrEmpty(health)) { return false; }
            if (KeptByMod(zdo, report)) { return false; }
            TakeOwnership(zdo);
            zdo.Set(ZDOVars.s_health, "");
            return true;
        }

        // Old-style MineRock keeps one float per hit area. Write explicit full health rather than
        // removing the keys, because ZDO.RemoveFloat does not bump the data revision.
        private static bool RefreshMineRock(ZDO zdo, int prefabHash, ZoneResetReport report) {
            if (ZoneProtectionScan.MineRockAreaCounts.TryGetValue(prefabHash, out int areas) == false) { return false; }
            ZoneProtectionScan.MineRockBaseHealth.TryGetValue(prefabHash, out float baseHealth);
            if (baseHealth <= 0f) { return false; }

            float fullHealth = baseHealth;
            if (Game.instance != null) {
                fullHealth += Game.m_worldLevel * baseHealth * Game.instance.m_worldLevelMineHPMultiplier;
            }

            bool changed = false;
            for (int area = 0; area < areas; area++) {
                string key = "Health" + area.ToString();
                if (zdo.GetFloat(key, fullHealth) >= fullHealth) { continue; }
                if (changed == false) {
                    if (KeptByMod(zdo, report)) { return false; }
                    TakeOwnership(zdo);
                    changed = true;
                }
                zdo.Set(key, fullHealth);
            }
            return changed;
        }

        // Re-roll a container's default loot. Only ever applied to containers with no creator, so a
        // player's chest is never touched even if the category action was relaxed.
        private static bool RefreshContainerLoot(ZDO zdo, ZoneResetReport report) {
            if (zdo.GetLong(ZDOVars.s_creator, 0L) != 0L) { return false; }
            if (zdo.GetBool(ZDOVars.s_addedDefaultItems, false) == false) { return false; }
            if (KeptByMod(zdo, report)) { return false; }
            TakeOwnership(zdo);
            zdo.Set(ZDOVars.s_addedDefaultItems, false);
            return true;
        }

        // Vanilla gates replication on ownership, so a write from a non-owner is a local-only edit
        // another peer will overwrite. Claim the ZDO first.
        internal static void TakeOwnership(ZDO zdo) {
            if (zdo.IsOwner()) { return; }
            zdo.SetOwner(ZDOMan.GetSessionID());
        }

        // -----------------------------------------------------------------------------------
        // Tiers 3 and 2 - regeneration (requires a loaded zone)
        // -----------------------------------------------------------------------------------

        // What one regeneration pass is allowed to touch. The chunk gate (ZoneProtectionScan.ScanZone
        // and the PlayerSafeRadius check) decides the vegetation tier; the location is decided by its
        // own LocationGate verdict, taken before the zone was loaded and used here as a ceiling --
        // the gate is asked again right before the clear, and may only narrow that answer.
        internal sealed class ZoneScope {
            internal bool Vegetation;
            internal LocationGate.Verdict Location;
        }

        // onComplete reports whether the regeneration finished cleanly. A failure must NOT be
        // stamped as done: the clear and the respawn are one operation, and abandoning it in the
        // middle would leave the location permanently empty.
        internal static IEnumerator RegenerateZone(Vector2s zone, LocationResetConfigSnapshot cfg,
                                                   bool force, ZoneResetReport report, ZoneScope scope,
                                                   System.Action<bool> onComplete) {
            if (ZoneSystem.instance == null || ZDOMan.instance == null) { onComplete?.Invoke(false); yield break; }
            LocationGate.Scope locationCeiling = scope?.Location != null ? scope.Location.Scope : LocationGate.Scope.None;

            bool loaded = false;
            yield return ZoneLoader.Load(zone, cfg.MaxZoneLoadWaitSeconds, force, (ok) => { loaded = ok; });
            if (loaded == false) {
                // A load timeout is usually transient (the server was busy), so retry shortly. It
                // MUST defer one way or the other: this path used to return before the backoff block
                // below, leaving ZoneStamp untouched, so the zone stayed permanently due and burned
                // MaxZoneLoadWaitSeconds of slow-lane budget on every single cursor lap, forever.
                RetryOrDefer(zone, cfg, report, $"zone did not finish loading in {cfg.MaxZoneLoadWaitSeconds:0}s");
                onComplete?.Invoke(false);
                yield break;
            }
            // Load only registers zones it actually poked, so a zone that came back loaded without being
            // registered is one we adopted while it was already live.
            report.ZoneAdopted = ZoneLoader.WasManuallyLoaded(zone) == false;

            // A location configured with ExtraTerrainRadius can reach past its own chunk, and terrain
            // only resets where a heightmap is live, so those neighbours have to come up too. Loading
            // is hoisted here because the regeneration tiers below are synchronous and cannot yield.
            //
            // Only when the location may be reset in full: every narrower scope leaves the surface,
            // and with it the terrain, alone. This list is then the ONLY source of neighbour zones
            // for every terrain helper below, so none of them can reach a neighbour that never loaded
            // -- on one of those CreateTerrainObjects would raise a terrain compiler with no heightmap.
            List<Vector2s> extraZones = locationCeiling == LocationGate.Scope.Full ? ExtraTerrainZones(zone, cfg) : null;
            if (extraZones != null) {
                for (int i = 0; i < extraZones.Count; i++) {
                    yield return ZoneLoader.Load(extraZones[i], cfg.MaxZoneLoadWaitSeconds, force, null);
                    // Loading a neighbour can span several frames, and a poked zone with no live
                    // instances is reaped after 4s. Keep the one we already have.
                    ZoneLoader.KeepAlive(zone);
                }
            }

            // The location prefab and its dungeon rooms must be loaded BEFORE the synchronous section --
            // see LocationPreload. Loading has to happen here; RegenerateLocation cannot yield. Last
            // before the regeneration so vanilla's spawn gate, polled open in there, cannot expire in
            // between, and skipped when the location will not be rebuilt on this pass at all. The
            // assets themselves outlive this pass: the preload keeps them for the next chunk with the
            // same location, and drops them itself once they go unused.
            LocationPreload preload = null;
            if (locationCeiling != LocationGate.Scope.None) {
                yield return LocationPreload.Prepare(zone, cfg, TerrainZonesFor(zone, extraZones),
                                                     cfg.MaxZoneLoadWaitSeconds, (p) => { preload = p; });
            }

            // Sampled here rather than at the top of the method: poke-loading a neighbour that was
            // never generated GENERATES it, and with a 3x3 footprint all of that vegetation would land
            // in the sample as growth this reset did not cause. Taking it after every load narrows the
            // window to exactly the regeneration below.
            //
            // The per-prefab breakdown is only collected under the detail flag. It has to be captured
            // up front to be able to diff it later, so this is the one place the flag has to be
            // consulted before anything has gone wrong -- a normal sweep passes null and pays nothing.
            Dictionary<int, int> prefabsBefore = report.Verbose ? new Dictionary<int, int>() : null;
            Dictionary<int, int> interiorPrefabsBefore = report.Verbose ? new Dictionary<int, int>() : null;
            int zdosBefore = ZoneProtectionScan.BlockZdoCount(zone, out int interiorBefore, prefabsBefore, interiorPrefabsBefore);

            bool succeeded = true;
            VegetationPlan plan = null;
            try {
                // What this chunk owes the vegetation replay, settled before anything is touched.
                // Selection reads the configuration and the state file only -- never the live world --
                // so resolving it up here cannot change what it picks, and it is what gates the
                // ignored-piece sweep below. Nothing at all when the chunk gate held vegetation back.
                if (scope != null && scope.Vegetation) { plan = PlanVegetation(zone, cfg, force, report); }

                // BEFORE the rebuild, never after. This sweep exists to clear the chunk's ignored
                // litter out of PlaceVegetation's way; running it after RegenerateLocation meant every
                // piece the location had just re-spawned that happened to sit on an ignore list was
                // deleted again on the spot. A server ignoring wood_floor and woodwall so abandoned
                // decking could not freeze its chunks got every world house rebuilt without walls or
                // floors, once per cycle, for as long as the config stood.
                if (plan != null) { report.IgnoredPiecesCleared += SweepIgnoredPieces(zone, report); }

                // Vanilla's own ordering: locations first so vegetation sees the fresh clear areas.
                // Always called, even with no location work, so the chunk record says what the
                // location's state is -- the gate inside decides whether anything is touched.
                RegenerateLocation(zone, cfg, force, report, scope?.Location, extraZones, preload);
                if (plan != null) { RegenerateVegetation(zone, cfg, plan, report, extraZones); }
            } catch (System.Exception e) {
                succeeded = false;
                Logger.LogLocationResetError($"Reset of zone {zone.x},{zone.y} failed and will be retried: {e}");
            } finally {
                // The preload is not released here: its assets stay cached for the next chunk with the
                // same location, and LocationPreload drops them once they go unused.
                // Release is a no-op for chunks this class did not load, so a neighbour that was
                // already live (a player standing in it) is never torn down.
                if (extraZones != null) {
                    for (int i = 0; i < extraZones.Count; i++) { ZoneLoader.Release(extraZones[i]); }
                }
                ZoneLoader.Release(zone);
            }

            // Balanced accounting. A faithful restore grows the block by exactly what was missing and
            // came back -- see ZoneResetReport.ZdoOwed -- and growth past that, sustained, is how a
            // reset system silently bloats a world save over months. Judging raw growth instead
            // warned on every legitimate regrowth and every rebuild of a raided camp, which buried
            // the real leak (the vegetation replay's second layout) in a warning per chunk.
            //
            // Draining the destroy queue first is what makes the number mean anything. ZDOMan.DestroyZDO
            // only appends to m_destroySendList; a ZDO leaves m_objectsBySector -- the list the count
            // reads -- in ZDOMan.Update -> SendDestroyed -> HandleDestroyedZDO -> RemoveFromSector, on
            // the NEXT frame. Creation is synchronous. Sampling without this counted every cleared
            // object as if it were still there while every spawned one already counted, so growth came
            // out as exactly "objects spawned" on every single reset and no zone could ever pass.
            // Calling it here rather than yielding a frame keeps unrelated world churn out of the
            // measurement; for the Everybody target it dispatches locally and synchronously.
            ZDOMan.instance.SendDestroyed();
            Dictionary<int, int> prefabsAfter = report.Verbose ? new Dictionary<int, int>() : null;
            Dictionary<int, int> interiorPrefabsAfter = report.Verbose ? new Dictionary<int, int>() : null;
            int zdosAfter = ZoneProtectionScan.BlockZdoCount(zone, out int interiorAfter, prefabsAfter, interiorPrefabsAfter);

            // Surface only. A regenerated dungeon comes back with a different room layout and a
            // legitimately different object count, so folding the interior into this reported every
            // chunk containing a dungeon as leaking. The interior is still recorded and shown, just
            // never warned on -- with the interior clear fixed, a DOUBLING interior is a real bug and
            // these numbers are the only place it would surface.
            int growth = zdosAfter - zdosBefore;
            report.ZdoBefore = zdosBefore;
            report.ZdoAfter = zdosAfter;
            report.ZdoInteriorBefore = interiorBefore;
            report.ZdoInteriorAfter = interiorAfter;
            report.ZdoCounted = true;

            // Which prefabs actually grew. This is the question every ZDO-growth investigation starts
            // with, and answering it from the chunk log beats re-deriving it from a save dump.
            if (growth > 0) { ReportGrowthByPrefab(report, "surface", growth, prefabsBefore, prefabsAfter); }
            if (interiorAfter > interiorBefore) {
                ReportGrowthByPrefab(report, "interior", interiorAfter - interiorBefore, interiorPrefabsBefore, interiorPrefabsAfter);
            }

            // An adopted zone is live: creatures spawn, players drop things, and items despawn between
            // the two samples. That noise is not our drift, so ZdoDrift is 0 for one and it neither
            // counts towards the global total nor is reported below.
            int drift = report.ZdoDrift;
            LocationResetManager.ZdoDriftTotal += drift;

            if (succeeded == false) {
                // Clear and respawn are one operation, and a throw between them leaves the location
                // cleared but not rebuilt -- the failure that most needs a prompt second attempt.
                // This used to ask for BackoffZone(60), which cannot give one: a backoff only ever
                // pushes a zone further out and the due gate then waits a full sweep floor on top, so
                // "60 seconds" was really the floor plus a minute -- six hours with the shipped groups.
                RetryOrDefer(zone, cfg, report, "reset failed with an error");
            } else if (drift > cfg.ZdoGrowthTolerance) {
                // Observational only. The reset itself completed, so it stays a success: the caller
                // goes on to stamp the zone and re-record its census, which must reflect the world
                // that now exists. Deferring the zone here (this once backed it off for a day and
                // reported failure) meant a drift report suppressed the very bookkeeping that would
                // have kept the next pass correct.
                Logger.LogLocationResetWarning($"Zone {zone.x},{zone.y} gained {growth} ZDOs during a reset, {drift} more " +
                    $"than the {report.ZdoOwed} it restored (before {zdosBefore}, after {zdosAfter}). " +
                    "Reset kept; check sls-loc-audit if this persists.");
            }

            // An interior-only rebuild promises to leave the surface exactly as it was, so with no
            // vegetation replay in the same pass the surface count must not move in EITHER direction.
            // The growth warning above only looks one way; a loss here means the clear reached
            // something on the surface, which is the one thing this mode exists not to do.
            if (succeeded && report.LocationResult == ZoneResetReport.LocationOutcome.InteriorRebuilt
                    && plan == null && report.ZoneAdopted == false && growth != 0) {
                Logger.LogLocationResetWarning($"Zone {zone.x},{zone.y}: the surface changed by {growth} ZDOs during an " +
                    $"interior-only rebuild of '{report.LocationName}' (before {zdosBefore}, after {zdosAfter}). It should not change at all.");
            }

            // Reported last so this method owns every backoff decision; the caller only stamps the
            // zone as done when we report success, and never overwrites a backoff we just applied.
            onComplete?.Invoke(succeeded);
        }

        // Deferral for a slow-lane attempt that did not complete: a short retry while the budget
        // lasts, then a full cycle. The short retry has to go through TryScheduleRetry, the only way
        // to bring a zone back sooner than the sweep floor -- BackoffZone can only push one out.
        private static void RetryOrDefer(Vector2s zone, LocationResetConfigSnapshot cfg, ZoneResetReport report, string cause) {
            if (LocationResetState.TryScheduleRetry(zone, out int attempt, out float delay)) {
                report.SkipReason = $"{cause}; retry {attempt}/{LocationResetState.MaxTransientRetries} in {delay / 60f:0.#} min";
                return;
            }
            LocationResetState.BackoffZone(zone, ZoneRates.ScaleSeconds(cfg.MinIntervalSeconds, report.RateMultiplier));
            report.SkipReason = $"{cause}; {LocationResetState.MaxTransientRetries} retries spent, deferred to the next cycle";
        }

        // Per-prefab before/after for a chunk that came out heavier than it went in, so the log names
        // what grew instead of just how much. Debug-only: both censuses are null unless
        // EnableDebugLocationResetDetails is on, and this returns immediately without them.
        //
        // Only CHANGED prefabs are listed. A populated chunk carries dozens of prefab types and
        // almost none of them move during a reset; printing the unchanged ones would bury the two or
        // three lines that matter under hundreds that do not. The unchanged count is reported so
        // nothing is silently hidden.
        private const int MaxGrowthBreakdownLines = 30;

        private static void ReportGrowthByPrefab(ZoneResetReport report, string scope, int growth,
                                                 Dictionary<int, int> before, Dictionary<int, int> after) {
            if (before == null || after == null) { return; }

            List<KeyValuePair<int, int>> changed = new List<KeyValuePair<int, int>>();
            int unchanged = 0;
            foreach (KeyValuePair<int, int> kvp in after) {
                before.TryGetValue(kvp.Key, out int was);
                if (kvp.Value == was) { unchanged++; continue; }
                changed.Add(new KeyValuePair<int, int>(kvp.Key, kvp.Value - was));
            }
            // A prefab cleared down to nothing is absent from `after` entirely, so it has to be picked
            // up from the other side or a reset that swapped one prefab for another would look
            // one-sided.
            foreach (KeyValuePair<int, int> kvp in before) {
                if (after.ContainsKey(kvp.Key)) { continue; }
                changed.Add(new KeyValuePair<int, int>(kvp.Key, -kvp.Value));
            }

            // Biggest gain first: the culprit should be the first line under the summary.
            changed.Sort((a, b) => b.Value.CompareTo(a.Value));

            report.Detail($"{scope} ZDO growth +{growth} across the 3x3 block, by prefab " +
                $"({changed.Count} types changed, {unchanged} unchanged):");
            for (int i = 0; i < changed.Count && i < MaxGrowthBreakdownLines; i++) {
                int hash = changed[i].Key;
                before.TryGetValue(hash, out int was);
                after.TryGetValue(hash, out int now);
                report.Detail($"    {ZoneProtectionScan.PrefabNameFor(hash),-34} {was,5} -> {now,-5} ({changed[i].Value:+#;-#;0})");
            }
            if (changed.Count > MaxGrowthBreakdownLines) {
                report.Detail($"    ... and {changed.Count - MaxGrowthBreakdownLines} more changed prefab types");
            }
        }

        // -----------------------------------------------------------------------------------
        // Tier 3 - location reset
        // -----------------------------------------------------------------------------------
        //
        // Vanilla PlaceLocations rolls a location's rotation from the LIVE Random state before it
        // seeds anything, so replaying it gives a different orientation every time -- which is why
        // Upgrade World's resets visibly rotate buildings. We bypass PlaceLocations entirely:
        // capture the existing LocationProxy's transform, clear, then call SpawnLocation directly
        // with that exact position and rotation. The result is a restore rather than a re-roll.
        //
        // SpawnLocation also re-runs DungeonGenerator.Generate internally, and Generate seeds
        // Random.InitState(seed) before laying out rooms, so interiors come back deterministically
        // too. (Radial camps still vary slightly: their wall placement collision-tests against live
        // colliders, which differ between runs.)
        //
        // ceiling is the pre-flight LocationGate verdict (null = nothing may be touched), extraZones
        // the neighbour chunks RegenerateZone actually loaded for terrain, and preload what it loaded
        // for the respawn (null when it loaded nothing).
        private static void RegenerateLocation(Vector2s zone, LocationResetConfigSnapshot cfg, bool force, ZoneResetReport report,
                                               LocationGate.Verdict ceiling, List<Vector2s> extraZones, LocationPreload preload) {
            ZoneSystem zs = ZoneSystem.instance;
            if (zs.m_locationInstances.TryGetValue(zone, out ZoneSystem.LocationInstance instance) == false) { return; }
            // No record for the miss above: most chunks in the world hold no location at all, and
            // saying so on every one of them is noise. A registered instance with no definition is a
            // different matter -- that is abnormal, and used to vanish without a trace.
            if (instance.m_location == null) {
                report.RecordLocation(null, ZoneResetReport.LocationOutcome.NoInstance);
                return;
            }

            int locationHash = instance.m_location.Hash;
            string locationName = instance.m_location.m_prefabName;

            // A targeted reset walks a square of chunks to find its location, so most of the chunks
            // it visits hold something else. Recorded rather than silent so the log shows the search
            // actually looked here.
            if (cfg.TargetPrefabHash != 0 && locationHash != cfg.TargetPrefabHash) {
                report.RecordLocation(locationName, ZoneResetReport.LocationOutcome.NotTargeted);
                return;
            }

            // An explicit request for this location by name overrides the configuration lookup. The
            // caller named it, so "no group covers it" is not an answer -- see TargetOverride.
            if (cfg.TargetPrefabHash == locationHash && cfg.TargetOverride != null) {
                RegenerateLocationWith(zone, cfg, force, report, instance, locationHash, cfg.TargetOverride, ceiling, extraZones, preload);
                return;
            }

            if (LocationResetData.TryGetLocationEntry(locationHash, out LocationResetData.ResolvedResetEntry entry) == false) {
                // Recorded, not Detail'd. This was the one outcome that could hide behind the debug
                // flag, and the line an admin saw instead -- "no configured targets in this chunk" --
                // reads as "there is nothing here", which is the opposite of what it means. A forced
                // reset that does nothing to a named location has to say so.
                report.RecordLocation(locationName, ZoneResetReport.LocationOutcome.NotConfigured);
                return;
            }
            entry = entry.ForDistance(ZoneRates.DistanceFor(zone));
            if (entry.Enabled == false) {
                report.GroupName = entry.GroupName;
                report.RecordLocation(entry.Name, ZoneResetReport.LocationOutcome.Disabled);
                return;
            }
            RegenerateLocationWith(zone, cfg, force, report, instance, locationHash, entry, ceiling, extraZones, preload);
        }

        // The reset itself, once a governing entry has been settled on. Split out so an explicitly
        // targeted request can supply its own resolution (cfg.TargetOverride) and still run through
        // exactly this code -- the clear, the Full-mode respawn, the proxy carry-over and the ZDO
        // bookkeeping below are where every hard-won invariant in this system lives, and a second
        // copy of them for the targeted path would drift.
        private static void RegenerateLocationWith(Vector2s zone, LocationResetConfigSnapshot cfg, bool force,
                                                   ZoneResetReport report, ZoneSystem.LocationInstance instance,
                                                   int locationHash,
                                                   LocationResetData.ResolvedResetEntry entry,
                                                   LocationGate.Verdict ceiling, List<Vector2s> extraZones,
                                                   LocationPreload preload) {
            ZoneSystem zs = ZoneSystem.instance;
            report.GroupName = entry.GroupName;

            // Hard-blocked locations are never resettable, no matter the config, a force command, or
            // an API caller naming one outright.
            if (LocationResetData.HardBlockedLocations.Contains(entry.Name)) {
                report.RecordLocation(entry.Name, ZoneResetReport.LocationOutcome.HardBlocked);
                return;
            }

            ZDO proxy = FindLocationProxy(zone, locationHash);
            if (proxy == null) {
                report.RecordLocation(entry.Name, ZoneResetReport.LocationOutcome.NoProxy);
                return;
            }
            // Ahead of the stamps below, which write the proxy; the gate holds such a location as well.
            if (KeptByMod(proxy, report)) {
                report.LocationHeldReason = LocationGate.KeptByModReason;
                report.RecordLocation(entry.Name, ZoneResetReport.LocationOutcome.Held);
                return;
            }

            if (force == false) {
                // Per-location timer rides on the proxy ZDO so it survives even if the state file is lost.
                long lastReset = proxy.GetLong(DataObjects.SLS_LOC_RESET, 0L);
                long now = LocationResetState.Now;
                if (lastReset > 0 && entry.IsDue(lastReset, now, report.RateMultiplier) == false) {
                    report.RecordLocation(entry.Name, ZoneResetReport.LocationOutcome.NotDue);
                    if (report.Verbose) {
                        float elapsedHours = (now - lastReset) / 3600f;
                        report.Detail($"location '{entry.Name}' not due ({elapsedHours:0.#}h elapsed, " +
                            $"schedule {entry.DescribeSchedule(now, report.RateMultiplier)})");
                    }
                    return;
                }
                if (lastReset == 0) {
                    // First sight of this location: stamp it and let the next cycle do the work, so
                    // installing the mod never resets everything at once.
                    TakeOwnership(proxy);
                    proxy.Set(DataObjects.SLS_LOC_RESET, LocationResetState.Now);
                    report.RecordLocation(entry.Name, ZoneResetReport.LocationOutcome.FirstSightStamped);
                    return;
                }
            }

            Vector3 position = proxy.GetPosition();
            Quaternion rotation = LocationRotation(proxy);
            float exteriorRadius = instance.m_location.m_exteriorRadius;
            float terrainRadius = TerrainRadiusFor(entry, exteriorRadius);

            // The gate, asked again now that the zone is loaded and right before the synchronous
            // part: loading and the prefab wait can take seconds, and a player can walk into the
            // dungeon in that time. Capped by the pre-flight answer, which is what the zone was loaded
            // for -- a Full reset needs neighbour chunks for its terrain that a narrower pre-flight
            // never brought up.
            LocationGate.Verdict verdict = LocationGate.EvaluateFor(zone, instance.m_location, proxy, entry, cfg, force);
            LocationGate.Scope scope = verdict.Scope;
            string heldReason = verdict.Reason;
            bool heldTransient = verdict.Transient;
            LocationGate.Scope cap = ceiling != null ? ceiling.Scope : LocationGate.Scope.None;
            if (cap < scope) {
                scope = cap;
                heldReason = ceiling?.Reason ?? "held back when this pass began";
                heldTransient = ceiling?.Transient ?? false;
            }
            if (scope == LocationGate.Scope.None) {
                report.LocationHeldReason = heldReason ?? "held back for this pass";
                report.LocationHeldTransient = heldTransient;
                report.RecordLocation(entry.Name, ZoneResetReport.LocationOutcome.Held);
                return;
            }
            bool interiorOnly = scope == LocationGate.Scope.Interior;
            if (interiorOnly == false) { report.TerrainRadius = terrainRadius; }

            // Boss altars and similar: undo the crater players dug, leave the location itself alone.
            if (entry.Mode == LocationResetMode.TerrainOnly) {
                int undone = ResetTerrainLive(zone, extraZones, position, terrainRadius, report);
                TakeOwnership(proxy);
                proxy.Set(DataObjects.SLS_LOC_RESET, LocationResetState.Now);
                report.RecordLocation(entry.Name, ZoneResetReport.LocationOutcome.TerrainOnly);
                report.LocationCleared = undone;
                return;
            }

            bool hasInterior = verdict.HasInterior;

            // A location whose interior we are told to leave alone cannot be rebuilt at all. Vanilla's
            // SpawnLocation always re-runs DungeonGenerator.Generate, so skipping only the clear would
            // stack a fresh interior on the old one every cycle -- which is what this flag used to do.
            // Leave the location alone, and stamp it so the sweep does not reconsider it every pass.
            //
            // Terrain is still honoured per config, unlike the TerrainOnly branch above which resets
            // it unconditionally: the admin asked to leave the dungeon alone, not to reshape ground.
            //
            // A surface-only rebuild could now be done the way an interior-only one is -- rebuild the
            // whole location and drop the fresh half that is not wanted -- but this flag has always
            // meant "leave the location alone", and admins who set it expect exactly that.
            if (entry.ResetInterior == false && hasInterior) {
                if (entry.ResetTerrain) { report.TerrainModificationsUndone += ResetTerrainLive(zone, extraZones, position, terrainRadius, report); }
                TakeOwnership(proxy);
                proxy.Set(DataObjects.SLS_LOC_RESET, LocationResetState.Now);
                report.RecordLocation(entry.Name, ZoneResetReport.LocationOutcome.InteriorPreserved);
                return;
            }

            // Everything the respawn needs has to be in memory already, or the clear goes ahead and
            // the respawn then stalls the server loading rooms, or places a dungeon without the ones
            // that would not load. Checked only now, so a location this pass was never going to
            // rebuild -- held, terrain-only, interior preserved -- reports what it really was. Left
            // un-stamped. Loads still in flight are a transient hold, and the sweep retries the chunk
            // in minutes; a load that failed is a fault, and the next cycle tries again.
            if (preload == null || preload.Ready == false) {
                if (preload != null) { preload.LogProblems(zone, entry.Name); }
                report.LocationHeldReason = preload?.Problem ?? "its prefab was not loaded for this pass";
                report.LocationHeldTransient = preload != null && preload.Transient;
                report.RecordLocation(entry.Name, ZoneResetReport.LocationOutcome.AssetsNotLoaded);
                return;
            }

            ZDOID oldProxyId = proxy.m_uid;
            // A zone hosts at most one location and never moves, so its coordinates are this
            // location's identity -- the same key the spawn stamps onto everything it creates.
            long ownerKey = LocationOwnership.KeyFor(zone);
            // What the location still has standing, so the drift accounting can tell a rebuild putting
            // back what players destroyed from one stacking a second copy. Surface only, like the
            // count it is judged against; an interior-only rebuild leaves the surface as it was and
            // is owed nothing there.
            int ownedBefore = interiorOnly ? 0 : ZoneProtectionScan.OwnedSurfaceCount(zone, ownerKey);
            // Interior-only: the sky column is cleared and the surface is not touched at all -- no
            // clear, no terrain reset -- so it is left exactly as it was.
            int cleared = ClearLocation(zone, position, rotation, exteriorRadius, instance.m_location, entry, ownerKey, report,
                                        clearSurface: interiorOnly == false, clearSky: entry.ResetInterior);
            // A negative count means the clear refused and destroyed nothing (see ClearLocation).
            // Abandon before the terrain reset and the respawn, and leave the proxy un-stamped so the
            // next pass retries -- clearing and rebuilding are one operation, never two.
            if (cleared < 0) { return; }
            if (entry.ResetTerrain && interiorOnly == false) {
                report.TerrainModificationsUndone += ResetTerrainLive(zone, extraZones, position, terrainRadius, report);
            }

            int seed = WorldGenerator.instance.GetSeed() + (zone.x * 4271) + (zone.y * 9187);

            // SpawnMode.Full, NOT Ghost. Ghost mode instantiates only the location's ZNetView-bearing
            // children, so a prefab whose terrain shaping lives on non-networked TerrainModifier
            // children -- a tarpit's depression, for one -- never carves its hole. SpawnLocation then
            // unconditionally runs SnapToGround.SnappAll(), which snaps children to the UN-shaped
            // ground and writes that height straight into their persistent ZDOs. The pit reappears
            // later when a client spawns the real prefab, and its contents are left hanging in the air.
            //
            // Full mode is what world generation itself uses: it creates the child ZDOs, then a
            // LocationProxy with spawnNow=true, whose inner Client-mode spawn brings the whole prefab
            // up so the terrain modifiers poke the heightmap BEFORE that inner call's own SnappAll
            // flushes and snaps. Faithful restore rather than a workaround.
            //
            // The trade is that these are real objects, not ghosts, so we own their teardown.
            HashSet<ZDO> before = SnapshotInstances();
            List<ZDO> fresh = new List<ZDO>();
            SpawnErrorCapture spawnErrors = new SpawnErrorCapture();
            Application.logMessageReceived += spawnErrors.OnLog;
            try {
                instance.m_location.m_prefab.Load();
                zs.SpawnLocation(instance.m_location, seed, position, rotation, ZoneSystem.SpawnMode.Full, null);
            } finally {
                Application.logMessageReceived -= spawnErrors.OnLog;
                // Nothing here should be ghost-initing, but the flag is a global static and a throw
                // inside vanilla would otherwise turn every subsequent spawn in the game into a ghost.
                ZNetView.FinishGhostInit();
                report.LocationSpawned = DestroyNewInstances(before, fresh);
                instance.m_location.m_prefab.Release();
            }
            report.SpawnErrors = spawnErrors.Count;
            report.FirstSpawnError = spawnErrors.First;
            if (spawnErrors.Count > 0) {
                Logger.LogLocationResetWarning($"Zone {zone.x},{zone.y}: {spawnErrors.Count} error(s) were logged while " +
                    $"'{entry.Name}' respawned, first: {spawnErrors.First}. The rebuild went ahead; an error raised " +
                    "while a location spawns usually points at a fault in the mod that adds it.");
            }

            // Interior-only: SpawnLocation has no way to build half a location, so it built all of it.
            // Every fresh object on the surface -- the new LocationProxy among them -- is a second copy
            // of a surface that was left standing, and goes straight back out. What remains in fresh
            // is the interior alone, which is also all RejectSparedDuplicates should judge.
            if (interiorOnly) { report.SurfaceDiscarded = DiscardSurfaceCopies(fresh); }
            if (WorldProtection.AnyAreas) { DiscardProtectedCopies(fresh, report); }

            report.SparedDuplicatesRemoved = RejectSparedDuplicates(zone, fresh, ownerKey, report);

            if (interiorOnly) {
                // The surface was left standing, so its proxy stays the location's identity and
                // timestamp carrier. The copy SpawnLocation made went out with the rest above.
                TakeOwnership(proxy);
                proxy.Set(DataObjects.SLS_LOC_RESET, LocationResetState.Now);
                report.DoorsSealed = SealKeyedDoors(zone, position, exteriorRadius, skyOnly: true, report);
                report.LocationHeldReason = heldReason;
                report.RecordLocation(entry.Name, ZoneResetReport.LocationOutcome.InteriorRebuilt);
                report.LocationCleared = cleared;
                return;
            }

            // SpawnLocation always creates its own LocationProxy, and ClearLocation deliberately
            // preserves the existing one (IsStructural), so without this every reset would leave two
            // proxies behind -- each of which client-spawns a full copy of the location. Carry the
            // timestamp onto the new one and retire the old, and only now that the spawn has
            // succeeded: failing with the old proxy still in place leaves the location identifiable
            // and retryable rather than invisible.
            ZDO newProxy = FindLocationProxy(zone, locationHash, oldProxyId);
            if (newProxy != null) {
                TakeOwnership(newProxy);
                newProxy.Set(DataObjects.SLS_LOC_RESET, LocationResetState.Now);
                // The proxy is created inside the bracketed spawn, so it should already carry the
                // stamp. If it does not, the ownership context and this reset disagree about which
                // zone the location is in -- and the consequence is silent: every future reset would
                // find nothing stamped and quietly fall back to the radius rule. Say so, then repair
                // it, so the failure shows up in the log rather than as tree loss creeping back.
                if (LocationOwnership.IsOwnedBy(newProxy, ownerKey) == false) {
                    Logger.LogLocationResetWarning($"Zone {zone.x},{zone.y}: '{entry.Name}' respawned without " +
                        "an ownership stamp; tagging it directly.");
                    LocationOwnership.Tag(newProxy, ownerKey);
                }
                DestroyZdo(proxy);
            } else {
                // No replacement appeared; keep the original as the timestamp carrier.
                Logger.LogLocationResetWarning($"Zone {zone.x},{zone.y}: '{entry.Name}' respawned without a new " +
                    $"LocationProxy; keeping the existing one.");
                TakeOwnership(proxy);
                proxy.Set(DataObjects.SLS_LOC_RESET, LocationResetState.Now);
            }

            report.DoorsSealed = SealKeyedDoors(zone, position, exteriorRadius, skyOnly: false, report);
            report.RecordLocation(entry.Name, ZoneResetReport.LocationOutcome.Rebuilt);
            report.LocationCleared = cleared;
            // The fresh copy is the pristine location, RandomSpawn rolls and all, so whatever it has
            // beyond what stood before is what was missing. Content from before the ownership stamp
            // existed carries none, so a location's first rebuild after that counts its whole copy as
            // owed and cannot be judged; every rebuild after it can.
            report.LocationOwed = Mathf.Max(0, ZoneProtectionScan.SurfaceCountInBlock(zone, fresh) - ownedBefore);
        }

        // Start the clock on a location the sweep has never stamped, from the fast lane. Stamping it is
        // the whole of what the first pass does -- installing the mod must never reset every location
        // at once -- and it used to cost a full zone load to get to the one ZDO write. Returns whether
        // it stamped.
        //
        // The same refusals as RegenerateLocationWith's, so it never stamps a location that pass would
        // pass over; that path keeps its own first-sight branch for anything that reaches it unstamped.
        internal static bool StampFirstSightLocation(Vector2s zone, LocationResetConfigSnapshot cfg, ZoneResetReport report) {
            if (GoverningLocation(zone, cfg, out ZoneSystem.LocationInstance instance,
                                  out LocationResetData.ResolvedResetEntry entry) == false) { return false; }
            if (LocationResetData.HardBlockedLocations.Contains(entry.Name)) { return false; }
            ZDO proxy = FindLocationProxy(zone, instance.m_location.Hash);
            if (proxy == null || proxy.GetLong(DataObjects.SLS_LOC_RESET, 0L) > 0L) { return false; }
            if (KeptByMod(proxy, report)) { return false; }

            TakeOwnership(proxy);
            proxy.Set(DataObjects.SLS_LOC_RESET, LocationResetState.Now);
            report.GroupName = entry.GroupName;
            report.RecordLocation(entry.Name, ZoneResetReport.LocationOutcome.FirstSightStamped);
            return true;
        }

        // Errors Unity logs while a respawn runs. Unity catches an exception thrown from a component's
        // Awake inside Instantiate and only logs it, so a broken prefab -- a Location flagged as having
        // an interior with no interior prefab, for one -- never reaches the try/catch in RegenerateZone,
        // and its rebuild used to be reported as clean. Main-thread log callbacks run synchronously
        // inside the logging call, so subscribing around the spawn sees exactly what it raised.
        private sealed class SpawnErrorCapture {
            private const int MaxMessageLength = 200;

            internal int Count;
            // First line of the first one, for the chunk record.
            internal string First;

            internal void OnLog(string condition, string stackTrace, LogType type) {
                if (type != LogType.Exception && type != LogType.Error && type != LogType.Assert) { return; }
                Count++;
                if (First != null) { return; }
                string line = condition ?? "";
                int newline = line.IndexOfAny(new char[] { '\r', '\n' });
                if (newline >= 0) { line = line.Substring(0, newline); }
                First = line.Length > MaxMessageLength ? line.Substring(0, MaxMessageLength) + "..." : line;
            }
        }

        // ZDOs that currently have a live GameObject. Used to bracket a Full-mode spawn so exactly the
        // objects it created can be torn down again -- a location's children routinely land in
        // neighbouring sectors that ZoneLoader.Release never visits, and blanket-releasing those would
        // risk destroying live instances around a player in an adopted chunk.
        private static HashSet<ZDO> SnapshotInstances() {
            HashSet<ZDO> snapshot = new HashSet<ZDO>();
            if (ZNetScene.instance == null) { return snapshot; }
            foreach (KeyValuePair<ZDO, ZNetView> kvp in ZNetScene.instance.m_instances) {
                snapshot.Add(kvp.Key);
            }
            return snapshot;
        }

        // Destroy the GameObjects created since the snapshot, keeping their ZDOs. Returns the count,
        // which is what the location actually respawned.
        //
        // fresh collects those surviving ZDOs. It is exactly the set the spawn produced, which is what
        // RejectSparedDuplicates needs and what nothing else can reconstruct afterwards -- a location's
        // children are indistinguishable from anything else in the sector index once the frame ends.
        private static int DestroyNewInstances(HashSet<ZDO> before, List<ZDO> fresh) {
            if (ZNetScene.instance == null) { return 0; }

            List<ZNetView> views = new List<ZNetView>();
            foreach (KeyValuePair<ZDO, ZNetView> kvp in ZNetScene.instance.m_instances) {
                if (before.Contains(kvp.Key)) { continue; }
                if (kvp.Value != null) { views.Add(kvp.Value); }
            }

            for (int i = 0; i < views.Count; i++) {
                ZNetView view = views[i];
                ZDO zdo = view.GetZDO();
                // Vanilla's unload sequence: detach so the ZDO (and the position SnappAll just wrote
                // into it) survives, then destroy the GameObject. The LocationProxy parents its
                // client-spawned prefab tree, so that whole tree goes with it.
                view.ResetZDO();
                Object.Destroy(view.gameObject);
                if (zdo != null) {
                    ZNetScene.instance.m_instances.Remove(zdo);
                    fresh.Add(zdo);
                }
            }
            return views.Count;
        }

        // A survivor the new rules spared can be one the rebuild puts straight back: a world tree
        // standing where the location's own tree child goes, or a stray the ownership stamp did not
        // cover. Left alone, that pair accumulates one copy per reset cycle, forever -- the same
        // failure mode RejectDuplicateGhosts exists to prevent for the vegetation replay.
        //
        // The FRESH copy wins here and the survivor is destroyed, which is the opposite of the
        // vegetation replay's rule. Deliberate: a location reset exists to restore pristine content,
        // so the pristine copy is the one to keep, while a vegetation replay is re-placing nodes that
        // never went away and must leave the originals standing. A survivor another mod keeps is the
        // exception: it stays, and the fresh copy goes. That includes one carrying our stamp, which the
        // clear left for that mod rather than failed to take.
        //
        // Same 0.25m XZ epsilon and the same consume-the-match rule as TryConsumeSurvivingNodeAt, for
        // the same reasons: SnapToGround rewrites y after placement while X and Z are exact, and
        // without consuming, one survivor could absorb two fresh copies and leave a real duplicate.
        private static int RejectSparedDuplicates(Vector2s zone, List<ZDO> fresh, long ownerKey, ZoneResetReport report) {
            if (ZDOMan.instance == null || fresh.Count == 0) { return 0; }

            HashSet<ZDO> spawned = new HashSet<ZDO>(fresh);
            Dictionary<int, List<ZDO>> survivors = new Dictionary<int, List<ZDO>>();

            for (int dx = -1; dx <= 1; dx++) {
                for (int dy = -1; dy <= 1; dy++) {
                    zdoBuffer.Clear();
                    ZoneObjects.FindObjects(new Vector2s(zone.x + dx, zone.y + dy), zdoBuffer);

                    for (int i = 0; i < zdoBuffer.Count; i++) {
                        ZDO zdo = zdoBuffer[i];
                        if (zdo == null || zdo.IsValid() == false) { continue; }
                        if (spawned.Contains(zdo)) { continue; }
                        if (IsStructural(zdo) || IsPlayer(zdo) || IsTamed(zdo)) { continue; }
                        // A player's own copy is never a duplicate to collapse, whatever it sits on.
                        if (zdo.GetLong(ZDOVars.s_creator, 0L) != 0L) { continue; }
                        // Anything still carrying our stamp is a clear that failed, not a duplicate.
                        // Destroying it here would hide that; leave it for the ZDO drift accounting.
                        if (LocationOwnership.IsOwnedBy(zdo, ownerKey) && report.HasKept(zdo) == false) { continue; }

                        if (survivors.TryGetValue(zdo.m_prefab, out List<ZDO> list) == false) {
                            list = new List<ZDO>();
                            survivors[zdo.m_prefab] = list;
                        }
                        list.Add(zdo);
                    }
                }
            }
            zdoBuffer.Clear();
            if (survivors.Count == 0) { return 0; }

            int removed = 0;
            float sqrEpsilon = DuplicateNodeEpsilon * DuplicateNodeEpsilon;
            for (int i = 0; i < fresh.Count; i++) {
                ZDO copy = fresh[i];
                if (copy == null || copy.IsValid() == false) { continue; }
                if (survivors.TryGetValue(copy.m_prefab, out List<ZDO> nodes) == false) { continue; }

                Vector3 position = copy.GetPosition();
                bool copyInSky = position.y > ZoneProtectionScan.SkyThreshold;
                int best = -1;
                float bestSqr = sqrEpsilon;
                for (int n = 0; n < nodes.Count; n++) {
                    Vector3 other = nodes[n].GetPosition();
                    // XZ alone cannot tell a dungeon room's object from a surface one 5000m below it.
                    // Matching across the two would destroy a survivor on the side this rebuild never
                    // touched -- the surface, on an interior-only rebuild.
                    if ((other.y > ZoneProtectionScan.SkyThreshold) != copyInSky) { continue; }
                    float ox = other.x - position.x;
                    float oz = other.z - position.z;
                    float sqr = (ox * ox) + (oz * oz);
                    if (sqr <= bestSqr) { bestSqr = sqr; best = n; }
                }
                if (best < 0) { continue; }

                ZDO survivor = nodes[best];
                // Order is irrelevant, so swap-remove rather than shuffling the tail down.
                nodes[best] = nodes[nodes.Count - 1];
                nodes.RemoveAt(nodes.Count - 1);
                if (KeptByMod(survivor, report)) {
                    DestroyZdo(copy);
                    // Out of the drift accounting's count of what the rebuild placed.
                    fresh[i] = null;
                } else {
                    DestroyZdo(survivor);
                }
                removed++;
            }
            return removed;
        }

        // The entry that will actually govern this chunk's location on this pass, or false when
        // nothing will touch it.
        //
        // Every pre-flight step -- waiting for the prefab, loading terrain neighbours -- has to reach
        // the same verdict RegenerateLocation will, including the targeting filter and the ad-hoc
        // override an explicitly named request supplies. Resolving it independently in each of them
        // is how a targeted reset ends up skipping the prefab wait it needed, or poke-loading
        // neighbours for a location it is about to pass over.
        internal static bool GoverningLocation(Vector2s zone, LocationResetConfigSnapshot cfg,
                                              out ZoneSystem.LocationInstance instance,
                                              out LocationResetData.ResolvedResetEntry entry) {
            instance = default(ZoneSystem.LocationInstance);
            entry = null;
            if (ZoneSystem.instance == null) { return false; }
            if (ZoneSystem.instance.m_locationInstances.TryGetValue(zone, out instance) == false) { return false; }
            if (instance.m_location == null) { return false; }

            int hash = instance.m_location.Hash;
            if (cfg.TargetPrefabHash != 0 && hash != cfg.TargetPrefabHash) { return false; }
            if (cfg.TargetPrefabHash == hash && cfg.TargetOverride != null) {
                entry = cfg.TargetOverride;
                return true;
            }

            if (LocationResetData.TryGetLocationEntry(hash, out entry) == false) { return false; }
            entry = entry.ForDistance(ZoneRates.DistanceFor(zone));
            if (entry.Enabled == false) { entry = null; return false; }
            return true;
        }

        // Every terrain reset has to run against LIVE TerrainComp/TerrainModifier components, which do
        // not exist in a chunk we merely poke-loaded (see ZoneLoader.CreateTerrainObjects). This is the
        // only sanctioned way to call TerrainResetter from the sweep. Synchronous by design: yielding
        // between create and destroy would let ZNetScene's 30Hz reaper tear the objects out from under
        // us mid-reset.
        private static int ResetTerrainLive(Vector2s zone, List<Vector2s> extraZones, Vector3 position, float radius, ZoneResetReport report) {
            List<Vector2s> zones = TerrainZonesFor(zone, extraZones);
            for (int i = 0; i < zones.Count; i++) { ZoneLoader.KeepAlive(zones[i]); }

            List<ZNetView> terrainObjects = ZoneLoader.CreateTerrainObjects(zones);
            try {
                return TerrainResetter.Reset(position, radius, report);
            } finally {
                ZoneLoader.DestroyTerrainObjects(terrainObjects);
            }
        }

        // The chunk itself plus the neighbours RegenerateZone loaded for an extra terrain radius.
        // Taken from that list rather than recomputed from the config, because the config can name
        // neighbours this pass never loaded -- RegenerateZone only brings them up for a full location
        // reset -- and raising terrain objects on an unloaded chunk leaves a terrain compiler with no
        // heightmap.
        private static List<Vector2s> TerrainZonesFor(Vector2s zone, List<Vector2s> extraZones) {
            List<Vector2s> zones = new List<Vector2s>() { zone };
            if (extraZones != null) { zones.AddRange(extraZones); }
            return zones;
        }

        // Base radius plus the configured extra, clamped.
        //
        // The clamp is not arbitrary: a location sits within 32m of the chunk centre and the
        // protection scan checked out to Defaults.ProtectionRadius, so ProtectionRadius - 32m is the
        // furthest extra reach it provably covered. Past it we would be flattening ground nobody
        // looked at. Both move together by construction -- see LocationResetData.MaxExtraTerrainRadius
        // -- so tightening ProtectionRadius to recover reset coverage cannot silently outrun it.
        internal static float TerrainRadiusFor(LocationResetData.ResolvedResetEntry entry, float exteriorRadius) {
            float baseRadius = entry.TerrainRadius > 0f ? entry.TerrainRadius : exteriorRadius;
            float extra = Mathf.Clamp(entry.ExtraTerrainRadius, 0f, LocationResetData.MaxExtraTerrainRadius);
            return baseRadius + extra;
        }

        // Chunks a location's terrain reset reaches into beyond its own, so RegenerateZone can
        // poke-load them first. TerrainResetter only touches heightmaps that are actually loaded
        // (Heightmap.FindHeightmap and TerrainComp.FindTerrainCompiler both need live components), so
        // without this an extra radius that crosses a chunk boundary silently does nothing on the far
        // side. Empty in the common case, since ExtraTerrainRadius defaults to 0.
        internal static List<Vector2s> ExtraTerrainZones(Vector2s zone, LocationResetConfigSnapshot cfg) {
            List<Vector2s> extra = null;
            if (GoverningLocation(zone, cfg, out ZoneSystem.LocationInstance instance,
                                  out LocationResetData.ResolvedResetEntry entry) == false) { return null; }
            // TerrainOnly always resets terrain; every other mode only does so when asked.
            if (entry.Mode != LocationResetMode.TerrainOnly && entry.ResetTerrain == false) { return null; }
            if (entry.ExtraTerrainRadius <= 0f) { return null; }

            float radius = TerrainRadiusFor(entry, instance.m_location.m_exteriorRadius);
            Vector3 position = instance.m_position;
            Vector2s min = ZoneSystem.GetZone(new Vector3(position.x - radius, 0f, position.z - radius));
            Vector2s max = ZoneSystem.GetZone(new Vector3(position.x + radius, 0f, position.z + radius));

            for (int x = min.x; x <= max.x; x++) {
                for (int y = min.y; y <= max.y; y++) {
                    if (x == zone.x && y == zone.y) { continue; }
                    if (extra == null) { extra = new List<Vector2s>(); }
                    extra.Add(new Vector2s(x, y));
                }
            }
            return extra;
        }

        internal static ZDO FindLocationProxy(Vector2s zone, int locationHash) {
            return FindLocationProxy(zone, locationHash, ZDOID.None);
        }

        // exclude lets the caller skip a known proxy, which is how the freshly-spawned one is picked
        // out from the one being retired.
        internal static ZDO FindLocationProxy(Vector2s zone, int locationHash, ZDOID exclude) {
            zdoBuffer.Clear();
            ZoneObjects.FindObjects(zone, zdoBuffer);
            ZDO found = null;
            for (int i = 0; i < zdoBuffer.Count; i++) {
                ZDO zdo = zdoBuffer[i];
                if (zdo == null || zdo.IsValid() == false) { continue; }
                if (zdo.m_prefab != ZoneProtectionScan.LocationProxyHash) { continue; }
                if (zdo.GetInt(ZDOVars.s_location, 0) != locationHash) { continue; }
                if (exclude != ZDOID.None && zdo.m_uid == exclude) { continue; }
                found = zdo;
                break;
            }
            zdoBuffer.Clear();
            return found;
        }

        // Destroy the location's contents so SpawnLocation can lay them down fresh.
        //
        // The exterior scan covers the zone AND its 8 neighbours, because a location's radius
        // routinely crosses a zone boundary -- Upgrade World's single-sector scan is a documented
        // source of leftover objects on the far side of the line.
        //
        // The interior of a sky dungeon shares its entrance's sector (ZoneSystem.GetZone is xz-only
        // and vanilla parks the interior directly overhead). It is cleared too, since SpawnLocation
        // regenerates it via DungeonGenerator.Generate -- and vanilla's own DungeonGenerator.Clear
        // only destroys the generator's children, while the interior's contents are instantiated
        // unparented, so this clear is the ONLY thing that removes the previous interior.
        //
        // clearSurface and clearSky say which side of the sky threshold this clear may touch. An
        // interior-only rebuild passes clearSurface false, and then nothing on the surface is
        // destroyed by any route below -- see the final guard.
        private static int ClearLocation(Vector2s zone, Vector3 center, Quaternion rotation,
                                         float exteriorRadius, ZoneSystem.ZoneLocation location,
                                         LocationResetData.ResolvedResetEntry entry, long ownerKey,
                                         ZoneResetReport report, bool clearSurface, bool clearSky) {
            // ShouldPreserve classifies against these, and it must not depend on the zone scan two
            // modules away having run first. Idempotent; early-outs on a bool once built.
            ZoneProtectionScan.BuildPrefabSets();

            // The vegetation guard below is only as good as the catalogue behind it, and an empty one
            // classifies every tree as "not vegetation" -- which is the blanket delete this guard
            // exists to end. Refuse the clear outright rather than proceed on a catalogue that cannot
            // answer. Returns before anything is destroyed, so the caller can abandon the whole
            // regeneration; a half-cleared location is the one outcome this system must never produce.
            if (LocationResetData.WorldCatalogReady == false) {
                report.RecordLocation(entry.Name, ZoneResetReport.LocationOutcome.CatalogNotReady);
                return -1;
            }

            List<ZDO> doomed = new List<ZDO>();
            for (int dx = -1; dx <= 1; dx++) {
                for (int dy = -1; dy <= 1; dy++) {
                    CollectClearable(new Vector2s(zone.x + dx, zone.y + dy), zone, center, exteriorRadius,
                        clearSurface, clearSky, entry, ownerKey, report, doomed);
                }
            }

            // Before CollectSpawnedCreatures, so a spawner picked up here has its creature taken with
            // it by that pass rather than being orphaned.
            report.SpawnersRemoved = CollectStraySpawners(center, rotation, location, doomed, clearSurface, clearSky, report);

            CollectSpawnedCreatures(zone, doomed, report);

            // The final guard for an interior-only clear. Every route above already respects the
            // side, but the spawner links reach creatures anywhere in the world, and "nothing on the
            // surface is touched" is the whole promise of this mode -- so it is enforced once more on
            // the finished list rather than trusted to each route.
            if (clearSurface == false) {
                doomed.RemoveAll(z => OriginOf(z).y <= ZoneProtectionScan.SkyThreshold
                                   && z.GetPosition().y <= ZoneProtectionScan.SkyThreshold);
            }

            for (int i = 0; i < doomed.Count; i++) { DestroyZdo(doomed[i]); }
            return doomed.Count;
        }

        // Force every world-generated keyed entrance in the location's footprint back to sealed.
        //
        // A Door with an m_keyItem is the one piece of location state a rebuild can silently carry
        // forward. Door.CanInteract refuses every interaction once m_keyItem is set and state != 0,
        // so an opened Sunken Crypt gate or Queen's citadel door can never be closed again by any
        // in-game means -- only a fresh ZDO, or this write, re-seals it.
        //
        // Runs AFTER the respawn rather than in place of the clear, and is idempotent: a faithful
        // clear+respawn already leaves a fresh door carrying no "state" key at all, so a healthy
        // rebuild reports 0 here and any non-zero count is a stale door that outlived the clear.
        //
        // Same footprint rule as CollectClearable on purpose -- a door outside it belongs to
        // something this reset is not responsible for. The creator gate matches RefreshContainerLoot:
        // vanilla has no player-buildable keyed door, but a mod may, and a player's own lock is never
        // ours to change.
        //
        // skyOnly for an interior-only rebuild: the Sunken Crypt gate stands on the surface, which that
        // mode leaves exactly as it was, open gate included.
        private static int SealKeyedDoors(Vector2s zone, Vector3 center, float exteriorRadius, bool skyOnly, ZoneResetReport report) {
            if (ZDOMan.instance == null || ZoneProtectionScan.KeyedDoorHashes.Count == 0) { return 0; }

            int resealed = 0;
            for (int dx = -1; dx <= 1; dx++) {
                for (int dy = -1; dy <= 1; dy++) {
                    zdoBuffer.Clear();
                    ZoneObjects.FindObjects(new Vector2s(zone.x + dx, zone.y + dy), zdoBuffer);

                    for (int i = 0; i < zdoBuffer.Count; i++) {
                        ZDO zdo = zdoBuffer[i];
                        if (zdo == null || zdo.IsValid() == false) { continue; }
                        if (ZoneProtectionScan.KeyedDoorHashes.Contains(zdo.m_prefab) == false) { continue; }
                        if (zdo.GetLong(ZDOVars.s_creator, 0L) != 0L) { continue; }

                        Vector3 origin = OriginOf(zdo);
                        if (origin.y > ZoneProtectionScan.SkyThreshold) {
                            if (ZoneSystem.GetZone(origin) != zone) { continue; }
                        } else if (skyOnly || Utils.DistanceXZ(origin, center) > exteriorRadius) {
                            continue;
                        }

                        if (zdo.GetInt(ZDOVars.s_state, 0) == 0) { continue; }
                        if (KeptByMod(zdo, report)) { continue; }
                        TakeOwnership(zdo);
                        zdo.Set(ZDOVars.s_state, 0);
                        resealed++;
                    }
                }
            }

            zdoBuffer.Clear();
            return resealed;
        }

        // The rotation the location was placed at, for the clear, the stray-spawner match and the rebuild.
        //
        // Vanilla places every location at a yaw on a 22.5-degree step (ZoneSystem.PlaceLocations rolls
        // 0-15 steps, or rounds the slope direction to one). ZDO.Save writes rotation through
        // ZPackage.WriteSmallRotation, which before 1.0.30 truncated to half a degree, so a 225-degree
        // location saved by an older game reads 224.5, and keeps reading it: 1.0.30 rounds, but 224.5 is
        // already on the half-degree grid. Used as read, the rebuild turned the whole location by that
        // half degree, and a child 30 m out moved 0.26 m -- past the 0.25 m that CollectStraySpawners
        // matches spawners on, so stray spawners survived. Snapped back to the step only when it is that
        // close to one, so a location a mod placed at some other angle keeps it.
        private const float LocationYawStep = 22.5f;

        private static Quaternion LocationRotation(ZDO proxy) {
            Vector3 angles = proxy.GetRotation().eulerAngles;
            float stepped = Mathf.Round(angles.y / LocationYawStep) * LocationYawStep;
            if (Mathf.Abs(Mathf.DeltaAngle(angles.y, stepped)) < 1f) { angles.y = stepped % 360f; }
            return Quaternion.Euler(angles);
        }

        // Spawners the radius sweep above could not reach.
        //
        // A location's children are placed at locationPos + locationRot * childOffset, so we know
        // exactly where each one went and can match the ZDO sitting at that spot. That precision is
        // the point: an earlier version instead widened the clear to the prefab's furthest child,
        // which is outlier-driven -- one distant child inflated the disc and the reset destroyed
        // everything else standing near the entrance along with it.
        //
        // Only spawners, because only they compound. A leftover spawner beside a fresh one doubles
        // the spawn rate, and a one-shot CreatureSpawner keeps its "already fired" state on its own
        // ZDO, so the replacement fires again while the original's creature is still standing.
        private static int CollectStraySpawners(Vector3 center, Quaternion rotation,
                                                ZoneSystem.ZoneLocation location, List<ZDO> doomed,
                                                bool clearSurface, bool clearSky, ZoneResetReport report) {
            List<SpawnerChild> children = SpawnerChildrenFor(location);
            if (children == null || children.Count == 0) { return 0; }

            int found = 0;
            for (int i = 0; i < children.Count; i++) {
                Vector3 expected = center + (rotation * children[i].LocalOffset);
                ZDO hit = FindZdoAt(expected, children[i].PrefabHash);
                if (hit == null || doomed.Contains(hit)) { continue; }
                // FindZdoAt matches XZ only, so the side is checked on what it found.
                bool inSky = hit.GetPosition().y > ZoneProtectionScan.SkyThreshold;
                if (inSky ? clearSky == false : clearSurface == false) { continue; }
                if (KeptByMod(hit, report)) { continue; }
                doomed.Add(hit);
                found++;
            }
            return found;
        }

        // The ZDO of a given prefab standing at a given spot, or null.
        //
        // XZ only: SnapToGround and StaticPhysics both rewrite a spawned object's Y into its ZDO
        // after placement, while X and Z are exactly what SpawnLocation computed. One sector is
        // enough -- the expected position determines which sector it must be in.
        private static ZDO FindZdoAt(Vector3 expected, int prefabHash) {
            if (ZDOMan.instance == null) { return null; }

            zdoBuffer.Clear();
            ZoneObjects.FindObjects(ZoneSystem.GetZone(expected), zdoBuffer);

            ZDO best = null;
            float bestSqr = DuplicateNodeEpsilon * DuplicateNodeEpsilon;
            for (int i = 0; i < zdoBuffer.Count; i++) {
                ZDO zdo = zdoBuffer[i];
                if (zdo == null || zdo.IsValid() == false) { continue; }
                if (zdo.m_prefab != prefabHash) { continue; }
                Vector3 pos = zdo.GetPosition();
                float dx = pos.x - expected.x;
                float dz = pos.z - expected.z;
                float sqr = (dx * dx) + (dz * dz);
                if (sqr > bestSqr) { continue; }
                bestSqr = sqr;
                best = zdo;
            }

            zdoBuffer.Clear();
            return best;
        }

        // One spawner in a location's prefab: which prefab it is, and where it sits relative to the
        // location root. Enough to reconstruct exactly where SpawnLocation put it.
        private struct SpawnerChild {
            internal int PrefabHash;
            internal Vector3 LocalOffset;
        }

        // Components whose leftovers compound. A stale one of these beside a freshly spawned one
        // doubles the spawn rate, which is why they are worth chasing outside the clear radius while
        // ordinary scenery is not.
        //
        // Deliberately not included: EggHatch and EggGrow destroy themselves, SpawnOnDamaged rides on
        // a destructible the normal clear already handles, DungeonGenerator is covered by the sky
        // clear, and SoftReferencePrefabSpawner renames and reparents itself at Awake so its world
        // object cannot be matched by position at all.
        private static bool IsSpawnerChild(GameObject child) {
            return child.GetComponent<CreatureSpawner>() != null
                || child.GetComponent<SpawnArea>() != null
                || child.GetComponent<TriggerSpawner>() != null
                || child.GetComponent<SpawnPrefab>() != null
                || child.GetComponent<LootSpawner>() != null
                || child.GetComponent<WispSpawner>() != null;
        }

        // A location prefab's spawner children, cached per location type -- a prefab's layout cannot
        // change within a session, and loading the asset to walk it is not free.
        private static readonly Dictionary<int, List<SpawnerChild>> spawnerChildrenByLocation = new Dictionary<int, List<SpawnerChild>>();

        private static List<SpawnerChild> SpawnerChildrenFor(ZoneSystem.ZoneLocation location) {
            int hash;
            // ZoneLocation.Hash resolves m_prefab.name, which throws for an unassigned soft reference.
            try { hash = location.Hash; }
            catch (System.Exception) { return null; }

            if (spawnerChildrenByLocation.TryGetValue(hash, out List<SpawnerChild> cached)) { return cached; }

            List<SpawnerChild> children = new List<SpawnerChild>();
            bool loaded = false;
            try {
                location.m_prefab.Load();
                loaded = true;
                GameObject asset = location.m_prefab.Asset;
                if (asset != null) {
                    // Inactive children included: RandomSpawn culls children per spawn without ever
                    // moving them, so one disabled in the asset right now can still be placed on the
                    // next rebuild and has to be in this list.
                    ZNetView[] views = asset.GetComponentsInChildren<ZNetView>(true);
                    for (int i = 0; i < views.Length; i++) {
                        if (views[i] == null) { continue; }
                        GameObject child = views[i].gameObject;
                        if (IsSpawnerChild(child) == false) { continue; }
                        children.Add(new SpawnerChild() {
                            // Utils.GetPrefabName is what ZNetView.Awake hashes into the ZDO, so this
                            // matches whatever the spawned object ends up carrying. It truncates at
                            // the first '(' or ' ', which collapses Unity's "Foo (1)" duplicates onto
                            // one hash -- harmless here because the position match disambiguates.
                            PrefabHash = Utils.GetPrefabName(child.name).GetStableHashCode(),
                            // Relative to the root: the asset sits wherever the loader left it, and
                            // vanilla zeroes the root transform before placing children.
                            LocalOffset = asset.transform.InverseTransformPoint(child.transform.position),
                        });
                    }
                }
            } catch (System.Exception e) {
                // An empty list rather than a retry: the clear still runs on its radius, and a
                // location whose asset will not load is not one we can reason about anyway.
                Logger.LogLocationResetWarning($"Could not read the spawner layout of '{location.m_prefabName}'; " +
                    $"stray spawners outside its radius will not be cleared: {e.Message}");
                children.Clear();
            } finally {
                if (loaded) { location.m_prefab.Release(); }
            }

            spawnerChildrenByLocation[hash] = children;
            return children;
        }

        // Does this zone have a sky interior at all? Any ZDO parked above the sky threshold in the
        // location's own sector is one: a zone hosts at most one location, and vanilla confines an
        // interior to its entrance's zone.
        //
        // Deliberately NOT keyed on finding a DungeonGenerator. Only procedurally generated dungeons
        // have one, so troll caves and other hand-built interiors were never detected -- their sky
        // contents were skipped entirely while SpawnLocation kept laying down another copy, which is
        // how one troll cave ended up with 18 treasure chests and 9 one-shot Spawner_Troll.
        internal static bool HasSkyInterior(Vector2s zone) {
            if (ZDOMan.instance == null) { return false; }

            zdoBuffer.Clear();
            ZoneObjects.FindObjects(zone, zdoBuffer);
            for (int i = 0; i < zdoBuffer.Count; i++) {
                ZDO zdo = zdoBuffer[i];
                if (zdo == null || zdo.IsValid() == false) { continue; }
                if (zdo.GetPosition().y <= ZoneProtectionScan.SkyThreshold) { continue; }
                zdoBuffer.Clear();
                return true;
            }
            zdoBuffer.Clear();
            return false;
        }

        // SurvivesInteriorClear restates this method's verdict for a sky object, all but what another mod
        // keeps, which LocationGate asks about itself; keep the two in step.
        private static void CollectClearable(Vector2s sector, Vector2s locationZone, Vector3 center,
                                             float exteriorRadius, bool clearSurface, bool clearSky,
                                             LocationResetData.ResolvedResetEntry entry, long ownerKey,
                                             ZoneResetReport report, List<ZDO> doomed) {
            zdoBuffer.Clear();
            ZoneObjects.FindObjects(sector, zdoBuffer);

            for (int i = 0; i < zdoBuffer.Count; i++) {
                ZDO zdo = zdoBuffer[i];
                if (zdo == null || zdo.IsValid() == false) { continue; }
                if (IsStructural(zdo) || IsPlayer(zdo) || IsTamed(zdo)) { continue; }

                // Ownership first, because it is an answer rather than a guess. Everything below it
                // is the inference the stamp replaces, kept for content that predates the stamp.
                long owner = LocationOwnership.OwnerOf(zdo);
                if (owner == ownerKey) {
                    // Ours wherever it stands, with no radius test at all. This REACHES FURTHER than
                    // the old rule as well as narrower: DungeonGenerator lays CampRadial perimeter
                    // sections at a radius it picks, not the one ZoneLocation declares, so those
                    // routinely sat outside m_exteriorRadius -- surviving every clear while the
                    // rebuild laid down another set beside them, every cycle.
                    //
                    // Still only on the side this clear may touch. Judged by where it was placed, so a
                    // creature counts on the side its spawn point is on.
                    bool ownedInSky = OriginOf(zdo).y > ZoneProtectionScan.SkyThreshold;
                    if (ownedInSky ? clearSky == false : clearSurface == false) { continue; }
                    if (ShouldPreserveOwned(zdo, entry)) { continue; }
                    if (KeptByMod(zdo, report)) { continue; }
                    doomed.Add(zdo);
                    report.OwnedCleared++;
                    continue;
                }
                if (owner != LocationOwnership.NoOwner) {
                    // Stamped, but by somebody else. Two locations' 3x3 blocks overlap routinely, and
                    // this reset cannot rebuild a neighbour's content -- destroying it would lose it
                    // for good, which is exactly what the radius rule has been doing.
                    report.ForeignOwnedSkipped++;
                    continue;
                }

                // Unstamped: content that predates the stamp, or debris a player or a client created
                // inside the footprint (chopped-tree stubbe, a LootSpawner's item piles, a wandering
                // SpawnSystem creature whose spawn point sits here). The radius rule still governs it.
                // Deliberately NOT dropped in favour of "stamped only": nothing else collects that
                // debris, and it would pile up in every location forever.
                Vector3 origin = OriginOf(zdo);
                bool inSky = origin.y > ZoneProtectionScan.SkyThreshold;

                if (inSky) {
                    if (clearSky == false) { continue; }
                    // The whole sky column of the location's OWN zone, which is the footprint vanilla
                    // confines an interior to. Scoped to that zone rather than the swept 3x3 on
                    // purpose: the neighbours' sky belongs to their own locations.
                    if (ZoneSystem.GetZone(origin) != locationZone) { continue; }
                } else {
                    if (clearSurface == false) { continue; }
                    if (Utils.DistanceXZ(origin, center) > exteriorRadius) { continue; }

                    // World generation really does plant trees inside a location's radius. Vanilla
                    // only suppresses vegetation for the location registered in the zone being
                    // generated (ZoneSystem.PlaceLocations builds its ClearArea list from that zone's
                    // own LocationInstance, and InsideClearArea is a square test besides), so a
                    // NEIGHBOURING zone's vegetation pass has no idea our radius reaches into it and
                    // plants there anyway. Every location whose radius crosses a zone boundary has
                    // world trees inside it.
                    //
                    // Those trees are not the location's to remove: the rebuild does not re-place them
                    // (SpawnLocation only lays down the location's own children) and the Tier 2 replay
                    // will not either, because AddLocationClearArea now excludes this very disc. So
                    // clearing them destroyed them for good, one stand per reset cycle.
                    //
                    // Surface branch only. In the sky column there is no world vegetation to protect,
                    // while a dungeon room prefab may legitimately contain a rock or pickable that
                    // also appears in m_vegetation -- sparing one there would leave it standing while
                    // SpawnLocation's unconditional DungeonGenerator.Generate lays down another,
                    // stacking a second interior on the first.
                    if (LocationResetData.IsWorldVegetation(zdo.m_prefab)) {
                        report.VegetationPreserved++;
                        continue;
                    }
                }

                if (ShouldPreserve(zdo, entry)) { continue; }
                if (KeptByMod(zdo, report)) { continue; }

                doomed.Add(zdo);
            }

            zdoBuffer.Clear();
        }

        // Where a ZDO came from rather than where it is now. Only creatures differ: BaseAI writes its
        // spawn point once on first spawn and never moves it, so this is the location that placed the
        // creature even after it has wandered. Static content has no spawn point and reads back its
        // own position, so nothing about props or terrain changes.
        //
        // Testing the live position instead is why creatures accumulated: a location's creatures are
        // direct children of its prefab, so every SpawnLocation lays down a fresh set, while the old
        // ones had already strayed past a 20m m_exteriorRadius and survived the clear.
        internal static Vector3 OriginOf(ZDO zdo) {
            return zdo.GetVec3(ZDOVars.s_spawnPoint, zdo.GetPosition());
        }

        // Pets never get cleared, including one part-way through being tamed. A tamed creature also
        // blocks the whole zone via the TamedCreature protection category, so this is a second line of
        // defence rather than the primary guard.
        //
        // TameTimeLeft is a FLOAT on the ZDO (Tameable.cs writes it with Set(float) and reads it with
        // GetFloat) -- reading it as a long compiles but always returns the default, silently. It is
        // only written while taming is under way, so absent means "not being tamed".
        private static bool IsTamed(ZDO zdo) {
            return zdo.GetBool(ZDOVars.s_tamed, false) || zdo.GetFloat(ZDOVars.s_tameTimeLeft, 0f) > 0f;
        }

        // Take each doomed spawner's creature with it. A one-shot CreatureSpawner records what it
        // spawned as a ZDO connection rather than a key, and that connection is its entire "already
        // fired" memory -- so destroying the spawner alone re-arms the location: the replacement has
        // no connection and spawns again while the original creature is still standing.
        //
        // This also reaches creatures that wandered clean out of the swept block, which the
        // spawn-point test cannot.
        private static void CollectSpawnedCreatures(Vector2s zone, List<ZDO> doomed, ZoneResetReport report) {
            if (ZDOMan.instance == null) { return; }

            // Snapshot the count: the loop appends, and a spawned creature is never itself a spawner.
            int spawnerCount = doomed.Count;
            List<ZDO> spawners = new List<ZDO>();

            for (int i = 0; i < spawnerCount; i++) {
                ZDO zdo = doomed[i];
                if (zdo == null) { continue; }
                // Every spawner type, for the SLS link below. The vanilla connection follow that
                // follows is narrower because only CreatureSpawner has one.
                if (ZoneProtectionScan.SpawnerHashes.Contains(zdo.m_prefab)) { spawners.Add(zdo); }
                if (ZoneProtectionScan.CreatureSpawnerHashes.Contains(zdo.m_prefab) == false) { continue; }

                ZDOID spawnedId = zdo.GetConnectionZDOID(ZDOExtraData.ConnectionType.Spawned);
                if (spawnedId == ZDOID.None) { continue; }

                ZDO spawned = ZDOMan.instance.GetZDO(spawnedId);
                if (spawned == null || spawned.IsValid() == false) { continue; }
                if (doomed.Contains(spawned)) { continue; }
                if (IsProtectedLiving(spawned, report)) { continue; }

                doomed.Add(spawned);
            }

            // Everything vanilla's single connection cannot express: a SpawnArea nest's whole brood, a
            // TriggerSpawner's ambush, and any of them that wandered out of the swept block. See
            // SpawnerLinks -- this runs after the vanilla follow so the two cannot double-count.
            report.LinkedCreaturesRemoved = SpawnerLinks.CollectLinked(spawners, zone, doomed, report);
        }

        // The guards a creature reached through its spawner gets. SpawnerLinks follows a link to a
        // creature that can be anywhere in the world, so it needs the same guards the radius sweep
        // applies to everything it finds.
        internal static bool IsProtectedLiving(ZDO zdo, ZoneResetReport report) {
            return IsPlayer(zdo) || IsTamed(zdo) || KeptByMod(zdo, report);
        }

        // Whether another mod keeps this object out of a reset: it protects the object, or the place it
        // stands for resets, or it is a creature whose spawn rules that mod took over. Asked only of what
        // a reset is about to change. The report remembers what it kept, so an object several passes
        // reach is asked about and counted once.
        internal static bool KeptByMod(ZDO zdo, ZoneResetReport report) {
            if (report != null && report.HasKept(zdo)) { return true; }
            if (WorldProtection.IsKept(zdo) == false && SpawnRulesExcluded(zdo) == false) { return false; }
            report?.RecordKept(zdo);
            return true;
        }

        private static bool SpawnRulesExcluded(ZDO zdo) {
            return ZoneProtectionScan.CreatureHashes.Contains(zdo.m_prefab)
                && (CreatureExclusion.Get(zdo) & Excluded.SpawnRules) != Excluded.None;
        }

        // The zone controller and terrain compiler ARE the zone, and the location proxy is the
        // identity and timestamp carrier for the location we are resetting.
        private static bool IsStructural(ZDO zdo) {
            return zdo.m_prefab == ZoneProtectionScan.ZoneCtrlHash
                || zdo.m_prefab == ZoneProtectionScan.TerrainCompilerHash
                || zdo.m_prefab == ZoneProtectionScan.LocationProxyHash;
        }

        private static bool IsPlayer(ZDO zdo) {
            if (Player.m_localPlayer != null && Player.m_localPlayer.GetZDOID() == zdo.m_uid) { return true; }
            if (ZNet.instance == null || ZNet.instance.m_peers == null) { return false; }
            for (int i = 0; i < ZNet.instance.m_peers.Count; i++) {
                if (ZNet.instance.m_peers[i].m_characterID == zdo.m_uid) { return true; }
            }
            return false;
        }

        // Whether the protection policy says this object survives the clear.
        //
        // Classifies properly rather than asking only about PlayerBuiltPiece behind a creator check,
        // which is why Preserve never worked: TryClassify recognises Tombstone and DroppedItem with
        // NO creator test, and a dropped item's creator is always 0, so every one of them fell
        // through and was destroyed despite DroppedItem shipping as Preserve.
        // (Ward used to be creator-free here too, which is what let world-generated
        // dverger_guardstone block resets; it is gated on a creator now.)
        //
        // Per-entry and per-group Protection overrides apply here AND at the location's gate: the
        // footprint scan (ZoneProtectionScan.ScanFootprint) decides whether the surface may be reset
        // at all, while this judges each object the clear reaches. In the sky nothing blocks -- an
        // interior is rebuilt around whatever is kept -- so there a Block simply means "keep".
        private static bool ShouldPreserve(ZDO zdo, LocationResetData.ResolvedResetEntry entry) {
            // Fails closed ahead of everything else, matching WarnOnProtectionConflicts' promise that
            // ProtectedPrefabs beats an ignore list.
            if (LocationResetData.ExtraProtectedPrefabHashes.Contains(zdo.m_prefab)) { return true; }
            if (IsUnknownPrefab(zdo)) { return true; }
            if (entry == null) { return false; }
            if (ZoneProtectionScan.TryClassify(zdo, out ProtectionCategory category) == false) { return false; }

            // A grave holds a player's gear, and a reset never takes it, whatever Defaults says about
            // the category. A dungeon is now rebuilt with graves still inside it, which is what made
            // this worth stating outright rather than leaving to the category action.
            if (category == ProtectionCategory.Tombstone) { return true; }

            // An ignore list means "treat this as ordinary content", so it beats the category action.
            if (entry.Ignores(category, zdo.m_prefab)) { return false; }

            // Block and Preserve both mean "do not destroy this". On the surface a Block inside the
            // footprint has already held the reset back; one the clear still meets is in the sky, or
            // owned content the footprint scan never classifies -- and either way, keeping it is the
            // safe side.
            return entry.ActionFor(category) != ProtectionAction.Ignore;
        }

        // An object whose prefab this machine never registered. A dedicated server loads no client-only
        // mod, and some mods register prefabs on clients alone (EpicLoot's belt and rings among them), yet
        // a player still drops or builds them and the server stores their ZDOs. TryClassify knows a
        // prefab only by the components it saw on it, so an unknown hash came back unclassified -- that
        // is, ordinary content -- and the clear destroyed it for good. Not knowing what something is
        // is no licence to delete it, so it is kept, and each such prefab is logged once.
        private static bool IsUnknownPrefab(ZDO zdo) {
            if (ZNetScene.instance == null || ZNetScene.instance.GetPrefab(zdo.m_prefab) != null) { return false; }
            if (LoggedUnknownPrefabs.Add(zdo.m_prefab)) {
                Logger.LogLocationResetAlways($"Keeping objects with unknown prefab hash {zdo.m_prefab} (first seen at {zdo.GetPosition()}): this machine has no prefab for it, so a reset cannot tell what it is. It is usually an item or piece from a mod installed only on clients.");
            }
            return true;
        }

        // ShouldPreserve for an object carrying this location's own stamp.
        //
        // An item is the one difference. A player's drop never carries the stamp: it reaches the
        // server through ZDOMan's network receive path, which the stamping postfix deliberately does
        // not patch. So a stamped item is one the location itself laid down, and preserving it as
        // somebody's dropped loot only left it beside the copy the rebuild puts back -- one more every
        // cycle.
        private static bool ShouldPreserveOwned(ZDO zdo, LocationResetData.ResolvedResetEntry entry) {
            if (LocationResetData.ExtraProtectedPrefabHashes.Contains(zdo.m_prefab)) { return true; }
            if (ZoneProtectionScan.TryClassify(zdo, out ProtectionCategory category) && category == ProtectionCategory.DroppedItem) {
                return false;
            }
            return ShouldPreserve(zdo, entry);
        }

        // Whether a sky object comes through an interior clear of this zone's location -- the same
        // verdict CollectClearable reaches for it, restated for LocationGate, which needs to know
        // whether the interior holds anything that will still be standing once its rooms are gone.
        internal static bool SurvivesInteriorClear(ZDO zdo, LocationResetData.ResolvedResetEntry entry, long ownerKey) {
            if (IsStructural(zdo) || IsPlayer(zdo) || IsTamed(zdo)) { return true; }
            long owner = LocationOwnership.OwnerOf(zdo);
            if (owner == ownerKey) { return ShouldPreserveOwned(zdo, entry); }
            if (owner != LocationOwnership.NoOwner) { return true; }
            return ShouldPreserve(zdo, entry);
        }

        // Every fresh object on the surface, destroyed again, for an interior-only rebuild: copies of
        // a surface that was left standing. Removed from fresh too, so the duplicate pass after this
        // judges the interior alone. Their GameObjects already went in DestroyNewInstances, so this
        // takes DestroyZdo's ZDOMan path.
        private static int DiscardSurfaceCopies(List<ZDO> fresh) {
            int discarded = 0;
            for (int i = fresh.Count - 1; i >= 0; i--) {
                ZDO zdo = fresh[i];
                if (zdo == null || zdo.IsValid() == false) { fresh.RemoveAt(i); continue; }
                if (zdo.GetPosition().y > ZoneProtectionScan.SkyThreshold) { continue; }
                DestroyZdo(zdo);
                fresh.RemoveAt(i);
                discarded++;
            }
            return discarded;
        }

        // Fresh objects that landed where another mod keeps resets out, destroyed again the same way: a
        // reset places nothing there. Out of fresh too, so the duplicate pass and the drift accounting
        // never count them.
        private static void DiscardProtectedCopies(List<ZDO> fresh, ZoneResetReport report) {
            int discarded = 0;
            for (int i = fresh.Count - 1; i >= 0; i--) {
                ZDO zdo = fresh[i];
                if (zdo == null || zdo.IsValid() == false) { continue; }
                if (WorldProtection.IsArea(zdo.GetPosition(), Protect.Reset) == false) { continue; }
                DestroyZdo(zdo);
                fresh.RemoveAt(i);
                discarded++;
            }
            if (discarded > 0) { report.Detail($"{discarded} fresh objects dropped where another mod keeps resets out"); }
        }

        // Seizing ownership first is what makes the delete network-authoritative. Vanilla's
        // ZNetScene.Destroy only tears down the ZDO when the caller owns it; without this the object
        // merely despawns locally and another peer re-broadcasts it.
        private static void DestroyZdo(ZDO zdo) {
            if (zdo == null || zdo.IsValid() == false) { return; }
            TakeOwnership(zdo);
            if (ZNetScene.instance != null && ZNetScene.instance.m_instances.TryGetValue(zdo, out ZNetView view) && view != null) {
                ZNetScene.instance.Destroy(view.gameObject);
                return;
            }
            ZDOMan.instance.DestroyZDO(zdo);
        }

        // Everything the vegetation replay needs, resolved before the location rebuild touches the
        // chunk. Split out from RegenerateVegetation so the ignored-piece sweep can be gated on
        // "something really is about to regenerate here" while still running ahead of the rebuild.
        private sealed class VegetationPlan {
            internal ZoneSystem.ZoneData ZoneData;
            internal Heightmap Heightmap;
            internal List<ZoneSystem.ZoneVegetation> Due;
            internal List<int> DueHashes;
        }

        // null when this chunk has no vegetation work, which is also the signal that neither the
        // sweep nor the replay should run.
        //
        // SelectDueVegetation reports skipped entries into the report as it goes, so this must be
        // called exactly once per pass -- hence the plan being carried rather than re-derived.
        private static VegetationPlan PlanVegetation(Vector2s zone, LocationResetConfigSnapshot cfg, bool force, ZoneResetReport report) {
            ZoneSystem zs = ZoneSystem.instance;
            if (zs == null || zs.m_vegetation == null || zs.m_vegetation.Count == 0) { return null; }
            if (zs.m_zones.TryGetValue(zone, out ZoneSystem.ZoneData zoneData) == false || zoneData?.m_root == null) { return null; }

            Heightmap heightmap = zoneData.m_root.GetComponentInChildren<Heightmap>();
            if (heightmap == null) { return null; }

            List<ZoneSystem.ZoneVegetation> due = SelectDueVegetation(zone, cfg, force, report, out List<int> dueHashes);
            if (due.Count == 0) { return null; }

            return new VegetationPlan() { ZoneData = zoneData, Heightmap = heightmap, Due = due, DueHashes = dueHashes };
        }

        // Tier 2. Re-runs vanilla PlaceVegetation with only the due prefabs enabled.
        //
        // PlaceVegetation seeds each entry with
        //   worldSeed + zoneX*4271 + zoneY*9187 + prefabName.GetStableHashCode()
        // which makes a replay repeat the previous REPLAY exactly -- but not world generation. Each
        // node's position is drawn before its placement checks, while two later draws happen only for
        // a node that passes them: the ground-tilt roll (m_chanceToUseGroundTilt) and the respawn
        // jitter in Pickable.Awake. A check that answers differently now than it did at generation
        // -- the block check below, ground a player dug, a clear area a mod's location added --
        // shifts the stream, and every later node of that prefab in the chunk lands somewhere new.
        // A chunk's first replay used to keep around 40% of what it placed as "missing" for exactly
        // this reason, while every replay after it matched its predecessor and kept almost nothing.
        //
        // So the replay's output is a set of CANDIDATES, not the nodes that went missing. Surviving
        // instances must still NOT be pre-deleted, since they are the only record of where the
        // originals stand; the replay's copies of them are rejected afterwards, and only as many of
        // the rest are kept as the census says are missing -- see RejectDuplicateGhosts.
        //
        // Vanilla's own duplicate defence is ZoneSystem.IsBlocked, a downward Physics.Raycast, and
        // that cannot work here:
        // ZoneLoader poke-loads the chunk, which for an already-generated zone runs SpawnMode.Client
        // and creates only the zone root and its Heightmap. Existing ZDOs get GameObjects solely from
        // ZNetScene.CreateObjectsAll, around ZNet.GetReferencePosition() -- Vector3.zero on a
        // dedicated server. So a poke-loaded chunk has no vegetation colliders, IsBlocked is always
        // false, and m_blockCheck is a no-op no matter what it is set to.
        private static void RegenerateVegetation(Vector2s zone, LocationResetConfigSnapshot cfg, VegetationPlan plan, ZoneResetReport report,
                                                 List<Vector2s> extraZones) {
            ZoneSystem zs = ZoneSystem.instance;
            // Re-validated rather than trusted. The plan is resolved before the location rebuild runs,
            // and a chunk that lost its zone root in between would take PlaceVegetation down with it.
            if (zs == null || plan == null || plan.ZoneData?.m_root == null || plan.Heightmap == null) { return; }

            ZoneSystem.ZoneData zoneData = plan.ZoneData;
            Heightmap heightmap = plan.Heightmap;
            List<ZoneSystem.ZoneVegetation> due = plan.Due;
            List<int> dueHashes = plan.DueHashes;

            List<ZoneSystem.ZoneVegetation> original = zs.m_vegetation;
            List<GameObject> ghosts = new List<GameObject>();
            Vector3 zonePos = ZoneSystem.GetZonePos(zone);

            // Captured BEFORE placing: a ghost's ZDO joins the sector index the moment it is created,
            // so a snapshot taken afterwards would match every ghost against itself -- and would
            // count every ghost as present, leaving nothing owed. After the location rebuild, though,
            // so whatever the rebuild just put back is not owed a second time.
            Dictionary<Vector2s, Dictionary<int, ushort>> census = new Dictionary<Vector2s, Dictionary<int, ushort>>();
            Dictionary<int, List<Vector2>> surviving = ZoneProtectionScan.TrackedVegetationPositions(zone, census);
            RegrowthBudget budget = new RegrowthBudget(census);
            List<GameObject> kept = new List<GameObject>();

            try {
                zs.m_vegetation = due;
                zs.m_tempClearAreas.Clear();
                AddLocationClearArea(zone, zs.m_tempClearAreas);

                // Ghost mode creates the ZDOs but leaves the GameObjects unregistered, which is how
                // vanilla pre-generates zones. The objects are throwaway; the ZDOs are the result.
                zs.PlaceVegetation(zone, zonePos, zoneData.m_root.transform, heightmap,
                    zs.m_tempClearAreas, ZoneSystem.SpawnMode.Ghost, ghosts);

                // Inside the try on purpose: the finally below destroys the ghost GameObjects, and
                // reaching a ghost's ZDO needs its ZNetView.
                RejectDuplicateGhosts(ghosts, surviving, budget, kept, report);
            } finally {
                // Restoring the shared vegetation list is not optional: leaving the filtered list in
                // place would break normal world generation for the rest of the session.
                zs.m_vegetation = original;
                zs.m_tempClearAreas.Clear();
                // Destroy in finally so a throw mid-loop cannot leak orphan GameObjects holding
                // live ZDOs.
                for (int i = 0; i < ghosts.Count; i++) {
                    if (ghosts[i] != null) { Object.Destroy(ghosts[i]); }
                }
            }

            if (kept.Count > 0) {
                report.VegetationObjects += kept.Count;
                report.VegetationEntriesReset += due.Count;
                // Only the kept ghosts: a rejected duplicate sits on a node that never went away, so
                // re-flattening the ground under it would undo terrain nobody touched.
                ApplyVegetationTerrainReset(zone, extraZones, dueHashes, kept, report);
            }

            // Stamp only the time. The real per-prefab counts come from RecordBaseline once the reset
            // is known to have finished; writing a baseline here would be guessing, and writing 0
            // (as this once did) reads downstream as "nothing missing" and freezes the entry out.
            for (int i = 0; i < dueHashes.Count; i++) {
                LocationResetState.StampEntryTime(zone, dueHashes[i]);
            }
        }

        // The replay re-places every node it can, including the ones that never went away, so each
        // ghost is settled one of three ways:
        //
        //   lands on a surviving node     -> a duplicate, dropped again immediately
        //   lands anywhere else, and its
        //   sector is short of its prefab -> kept, and that sector is owed one fewer
        //   anything else                 -> not missing, dropped like a duplicate
        //
        // Matching is XZ only: the replayed X/Z come straight from the seeded RNG and are identical
        // to the copy they replay, while y is re-snapped to terrain that may have changed since.
        //
        // A match CONSUMES the survivor it paired with, which matters because PlaceVegetation puts
        // some prefabs down in tight groups: two distinct nodes of one prefab really can sit within
        // the epsilon of each other. Without consuming, a single survivor could absorb both its own
        // replay and its destroyed neighbour's, and that neighbour would never come back. Pairing
        // greedily bounds rejections by the number of survivors, so the worst case is a duplicate
        // slipping through rather than a node going missing forever -- and the budget then turns
        // that slipped duplicate away too, unless the sector really is short of one.
        //
        // Ghosts are settled in placement order, which the seeded RNG fixes, so the budget keeps the
        // same candidates on every replay: last pass's keeps are this pass's survivors, and only
        // genuinely new losses reach the next candidates in line.
        private const float DuplicateNodeEpsilon = 0.25f;

        private static void RejectDuplicateGhosts(List<GameObject> ghosts,
                                                  Dictionary<int, List<Vector2>> surviving,
                                                  RegrowthBudget budget,
                                                  List<GameObject> kept,
                                                  ZoneResetReport report) {
            float sqrEpsilon = DuplicateNodeEpsilon * DuplicateNodeEpsilon;
            bool guardAreas = WorldProtection.AnyAreas;
            int inProtectedAreas = 0;

            for (int i = 0; i < ghosts.Count; i++) {
                GameObject ghost = ghosts[i];
                if (ghost == null) { continue; }
                ZNetView view = ghost.GetComponent<ZNetView>();
                ZDO zdo = view != null ? view.GetZDO() : null;
                if (zdo == null) { kept.Add(ghost); continue; }

                Vector3 position = zdo.GetPosition();
                if (TryConsumeSurvivingNodeAt(surviving, zdo.m_prefab, position, sqrEpsilon)) {
                    report.VegetationDuplicatesRejected++;
                } else if (guardAreas && WorldProtection.IsArea(position, Protect.Reset)) {
                    inProtectedAreas++;
                } else if (budget.TryClaim(position, zdo.m_prefab)) {
                    kept.Add(ghost);
                    continue;
                } else {
                    report.VegetationNotMissing++;
                }

                // Ghost-mode objects are never registered with ZNetScene, so this takes the
                // ZDOMan.DestroyZDO branch. The GameObject itself is torn down by the caller's
                // finally along with every other ghost.
                DestroyZdo(zdo);
            }
            if (inProtectedAreas > 0) { report.Detail($"{inProtectedAreas} regrown nodes dropped where another mod keeps resets out"); }
        }

        // How many of each prefab every sector of the 3x3 block is still short: its census baseline
        // less what stands there now. A replayed node that matches no survivor is kept only while
        // its own sector is owed one, so a replay can bring a chunk back up to its baseline and
        // never past it, whatever the candidates look like.
        //
        // Per sector rather than for the chunk being reset, because that is how the census is kept:
        // a node right on the +32 edge rounds into the neighbouring sector (see
        // ZoneProtectionScan.TrackedVegetationPositions), and both its count and its loss are that
        // sector's. A sector with no record for the prefab has no baseline to be short of.
        private sealed class RegrowthBudget {
            private readonly Dictionary<Vector2s, Dictionary<int, ushort>> census;
            private readonly Dictionary<Vector2s, Dictionary<int, int>> owed = new Dictionary<Vector2s, Dictionary<int, int>>();

            // census must have been taken before any ghost was placed: ghosts enter the sector index
            // as they are created, and counting them would make every sector look whole.
            internal RegrowthBudget(Dictionary<Vector2s, Dictionary<int, ushort>> census) {
                this.census = census;
            }

            internal bool TryClaim(Vector3 position, int prefabHash) {
                Vector2s sector = ZoneSystem.GetZone(position);
                // Only the sectors the census covered. Nothing the replay places should land outside
                // the block, and anything that did would have no count to be short of.
                if (census.TryGetValue(sector, out Dictionary<int, ushort> counts) == false) { return false; }
                if (owed.TryGetValue(sector, out Dictionary<int, int> bySector) == false) {
                    bySector = new Dictionary<int, int>();
                    owed[sector] = bySector;
                }
                if (bySector.TryGetValue(prefabHash, out int left) == false) {
                    left = 0;
                    if (LocationResetState.TryGetEntry(sector, prefabHash, out LocationResetState.EntryRecord record)) {
                        counts.TryGetValue(prefabHash, out ushort present);
                        left = Mathf.Max(0, record.Baseline - present);
                    }
                }
                if (left <= 0) {
                    bySector[prefabHash] = 0;
                    return false;
                }
                bySector[prefabHash] = left - 1;
                return true;
            }
        }

        // Claims the nearest surviving node within the epsilon and removes it from the pool, so no two
        // replayed nodes can pair with the same survivor.
        private static bool TryConsumeSurvivingNodeAt(Dictionary<int, List<Vector2>> surviving, int prefabHash,
                                                      Vector3 position, float sqrEpsilon) {
            if (surviving.TryGetValue(prefabHash, out List<Vector2> nodes) == false) { return false; }

            Vector2 xz = new Vector2(position.x, position.z);
            int best = -1;
            float bestSqr = sqrEpsilon;
            for (int i = 0; i < nodes.Count; i++) {
                float sqr = (nodes[i] - xz).sqrMagnitude;
                if (sqr <= bestSqr) { bestSqr = sqr; best = i; }
            }
            if (best < 0) { return false; }

            // Order is irrelevant here, so swap-remove rather than shuffling the tail down.
            nodes[best] = nodes[nodes.Count - 1];
            nodes.RemoveAt(nodes.Count - 1);
            return true;
        }

        // Destroy the chunk's ignored litter, so PlaceVegetation is not blocked by a campfire parked
        // on a spawn node. Runs ahead of the location rebuild -- see the call site.
        //
        // "Ignored" is an exemption from a PROTECTION category, so an object only qualifies here if it
        // actually classifies as the category that names it, which for every player category means it
        // carries a creator. Matching on the bare prefab hash instead -- which is what this did, via
        // AnyCategoryIgnores -- applied a PlayerBuiltPiece exemption to objects that were never player
        // built: a server ignoring wood_floor and woodwall so abandoned decking could not freeze its
        // chunks had the floors and walls stripped out of every world-generated house in range as
        // well, and they stayed gone unless the location itself happened to be a configured, due
        // reset target.
        //
        // Location-owned content is skipped ahead of that on its own terms. It is not litter by
        // definition, and it is the rebuild's to manage -- ClearLocation destroys exactly the stamped
        // set and puts it straight back.
        private static int SweepIgnoredPieces(Vector2s zone, ZoneResetReport report) {
            if (ZDOMan.instance == null) { return 0; }
            // TryClassify reads these, and this now runs in chunks with no location at all, so it
            // cannot ride on ClearLocation having built them first. Idempotent.
            ZoneProtectionScan.BuildPrefabSets();

            zdoBuffer.Clear();
            ZoneObjects.FindObjects(zone, zdoBuffer);

            // Collected first, destroyed after: DestroyZdo mutates ZDOMan's sector index, so deleting
            // while iterating the buffer it just filled would skip entries.
            List<ZDO> doomed = null;
            for (int i = 0; i < zdoBuffer.Count; i++) {
                ZDO zdo = zdoBuffer[i];
                if (zdo == null || zdo.IsValid() == false) { continue; }
                // An explicitly protected prefab still wins, matching the fail-closed rule in TryClassify.
                if (LocationResetData.ExtraProtectedPrefabHashes.Contains(zdo.m_prefab)) { continue; }
                // Ignoring a creature prefab must not extend to somebody's pet. This sweep has no
                // radius limit, so without the guard an ignore list could clear tames chunk-wide.
                if (IsTamed(zdo)) { continue; }
                // A location's own content, wherever it stands. The clear owns it, not this.
                if (LocationOwnership.OwnerOf(zdo) != LocationOwnership.NoOwner) { continue; }
                // Unclassified means it is not player property under any category, so no ignore list
                // can be exempting it from one -- world-generated scenery, in other words.
                if (ZoneProtectionScan.TryClassify(zdo, out ProtectionCategory category) == false) { continue; }
                // Per category, matching ShouldPreserve: listing a prefab under PlayerBuiltPiece must
                // not make it sweepable as a Tombstone.
                if (LocationResetData.DefaultIgnores(category, zdo.m_prefab) == false) { continue; }
                if (KeptByMod(zdo, report)) { continue; }
                if (doomed == null) { doomed = new List<ZDO>(); }
                doomed.Add(zdo);
            }
            zdoBuffer.Clear();

            if (doomed == null) { return 0; }
            for (int i = 0; i < doomed.Count; i++) { DestroyZdo(doomed[i]); }
            return doomed.Count;
        }

        // Clone the vegetation list with only the due entries enabled. Cloning matters because
        // PlaceVegetation reads m_enable off the shared entries; mutating the originals in place
        // would corrupt world generation.
        // Prefab hashes already reported as dormant, so the explanation is logged once per world rather
        // than once per chunk across an eighty-thousand-chunk sweep.
        private static readonly HashSet<int> LoggedDisabledVegetation = new HashSet<int>();

        // Unknown prefab hashes IsUnknownPrefab has already reported, once per world for the same reason.
        private static readonly HashSet<int> LoggedUnknownPrefabs = new HashSet<int>();

        internal static void ResetDiagnostics() {
            LoggedDisabledVegetation.Clear();
            LoggedUnknownPrefabs.Clear();
        }

        private static List<ZoneSystem.ZoneVegetation> SelectDueVegetation(Vector2s zone, LocationResetConfigSnapshot cfg,
                                                                           bool force, ZoneResetReport report, out List<int> dueHashes) {
            List<ZoneSystem.ZoneVegetation> due = new List<ZoneSystem.ZoneVegetation>();
            dueHashes = new List<int>();
            // Censused on the first entry that gets as far as needing it, once for the whole list.
            Dictionary<int, ushort> live = null;

            foreach (ZoneSystem.ZoneVegetation veg in ZoneSystem.instance.m_vegetation) {
                if (veg?.m_prefab == null) { continue; }
                int hash = veg.m_prefab.name.GetStableHashCode();
                // A targeted reset regrows only what it named. Filtering here rather than skipping
                // RegenerateVegetation wholesale is what lets a mod target a single vegetation
                // prefab -- a berry bush, one ore type -- and not just a location.
                if (cfg.TargetPrefabHash != 0 && hash != cfg.TargetPrefabHash) { continue; }

                // An entry vanilla ships DISABLED is one world generation never places, so there is
                // nothing here to restore and anything we place is something this world has never had.
                // ZoneSystem keeps such entries in m_vegetation as dormant data -- cut content, or
                // content that moved into a location prefab -- and PlaceVegetation skips them on
                // exactly this flag.
                //
                // This used to be overridden a few lines down (clone.m_enable = true), which turned
                // every reset into a generator of prefabs the world was never meant to contain:
                // GlowingMushroom scattered across the Mistlands, one full quota per chunk, in blocks
                // that held none at all beforehand.
                if (veg.m_enable == false) {
                    if (LoggedDisabledVegetation.Add(hash)) {
                        Logger.LogLocationReset($"Vegetation '{veg.m_prefab.name}' is disabled in this world's " +
                            $"ZoneSystem, so world generation never places it; skipping it rather than creating it.");
                    }
                    continue;
                }

                if (LocationResetData.TryGetVegetationEntry(hash, out LocationResetData.ResolvedResetEntry entry) == false) { continue; }
                entry = entry.ForDistance(ZoneRates.DistanceFor(zone));
                if (entry.Enabled == false) { continue; }

                bool recorded = LocationResetState.TryGetEntry(zone, hash, out LocationResetState.EntryRecord record);
                if (force == false && recorded) {
                    long now = LocationResetState.Now;
                    if (record.Stamp > 0 && entry.IsDue(record.Stamp, now, report.RateMultiplier) == false) {
                        report.VegetationEntriesSkipped++;
                        if (report.Verbose) {
                            float elapsedHours = (now - record.Stamp) / 3600f;
                            report.Detail($"vegetation '{entry.Name}' skipped - not due ({elapsedHours:0.#}h elapsed, " +
                                $"schedule {entry.DescribeSchedule(now, report.RateMultiplier)})");
                        }
                        continue;
                    }
                }

                // Only what is actually missing, forced or not. The replay does not reproduce world
                // generation's nodes (see RegenerateVegetation), so replaying an entry with nothing
                // missing never restores anything -- it can only add a second layout. That used to be
                // the usual case: a location coming due replayed every vegetation entry in its chunk.
                //
                // No record means no baseline to be missing anything from. RecordBaseline censuses the
                // chunk after this pass, which is what lets the next one judge it.
                if (recorded == false) {
                    report.Detail($"vegetation '{entry.Name}' skipped - no census baseline yet");
                    continue;
                }
                if (record.Baseline == 0) {
                    report.Detail($"vegetation '{entry.Name}' skipped - nothing missing (baseline 0)");
                    continue;
                }
                if (live == null) { live = ZoneProtectionScan.CensusZone(zone); }
                live.TryGetValue(hash, out ushort present);
                if (present >= record.Baseline) {
                    report.Detail($"vegetation '{entry.Name}' skipped - nothing missing ({present} of {record.Baseline})");
                    continue;
                }

                // Enabled by definition now -- only enabled entries reach here -- so the clone needs
                // no m_enable write. It used to get one unconditionally, which is what resurrected
                // vanilla's dormant entries; see the guard above.
                ZoneSystem.ZoneVegetation clone = veg.Clone();
                // Without the block check vanilla would happily stack a fresh copy on top of the
                // surviving one every single reset. Force it on rather than growing the world.
                if (clone.m_blockCheck == false) {
                    Logger.LogLocationReset($"Vegetation '{veg.m_prefab.name}' has no block check; forcing it on to prevent duplicate placement.");
                    clone.m_blockCheck = true;
                }
                due.Add(clone);
                dueHashes.Add(hash);
            }

            return due;
        }

        // Mining leaves a crater. For entries configured with ResetTerrain, flatten it back around
        // each regenerated node.
        private static void ApplyVegetationTerrainReset(Vector2s zone, List<Vector2s> extraZones, List<int> dueHashes, List<GameObject> ghosts, ZoneResetReport report) {
            bool anyTerrain = false;
            for (int i = 0; i < dueHashes.Count; i++) {
                if (LocationResetData.TryGetVegetationEntry(dueHashes[i], out LocationResetData.ResolvedResetEntry entry) && entry.ResetTerrain) {
                    anyTerrain = true;
                    break;
                }
            }
            if (anyTerrain == false) { return; }

            // One create/destroy around the whole loop rather than per node: the terrain objects are
            // the same for every crater in this chunk, and the bracket has to stay yield-free anyway.
            List<Vector2s> zones = TerrainZonesFor(zone, extraZones);
            for (int i = 0; i < zones.Count; i++) { ZoneLoader.KeepAlive(zones[i]); }
            List<ZNetView> terrainObjects = ZoneLoader.CreateTerrainObjects(zones);
            try {
                // Batch every crater into one TerrainResetter pass: the per-node form re-ran the full
                // per-compiler vertex sweep and TerrainComp.Save() once per node, all in this frame.
                List<Vector3> resetCenters = new List<Vector3>();
                List<float> resetRadii = new List<float>();
                for (int i = 0; i < ghosts.Count; i++) {
                    GameObject ghost = ghosts[i];
                    if (ghost == null) { continue; }
                    int hash = Utils.GetPrefabName(ghost).GetStableHashCode();
                    if (LocationResetData.TryGetVegetationEntry(hash, out LocationResetData.ResolvedResetEntry entry) == false) { continue; }
                    if (entry.ResetTerrain == false) { continue; }
                    float radius = entry.TerrainRadius > 0f ? entry.TerrainRadius : 8f;
                    resetCenters.Add(ghost.transform.position);
                    resetRadii.Add(radius);
                }
                report.TerrainModificationsUndone += TerrainResetter.ResetBatch(resetCenters, resetRadii, report);
            } finally {
                ZoneLoader.DestroyTerrainObjects(terrainObjects);
            }
        }

        // Vegetation must not spawn inside a location footprint. Vanilla builds these clear areas
        // during PlaceLocations; since we are calling PlaceVegetation on its own, rebuild them.
        private static void AddLocationClearArea(Vector2s zone, List<ZoneSystem.ClearArea> clearAreas) {
            if (ZoneSystem.instance.m_locationInstances.TryGetValue(zone, out ZoneSystem.LocationInstance instance) == false) { return; }
            if (instance.m_location == null || instance.m_location.m_clearArea == false) { return; }
            clearAreas.Add(new ZoneSystem.ClearArea(instance.m_position, instance.m_location.m_exteriorRadius));
        }
    }
}
