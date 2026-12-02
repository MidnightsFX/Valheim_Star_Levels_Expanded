using StarLevelSystem.common;
using StarLevelSystem.Data;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static StarLevelSystem.common.DataObjects;

namespace StarLevelSystem.modules.LocationReset {
    // Server-side sweep driver. Attached to RandEventSystem, which exists only on a loaded world and
    // on dedicated servers alike.
    //
    // Throughput model (see the two lanes below):
    //   Fast lane  - pure ZDO work. No Heightmap, no instantiation, no zone loading. Sustains
    //                hundreds of zones/second, and handles picked bushes and part-mined ore.
    //   Slow lane  - requires PokeLocalZone so PlaceVegetation/SpawnLocation have a live Heightmap
    //                and colliders. Gated behind the census so only zones where something was
    //                actually destroyed pay this cost.
    //
    // Zone selection is a rotating cursor over a snapshot of m_generatedZones rather than a sorted
    // due-queue. With a 64m grid a full world is ~84k zones; at the default fast-lane rate a
    // complete pass takes minutes, while reset intervals are hours, so the cursor always comes back
    // around long before anything is overdue. The per-zone due check is a dictionary lookup and an
    // integer compare, so scanning zones that are not due is effectively free, and the rate limits
    // only count zones that did real work.
    public class LocationResetManager : MonoBehaviour {

        private const float TickIntervalSeconds = 5f;

        private double nextTickTime = 0d;
        private bool sweepRunning = false;

        // Rotating cursor over the generated-zone snapshot.
        private readonly List<Vector2s> zoneSnapshot = new List<Vector2s>();
        private int cursor = 0;

        // Rolling server frame time, drives the adaptive backoff.
        private float smoothedFrameMs = 0f;

        // ---- statistics, surfaced by sls-loc-status ----
        internal static long ZonesExamined = 0;
        internal static long FastLaneZones = 0;
        internal static long SlowLaneZones = 0;
        // Blocked by a player-built structure. Named for what it counts: it was BlockedZones and was
        // reported as "Blocked by players", which it never was.
        internal static long ProtectionBlockedZones = 0;
        // Blocked by a player standing nearby, or by the zone already being loaded.
        internal static long PlayerBlockedZones = 0;
        // Transient blocks that got a short retry, and the ones that used the budget up.
        internal static long RetriedZones = 0;
        internal static long RetriesExhaustedZones = 0;
        internal static long FirstSightZones = 0;
        // Location verdicts. A location held back by a player is retried shortly; one held back by a
        // build waits for its next examination. An interior-only reset is a dungeon rebuilt inside
        // while its surface was held back.
        internal static long LocationsHeldByPlayers = 0;
        internal static long LocationsHeldByBuilds = 0;
        internal static long InteriorOnlyResets = 0;
        internal static long ObjectsProtectedByMod = 0;
        internal static long ZdoDriftTotal = 0;
        internal static double SweepStartedAt = 0d;
        internal static string LastAction = "idle";

        public void Awake() {
            SweepStartedAt = Time.realtimeSinceStartupAsDouble;
        }

        public void Update() {
            smoothedFrameMs = Mathf.Lerp(smoothedFrameMs, Time.unscaledDeltaTime * 1000f, 0.05f);

            if (sweepRunning) { return; }
            // Stand down while an admin or the API is resetting by hand. ZoneLoader.manuallyLoaded is
            // one shared set, so a sweep tick and a manual reset working overlapping chunks can
            // release each other's zones -- which tears the zone root out from under a live terrain
            // compiler. Sweep intervals are hours long, so sitting out a few 5s ticks costs nothing.
            if (LocationResetControl.ManualResetRunning) { return; }
            if (Time.realtimeSinceStartupAsDouble < nextTickTime) { return; }
            nextTickTime = Time.realtimeSinceStartupAsDouble + TickIntervalSeconds;

            if (LocationResetControl.SweepAllowed == false) { return; }
            if (ZoneSystem.instance == null || ZDOMan.instance == null) { return; }

            // Before a single zone is evaluated: a world with no timers at all is baselined in one
            // pass rather than one zone at a time. Self-disarming, so this costs a bool for the rest
            // of the session. Here rather than at world load because this is the first point where
            // the generated-zone set and the ZDOs to census are certainly both in memory -- and
            // because it is the first point where the sweep is known to be switched ON, which is
            // what makes a flip of either master switch mid-session trigger it too.
            LocationResetControl.EnsureBaselineStamped();

            // Once per world, ahead of the first sweep tick: rebuild the spawner -> creature index from
            // the durable positions those links carry, because the ZDOIDs in them died with the last
            // session. Not a precondition for a correct reset -- CollectLinked falls back to matching
            // by position -- but the index is the only thing that reaches a creature which wandered
            // out of the swept block, so a reset before it finishes is simply less thorough.
            // ReconnectPending flips on the coroutine's first line, which runs synchronously here, so
            // this cannot start a second copy.
            if (SpawnerLinks.ReconnectPending) { StartCoroutine(SpawnerLinks.ReconnectRoutine()); }

            sweepRunning = true;
            StartCoroutine(SweepTick());
        }

        private IEnumerator SweepTick() {
            try {
                yield return RunSweep();
            } finally {
                sweepRunning = false;
                // One file append per tick rather than one per chunk.
                LocationResetLog.Flush();
            }
        }

        private IEnumerator RunSweep() {
            LocationResetConfigSnapshot cfg = LocationResetConfigSnapshot.Capture();
            if (cfg.AnythingEnabled == false) { yield break; }

            float budgetMs = LocationResetControl.SweepBudgetMs;
            // Back off when the server is already struggling; the sweep should always yield to
            // actual gameplay rather than compete with it.
            if (smoothedFrameMs > cfg.AdaptiveBackoffFrameMs) { budgetMs *= 0.5f; }

            int fastBudget = Mathf.Max(1, Mathf.RoundToInt(cfg.MaxZonesPerSecondFastLane * TickIntervalSeconds));
            int slowBudget = Mathf.Max(0, Mathf.RoundToInt(cfg.MaxZonesPerSecondSlowLane * TickIntervalSeconds));
            int fastUsed = 0;
            int slowUsed = 0;

            float sliceStart = Time.realtimeSinceStartup;
            int scannedThisPass = 0;

            while (fastUsed < fastBudget) {
                if (zoneSnapshot.Count == 0 || cursor >= zoneSnapshot.Count) {
                    RefreshSnapshot();
                    if (zoneSnapshot.Count == 0) { yield break; }
                }

                Vector2s zone = zoneSnapshot[cursor];
                cursor++;
                scannedThisPass++;
                ZonesExamined++;

                ZoneWork work = EvaluateZone(zone, cfg);
                if (work != ZoneWork.None) {
                    fastUsed++;
                    bool allowSlow = slowUsed < slowBudget;
                    yield return ProcessZone(zone, cfg, work, allowSlow, (didSlow) => { if (didSlow) { slowUsed++; } });
                }

                // Spend the frame budget, then hand the frame back.
                if (Time.realtimeSinceStartup - sliceStart >= budgetMs / 1000f) {
                    yield return null;
                    sliceStart = Time.realtimeSinceStartup;
                }

                // A full lap with nothing to do means the world is settled; stop early rather than
                // spinning the cursor for the rest of the tick.
                if (scannedThisPass >= zoneSnapshot.Count) { break; }
            }
        }

        // Beyond this from the origin a zone is not terrain. Vanilla's world ends at
        // WorldGenerator.waterEdge (10,500m), but this is deliberately an order of magnitude looser so
        // a world-expansion mod is not silently cut off -- the thing it exists to exclude sits at
        // 1,000,000m, another order of magnitude further out again.
        private const float OffWorldDistance = 100000f;

        private void RefreshSnapshot() {
            zoneSnapshot.Clear();
            if (ZoneSystem.instance?.m_generatedZones != null) {
                foreach (Vector2s zone in ZoneSystem.instance.m_generatedZones) {
                    // m_generatedZones includes the sector Valheim parks position-less ZDOs in, at
                    // x=1,000,000 z=1,000,000 (zones ~15623-15629). It is not terrain, but it IS
                    // permanently "loaded", so every lap it produced a run of chunk evaluations that
                    // could only ever end in "zone is already loaded" -- 337 evaluations and 100% of
                    // that skip class in one 28h log, each retried twice before being written off.
                    if (IsOffWorld(zone)) { continue; }
                    zoneSnapshot.Add(zone);
                }
            }
            cursor = 0;
        }

        private static bool IsOffWorld(Vector2s zone) {
            Vector3 center = ZoneSystem.GetZonePos(zone);
            return Mathf.Abs(center.x) > OffWorldDistance || Mathf.Abs(center.z) > OffWorldDistance;
        }

        internal enum ZoneWork {
            None = 0,
            // Never seen before: record the census baseline and stamp it, but do not reset.
            FirstSight = 1,
            // Due for evaluation.
            Due = 2,
        }

        // The cheap gate that runs against every zone in the world. It executes tens of thousands of
        // times per lap, so it must stay allocation-free, must not touch ZDOMan, and must not
        // re-read the wall clock (Now is captured once per tick).
        private ZoneWork EvaluateZone(Vector2s zone, LocationResetConfigSnapshot cfg) {
            // Rate lookup first: an excluded biome or band costs one dictionary hit per lap and
            // nothing else, which is the throughput win of narrowing the sweep to the areas that
            // actually get depleted.
            float rate = ZoneRates.MultiplierFor(zone, cfg);
            if (rate <= ZoneRates.Excluded) { return ZoneWork.None; }

            if (LocationResetState.TryGetZone(zone, out LocationResetState.ZoneRecord record) == false) {
                return cfg.StampOnFirstSight ? ZoneWork.FirstSight : ZoneWork.Due;
            }

            // A pending retry replaces the interval floor rather than stacking with it. This is the
            // one case where a zone is deliberately due SOONER than MinIntervalSeconds: it was
            // blocked by something transient and we want another look in minutes, not a full cycle.
            if (record.RetryAt > 0L) {
                return cfg.Now >= record.RetryAt ? ZoneWork.Due : ZoneWork.None;
            }

            long elapsed = cfg.Now - record.ZoneStamp;
            // Scaling the global floor rather than leaving it fixed is what makes the rates real: a
            // biome at 0.25 has to clear a quarter of the floor to be considered, or it would sit
            // behind the unscaled gate and never come due early.
            if (elapsed < ZoneRates.ScaleSeconds(cfg.MinIntervalSeconds, rate)) { return ZoneWork.None; }
            return ZoneWork.Due;
        }

        private IEnumerator ProcessZone(Vector2s zone, LocationResetConfigSnapshot cfg, ZoneWork work, bool allowSlow, System.Action<bool> onSlowUsed) {
            // First sight is pure bookkeeping and fires once for every zone in the world, so it is
            // deliberately kept out of the chunk log; a fresh world would otherwise write ~84k records
            // that say nothing was reset.
            if (work == ZoneWork.FirstSight) {
                LocationResetState.StampZone(zone);
                ZoneProtectionScan.RecordBaseline(zone);
                FirstSightZones++;
                LastAction = $"stamped new zone {zone.x},{zone.y}";
                Logger.LogLocationReset($"Zone {zone.x},{zone.y}: first sight, baseline recorded, no reset.");
                yield break;
            }

            ZoneResetReport report = ZoneResetReport.For(zone, false);
            report.RateMultiplier = ZoneRates.MultiplierFor(zone, cfg);
            report.RateDescription = ZoneRates.Describe(zone, cfg);
            List<int> refreshedTimers = null;
            // finally rather than an emit at each exit: every path through this method produces a
            // record, including the ones that decide to do nothing.
            try {
                // A chunk this process already has loaded -- a listen-server host standing nearby, or
                // the area around a dedicated server's own origin -- is live in the scene, and the
                // poke-load and release this sweep relies on would tear it out from under whoever has
                // it. Nothing here can be worked on, so it waits like an occupied chunk always has.
                if (ZoneLoader.IsLive(zone)) {
                    PlayerBlockedZones++;
                    report.SkipReason = "zone is already loaded";
                    Settle(zone, cfg, report, playerHold: true, zoneOpen: false, locationRan: false);
                    yield break;
                }

                // A location seen for the first time has its clock started here, with one ZDO write,
                // rather than by loading the whole zone just to write it -- and whatever is holding
                // the chunk back, so the clock starts the first time the sweep looks.
                ResetTargets.StampFirstSightLocation(zone, cfg, report);

                // Two gates, for two kinds of content.
                //
                // The chunk gate is the one every tier used to share, and now decides only the
                // in-place refresh and the vegetation replay: nobody within PlayerSafeRadius of the
                // chunk, and no blocking player property in or near it.
                string zoneHeld = null;
                bool zoneHeldByPlayer = false;
                if (PlayersNearby(zone, cfg.PlayerSafeRadius)) {
                    zoneHeld = $"player within {cfg.PlayerSafeRadius:0}m";
                    zoneHeldByPlayer = true;
                    PlayerBlockedZones++;
                } else {
                    // Judged against the zone's own governing entries rather than bare Defaults, so a
                    // reset group's Protection overrides -- "player builds do not block ore resets" --
                    // decide blocking for chunks holding that group's content.
                    ZoneProtectionScan.ProtectionResult protection =
                        ZoneProtectionScan.ScanZone(zone, ZoneProtectionScan.GoverningEntries(zone), true);
                    if (protection.Blocked) {
                        zoneHeld = ZoneProtectionScan.DescribeBlock(protection);
                        ProtectionBlockedZones++;
                    }
                }
                bool zoneOpen = zoneHeld == null;
                report.ZoneHeldReason = zoneHeld;

                // The location gate judges the location on its own ground -- see LocationGate. A
                // dungeon held back at the surface still gets its interior rebuilt.
                LocationGate.Verdict location = LocationGate.Evaluate(zone, cfg, false, report.RateMultiplier);
                bool playerHold = zoneHeldByPlayer;
                if (location.Held) {
                    if (location.Transient) { LocationsHeldByPlayers++; playerHold = true; } else { LocationsHeldByBuilds++; }
                    // Recorded now, because the slow lane may not run. If it does, for vegetation, it
                    // reaches the same verdict and records it again.
                    report.GroupName = location.GroupName;
                    report.LocationHeldReason = location.Reason;
                    report.LocationHeldTransient = location.Transient;
                    report.RecordLocation(location.Name, ZoneResetReport.LocationOutcome.Held);
                }

                // ---- Fast lane: pure ZDO refresh, no loading ----
                if (zoneOpen) {
                    FastLaneZones++;
                    refreshedTimers = ResetTargets.RefreshZoneInPlace(zone, cfg, false, report);
                }

                // ---- Slow lane: only if something was destroyed here, or a location may be reset ----
                bool vegetationDue = zoneOpen && NeedsVegetation(zone, report.RateMultiplier);
                bool locationWork = location.Scope != LocationGate.Scope.None;
                bool needsSlow = allowSlow && (vegetationDue || locationWork);
                if (needsSlow == false) {
                    onSlowUsed?.Invoke(false);
                    report.Detail(allowSlow == false && (vegetationDue || locationWork)
                        ? "regeneration skipped - slow lane budget spent for this tick"
                        : "no regeneration needed - nothing tracked is missing and no location may be reset");
                    Settle(zone, cfg, report, playerHold, zoneOpen, locationRan: false);
                    yield break;
                }

                SlowLaneZones++;
                onSlowUsed?.Invoke(true);
                bool succeeded = false;
                ResetTargets.ZoneScope scope = new ResetTargets.ZoneScope() { Vegetation = zoneOpen, Location = location };
                yield return ResetTargets.RegenerateZone(zone, cfg, false, report, scope, (ok) => { succeeded = ok; });

                if (succeeded == false) {
                    // RegenerateZone owns the deferral decision on every one of its failure paths --
                    // a short retry for a load timeout, a backoff for anything else. Settling here
                    // would overwrite whichever it chose, so leave the zone alone.
                    report.SkipReason = report.SkipReason ?? "reset did not complete";
                    yield break;
                }

                // The verdict taken right before the clear is the one that counts: a player who walked
                // into the dungeon while the zone loaded turns this pass into a short retry. So does a
                // location whose assets were still loading when the wait ran out: they finish in the
                // background, and the retry finds them in.
                bool transientHold = report.LocationHeldTransient
                    && (report.LocationResult == ZoneResetReport.LocationOutcome.Held
                        || report.LocationResult == ZoneResetReport.LocationOutcome.AssetsNotLoaded);
                if (transientHold) { playerHold = true; }
                if (report.LocationResult == ZoneResetReport.LocationOutcome.InteriorRebuilt) { InteriorOnlyResets++; }

                // Only when the vegetation tier was allowed to run. A chunk held back re-recording its
                // census would write a loss the pass was not allowed to restore in as the new
                // baseline, and forget it for good -- LossStillOwed only protects losses whose timer
                // was still running. cfg.Now predates every stamp this pass wrote, which is how
                // RecordBaseline tells a loss the pass skipped as not due from one it just regrew.
                if (zoneOpen) { ZoneProtectionScan.RecordBaseline(zone, cfg.Now, report.RateMultiplier); }
                Settle(zone, cfg, report, playerHold, zoneOpen, LocationRan(report));
            } finally {
                // After the slow lane, on every way out of it: a failed or skipped regeneration does
                // not undo the in-place writes. Never earlier -- see StampRefreshedTimers.
                ResetTargets.StampRefreshedTimers(zone, refreshedTimers);
                EmitZoneReport(report);
            }
        }

        // Whether the location tier did its work for this cycle, which is what decides whether a chunk
        // whose vegetation was held back is stamped or backed off.
        private static bool LocationRan(ZoneResetReport report) {
            switch (report.LocationResult) {
                case ZoneResetReport.LocationOutcome.Rebuilt:
                case ZoneResetReport.LocationOutcome.InteriorRebuilt:
                case ZoneResetReport.LocationOutcome.TerrainOnly:
                case ZoneResetReport.LocationOutcome.InteriorPreserved:
                    return true;
                default:
                    return false;
            }
        }

        // How a worked chunk is left for next time. Every exit of ProcessZone that did not hand the
        // decision to RegenerateZone comes through here, so a hold can never be lost by an early return.
        //
        //   a player held anything back  -> a short retry while the budget lasts, then a cycle. A
        //                                   player passing through should not cost a whole cycle.
        //   nothing ran, protection held -> backed off a full cycle. A structure does not move in
        //                                   fifteen minutes, and the scan is the expensive part.
        //   otherwise                    -> stamped as examined.
        private static void Settle(Vector2s zone, LocationResetConfigSnapshot cfg, ZoneResetReport report,
                                   bool playerHold, bool zoneOpen, bool locationRan) {
            if (playerHold) {
                if (LocationResetState.TryScheduleRetry(zone, out int attempt, out float delay)) {
                    RetriedZones++;
                    report.Deferral = $"retry {attempt}/{LocationResetState.MaxTransientRetries} in {delay / 60f:0.#} min";
                } else {
                    RetriesExhaustedZones++;
                    // Clears the retry state as well, so the next cycle starts with a full budget.
                    LocationResetState.BackoffZone(zone, 300f);
                    report.Deferral = $"{LocationResetState.MaxTransientRetries} retries spent, deferred to the next cycle";
                }
            } else if (zoneOpen == false && locationRan == false) {
                LocationResetState.BackoffZone(zone, ZoneRates.ScaleSeconds(cfg.MinIntervalSeconds, report.RateMultiplier));
            } else {
                LocationResetState.StampZone(zone);
            }

            // A chunk where nothing at all happened reads as a skip, exactly as it did when one gate
            // held everything back; the chunk-gate reason is then the skip reason rather than a note.
            if (report.DidAnything == false && string.IsNullOrEmpty(report.SkipReason) && string.IsNullOrEmpty(report.ZoneHeldReason) == false) {
                report.SkipReason = report.ZoneHeldReason;
                report.ZoneHeldReason = null;
            }
        }

        // One record per worked chunk: to the dedicated Location Reset log always, and to the BepInEx
        // log only when the detail flag is on, since the sweep runs continuously.
        private static void EmitZoneReport(ZoneResetReport report) {
            ObjectsProtectedByMod += report.ObjectsProtectedByMod;
            string record = report.ToRecord();
            LocationResetLog.Record(record, "sweep");
            Logger.LogLocationReset(record);
            LastAction = report.ToSummaryLine();
        }

        // Does this zone's vegetation need the expensive poke-load path? A tracked prefab's live count
        // has fallen below its recorded baseline and its timer is due. This is the gate that keeps the
        // majority of a world out of the expensive path. Locations are LocationGate's question.
        private bool NeedsVegetation(Vector2s zone, float rate) {
            if (LocationResetData.VegetationByPrefabHash.Count == 0) { return false; }
            Dictionary<int, ushort> live = ZoneProtectionScan.CensusZone(zone);

            float distance = ZoneRates.DistanceFor(zone);
            foreach (KeyValuePair<int, LocationResetData.ResolvedResetEntry> tracked in LocationResetData.VegetationByPrefabHash) {
                LocationResetData.ResolvedResetEntry entry = tracked.Value.ForDistance(distance);
                if (entry.Enabled == false) { continue; }
                if (LocationResetState.TryGetEntry(zone, tracked.Key, out LocationResetState.EntryRecord record) == false) { continue; }
                if (record.Baseline == 0) { continue; }
                if (entry.IsDue(record.Stamp, LocationResetState.Now, rate) == false) { continue; }

                live.TryGetValue(tracked.Key, out ushort present);
                if (present < record.Baseline) { return true; }
            }
            return false;
        }

        // internal rather than private: the Safe path of a manual reset polls on exactly this
        // question, and re-implementing it there would let the two definitions of "somebody is
        // standing here" drift apart.
        internal static bool PlayersNearby(Vector2s zone, float radius) {
            if (ZNet.instance == null) { return false; }
            Vector3 center = ZoneSystem.GetZonePos(zone);
            float sqr = radius * radius;

            // Each peer's own reference position, NOT ZNet.m_players. UpdatePlayerList only copies a
            // position into PlayerInfo when the player shares it on the map and leaves everyone else
            // at the origin, so a player who hid their position was invisible here. On a dedicated
            // server the caller's IsZoneLoaded check does not cover for that either: the server only
            // creates local zones around its own reference point, never around a peer's. m_refPos
            // arrives from every client whether or not it is public. Live list, so no copy per call.
            List<ZNetPeer> peers = ZNet.instance.m_peers;
            if (peers != null) {
                for (int i = 0; i < peers.Count; i++) {
                    ZNetPeer peer = peers[i];
                    // A peer still handshaking has not sent a position; its m_refPos is the origin.
                    if (peer == null || peer.IsReady() == false) { continue; }
                    if (WithinXZ(peer.m_refPos, center, sqr)) { return true; }
                }
            }

            // A listen-server host is not a peer of its own server. The zones around them are loaded,
            // which the caller's IsZoneLoaded check catches, but the safe radius reaches well past
            // the loaded area.
            Player host = Player.m_localPlayer;
            if (host != null && WithinXZ(host.transform.position, center, sqr)) { return true; }
            return false;
        }

        private static bool WithinXZ(Vector3 position, Vector3 center, float sqrRadius) {
            float dx = position.x - center.x;
            float dz = position.z - center.z;
            return (dx * dx) + (dz * dz) <= sqrRadius;
        }
    }

    // Immutable per-tick view of the settings, so a config reload mid-sweep cannot change the rules
    // halfway through a zone.
    internal class LocationResetConfigSnapshot {
        internal bool AnythingEnabled;
        // Wall clock captured once per tick. Calling DateTimeOffset.UtcNow per zone would cost more
        // than the due check itself across a full-world lap.
        internal long Now;
        internal bool StampOnFirstSight;
        internal float PlayerSafeRadius;
        internal float LocationPlayerRadius;
        internal float MaxZoneLoadWaitSeconds;
        internal long MinIntervalSeconds;
        internal long DefaultIntervalSeconds;
        // Set when Defaults carries a ResetSchedule instead of ResetHours. Only the fallback path in
        // ResetTargets.RefreshTimerElapsed needs it; every configured target resolves its own schedule.
        internal CronSchedule DefaultSchedule;
        internal int MaxZonesPerSecondFastLane;
        internal int MaxZonesPerSecondSlowLane;
        internal float AdaptiveBackoffFrameMs;
        internal int ZdoGrowthTolerance;
        internal bool RefreshPickables;
        internal bool RefreshMineRocks;
        internal bool RefreshContainerLoot;
        // Rate targeting, captured by reference. Snapshotting them keeps a mid-sweep yaml reload from
        // resetting one chunk under two different rates.
        internal Dictionary<Heightmap.Biome, float> BiomeRates;
        internal List<LocationResetBand> DistanceBands;
        // False when every configured rate is 1.0, letting the per-chunk lookup skip its work
        // entirely. Computed here rather than per chunk because Capture runs once per tick.
        internal bool RatesActive;

        // ---- request scope ----
        //
        // These two are NOT configuration. They are set only by a targeted reset -- the API's
        // "reset this named location" call and sls-loc-reset-named -- and Capture leaves them unset,
        // so every background sweep tick and every sls-loc-reset behaves exactly as before.
        //
        // They live here rather than as parameters because this object is already the immutable
        // per-pass view threaded through RegenerateZone, RegenerateLocation, RefreshZoneInPlace and
        // the vegetation tiers. Adding a parameter to each of those would touch every call site in
        // the subsystem to express something all of them can already reach.

        // Restrict this pass to one prefab. 0 = no restriction.
        internal int TargetPrefabHash;

        // An ad-hoc resolution for a named request against a location the config does not cover.
        //
        // Without this, a targeted reset would inherit the background sweep's answer for an
        // unconfigured location -- NotConfigured -- which is right for a sweep deciding what to do
        // on its own and wrong for a caller who named the location outright. Built through the same
        // Resolve path as any other entry, so terrain and protection behave identically.
        internal LocationResetData.ResolvedResetEntry TargetOverride;

        internal static LocationResetConfigSnapshot Capture() {
            LocationResetConfiguration cfg = LocationResetData.SLE_LocationReset_Settings;
            LocationResetConfigSnapshot snap = new LocationResetConfigSnapshot();

            snap.Now = LocationResetState.Now;
            snap.StampOnFirstSight = cfg.StampOnFirstSight;
            snap.PlayerSafeRadius = cfg.PlayerSafeRadius;
            snap.LocationPlayerRadius = System.Math.Max(0f, cfg.LocationPlayerRadius);
            snap.MaxZoneLoadWaitSeconds = cfg.MaxZoneLoadWaitSeconds;
            snap.MinIntervalSeconds = (long)LocationResetData.MinEnabledIntervalSeconds;
            snap.DefaultIntervalSeconds = (long)(cfg.Defaults.ResetHours * 3600f);
            snap.DefaultSchedule = LocationResetData.DefaultSchedule;
            // Both sections are omitted from the generated config, so read them through the
            // accessors rather than off cfg -- they are null on any file that never mentioned them.
            LocationResetThroughput throughput = LocationResetData.Throughput;
            LocationResetInPlace inPlace = LocationResetData.InPlaceRefresh;
            snap.MaxZonesPerSecondFastLane = throughput.MaxZonesPerSecondFastLane;
            snap.MaxZonesPerSecondSlowLane = throughput.MaxZonesPerSecondSlowLane;
            snap.AdaptiveBackoffFrameMs = throughput.AdaptiveBackoffFrameMs;
            snap.ZdoGrowthTolerance = throughput.ZdoGrowthTolerance;
            snap.RefreshPickables = inPlace.Pickables;
            snap.RefreshMineRocks = inPlace.MineRocks;
            snap.RefreshContainerLoot = inPlace.ContainerDefaultLoot;
            snap.BiomeRates = cfg.BiomeRates;
            snap.DistanceBands = cfg.DistanceBands;
            snap.RatesActive = AnyRateActive(cfg);

            bool anyLocation = false;
            foreach (KeyValuePair<int, LocationResetData.ResolvedResetEntry> kvp in LocationResetData.LocationsByHash) {
                if (kvp.Value.Enabled) { anyLocation = true; break; }
            }
            bool anyVegetation = false;
            foreach (KeyValuePair<int, LocationResetData.ResolvedResetEntry> kvp in LocationResetData.VegetationByPrefabHash) {
                if (kvp.Value.Enabled) { anyVegetation = true; break; }
            }
            // The in-place refresh tiers are useful on their own even with no regeneration targets.
            snap.AnythingEnabled = anyLocation || anyVegetation
                || snap.RefreshPickables || snap.RefreshMineRocks || snap.RefreshContainerLoot;

            // With no per-entry timers enabled the minimum collapses to zero, which would make every
            // zone permanently due and spin the cursor over the whole world every tick. Fall back to
            // the default interval so an in-place-refresh-only setup still paces itself.
            if (snap.MinIntervalSeconds <= 0 && snap.DefaultSchedule != null) {
                snap.MinIntervalSeconds = snap.DefaultSchedule.MinGapSeconds;
            }
            if (snap.MinIntervalSeconds <= 0) { snap.MinIntervalSeconds = snap.DefaultIntervalSeconds; }
            if (snap.MinIntervalSeconds <= 0) { snap.MinIntervalSeconds = 3600; }

            return snap;
        }

        // A config that lists every biome at 1.0 -- which is exactly what the generated default file
        // contains -- is targeting nothing, and should cost nothing.
        private static bool AnyRateActive(LocationResetConfiguration cfg) {
            if (cfg.BiomeRates != null) {
                foreach (KeyValuePair<Heightmap.Biome, float> kvp in cfg.BiomeRates) {
                    if (BiomeRegistry.Resolve(kvp.Key, out _) && Mathf.Approximately(kvp.Value, 1f) == false) { return true; }
                }
            }
            if (cfg.DistanceBands != null) {
                foreach (LocationResetBand band in cfg.DistanceBands) {
                    if (band != null && Mathf.Approximately(band.Multiplier, 1f) == false) { return true; }
                }
            }
            return false;
        }
    }
}
