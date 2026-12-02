using StarLevelSystem.common;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace StarLevelSystem.modules.LocationReset {
    // What happened to one chunk during one pass.
    //
    // The reset tiers used to each log their own line, which meant a zone's story was scattered across
    // the log and the negative cases -- the location whose timer was not due, the vegetation entry with
    // nothing missing -- were never recorded at all. Instead every tier now fills in this accumulator
    // and the driver emits a single record for the zone.
    //
    // One instance is allocated per zone that actually reaches ProcessZone with work to consider, never
    // for the tens of thousands filtered out by EvaluateZone each lap. Details is only built when the
    // detail flag is on, so the string work stays off the hot path.
    internal class ZoneResetReport {

        internal enum LocationOutcome {
            // The zone holds no location, or none this config tracks.
            None = 0,
            Rebuilt,
            TerrainOnly,
            NotDue,
            FirstSightStamped,
            Disabled,
            HardBlocked,
            NoProxy,
            // ResetInterior is off and this location has one, so it was left entirely alone.
            InteriorPreserved,
            // ZoneSystem has a LocationInstance for this chunk but it carries no ZoneLocation, so
            // there is nothing to identify or rebuild. Abnormal, and silent until now.
            NoInstance,
            // The chunk holds a location this world knows by name, but no reset group or Locations
            // entry resolved for it. Recorded rather than left to the detail flag: "nothing reset"
            // reads as "there is nothing here", which is the opposite of what this means.
            NotConfigured,
            // A targeted reset asked for a different location by name, and this chunk happens to
            // hold another one. Not a problem, and distinct from every other skip here: nothing is
            // wrong with the location, it simply was not what was asked for.
            NotTargeted,
            // The world catalogue the clear judges vegetation against was not built yet, so the clear
            // refused rather than fall back to destroying every tree in the radius. Transient by
            // definition -- the next pass after ZoneSystem.Start finds it ready.
            CatalogNotReady,
            // A dungeon whose interior was rebuilt while its surface was left exactly as it was,
            // because something around the entrance held the surface back. LocationHeldReason says what.
            InteriorRebuilt,
            // Due, but held back by a player or by blocking player property in or around it, so
            // nothing was touched. LocationHeldReason says what, LocationHeldTransient whether it is
            // worth a short retry.
            Held,
            // Due, but its prefab or one of its dungeon rooms was not loaded, so nothing was touched
            // rather than rebuild it without them. LocationHeldReason names what was missing, and
            // LocationHeldTransient whether it is still loading (a short retry) or failed (a fault).
            AssetsNotLoaded,
        }

        internal Vector2s Zone;
        internal Vector3 Center;
        internal Heightmap.Biome Biome;
        // Came from sls-loc-reset rather than the background sweep.
        internal bool Forced;
        internal bool Verbose;
        // The zone was already live and we worked on it in place instead of poke-loading it.
        internal bool ZoneAdopted;

        // Why the chunk was skipped, or why an attempt did not complete. Usually set when nothing was
        // attempted, but a slow-lane attempt that fails part-way sets it alongside whatever counters it
        // had already filled, and ToRecord reports that pairing as "incomplete".
        internal string SkipReason;

        // Combined biome x band rate applied to every timer in this chunk. 1 = unmodified,
        // ZoneRates.Excluded = the sweep will never touch this chunk. Forced resets leave it at 1,
        // since force bypasses timers and these rates are timers.
        internal float RateMultiplier = 1f;
        // Pre-rendered biome/band/rate text, so the log can show WHY a chunk is on the schedule it is.
        internal string RateDescription;

        // Player-placed prefabs on the ignore list that were destroyed here.
        internal int IgnoredPiecesCleared;
        // Terrain vertices and modifiers actually reverted. Reported separately so "0 undone" is
        // distinguishable from "the terrain pass never ran", which is exactly the failure mode that
        // hid terrain resets not working on unloaded chunks.
        internal int TerrainModificationsUndone;
        // Effective terrain reset radius actually used, after the extra radius and its clamp.
        internal float TerrainRadius;
        // Spawners found by walking the location's own layout rather than by the radius sweep, i.e.
        // ones sitting outside the location's declared radius. Reported separately because a non-zero
        // count is the targeted pass earning its keep.
        internal int SpawnersRemoved;
        // World-generated vegetation standing inside the location's radius that the clear left alone.
        // Reported because it is the whole point of the guard: before it, this count was silently
        // folded into LocationCleared and every one of those trees was gone for good.
        internal int VegetationPreserved;
        // Objects the clear took because they carry this location's ownership stamp, wherever they
        // stood. Split out from LocationCleared because it measures the opposite thing to
        // VegetationPreserved: content the old radius rule MISSED, chiefly CampRadial perimeter
        // sections placed at a radius DungeonGenerator chose rather than the declared exterior one.
        internal int OwnedCleared;
        // Creatures taken because a doomed spawner made them, found through the SLS spawner link
        // rather than through vanilla's one-per-ZDO connection. Non-zero means a SpawnArea nest --
        // greydwarf, bone pile, EvilHeart -- had its creatures collected, which vanilla records
        // nothing for and this reset therefore used to leave standing forever.
        internal int LinkedCreaturesRemoved;
        // Survivors the new rules spared that the rebuild then re-placed on the same spot. The spared
        // copy is the one destroyed; see RejectSparedDuplicates. A non-zero count is the safety net
        // working -- a count that is the SAME non-zero number every cycle is not, and means something
        // is being spared and re-placed rather than matched.
        internal int SparedDuplicatesRemoved;
        // Objects skipped because they carry a DIFFERENT location's stamp. Two locations' 3x3 blocks
        // overlap routinely, and a neighbour's content is never this reset's to destroy -- it cannot
        // rebuild it, so destroying it loses it for good.
        internal int ForeignOwnedSkipped;
        // Objects left exactly as they were because another mod keeps them: its area or object protection, or a creature
        // whose spawn rules it took over. Counted once each, however many tiers reached them.
        internal int ObjectsProtectedByMod;
        private HashSet<ZDO> keptByMod;

        // Tier 1, split by family so a record shows which kind of content came back.
        internal int PickablesRefreshed, PickablesNotDue;
        internal int MineRocksRefreshed, MineRocksNotDue;
        internal int ContainersRefreshed, ContainersNotDue;

        // Tier 2. VegetationDuplicatesRejected is the replayed nodes that landed on something still
        // standing and were dropped again; a non-zero count here is the system working, not failing.
        // VegetationNotMissing is the rest of the replay's surplus: nodes standing nowhere, but in a
        // sector the census says is not short of their prefab, so keeping them would only grow it.
        internal int VegetationEntriesReset, VegetationEntriesSkipped, VegetationObjects;
        internal int VegetationDuplicatesRejected, VegetationNotMissing;

        // Reset group the location's timer came from, so the log answers "why is this on a 48h
        // timer" and shows when a distance-scoped group took over.
        internal string GroupName;

        // Tier 3
        internal string LocationName;
        internal LocationOutcome LocationResult = LocationOutcome.None;
        // Objects destroyed by the clear, or terrain modifications undone in TerrainOnly mode.
        internal int LocationCleared;
        internal int LocationSpawned;
        // Errors Unity logged while the location respawned, and the first line of the first. Unity
        // only logs an exception thrown from a component's Awake, so the spawn still completes and
        // these are the one sign that part of the location did not initialise.
        internal int SpawnErrors;
        internal string FirstSpawnError;
        // Why the location (or, for InteriorRebuilt, its surface) was held back, or for AssetsNotLoaded
        // what did not load, and whether that is a player who will move on -- the sweep retries those
        // within minutes instead of a full cycle.
        internal string LocationHeldReason;
        internal bool LocationHeldTransient;
        // Interior-only rebuilds: copies of the surface that the rebuild laid down and that were
        // destroyed again straight away, because the surface they belong to was left standing.
        internal int SurfaceDiscarded;
        // Why the in-place refresh and vegetation tiers were held back in this chunk while its
        // location was still worked on. Kept apart from SkipReason, which reads as "incomplete" next
        // to work that did happen.
        internal string ZoneHeldReason;
        // When the chunk will be looked at again, for a chunk that was deferred rather than stamped:
        // "retry 1/2 in 5 min". Appended to whichever line the record ends up as.
        internal string Deferral;
        // Keyed entrances (Sunken Crypt gate, Queen's citadel door) forced back to state 0 after the
        // rebuild. A faithful clear+respawn leaves a fresh, already-sealed door, so anything above 0
        // means a stale one outlived the clear -- which is exactly what this counter is for.
        internal int DoorsSealed;

        // Surface objects a full location rebuild put back beyond what the location still had: its
        // fresh copy less the objects carrying its stamp beforehand. What the location was missing,
        // in other words, and so growth the rebuild is entitled to.
        internal int LocationOwed;

        // Block ZDO totals either side of a regeneration. A faithful restore grows them by exactly
        // what was missing and came back (ZdoOwed); anything past that is drift. Interior is tracked
        // apart from the surface because a regenerated dungeon legitimately comes back with a
        // different room layout, so its delta is reported but never treated as drift.
        internal int ZdoBefore, ZdoAfter;
        internal int ZdoInteriorBefore, ZdoInteriorAfter;
        internal bool ZdoCounted;

        // Growth this pass was entitled to: the vegetation it kept, which RegrowthBudget never lets
        // past what the census said was missing, plus LocationOwed.
        internal int ZdoOwed {
            get { return VegetationObjects + LocationOwed; }
        }

        // Growth past what was owed. Never negative: a reset that also cleared litter or strays
        // shrinks the block legitimately, and that must not offset a leak elsewhere in the count.
        // Always 0 for an adopted zone, which is live -- creatures spawn and items drop between the
        // two samples -- so its count says nothing about the reset.
        internal int ZdoDrift {
            get {
                if (ZdoCounted == false || ZoneAdopted) { return 0; }
                return Mathf.Max(0, (ZdoAfter - ZdoBefore) - ZdoOwed);
            }
        }

        private List<string> details;

        internal static ZoneResetReport For(Vector2s zone, bool forced) {
            ZoneResetReport report = new ZoneResetReport();
            report.Zone = zone;
            report.Center = ZoneSystem.GetZonePos(zone);
            // GetBiome reads world generation directly, so this works for a zone that was never loaded.
            report.Biome = BiomeLookup.World(report.Center);
            report.Forced = forced;
            report.Verbose = ValConfig.EnableDebugLocationResetDetails.Value;
            return report;
        }

        // Per-entry breakdown. A no-op unless the detail flag is on, so callers can hand it interpolated
        // strings without paying for them in the common case -- but only inside an `if (Verbose)` guard
        // when building the string itself is expensive.
        internal void Detail(string line) {
            if (Verbose == false || line == null) { return; }
            if (details == null) { details = new List<string>(); }
            details.Add(line);
        }

        internal bool DidAnything {
            get {
                return PickablesRefreshed > 0 || MineRocksRefreshed > 0 || ContainersRefreshed > 0
                    || VegetationObjects > 0 || IgnoredPiecesCleared > 0 || TerrainModificationsUndone > 0
                    || DoorsSealed > 0
                    || LocationResult == LocationOutcome.Rebuilt
                    || LocationResult == LocationOutcome.InteriorRebuilt
                    || LocationResult == LocationOutcome.TerrainOnly;
            }
        }

        internal void RecordLocation(string name, LocationOutcome outcome) {
            LocationName = name;
            LocationResult = outcome;
        }

        internal bool HasKept(ZDO zdo) {
            return keptByMod != null && keptByMod.Contains(zdo);
        }

        internal void RecordKept(ZDO zdo) {
            if (keptByMod == null) { keptByMod = new HashSet<ZDO>(); }
            if (keptByMod.Add(zdo)) { ObjectsProtectedByMod++; }
        }

        // "Zone -12,34 @ x=-768 z=2176 (BlackForest, band 0m-3000m, rate x0.25)"
        private string Where() {
            string context = string.IsNullOrEmpty(RateDescription) ? Biome.ToString() : RateDescription;
            return $"Zone {Zone.x},{Zone.y} @ x={Center.x:0} z={Center.z:0} ({context})";
        }

        internal string ToSummaryLine() {
            List<string> parts = new List<string>();

            // Work reported first even when something later went wrong: a zone whose pickables came
            // back but whose regeneration timed out did do something, and hiding that behind the
            // failure would misreport it.
            if (DidAnything) {
                List<string> inPlace = new List<string>();
                if (PickablesRefreshed > 0) { inPlace.Add($"pickables {PickablesRefreshed}"); }
                if (MineRocksRefreshed > 0) { inPlace.Add($"minerock {MineRocksRefreshed}"); }
                if (ContainersRefreshed > 0) { inPlace.Add($"containers {ContainersRefreshed}"); }
                if (inPlace.Count > 0) { parts.Add("refreshed " + string.Join(", ", inPlace)); }

                if (VegetationObjects > 0 || VegetationDuplicatesRejected > 0 || VegetationNotMissing > 0) {
                    List<string> dropped = new List<string>();
                    if (VegetationDuplicatesRejected > 0) { dropped.Add($"{VegetationDuplicatesRejected} duplicates rejected"); }
                    if (VegetationNotMissing > 0) { dropped.Add($"{VegetationNotMissing} not missing"); }
                    string rejected = dropped.Count > 0 ? $" ({string.Join(", ", dropped)})" : "";
                    parts.Add($"vegetation {VegetationObjects} objects across {VegetationEntriesReset} entries{rejected}");
                }
                if (IgnoredPiecesCleared > 0) { parts.Add($"cleared {IgnoredPiecesCleared} ignored pieces"); }
                if (TerrainModificationsUndone > 0) { parts.Add($"terrain {TerrainModificationsUndone} reverted"); }
                parts.Add(DescribeLocation());
                parts.Add(DescribeKeptByMod());
                if (ZdoCounted) {
                    // Owed and drift only when non-zero, so the common "nothing came back" line keeps
                    // its old shape and a drifting chunk stands out.
                    string owed = ZdoOwed > 0 ? $", {ZdoOwed} restored" : "";
                    string drift = ZdoDrift > 0 ? $", {ZdoDrift} unexplained" : "";
                    parts.Add($"ZDO {ZdoBefore}->{ZdoAfter}{owed}{drift}");
                }
                // Only when there is an interior to talk about; most chunks have none.
                if (ZdoCounted && (ZdoInteriorBefore > 0 || ZdoInteriorAfter > 0)) {
                    parts.Add($"interior {ZdoInteriorBefore}->{ZdoInteriorAfter}");
                }
                if (ZoneAdopted) { parts.Add("adopted while loaded"); }
                if (string.IsNullOrEmpty(ZoneHeldReason) == false) { parts.Add($"refresh and vegetation held: {ZoneHeldReason}"); }
                if (string.IsNullOrEmpty(SkipReason) == false) { parts.Add($"incomplete: {SkipReason}"); }
                parts.RemoveAll(string.IsNullOrEmpty);
                return $"{Where()} reset: {string.Join(" | ", parts)}{DescribeDeferral()}";
            }

            if (string.IsNullOrEmpty(SkipReason) == false) {
                // A held location is worth naming even on a skip line: "this chunk is protected" and
                // "this chunk is protected, and its crypt is waiting on a player inside" are different.
                string held = LocationResult == LocationOutcome.Held ? $" | {DescribeLocation()}" : "";
                return $"{Where()} skipped: {SkipReason}{held}{DescribeDeferral()}";
            }

            // Nothing came back. Say why, so an admin can tell "protected" from "not due yet" from
            // "nothing here is configured".
            string locationNote = DescribeLocation();
            if (string.IsNullOrEmpty(locationNote) == false) { parts.Add(locationNote); }
            if (ObjectsProtectedByMod > 0) { parts.Add(DescribeKeptByMod()); }
            if (string.IsNullOrEmpty(ZoneHeldReason) == false) { parts.Add($"refresh and vegetation held: {ZoneHeldReason}"); }
            if (VegetationEntriesSkipped > 0) { parts.Add($"{VegetationEntriesSkipped} vegetation entries not due"); }
            int notDue = PickablesNotDue + MineRocksNotDue + ContainersNotDue;
            if (notDue > 0) { parts.Add($"{notDue} in-place targets not due"); }
            if (parts.Count == 0) { parts.Add("no configured targets in this chunk"); }
            return $"{Where()} nothing reset: {string.Join(", ", parts)}{DescribeDeferral()}";
        }

        private string DescribeLocation() {
            if (LocationResult == LocationOutcome.None) { return ""; }
            string name = string.IsNullOrEmpty(LocationName) ? "?" : LocationName;
            if (string.IsNullOrEmpty(GroupName) == false) { name = $"{name}' via group '{GroupName}"; }
            switch (LocationResult) {
                case LocationOutcome.Rebuilt:
                    return $"location '{name}' rebuilt ({DescribeRebuild()}{DescribeTerrain()}){DescribeSpawnErrors()}";
                case LocationOutcome.InteriorRebuilt:
                    string discarded = SurfaceDiscarded > 0 ? $", {SurfaceDiscarded} surface copies dropped" : "";
                    return $"location '{name}' interior rebuilt, surface left as it was ({LocationHeldReason}) " +
                        $"({DescribeRebuild()}{discarded}){DescribeSpawnErrors()}";
                case LocationOutcome.Held:
                    return $"location '{name}' held: {LocationHeldReason}";
                case LocationOutcome.TerrainOnly:
                    return $"location '{name}' terrain-only ({LocationCleared} modifications undone{DescribeTerrain()})";
                case LocationOutcome.NotDue:
                    return $"location '{name}' not due";
                case LocationOutcome.FirstSightStamped:
                    return $"location '{name}' first sight, stamped";
                case LocationOutcome.Disabled:
                    return $"location '{name}' not enabled";
                case LocationOutcome.HardBlocked:
                    return $"location '{name}' can never be reset";
                case LocationOutcome.NoProxy:
                    return $"location '{name}' has no proxy to time from";
                case LocationOutcome.InteriorPreserved:
                    return $"location '{name}' left alone (ResetInterior off; its interior would be rebuilt regardless)";
                case LocationOutcome.NoInstance:
                    return "this chunk's location instance carries no location definition";
                case LocationOutcome.NotConfigured:
                    return $"location '{name}' is not in the reset configuration (no group or Locations entry matched it)";
                case LocationOutcome.NotTargeted:
                    return $"location '{name}' is not the one this reset was aimed at";
                case LocationOutcome.CatalogNotReady:
                    return $"location '{name}' left alone: the world catalogue is not indexed yet";
                case LocationOutcome.AssetsNotLoaded:
                    return $"location '{name}' not rebuilt: {LocationHeldReason}";
                default:
                    return "";
            }
        }

        // The clear and respawn counts both kinds of rebuild share.
        private string DescribeRebuild() {
            string strays = SpawnersRemoved > 0 ? $", +{SpawnersRemoved} stray spawners" : "";
            string resealed = DoorsSealed > 0 ? $", resealed {DoorsSealed}" : "";
            // Split out rather than folded into the cleared count, because they answer the two
            // questions an admin actually has about this change: did it stop eating the
            // surroundings, and is it still collecting the location's own content.
            string owned = OwnedCleared > 0 ? $" of which {OwnedCleared} stamped" : "";
            string linked = LinkedCreaturesRemoved > 0 ? $", +{LinkedCreaturesRemoved} linked creatures" : "";
            string spared = VegetationPreserved > 0 ? $", preserved {VegetationPreserved} vegetation" : "";
            string foreign = ForeignOwnedSkipped > 0 ? $", skipped {ForeignOwnedSkipped} owned elsewhere" : "";
            string dupes = SparedDuplicatesRemoved > 0 ? $", {SparedDuplicatesRemoved} spared duplicates dropped" : "";
            return $"cleared {LocationCleared}{owned}{strays}{linked}{spared}{foreign}, spawned {LocationSpawned}{dupes}{resealed}";
        }

        private string DescribeKeptByMod() {
            return ObjectsProtectedByMod > 0 ? $"kept {ObjectsProtectedByMod} objects other mods protect" : "";
        }

        private string DescribeSpawnErrors() {
            if (SpawnErrors <= 0) { return ""; }
            string plural = SpawnErrors == 1 ? "error" : "errors";
            return $" with {SpawnErrors} {plural} during the spawn, first: {FirstSpawnError}";
        }

        private string DescribeDeferral() {
            return string.IsNullOrEmpty(Deferral) ? "" : $"; {Deferral}";
        }

        private string DescribeTerrain() {
            if (TerrainRadius <= 0f) { return ""; }
            return $", terrain {TerrainRadius:0}m";
        }

        // Summary plus, when the detail flag is on, the indented per-entry breakdown.
        internal string ToRecord() {
            if (details == null || details.Count == 0) { return ToSummaryLine(); }
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(ToSummaryLine());
            for (int i = 0; i < details.Count; i++) {
                sb.AppendLine("    " + details[i]);
            }
            // Trim the trailing newline; the log writer adds its own line breaks.
            return sb.ToString().TrimEnd('\r', '\n');
        }
    }
}
