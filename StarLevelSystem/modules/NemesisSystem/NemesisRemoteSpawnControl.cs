using Jotunn.Entities;
using Jotunn.Managers;
using StarLevelSystem.common;
using StarLevelSystem.Data;
using StarLevelSystem.modules.CreatureSetup;
using StarLevelSystem.modules.Exclusion;
using StarLevelSystem.modules.LevelSystem;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static StarLevelSystem.common.DataObjects;

namespace StarLevelSystem.modules.NemesisSystem {
    // Server-authoritative logic for the remote (ambient, world-wide) Nemesis boss spawning system:
    // the spawner prefab, spawn-point scouting, placement, the active-boss registry (for caps + pins),
    // and the shared boss/minion spawn routine reused by the reactive Nemesis path.
    internal static class NemesisRemoteSpawnControl {

        internal const string SpawnerPrefabName = "SLS_NemesisRemoteSpawner";
        internal static GameObject SpawnerPrefab;
        internal static NemesisRemoteSpawnManager Manager;

        // Height above the validated ground point at which the dormant "sky object" spawner is placed.
        private const float PlacementHeightOffset = 100f;

        // Server-side registry of live remote bosses keyed by pin id. Seeded on startup from the persisted
        // state file and reconciled against live dormant-spawner ZDOs. Drives the server-wide caps and the
        // shared map-pin set.
        internal static Dictionary<string, NemesisBossPin> ActiveRemoteBosses = new Dictionary<string, NemesisBossPin>();

        // -------------------------------------------------------------------------------------------------
        // Assets
        // -------------------------------------------------------------------------------------------------

        internal static void LoadAssets() {
            if (SpawnerPrefab != null) { return; }

            // Prefab authored in the embedded asset bundle (a ZNetView holder + NemesisRemoteSpawner component).
            GameObject bundlePrefab = StarLevelSystem.EmbeddedResourceBundle.LoadAsset<GameObject>(SpawnerPrefabName + ".prefab");
            if (bundlePrefab == null) {
                Logger.LogWarning($"[NemesisRemote] LoadAssets: bundle prefab '{SpawnerPrefabName}.prefab' NOT FOUND in the asset bundle.");
                return;
            }

            ZNetView pv = bundlePrefab.GetComponent<ZNetView>();
            bool hasController = bundlePrefab.GetComponent<NemesisRemoteSpawner>() != null;
            Logger.LogNemesis($"[NemesisRemote] LoadAssets: loaded '{bundlePrefab.name}' znetview={(pv != null)} persistent={(pv != null && pv.m_persistent)} hasController={hasController}");
            if (pv != null) { pv.m_persistent = true; }   // enforce persistence so the placed ZDO survives unload
            if (!hasController) { bundlePrefab.AddComponent<NemesisRemoteSpawner>(); }

            // Register with ZNetScene so the persistent ZDO can be re-instantiated when a player loads the area.
            if (PrefabLookup.Find(SpawnerPrefabName) == null) {
                PrefabManager.Instance.AddPrefab(new CustomPrefab(bundlePrefab, false));
            }
            SpawnerPrefab = PrefabLookup.Find(SpawnerPrefabName);
            Logger.LogNemesis($"[NemesisRemote] LoadAssets: registered={(SpawnerPrefab != null)} name='{(SpawnerPrefab != null ? SpawnerPrefab.name : "null")}'");
        }

        // Guarantee the placeholder prefab is present in ZNetScene.m_prefabs/m_namedPrefabs on THIS machine.
        // Adding it to Jotunn's PrefabManager only makes it directly Instantiate-able; reconstructing the
        // persistent ZDO (ZNetScene.CreateObject) requires it to be in m_namedPrefabs. Jotunn copies
        // PrefabManager prefabs into ZNetScene via its ZNetScene.Awake postfix, but that relies on
        // OnVanillaPrefabsAvailable (fired from FejdStartup's ObjectDB.CopyOtherDB) having run first, which is
        // not guaranteed on a dedicated server. Without the registration, CreateObject returns null: the ZDO
        // can never re-materialize and the server destroys it as an "invalid prefab". Called from a
        // ZNetScene.Awake postfix so it runs on every machine, including the dedicated server. Idempotent.
        internal static void EnsureRegisteredToZNetScene() {
            LoadAssets();
            if (SpawnerPrefab == null || ZNetScene.instance == null) { return; }
            int hash = SpawnerPrefabName.GetStableHashCode();
            bool alreadyRegistered = ZNetScene.instance.HasPrefab(hash);
            if (!alreadyRegistered) {
                PrefabManager.Instance.RegisterToZNetScene(SpawnerPrefab);
            }
            Logger.LogNemesis($"[NemesisRemote] EnsureRegisteredToZNetScene: znetsceneHadPrefab={alreadyRegistered} nowRegistered={ZNetScene.instance.HasPrefab(hash)}");
        }

        // -------------------------------------------------------------------------------------------------
        // Registry / persistence (server only)
        // -------------------------------------------------------------------------------------------------

        internal static void LoadState() {
            ActiveRemoteBosses = new Dictionary<string, NemesisBossPin>();
            try {
                if (System.IO.File.Exists(ValConfig.nemesisRemoteStateFilePath)) {
                    var loaded = DataObjects.yamlDeserializer.Deserialize<Dictionary<string, NemesisBossPin>>(System.IO.File.ReadAllText(ValConfig.nemesisRemoteStateFilePath));
                    if (loaded != null) { ActiveRemoteBosses = loaded; }
                }
            } catch (Exception e) {
                Logger.LogWarning($"Failed to load Nemesis remote spawn state, starting fresh. {e.Message}");
                ActiveRemoteBosses = new Dictionary<string, NemesisBossPin>();
            }
        }

        internal static void SaveState() {
            try {
                ValConfig.GetSavedDataSecondaryConfigDirectoryPath();
                System.IO.File.WriteAllText(ValConfig.nemesisRemoteStateFilePath, DataObjects.yamlSerializer.Serialize(ActiveRemoteBosses));
            } catch (Exception e) {
                Logger.LogWarning($"Failed to save Nemesis remote spawn state. {e.Message}");
            }
        }

        // Connecting clients get the active pins from the initial sync, but the server's own player
        // (integrated host or singleplayer) never connects to itself, so it lost the pin of every boss
        // still waiting in the world each time the world was restarted. Queued into NemesisMinimap,
        // which holds them until the map data has loaded.
        internal static void ShowActiveBossPinsLocally() {
            if (ZNet.instance == null || ZNet.instance.IsDedicated()) { return; }
            foreach (NemesisBossPin pin in ActiveRemoteBosses.Values) {
                NemesisMinimap.AddOrUpdatePin(pin);
            }
        }

        internal static void RegisterActiveBoss(NemesisBossPin pin) {
            if (pin == null || string.IsNullOrEmpty(pin.Id)) { return; }
            ActiveRemoteBosses[pin.Id] = pin;
            SaveState();
        }

        // Remove a boss from the registry by its pin id and broadcast pin removal to clients.
        internal static void RemoveActiveBoss(string pinId) {
            if (string.IsNullOrEmpty(pinId)) { return; }
            if (ActiveRemoteBosses.Remove(pinId)) {
                SaveState();
            }
            ValConfig.BroadcastNemesisBossPinRemove(pinId);
        }

        // RemoveActiveBoss from whichever machine finds the boss gone: a client reports it to the server, as the owner of
        // a dying boss does.
        internal static void ReportBossGone(string pinId) {
            if (string.IsNullOrEmpty(pinId) || ZNet.instance == null) { return; }
            if (ZNet.instance.IsServer()) {
                RemoveActiveBoss(pinId);
                return;
            }
            ZNetPeer server = ZNet.instance.GetServerPeer();
            if (server == null) { return; }
            ZPackage pkg = new ZPackage();
            pkg.Write(pinId);
            ValConfig.ReportNemesisBossDeathRPC.SendPackage(server.m_uid, pkg);
        }

        // Re-add any dormant spawner ZDOs (placed but missing from the in-memory registry, e.g. after a
        // registry-file loss) so their reserved slots are still counted against the caps.
        // Coroutine: GetAllZDOsWithPrefabIterative is designed to be pumped one slice per frame -
        // draining it in a tight loop walked the entire world ZDO table in a single frame, a
        // multi-hundred-millisecond hitch on mature worlds.
        internal static IEnumerator ReconcileFromSpawnerZDOs() {
            if (ZDOMan.instance == null) { yield break; }
            List<ZDO> zdos = new List<ZDO>();
            int index = 0;
            while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(SpawnerPrefabName, zdos, ref index)) {
                yield return null;
            }
            foreach (ZDO zdo in zdos) {
                if (zdo == null || !zdo.IsValid()) { continue; }
                string pinId = zdo.GetString(SLS_NEMESIS_PIN, "");
                if (string.IsNullOrEmpty(pinId) || ActiveRemoteBosses.ContainsKey(pinId)) { continue; }
                Vector3 pos = zdo.GetPosition();
                NemesisBossPin pin = new NemesisBossPin() {
                    Id = pinId,
                    Position = pos,
                    Biome = BiomeLookup.AtPosition(pos),
                    Name = zdo.GetString(SLS_NAME, "")
                };
                ActiveRemoteBosses[pinId] = pin;
                // A recovered boss is as real as a freshly placed one; without this only players who
                // connected afterwards (via the initial sync) ever saw its pin.
                if (NemesisSystemData.SLE_Nemesis_Settings.RemoteSpawning.ShowMapPin) {
                    ValConfig.BroadcastNemesisBossPinAdd(pin);
                }
            }
        }

        internal static int CountActiveTotal() {
            return ActiveRemoteBosses.Count;
        }

        internal static int CountActivePerBiome(Heightmap.Biome biome) {
            return ActiveRemoteBosses.Values.Count(p => p.Biome == biome);
        }

        internal static List<NemesisBossPin> GetActiveBossPins() {
            return ActiveRemoteBosses.Values.ToList();
        }

        // -------------------------------------------------------------------------------------------------
        // Placement
        // -------------------------------------------------------------------------------------------------

        // Register a scouted remote boss (pin + registry + caps) and place its dormant sky placeholder.
        //
        // The placeholder ZDO MUST be owned by a client. A dedicated server has no local player, so its
        // ZNetScene reference position never moves near the remote scouted area, it never re-instantiates the
        // placeholder, and a server-owned placeholder therefore just sits dormant forever (the dedicated-server
        // bug this fixes). Mirroring EpicLoot's client-owned AdventureSpawnController and
        // RaidControl.DispatchForcedRaid: an integrated host instantiates locally (it is a client with a local
        // player that owns + drives the placeholder), while a dedicated server delegates instantiation to the
        // nearest ready peer over an RPC so that peer owns and drives it.
        internal static void PlaceSpawner(NemesisMiniboss boss, Vector3 groundPoint, Heightmap.Biome biome) {
            if (boss == null) { return; }
            if (ZNet.instance == null || ZNet.instance.IsServer() == false) { return; }
            string pinId = Guid.NewGuid().ToString("N");
            string bossName = boss.BossSpawn != null ? boss.BossSpawn.CustomName : "";
            Vector3 placePos = groundPoint + Vector3.up * PlacementHeightOffset;
            // The placeholder is kept out of places another mod protects too; under one it waits on the ground instead.
            if (WorldProtection.IsArea(placePos, Protect.Spawns)) { placePos = groundPoint; }

            if (ZNet.instance.IsDedicated()) {
                ZNetPeer peer = SLSExtensions.GetNearestReadyPeer(groundPoint);
                if (peer == null) {
                    Logger.LogNemesis($"[NemesisRemote] PlaceSpawner: no ready peer available to host the placeholder for '{boss.BossSpawn?.Prefab}' ({biome}); skipping this cycle.");
                    return;
                }
                NemesisRemotePlacementRequest req = new NemesisRemotePlacementRequest() {
                    Boss = boss, Biome = (int)biome, PinId = pinId, BossName = bossName, PlacePos = placePos
                };
                ZPackage pkg = new ZPackage();
                pkg.Write(DataObjects.yamlSerializer.Serialize(req));
                ValConfig.ClientPlaceNemesisSpawnerRPC.SendPackage(peer.m_uid, pkg);
                Logger.LogNemesis($"[NemesisRemote] PlaceSpawner: dispatched placeholder for '{boss.BossSpawn?.Prefab}' ({biome}) at {placePos} to peer {peer.m_uid} ({peer.m_playerName}) pin={pinId}");
            } else {
                // Integrated host: instantiate locally (host is a client that owns and drives the placeholder).
                InstantiateSpawnerLocally(boss, placePos, biome, pinId, bossName);
            }

            NemesisBossPin pin = new NemesisBossPin() { Id = pinId, Position = groundPoint, Biome = biome, Name = bossName };
            RegisterActiveBoss(pin);
            if (NemesisSystemData.SLE_Nemesis_Settings.RemoteSpawning.ShowMapPin) {
                ValConfig.BroadcastNemesisBossPinAdd(pin);
            }
        }

        // Client-side entry point for ClientPlaceNemesisSpawnerRPC: rebuild the request and instantiate the
        // placeholder this machine will own and drive.
        internal static void InstantiateSpawnerFromRequest(string yaml) {
            NemesisRemotePlacementRequest req = null;
            try { req = DataObjects.yamlDeserializer.Deserialize<NemesisRemotePlacementRequest>(yaml); }
            catch (Exception ex) { Logger.LogWarning($"[NemesisRemote] Failed to parse remote placement request: {ex.Message}"); return; }
            if (req == null || req.Boss == null) { Logger.LogWarning("[NemesisRemote] Remote placement request had no boss data; ignoring."); return; }
            InstantiateSpawnerLocally(req.Boss, req.PlacePos, (Heightmap.Biome)req.Biome, req.PinId, req.BossName);
        }

        // Instantiate + set up the dormant placeholder on THIS machine, which becomes its ZDO owner.
        private static void InstantiateSpawnerLocally(NemesisMiniboss boss, Vector3 placePos, Heightmap.Biome biome, string pinId, string bossName) {
            if (SpawnerPrefab == null) { Logger.LogWarning("[NemesisRemote] SpawnerPrefab not loaded; cannot instantiate placeholder."); return; }
            GameObject go = GameObject.Instantiate(SpawnerPrefab, placePos, Quaternion.identity);
            NemesisRemoteSpawner spawner = go.GetComponent<NemesisRemoteSpawner>();
            spawner.Setup(boss, biome, pinId, bossName);

            ZNetView goView = go.GetComponent<ZNetView>();
            ZDO goZdo = goView != null ? goView.GetZDO() : null;
            Logger.LogDebug($"[NemesisRemote] instantiated placeholder '{SpawnerPrefab.name}' at {placePos} biome={biome} boss='{boss.BossSpawn?.Prefab}' " +
                $"zdoValid={(goZdo != null && goZdo.IsValid())} persistent={(goZdo != null && goZdo.Persistent)} owner={(goZdo != null && goView.IsOwner())} pin={pinId}");
        }

        // -------------------------------------------------------------------------------------------------
        // Scouting (server, async): find a valid ground point in the target biome, force-loading far zones.
        // -------------------------------------------------------------------------------------------------

        private static readonly int MaxScoutTries = 120;

        internal static IEnumerator ScoutBiomeLocation(Heightmap.Biome biome, Action<bool, Vector3> onComplete) {
            if (ZoneSystem.instance == null) { onComplete?.Invoke(false, Vector3.zero); yield break; }

            ScoutRange(biome, out float minDistance, out float maxDistance);
            int tries = 0;

            while (tries < MaxScoutTries) {
                tries++;

                // Yield periodically to avoid stalling the main thread.
                if (tries % 5 == 0) { yield return new WaitForSeconds(0.1f); }

                if (TrySelectGridPoint(biome, minDistance, maxDistance, out Vector3 candidate) == false) {
                    candidate = SelectWorldPoint(minDistance, maxDistance);
                }
                if (WorldGenerationAllows(candidate, biome) == false) { continue; }

                // The checks below need the zone's terrain. SpawnZone builds it without registering it with ZoneSystem, so
                // nothing else would ever remove it, and in a zone already loaded it would be a second terrain on the first.
                Vector2s zoneId = ZoneSystem.GetZone(candidate);
                GameObject zoneRoot = null;
                int zoneWait = 0;
                while (ZoneSystem.instance.m_zones.ContainsKey(zoneId) == false
                    && ZoneSystem.instance.SpawnZone(zoneId, ZoneSystem.SpawnMode.Client, out zoneRoot) == false) {
                    zoneWait++;
                    if (zoneWait > 30) { break; }
                    yield return new WaitForEndOfFrame();
                }

                bool valid;
                Vector3 groundPoint;
                try {
                    valid = IsSpawnLocationValid(candidate, biome, out groundPoint);
                } finally {
                    if (zoneRoot != null) { UnityEngine.Object.Destroy(zoneRoot); }
                }
                if (valid) {
                    Logger.LogNemesis($"[NemesisRemote] scout: found valid {biome} location at {groundPoint} after {tries} tries.");
                    onComplete?.Invoke(true, groundPoint);
                    yield break;
                }
                // Building a zone's terrain takes several milliseconds, so never two in one frame.
                yield return null;
            }

            Logger.LogNemesis($"[NemesisRemote] scout: exhausted {MaxScoutTries} tries for biome {biome}, no valid location found.");
            onComplete?.Invoke(false, Vector3.zero);
        }

        // A biome without a configured band can be used anywhere in the world it is found. A band is metres from the
        // center, so it is dropped in a resized world, where those metres no longer mean what they were written for.
        private static void ScoutRange(Heightmap.Biome biome, out float min, out float max) {
            min = 0f;
            max = WorldSize.TotalRadius;
            if (WorldSize.IsResized) { return; }
            if (BiomeRegistry.TryGetEntry(NemesisSystemData.SLE_Nemesis_Settings.RemoteSpawning.BiomeRadiusRanges, biome, out BiomeSpawnRadius range) == false || range == null) { return; }
            min = Mathf.Max(0f, range.Min);
            if (range.Max > 0f) { max = range.Max; }
        }

        // Through a delegate: Expand World Size patches this to its own grid, and a method this small can be inlined into
        // its caller, past the patch.
        private static readonly Func<float, float> MapToWorld = AltBiomeWorldData.MapSpaceToWorldSpace;

        // How many grid points to try against the distance band before leaving it to the ring.
        private const int GridPointAttempts = 16;

        // World generation records where every biome is (vanilla builds the grid on every world load), so the scout picks
        // from that rather than from the ring, where most points are another biome and each miss force-loads a far zone.
        // TryGetValue because vanilla only lists biomes it knew when the world was made, and an empty or missing list has
        // to fall through to the ring rather than stop the scout.
        private static bool TrySelectGridPoint(Heightmap.Biome biome, float min, float max, out Vector3 point) {
            point = Vector3.zero;
            AltBiomeWorldData grid = WorldGenerator.instance?.m_world?.m_biomeData;
            if (grid == null || grid.IsReady == false || grid.Biomes.TryGetValue(biome, out BiomeTypeInfo info) == false) { return false; }
            List<BiomePointCoordinate> points = BiomeRegistry.TerrainOf(biome) != Heightmap.Biome.Ocean && info.AllPointsAboveSeaLevel.Count > 0 ? info.AllPointsAboveSeaLevel : info.AllPoints;
            if (points.Count == 0) { return false; }

            for (int attempt = 0; attempt < GridPointAttempts; attempt++) {
                BiomePointCoordinate picked = points[UnityEngine.Random.Range(0, points.Count)];
                Vector3 candidate = new Vector3(MapToWorld(picked.x), 0f, MapToWorld(picked.y));
                float distance = new Vector2(candidate.x, candidate.z).magnitude;
                if (distance < min || distance > max) { continue; }
                point = candidate;
                return true;
            }
            return false;
        }

        // A point spread evenly over the area between the two distances.
        private static Vector3 SelectWorldPoint(float min, float max) {
            float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            float distance = Mathf.Sqrt(UnityEngine.Random.Range(min * min, max * max));
            return new Vector3(Mathf.Cos(angle) * distance, 0f, Mathf.Sin(angle) * distance);
        }

        // Vanilla serpents only need 5 m of water. A boss group asks for more, so it is not put in the shallows by a shore.
        private const float MinOceanDepth = 10f;
        private const float MinLandHeight = 27f;

        // How far world generation's height may sit on the wrong side of a limit before the point is ruled out on it alone:
        // the terrain itself is interpolated and can have been dug or raised.
        private const float GeneratedHeightMargin = 2f;

        // Rules out a point world generation already shows to be the wrong biome, under water or too shallow, before any
        // terrain is built for it. IsSpawnLocationValid still has the final say.
        private static bool WorldGenerationAllows(Vector3 point, Heightmap.Biome targetBiome) {
            if (WorldGenerator.instance == null) { return true; }
            if (BiomeLookup.World(point) != targetBiome) { return false; }
            float height = WorldGenerator.instance.GetHeight(point.x, point.z);
            if (BiomeRegistry.TerrainOf(targetBiome) == Heightmap.Biome.Ocean) {
                return ZoneSystem.instance.m_waterLevel - height >= MinOceanDepth - GeneratedHeightMargin;
            }
            return height >= MinLandHeight - GeneratedHeightMargin;
        }

        // Combines EpicLoot's biome/water/base/ward checks with SLS's FindFloor object-overlap and lava checks.
        private static bool IsSpawnLocationValid(Vector3 location, Heightmap.Biome targetBiome, out Vector3 groundPoint) {
            groundPoint = location;
            BiomeLookup.GroundData(ref location, out var normal, out var foundBiome, out var biomeArea, out var hmap);

            if (hmap == null || foundBiome == Heightmap.Biome.None || foundBiome != targetBiome) { return false; }

            float terrainHeight = location.y;
            if (!WorldProtection.FindSpawnFloor(new Vector3(location.x, location.y + 100f, location.z), out float solidHeight)) {
                return false;
            }
            float terrainDiff = solidHeight - terrainHeight;
            // Blocked by an existing object / too far off the ground.
            if (terrainDiff > 1f) { return false; }
            if (terrainDiff > 0f) { location.y = solidHeight; }
            if (WorldProtection.IsArea(location, Protect.Spawns)) { return false; }

            float waterLevel = ZoneSystem.instance.m_waterLevel;
            if (BiomeRegistry.TerrainOf(foundBiome) == Heightmap.Biome.Ocean) {
                // Ocean bosses are sea creatures. Like the game's own serpents they start on the sea floor and swim up.
                if (waterLevel - location.y < MinOceanDepth) { return false; }
            } else {
                if (waterLevel > location.y + 2f) { return false; }
                if (location.y < MinLandHeight) { return false; }
            }

            // Avoid lava in the Ashlands.
            if (BiomeRegistry.HasLava(foundBiome) && hmap.IsLava(location)) { return false; }

            // Avoid player bases and warded areas.
            if ((bool)EffectArea.IsPointInsideArea(location, EffectArea.Type.PlayerBase)) { return false; }
            if (PrivateArea.m_allAreas.Any(a => a.IsInside(location, 0f))) { return false; }

            location.y += 0.5f;
            groundPoint = location;
            return true;
        }

        // -------------------------------------------------------------------------------------------------
        // Shared boss/minion spawn routine (reused by the reactive Nemesis path)
        // -------------------------------------------------------------------------------------------------

        // Spawn a full miniboss group (minions + boss) at a point. Applies the biome loot table to the boss; the
        // boss carries the SLS_NEMESIS_BOSS flag and (when provided) the pin id so its death removes the pin.
        internal static void SpawnMinibossGroup(NemesisMiniboss boss, Vector3 point, Heightmap.Biome biome, int extraLevelBonus, string pinId) {
            if (boss == null) { return; }
            List<ExtendedCharacterDrop> biomeLoot = null;
            BiomeRegistry.TryGetEntry(NemesisSystemData.SLE_Nemesis_Settings.NemesisBossLootTables, biome, out biomeLoot);
            Quaternion rot = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
            Logger.LogNemesis($"[NemesisRemote] SpawnMinibossGroup at {point} biome={biome} boss='{boss.BossSpawn?.Prefab}' minions={boss.Minions?.Count ?? 0} biomeLoot={(biomeLoot?.Count ?? 0)}");

            if (boss.BossSpawn != null) {
                // The boss hunts the nearest player like its minions do (their NemesisSpawns default to HuntPlayer,
                // while the shipped boss candidates say Alerted, which only ever had the boss stand and wait).
                RemoteNemesisSpawnSettings remote = NemesisSystemData.SLE_Nemesis_Settings?.RemoteSpawning;
                AI? bossAI = (remote == null || remote.BossesHuntPlayers) ? AI.HuntPlayer : (AI?)null;
                SpawnNemesisSpawn(boss.BossSpawn, point, rot, extraLevelBonus, biomeLoot, pinId, bossAI);
            }
            // Minions keep their own drops. They used to be given the boss's table as well, so a group of up to four
            // stacks of a dozen or more paid it out once per minion: thousands of coins where the boss alone drops hundreds.
            if (boss.Minions != null) {
                foreach (NemesisSpawn minion in boss.Minions) {
                    SpawnNemesisSpawn(minion, point, rot, extraLevelBonus, null, null);
                }
            }
        }

        // Spawn one NemesisSpawn group. A boss is created before this returns, so what called for it (a placeholder about to
        // delete itself) can rely on it being in the world; everything else is spread over the next frames.
        // creatureAIOverride replaces the spawn's own CreatureAI when given.
        internal static void SpawnNemesisSpawn(NemesisSpawn spawn, Vector3 basePoint, Quaternion rot, int levelBonus, List<ExtendedCharacterDrop> extraBiomeLoot, string pinId, AI? creatureAIOverride = null) {
            if (spawn == null || string.IsNullOrEmpty(spawn.Prefab)) { return; }
            // Looked up once for the whole group: every member would miss the same way.
            GameObject go = PrefabLookup.FindOrWarn(spawn.Prefab, "a Nemesis spawn");
            if (go == null) { return; }
            var offset = UnityEngine.Random.insideUnitCircle * 0.8f;
            Vector3 determinedSpawn = basePoint + new Vector3(offset.x, 0, offset.y);
            for (int i = 0; i < spawn.SpawnGroupSize; i++) {
                if (spawn.IsBoss) {
                    SpawnNemesisCreature(go, spawn, determinedSpawn, rot, levelBonus, extraBiomeLoot, pinId, creatureAIOverride);
                } else {
                    PacedSpawns.Enqueue(() => SpawnNemesisCreature(go, spawn, determinedSpawn, rot, levelBonus, extraBiomeLoot, pinId, creatureAIOverride));
                }
            }
        }

        // Instantiate and fully set up one creature of a NemesisSpawn group.
        private static void SpawnNemesisCreature(GameObject go, NemesisSpawn spawn, Vector3 determinedSpawn, Quaternion rot, int levelBonus, List<ExtendedCharacterDrop> extraBiomeLoot, string pinId, AI? creatureAIOverride) {
            GameObject cgo = GameObject.Instantiate(go, determinedSpawn, rot);
            Character spawnChara = cgo.GetComponent<Character>();
            if (spawnChara == null) { Logger.LogWarning($"[NemesisRemote] spawn '{spawn.Prefab}' has no Character component, skipping."); return; }
            Logger.LogNemesis($"[NemesisRemote] instantiated '{spawn.Prefab}' (boss={spawn.IsBoss}) at {determinedSpawn}");

            if (spawn.Faction != Character.Faction.TrainingDummy) {
                spawnChara.m_faction = spawn.Faction;
            }
            if (spawnChara.m_nview != null) {
                spawnChara.m_nview.GetZDO().Set(SLS_NEMESIS_SPAWN, true);
            }
            if (spawn.IsBoss) {
                spawnChara.m_boss = true;
                // Match vanilla bosses: keep the wide boss healthbar up within range even when the boss
                // de-alerts (otherwise EnemyHud.TestShow drops it the moment it loses aggro).
                spawnChara.m_dontHideBossHud = true;
                // Persist boss status so the wide boss healthbar survives reloads / shows on other clients.
                if (spawnChara.m_nview != null) {
                    spawnChara.m_nview.GetZDO().Set(SLS_NEMESIS_BOSS, true);
                    if (string.IsNullOrEmpty(pinId) == false) {
                        spawnChara.m_nview.GetZDO().Set(SLS_NEMESIS_PIN, pinId);
                    }
                }
            }
            if (string.IsNullOrEmpty(spawn.CustomName) == false && spawnChara.m_nview != null) {
                spawnChara.m_nview.GetZDO().Set(SLS_NAME, spawn.CustomName);
            }

            MonsterAI spawnAI = cgo.GetComponent<MonsterAI>();
            if (spawnAI != null) {
                CreatureSetupControl.ApplySpawnAI(spawnAI, creatureAIOverride ?? spawn.CreatureAI);
                if (spawn.DespawnIfNotAlerted) {
                    spawnAI.SetEventCreature(true);
                }
            }

            // Level generators (inline or referenced) roll a level that overrides ForcedLevel when configured.
            int rolledLevel = LevelGeneratorResolver.RollLevel(spawn.LevelupGenerators, spawn.LevelupGeneratorRefs);
            int spawnLevelOverride = rolledLevel > 0 ? rolledLevel : spawn.ForcedLevel;
            CharacterCacheEntry cce = CompositeLazyCache.GetAndSetLocalCache(spawnChara, requiredModifiers: spawn.RequiredModifiers, leveloverride: spawnLevelOverride);
            // Bounded by the same cap the over-level correction measures this creature against on its next load (m_boss
            // is already set above for a boss spawn); the bare MaxLevel is a star count and ignores the boss cap.
            LevelSelection.SelectCreatureBiomeSettings(cgo, out _, out _, out BiomeSpecificSetting spawnBiomeSettings, out Heightmap.Biome spawnBiome);
            cce.Level = Mathf.Min(levelBonus + cce.Level, LevelSelection.GetMaxCreatureLevel(spawnChara, cce.CreatureSettings, spawnBiomeSettings, spawnBiome));
            // Merge the spawn's overrides onto the fully-seeded cache dictionaries rather than replacing them,
            // so partial config (e.g. only BaseHealth) doesn't drop default keys like AttackSpeed/SpeedPerLevel
            // that other systems index directly.
            if (spawn.CreaturePerLevelValueModifiers != null) {
                foreach (var entry in spawn.CreaturePerLevelValueModifiers) {
                    cce.CreaturePerLevelValueModifiers[entry.Key] = entry.Value;
                }
            }
            if (spawn.CreatureBaseValueModifiers != null) {
                foreach (var entry in spawn.CreatureBaseValueModifiers) {
                    cce.CreatureBaseValueModifiers[entry.Key] = entry.Value;
                }
            }
            // Persist them as well: the cache entry above is session-local and is rebuilt from the biome and
            // creature settings alone on every reload and ownership handoff, which is what stripped remote
            // bosses of their extra health and damage after a server restart.
            CompositeLazyCache.SetStatOverrides(spawnChara, spawn.CreatureBaseValueModifiers, spawn.CreaturePerLevelValueModifiers);
            // Stored ahead of setup, which is what sets the modifiers up and so reads these.
            CreatureModifierOverrides.Set(spawnChara, spawn.ModifierOverrides);
            if (spawn.RequiredModifiers != null && spawn.RequiredModifiers.Count > 0) {
                cce.CreatureModifiers = spawn.RequiredModifiers;
                CompositeLazyCache.SetCreatureModifiers(spawnChara, spawn.RequiredModifiers);
            }
            CreatureSetupControl.CreatureSetup(spawnChara, cce.Level, delay: 0);

            // Merge the biome boss loot with any spawn-specific custom loot and persist to the ZDO.
            List<ExtendedCharacterDrop> mergedLoot = MergeLoot(spawn.CustomLoot, extraBiomeLoot);
            if (mergedLoot != null && mergedLoot.Count > 0) {
                LootSystemData.SetCustomLoot(spawnChara, mergedLoot);
            }
        }

        private static List<ExtendedCharacterDrop> MergeLoot(List<ExtendedCharacterDrop> primary, List<ExtendedCharacterDrop> extra) {
            bool hasPrimary = primary != null && primary.Count > 0;
            bool hasExtra = extra != null && extra.Count > 0;
            if (!hasPrimary && !hasExtra) { return null; }
            List<ExtendedCharacterDrop> merged = new List<ExtendedCharacterDrop>();
            if (hasPrimary) { merged.AddRange(primary); }
            if (hasExtra) { merged.AddRange(extra); }
            return merged;
        }

        // -------------------------------------------------------------------------------------------------
        // Cleanup (server, sls-nemesis-cleanup)
        // -------------------------------------------------------------------------------------------------

        // Non-empty sectors walked per frame, the slice vanilla's GetAllZDOsWithPrefabIterative takes.
        private const int CleanupSectorsPerFrame = 400;
        // The world a cleanup is walking, null when none is. Not a bool: a coroutine stopped along with its world never
        // reaches its finally, and a flag left set would refuse every cleanup in the next world loaded this session.
        private static ZDOMan cleanupWorld = null;

        internal class CleanupReport {
            internal int Spawners;
            internal int Bosses;
            internal int Creatures;
            internal int Pins;
            internal int TamedSkipped;
        }

        // Removes the Nemesis spawns in the world: dormant remote spawners, Nemesis bosses, their minions and the
        // reactive spawns, along with the bosses' map pins. A radius of 0 or less is the whole world; otherwise only
        // what lies within radius of center across the ground. Tamed creatures are left alone. Nothing drops loot.
        // Server only. A coroutine because it walks every ZDO in the world, a slice of sectors per frame. Reports null
        // when it could not run or the world closed under it.
        internal static IEnumerator CleanupNemesisSpawns(Vector3 center, float radius, Action<CleanupReport> onComplete) {
            if (IsCleanupRunning() || ZDOMan.instance == null || ZNetScene.instance == null) { onComplete?.Invoke(null); yield break; }
            cleanupWorld = ZDOMan.instance;
            try {
                bool wholeWorld = radius <= 0f;
                Vector2 centerXZ = new Vector2(center.x, center.z);
                int spawnerHash = SpawnerPrefabName.GetStableHashCode();
                HashSet<int> creatureHashes = CreaturePrefabHashes();

                CleanupReport report = new CleanupReport();
                List<ZDOID> doomed = new List<ZDOID>();
                HashSet<string> removedPins = new HashSet<string>();
                // Every pin a spawner or boss still carries, in range or not: a registry entry missing from this
                // is left over from a boss that is gone, and still counts against the spawn caps.
                HashSet<string> livePins = new HashSet<string>();

                List<ZDO>[] sectors = ZDOMan.instance.m_objectsBySector;
                int walked = 0;
                for (int i = 0; i < sectors.Length; i++) {
                    List<ZDO> sector = sectors[i];
                    if (sector == null) { continue; }
                    foreach (ZDO zdo in sector) {
                        if (zdo == null || zdo.IsValid() == false) { continue; }
                        int prefab = zdo.GetPrefab();
                        bool isSpawner = prefab == spawnerHash;
                        if (isSpawner == false && (creatureHashes.Contains(prefab) == false || IsNemesisSpawn(zdo) == false)) { continue; }

                        string pinId = zdo.GetString(SLS_NEMESIS_PIN, "");
                        if (pinId.Length > 0) { livePins.Add(pinId); }

                        if (wholeWorld == false) {
                            Vector3 pos = zdo.GetPosition();
                            if (Vector2.Distance(new Vector2(pos.x, pos.z), centerXZ) > radius) { continue; }
                        }
                        if (isSpawner) {
                            report.Spawners++;
                        } else if (zdo.GetBool(ZDOVars.s_tamed, false)) {
                            report.TamedSkipped++;
                            continue;
                        } else if (zdo.GetBool(SLS_NEMESIS_BOSS, false)) {
                            report.Bosses++;
                        } else {
                            report.Creatures++;
                        }
                        doomed.Add(zdo.m_uid);
                        if (pinId.Length > 0) { removedPins.Add(pinId); }
                    }

                    walked++;
                    if (walked % CleanupSectorsPerFrame == 0) {
                        yield return null;
                        // The world was closed (or reloaded) under the scan.
                        if (ZDOMan.instance == null || ZDOMan.instance.m_objectsBySector != sectors) { onComplete?.Invoke(null); yield break; }
                    }
                }

                foreach (NemesisBossPin pin in ActiveRemoteBosses.Values.ToList()) {
                    if (pin == null || livePins.Contains(pin.Id)) { continue; }
                    if (wholeWorld || Vector2.Distance(new Vector2(pin.Position.x, pin.Position.z), centerXZ) <= radius) {
                        removedPins.Add(pin.Id);
                    }
                }

                // Owned ones go at once; the rest are deleted by whoever simulates them, or by the server when nobody does.
                OwnerRoutedDestroy.Request(doomed);
                foreach (string pinId in removedPins) {
                    RemoveActiveBoss(pinId);
                }
                report.Pins = removedPins.Count;
                onComplete?.Invoke(report);
            } finally {
                cleanupWorld = null;
            }
        }

        internal static bool IsCleanupRunning() {
            return cleanupWorld != null && cleanupWorld == ZDOMan.instance;
        }

        // SLS_NEMESIS_SPAWN marks everything spawned since it was added. Older spawns are known by what they were
        // given: the boss flag, a custom loot table (only Nemesis spawns get one) or a generated minion's name.
        private static bool IsNemesisSpawn(ZDO zdo) {
            return zdo.GetBool(SLS_NEMESIS_SPAWN, false)
                || zdo.GetBool(SLS_NEMESIS_BOSS, false)
                || string.IsNullOrEmpty(zdo.GetString(SLS_CUSTOM_LOOT, "")) == false
                || NemesisMiniBossManager.IsUnflaggedMinion(zdo);
        }

        // Every non-player creature prefab, so the scan only reads ZDO fields on creatures.
        private static HashSet<int> CreaturePrefabHashes() {
            HashSet<int> hashes = new HashSet<int>();
            foreach (KeyValuePair<int, GameObject> prefab in ZNetScene.instance.m_namedPrefabs) {
                if (prefab.Value == null || prefab.Value.GetComponent<Character>() == null || prefab.Value.GetComponent<Player>() != null) { continue; }
                hashes.Add(prefab.Key);
            }
            return hashes;
        }
    }
}
