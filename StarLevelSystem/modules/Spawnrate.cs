using StarLevelSystem.common;
using StarLevelSystem.Data;
using StarLevelSystem.modules.CreatureSetup;
using StarLevelSystem.modules.Exclusion;
using StarLevelSystem.modules.NemesisSystem;
using System.Collections;
using UnityEngine;
using static StarLevelSystem.common.DataObjects;

namespace StarLevelSystem.modules
{
    internal class Spawnrate
    {
        // Returns a bool based on whether or not the creature should be deleted, true = delete, false = do not delete
        internal static bool CheckSetApplySpawnrate(Character chara, CharacterCacheEntry ccEntry) {
            if (ValConfig.BossCreaturesNeverSpawnMultiply.Value && chara.IsBoss()) {
                return false;
            }
            // The final boss's aspects are not bosses, but a clone adds a death explosion to the fight and a deleted one
            // never explodes at all (see BossPhases). Skipping here also keeps the Nemesis spawner out of the boss room.
            if (BossPhases.IsAspect(chara)) {
                return false;
            }
            // Another mod owns whether this creature exists (SetCreatureSpawnManaged, or its spawn rules excluded).
            if (CreatureExclusion.Has(chara, Excluded.SpawnRules)) {
                return false;
            }
            bool isTame = chara.IsTamed();
            if (isTame && ValConfig.SpawnMultiplicationAppliesToTames.Value == false) {
                return false;
            }
            if (chara.m_nview.GetZDO().GetBool(SLS_SPAWN_MULT, false) == true) { return false; }
            chara.m_nview.GetZDO().Set(SLS_SPAWN_MULT, true);
            float spawnrate = ccEntry.SpawnRateModifier;

            // Check for Nemesis Spawn system | this is only done on creatures which can spawn multiply
            if (ValConfig.EnableNemesisSystem.Value && isTame == false) {
                NemesisActions.NemesisRandomSpawner(chara);
            }

            // Chance to increase spawn, or decrease it
            //Logger.LogDebug($"Spawn multiplier {spawnrate} apply for {character.gameObject}");
            if (spawnrate > 1f) {
                spawnrate -= 1f; // Normalize spawnrate to just the bonus
                // For more than 100% spawn increases, 
                for (; spawnrate > 0; spawnrate -= 1f) {
                    float randv = UnityEngine.Random.value;
                    //Logger.LogDebug($"Spawn increase check {randv} <= {spawnrate} {randv <= spawnrate}");
                    if (randv <= spawnrate) {
                        Vector3 position = chara.transform.position;
                        if (chara.transform.position.y < 3000f) {
                            // Randomize position a little
                            position = DetermineOffsetPosition(position, 15f);
                        }
                        if (WorldProtection.IsArea(position, Protect.Spawns)) { continue; }
                        Quaternion rotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
                        GameObject targetclone = PrefabLookup.FindOrWarn(ccEntry.RefCreatureName, "multiplied spawns");
                        // Every remaining extra spawn would miss the same way.
                        if (targetclone == null) { break; }
                        GameObject spawnedCreature = GameObject.Instantiate(targetclone, position, rotation);
                        Character spawnedChara = spawnedCreature.GetComponent<Character>();
                        if (isTame && spawnedChara != null) {
                            spawnedChara.SetTamed(true);
                        }
                        if (Logger.IsDebugEnabled) { Logger.LogDebug($"Spawn Multiplier| {spawnrate} Spawned {spawnedCreature.gameObject} at {position}"); }
                        // Spawned creatures do not count towards spawn multipliers- otherwise this is exponential
                        CreatureSetupControl.CreatureSetup(spawnedChara, multiply: false);

                        // Creatures spawn multiplied as part of the night time spawn modifier will despawn during the day, if enabled in the config
                        if (ValConfig.MultipliedNightSpawnsRemovedDuringDay.Value && EnvMan.IsNight()) {
                            MonsterAI mai = spawnedChara.GetComponent<MonsterAI>();
                            if (mai != null) {
                                mai.SetDespawnInDay(true);
                            }
                        }
                    }
                }
                //return false;
            } else if (spawnrate < 1f) {
                float randv = UnityEngine.Random.value;
                //Logger.LogDebug($"Checking for spawn rate reduction {randv} >= {spawnrate}");
                // Chance to reduce spawnrate, if triggered this creature will be queued for deletion
                if (randv >= spawnrate) {
                    if (Logger.IsDebugEnabled) { Logger.LogDebug($"Spawn Reducer| Selecting {ccEntry.RefCreatureName} for deletion."); }
                    // Deferred to the end of the frame like the disabled-spawn path: this can run in the frame the
                    // creature was instantiated (InitialDelayBeforeSetup 0), where destroying it immediately breaks
                    // vanilla setup, and where the mod that spawned it may not have marked it spawn-managed yet.
                    // Tames were already gated above (SpawnMultiplicationAppliesToTames), so they are not spared again.
                    TaskRunner.Run().StartCoroutine(DestroyCoroutine(chara.gameObject, spareTames: false));
                    return true;
                }
            }

            return false;
        }

        // Delayed destruction of an object so that it can finish being setup- otherwise there are lots of vanilla scripts that explode
        // Since apparently instanciating and destroying something in the same frame breaks vanilla assumptions :sigh:
        internal static IEnumerator DestroyCoroutine(GameObject go, bool spareTames = true) {
            yield return new WaitForEndOfFrame();
            if (go != null) {
                // recheck tame status | TODO: Config to override allowing deletion of tames?
                Character chara = go.GetComponent<Character>();
                if (spareTames && chara != null && chara.m_tamed) { yield break; }
                // Re-checked here as well as where the deletion was chosen: a mod may mark its creature later in
                // the frame it was instantiated in.
                if (chara != null && CreatureExclusion.Has(chara, Excluded.SpawnRules)) { yield break; }
                // Remove drops before destroying the creature to ensure that we don't litter drops everywhere
                CharacterDrop cd = go.GetComponent<CharacterDrop>();
                if (cd != null) { GameObject.Destroy(cd); }
                //Logger.LogDebug($"Destroying object {go.name}.");
                ZNetScene.instance.Destroy(go);
            }
            yield break;
        }

        internal static Vector3 DetermineOffsetPosition(Vector3 sourcePosition, float radius)
        {
            ZoneSystem.instance.GetGroundHeight(sourcePosition, out float ysourceFloor);
            float yoffset = 0f; // This is to account for flying things
            if (ysourceFloor > sourcePosition.y + 2) {
                yoffset = Mathf.Abs(sourcePosition.y - ysourceFloor);
                if (yoffset < 0f) { yoffset = 0f; } // Safety check to prevent spawning lower
            }
            int tries = 0; // If tries gets above 10 we default back to the source position
            while (tries < 10) {
                var offset = UnityEngine.Random.insideUnitCircle * (radius * 0.8f);
                Vector3 estimatedspawn = sourcePosition + new Vector3(offset.x, 0, offset.y);
                tries++;
                ZoneSystem.instance.GetGroundHeight(new Vector3(estimatedspawn.x, estimatedspawn.y + 100f, estimatedspawn.z), out float estimatedFloor);
                estimatedspawn.y = estimatedFloor + yoffset;
                return estimatedspawn;
            }
            return sourcePosition;


        }
    }
}
