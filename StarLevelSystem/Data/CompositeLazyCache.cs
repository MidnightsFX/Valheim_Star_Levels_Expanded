using HarmonyLib;
using StarLevelSystem.common;
using StarLevelSystem.modules;
using StarLevelSystem.modules.CreatureSetup;
using StarLevelSystem.modules.Damage;
using StarLevelSystem.modules.Exclusion;
using StarLevelSystem.modules.LevelSystem;
using StarLevelSystem.modules.Modifiers;
using StarLevelSystem.modules.Sizes;
using StarLevelSystem.modules.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static StarLevelSystem.common.DataObjects;

namespace StarLevelSystem.Data
{
    internal static class CompositeLazyCache
    {
        // Add check to delete creature from Znet that removes the creature from the cache
        // Keyed by the full ZDOID: the bare ZDOID.ID (uint) is only unique per creator peer, so on a
        // dedicated server two creatures spawned by different players share low IDs (1,2,3,...) and
        // would collide, cross-contaminating name/level/modifiers/etc. between unrelated creatures.
        // ZDOIDComparer keeps that full-ZDOID identity (it compares via ZDOID.Equals) and only
        // avoids the static List<long> walk inside ZDOID.GetHashCode.
        private static Dictionary<ZDOID, CharacterCacheEntry> SessionCache = new Dictionary<ZDOID, CharacterCacheEntry>(ZDOIDComparer.Instance);

        private static Dictionary<ZDOID, TreeLevels.TreeSize> TreeSessionCache = new Dictionary<ZDOID, TreeLevels.TreeSize>(ZDOIDComparer.Instance);

        // Memoized SLS_MODSV2 parses: raw ZDO string -> parsed dictionary, per creature.
        // GetCreatureModifiers is called per hit and per death, and the decode only needs to re-run
        // when the stored string actually changed. Evicted with the other per-ZDOID caches.
        private static Dictionary<ZDOID, KeyValuePair<string, Dictionary<string, ModifierType>>> ModifierParseCache = new Dictionary<ZDOID, KeyValuePair<string, Dictionary<string, ModifierType>>>(ZDOIDComparer.Instance);

        public static int GetOrAddCachedTreeEntry(ZNetView zgo) {
            return GetOrAddTreeSize(zgo).Level;
        }

        internal static float GetCachedTreeScale(ZNetView zgo) {
            return GetOrAddTreeSize(zgo).Scale;
        }

        private static TreeLevels.TreeSize GetOrAddTreeSize(ZNetView zgo) {
            if (zgo == null || zgo.IsValid() == false || zgo.GetZDO() == null) { return TreeLevels.Unscaled; }
            ZDOID cid = zgo.GetZDO().m_uid;
            if (TreeSessionCache.TryGetValue(cid, out TreeLevels.TreeSize cached)) { return cached; }
            TreeLevels.TreeSize size = TreeLevels.Compute(zgo.transform.position);
            TreeSessionCache.Add(cid, size);
            return size;
        }

        // Dictionary.Remove already no-ops on a missing key, so a ContainsKey guard only bought a
        // second hash of the ZDOID. This runs once per object on every streaming unload.
        public static void RemoveTreeCacheEntry(ZDOID id) {
            TreeSessionCache.Remove(id);
        }

        // Levels are only worked out on a miss, so without this a loaded tree would keep its old size and loot after a
        // tree setting changed.
        internal static void FlushTreeCache() {
            TreeSessionCache.Clear();
        }

        internal static void FlushCache() {
            Logger.LogDebug("Flushing creature cache...");
            SessionCache.Clear();
            ModifierParseCache.Clear();
            CreatureModifierOverrides.FlushCache();
            // A tree's biome settings can come from a custom biome's fallback, which a new biome table or LevelSettings.yaml changes.
            TreeSessionCache.Clear();
        }

        // Safe check for zownership
        public static bool IsZOwner(Character character) {
            if (character == null || character.m_nview == null) { return false; }
            return character.m_nview.IsOwner();
        }

        // Whether a creature's ZDO carries a finished roll: a stored level and a stored modifier set. The owner writes
        // both in one StartZOwnerCreatureRoutines pass (s_level even when it rolled 1, SLS_MODSV2 even when it rolled
        // no modifiers - SelectModifiersForCreature then returns the "None" entry), so any peer that sees both can set
        // the creature up from its ZDO without rolling. SLS_MODIFIERS is the pre-V2 storage older saves still carry.
        // At most three ZDO lookups: CreatureSetupQueue asks this once per poll for every creature it is waiting on.
        internal static bool HasRolledSetup(ZDO zdo) {
            if (zdo == null || zdo.GetInt(ZDOVars.s_level, 0) <= 0) { return false; }
            return zdo.GetString(SLS_MODSV2, null) != null || zdo.GetByteArray(SLS_MODIFIERS) != null;
        }

        public static CharacterCacheEntry GetCacheEntry(ZDOID cid)
        {
            if (SessionCache.ContainsKey(cid)) {
                return SessionCache[cid];
            }
            return null;
        }

        // Check for cached creature data
        public static CharacterCacheEntry GetCacheEntry(Character character) {
            CharacterCacheEntry characterCacheEntry = RetrieveStoredCreatureFromCache(character);
            return characterCacheEntry;
        }

        public static void ClearCachedCreature(Character character) {
            if (character == null || character.m_nview == null || character.IsPlayer() || character.m_nview.GetZDO() == null) { return; }
            ZDOID cid = character.GetZDOID();
            SessionCache.Remove(cid);
        }

        public static CharacterCacheEntry GetAndSetLocalCache(Character character, int leveloverride = 0, Dictionary<string, ModifierType> requiredModifiers = null, List<string> notAllowedModifiers = null, bool updateCache = false) {

            // Check for cached creature data
            CharacterCacheEntry cacheEntry = RetrieveStoredCreatureFromCache(character);
            if (cacheEntry != null && updateCache == false) {
                return cacheEntry;
            }

            // A creature without a live nview/ZDO cannot be built - callers can reach this during
            // spawn/teardown windows where the view is already gone.
            if (character == null || character.m_nview == null || character.m_nview.GetZDO() == null) {
                return cacheEntry;
            }
            Excluded excluded = CreatureExclusion.Get(character);
            if ((excluded & Excluded.Setup) == Excluded.Setup) { return cacheEntry; }

            CharacterCacheEntry characterEntry = new CharacterCacheEntry() { };
            characterEntry.ZDO = character.m_nview.GetZDO();
            // Get character based biome and creature configuration
            //Logger.LogDebug($"Checking Creature {character.gameObject.name} biome settings");
            LevelSelection.SelectCreatureBiomeSettings(character.gameObject, out string creatureName, out DataObjects.CreatureSpecificSetting creatureSettings, out BiomeSpecificSetting biomeSettings, out Heightmap.Biome biome);

            characterEntry.CreatureSettings = creatureSettings;

            // Set biome | used to deletion check
            characterEntry.Biome = biome;
            characterEntry.RefCreatureName = creatureName;

            // Determine creature spawn rate, and if it should be queued for deletion
            DetermineCreatureSpawnRate(characterEntry, biomeSettings, creatureSettings);

            if (requiredModifiers == null) {
                if (creatureSettings != null && creatureSettings.RequiredModifiers != null) {
                    requiredModifiers = creatureSettings.RequiredModifiers;
                }
            } else {
                if (creatureSettings != null && creatureSettings.RequiredModifiers != null) {
                    // Merge required modifiers
                    foreach (var reqmod in creatureSettings.RequiredModifiers) {
                        if (requiredModifiers.ContainsKey(reqmod.Key) == false) {
                            requiredModifiers.Add(reqmod.Key, reqmod.Value);
                        }
                    }
                }
            }
            // Set modifier requirements
            characterEntry.ModifiersNotAllowed = notAllowedModifiers;
            characterEntry.ModifiersRequired = requiredModifiers;

            characterEntry.CreatureModifiers = (excluded & Excluded.Modifiers) != 0 ? new Dictionary<string, ModifierType>() : GetCreatureModifiers(character);

            // Only allowed to set levels if this is the ZOwner
            bool isOwner = IsZOwner(character);
            if ((excluded & Excluded.Level) != 0) {
                // Whatever vanilla or the creature's own mod gave it, which nothing here rolls or writes.
                characterEntry.Level = Mathf.Max(1, character.GetLevel());
            } else {
                characterEntry.Level = LevelSelection.DetermineLevel(character, characterEntry.ZDO, creatureSettings, biomeSettings, biome, leveloverride, allowRoll: isOwner);
            }

            // Update the local level for non-zowners once it has been set. Not their max health: SetupMaxHealth writes
            // s_maxHealth to the ZDO, which only the owner may do (vanilla calls it on the owner alone, in
            // Character.Awake). GetMaxHealth reads the ZDO, so a non-owner already shows the owner's value, and the
            // vanilla base * level this used to write here clobbered the owner's SLS health whenever it won the race.
            if (isOwner == false && characterEntry.Level > 0 && character.m_level != characterEntry.Level) {
                character.m_level = characterEntry.Level;
            }

            // Build creature name. MUST come after the m_level correction above: the name builder budgets its
            // segments off chara.m_level, which vanilla defaults to 1 until the rolled level is applied. Built
            // any earlier the budget is 0 and every modifier is dropped from the name.
            characterEntry.CreatureNameLocalizable = CreatureModifiers.BuildCreatureLocalizableName(character, characterEntry.CreatureModifiers);

            // Set creature Colorization pallete
            //Logger.LogDebug("Selecting creature colorization");
            characterEntry.Colorization = Colorization.DetermineCharacterColorization(character, characterEntry.Level);

            //Logger.LogDebug("Selecting creature Damage Recieved, Per Level and base values.");
            characterEntry.DamageRecievedModifiers = DamageModifications.DetermineCreatureDamageRecievedModifiers(biomeSettings, creatureSettings);
            characterEntry.CreaturePerLevelValueModifiers = DamageModifications.DetermineCharacterPerLevelStats(biomeSettings, creatureSettings, character.IsBoss());
            characterEntry.CreatureBaseValueModifiers = DamageModifications.DetermineCreatureBaseStats(biomeSettings, creatureSettings);
            // Then whatever the spawn that created this creature gave it on top (nemesis bosses and minions).
            ApplyPersistedStatOverrides(characterEntry.ZDO, characterEntry);

            // skip setting cache if the creature is gone already
            ZDOID uid = character.GetZDOID();

            // If this creatures level wasn't setup yet, we do not cache it so it is refreshed until the values are set.
            if (characterEntry.Level <= 0) {
                return characterEntry;
            }
            //Logger.LogDebug($"Determined {creatureName} level {characterEntry.Level} Setting cache {uid}");
            if (SessionCache.ContainsKey(uid)) {
                if (updateCache) {
                    SessionCache[uid] = characterEntry;
                }
            } else {
                SessionCache.Add(uid, characterEntry);
            }

            // Return the entry to the caller
            return characterEntry;
        }

        // SAFE to re-run
        public static void StartZOwnerCreatureRoutines(Character chara, CharacterCacheEntry characterEntry, bool spawnratecheck = true) {
            if (characterEntry == null || chara == null) { return; }
            // This MUST only run on zowners
            if (IsZOwner(chara) == false) { return; }
            if (characterEntry.Level == 0) { characterEntry.Level = 1; }
            Excluded excluded = CreatureExclusion.Get(chara);

            // Destroy character if its selected for deletion. A creature another mod manages the spawn of is
            // never removed by a disabled-spawn rule: that mod put it there on purpose (a bounty target). Nor is a
            // final boss aspect, whose death is what moves that fight on (see BossPhases).
            if (characterEntry.ShouldDelete && chara.m_tamed == false && (excluded & Excluded.SpawnRules) == 0 && BossPhases.IsAspect(chara) == false) {
                TaskRunner.Run().StartCoroutine(Spawnrate.DestroyCoroutine(chara.gameObject));
                return;
            }

            if ((excluded & Excluded.Level) == 0) { characterEntry = ApplyRolledLevel(chara, characterEntry); }
            if ((excluded & Excluded.Modifiers) == 0) { ApplyRolledModifiers(chara, characterEntry); }

            if ((excluded & Excluded.SpawnRules) != 0) { return; }
            // Get/set check SLS_SPAWN_MULT - applies spawn if not already applied
            if (spawnratecheck == false) {
                characterEntry.ZDO.Set(SLS_SPAWN_MULT, true);
            } else {
                Spawnrate.CheckSetApplySpawnrate(chara, characterEntry);
            }
        }

        // Returns the entry to carry on with: an over-level creature's is rebuilt here.
        private static CharacterCacheEntry ApplyRolledLevel(Character chara, CharacterCacheEntry characterEntry) {
            int clevel = chara.GetLevel();
            // Set level ZDO, only if its not been set, and only if its not what the cache is expecting.
            // Character.m_level defaults to 1 when s_level is absent, so clevel==1 cannot distinguish
            // "rolled a 1" from "never rolled". Leaving the key unset makes DetermineLevel (which reads
            // it with a default of 0) treat the creature as unresolved forever on non-owner peers, and
            // re-roll a fresh level on the owner on every cache rebuild. Persist it even when it is 1.
            int storedLevel = chara.m_nview.GetZDO().GetInt(ZDOVars.s_level, 0);
            if (clevel <= 1 && (storedLevel <= 0 || characterEntry.Level != clevel)) {
                // Can't use the standard set level here- as we want to set the character level to 1 sometimes, and that will be ignored here.
                chara.m_nview.GetZDO().Set(ZDOVars.s_level, characterEntry.Level);
                chara.m_level = characterEntry.Level;
                UIHudControl.InvalidateCacheEntry(chara);
            }

            // Reset character level if its overleveled.
            // Must use the exact same bound as LevelSelection.DetermineLevel's reroll gate - see the comment
            // on GetMaxCreatureLevel. If this bound is looser, over-level creatures re-roll forever without
            // ever having their ZDO corrected. That includes the biome settings: DetermineLevel resolves
            // them for its gate, so omitting them here made the two bounds drift (and the HUD loop the
            // invalidate/rebuild cycle) whenever a BiomeMaxLevelOverride was configured.
            LevelSelection.SelectCreatureBiomeSettings(chara.gameObject, out _, out _, out BiomeSpecificSetting overlevelBiomeSettings, out Heightmap.Biome overlevelBiome);
            int maxlevel = LevelSelection.GetMaxCreatureLevel(chara, characterEntry.CreatureSettings, overlevelBiomeSettings, overlevelBiome);
            if (LevelSelection.OverLevelRerollEnabled(chara) && clevel > maxlevel) {
                CharacterCacheEntry rebuilt = CompositeLazyCache.GetAndSetLocalCache(chara, updateCache: true);
                if (rebuilt != null) { characterEntry = rebuilt; }
                Logger.LogDebug($"{characterEntry.RefCreatureName} level {clevel} over max {maxlevel}, resetting to {maxlevel}");
                chara.m_nview.GetZDO().Set(ZDOVars.s_level, maxlevel);
                chara.m_level = maxlevel;
                SizeModifications.SetSizeModification(chara.gameObject, chara.m_nview, characterEntry);
                Colorization.ApplyColorizationWithoutLevelEffects(chara.gameObject, characterEntry.Colorization);
                UIHudControl.InvalidateCacheEntry(chara);
            }

            // Ensure force leveled characters and bosses get their level set even if they are not being directly setup
            if (chara.IsBoss() && ValConfig.ControlBossSpawns.Value) {
                chara.m_nview.GetZDO().Set(ZDOVars.s_level, characterEntry.Level);
            }
            return characterEntry;
        }

        private static void ApplyRolledModifiers(Character chara, CharacterCacheEntry characterEntry) {
            // Setup the creatures modifiers if it does not have any- ideally this only gets calculated on the zowners first setup
            // If network calls are significantly delayed this could be updated by a client and overwritten
            if (characterEntry.CreatureModifiers == null || characterEntry.CreatureModifiers.Count == 0) {
                // Defensive re-read: the cache was built from the ZDO earlier in this coroutine,
                // but the ZDO may have received SLS_MODSV2 from another peer since then (the
                // common failure mode with FGN-style server-authority patches that ping-pong
                // ZDO ownership). Read straight from the ZDO once more before re-rolling so we
                // don't clobber persisted modifiers with a fresh random roll.
                Dictionary<string, ModifierType> persistedMods = GetCreatureModifiers(chara);
                if (persistedMods != null && persistedMods.Count > 0) {
                    characterEntry.CreatureModifiers = persistedMods;
                    UpdateCharacterCacheEntry(chara, characterEntry);
                } else {
                    characterEntry.CreatureModifiers = CreatureModifiers.SelectModifiersForCreature(
                        chara,
                        creatureName: characterEntry.RefCreatureName,
                        creature_settings: characterEntry.CreatureSettings,
                        biome: characterEntry.Biome,
                        level: characterEntry.Level,
                        requiredModifiers: characterEntry.ModifiersRequired,
                        notAllowedModifiers: characterEntry.ModifiersNotAllowed
                        );
                    SetCreatureModifiers(chara, characterEntry.CreatureModifiers);
                }
            } else {
                MigrateStoredModifiers(chara);
            }
        }

        public static CharacterCacheEntry RetrieveStoredCreatureFromCache(Character character)
        {
            //Logger.LogDebug($"Retrieving cached creature data for ( {character == null} || {character.m_nview == null} || {character.IsPlayer()} || {character.m_nview.GetZDO() == null})");
            if (character == null || character.GetZDOID() == ZDOID.None || character.IsPlayer()) { return null; }
            ZDOID cid = character.GetZDOID();
            if (SessionCache.ContainsKey(cid)) { return SessionCache[cid]; }
            return null;
        }

        public static void UpdateCharacterCacheEntry(Character character, CharacterCacheEntry scd)
        {
            ZDOID cid = character.GetZDOID();
            if (SessionCache.ContainsKey(cid))
            {
                SessionCache[cid] = scd; 
            } else {
                SessionCache.Add(cid, scd);
            }
        }

        // Shared by every modifier-excluded creature, so a read per hit or death allocates nothing. Never change it.
        private static readonly Dictionary<string, ModifierType> NoModifiers = new Dictionary<string, ModifierType>();

        // Every modifier patch reads a creature's modifiers through here or TryGetCreatureModifier, so a creature whose
        // modifiers another mod keeps runs none of them, including ones stored before it was excluded.
        public static Dictionary<string, ModifierType> GetCreatureModifiers(Character character)
        {
            if (character == null || character.m_nview == null) { return null; }
            ZDO zdo = character.m_nview.GetZDO();
            if (zdo == null) { return null; }
            if ((CreatureExclusion.Get(character, zdo) & Excluded.Modifiers) != 0) { return NoModifiers; }
            string mods = zdo.GetString(SLS_MODSV2, null);
            // Priority storage of V2 Mod format
            if (mods != null) { return ParseStoredModifiers(zdo, mods); }

            CreatureModifiersZNetProperty StoredMods = new CreatureModifiersZNetProperty(SLS_MODIFIERS, character.m_nview, null);
            return StoredMods.Get();
        }

        // Whether the creature carries `modifier`, and at which tier, for checks that run on every hit. Unlike
        // GetCreatureModifiers this allocates nothing for a creature with no stored modifiers, where that falls through
        // to the pre-V2 property and builds it and an empty dictionary on every call. Only a creature still on the
        // pre-V2 storage pays for the full read.
        public static bool TryGetCreatureModifier(Character character, string modifier, out ModifierType type) {
            type = default;
            if (character == null || character.m_nview == null) { return false; }
            ZDO zdo = character.m_nview.GetZDO();
            if (zdo == null) { return false; }
            if ((CreatureExclusion.Get(character, zdo) & Excluded.Modifiers) != 0) { return false; }
            Dictionary<string, ModifierType> parsed;
            string mods = zdo.GetString(SLS_MODSV2, null);
            if (mods != null) {
                parsed = ParseStoredModifiers(zdo, mods);
            } else if (zdo.GetByteArray(SLS_MODIFIERS) != null) {
                parsed = GetCreatureModifiers(character);
            } else {
                return false;
            }
            return parsed != null && parsed.TryGetValue(modifier, out type);
        }

        // The returned dictionary is shared with every later read of the same stored value: copy it before changing it.
        private static Dictionary<string, ModifierType> ParseStoredModifiers(ZDO zdo, string mods) {
            ZDOID cid = zdo.m_uid;
            if (ModifierParseCache.TryGetValue(cid, out KeyValuePair<string, Dictionary<string, ModifierType>> cached) && cached.Key == mods) {
                return cached.Value;
            }
            Dictionary<string, ModifierType> parsed;
            if (StoredModifierFormat.IsCompact(mods)) {
                StoredModifierFormat.TryDecodeSet(mods, out parsed);
            } else if (StoredModifierFormat.TryParse(mods, out parsed) == false) {
                try {
                    parsed = DataObjects.yamlDeserializer.Deserialize<Dictionary<string, ModifierType>>(mods);
                }
                catch { parsed = null; }
            }
            // A failed parse is cached too, so a malformed string doesn't re-parse on every hit.
            ModifierParseCache[cid] = new KeyValuePair<string, Dictionary<string, ModifierType>>(mods, parsed);
            return parsed;
        }

        // Only the owner persists the list (strict ZDO-owner authority). A non-owner's call - an API call, which
        // APIOwnerRelay also replays on the owner - still updates this peer's cache entry, so its own view changes at once.
        public static void SetCreatureModifiers(Character chara, Dictionary<string, ModifierType> modifiers)
        {
            if (CreatureExclusion.Has(chara, Excluded.Modifiers)) { return; }
            if (IsZOwner(chara)) {
                WriteStoredModifiers(chara, modifiers);
            }
            CharacterCacheEntry cce = GetCacheEntry(chara);
            if (cce != null) {
                cce.CreatureModifiers = modifiers;
                UpdateCharacterCacheEntry(chara, cce);
            }
        }

        // Rewrites a set an older version stored (JSON text, or the pre-V2 binary) in the compact form, once the owner
        // has the creature. Every peer reads the old forms too, so this only shrinks what the ZDO carries from now on.
        internal static void MigrateStoredModifiers(Character chara) {
            if (IsZOwner(chara) == false) { return; }
            ZDO zdo = chara.m_nview.GetZDO();
            string stored = zdo.GetString(SLS_MODSV2, null);
            if (StoredModifierFormat.IsCompact(stored)) { return; }
            if (stored == null && zdo.GetByteArray(SLS_MODIFIERS) == null) { return; }
            Dictionary<string, ModifierType> mods = GetCreatureModifiers(chara);
            // Unreadable: left for the owner's setup, which rolls a set as for a creature that has none.
            if (mods == null || mods.Count == 0) { return; }
            WriteStoredModifiers(chara, mods);
        }

        private static void WriteStoredModifiers(Character chara, Dictionary<string, ModifierType> modifiers) {
            // No set at all (an entry whose stored set did not read) is left unwritten, to be rolled; storing it would
            // read back as a creature that rolled no modifiers.
            if (modifiers == null) { return; }
            List<string> dropped = new List<string>();
            string stored = StoredModifierFormat.EncodeSet(modifiers, dropped);
            if (dropped.Count > 0) {
                Logger.LogDebug($"{chara.name}: modifiers {string.Join(", ", dropped)} have no modifier ID here and were not stored.");
            }
            ZDO zdo = chara.m_nview.GetZDO();
            zdo.Set(SLS_MODSV2, stored);
            // The pre-V2 key goes from this peer's copy, so its own sends stop carrying it. Others keep theirs (a removed
            // key never reaches a peer that has it) but read SLS_MODSV2 first.
            zdo.RemoveByteArray(SLS_MODIFIERS.GetStableHashCode());
        }

        // Persists the stat overrides a spawn definition gave this creature (a NemesisSpawn's or NemesisMinion's
        // CreatureBaseValueModifiers and CreaturePerLevelValueModifiers) so every later cache build applies them
        // again: another peer's, the next owner's after a handoff, and the one after a reload. Before this they
        // lived only in the session cache entry built at spawn time, so a remote Nemesis boss lost its 4x health
        // and 1.5x damage after a server restart. Stored like SLS_MODSV2; null or empty dictionaries write nothing.
        public static void SetStatOverrides(Character chara, Dictionary<CreatureBaseAttribute, float> baseStats, Dictionary<CreaturePerLevelAttribute, float> perLevelStats)
        {
            PersistStatOverrides(chara, SLS_BASE_STATS, baseStats);
            PersistStatOverrides(chara, SLS_PERLEVEL_STATS, perLevelStats);
        }

        // Merges one stat dictionary into what the creature's ZDO already carries under `key` and writes the result
        // back, so the next cache build on any peer applies it again. Merged rather than replaced so an API caller
        // setting one attribute keeps the others a spawn definition (or an earlier call) stored. Only the ZDO owner
        // writes: a non-owner's write would be overwritten by the owner's next sync anyway, and would fight it.
        public static void PersistStatOverrides<TKey>(Character chara, string key, Dictionary<TKey, float> values)
        {
            if (values == null || values.Count == 0) { return; }
            if (chara == null || chara.m_nview == null || chara.m_nview.GetZDO() == null || IsZOwner(chara) == false) { return; }
            ZDO zdo = chara.m_nview.GetZDO();
            Dictionary<TKey, float> merged = ReadPersistedStats<TKey>(zdo, key, chara.name) ?? new Dictionary<TKey, float>();
            foreach (KeyValuePair<TKey, float> stat in values) { merged[stat.Key] = stat.Value; }
            zdo.Set(key, DataObjects.yamlSerializerJsonCompat.Serialize(merged));
        }

        // Drops one stat from what PersistStatOverrides stored under `key`, so the next cache build on any peer goes
        // back to the configured value. Owner only, like the write.
        public static void ClearStatOverride<TKey>(Character chara, string key, TKey stat)
        {
            if (chara == null || chara.m_nview == null || chara.m_nview.GetZDO() == null || IsZOwner(chara) == false) { return; }
            ZDO zdo = chara.m_nview.GetZDO();
            Dictionary<TKey, float> stored = ReadPersistedStats<TKey>(zdo, key, chara.name);
            if (stored == null || stored.Remove(stat) == false) { return; }
            // Empty reads back as nothing stored.
            zdo.Set(key, stored.Count == 0 ? string.Empty : DataObjects.yamlSerializerJsonCompat.Serialize(stored));
        }

        // A value this build cannot parse is skipped with a warning rather than failing the build, which would
        // leave the creature without a cache entry for the whole session.
        internal static Dictionary<TKey, float> ReadPersistedStats<TKey>(ZDO zdo, string key, string creatureName)
        {
            if (zdo == null) { return null; }
            string yaml = zdo.GetString(key, null);
            if (string.IsNullOrEmpty(yaml)) { return null; }
            try {
                return DataObjects.yamlDeserializer.Deserialize<Dictionary<TKey, float>>(yaml);
            } catch (System.Exception e) {
                Logger.LogWarning($"Could not read the saved {key} stat overrides of {creatureName}; ignoring them. {e.Message}");
                return null;
            }
        }

        private static void ApplyPersistedStats<TKey>(ZDO zdo, string key, string creatureName, Dictionary<TKey, float> target)
        {
            if (target == null) { return; }
            Dictionary<TKey, float> stats = ReadPersistedStats<TKey>(zdo, key, creatureName);
            if (stats == null) { return; }
            foreach (KeyValuePair<TKey, float> stat in stats) { target[stat.Key] = stat.Value; }
        }

        // Merges the persisted overrides onto the biome/creature-derived dictionaries of a freshly built entry.
        private static void ApplyPersistedStatOverrides(ZDO zdo, CharacterCacheEntry entry)
        {
            if (zdo == null || entry == null) { return; }
            ApplyPersistedStats(zdo, SLS_BASE_STATS, entry.RefCreatureName, entry.CreatureBaseValueModifiers);
            ApplyPersistedStats(zdo, SLS_PERLEVEL_STATS, entry.RefCreatureName, entry.CreaturePerLevelValueModifiers);
            ApplyPersistedStats(zdo, SLS_DMGRECV_STATS, entry.RefCreatureName, entry.DamageRecievedModifiers);
            ApplyPersistedStats(zdo, SLS_DMGBONUS_STATS, entry.RefCreatureName, entry.CreatureDamageBonus);
        }

        public static bool IsSpawnManaged(Character chara)
        {
            if (chara == null || chara.m_nview == null) { return false; }
            ZDO zdo = chara.m_nview.GetZDO();
            return zdo != null && zdo.GetBool(SLS_SPAWN_MANAGED, false);
        }

        private static void DetermineCreatureSpawnRate(CharacterCacheEntry characterEntry, BiomeSpecificSetting biomeSettings, CreatureSpecificSetting creatureSettings) {
            bool isNight = EnvMan.IsNight();

            if (biomeSettings != null && biomeSettings.CreatureSpawnsDisabled != null && biomeSettings.CreatureSpawnsDisabled.Contains(characterEntry.RefCreatureName)) {
                characterEntry.ShouldDelete = true;
                return;
            }

            // Spawn rate: select the day or night rate without mutating the shared config.
            // Creature spawn rate takes precedence over the biome spawn rate.
            if (biomeSettings != null) {
                float biomeRate = biomeSettings.SpawnRateModifier;
                if (isNight && biomeSettings.NightSettings != null && biomeSettings.NightSettings.SpawnRateModifier != 1f) {
                    biomeRate = biomeSettings.NightSettings.SpawnRateModifier;
                }
                characterEntry.SpawnRateModifier = biomeRate;
            }
            if (creatureSettings != null) {
                // Creature day rate overrides the biome value only when explicitly changed (1f = inherit).
                if (creatureSettings.SpawnRateModifier != 1f) {
                    characterEntry.SpawnRateModifier = creatureSettings.SpawnRateModifier;
                }
                if (isNight && creatureSettings.NightSettings != null && creatureSettings.NightSettings.SpawnRateModifier != 1f) {
                    characterEntry.SpawnRateModifier = creatureSettings.NightSettings.SpawnRateModifier;
                }
            }

            // Night-time spawn disable checks
            if (isNight) {
                //Logger.LogDebug($"Biome has {biome_settings.NightSettings.creatureSpawnsDisabled.Count} disabled creatures: {string.Join(",", biome_settings.NightSettings.creatureSpawnsDisabled)}");
                if (biomeSettings != null && biomeSettings.NightSettings != null
                    && biomeSettings.NightSettings.CreatureSpawnsDisabled != null
                    && biomeSettings.NightSettings.CreatureSpawnsDisabled.Contains(characterEntry.RefCreatureName)) {
                    //Logger.LogDebug("Biome has spawn disabled.");
                    characterEntry.ShouldDelete = true;
                    return;
                }
                if (creatureSettings != null && creatureSettings.NightSettings != null
                    && creatureSettings.NightSettings.CreatureSpawnsDisabled == true) {
                    //Logger.LogDebug("Creature has spawn disabled.");
                    characterEntry.ShouldDelete = true;
                }
            }
        }

        // Evict on ZNetView.ResetZDO: the single choke point every despawn path shares. Hooking
        // ZNetScene.Destroy only covered explicit kills - distance unloading (RemoveObjects) and
        // remote destruction (OnZDODestroyed) call Object.Destroy directly and never pass through
        // ZNetScene.Destroy, so entries for every creature and tree that streamed out of the active
        // area leaked for the whole session.
        [HarmonyPatch(typeof(ZNetView), nameof(ZNetView.ResetZDO))]
        public static class CleanupDeletedCreatures {
            private static void Prefix(ZNetView __instance) {
                if (__instance == null || __instance.m_zdo == null) { return; }
                ZDOID id = __instance.m_zdo.m_uid;
                SessionCache.Remove(id);
                CreatureSetupQueue.RemoveTracking(id);
                // Every other per-ZDOID cache has to be dropped here too, otherwise they grow for the
                // whole session (trees/creature huds are never otherwise evicted on despawn).
                ModifierParseCache.Remove(id);
                CreatureModifierOverrides.Forget(id);
                RemoveTreeCacheEntry(id);
                UIHudControl.RemoveExtendedHudFromCache(id);
                MountScaling.Forget(id);
                CreatureExclusion.Forget(id);
            }
        }
    }
}
