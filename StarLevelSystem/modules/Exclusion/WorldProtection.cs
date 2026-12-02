using System;
using System.Collections.Generic;
using UnityEngine;

namespace StarLevelSystem.modules.Exclusion {
    // What an area protection keeps SLS from doing at a point. The values are the API's Protect* constants, so never
    // renumber them. A callback is asked about one at a time.
    [Flags]
    internal enum Protect {
        None = 0,
        // SLS spawning creatures there: Nemesis bosses, raids, spawn-rate copies, summons and splits.
        Spawns = 1,
        // A player standing there being picked for a raid.
        RaidTargets = 2,
        // A location reset removing, refreshing or placing anything there, or reverting terrain there.
        Reset = 4,
        All = Spawns | RaidTargets | Reset,
    }

    // Places and saved objects other mods keep out of SLS's hands (API.RegisterAreaProtection and
    // RegisterObjectProtection). Asked by whichever machine makes the decision: the server for location resets, raid
    // targets and remote Nemesis placement, the owning client for raid waves, Nemesis bosses, copies and summons.
    //
    // A location reset asks about every object it sweeps, so with nothing registered every check is one length test.
    internal static class WorldProtection {
        private static readonly Dictionary<string, Func<Vector3, int, bool>> AreaCallbacks = new Dictionary<string, Func<Vector3, int, bool>>();
        private static readonly Dictionary<string, Func<ZDO, bool>> ObjectCallbacks = new Dictionary<string, Func<ZDO, bool>>();
        private static KeyValuePair<string, Func<Vector3, int, bool>>[] areas = new KeyValuePair<string, Func<Vector3, int, bool>>[0];
        private static KeyValuePair<string, Func<ZDO, bool>>[] objects = new KeyValuePair<string, Func<ZDO, bool>>[0];
        private static readonly HashSet<string> ThrewOnce = new HashSet<string>();

        internal static bool AnyAreas => areas.Length > 0;
        internal static bool Any => areas.Length > 0 || objects.Length > 0;
        internal static IEnumerable<string> AreaSources => AreaCallbacks.Keys;
        internal static IEnumerable<string> ObjectSources => ObjectCallbacks.Keys;

        internal static bool RegisterArea(string sourceId, Func<Vector3, int, bool> isProtected) {
            if (Refuse(sourceId, isProtected, "RegisterAreaProtection")) { return false; }
            AreaCallbacks[sourceId] = isProtected;
            Rebuild();
            Logger.LogInfo($"SLS-API: {sourceId} registered an area protection.");
            return true;
        }

        internal static bool RegisterObject(string sourceId, Func<ZDO, bool> isProtected) {
            if (Refuse(sourceId, isProtected, "RegisterObjectProtection")) { return false; }
            ObjectCallbacks[sourceId] = isProtected;
            Rebuild();
            Logger.LogInfo($"SLS-API: {sourceId} registered an object protection.");
            return true;
        }

        internal static bool Unregister(string sourceId) {
            if (string.IsNullOrEmpty(sourceId)) { return false; }
            bool removed = AreaCallbacks.Remove(sourceId) | ObjectCallbacks.Remove(sourceId);
            if (removed == false) { return false; }
            Rebuild();
            Logger.LogInfo($"SLS-API: {sourceId} removed its protections.");
            return true;
        }

        private static bool Refuse(string sourceId, Delegate callback, string call) {
            if (string.IsNullOrEmpty(sourceId) == false && callback != null) { return false; }
            Logger.LogWarning($"SLS-API: {call} needs the calling plugin's GUID as sourceId and a callback; nothing was registered.");
            return true;
        }

        private static void Rebuild() {
            areas = new KeyValuePair<string, Func<Vector3, int, bool>>[AreaCallbacks.Count];
            int i = 0;
            foreach (KeyValuePair<string, Func<Vector3, int, bool>> entry in AreaCallbacks) { areas[i++] = entry; }
            objects = new KeyValuePair<string, Func<ZDO, bool>>[ObjectCallbacks.Count];
            i = 0;
            foreach (KeyValuePair<string, Func<ZDO, bool>> entry in ObjectCallbacks) { objects[i++] = entry; }
        }

        // A callback that throws counts as protecting: the safe side, since SLS was about to spawn, destroy or rewrite.
        internal static bool IsArea(Vector3 point, Protect purpose) {
            if (areas.Length == 0) { return false; }
            int asked = (int)purpose;
            for (int i = 0; i < areas.Length; i++) {
                try {
                    if (areas[i].Value(point, asked)) { return true; }
                } catch (Exception e) {
                    Threw(areas[i].Key, "area", e);
                    return true;
                }
            }
            return false;
        }

        internal static bool IsObject(ZDO zdo) {
            if (objects.Length == 0 || zdo == null) { return false; }
            for (int i = 0; i < objects.Length; i++) {
                try {
                    if (objects[i].Value(zdo)) { return true; }
                } catch (Exception e) {
                    Threw(objects[i].Key, "object", e);
                    return true;
                }
            }
            return false;
        }

        // What a location reset leaves exactly as it is: an object protected itself, or one standing in an area protected
        // from resets. Judged by where the object is now, in 3D.
        internal static bool IsKept(ZDO zdo) {
            if (zdo == null || (areas.Length == 0 && objects.Length == 0)) { return false; }
            return IsObject(zdo) || IsArea(zdo.GetPosition(), Protect.Reset);
        }

        // Surfaces one floor test looks through at most, which bounds its casts under interiors stacked one over another.
        private const int MaxLookThrough = 4;
        // The next cast starts this far under the protected surface: a ray that starts inside a collider does not hit it.
        private const float LookThroughGap = 0.05f;

        // ZoneSystem.FindFloor (its ray mask, 1m start lift and 1000m reach), except that a surface standing where SLS
        // spawns are protected, such as an elevated interior over outdoor ground, is looked through: the cast starts again
        // just below it. With the first hit unprotected it is vanilla's single cast. The height it settles on can still be
        // protected, when every surface below is or the casts ran out, so callers check the final point.
        internal static bool FindSpawnFloor(Vector3 p, out float height) {
            height = 0f;
            ZoneSystem zoneSystem = ZoneSystem.instance;
            if (zoneSystem == null) { return false; }
            Vector3 origin = p + Vector3.up;
            float reach = 1000f;
            for (int cast = 0; ; cast++) {
                if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, reach, zoneSystem.m_solidRayMask) == false) { return cast > 0; }
                height = hit.point.y;
                if (cast == MaxLookThrough || IsArea(hit.point, Protect.Spawns) == false) { return true; }
                reach -= origin.y - hit.point.y + LookThroughGap;
                if (reach <= 0f) { return true; }
                origin = hit.point + Vector3.down * LookThroughGap;
            }
        }

        private static void Threw(string sourceId, string kind, Exception e) {
            if (ThrewOnce.Add(sourceId + kind)) {
                Logger.LogWarning($"SLS-API: {sourceId}'s {kind} protection threw; Star Level System treats what it asked about as protected. Logged once. {e}");
            }
        }
    }
}
