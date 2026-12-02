using StarLevelSystem.common;
using StarLevelSystem.Data;
using System;
using System.Collections.Generic;
using static StarLevelSystem.common.DataObjects;

namespace StarLevelSystem.modules.Exclusion {
    // The parts of SLS another mod can keep away from a creature. The values are the API's Exclude* constants, so never
    // renumber them.
    [Flags]
    internal enum Excluded {
        None = 0,
        Level = 1,
        Stats = 2,
        Modifiers = 4,
        Appearance = 8,
        Hud = 16,
        Loot = 32,
        SpawnRules = 64,
        All = Level | Stats | Modifiers | Appearance | Hud | Loot | SpawnRules,
        // Everything creature setup does. A creature with all of these excluded never enters the setup queue.
        Setup = Level | Stats | Modifiers | Appearance | SpawnRules,
    }

    internal enum ExcludeResult { Refused = 0, Applied = 1, Late = 2 }

    // Which parts of SLS leave a creature to another mod.
    //
    // The decision is kept on the creature's ZDO, so every machine and every later load agrees, including one without the
    // other mod. A per-instance call (SetCreatureExcluded) writes it. Otherwise the registered predicates are asked once,
    // when SLS first sees the creature in its Character.Awake, and the owner saves any answer that excludes something. An
    // answer that excludes nothing is not saved, so a mod can decide differently on a later load; this machine remembers
    // it for the creature's instance.
    //
    // Every gate calls Get or Has, so this is on hot paths (hover name and hud every frame, every hit and death): with
    // nothing registered it is two ZDO reads by precomputed hash and allocates nothing.
    internal static class CreatureExclusion {
        // Set in the saved value alongside the excluded parts, so "decided: nothing excluded" (a per-instance 0, which
        // overrides the predicates) differs from "never decided".
        private const int DecidedBit = 1 << 30;
        private static readonly int ExcludeKey = SLS_EXCLUDE.GetStableHashCode();
        private static readonly int SpawnManagedKey = SLS_SPAWN_MANAGED.GetStableHashCode();

        private static readonly Dictionary<string, Func<Character, int>> Predicates = new Dictionary<string, Func<Character, int>>();
        // Predicates as an array, rebuilt on every registration, so asking them does not allocate an enumerator.
        private static KeyValuePair<string, Func<Character, int>>[] asking = new KeyValuePair<string, Func<Character, int>>[0];
        // This machine's predicate answers, by full ZDOID. Dropped in ZNetView.ResetZDO and on world unload.
        private static readonly Dictionary<ZDOID, Excluded> Answers = new Dictionary<ZDOID, Excluded>(ZDOIDComparer.Instance);
        private static readonly HashSet<string> ThrewOnce = new HashSet<string>();

        internal static IEnumerable<string> Sources => Predicates.Keys;

        internal static bool Register(string sourceId, Func<Character, int> predicate) {
            if (string.IsNullOrEmpty(sourceId) || predicate == null) {
                Logger.LogWarning("SLS-API: RegisterCreatureExclusion needs the calling plugin's GUID as sourceId and a predicate; nothing was registered.");
                return false;
            }
            Predicates[sourceId] = predicate;
            Rebuild();
            Logger.LogInfo($"SLS-API: {sourceId} registered a creature exclusion.");
            return true;
        }

        internal static bool Unregister(string sourceId) {
            if (string.IsNullOrEmpty(sourceId) || Predicates.Remove(sourceId) == false) { return false; }
            Rebuild();
            Logger.LogInfo($"SLS-API: {sourceId} removed its creature exclusion.");
            return true;
        }

        private static void Rebuild() {
            asking = new KeyValuePair<string, Func<Character, int>>[Predicates.Count];
            int i = 0;
            foreach (KeyValuePair<string, Func<Character, int>> entry in Predicates) { asking[i++] = entry; }
            // A changed set of predicates may answer differently for creatures this machine already asked about.
            Answers.Clear();
        }

        internal static bool Has(Character chara, Excluded part) {
            return (Get(chara) & part) != 0;
        }

        // `is null` rather than ==: the Unity null check costs a native call, and a destroyed creature's view has no
        // ZDO (ResetZDO runs before the object is destroyed), which ends the read just the same.
        internal static Excluded Get(Character chara) {
            if (chara is null) { return Excluded.None; }
            ZNetView nview = chara.m_nview;
            if (nview is null) { return Excluded.None; }
            ZDO zdo = nview.GetZDO();
            if (zdo == null) { return Excluded.None; }
            return Get(chara, zdo);
        }

        internal static Excluded Get(Character chara, ZDO zdo) {
            int saved = zdo.GetInt(ExcludeKey, 0);
            Excluded excluded;
            if ((saved & DecidedBit) != 0) {
                excluded = (Excluded)saved & Excluded.All;
            } else if (asking.Length == 0) {
                excluded = Excluded.None;
            } else {
                excluded = Ask(chara, zdo);
            }
            return Fold(excluded, zdo);
        }

        // From the ZDO alone, for code that has no instance (location reset): the saved decision and this machine's
        // remembered answer, without asking a predicate.
        internal static Excluded Get(ZDO zdo) {
            if (zdo == null) { return Excluded.None; }
            int saved = zdo.GetInt(ExcludeKey, 0);
            Excluded excluded;
            if ((saved & DecidedBit) != 0) {
                excluded = (Excluded)saved & Excluded.All;
            } else if (Answers.Count == 0 || Answers.TryGetValue(zdo.m_uid, out excluded) == false) {
                excluded = Excluded.None;
            }
            return Fold(excluded, zdo);
        }

        // Modifiers act through stats, so leaving the stats alone leaves the modifiers too. A spawn-managed creature
        // (SetCreatureSpawnManaged) has its spawn rules left to its mod as well.
        private static Excluded Fold(Excluded excluded, ZDO zdo) {
            if ((excluded & Excluded.Stats) != 0) { excluded |= Excluded.Modifiers; }
            if (zdo.GetBool(SpawnManagedKey, false)) { excluded |= Excluded.SpawnRules; }
            return excluded;
        }

        private static Excluded Ask(Character chara, ZDO zdo) {
            ZDOID id = zdo.m_uid;
            if (Answers.TryGetValue(id, out Excluded known)) { return known; }
            if (chara.IsPlayer()) { return Excluded.None; }
            int answer = 0;
            for (int i = 0; i < asking.Length; i++) {
                try {
                    answer |= asking[i].Value(chara);
                } catch (Exception e) {
                    // The safe side for a mod that meant to keep the creature: leave it everything.
                    answer = (int)Excluded.All;
                    if (ThrewOnce.Add(asking[i].Key)) {
                        Logger.LogWarning($"SLS-API: {asking[i].Key}'s creature exclusion threw for {chara.name}; Star Level System leaves that creature alone. Logged once. {e}");
                    }
                }
            }
            Excluded excluded = (Excluded)answer & Excluded.All;
            Answers[id] = excluded;
            if (excluded != Excluded.None && zdo.IsOwner()) { zdo.Set(ExcludeKey, (int)excluded | DecidedBit); }
            return excluded;
        }

        // Replaces whatever was decided for the creature, the predicates' answer included. Only the owner writes the
        // ZDO; APIReciever replays the call there from any other machine.
        internal static ExcludeResult Set(Character chara, int parts) {
            if (chara is null || chara.m_nview is null || chara.m_nview.GetZDO() == null || chara.IsPlayer()) { return ExcludeResult.Refused; }
            Excluded excluded = (Excluded)parts & Excluded.All;
            if ((int)excluded != parts) {
                Logger.LogWarning($"SLS-API: SetCreatureExcluded was given parts {parts & ~(int)Excluded.All} that Star Level System does not have; they were ignored.");
            }
            ZDO zdo = chara.m_nview.GetZDO();
            Excluded before = Get(chara, zdo);
            Excluded added = Fold(excluded, zdo) & ~before;
            bool late = added != Excluded.None && IsSetUp(chara, zdo);
            APIOwnerRelay.ClaimIfUnowned(chara);
            if (zdo.IsOwner()) { zdo.Set(ExcludeKey, (int)excluded | DecidedBit); }
            Answers[zdo.m_uid] = excluded;
            if (late) {
                Logger.LogWarning($"SLS-API: {chara.name} was excluded from {added} after Star Level System had set it up. It makes no further changes to it but keeps what it already did; exclude a creature in the frame it is spawned, or with RegisterCreatureExclusion.");
            }
            return late ? ExcludeResult.Late : ExcludeResult.Applied;
        }

        // Whether SLS has already done anything to the creature: this machine built its entry, or its owner saved a roll.
        private static bool IsSetUp(Character chara, ZDO zdo) {
            return CompositeLazyCache.GetCacheEntry(chara) != null || CompositeLazyCache.HasRolledSetup(zdo);
        }

        internal static void Forget(ZDOID id) {
            if (Answers.Count > 0) { Answers.Remove(id); }
        }

        internal static void OnWorldUnload() {
            Answers.Clear();
        }
    }
}
