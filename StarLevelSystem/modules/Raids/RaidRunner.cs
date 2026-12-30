using Jotunn.Managers;
using Splatform;
using StarLevelSystem.common;
using StarLevelSystem.Data;
using StarLevelSystem.modules.CreatureSetup;
using StarLevelSystem.modules.Exclusion;
using StarLevelSystem.modules.LevelSystem;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static StarLevelSystem.common.DataObjects;

namespace StarLevelSystem.modules.Raids {
    public class RaidRunner : MonoBehaviour {
        internal ZNetView Znet;

        internal RaidZNetProperty RunningRaid;
        internal DoubleZNetProperty RaitStartTime;
        internal ListVectorZNetProperty RaidSpawnPoints;
        internal BoolZNetProperty RaidSpawnPointsReady;
        internal BoolZNetProperty RaidSpawnPointsGenerating;
        // When the current spawn-point search began (ZNet seconds), so an owner can tell a search that is still running
        // somewhere from one whose machine is gone. See SpawnSearchOverdue.
        internal DoubleZNetProperty RaidSpawnPointsGeneratingStart;
        internal RaidMonitorListZNetProperty ActiveRaidSpawns;
        // True only once the raid has actually committed (spawn points validated + start message sent). Gates the
        // forced environment so a raid that aborts during spawn-point search never changes the weather.
        internal BoolZNetProperty RaidStarted;
        // Time (ZNet seconds) at which the raid finished and began winding down; 0 while the raid is still running.
        // ZDO-backed so wind-down survives owner-handoff and so all in-range clients can stop forcing the environment.
        internal DoubleZNetProperty RaidWindDownStart;
        // Stamped by StartRaid on every runner started since the prefab became registered with ZNetScene. A runner
        // ZNetScene rebuilds from a ZDO without it was written by an earlier version, when no machine could
        // reconstruct it; Update deletes those. See RaidControl.LoadAssets.
        internal BoolZNetProperty RunnerRegistered;

        private bool networkReady;
        private double Endtime = 0;

        // Carries a finished spawn-point search to the runner's owner when the machine that ran it no longer is.
        private const string RPC_SpawnPointsFound = "SLS_RaidSpawnPointsFound";
        // How long a spawn-point search may run before the owner assumes it was lost and starts another. A search yields
        // 0.1s every 10 failed attempts and gives up after roughly 200 + 3 * EventRange of them, so even one that finds
        // nothing ends in about 5s at the default 96m range. The growing search (RaidSpawnSearchGrowsPastBases) stops at
        // the edge of reach instead, which it gets to in a similar time. Starting a second search early costs only the
        // work: the first result to arrive is kept (see StoreSpawnPoints).
        private const double SpawnSearchTimeoutSeconds = 60d;

        // ZDO-backed values cached against the ZDO's DataRevision. Every BinaryFormatter-based
        // ZNetProperty.Get() is a full deserialize, and Update used to run several of them on every
        // machine on every frame for the whole raid duration (plus an unconditional Set that
        // re-replicated the spawner list to all peers at frame rate). The revision only changes when
        // something was actually written, so these stay in sync at a fraction of the cost.
        private uint cachedDataRevision = uint.MaxValue;
        private RaidDefinition raidCache;
        // True when the ZDO's raid definition or spawner list threw on deserialize; see RefreshZDataCache.
        private bool raidUnreadable;
        private string raidEnvNameCache;
        private bool raidStartedCache;
        private bool runnerRegisteredCache;
        private double windDownStartCache;
        private double raidStartTimeCache;
        private bool spawnPointsReadyCache;
        private bool spawnPointsGeneratingCache;
        private double spawnPointsGeneratingStartCache;
        private List<SerializableVector3> spawnPointsCache;
        // Derived rather than stored on the ZDO: every machine works it out from the same replicated spawn points.
        private float areaRadiusCache;
        private List<RaidMonitor> activeSpawnsCache = new List<RaidMonitor>();

        private void RefreshZDataCache() {
            ZDO zdo = Znet.GetZDO();
            if (zdo == null || zdo.DataRevision == cachedDataRevision) { return; }
            cachedDataRevision = zdo.DataRevision;
            // The raid definition and the spawner list are BinaryFormatter payloads of SLS types. A runner saved by
            // a build whose shape of those types differs throws here, and an exception out of Update on every frame
            // left the runner -- with its pins on every client in range -- in place and unendable. Flag it instead;
            // the owner deletes a flagged runner (see Update).
            try {
                raidCache = RunningRaid.Get();
                raidUnreadable = false;
            } catch (Exception e) {
                if (raidUnreadable == false) { Logger.LogWarning($"The raid runner at {transform.position} holds a raid definition this build cannot read; it will be deleted. {e.Message}"); }
                raidCache = null;
                raidUnreadable = true;
            }
            raidEnvNameCache = raidCache != null ? VanillaEnvironmentName(raidCache.ForceEnvironment) : null;
            raidStartedCache = RaidStarted.Get();
            runnerRegisteredCache = RunnerRegistered.Get();
            windDownStartCache = RaidWindDownStart.Get();
            raidStartTimeCache = RaitStartTime.Get();
            spawnPointsReadyCache = RaidSpawnPointsReady.Get();
            spawnPointsGeneratingCache = RaidSpawnPointsGenerating.Get();
            spawnPointsGeneratingStartCache = RaidSpawnPointsGeneratingStart.Get();
            spawnPointsCache = RaidSpawnPoints.Get();
            areaRadiusCache = raidCache == null ? 0f : RaidControl.RaidAreaRadius(raidCache.EventRange, transform.position, spawnPointsCache);
            try {
                activeSpawnsCache = ActiveRaidSpawns.Get();
            } catch (Exception e) {
                if (raidUnreadable == false) { Logger.LogWarning($"The raid runner at {transform.position} holds spawner state this build cannot read; it will be deleted. {e.Message}"); }
                activeSpawnsCache = new List<RaidMonitor>();
                raidUnreadable = true;
            }
        }

        // Read-only views of the replicated raid state, for the HUD event banner and sls-raid-clear-pins.
        internal RaidDefinition CurrentRaid => raidCache;
        internal bool IsActive => raidStartedCache && raidCache != null && IsWindingDown() == false;
        internal double SecondsSinceStart => ZNet.instance == null ? 0d : ZNet.instance.GetTimeSeconds() - raidStartTimeCache;
        // How far the raid's area reaches: its EventRange, or further when its spawns came from further out. See
        // RaidControl.RaidAreaRadius.
        internal float AreaRadius => areaRadiusCache;
        private List<RaidMonitor> RaidSpawners = new List<RaidMonitor>();
        // Creatures of this raid still waiting in PacedSpawns, and whether any have been created since the spawner list
        // was last written to the ZDO.
        private int pendingSpawns;
        private bool spawnsUnsaved;
        // The environment name this runner last wrote into EnvMan.m_forceEnv, so teardown can release the
        // override without stomping one another system has taken over since. Null when we hold no override.
        private string forcedEnvName;

        // This machine's local map pins for the raid. Every client holding the runner draws its own from the replicated
        // raid state (see Update); nothing about them is networked.
        private Minimap.PinData AreaPin;
        private Minimap.PinData IconPin;

        public void Awake() {
            Znet = this.GetComponent<ZNetView>();

            if ((bool)Znet) {
                ConnectZData();
                // Here rather than in ConnectZData, which Update can call again; a second Register throws.
                Znet.Register<ZPackage>(RPC_SpawnPointsFound, ReceiveSpawnPoints);
            }
        }


        public void Update() {
            if (RunningRaid == null || Znet.IsValid() == false) { return; }

            RefreshZDataCache();

            // A runner rebuilt from a ZDO written before the prefab was registered (1.13.0 and earlier) is a
            // leftover: its raid ended long ago, or its owner left before EndRaid could delete it, and until now no
            // machine could load it -- every client near it logged "Missing prefab hash" on every object pass
            // instead. There is nothing worth resuming, so its owner deletes it along with its ZDO. This runs ahead of
            // the vanilla-raid gate so the leftovers go even where SLS raids are off.
            //
            // Only the owner: every other machine just leaves it alone. This used to run on whichever machine loaded it
            // first, and EndRaid claims the runner before deleting it -- a client taking an object the server assigns,
            // once per player standing nearby. Nothing is lost by waiting. The runner is persistent, so the server hands
            // an unowned one to a peer that has it in its active area within a couple of seconds
            // (ZDOMan.ReleaseNearbyZDOS), and that peer has it loaded and deletes it on its next Update. Returning here
            // also keeps a non-owner from treating a leftover's state as a live raid (pins, weather) in the meantime.
            if (runnerRegisteredCache == false) {
                if (Znet.IsOwner()) {
                    Logger.LogRaid($"Deleting a raid runner left behind by an earlier version at {transform.position}.");
                    EndRaid(destroyCreatures: false);
                }
                return;
            }

            if (ValConfig.UseVanillaRaidConfiguration.Value == true) { return; }
            RaidDefinition raid = raidCache;

            // Force the raid environment only once the raid has actually committed, so an aborted raid (e.g. no
            // valid spawn points) never flips the weather and then snaps it back.
            // While the raid runs, force its environment for all in-range clients. Once it winds down, hand the
            // override back (mirrors OnDestroy) so the weather returns to normal immediately instead of lingering
            // until the runner is finally destroyed at the end of the wind-down window.
            //
            // Active-raid registration lives here, above the owner gate, because AnyActiveRaid() is a per-client
            // fact that MonsterAI consults on whichever client owns a creature's ZDO -- not necessarily the runner's
            // owner. Registering only on the owner meant that as soon as a second player took ownership of a raid
            // creature, InEvent()/HaveActiveEvent() went false on their machine and MonsterAI cleared huntplayer and
            // walked the creature off to despawn. Both calls are idempotent HashSet ops, and raidStartedCache /
            // windDownStartCache are ZDO-backed so they already replicate to non-owners via RefreshZDataCache.
            //
            // Map pins live here for the same reason. They are local Minimap entries, so adding them only on the
            // owner at commit meant no other player ever saw the raid on their map, and neither did a player who
            // inherited ownership or reloaded into a raid that was already running.
            //
            // Gated on a readable definition: a started runner whose raid cannot be read is about to be deleted by
            // its owner, and must not be reported as an active event or hold the weather in the meantime.
            if (raidStartedCache && raid != null) {
                if (IsWindingDown()) {
                    ReleaseForcedEnvironment();
                    RaidControl.UnregisterActiveRaid(this);
                    RemoveExistingMapPins();
                } else {
                    ForceEnvironment(raidEnvNameCache);
                    RaidControl.RegisterActiveRaid(this);
                    AddMapPins(this.transform.position, raid);
                }
            }

            if (Znet.IsOwner() == false) { return; }

            // Network data is required before we start performing actions
            if (networkReady == false) { ConnectZData(); }

            // A runner whose stored raid or spawner state this build cannot read has nothing it can resume. The
            // definition is written in StartRaid in the same frame the runner is created, and every peer receives
            // it with the ZDO, so a started runner with no definition is the same case. Delete it rather than hold
            // it -- and its map pins on every client in range -- open forever.
            if (raidUnreadable || (raidStartedCache && raid == null)) {
                Logger.LogWarning($"Deleting the raid runner at {transform.position}: its raid state could not be read.");
                EndRaid(destroyCreatures: false);
                return;
            }

            // Wait until the raid definition has replicated.
            if (raid == null) { return; }

            if (spawnPointsReadyCache == false && spawnPointsGeneratingCache == false) {
                StartSpawnPointSearch(raid);
                return;
            }

            // Wait until raid positions are identified. The search runs on the machine that owned the runner when it
            // began, which can leave the game (or unload the runner) before it finishes; then nothing would ever set the
            // ready flag, and the raid sat here for good. Once a search is long overdue, start another.
            if (spawnPointsReadyCache == false && spawnPointsGeneratingCache == true) {
                if (SpawnSearchOverdue()) {
                    Logger.LogRaid($"Raid spawn-point search at {transform.position} never finished; searching again.");
                    StartSpawnPointSearch(raid);
                }
                return;
            }

            if (spawnPointsReadyCache) {
                List<SerializableVector3> determinedSpawnPoints = spawnPointsCache;
                if (determinedSpawnPoints == null || determinedSpawnPoints.Count == 0) {
                    Logger.LogRaid($"Raid failed to find any valid spawn points, stopping raid.");
                    EndRaid(destroyCreatures: false);
                    return;
                }
            }

            // Raid is resuming, reconnecting or continuing to run
            if (activeSpawnsCache.Count > 0) {
                if (Endtime == 0) { Endtime = raidStartTimeCache + raid.Duration; }
                if (RaidSpawners.Count != activeSpawnsCache.Count) {
                    RaidSpawners = activeSpawnsCache;
                }

                bool spawnWindowClosed = Endtime < ZNet.instance.GetTimeSeconds();
                bool spawnersDirty = false;

                // Spawn creatures
                foreach (RaidMonitor rmonitor in RaidSpawners) {
                    if (spawnWindowClosed) { continue; }
                    if (rmonitor.RaidSpawnDef.MaxSpawnTriggers > 0
                        && rmonitor.TriggerCount >= rmonitor.RaidSpawnDef.MaxSpawnTriggers) {
                        continue;
                    }
                    if (rmonitor.NextSpawn > ZNet.instance.GetTimeSeconds()) {
                        continue;
                    }

                    Logger.LogRaid($"Checking {rmonitor.RaidSpawnDef.PrefabName} spawn timer: {rmonitor.NextSpawn} < {ZNet.instance.GetTimeSeconds()}");
                    rmonitor.NextSpawn = ZNet.instance.GetTimeSeconds() + rmonitor.RaidSpawnDef.SpawnInterval;
                    spawnersDirty = true;
                    // Update/remove null entries in the tracked ZDOIDs
                    List<ZDOID> connectedSpawns = rmonitor.GetSpawnedZDOIDs().Where(x => ZDOMan.instance.GetZDO(x) != null).ToList();
                    Logger.LogRaid($"Found {connectedSpawns.Count} alive creatures");

                    // Strict comparison: <= let a group start while already AT the cap, so the
                    // effective ceiling was MaxSpawned + SpawnGroupSize (and MaxSpawned 0 still
                    // spawned one group).
                    if (connectedSpawns.Count < rmonitor.RaidSpawnDef.MaxSpawned) {
                        List<SerializableVector3> spawnPoints = spawnPointsCache;
                        GameObject creaturePrefab = PrefabLookup.FindOrWarn(rmonitor.RaidSpawnDef.PrefabName, "a raid wave spawn");
                        if (creaturePrefab == null) { continue; }

                        // Check spawn chance
                        float chance = UnityEngine.Random.Range(0, 100f);
                        if (rmonitor.RaidSpawnDef.SpawnChance < chance) {
                            Logger.LogRaid($"{rmonitor.RaidSpawnDef.PrefabName} Failed spawn chance roll {rmonitor.RaidSpawnDef.SpawnChance} < {chance}");
                            continue;
                        }
                        if (PickSpawnPoint(spawnPoints, out Vector3 selectedSpawn) == false) {
                            Logger.LogRaid($"{rmonitor.RaidSpawnDef.PrefabName} has no spawn point left outside places another mod keeps spawns out; skipping this group.");
                            continue;
                        }
                        rmonitor.TriggerCount += 1;
                        // Do custom level if custom level chances are set. Level generators (inline or referenced)
                        // take precedence and overwrite the spawn's configured levelup chances when present.
                        SortedDictionary<int, float> levelupChance = LevelGeneratorResolver.BuildLevelupChance(rmonitor.RaidSpawnDef.LevelupGenerators, rmonitor.RaidSpawnDef.LevelupGeneratorRefs, out float generatorNight);
                        if (levelupChance == null) {
                            levelupChance = LevelSelection.DetermineLevelupChance(null, null, rmonitor.RaidSpawnDef.CustomCreatureLevelUpChance, 1f, false, out generatorNight);
                        }
                        SortedDictionary<int, float> levelupDistanceBonus = LevelSelection.DetermineDistanceBonus(selectedSpawn);
                        // LevelMax 0 means the entry sets no cap of its own: MaxLevel from the main .cfg applies (stars + 1).
                        int raidLevelCap = rmonitor.RaidSpawnDef.LevelMax > 0 ? rmonitor.RaidSpawnDef.LevelMax : ValConfig.MaxLevel.Value + 1;

                        rmonitor.StoreZDOIDS(connectedSpawns);
                        for (int i = 0; i < rmonitor.RaidSpawnDef.SpawnGroupSize; i++) {
                            pendingSpawns++;
                            PacedSpawns.Enqueue(() => {
                                pendingSpawns--;
                                SpawnRaidCreature(rmonitor, creaturePrefab, selectedSpawn, levelupChance, levelupDistanceBonus, generatorNight, raidLevelCap);
                            });
                        }
                    }
                }

                // Persist per-spawner state mutations (NextSpawn, TriggerCount, tracked ZDOIDs) so they
                // survive owner-handoff - but only when something actually changed. An unconditional Set
                // here rewrote and re-replicated the whole spawner list to every peer on every owner frame.
                // The creatures of a group arrive over several frames, so theirs waits for the last of them.
                if (spawnersDirty || (spawnsUnsaved && pendingSpawns == 0)) { SaveSpawners(); }

                // Raid is over (or waiting on defeat)
                if (spawnWindowClosed) {
                    if (IsWindingDown()) {
                        UpdateWindDown();
                    } else if (ShouldWindDown(raid)) {
                        BeginWindDown(raid);
                    }
                }

                // If we are maintaining a raid, we skip to prevent multiple starts etc
                return;
            }

            // Spawn is setup, let the raid commence
            double startTime = ZNet.instance.GetTimeSeconds();
            RaitStartTime.Set(startTime);
            Endtime = startTime + raid.Duration;
            AddMapPins(this.transform.position, raid);
            Player.MessageAllInRange(this.transform.position, AreaRadius * 1.5f, MessageHud.MessageType.Center, raid.StartMessage);

            // The raid is now committed. Flip the flag (gates the forced environment above), start our own music,
            // and tell the server to set the cooldown + broadcast music to nearby clients. Everything above this
            // point is side-effect-free, so a raid that aborted before here left no visible trace.
            RaidStarted.Set(true);
            RaidControl.RegisterActiveRaid(this);
            if (MusicMan.instance != null) { MusicMan.instance.TriggerMusic(VanillaMusicName(raid.ForceMusic)); }
            SendRaidCommitConfirmation(raid, this.transform.position);

            // Start all of the spawners
            RaidSpawners.Clear();
            foreach (var spawner in raid.Spawns) {
                RaidSpawners.Add(new RaidMonitor() { RaidSpawnDef = spawner, NextSpawn = ZNet.instance.GetTimeSeconds() + spawner.InitalSpawnDelay });
            }
            ActiveRaidSpawns.Set(RaidSpawners);

            foreach(Player player in SLSExtensions.GetPlayersInRange(this.transform.position, AreaRadius * 1.5f)) {
                player.ShowTutorial("randomevent", false);
            }
        }

        private void SaveSpawners() {
            spawnsUnsaved = false;
            ActiveRaidSpawns.Set(RaidSpawners);
        }

        // Runs from PacedSpawns, some frames after the group came due: by then the raid can have ended, or the runner
        // been unloaded or handed to another machine, and only its owner may add to it.
        private void SpawnRaidCreature(RaidMonitor rmonitor, GameObject creaturePrefab, Vector3 position, SortedDictionary<int, float> levelupChance, SortedDictionary<int, float> levelupDistanceBonus, float generatorNight, int levelCap) {
            if (this == null || Znet == null || Znet.IsValid() == false || Znet.IsOwner() == false) { return; }

            RaidSpawnEntry spawn = rmonitor.RaidSpawnDef;
            int level = 0;
            if (spawn.UseRaidLevelSystem) {
                level = LevelSelection.DetermineLevelRollResult(UnityEngine.Random.Range(0f, 100f), levelCap, levelupChance, levelupDistanceBonus, 1, LevelGeneratorResolver.NightFactor(generatorNight));
                // LevelMin is a floor on the roll, under the cap.
                level = Mathf.Min(Mathf.Max(level, spawn.LevelMin), levelCap);
                Logger.LogRaid($"Spawning {spawn.PrefabName} at {position} level {level}");
            } else {
                Logger.LogRaid($"Spawning {spawn.PrefabName} at {position}");
            }
            // Yaw only, as vanilla spawners do. Random.rotation also rolls pitch and roll, and physics never
            // rights a character (its body's rotation is frozen): Character.UpdateRotation scales its turn
            // rate by the remaining yaw error, so a tipped creature only straightens while it is turning.
            Quaternion rotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
            GameObject spawnedCreature = GameObject.Instantiate(creaturePrefab, position, rotation);

            // Not every configured prefab is a creature: army_charred_spawners spawns Spawner_CharredStone, a
            // destructible obelisk with no MonsterAI and no Character.
            MonsterAI mAI = spawnedCreature.GetComponent<MonsterAI>();
            if (mAI != null) {
                mAI.SetEventCreature(true);
                CreatureSetupControl.ApplySpawnAI(mAI, spawn.CreatureAI);
            }

            Character chara = spawnedCreature.GetComponent<Character>();
            if (chara != null) {
                if (spawn.Faction != Character.Faction.TrainingDummy) {
                    chara.m_faction = spawn.Faction;
                }
                // Stored ahead of setup, which is what sets the modifiers up and so reads these.
                CreatureModifierOverrides.Set(chara, spawn.ModifierOverrides);
                CreatureSetupControl.CreatureSpawnerSetup(chara, level, false, requiredModifiers: spawn.RequiredModifiers, notAllowedModifiers: spawn.ModifiersNotAllowed);
            }

            // Still track non-creature spawns so MaxSpawned and the wind-down cleanup cover them.
            ZNetView spawnedView = spawnedCreature.GetComponent<ZNetView>();
            if (spawnedView == null || spawnedView.IsValid() == false) {
                Logger.LogWarning($"Raid spawn '{spawn.PrefabName}' has no valid ZNetView and cannot be tracked by the raid.");
                return;
            }
            rmonitor.SpawnedCreatures.Add(spawnedView.GetZDO().m_uid.ToString());
            spawnsUnsaved = true;
        }

        // Runs however the runner goes away: EndRaid here, another machine ending the raid (ZNetScene.OnZDODestroyed),
        // or ZNetScene simply unloading it because this player moved out of range or logged out. In the last case the
        // raid is still running for everyone else, so this only undoes what this machine did locally. Deleting the
        // raid's creatures used to happen here as well, which force-deleted any raid creature still loaded around a
        // player who walked away. ZNetScene resets the ZDO before destroying on all of those paths, so nothing here may
        // read a ZNetProperty.
        public void OnDestroy() {
            // No longer an active raid; drop registration so SLS stops reporting an active event for its creatures.
            RaidControl.UnregisterActiveRaid(this);
            RemoveExistingMapPins();
            StopRaidMusic();
            ReleaseForcedEnvironment();

            // Every sanctioned teardown -- EndRaid, OnZDODestroyed, range unload, ZNetScene.Shutdown on logout/quit --
            // resets the view first, so a view that still holds its ZDO means something destroyed this component (or
            // raw-destroyed its GameObject) directly, e.g. a Destroy(this). Take the GameObject and ZNetView down with it
            // so the script never goes on its own again. On the owner that also deletes the ZDO; elsewhere ZNetScene
            // just recreates a working runner from the ZDO next frame.
            if (Znet != null && Znet.IsValid() && ZNetScene.instance != null && ZDOMan.instance != null) {
                Logger.LogWarning("RaidRunner was destroyed without its network object; destroying the raid object through ZNetScene. Use EndRaid to end a raid.");
                ZNetScene.instance.Destroy(gameObject);
            }
        }

        // Ends the raid for everyone: optionally force-deletes its tracked creatures, then destroys the runner together
        // with its ZDO so every other machine's copy goes too. This is the only real teardown -- OnDestroy alone never
        // ends a raid. Creatures are cleaned up first because the ZDO-backed spawner list is unreadable once
        // ZNetScene.Destroy has reset the view.
        //
        // These paths used to call ZNetScene.Destroy(this), which binds to UnityEngine.Object.Destroy(Object) and
        // removed only this component: the GameObject and its persistent ZDO stayed behind, so every finished raid
        // left a runner in the world save that came back to life whenever its area was next loaded.
        internal void EndRaid(bool destroyCreatures) {
            if (destroyCreatures) { ForceDestroyTrackedCreatures(); }
            if (ZNetScene.instance == null) {
                Destroy(gameObject);
                return;
            }
            // ZNetScene.Destroy only deletes the ZDO for its owner.
            if (Znet != null && Znet.IsValid()) { Znet.ClaimOwnership(); }
            ZNetScene.instance.Destroy(gameObject);
        }

        // MusicMan.StopMusic stops whatever is playing, so only stop the track this raid forced. A player walking out
        // of range must not lose boss, location or another event's music.
        private void StopRaidMusic() {
            if (MusicMan.instance == null || raidCache == null) { return; }
            string raidMusic = VanillaMusicName(raidCache.ForceMusic);
            if (MusicMan.instance.m_triggerMusic == raidMusic) { MusicMan.instance.m_triggerMusic = null; }
            if (MusicMan.instance.GetCurrentMusic() == raidMusic) { MusicMan.instance.StopMusic(); }
        }

        // Whether the raid has finished and entered its wind-down phase (creatures dispersing). ZDO-backed so it is
        // consistent across owner-handoff and readable by all in-range clients. Reads the DataRevision-gated
        // cache; BeginWindDown's Set bumps the revision, so the transition is picked up on the next Update.
        private bool IsWindingDown() {
            return windDownStartCache > 0;
        }

        private float nextDefeatCheck = 0f;

        // Whether a raid whose spawn window has closed should begin winding down now.
        //
        // This used to also require that some spawner had been triggered at least MaxSpawned times ("spawned its
        // full set once"). Triggers only fire while the window is open, and are held back by the alive cap and
        // the spawn chance, so any raid whose players killed slowly -- or whose SpawnInterval could never fit
        // MaxSpawned triggers into its Duration at all (foresttrolls: 9 needed, 6 possible) -- could not satisfy
        // it once the window closed, and nothing could satisfy it later. The runner then sat there for good: its
        // creatures kept hunting, its pins, music and forced weather stayed, and as a persistent ZDO it came back
        // after every restart, while each later raid at the same base stacked another set of pins on top.
        //
        // After its Duration the raid stays active until its tracked creatures are dead, for at most
        // GlobalSettings.PauseBeforeCompleted -- or RaidActiveTillDefeatedMaxSeconds for a raid with
        // RaidActiveTillDefeated set. Killing the last of them ends it straight away.
        private bool ShouldWindDown(RaidDefinition raid) {
            double graceSeconds = raid.RaidActiveTillDefeated
                ? ValConfig.RaidActiveTillDefeatedMaxSeconds.Value
                : RaidsData.SLE_Raid_Settings?.GlobalSettings?.PauseBeforeCompleted ?? new GlobalRaidSettings().PauseBeforeCompleted;
            if (graceSeconds <= 0d) { return true; }
            // Once a second: the alive check re-parses every tracked ZDOID from its string form.
            if (Time.time < nextDefeatCheck) { return false; }
            nextDefeatCheck = Time.time + 1f;
            if (pendingSpawns == 0 && CountTrackedCreaturesAlive() == 0) {
                Logger.LogRaid($"{raid.Name} creatures have all been defeated.");
                return true;
            }
            if (ZNet.instance.GetTimeSeconds() > Endtime + graceSeconds) {
                Logger.LogRaid($"{raid.Name} has waited {graceSeconds:0}s past its duration for its remaining creatures to be defeated; ending it now.");
                return true;
            }
            return false;
        }

        // Tracked raid creatures whose ZDO this machine still knows. A creature that died or despawned had its ZDO
        // destroyed, so it drops out; one that streamed out of range keeps its ZDO here and still counts.
        private int CountTrackedCreaturesAlive() {
            if (ZDOMan.instance == null) { return 0; }
            int alive = 0;
            foreach (RaidMonitor rmonitor in RaidSpawners) {
                foreach (ZDOID spawned in rmonitor.GetSpawnedZDOIDs()) {
                    if (ZDOMan.instance.GetZDO(spawned) != null) { alive++; }
                }
            }
            return alive;
        }

        // Called once when the raid completes. Performs the player-facing teardown (message, pins, music, weather) and
        // unregisters the raid so vanilla MonsterAI starts wandering the event creatures off and despawning them.
        // The runner stays alive afterwards to manage pruning and the force-delete backstop (see UpdateWindDown).
        private void BeginWindDown(RaidDefinition raid) {
            Logger.LogRaid($"{raid.Name} ending — creatures dispersing.");
            RaidWindDownStart.Set(ZNet.instance.GetTimeSeconds());
            RaidControl.UnregisterActiveRaid(this);

            RemoveExistingMapPins();
            Player.MessageAllInRange(this.transform.position, AreaRadius * 1.5f, MessageHud.MessageType.Center, raid.EndMessage);
            StopRaidMusic();
            ReleaseForcedEnvironment();
        }

        // Take the vanilla environment override for this raid. Idempotent, so the per-frame Update path is cheap.
        private void ForceEnvironment(string envName) {
            if (EnvMan.instance == null || string.IsNullOrEmpty(envName)) { return; }
            if (EnvMan.instance.m_forceEnv == envName) { forcedEnvName = envName; return; }
            EnvMan.instance.m_forceEnv = envName;
            forcedEnvName = envName;
        }

        // Vanilla's release value for m_forceEnv is "" (EnvMan.m_forceEnv defaults to empty, and EnvMan only
        // consults it when non-empty). Writing "Clear" instead left a permanent hard override in place, which
        // beat biome weather and RandEventSystem.GetEnvOverride — so vanilla raid weather could never apply
        // again after the first SLS raid. Only release if the override is still the one we set; an EnvZone,
        // boss event or another raid may have taken it over in the meantime.
        private void ReleaseForcedEnvironment() {
            if (forcedEnvName == null) { return; }
            if (EnvMan.instance != null && EnvMan.instance.m_forceEnv == forcedEnvName) {
                EnvMan.instance.m_forceEnv = "";
            }
            forcedEnvName = null;
        }

        // Owner-side per-tick wind-down management: prune creatures that have already wandered off and self-despawned,
        // finish early once none remain, and at the end of the configured window either force-delete any stragglers or
        // (when disabled) leave them to despawn on their own.
        private void UpdateWindDown() {
            // Prune despawned creatures so the tracked set shrinks as vanilla MoveAwayAndDespawn removes them.
            // Only write the pruned list back when something was actually removed - this runs every owner
            // frame during wind-down, and each Set re-replicates the whole spawner list to every peer.
            int remaining = 0;
            bool pruned = false;
            foreach (RaidMonitor rmonitor in RaidSpawners) {
                List<ZDOID> tracked = rmonitor.GetSpawnedZDOIDs();
                List<ZDOID> stillAlive = tracked.Where(x => ZDOMan.instance.GetZDO(x) != null).ToList();
                if (stillAlive.Count != tracked.Count) {
                    rmonitor.StoreZDOIDS(stillAlive);
                    pruned = true;
                }
                remaining += stillAlive.Count;
            }
            if (pruned) { SaveSpawners(); }

            if (remaining == 0) {
                // Everything wandered off and despawned on its own; nothing left to clean up.
                Logger.LogRaid("Raid wind-down complete, all creatures dispersed.");
                EndRaid(destroyCreatures: false);
                return;
            }

            double windDownDeadline = windDownStartCache + ValConfig.RaidWindDownSeconds.Value;
            if (ZNet.instance.GetTimeSeconds() <= windDownDeadline) { return; }

            if (ValConfig.RaidForceDeleteStragglers.Value) {
                Logger.LogRaid($"Raid wind-down window elapsed; force-deleting {remaining} remaining creature(s).");
            } else {
                Logger.LogRaid($"Raid wind-down window elapsed; leaving {remaining} remaining creature(s) to despawn on their own.");
            }
            EndRaid(destroyCreatures: ValConfig.RaidForceDeleteStragglers.Value);
        }

        // Force-deletes every tracked raid creature. Prefers the ZDO-backed spawner list, which the owner keeps current:
        // RaidSpawners is only filled on a machine that has owned the raid, and on a former owner it misses anything
        // spawned after the hand-off. Must run while the view still holds its ZDO (see EndRaid).
        // By now other players may own some of the creatures (or nobody may), so each is deleted by its owner rather
        // than claimed here first; see OwnerRoutedDestroy.
        private void ForceDestroyTrackedCreatures() {
            // Skip if the network is shutting down.
            if (ZDOMan.instance == null || ZNetScene.instance == null) { return; }
            if (spawnsUnsaved && Znet != null && Znet.IsValid() && Znet.IsOwner()) { SaveSpawners(); }
            List<RaidMonitor> spawnersToClean = (ActiveRaidSpawns != null && ActiveRaidSpawns.IsHostValid())
                ? ActiveRaidSpawns.Get()
                : RaidSpawners;
            if (spawnersToClean == null) { return; }
            List<ZDOID> tracked = new List<ZDOID>();
            foreach (var raidmon in spawnersToClean) {
                tracked.AddRange(raidmon.GetSpawnedZDOIDs());
            }
            OwnerRoutedDestroy.Request(tracked);
        }

        // Owner only. The flags are written before the coroutine starts because StartCoroutine runs it up to its first
        // yield on the spot, and a search whose attempts all succeed never yields: it can finish, and set the ready
        // flag, before StartCoroutine returns.
        private void StartSpawnPointSearch(RaidDefinition raid) {
            RaidSpawnPointsGeneratingStart.Set(ZNet.instance.GetTimeSeconds());
            RaidSpawnPointsGenerating.Set(true);
            TaskRunner.Run().StartCoroutine(RaidControl.DetermineRemoteSpawnLocations(this.transform.position, raid.SpawnPoints, OnSpawnSearchComplete, raid.EventRange));
        }

        // Whether the running search has gone on so long that whatever ran it must be gone: its machine left the game or
        // unloaded the runner, or the coroutine threw. Measured from the start time on the ZDO, so it holds across
        // owners; that applies to a search this machine started as well, since its coroutine can throw too. A generating
        // runner without a start time (0) predates it and is restarted at once. Absolute, so a world clock that has
        // moved backwards cannot leave the runner waiting.
        private bool SpawnSearchOverdue() {
            return Math.Abs(ZNet.instance.GetTimeSeconds() - spawnPointsGeneratingStartCache) > SpawnSearchTimeoutSeconds;
        }

        // Runs on the machine that ran the search, which by now may not own the runner: the search spans many frames,
        // and the server (or a mod arbitrating ownership) can hand the runner to another player meanwhile. This used to
        // ForceSet the result, which claimed the runner back first -- a client-side ownership change fighting the one
        // the server just made. The result goes to whoever owns the runner instead.
        private void OnSpawnSearchComplete(List<SerializableVector3> points) {
            // The runner can go while the search runs: the raid ended, this player moved out of range, or the world
            // unloaded. If the raid is still going elsewhere, its owner searches again once this one is overdue.
            if (Znet == null || Znet.IsValid() == false) {
                Logger.LogRaid("Raid spawn-point search finished after its runner was unloaded here; discarding results.");
                return;
            }
            if (Znet.IsOwner()) {
                StoreSpawnPoints(points);
                return;
            }
            Logger.LogRaid($"Raid spawn-point search at {transform.position} finished after the runner changed owner; sending the points to its owner.");
            ZPackage package = new ZPackage();
            package.Write(points.Count);
            foreach (SerializableVector3 point in points) { package.Write((Vector3)point); }
            // Routed to the owner this machine knows of, and to every peer when it knows of none; only the owner acts on it.
            Znet.InvokeRPC(RPC_SpawnPointsFound, package);
        }

        // The owner receiving another machine's search result.
        private void ReceiveSpawnPoints(long sender, ZPackage package) {
            if (Znet == null || Znet.IsValid() == false) { return; }
            // Ownership moved again while this was in flight. Dropped rather than chased: the owner searches again itself
            // once the search is overdue.
            if (Znet.IsOwner() == false) { return; }
            int count = package.ReadInt();
            List<SerializableVector3> points = new List<SerializableVector3>(count);
            for (int i = 0; i < count; i++) { points.Add(package.ReadVector3()); }
            StoreSpawnPoints(points);
        }

        // A stored point is asked again when a group uses it: another mod can have protected it since the search, and a
        // raid's points last as long as the raid. A random point first, then the next open one after it.
        private static bool PickSpawnPoint(List<SerializableVector3> points, out Vector3 point) {
            point = Vector3.zero;
            if (points == null || points.Count == 0) { return false; }
            int start = UnityEngine.Random.Range(0, points.Count);
            for (int i = 0; i < points.Count; i++) {
                point = points[(start + i) % points.Count];
                if (WorldProtection.IsArea(point, Protect.Spawns) == false) { return true; }
            }
            return false;
        }

        // Owner only. A search restarted by SpawnSearchOverdue and the one it replaced can both finish; the first result
        // stands, so a raid that has committed to its points never has them swapped under it.
        private void StoreSpawnPoints(List<SerializableVector3> points) {
            if (RaidSpawnPointsReady.Get()) { return; }
            RaidSpawnPoints.Set(points);
            RaidSpawnPointsReady.Set(true);
        }

        private void ConnectZData() {
            RunningRaid = new RaidZNetProperty("SLS_RAID", Znet, null);
            RaitStartTime = new DoubleZNetProperty("SLS_RAID_START", Znet, 0);
            RaidSpawnPoints = new ListVectorZNetProperty("SLS_RAID_SPAWN_POINTS", Znet, null);
            RaidSpawnPointsReady = new BoolZNetProperty("SLS_RAID_SPAWN_READY", Znet, false);
            RaidSpawnPointsGenerating = new BoolZNetProperty("SLS_RAID_SPAWN_GEN", Znet, false);
            RaidSpawnPointsGeneratingStart = new DoubleZNetProperty("SLS_RAID_SPAWN_GEN_START", Znet, 0);
            ActiveRaidSpawns = new RaidMonitorListZNetProperty("SLS_RAID_SPAWNS_ACTIVE", Znet, new List<RaidMonitor>());
            RaidStarted = new BoolZNetProperty("SLS_RAID_STARTED", Znet, false);
            RaidWindDownStart = new DoubleZNetProperty("SLS_RAID_WINDDOWN", Znet, 0);
            RunnerRegistered = new BoolZNetProperty("SLS_RAID_RUNNER_REGISTERED", Znet, false);
            networkReady = true;
        }

        // The owner is the player being raided. If that's the integrated host, finalize the commit directly;
        // otherwise tell the server (over RaidCommittedRPC) so it sets the cooldown and broadcasts music.
        private void SendRaidCommitConfirmation(RaidDefinition raid, Vector3 pos) {
            if (ZNet.instance == null) { return; }
            if (ZNet.instance.IsServer()) {
                RaidControl.FinalizeRaidCommit(SLSExtensions.GetLocalUserPlatformAndID(), raid.Name, pos, AreaRadius);
                return;
            }
            ZNetPeer serverPeer = ZNet.instance.GetServerPeer();
            if (serverPeer == null) {
                Logger.LogWarning($"Raid '{raid.Name}' committed but no server peer was available to confirm it; cooldown/music may not be applied.");
                return;
            }
            ZPackage pkg = new ZPackage();
            pkg.Write(raid.Name);
            pkg.Write(pos.x);
            pkg.Write(pos.y);
            pkg.Write(pos.z);
            pkg.Write(AreaRadius);
            ValConfig.RaidCommittedRPC.SendPackage(serverPeer.m_uid, pkg);
        }

        public void StartRaid(DataObjects.RaidDefinition raid, Player player) {
            Znet.ClaimOwnership();
            // Before the first Update, which deletes any runner that lacks it.
            RunnerRegistered.ForceSet(true);
            RunningRaid.ForceSet(raid);
            RaitStartTime.ForceSet(ZNet.instance.GetTimeSeconds());
            Logger.LogRaid($"Starting Raid {raid.Name}");
        }

        // Every map pin SLS raids have drawn on this client, across all runners. Each runner removes its own in
        // RemoveExistingMapPins; this is what lets sls-raid-clear-pins also sweep up a pin whose runner is gone.
        private static readonly HashSet<Minimap.PinData> TrackedPins = new HashSet<Minimap.PinData>();

        // Idempotent, since Update calls it every frame on every machine holding the runner. A dedicated server
        // holds runners too but has no Minimap.
        public void AddMapPins(Vector3 pos, RaidDefinition raid) {
            if (Minimap.instance == null || raid == null) { return; }
            if (AreaPin != null && IconPin != null) { return; }
            RemoveExistingMapPins();

            // Add the Area pin
            AreaPin = Minimap.instance.AddPin(pos, Minimap.PinType.EventArea, "", false, false, author: new PlatformUserID());
            AreaPin.m_worldSize = Mathf.Max(raid.EventRange, AreaRadius) * 2f;
            //AreaPin.m_worldSize *= 0.9f;

            // Add the exclamation
            IconPin = Minimap.instance.AddPin(pos, Minimap.PinType.RandomEvent, "", false, false, author: new PlatformUserID());
            IconPin.m_animate = true;
            IconPin.m_doubleSize = true;

            TrackedPins.Add(AreaPin);
            TrackedPins.Add(IconPin);
        }

        public void RemoveExistingMapPins() {
            if (AreaPin != null) { TrackedPins.Remove(AreaPin); }
            if (IconPin != null) { TrackedPins.Remove(IconPin); }
            // The Minimap can already be gone when a runner is destroyed during world unload.
            if (Minimap.instance == null) {
                AreaPin = null;
                IconPin = null;
                return;
            }
            if (AreaPin != null) {
                Minimap.instance.RemovePin(AreaPin);
                AreaPin = null;
            }
            if (IconPin != null) {
                Minimap.instance.RemovePin(IconPin);
                IconPin = null;
            }
        }

        // Removes every SLS raid pin from this client's map: each live runner's own pair, then anything left in
        // the registry (a pin whose runner went away without removing it). A runner that is still active redraws
        // its pair on its next Update, so only pins of raids that have ended stay gone; activeRaids says how many
        // will come straight back. Backs sls-raid-clear-pins.
        internal static void ClearAllRaidPins(out int removed, out int activeRaids) {
            removed = 0;
            activeRaids = 0;
            Minimap map = Minimap.instance;
            // Registry entries can outlive the Minimap that drew them (a previous world this session); only count
            // pins the current map is actually showing.
            if (map != null) {
                foreach (Minimap.PinData pin in TrackedPins) {
                    if (pin != null && map.m_pins.Contains(pin)) { removed++; }
                }
            }
            // Scene objects only, not Resources.FindObjectsOfTypeAll, which would include the prefab asset.
            foreach (RaidRunner runner in UnityEngine.Object.FindObjectsByType<RaidRunner>(FindObjectsSortMode.None)) {
                if (runner == null) { continue; }
                if (runner.IsActive) { activeRaids++; }
                runner.RemoveExistingMapPins();
            }
            if (map != null) {
                foreach (Minimap.PinData pin in TrackedPins) {
                    if (pin != null) { map.RemovePin(pin); }
                }
            }
            TrackedPins.Clear();
        }
    }
}
