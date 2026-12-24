using Jotunn.Managers;
using StarLevelSystem.common;
using StarLevelSystem.Data;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using static StarLevelSystem.common.DataObjects;

namespace StarLevelSystem.modules.NemesisSystem {
    internal static class NemesisMiniBossManager {
        // How many SLS_Miniboss_NameN tokens the language files define; a name past this is never picked.
        internal static int NumNemesisNames = 60;
        internal static int NumNemesisPrefixes = 6;
        internal static int NumNemesisPostfixes = 4;
        // Generated minions are named this followed by the creature's own name, stored in SLS_NAME.
        internal const string MinionNamePrefix = "$SLS_minion";

        // A generated minion spawned before SLS_NEMESIS_SPAWN existed. Remote ones from then carry their boss's
        // whole biome loot table (see LootSystemData.GetCustomLoot).
        internal static bool IsUnflaggedMinion(ZDO zdo) {
            if (zdo == null || zdo.GetBool(SLS_NEMESIS_SPAWN, false) || zdo.GetBool(SLS_NEMESIS_BOSS, false)) { return false; }
            return zdo.GetString(SLS_NAME, "").StartsWith(MinionNamePrefix, StringComparison.Ordinal);
        }


        // This builds a localizable boss name using prefix, postfix
        public static string RandomlySelectBossName(string playername, bool include_postfix = true, bool include_prefix = true) {
            StringBuilder sb = new StringBuilder();
            // Small chance to add a prefix to the creatures name
            if (include_prefix && UnityEngine.Random.Range(0, 1f) < 0.10f) {
                // int Range is max-exclusive; +1 keeps the highest-numbered localization key reachable
                int prefix_idx = UnityEngine.Random.Range(1, NumNemesisPrefixes + 1);
                sb.Append("$SLS_Miniboss_Prefix" + prefix_idx + " ");
            }

            int name_idx = UnityEngine.Random.Range(1, NumNemesisNames + 1);
            sb.Append("$SLS_Miniboss_Name" + name_idx);

            // Chance to include the player name reference
            if (include_postfix && UnityEngine.Random.Range(0,1f) < 0.25f) {
                int postfix_idx = UnityEngine.Random.Range(1, NumNemesisPostfixes + 1);
                sb.Append(" $SLS_Miniboss_postfix" + postfix_idx + " " + playername);
            }
            return sb.ToString();
        }

        // Whether the world's global keys let any miniboss be picked for this biome (MinibossKeysByBiome). The only gate that
        // reaches minibosses made from player killers, which are written to the pool with no keys of their own.
        private static bool BiomeAllowed(Heightmap.Biome biome) {
            Dictionary<Heightmap.Biome, NemesisKeyRequirements> byBiome = NemesisSystemData.SLE_Nemesis_Settings.MinibossKeysByBiome;
            if (byBiome == null) { return true; }
            if (BiomeRegistry.TryGetEntry(byBiome, biome, out NemesisKeyRequirements keys) == false) { byBiome.TryGetValue(Heightmap.Biome.All, out keys); }
            if (keys == null) { return true; }
            if (SLSExtensions.GlobalKeysAllow(keys.RequiredGlobalKeys, keys.NotRequiredGlobalKeys, out string reason)) { return true; }
            Logger.LogNemesis($"No miniboss can be picked for {biome}: {reason}.");
            return false;
        }

        // Whether the global keys on a spawn itself let it be used.
        internal static bool SpawnAllowed(NemesisSpawn spawn) {
            if (spawn == null || SLSExtensions.GlobalKeysAllow(spawn.RequiredGlobalKeys, spawn.NotRequiredGlobalKeys, out string reason)) { return true; }
            Logger.LogNemesis($"{spawn.Prefab} {spawn.CustomName} skipped: {reason}.");
            return false;
        }

        public static DataObjects.NemesisMiniboss RandomlySelectAppropriateMiniboss(Vector3 pos) {
            Heightmap.Biome targetBiome = BiomeLookup.AtPosition(pos);
            return RandomlySelectAppropriateMiniboss(targetBiome);
        }

        public static DataObjects.NemesisMiniboss RandomlySelectAppropriateMiniboss(Heightmap.Biome targetBiome, bool waterOnly = false) {
            if (BiomeAllowed(targetBiome) == false) { return null; }
            foreach(DataObjects.NemesisMiniboss miniboss in SLSExtensions.ShuffleList(NemesisSystemData.SLE_Nemesis_Settings.AvailableMiniBosses)) {
                if (BiomeRegistry.Matches(miniboss.Biome, targetBiome) == false) { continue; }
                if (waterOnly && LivesInWater(miniboss.BossSpawn?.Prefab) == false) { continue; }
                if (SpawnAllowed(miniboss.BossSpawn) == false) { continue; }

                return miniboss;
            }
            return null;
        }

        // MonsterAI.m_avoidLand is the game's own mark of a creature that lives in water (Serpent, Bonemaw, Leech): out of
        // the water it does nothing but head back to it.
        internal static bool LivesInWater(string prefab) {
            GameObject go = PrefabLookup.Find(prefab);
            MonsterAI ai = go != null ? go.GetComponent<MonsterAI>() : null;
            return ai != null && ai.m_avoidLand;
        }

        // Build a set of biome-appropriate minions from the configured NemesisMinionTemplatesByBiome.
        // Shared by the player-death nemesis creation and the remote boss generator.
        public static List<NemesisSpawn> GenerateMinionsForBiome(Heightmap.Biome biome, int minGroups = 1, int maxGroups = 4) {
            List<NemesisSpawn> minions = new List<NemesisSpawn>();
            if (BiomeRegistry.TryGetEntry(NemesisSystemData.SLE_Nemesis_Settings.NemesisMinionTemplatesByBiome, biome, out List<NemesisMinion> biomeMinions)
                && biomeMinions.Count > 0) {
                int numMinions = UnityEngine.Random.Range(minGroups, maxGroups + 1);
                while (numMinions > 0) {
                    numMinions--;
                    NemesisMinion nm = biomeMinions[UnityEngine.Random.Range(0, biomeMinions.Count)];
                    GameObject minionGo = PrefabLookup.FindOrWarn(nm.PrefabName, "a Nemesis minion");
                    if (minionGo == null) { continue; }
                    Character mchara = minionGo.GetComponent<Character>();
                    if (mchara != null) {
                        minions.Add(new NemesisSpawn() {
                            Faction = Character.Faction.Boss,
                            CustomName = $"{MinionNamePrefix} {mchara.m_name}",
                            Prefab = nm.PrefabName,
                            SpawnGroupSize = UnityEngine.Random.Range(nm.MinAmount, nm.MaxAmount + 1),
                            CreatureBaseValueModifiers = nm.CreatureBaseValueModifiers,
                            CreaturePerLevelValueModifiers = nm.CreaturePerLevelValueModifiers,
                            ModifierOverrides = nm.ModifierOverrides
                        });
                    }
                }
            }
            return minions;
        }

        // Fabricate a fresh miniboss for a biome from the RemoteSpawning.BossCandidatesByBiome templates.
        // Used by the remote spawn system when the AvailableMiniBosses pool has no biome-appropriate entry.
        public static NemesisMiniboss GenerateMinibossForBiome(Heightmap.Biome biome, bool waterOnly = false) {
            if (BiomeAllowed(biome) == false) { return null; }
            RemoteNemesisSpawnSettings settings = NemesisSystemData.SLE_Nemesis_Settings.RemoteSpawning;
            if (settings == null
                || BiomeRegistry.TryGetEntry(settings.BossCandidatesByBiome, biome, out List<NemesisSpawn> candidates) == false
                || candidates == null || candidates.Count == 0) {
                return null;
            }

            NemesisSpawn selected = WeightedSelectCandidate(candidates, waterOnly);
            if (selected == null) {
                Logger.LogNemesis($"No valid remote boss candidate for biome {biome} (missing prefabs, or every candidate is held back by its global keys).");
                return null;
            }

            // Deep-clone via the config serializer so we don't mutate the shared candidate when stamping
            // per-boss fields (name/flags). The level, modifiers and loot flow through SpawnNemesisSpawn.
            NemesisSpawn bossSpawn = DataObjects.yamlDeserializer.Deserialize<NemesisSpawn>(DataObjects.yamlSerializer.Serialize(selected));
            bossSpawn.IsBoss = true;
            bossSpawn.SpawnGroupSize = 1;
            if (bossSpawn.Faction == Character.Faction.TrainingDummy) { bossSpawn.Faction = Character.Faction.Boss; }
            if (string.IsNullOrEmpty(bossSpawn.CustomName)) { bossSpawn.CustomName = RandomlySelectBossName("", include_postfix: false); }

            return new NemesisMiniboss() {
                BossCreatedFromKillingPlayer = false,
                Biome = biome,
                BossSpawn = bossSpawn,
                Minions = GenerateMinionsForBiome(biome)
            };
        }

        // Weighted pick among the biome's boss archetypes, considering only those whose prefab is loaded and whose global
        // keys are met.
        private static NemesisSpawn WeightedSelectCandidate(List<NemesisSpawn> candidates, bool waterOnly) {
            List<NemesisSpawn> valid = candidates
                .Where(c => c != null && string.IsNullOrEmpty(c.Prefab) == false && PrefabLookup.FindOrWarn(c.Prefab, "a Nemesis boss candidate") != null)
                .Where(c => waterOnly == false || LivesInWater(c.Prefab))
                .Where(SpawnAllowed)
                .ToList();
            if (valid.Count == 0) { return null; }

            float total = valid.Sum(c => Mathf.Max(0f, c.SelectionWeight));
            if (total <= 0f) { return valid[UnityEngine.Random.Range(0, valid.Count)]; }
            float roll = UnityEngine.Random.Range(0f, total);
            foreach (NemesisSpawn c in valid) {
                roll -= Mathf.Max(0f, c.SelectionWeight);
                if (roll <= 0f) { return c; }
            }
            return valid[valid.Count - 1];
        }
    }
}
