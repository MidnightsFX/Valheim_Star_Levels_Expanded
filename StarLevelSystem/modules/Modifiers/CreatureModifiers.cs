using StarLevelSystem.common;
using StarLevelSystem.Data;
using StarLevelSystem.modules.AnimationAndSpeed;
using StarLevelSystem.modules.CreatureSetup;
using StarLevelSystem.modules.Damage;
using StarLevelSystem.modules.Exclusion;
using StarLevelSystem.modules.Health;
using StarLevelSystem.modules.Sizes;
using StarLevelSystem.modules.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using static StarLevelSystem.common.DataObjects;

namespace StarLevelSystem.modules.Modifiers {
    public static class CreatureModifiers
    {
        internal static readonly string NoMods = "None";
        internal static GameObject VisualEffectHolder = new GameObject("SLS_Visuals");
        static readonly List<NameSelectionStyle> prefixSelectors = new List<NameSelectionStyle>() {
            NameSelectionStyle.RandomFirst,
            NameSelectionStyle.RandomBoth
        };
        static readonly List<NameSelectionStyle> suffixSelectors = new List<NameSelectionStyle>() {
            NameSelectionStyle.RandomLast,
            NameSelectionStyle.RandomBoth
        };

        public static void RunOnceModifierSetup(Character character, CharacterCacheEntry cacheEntry)
        {
            if (cacheEntry.CreatureModifiers == null || cacheEntry.RunOnceDone == true) { return; }
            if (CreatureExclusion.Has(character, Excluded.Modifiers)) { return; }
            int appliedMods = 0;
            foreach (KeyValuePair<string, ModifierType> kvp in cacheEntry.CreatureModifiers)
            {
                if (ValConfig.LimitCreatureModifiersToCreatureStarLevel.Value && appliedMods >= (character.m_level -1)) { break; }
                if (kvp.Key == NoMods || kvp.Key == string.Empty) { continue; }
                //Logger.LogDebug($"Runonce setup {kvp.Value} - {kvp.Key}");
                switch (kvp.Value)
                {
                    case ModifierType.Boss:
                        RunOnceModifier(kvp.Key, kvp.Value, character, cacheEntry, CreatureModifiersData.ActiveCreatureModifiers.BossModifiers);
                        break;
                    case ModifierType.Major:
                        RunOnceModifier(kvp.Key, kvp.Value, character, cacheEntry, CreatureModifiersData.ActiveCreatureModifiers.MajorModifiers);
                        break;
                    case ModifierType.Minor:
                        RunOnceModifier(kvp.Key, kvp.Value, character, cacheEntry, CreatureModifiersData.ActiveCreatureModifiers.MinorModifiers);
                        break;
                }
                appliedMods += 1;
            }
            cacheEntry.RunOnceDone = true;
        }

        // Gives an entry GetAndSetLocalCache has just rebuilt from the ZDO what its modifiers add to it, which that build
        // leaves out: Resist* lower damage taken, Fast raises speed, Big raises size and health, all only in RunOnce.
        // Damage taken is read from the hitting peer's entry, so the hud's rebuild on noticing a new level or modifier
        // list used to leave that player's hits ignoring the creature's resists until it reloaded.
        // Left to the creature's setup while that is still to run: it adds them to whichever entry is cached by then.
        // Run before the owner's roll exists, it would mark an entry with no modifiers yet as done, and setup would then
        // skip every modifier's share (see CreatureStatOverrides.Apply).
        internal static void SetupRebuiltEntry(Character character, CharacterCacheEntry cacheEntry) {
            if (character == null || cacheEntry == null || cacheEntry.Level <= 0 || cacheEntry.RunOnceDone) { return; }
            if (character.m_nview == null || CompositeLazyCache.HasRolledSetup(character.m_nview.GetZDO()) == false) { return; }
            if (CreatureSetupQueue.IsPending(character)) { return; }
            RunOnceModifierSetup(character, cacheEntry);
            SetupModifiers(character, cacheEntry, cacheEntry.CreatureModifiers);
        }

        public static void SetupModifiers(Character character, CharacterCacheEntry cacheEntry, Dictionary<string, ModifierType> selectedMods) {
            if (selectedMods == null || CreatureExclusion.Has(character, Excluded.Modifiers)) { return; }
            int appliedMods = 0;
            foreach (KeyValuePair<string, ModifierType> kvp in selectedMods)
            {
                if (ValConfig.LimitCreatureModifiersToCreatureStarLevel.Value && appliedMods >= (character.m_level -1)) { break; }
                if (kvp.Key == NoMods || kvp.Key == string.Empty) { continue; }
                //Logger.LogDebug($"Setup running {kvp.Value} - {kvp.Key}");
                switch (kvp.Value)
                {
                    case ModifierType.Boss:
                        StartupModifier(kvp.Key, kvp.Value, character, cacheEntry, CreatureModifiersData.ActiveCreatureModifiers.BossModifiers);
                        break;
                    case ModifierType.Major:
                        StartupModifier(kvp.Key, kvp.Value, character, cacheEntry, CreatureModifiersData.ActiveCreatureModifiers.MajorModifiers);
                        break;
                    case ModifierType.Minor:
                        StartupModifier(kvp.Key, kvp.Value, character, cacheEntry, CreatureModifiersData.ActiveCreatureModifiers.MinorModifiers);
                        break;
                }
                appliedMods += 1;
            }
        }

        // Both run with the creature's own values for the modifier, where it has any (CreatureModifierOverrides).
        private static void RunOnceModifier(string mod, ModifierType type, Character character, CharacterCacheEntry cacheEntry, Dictionary<string, CreatureModifierConfiguration> availableMods)
        {
            //Logger.LogDebug($"Setting up minor modifier {mod} for character {character.name}");
            if (!availableMods.ContainsKey(mod))
            {
                if (mod == NoMods) { return; }
                Logger.LogWarning($"Modifier {mod} not found in CreatureModifiersData, skipping runonce setup for {character.name}");
                return;
            }
            //Logger.LogDebug($"Setting up mod");
            CreatureModifiersData.ModifierDefinitions[mod].RunOnceMethodCall(character, CreatureModifierOverrides.GetEffectiveConfig(character, mod, type), cacheEntry);
        }

        private static void StartupModifier(string mod, ModifierType type, Character character, CharacterCacheEntry cacheEntry, Dictionary<string, CreatureModifierConfiguration> availableMods) {
            //Logger.LogDebug($"Setting up minor modifier {mod} for character {character.name}");
            if (!availableMods.ContainsKey(mod)) {
                if (mod == NoMods) { return; }
                Logger.LogWarning($"Modifier {mod} not found in CreatureModifiersData, skipping setup for {character.name}");
                return;
            }
            //Logger.LogDebug($"Setting up mod");
            CreatureModifiersData.ModifierDefinitions[mod].SetupMethodCall(character, CreatureModifierOverrides.GetEffectiveConfig(character, mod, type), cacheEntry);
            //Logger.LogDebug($"Setting up mod vfx");
            SetupCreatureVFX(character, CreatureModifiersData.ModifierDefinitions[mod]);
        }

        internal static void SetupCreatureVFX(Character character, CreatureModifierDefinition creatureModifier) {
            if (character == null || creatureModifier == null || creatureModifier.VisualEffect == null) { return; }

            // Check to ensure that the effect prefab specified actually exists
            //Logger.LogDebug($"Checking for visual effect {creatureModifier.VisualEffect}");
            GameObject effectPrefab = CreatureModifiersData.LoadedModifierEffects[creatureModifier.VisualEffect];
            if (effectPrefab == null) { return; }

            // Check to see if the creature already has the specific VFX
            //Logger.LogDebug($"Checking for existing visual effects holder");
            bool hasVFXAlready = character.transform.Find($"SLS_Visuals(Clone)/{effectPrefab.name}(Clone)");
            //Logger.LogDebug($"Setting up visual effect for {character.name} {character.GetZDOID().ID} - {hasVFXAlready}");
            if (hasVFXAlready == false) {
                //Logger.LogDebug($"Checking of character has VFX already: {hasVFXAlready}");
                Transform visualHolder = character.transform.Find("SLS_Visuals(Clone)");
                if (visualHolder == null) {
                    //Logger.LogDebug($"Setting up new visual effect holder for {character.name} {character.GetZDOID().ID}");
                    if (VisualEffectHolder == null || character.gameObject == null) { return; }
                    visualHolder = GameObject.Instantiate(VisualEffectHolder, character.transform).transform;
                    // The SetVisible toggle may already have cached "no holder" for this creature.
                    Visible_Toggle.InvalidateVisualsCache(character);
                }
                //Logger.LogDebug($"Adding visual effects for {character.name}");
                GameObject vfxAdd = GameObject.Instantiate(effectPrefab, visualHolder);
                if (vfxAdd == null) { return; }

                float height = character.GetHeight();
                float scale = height / 5f;
                float radiusScale = character.GetRadius() / 2f;

                switch (creatureModifier.VisualEffectStyle) {
                    case VisualEffectStyle.top:
                        vfxAdd.transform.localPosition = new Vector3(0, height, 0);
                        break;
                    case VisualEffectStyle.bottom:
                        vfxAdd.transform.localPosition = new Vector3(0, 0, 0);
                        break;
                    case VisualEffectStyle.objectCenter:
                        vfxAdd.transform.localPosition = new Vector3(0, height / 2, 0);
                        break;
                }
                // Scale the visual effect based on the creatures height/width
                vfxAdd.transform.localScale = new Vector3(vfxAdd.transform.localScale.x * scale, vfxAdd.transform.localScale.y * radiusScale, vfxAdd.transform.localScale.z * scale);
            }
        }

        // Dropping a modifier's name from the ZDO neither stops what its Setup left running (BossSummoner's repeating
        // invoke) nor takes its visual effect off. API-added and unknown names reach here too, hence TryGetValue.
        internal static void TearDownModifier(Character character, string modifier, Dictionary<string, ModifierType> remaining) {
            if (character == null || CreatureModifiersData.ModifierDefinitions.TryGetValue(modifier, out CreatureModifierDefinition removed) == false) { return; }
            removed.TeardownMethodCall(character);

            if (removed.VisualEffect == null) { return; }
            if (CreatureModifiersData.LoadedModifierEffects.TryGetValue(removed.VisualEffect, out GameObject effectPrefab) == false || effectPrefab == null) { return; }
            // Lightning and ElementalChaos show the same effect, and a creature has only one copy of it.
            if (remaining != null) {
                foreach (string other in remaining.Keys) {
                    if (CreatureModifiersData.ModifierDefinitions.TryGetValue(other, out CreatureModifierDefinition otherDef) && otherDef.VisualEffect == removed.VisualEffect) { return; }
                }
            }
            Transform vfx = character.transform.Find($"{Visible_Toggle.SLSVISUALS}/{effectPrefab.name}(Clone)");
            if (vfx != null) { GameObject.Destroy(vfx.gameObject); }
        }

        internal static GameObject ApplySecondaryVFX(string effectName, Vector3 position, Quaternion rotation) {
            if (CreatureModifiersData.LoadedSecondaryEffects.ContainsKey(effectName)) {
                GameObject go = CreatureModifiersData.LoadedSecondaryEffects[effectName];
                if (go == null) { return null; }
                return GameObject.Instantiate(go, position, rotation);
            }
            return null;
        }

        internal static string BuildCreatureLocalizableName(Character chara, Dictionary<string, ModifierType> modifiers) {
            if (chara.m_nview.IsValid() == false) { return chara.m_name; }
            // Not null: a hud whose name is unresolved keeps rebuilding the creature's cache entry to find one.
            if (CreatureExclusion.Has(chara, Excluded.Appearance)) { return chara.m_name; }

            // Most creatures carry no modifier, or only the "None" sentinel, which never adds to the name. This runs two
            // or three times per creature setup, so they skip the lists below.
            if (modifiers == null || modifiers.Count == 0 || (modifiers.Count == 1 && modifiers.ContainsKey(NoMods))) {
                return CustomOrDefaultName(chara);
            }

            List<string> prefix_names = new List<string>();
            List<string> suffix_names = new List<string>();
            int nameEntries = 0;
            int selectedPrefixes = 1; // Starts at 1 since it only gains when one is added, and needs to be greater than 0 to skip if no prefixes are allowed
            List<string> remainingNameSegments = modifiers.Keys.ToList();
            if (ValConfig.MinorModifiersFirstInName.Value) {
                remainingNameSegments = modifiers.OrderBy(kvp => kvp.Value).Select(kvp => kvp.Key).Reverse().ToList();
            }
            foreach (string modifierName in remainingNameSegments)
            {
                // Don't show modifier names for creatures that have a limit number of modifiers based on their level
                if (ValConfig.LimitCreatureModifiersToCreatureStarLevel.Value && nameEntries >= chara.m_level - 1) {
                    // Only worth reporting when a real modifier is being dropped - every 0-star creature hits
                    // this on the first iteration with a budget of 0, and most carry only the "None" sentinel.
                    if (ValConfig.EnableDebugMode.Value && modifierName != NoMods) {
                        Logger.LogDebug($"Name budget exhausted for {chara.m_name} (level {chara.m_level}, {nameEntries} segment(s) used); dropping '{modifierName}' and any later modifiers from its name.");
                    }
                    break;
                }
                //Logger.LogDebug($"Setting name segment for: {modifierName}");
                if (remainingNameSegments.Count <= 0 || nameEntries >= remainingNameSegments.Count) { break; }
                // The "None" sentinel must be skipped before the counter moves. SetupModifiers,
                // RunOnceModifierSetup and the hud icon loop all skip it without spending a slot; counting it
                // here cost a 1-star creature its only slot, so it rendered a modifier icon with no name.
                if (modifierName == NoMods || modifierName == string.Empty) { continue; }

                // A persisted modifier with no definition (removed/renamed, or registered through the API on
                // another peer) must not throw - this runs inside GetAndSetLocalCache, and an exception here
                // aborts the whole cache build, leaving the creature without a cache entry for the session.
                if (CreatureModifiersData.ModifierDefinitions.TryGetValue(modifierName, out CreatureModifierDefinition creatureMod) == false || creatureMod == null) {
                    Logger.LogWarning($"Modifier {modifierName} has no definition, skipping its name segment for {chara.m_name}.");
                    continue;
                }
                nameEntries++;

                if (selectedPrefixes <= ValConfig.LimitCreatureModifierPrefixes.Value && prefixSelectors.Contains(creatureMod.NamingConvention) && creatureMod.NamePrefix != null && creatureMod.NamePrefix.Length > 0)
                {
                    selectedPrefixes++;
                    prefix_names.Add(creatureMod.NamePrefix);
                    continue;
                }
                //Logger.LogDebug($"checking to add suffix");
                if (suffixSelectors.Contains(creatureMod.NamingConvention) && creatureMod.NameSuffix != null && creatureMod.NameSuffix.Length > 0)
                {
                    suffix_names.Add(creatureMod.NameSuffix);
                }
            }

            string charName = CustomOrDefaultName(chara);

            if (prefix_names.Count == 0 && suffix_names.Count == 0) {
                return charName;
            }
            string creatureName = $"{string.Join(" ", prefix_names)} {charName}";
            if (suffix_names.Count > 0)
            {
                creatureName += $" $suffix_moniker {string.Join(" ", suffix_names)}";
            }
            // Logger.LogDebug($"Setting creature name for {chara.name} to {creatureName}");
            return creatureName;

        }

        private static string CustomOrDefaultName(Character chara) {
            string customName = chara.m_nview.GetZDO().GetString(SLS_NAME, "");
            return string.IsNullOrEmpty(customName) ? chara.m_name : customName;
        }

        public static Dictionary<string, ModifierType> SelectModifiersForCreature(Character character, string creatureName, CreatureSpecificSetting creature_settings, Heightmap.Biome biome, int level, Dictionary<string, ModifierType> requiredModifiers = null, List<string> notAllowedModifiers = null)
        {
            Dictionary<string, ModifierType> creatureModifiers = new Dictionary<string, ModifierType>();

            // Switched off: nothing is rolled, and a modifier a config entry asks for by name is left out with the rest.
            if (ValConfig.EnableCreatureModifiers.Value == false) {
                creatureModifiers.Add(NoMods, ModifierType.Minor);
                return creatureModifiers;
            }
            // None of these split: a split Aspect adds a death explosion and a second copy of the rest of the chain, and
            // every copy of a split Kall phase would bring back its own copy of each phase after it.
            if (BossPhases.IsAspect(character) || BossPhases.IsPhase(character)) {
                notAllowedModifiers = notAllowedModifiers != null ? new List<string>(notAllowedModifiers) : new List<string>();
                notAllowedModifiers.Add(CreatureModifiersData.ModifierNames.Splitter.ToString());
            }

            if (!character.IsPlayer())
            {
                if (character.IsBoss() && ValConfig.EnableBossModifiers.Value == true)
                {
                    int numBossMods = ValConfig.MaxBossModifiersPerBoss.Value;
                    if (creature_settings != null && creature_settings.MaxBossModifiers > -1) { numBossMods = creature_settings.MaxBossModifiers; }
                    float chanceForBossMod = ValConfig.ChanceOfBossModifier.Value;
                    if (creature_settings != null && creature_settings.ChanceForBossModifier > -1f) { chanceForBossMod = creature_settings.ChanceForBossModifier; }
                    int numMajorModsonBoss = ValConfig.MaxMajorModifiersPerBoss.Value;
                    if (creature_settings != null && creature_settings.MaxMajorModifiers > -1) { numMajorModsonBoss = creature_settings.MaxMajorModifiers; }
                    float chanceForMajorModsOnBoss = ValConfig.ChanceOfMajorModifierOnBoss.Value;
                    if (creature_settings != null && creature_settings.ChanceForMajorModifier > -1f) { chanceForMajorModsOnBoss = creature_settings.ChanceForMajorModifier; }
                    int numMinorModsonBoss = ValConfig.MaxMinorModifiersPerBoss.Value;
                    if (creature_settings != null && creature_settings.MaxMinorModifiers > -1) { numMinorModsonBoss = creature_settings.MaxMinorModifiers; }
                    float chanceForMinorModsonBoss = ValConfig.ChanceOfMinorModifierOnBoss.Value;
                    if (creature_settings != null && creature_settings.ChanceForMinorModifier > -1f) { chanceForMinorModsonBoss = creature_settings.ChanceForMinorModifier; }

                    creatureModifiers = CreatureModifiers.SelectModifiers(character, creatureName, biome, level, isBoss: true, maxBossMods: numBossMods, chanceBossMods: chanceForBossMod, maxMajorModsonBoss: numMajorModsonBoss, chanceMajorModsonBoss: chanceForMajorModsOnBoss, maxMinorModsonBoss: numMinorModsonBoss, chanceMinorModsonBoss: chanceForMinorModsonBoss, requiredModifiers: requiredModifiers, notAllowedModifiers: notAllowedModifiers);
                }
                else
                {
                    //Logger.LogDebug("Setting up creature modifiers");
                    int majorMods = ValConfig.MaxMajorModifiersPerCreature.Value;
                    if (creature_settings != null && creature_settings.MaxMajorModifiers > -1) { majorMods = creature_settings.MaxMajorModifiers; }
                    int minorMods = ValConfig.MaxMinorModifiersPerCreature.Value;
                    if (creature_settings != null && creature_settings.MaxMinorModifiers > -1) { minorMods = creature_settings.MaxMinorModifiers; }
                    float chanceMajorMod = ValConfig.ChanceMajorModifier.Value;
                    if (creature_settings != null && creature_settings.ChanceForMajorModifier > -1f) { chanceMajorMod = creature_settings.ChanceForMajorModifier; }
                    float chanceMinorMod = ValConfig.ChanceMinorModifier.Value;
                    if (creature_settings != null && creature_settings.ChanceForMinorModifier > -1f) { chanceMinorMod = creature_settings.ChanceForMinorModifier; }
                    int bossMods = ValConfig.MaxBossModifiersPerCreature.Value;
                    if (creature_settings != null && creature_settings.MaxBossModifiers > -1) { bossMods = creature_settings.MaxBossModifiers; }
                    float chanceBossMod = ValConfig.ChanceOfBossModifierOnCreature.Value;
                    if (creature_settings != null && creature_settings.ChanceForBossModifier > -1f) { chanceBossMod = creature_settings.ChanceForBossModifier; }
                    // Logger.LogDebug($"Setting up to {majorMods} major at chance {chanceMajorMod} and {minorMods} minor modifiers with chances {chanceMinorMod}");
                    creatureModifiers = CreatureModifiers.SelectModifiers(character, creatureName, biome, level, maxMajorMods: majorMods, maxMinorMods: minorMods, chanceMajorMods: chanceMajorMod, chanceMinorMods: chanceMinorMod, maxBossMods: bossMods, chanceBossMods: chanceBossMod, notAllowedModifiers: notAllowedModifiers, requiredModifiers: requiredModifiers);
                }
            }

            return creatureModifiers;
        }

        public static Dictionary<string, ModifierType> SelectModifiers(Character character, string creatureName, Heightmap.Biome biome, int level, int maxMajorMods = 0, float chanceMajorMods = 1f, int maxMinorMods = 0, float chanceMinorMods = 1f, bool isBoss = false, int maxBossMods = 0, float chanceBossMods = 1f, int maxMajorModsonBoss = 0, float chanceMajorModsonBoss = 1f, int maxMinorModsonBoss = 0, float chanceMinorModsonBoss = 1f, Dictionary<string, ModifierType> requiredModifiers = null, List<string> notAllowedModifiers = null) {
            //Logger.LogDebug($"{character} - {creatureName} - {biome} - {level} - majmax: {maxMajorMods} - majchance: {chanceMajorMods} - maxminor: {maxMinorMods} - {isBoss} - maxboss: {maxBossMods} - chanceboss: {chanceBossMods} - reqmods: {requiredModifiers} - unallowedmods: {notAllowedModifiers}");

            Dictionary<string, ModifierType> selectedMods = new Dictionary<string, ModifierType>();

            //Logger.LogDebug($"Check if creature {creatureName} is in the modifier ignored list [{string.Join(",", CreatureModifiersData.ActiveCreatureModifiers.ModifierGlobalSettings.GlobalIgnorePrefabList)}].");
            // Compare against the cleaned prefab name - character.name on a live instance is
            // "Prefab(Clone)", which never matched the configured list.
            if (creatureName != null && CreatureModifiersData.ActiveCreatureModifiers.ModifierGlobalSettings != null && CreatureModifiersData.ActiveCreatureModifiers.ModifierGlobalSettings.GlobalIgnorePrefabList != null && CreatureModifiersData.ActiveCreatureModifiers.ModifierGlobalSettings.GlobalIgnorePrefabList.Contains(creatureName))
            {
                Logger.LogDebug($"Creature {creatureName} is in the global ignore prefab list, skipping modifier assignment.");
                if (!selectedMods.ContainsKey(NoMods)) { selectedMods.Add(NoMods, ModifierType.Minor); }
                return selectedMods;
            }

            if (requiredModifiers == null) { requiredModifiers = new Dictionary<string, ModifierType>(); }

            List<string> requiredBossMods = new List<string>();
            List<string> requiredMajorMods = new List<string>();
            List<string> requiredMinorMods = new List<string>();
            foreach(KeyValuePair<string, ModifierType> reqmods in requiredModifiers)
            {
                switch (reqmods.Value)
                {
                    case ModifierType.Minor:
                        requiredMinorMods.Add(reqmods.Key);
                        break;
                    case ModifierType.Major:
                        requiredMajorMods.Add(reqmods.Key);
                        break;
                    case ModifierType.Boss:
                        requiredBossMods.Add(reqmods.Key);
                        break;
                }
            }

            if (isBoss) {
                List<string> bossMods = SelectCreatureModifiers(creatureName, biome, chanceBossMods, maxBossMods, level, 0, ModifierType.Boss, requiredBossMods, WithConflicts(notAllowedModifiers, requiredModifiers, selectedMods));
                foreach (var mod in bossMods) {
                    if (!selectedMods.ContainsKey(mod)) { selectedMods.Add(mod.ToString(), ModifierType.Boss); }
                }

                // Share the star-level budget across categories; "None" does not use a slot.
                int existingMods = selectedMods.Keys.Count(mod => !string.IsNullOrEmpty(mod) && mod != NoMods);
                List<string> majorModsonBoss = SelectCreatureModifiers(creatureName, biome, chanceMajorModsonBoss, maxMajorModsonBoss, level, existingMods, ModifierType.Major, requiredMajorMods, WithConflicts(notAllowedModifiers, requiredModifiers, selectedMods));
                foreach (var mod in majorModsonBoss) {
                    if (!selectedMods.ContainsKey(mod)) { selectedMods.Add(mod.ToString(), ModifierType.Major); }
                }

                existingMods = selectedMods.Keys.Count(mod => !string.IsNullOrEmpty(mod) && mod != NoMods);
                List<string> minorModsonBoss = SelectCreatureModifiers(creatureName, biome, chanceMinorModsonBoss, maxMinorModsonBoss, level, existingMods, ModifierType.Minor, requiredMinorMods, WithConflicts(notAllowedModifiers, requiredModifiers, selectedMods));
                foreach (var mod in minorModsonBoss) {
                    if (!selectedMods.ContainsKey(mod)) { selectedMods.Add(mod.ToString(), ModifierType.Minor); }
                }

                return selectedMods;
            }

            // Boss modifiers on a regular creature come first, as on a boss. Skipped with no allowance and nothing
            // required, so the usual case keeps the same roll and modifier list as before.
            if (maxBossMods > 0 || requiredBossMods.Count > 0) {
                List<string> bossModsOnCreature = SelectCreatureModifiers(creatureName, biome, chanceBossMods, maxBossMods, level, 0, ModifierType.Boss, requiredBossMods, WithConflicts(notAllowedModifiers, requiredModifiers, selectedMods));
                foreach (var mod in bossModsOnCreature) {
                    if (!selectedMods.ContainsKey(mod)) { selectedMods.Add(mod.ToString(), ModifierType.Boss); }
                }
            }

            // Major modifiers get the next use of the shared star-level budget; "None" does not use a slot.
            int selectedBossCount = selectedMods.Keys.Count(mod => !string.IsNullOrEmpty(mod) && mod != NoMods);
            List<string> majorMods = SelectCreatureModifiers(creatureName, biome, chanceMajorMods, maxMajorMods, level, selectedBossCount, ModifierType.Major, requiredMajorMods, WithConflicts(notAllowedModifiers, requiredModifiers, selectedMods));
            foreach (var mod in majorMods) {
                if (!selectedMods.ContainsKey(mod)) { selectedMods.Add(mod.ToString(), ModifierType.Major); }
            }

            // Count actual selected modifiers so "None" does not block a minor modifier.
            int selectedMajorCount = selectedMods.Keys.Count(mod => !string.IsNullOrEmpty(mod) && mod != NoMods);
            List<string> minorMods = SelectCreatureModifiers(creatureName, biome, chanceMinorMods, maxMinorMods, level, selectedMajorCount, ModifierType.Minor, requiredMinorMods, WithConflicts(notAllowedModifiers, requiredModifiers, selectedMods));
            foreach (var mod in minorMods) {
                if (!selectedMods.ContainsKey(mod)) { selectedMods.Add(mod.ToString(), ModifierType.Minor); }
            }
            return selectedMods;
        }

        public static List<string> SelectCreatureModifiers(string creature, Heightmap.Biome biome, float chance, int num_mods, int level, int existingMods = 0, ModifierType type = ModifierType.Major, List<string> requiredMods = null, List<string> notAllowedModifiers = null)
        {
            List<string> selectedModifiers = new List<string>();
            List<string> avoidedModifiers = new List<string>();
            if (requiredMods != null) { selectedModifiers.AddRange(requiredMods); }

            //Logger.LogDebug("Checking probability cache for creature");
            List<ProbabilityEntry> probabilities = CreatureModifiersData.LazyCacheCreatureModifierSelect(creature, biome, type);
            //if (probabilities.Count > 0)
            //{
            //    foreach (ProbabilityEntry prob in probabilities)
            //    {
            //        Logger.LogDebug($"Found modifier {prob.Name} with weight {prob.SelectionWeight} for creature {creature} of type {type}");
            //    }
            //}

            if (probabilities.Count == 0) {
                //Logger.LogDebug($"No modifiers found for creature {creature} of type {type}");
                return selectedModifiers;
            }
            if (notAllowedModifiers != null)
            {
                avoidedModifiers.AddRange(notAllowedModifiers);
            }
            
            int mod_attempts = 0;
            if (requiredMods != null) { mod_attempts += requiredMods.Count; }
            //Logger.LogDebug($"Selecting {num_mods} modifiers, limited by level? {ValConfig.LimitCreatureModifiersToCreatureStarLevel.Value} level:{level - 1}");
            while (num_mods > mod_attempts) {
                if (ValConfig.LimitCreatureModifiersToCreatureStarLevel.Value == true && mod_attempts + 1 + existingMods >= level) { break; }
                if (chance < 1) {
                    float roll = UnityEngine.Random.value;
                    //Logger.LogDebug($"Rolling Chance {roll} < {chance}");
                    if (roll < chance) {
                        string mod = RandomSelect.RandomSelectFromWeightedListWithExclusions(probabilities, avoidedModifiers);
                        selectedModifiers.Add(mod);
                        avoidedModifiers.Add(mod);
                        AddConflicts(mod, avoidedModifiers);
                    }
                } else {
                    string mod = RandomSelect.RandomSelectFromWeightedListWithExclusions(probabilities, avoidedModifiers);
                    selectedModifiers.Add(mod);
                    avoidedModifiers.Add(mod);
                    AddConflicts(mod, avoidedModifiers);
                }
                mod_attempts++;
            }
            //Logger.LogDebug($"Selected {selectedModifiers.Count} modifiers {string.Join(",", selectedModifiers)} for creature {creature} of type {type} with chance {chance} limited by star level? {ValConfig.LimitCreatureModifiersToCreatureStarLevel.Value} level:{level - 1}");
            if (selectedModifiers.Count == 0) { selectedModifiers.Add(NoMods); }
            return selectedModifiers;
        }

        // A pool's not-allowed list plus everything that conflicts with a modifier the creature is required to have
        // or already rolled in an earlier pool, so a Small minor cannot land on a creature that rolled Big as a major.
        private static List<string> WithConflicts(List<string> notAllowedModifiers, Dictionary<string, ModifierType> requiredModifiers, Dictionary<string, ModifierType> selectedMods) {
            List<string> avoided = notAllowedModifiers != null ? new List<string>(notAllowedModifiers) : new List<string>();
            foreach (string mod in requiredModifiers.Keys) { AddConflicts(mod, avoided); }
            foreach (string mod in selectedMods.Keys) { AddConflicts(mod, avoided); }
            return avoided;
        }

        private static void AddConflicts(string mod, List<string> avoided) {
            if (mod != null && CreatureModifiersData.ConflictingModifiers.TryGetValue(mod, out List<string> conflicts)) {
                avoided.AddRange(conflicts);
            }
        }

        // Returns whether the creature carried the modifier.
        public static bool RemoveCreatureModifier(Character character, string modifier) {
            Dictionary<string, ModifierType> characterMods = CompositeLazyCache.GetCreatureModifiers(character);
            if (characterMods == null || characterMods.ContainsKey(modifier) == false) { return false; }
            // A copy: the stored set is shared with every later read of it, and is only changed by storing a new one.
            characterMods = new Dictionary<string, ModifierType>(characterMods);
            Logger.LogDebug($"{character.name} has {modifier}, removing.");
            characterMods.Remove(modifier);
            // Rolled, with nothing left: the same as a creature that rolled no modifiers.
            if (characterMods.Count == 0) { characterMods.Add(NoMods, ModifierType.Minor); }
            CompositeLazyCache.SetCreatureModifiers(character, characterMods);
            TearDownModifier(character, modifier, characterMods);
            UIHudControl.InvalidateCacheEntry(character);
            return true;
        }

        public static bool AddCreatureModifier(Character character, ModifierType modType, string newModifier, bool applyChanges = true)
        {
            if (newModifier == NoMods || newModifier == string.Empty) {
                Logger.LogDebug($"No modifier specified to add to {character.name}, skipping.");
                return false;
            }
            if (CreatureExclusion.Has(character, Excluded.Modifiers)) {
                Logger.LogDebug($"{character.name} is excluded from Star Level System's modifiers, so {newModifier} was not added.");
                return false;
            }
            // Select major and minor based on creature whole config. A copy, as in RemoveCreatureModifier.
            Dictionary<string, ModifierType> stored = CompositeLazyCache.GetCreatureModifiers(character);
            Dictionary<string, ModifierType> savedMods = stored != null ? new Dictionary<string, ModifierType>(stored) : new Dictionary<string, ModifierType>();

            if (savedMods.Count > 0 && savedMods.ContainsKey(newModifier)) {
                Logger.LogDebug($"{character.name} already has {newModifier}, skipping.");
                return false;
            }
            // Select a major modifiers
            savedMods.Add(newModifier, modType);
            CompositeLazyCache.SetCreatureModifiers(character, savedMods);
            //Logger.LogDebug($"Adding Modifier to ZDO.");
            CharacterCacheEntry scd = CompositeLazyCache.GetCacheEntry(character);

            CreatureModConfig selectedConfig = CreatureModifierOverrides.GetEffectiveConfig(character, newModifier, modType);
            //Logger.LogDebug($"Setting up modifier.");
            CreatureModifiersData.ModifierDefinitions[newModifier].SetupMethodCall(character, selectedConfig, scd);
            CreatureModifiersData.ModifierDefinitions[newModifier].RunOnceMethodCall(character, selectedConfig, scd);
            SetupCreatureVFX(character, CreatureModifiersData.ModifierDefinitions[newModifier]);

            // Keep the cached name in step with the new modifier list. InvalidateCacheEntry below only rebuilds
            // it when the creature currently has an extended hud, so without this the hover/hud name lagged
            // behind until the next full cache rebuild.
            if (scd != null) {
                scd.CreatureNameLocalizable = BuildCreatureLocalizableName(character, savedMods);
            }

            // Note the character name needs to be rerolled
            UIHudControl.InvalidateCacheEntry(character);

            if (applyChanges) {
                SpeedModifications.ApplySpeedModifications(character, scd);
                DamageModifications.ApplyDamageModification(character, scd);
                SizeModifications.SetSizeModification(character.gameObject, character.m_nview, scd, true);
                HealthModifications.ForceApplyHealthModifications(character, scd);
            }

            return true;
        }

        // Evolving modifier: called each time a creature gains a level from kills (see Modifiers/Evolve.cs).
        // One roll against EvolvingChanceToRollNewModifier; on success the creature gains exactly one new
        // modifier of a single type, picked at random from the types still valid for it. Bosses (with boss
        // modifiers enabled) only ever roll Boss, everything else rolls Major or Minor - mirroring
        // SelectModifiersForCreature. A type is valid when the creature is under its cap for that type (the
        // creature-specific override, else the global MaxXModifiers setting) and at least one selectable
        // modifier of that type remains that the creature does not already carry. The
        // LimitCreatureModifiersToCreatureStarLevel budget is honoured against the level just reached.
        // Returns true when a modifier was added.
        public static bool TryRollEvolutionModifier(Character character, CharacterCacheEntry cacheEntry, int newLevel)
        {
            if (character == null || cacheEntry == null || character.m_nview == null || character.m_nview.GetZDO() == null) { return false; }
            if (ValConfig.EvolvingCanRollNewModifiers.Value == false) { return false; }
            // Modifiers are ZDO-authoritative: only the roller writes them (same gate as CreatureSetupQueue).
            if (CompositeLazyCache.IsZOwner(character) == false && ValConfig.ForceControlAllSpawns.Value == false) {
                Logger.LogDebug($"Evolve modifier roll skipped for {cacheEntry.RefCreatureName}: not the ZDO owner.");
                return false;
            }

            float chance = ValConfig.EvolvingChanceToRollNewModifier.Value;
            if (chance <= 0f) { return false; }
            if (chance < 1f) {
                float roll = UnityEngine.Random.value;
                if (roll >= chance) {
                    Logger.LogDebug($"Evolve modifier roll failed for {cacheEntry.RefCreatureName}: {roll} >= {chance}");
                    return false;
                }
            }

            string creatureName = cacheEntry.RefCreatureName;
            GlobalModifierSettings globalSettings = CreatureModifiersData.ActiveCreatureModifiers.ModifierGlobalSettings;
            if (creatureName != null && globalSettings != null && globalSettings.GlobalIgnorePrefabList != null && globalSettings.GlobalIgnorePrefabList.Contains(creatureName)) {
                Logger.LogDebug($"Evolve modifier roll skipped for {creatureName}: in the global ignore prefab list.");
                return false;
            }

            // Count what the creature already carries (skipping the "None" sentinel) - those are excluded from
            // the roll along with anything the creature was spawned with as not-allowed.
            Dictionary<string, ModifierType> currentMods = CompositeLazyCache.GetCreatureModifiers(character) ?? new Dictionary<string, ModifierType>();
            int majorCount = 0, minorCount = 0, bossCount = 0;
            List<string> exclusions = new List<string>();
            foreach (KeyValuePair<string, ModifierType> kvp in currentMods) {
                if (kvp.Key == NoMods || string.IsNullOrEmpty(kvp.Key)) { continue; }
                exclusions.Add(kvp.Key);
                switch (kvp.Value) {
                    case ModifierType.Boss: bossCount++; break;
                    case ModifierType.Major: majorCount++; break;
                    case ModifierType.Minor: minorCount++; break;
                }
            }
            if (cacheEntry.ModifiersNotAllowed != null) { exclusions.AddRange(cacheEntry.ModifiersNotAllowed); }

            // Same budget as SelectCreatureModifiers / SetupModifiers: a level L creature carries at most L-1 modifiers.
            int totalMods = majorCount + minorCount + bossCount;
            if (ValConfig.LimitCreatureModifiersToCreatureStarLevel.Value && totalMods + 1 >= newLevel) {
                Logger.LogDebug($"Evolve modifier roll for {creatureName}: star level budget exhausted ({totalMods} modifiers at level {newLevel}).");
                return false;
            }

            // Same per-type limits SelectModifiersForCreature rolls against at spawn.
            CreatureSpecificSetting settings = cacheEntry.CreatureSettings;
            bool bossLimits = character.IsBoss() && ValConfig.EnableBossModifiers.Value;
            int maxBoss = bossLimits ? ValConfig.MaxBossModifiersPerBoss.Value : ValConfig.MaxBossModifiersPerCreature.Value;
            if (settings != null && settings.MaxBossModifiers > -1) { maxBoss = settings.MaxBossModifiers; }
            int maxMajor = bossLimits ? ValConfig.MaxMajorModifiersPerBoss.Value : ValConfig.MaxMajorModifiersPerCreature.Value;
            if (settings != null && settings.MaxMajorModifiers > -1) { maxMajor = settings.MaxMajorModifiers; }
            int maxMinor = bossLimits ? ValConfig.MaxMinorModifiersPerBoss.Value : ValConfig.MaxMinorModifiersPerCreature.Value;
            if (settings != null && settings.MaxMinorModifiers > -1) { maxMinor = settings.MaxMinorModifiers; }

            List<ModifierType> candidateTypes = new List<ModifierType>();
            if (bossCount < maxBoss) { candidateTypes.Add(ModifierType.Boss); }
            if (majorCount < maxMajor) { candidateTypes.Add(ModifierType.Major); }
            if (minorCount < maxMinor) { candidateTypes.Add(ModifierType.Minor); }

            // Drop types with nothing left to offer this creature, so an exhausted pool of one type does not
            // waste the roll while the other still has options.
            Dictionary<ModifierType, List<ProbabilityEntry>> pools = new Dictionary<ModifierType, List<ProbabilityEntry>>();
            foreach (ModifierType type in candidateTypes) {
                List<ProbabilityEntry> probabilities = CreatureModifiersData.LazyCacheCreatureModifierSelect(creatureName, cacheEntry.Biome, type);
                if (probabilities != null && probabilities.Any(p => p.SelectionWeight > 0 && exclusions.Contains(p.Name) == false)) {
                    pools[type] = probabilities;
                }
            }
            if (pools.Count == 0) {
                Logger.LogDebug($"Evolve modifier roll for {creatureName}: no modifier type has room or options left (major {majorCount}, minor {minorCount}, boss {bossCount}).");
                return false;
            }

            // Only one type is rolled per evolution.
            List<ModifierType> validTypes = pools.Keys.ToList();
            ModifierType selectedType = validTypes[UnityEngine.Random.Range(0, validTypes.Count)];
            string newModifier = RandomSelect.RandomSelectFromWeightedListWithExclusions(pools[selectedType], exclusions);
            if (string.IsNullOrEmpty(newModifier) || newModifier == NoMods) { return false; }

            Logger.LogDebug($"Evolve: {creatureName} reached level {newLevel} and gained {selectedType} modifier {newModifier}.");
            // applyChanges false: the evolve path re-applies speed/damage/size/health itself right after this.
            if (AddCreatureModifier(character, selectedType, newModifier, applyChanges: false) == false) { return false; }
            // Only this peer's entry has the new modifier's changes. Every other player's view of the creature, its size
            // and the resists their own hits read, only follows once told, as for a modifier given by command. This peer
            // handles it before the call returns, which replaces its cache entry.
            ModifierPeerRefresh.SendChanged(character);
            return true;
        }

    }
}
