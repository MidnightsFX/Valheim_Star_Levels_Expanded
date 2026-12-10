using StarLevelSystem.common;
using StarLevelSystem.modules.Exclusion;
using System.Collections.Generic;
using UnityEngine;
using static StarLevelSystem.common.DataObjects;

namespace StarLevelSystem.modules.NemesisSystem {
    // The dormant "sky object" the server places for a remote boss. The owner's copy drops the stored boss and
    // minions onto the ground below once the area around it has loaded, then destroys itself.
    internal class NemesisRemoteSpawner : MonoBehaviour {
        private ZNetView znv;

        private const string KeyBoss = "SLS_NRS_BOSS";
        private const string KeyBiome = "SLS_NRS_BIOME";
        private const string KeyPlaced = "SLS_NRS_PLACED";

        // Seconds rather than frames, so a 15 fps server waits as long as a 60 fps client, for terrain colliders and
        // nearby objects to settle before the group lands.
        private const float WarmupSeconds = 2f;
        private float warmup = 0f;
        private string waitingFor;
        private bool removedSelf;

        private static readonly List<ZDO> ZoneObjects = new List<ZDO>();

        public void Awake() {
            znv = GetComponent<ZNetView>();
            ZDO zdo = znv != null ? znv.GetZDO() : null;
            bool hasBoss = zdo != null && !string.IsNullOrEmpty(zdo.GetString(KeyBoss, ""));
            Logger.LogNemesis($"[NemesisRemote] spawner loaded at {transform.position} owner={(znv != null && znv.IsOwner())} hasBossData={hasBoss}");
        }

        public void OnDestroy() {
            // ZNetScene resets the ZDO before destroying the object, so its KeyPlaced can't be read here.
            if (removedSelf) { return; }
            Logger.LogNemesis($"[NemesisRemote] spawner at {transform.position} unloaded while dormant; it comes back with its area.");
        }

        // Server-side, immediately after Instantiate: write the boss payload onto the ZDO.
        public void Setup(NemesisMiniboss boss, Heightmap.Biome biome, string pinId, string bossName) {
            if (znv == null) { znv = GetComponent<ZNetView>(); }
            if (znv == null || znv.GetZDO() == null) { return; }
            znv.GetZDO().Set(KeyBoss, DataObjects.yamlSerializer.Serialize(boss));
            znv.GetZDO().Set(KeyBiome, (int)biome);
            znv.GetZDO().Set(SLS_NEMESIS_PIN, pinId ?? "");
            znv.GetZDO().Set(SLS_NAME, bossName ?? "");
            znv.GetZDO().Set(KeyPlaced, false);
        }

        public void Update() {
            if (znv == null || !znv.IsValid()) { return; }

            // The placeholder is persistent, so the server hands it to a player as soon as it lies in that player's
            // active area (ZDOMan.ReleaseNearbyZDOS), and that player's copy spawns the boss. Claiming it here would be
            // a client-side ownership change, which SLS never makes.
            if (!znv.IsOwner()) {
                long owner = znv.GetZDO().GetOwner();
                Waiting(owner == 0 ? "no player has been given it yet" : $"player {owner} owns it");
                return;
            }

            if (!IsSpawnAreaReady(transform.position)) {
                Waiting("its area is still loading");
                return;
            }

            if (warmup < WarmupSeconds) {
                if (warmup == 0f) { Logger.LogNemesis($"[NemesisRemote] spawner at {transform.position} is ready; spawning in {WarmupSeconds} seconds."); }
                warmup += Time.deltaTime;
                return;
            }
            SpawnAndDestroy();
        }

        private void Waiting(string reason) {
            if (reason == waitingFor) { return; }
            waitingFor = reason;
            Logger.LogNemesis($"[NemesisRemote] spawner at {transform.position} is waiting: {reason}.");
        }

        // ZNetScene.IsAreaReady wants every object in the 3x3 zones around a point built. At the lowest simulation
        // distance the game hands a player persistent objects in the next zone while building nothing two zones out (and
        // the diagonal at the next setting), so a spawner the player owned could wait for good. The group lands within a
        // metre of the spawner: only its own zone has to be built, plus each neighbour that is loaded, as
        // TerrainComp.IsAreaReadyForSnow checks.
        private static bool IsSpawnAreaReady(Vector3 position) {
            ZoneSystem zones = ZoneSystem.instance;
            ZNetScene scene = ZNetScene.instance;
            if (zones == null || scene == null || ZDOMan.instance == null) { return false; }

            Vector2s zone = ZoneSystem.GetZone(position);
            if (!zones.IsZoneLoaded(zone)) { return false; }

            SimulationDistance zoneOnly = new SimulationDistance(0, 0);
            for (int dy = -1; dy <= 1; dy++) {
                for (int dx = -1; dx <= 1; dx++) {
                    Vector2s neighbour = new Vector2s(zone.x + dx, zone.y + dy);
                    if (!zones.IsZoneLoaded(neighbour)) { continue; }

                    ZoneObjects.Clear();
                    ZDOMan.instance.FindSectorObjects(neighbour, zoneOnly, ZoneObjects);
                    foreach (ZDO zdo in ZoneObjects) {
                        if (scene.IsPrefabZDOValid(zdo) && !scene.FindInstance(zdo)) { return false; }
                    }
                }
            }
            return true;
        }

        private void SpawnAndDestroy() {
            string bossYaml = znv.GetZDO().GetString(KeyBoss, "");
            NemesisMiniboss boss = null;
            if (!string.IsNullOrEmpty(bossYaml)) {
                try { boss = DataObjects.yamlDeserializer.Deserialize<NemesisMiniboss>(bossYaml); }
                catch (System.Exception ex) { Logger.LogWarning($"Nemesis remote spawner failed to read its boss data: {ex.Message}"); }
            }
            Heightmap.Biome biome = (Heightmap.Biome)znv.GetZDO().GetInt(KeyBiome, 0);
            string pinId = znv.GetZDO().GetString(SLS_NEMESIS_PIN, "");

            // Drop from the sky placeholder down to the ground beneath it.
            Vector3 point = transform.position;
            if (WorldProtection.FindSpawnFloor(transform.position, out float floorHeight)) {
                point.y = floorHeight;
            }

            // Another mod can have protected the spot since it was scouted. The boss is dropped with its placeholder and
            // pin, which frees its slot under the caps for a later cycle to scout elsewhere.
            if (WorldProtection.IsArea(point, Protect.Spawns)) {
                Logger.LogNemesis($"Remote spawner at {point} is where another mod keeps spawns out; removing it without spawning.");
                NemesisRemoteSpawnControl.ReportBossGone(pinId);
                DestroySelf();
                return;
            }

            if (boss != null) {
                NemesisRemoteSpawnControl.SpawnMinibossGroup(boss, point, biome, 0, pinId);
                Logger.LogNemesis($"Remote spawner materialized boss '{boss.BossSpawn?.CustomName}' ({biome}) at {point}");
            } else {
                Logger.LogWarning("Nemesis remote spawner had no boss data; destroying without spawning.");
            }

            znv.GetZDO().Set(KeyPlaced, true);
            DestroySelf();
        }

        private void DestroySelf() {
            if (ZNetScene.instance != null) {
                removedSelf = true;
                znv.ClaimOwnership();
                ZNetScene.instance.Destroy(gameObject);
            }
        }
    }
}
