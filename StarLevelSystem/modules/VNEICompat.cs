using StarLevelSystem.Data;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace StarLevelSystem.modules {

    // VNEI reads CharacterDrop.m_drops, which SLS never writes. Swap the SLS tables in while it indexes, then put them back.
    internal static class VNEICompat {
        internal const string PluginGuid = "com.maxsch.valheim.vnei";
        private static readonly Dictionary<CharacterDrop, List<CharacterDrop.Drop>> Originals = new Dictionary<CharacterDrop, List<CharacterDrop.Drop>>();

        internal static void Bind(Assembly vnei) {
            Type indexing = vnei.GetType("VNEI.Logic.Indexing");
            indexing.GetEvent("AfterIndexingRecipes").AddEventHandler(null, (Action)Restore);
            indexing.GetEvent("AfterDisableItems").AddEventHandler(null, (Action)ShowLootTables);
        }

        private static void ShowLootTables() {
            foreach (var table in LootSystemData.SLS_Drop_Settings.CharacterSpecificLoot) {
                CharacterDrop creature = ZNetScene.instance.GetPrefab(table.Key)?.GetComponent<CharacterDrop>();
                if (creature == null) { continue; }
                Originals[creature] = creature.m_drops;
                creature.m_drops = table.Value.Where(loot => loot.GameDrop?.m_prefab != null).Select(loot => new CharacterDrop.Drop {
                    m_prefab = loot.GameDrop.m_prefab,
                    m_amountMin = loot.Drop.Min,
                    m_amountMax = loot.Drop.Max,
                    m_chance = loot.Drop.Chance
                }).ToList();
            }
        }

        private static void Restore() {
            foreach (var original in Originals) { original.Key.m_drops = original.Value; }
            Originals.Clear();
        }
    }
}
