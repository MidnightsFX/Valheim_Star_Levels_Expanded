using HarmonyLib;
using StarLevelSystem.common;
using StarLevelSystem.Data;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace StarLevelSystem.modules {

    // VNEI reads CharacterDrop.m_drops off the creature prefabs, which SLS never writes. Its index is built in one call, so
    // the SLS tables are swapped in for that call and put back after it, whether or not it throws.
    internal static class VNEICompat {
        internal const string PluginGuid = "com.maxsch.valheim.vnei";
        private static MethodInfo indexAll;

        internal static void Bind(Assembly vnei) {
            indexAll = vnei.GetType("VNEI.Logic.Indexing")?.GetMethod("IndexAll", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
            if (indexAll == null) {
                Logger.LogWarning("VNEI detected but its Indexing.IndexAll was not found; it will show vanilla drops for creatures with an SLS loot table.");
            }
        }

        internal static void ApplyPatches(Harmony harmony) {
            if (indexAll == null) { return; }
            try {
                harmony.Patch(indexAll,
                    prefix: new HarmonyMethod(AccessTools.Method(typeof(VNEICompat), nameof(ShowLootTables))),
                    finalizer: new HarmonyMethod(AccessTools.Method(typeof(VNEICompat), nameof(Restore))));
                Logger.LogInfo("VNEI detected; it shows the drops of creatures with an SLS loot table.");
            } catch (Exception e) {
                Logger.LogError($"Could not patch VNEI's index, so it shows vanilla drops for creatures with an SLS loot table: {e.GetBaseException().Message}");
            }
        }

        private static void ShowLootTables(out Dictionary<CharacterDrop, List<CharacterDrop.Drop>> __state) {
            __state = new Dictionary<CharacterDrop, List<CharacterDrop.Drop>>();
            Dictionary<string, List<DataObjects.ExtendedCharacterDrop>> tables = LootSystemData.SLS_Drop_Settings?.CharacterSpecificLoot;
            if (tables == null || ZNetScene.instance == null) { return; }
            foreach (KeyValuePair<string, List<DataObjects.ExtendedCharacterDrop>> table in tables) {
                GameObject prefab = ZNetScene.instance.GetPrefab(table.Key);
                CharacterDrop creature = prefab != null ? prefab.GetComponent<CharacterDrop>() : null;
                if (creature == null) { continue; }
                __state[creature] = creature.m_drops;
                creature.m_drops = table.Value.Where(loot => loot.GameDrop?.m_prefab != null).Select(loot => loot.GameDrop).ToList();
            }
        }

        private static void Restore(Dictionary<CharacterDrop, List<CharacterDrop.Drop>> __state) {
            if (__state == null) { return; }
            foreach (KeyValuePair<CharacterDrop, List<CharacterDrop.Drop>> original in __state) { original.Key.m_drops = original.Value; }
        }
    }
}
