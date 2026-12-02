using JetBrains.Annotations;
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace StarLevelSystem
{
    
    [PublicAPI]
    public static class API
    {
        private static readonly Type APIReciever;
        private static readonly MethodInfo UpdateCreatureLevel;
        private static readonly MethodInfo UpdateCreatureColorization;

        private static readonly MethodInfo GetBaseAttributeValue;
        private static readonly MethodInfo UpdateCreatureBaseAttributes;
        private static readonly MethodInfo GetAllBaseAttributeValues;
        private static readonly MethodInfo SetAllBaseAttributeValues;

        private static readonly MethodInfo GetPerLevelAttributeValue;
        private static readonly MethodInfo UpdateCreaturePerLevelAttributes;
        private static readonly MethodInfo GetAllPerLevelAttributeValues;
        private static readonly MethodInfo SetAllPerLevelAttributeValues;

        private static readonly MethodInfo GetCreatureDamageRecievedModifier;
        private static readonly MethodInfo UpdateCreatureDamageRecievedModifier;
        private static readonly MethodInfo GetAllDamageRecievedModifiers;
        private static readonly MethodInfo SetAllDamageRecievedModifiers;

        private static readonly MethodInfo GetCreatureDamageBonus;
        private static readonly MethodInfo UpdateCreatureDamageBonus;
        private static readonly MethodInfo GetAllDamageBonus;
        private static readonly MethodInfo SetAllDamageBonus;

        private static readonly MethodInfo ApplyUpdatesToCreature;
        private static readonly MethodInfo SetCreatureSpawnManagedMethod;

        private static readonly MethodInfo GetPossibleModifiersForType;
        private static readonly MethodInfo GetAllModifiersForCreature;
        private static readonly MethodInfo AddModifierToCreature;
        private static readonly MethodInfo RemoveModifierFromCreatureMethod;
        private static readonly MethodInfo SetCreatureModifierConfigMethod;
        private static readonly MethodInfo ClearCreatureModifierConfigMethod;
        private static readonly MethodInfo GetCreatureModifierConfigMethod;

        private static readonly MethodInfo AddNewModifierToSLS;

        // Enemy hud
        private static readonly MethodInfo SetEnemyHudChangesDisabledMethod;

        // Custom biomes
        private static readonly MethodInfo RegisterBiomeMethod;
        private static readonly MethodInfo TryGetBiomeByNameMethod;
        private static readonly MethodInfo GetBiomeNameMethod;
        private static readonly MethodInfo GetDisabledEnemyHudChangesMethod;
        private static readonly MethodInfo GetCreatureHudInfoMethod;
        private static readonly MethodInfo GetCreatureEvolveProgressMethod;

        // Location Reset
        private static readonly MethodInfo RegisterLocationResetTargetMethod;
        private static readonly MethodInfo UnregisterLocationResetTargetMethod;
        private static readonly MethodInfo GetRegisteredLocationResetTargetsMethod;
        private static readonly MethodInfo GetLocationResetTargetInfoMethod;
        private static readonly MethodInfo IsLocationResetReadyMethod;
        private static readonly MethodInfo GetLocationResetStatusMethod;
        private static readonly MethodInfo IsKnownResetTargetNameMethod;
        private static readonly MethodInfo GetLocationLastResetMethod;
        private static readonly MethodInfo GetSecondsUntilLocationResetMethod;
        private static readonly MethodInfo GetLocationResetInfoMethod;
        private static readonly MethodInfo GetChunkResetInfoMethod;
        private static readonly MethodInfo ResetNamedLocationMethod;
        private static readonly MethodInfo ResetLocationsInRadiusMethod;

        // Versioning
        private static readonly MethodInfo GetApiVersionMethod;
        private static readonly MethodInfo GetCapabilityMethod;

        // Creature exclusion
        private static readonly MethodInfo RegisterCreatureExclusionMethod;
        private static readonly MethodInfo UnregisterCreatureExclusionMethod;
        private static readonly MethodInfo SetCreatureExcludedMethod;
        private static readonly MethodInfo IsExcludedMethod;
        private static readonly MethodInfo IsZdoExcludedMethod;
        private static readonly MethodInfo GetCreatureExclusionMethod;

        // Area and object protection
        private static readonly MethodInfo RegisterAreaProtectionMethod;
        private static readonly MethodInfo RegisterObjectProtectionMethod;
        private static readonly MethodInfo UnregisterProtectionMethod;
        private static readonly MethodInfo IsAreaProtectedMethod;
        private static readonly MethodInfo IsObjectProtectedMethod;

        /// <summary>
        /// True when Star Level System is installed at all. This only proves the receiver TYPE
        /// resolved - it says nothing about which methods that build actually has.
        /// </summary>
        public static bool IsAvailable => APIReciever != null;

        /// <summary>
        /// True when the installed Star Level System is new enough to expose the Location Reset API.
        /// Check this rather than IsAvailable before calling anything in that section: a consumer
        /// shipping a newer copy of this file than the installed mod would otherwise call through a
        /// null MethodInfo.
        /// </summary>
        public static bool SupportsLocationReset => ResetNamedLocationMethod != null;

        /// <summary>
        /// True when the installed Star Level System has SetCreatureSpawnManaged. Older builds make that call return false.
        /// </summary>
        public static bool SupportsSpawnManaged => SetCreatureSpawnManagedMethod != null;

        /// <summary>
        /// True when the installed Star Level System has per-creature modifier values (SetCreatureModifierConfig and the
        /// rest of that section) and RemoveModifierFromTargetCreature. Older builds make those calls return false or null.
        /// </summary>
        public static bool SupportsModifierConfig => SetCreatureModifierConfigMethod != null;

        /// <summary>
        /// True when the installed Star Level System has the Enemy Hud section: SetEnemyHudChangesDisabled,
        /// GetDisabledEnemyHudChanges, GetCreatureHudInfo and GetCreatureEvolveProgress. Older builds make those calls
        /// return false, 0, null and -1.
        /// </summary>
        public static bool SupportsEnemyHud => SetEnemyHudChangesDisabledMethod != null;

        /// <summary>
        /// True when the installed Star Level System has the custom biome section: RegisterBiome, TryGetBiomeByName and
        /// GetBiomeName. Older builds make those return false, false and null.
        /// </summary>
        public static bool SupportsCustomBiomes => RegisterBiomeMethod != null;

        /// <summary>
        /// True when the installed Star Level System has creature exclusion: RegisterCreatureExclusion,
        /// SetCreatureExcluded, IsExcluded and GetCreatureExclusion. Older builds make those return false, 0 and false.
        /// Check GetCapability(CapCreatureExclusion) for what is guaranteed.
        /// </summary>
        public static bool SupportsCreatureExclusion => SetCreatureExcludedMethod != null;

        /// <summary>
        /// True when the installed Star Level System has area and object protection: RegisterAreaProtection,
        /// RegisterObjectProtection, UnregisterProtection, IsAreaProtected and IsObjectProtected.
        /// </summary>
        public static bool SupportsAreaProtection => RegisterAreaProtectionMethod != null;

        static API() {
            APIReciever = Type.GetType("StarLevelSystem.modules.APIReciever, StarLevelSystem");
            if (APIReciever == null) return;
            UpdateCreatureLevel = APIReciever.GetMethod("UpdateCreatureLevel", BindingFlags.Public | BindingFlags.Static);
            UpdateCreatureColorization = APIReciever.GetMethod("UpdateCreatureColorization",  BindingFlags.Public | BindingFlags.Static);
            GetBaseAttributeValue = APIReciever.GetMethod("GetBaseAttributeValue",  BindingFlags.Public | BindingFlags.Static);
            UpdateCreatureBaseAttributes = APIReciever.GetMethod("UpdateCreatureBaseAttributes",  BindingFlags.Public | BindingFlags.Static);
            GetAllBaseAttributeValues = APIReciever.GetMethod("GetAllBaseAttributes", BindingFlags.Public | BindingFlags.Static);
            SetAllBaseAttributeValues = APIReciever.GetMethod("SetAllBaseAttributes", BindingFlags.Public | BindingFlags.Static);
            GetPerLevelAttributeValue = APIReciever.GetMethod("GetPerLevelAttributeValue", BindingFlags.Public | BindingFlags.Static);
            UpdateCreaturePerLevelAttributes = APIReciever.GetMethod("UpdateCreaturePerLevelAttributes", BindingFlags.Public | BindingFlags.Static);
            GetAllPerLevelAttributeValues = APIReciever.GetMethod("GetAllPerLevelAttributes", BindingFlags.Public | BindingFlags.Static);
            SetAllPerLevelAttributeValues = APIReciever.GetMethod("SetAllPerLevelAttributes", BindingFlags.Public | BindingFlags.Static);
            GetCreatureDamageRecievedModifier = APIReciever.GetMethod("GetCreatureDamageRecievedModifier", BindingFlags.Public | BindingFlags.Static);
            UpdateCreatureDamageRecievedModifier = APIReciever.GetMethod("UpdateCreatureDamageRecievedModifier", BindingFlags.Public | BindingFlags.Static);
            GetAllDamageRecievedModifiers = APIReciever.GetMethod("GetAllDamageRecievedModifiers", BindingFlags.Public | BindingFlags.Static);
            SetAllDamageRecievedModifiers = APIReciever.GetMethod("SetAllDamageRecievedModifiers", BindingFlags.Public | BindingFlags.Static);
            GetCreatureDamageBonus = APIReciever.GetMethod("GetCreatureDamageBonus", BindingFlags.Public | BindingFlags.Static);
            UpdateCreatureDamageBonus = APIReciever.GetMethod("UpdateCreatureDamageBonus", BindingFlags.Public | BindingFlags.Static);
            GetAllDamageBonus = APIReciever.GetMethod("GetAllDamageBonus", BindingFlags.Public | BindingFlags.Static);
            SetAllDamageBonus = APIReciever.GetMethod("SetAllDamageBonus", BindingFlags.Public | BindingFlags.Static);
            ApplyUpdatesToCreature = APIReciever.GetMethod("ApplyUpdatesToCreature", BindingFlags.Public | BindingFlags.Static);
            SetCreatureSpawnManagedMethod = APIReciever.GetMethod("SetCreatureSpawnManaged", BindingFlags.Public | BindingFlags.Static);
            GetPossibleModifiersForType = APIReciever.GetMethod("GetPossibleModifiersForType", BindingFlags.Public | BindingFlags.Static);
            GetAllModifiersForCreature = APIReciever.GetMethod("GetAllModifiersForCreature", BindingFlags.Public | BindingFlags.Static);
            AddModifierToCreature = APIReciever.GetMethod("AddModifierToCreature", BindingFlags.Public | BindingFlags.Static);
            RemoveModifierFromCreatureMethod = APIReciever.GetMethod("RemoveModifierFromCreature", BindingFlags.Public | BindingFlags.Static);
            SetCreatureModifierConfigMethod = APIReciever.GetMethod("SetCreatureModifierConfig", BindingFlags.Public | BindingFlags.Static);
            ClearCreatureModifierConfigMethod = APIReciever.GetMethod("ClearCreatureModifierConfig", BindingFlags.Public | BindingFlags.Static);
            GetCreatureModifierConfigMethod = APIReciever.GetMethod("GetCreatureModifierConfig", BindingFlags.Public | BindingFlags.Static);
            AddNewModifierToSLS = APIReciever.GetMethod("AddNewModifierToSLS", BindingFlags.Public | BindingFlags.Static);

            SetEnemyHudChangesDisabledMethod = APIReciever.GetMethod("SetEnemyHudChangesDisabled", BindingFlags.Public | BindingFlags.Static);
            RegisterBiomeMethod = APIReciever.GetMethod("RegisterBiome", BindingFlags.Public | BindingFlags.Static);
            TryGetBiomeByNameMethod = APIReciever.GetMethod("TryGetBiomeByName", BindingFlags.Public | BindingFlags.Static);
            GetBiomeNameMethod = APIReciever.GetMethod("GetBiomeName", BindingFlags.Public | BindingFlags.Static);
            GetDisabledEnemyHudChangesMethod = APIReciever.GetMethod("GetDisabledEnemyHudChanges", BindingFlags.Public | BindingFlags.Static);
            GetCreatureHudInfoMethod = APIReciever.GetMethod("GetCreatureHudInfo", BindingFlags.Public | BindingFlags.Static);
            GetCreatureEvolveProgressMethod = APIReciever.GetMethod("GetCreatureEvolveProgress", BindingFlags.Public | BindingFlags.Static);

            RegisterLocationResetTargetMethod = APIReciever.GetMethod("RegisterLocationResetTarget", BindingFlags.Public | BindingFlags.Static);
            UnregisterLocationResetTargetMethod = APIReciever.GetMethod("UnregisterLocationResetTarget", BindingFlags.Public | BindingFlags.Static);
            GetRegisteredLocationResetTargetsMethod = APIReciever.GetMethod("GetRegisteredLocationResetTargets", BindingFlags.Public | BindingFlags.Static);
            GetLocationResetTargetInfoMethod = APIReciever.GetMethod("GetLocationResetTargetInfo", BindingFlags.Public | BindingFlags.Static);
            IsLocationResetReadyMethod = APIReciever.GetMethod("IsLocationResetReady", BindingFlags.Public | BindingFlags.Static);
            GetLocationResetStatusMethod = APIReciever.GetMethod("GetLocationResetStatus", BindingFlags.Public | BindingFlags.Static);
            IsKnownResetTargetNameMethod = APIReciever.GetMethod("IsKnownResetTargetName", BindingFlags.Public | BindingFlags.Static);
            GetLocationLastResetMethod = APIReciever.GetMethod("GetLocationLastReset", BindingFlags.Public | BindingFlags.Static);
            GetSecondsUntilLocationResetMethod = APIReciever.GetMethod("GetSecondsUntilLocationReset", BindingFlags.Public | BindingFlags.Static);
            GetLocationResetInfoMethod = APIReciever.GetMethod("GetLocationResetInfo", BindingFlags.Public | BindingFlags.Static);
            GetChunkResetInfoMethod = APIReciever.GetMethod("GetChunkResetInfo", BindingFlags.Public | BindingFlags.Static);
            ResetNamedLocationMethod = APIReciever.GetMethod("ResetNamedLocation", BindingFlags.Public | BindingFlags.Static);
            ResetLocationsInRadiusMethod = APIReciever.GetMethod("ResetLocationsInRadius", BindingFlags.Public | BindingFlags.Static);

            GetApiVersionMethod = APIReciever.GetMethod("GetApiVersion", BindingFlags.Public | BindingFlags.Static);
            GetCapabilityMethod = APIReciever.GetMethod("GetCapability", BindingFlags.Public | BindingFlags.Static);

            RegisterCreatureExclusionMethod = APIReciever.GetMethod("RegisterCreatureExclusion", BindingFlags.Public | BindingFlags.Static);
            UnregisterCreatureExclusionMethod = APIReciever.GetMethod("UnregisterCreatureExclusion", BindingFlags.Public | BindingFlags.Static);
            SetCreatureExcludedMethod = APIReciever.GetMethod("SetCreatureExcluded", BindingFlags.Public | BindingFlags.Static);
            IsExcludedMethod = APIReciever.GetMethod("IsExcluded", BindingFlags.Public | BindingFlags.Static);
            IsZdoExcludedMethod = APIReciever.GetMethod("IsZdoExcluded", BindingFlags.Public | BindingFlags.Static);
            GetCreatureExclusionMethod = APIReciever.GetMethod("GetCreatureExclusion", BindingFlags.Public | BindingFlags.Static);

            RegisterAreaProtectionMethod = APIReciever.GetMethod("RegisterAreaProtection", BindingFlags.Public | BindingFlags.Static);
            RegisterObjectProtectionMethod = APIReciever.GetMethod("RegisterObjectProtection", BindingFlags.Public | BindingFlags.Static);
            UnregisterProtectionMethod = APIReciever.GetMethod("UnregisterProtection", BindingFlags.Public | BindingFlags.Static);
            IsAreaProtectedMethod = APIReciever.GetMethod("IsAreaProtected", BindingFlags.Public | BindingFlags.Static);
            IsObjectProtectedMethod = APIReciever.GetMethod("IsObjectProtected", BindingFlags.Public | BindingFlags.Static);

            // The queries a mod may make every frame are bound once as delegates: MethodInfo.Invoke allocates per call.
            if (IsExcludedMethod != null) { IsExcludedCall = (Func<Character, int, bool>)Delegate.CreateDelegate(typeof(Func<Character, int, bool>), IsExcludedMethod); }
            if (IsZdoExcludedMethod != null) { IsZdoExcludedCall = (Func<ZDO, int, bool>)Delegate.CreateDelegate(typeof(Func<ZDO, int, bool>), IsZdoExcludedMethod); }
            if (GetCreatureExclusionMethod != null) { GetCreatureExclusionCall = (Func<Character, int>)Delegate.CreateDelegate(typeof(Func<Character, int>), GetCreatureExclusionMethod); }
            if (IsAreaProtectedMethod != null) { IsAreaProtectedCall = (Func<Vector3, int, bool>)Delegate.CreateDelegate(typeof(Func<Vector3, int, bool>), IsAreaProtectedMethod); }
            if (IsObjectProtectedMethod != null) { IsObjectProtectedCall = (Func<ZDO, bool>)Delegate.CreateDelegate(typeof(Func<ZDO, bool>), IsObjectProtectedMethod); }
        }

        private static readonly Func<Character, int, bool> IsExcludedCall;
        private static readonly Func<ZDO, int, bool> IsZdoExcludedCall;
        private static readonly Func<Character, int> GetCreatureExclusionCall;
        private static readonly Func<Vector3, int, bool> IsAreaProtectedCall;
        private static readonly Func<ZDO, bool> IsObjectProtectedCall;

        // Invoke that degrades instead of throwing.
        //
        // The creature methods above call Invoke straight off the field, so a consumer shipping a
        // NEWER copy of this file than the installed Star Level System gets a NullReferenceException
        // at their own call site rather than a usable answer. Everything added from the Location
        // Reset section onward routes through here and returns `fallback` instead.
        private static object Call(MethodInfo method, object fallback, params object[] args) {
            if (method == null) { return fallback; }
            return method.Invoke(null, args);
        }

        ////////////////////////////////////////
        /// VERSIONS AND GUARANTEES
        ////////////////////////////////////////

        /// <summary>The installed Star Level System's API version: 0 for builds from before it was versioned.</summary>
        public static int InstalledApiVersion => (int)Call(GetApiVersionMethod, 0);

        // Names for GetCapability.
        public const string CapCreatureExclusion = "CreatureExclusion";
        public const string CapAreaProtection = "AreaProtection";
        public const string CapObjectProtection = "ObjectProtection";
        public const string CapSpawnManaged = "SpawnManaged";
        public const string CapModifierConfig = "ModifierConfig";
        public const string CapEnemyHud = "EnemyHud";
        public const string CapCustomBiomes = "CustomBiomes";
        public const string CapLocationReset = "LocationReset";

        /// <summary>
        /// The installed version of one guarantee (see the Guarantees section of API/README.md), 0 when the installed Star
        /// Level System does not have it. A version only goes up when its guarantee grows, and a guarantee is never
        /// narrowed under the same name, so depend on GetCapability(CapCreatureExclusion) >= 1 rather than on a build.
        /// </summary>
        public static int GetCapability(string name) {
            return (int)Call(GetCapabilityMethod, 0, name);
        }

        /////////////////////
        /// LEVEL
        /////////////////////

        /// <summary>
        /// Sets the creatures level, this applies immediately.
        /// If you want the creature to be resized to its new level, you must call ApplyCreatureUpdates after this.
        /// Saved on the creature whichever peer calls it: a peer that does not own the creature forwards the call to the owner.
        /// </summary>
        /// <param name="creatureId">The creature's Character class</param>
        /// <param name="newLevel">The new level to set the creature to</param>
        /// returns>bool success</returns>
        public static bool SetCreatureLevel(Character creatureId, int newLevel) {
            return (bool)UpdateCreatureLevel.Invoke(null, new object[] { creatureId, newLevel });
        }

        /////////////////////
        /// COLORIZATION
        /////////////////////

        /// <summary>
        /// Set the creatures colorization, this applies immediately.
        /// </summary>
        /// <param name="creatureId">The creature's Character class</param>
        /// <param name="value">The enum value of which attribute to get: BaseHealth = 0, BaseDamage = 1, AttackSpeed = 2, Speed = 3, Size = 4</param>
        /// <param name="value">unity material value</param>
        /// <param name="hue">unity material hue</param>
        /// <param name="sat">unity material saturation</param>
        /// <param name="emission">enables emission on the material, if enabled, the emissive color will be value, hue, saturation</param>
        /// returns>bool success</returns>
        public static bool SetCreatureColorization(Character creatureId, float value, float hue, float sat, bool emission = false) {
            return (bool)UpdateCreatureColorization.Invoke(null, new object[] { creatureId, value, hue, sat, emission });
        }

        //////////////////////////////
        /// BASE CREATURE ATTRIBUTES
        //////////////////////////////

        /// <summary>
        /// This allows retrieving any of a creatures base attributes
        /// </summary>
        /// <param name="creatureId">The creature's Character class</param>
        /// <param name="attribute">The enum value of which attribute to get: BaseHealth = 0, BaseDamage = 1, AttackSpeed = 2, Speed = 3, Size = 4</param>
        /// returns>float value of the base attribute</returns>
        public static float GetCreatureBaseAttribute(Character creatureId, int attribute) {
            return (float)GetBaseAttributeValue.Invoke(null, new object[] { creatureId, attribute });
        }

        /// <summary>
        /// This allows setting any of a creatures base attributes, in place of what its configuration gives it
        /// this applies immediately
        /// </summary>
        /// <remarks>
        /// Persisted on the creature whichever peer calls it, so the value survives a reload, an ownership handoff and a
        /// Star Level System config reload, and every other peer sees it. A call from a peer that does not own the
        /// creature applies there at once and is forwarded to the owner, which saves it.
        /// The value is the creature's base: its modifiers (Big, Resist*, Flame, ...) add their share on top, now and after
        /// every rebuild. The getters include that share, so a getter's value scaled and set back counts it twice.
        /// </remarks>
        /// <param name="creatureId">The creature's Character class</param>
        /// <param name="attribute">The enum value of which attribute to get: BaseHealth = 0, BaseDamage = 1, AttackSpeed = 2, Speed = 3, Size = 4</param>
        /// <param name="value">The value this attribute will be set to (overrides existing)</param>
        /// returns>bool success</returns>
        public static bool SetCreatureBaseAttribute(Character creatureId, int attribute, float value) {
            return (bool)UpdateCreatureBaseAttributes.Invoke(null, new object[] { creatureId, attribute, value });
        }

        /// <summary>
        /// Gets all of the creatures base attributes as a dictionary with the key as the enum (BaseHealth = 0, BaseDamage = 1, AttackSpeed = 2, Speed = 3, Size = 4)
        /// and the value as the float value of that attribute
        /// </summary>
        /// <param name="creatureId">The creature's Character class</param>
        /// returns>Dictionary<int, float></returns>
        public static Dictionary<int, float> GetAllCreatureBaseAttributes(Character creatureId) {
            return (Dictionary<int, float>)GetAllBaseAttributeValues.Invoke(null, new object[] { creatureId });
        }

        /// <summary>
        /// Takes a dictionary of all of the creatures base attributes as a dictionary with the key as the enum (BaseHealth = 0, BaseDamage = 1, AttackSpeed = 2, Speed = 3, Size = 4)
        /// and sets their values for the creature
        /// this applies immediately
        /// </summary>
        /// <remarks>
        /// Persisted on the creature whichever peer calls it, so the value survives a reload, an ownership handoff and a
        /// Star Level System config reload, and every other peer sees it. A call from a peer that does not own the
        /// creature applies there at once and is forwarded to the owner, which saves it.
        /// The value is the creature's base: its modifiers (Big, Resist*, Flame, ...) add their share on top, now and after
        /// every rebuild. The getters include that share, so a getter's value scaled and set back counts it twice.
        /// </remarks>
        /// <param name="creatureId">The creature's Character class</param>
        /// <param name="attributes">Dictionary<int, float> of all creatures attributes</param>
        /// returns>bool success</returns>
        public static bool SetAllCreatureBaseAttributes(Character creatureId, Dictionary<int, float> attributes) {
            return (bool)SetAllBaseAttributeValues.Invoke(null, new object[] { creatureId, attributes });
        }

        ////////////////////////////////////
        /// PER LEVEL CREATURE ATTRIBUTES
        ////////////////////////////////////

        /// <summary>
        /// This allows retrieving any of a creatures per level attributes
        /// </summary>
        /// <param name="creatureId">The creature's Character class</param>
        /// <param name="attribute">The enum value of which attribute to get: HealthPerLevel = 0, DamagePerLevel = 1, SpeedPerLevel = 2, AttackSpeedPerLevel = 3, SizePerLevel = 4</param>
        /// returns>float value of the per level attribute</returns>
        public static float GetCreaturePerLevelAttribute(Character creatureId, int attribute) {
            return (float)GetPerLevelAttributeValue.Invoke(null, new object[] { creatureId, attribute });
        }

        /// <summary>
        /// This allows setting any of a creatures per level attributes (applied once for every level), in place of what its configuration gives it
        /// this applies immediately
        /// </summary>
        /// <remarks>
        /// Persisted on the creature whichever peer calls it, so the value survives a reload, an ownership handoff and a
        /// Star Level System config reload, and every other peer sees it. A call from a peer that does not own the
        /// creature applies there at once and is forwarded to the owner, which saves it.
        /// The value is the creature's base: its modifiers (Big, Resist*, Flame, ...) add their share on top, now and after
        /// every rebuild. The getters include that share, so a getter's value scaled and set back counts it twice.
        /// </remarks>
        /// <param name="creatureId">The creature's Character class</param>
        /// <param name="attribute">The enum value of which attribute to get: HealthPerLevel = 0, DamagePerLevel = 1, SpeedPerLevel = 2, AttackSpeedPerLevel = 3, SizePerLevel = 4</param>
        /// <param name="value">The value this attribute will be set to (overrides existing)</param>
        /// returns>bool success</returns>
        public static bool SetCreaturePerLevelAttribute(Character creatureId, int attribute, float value) {
            return (bool)UpdateCreaturePerLevelAttributes.Invoke(null, new object[] { creatureId, attribute, value });
        }

        /// <summary>
        /// Gets all of the creatures per level attributes as a dictionary with the key as the enum (HealthPerLevel = 0, DamagePerLevel = 1, SpeedPerLevel = 2, AttackSpeedPerLevel = 3, SizePerLevel = 4)
        /// and the value as the float value of that attribute
        /// </summary>
        /// <param name="creatureId">The creature's Character class</param>
        /// returns>Dictionary<int, float></returns>
        public static Dictionary<int, float> GetAllCreaturePerLevelAttributes(Character creatureId) {
            return (Dictionary<int, float>)GetAllPerLevelAttributeValues.Invoke(null, new object[] { creatureId });
        }

        /// <summary>
        /// Takes a dictionary of all of the creatures per level attributes as a dictionary with the key as the enum (HealthPerLevel = 0, DamagePerLevel = 1, SpeedPerLevel = 2, AttackSpeedPerLevel = 3, SizePerLevel = 4)
        /// and sets their values for the creature
        /// this applies immediately
        /// </summary>
        /// <remarks>
        /// Persisted on the creature whichever peer calls it, so the value survives a reload, an ownership handoff and a
        /// Star Level System config reload, and every other peer sees it. A call from a peer that does not own the
        /// creature applies there at once and is forwarded to the owner, which saves it.
        /// The value is the creature's base: its modifiers (Big, Resist*, Flame, ...) add their share on top, now and after
        /// every rebuild. The getters include that share, so a getter's value scaled and set back counts it twice.
        /// </remarks>
        /// <param name="creatureId">The creature's Character class</param>
        /// <param name="attributes">Dictionary<int, float> of all creatures attributes</param>
        /// returns>bool success</returns>
        public static bool SetAllCreaturePerLevelAttributes(Character creatureId, Dictionary<int, float> attributes) {
            return (bool)SetAllPerLevelAttributeValues.Invoke(null, new object[] { creatureId, attributes });
        }

        ////////////////////////////////////////
        /// CREATURE DAMAGE RECEIVED MODIFIERS
        ////////////////////////////////////////

        /// <summary>
        /// This allows retrieving any of a creatures damage received modifiers
        /// 1.0 = 100% damage taken, 0.5 = 50% damage taken, 2.0 = 200% damage taken
        /// </summary>
        /// <param name="creatureId">The creature's Character class</param>
        /// <param name="damageType">The enum value of which attribute to get: Blunt = 0, Slash = 1, Pierce = 2, Fire = 3, Frost = 4, Lightning = 5, Poison = 6, Spirit = 7, Chop = 8, Pickaxe = 9</param>
        /// returns>float value damage recieved modifier</returns>
        public static float GetCreatureDamageReceivedModifier(Character creatureId, int damageType) {
            return (float)GetCreatureDamageRecievedModifier.Invoke(null, new object[] { creatureId, damageType });
        }

        /// <summary>
        /// This allows setting any of a creatures damage received modifiers
        /// 1.0 = 100% damage taken, 0.5 = 50% damage taken, 2.0 = 200% damage taken
        /// this applies immediately
        /// </summary>
        /// <remarks>
        /// Persisted on the creature whichever peer calls it, so the value survives a reload, an ownership handoff and a
        /// Star Level System config reload, and every other peer sees it. A call from a peer that does not own the
        /// creature applies there at once and is forwarded to the owner, which saves it.
        /// The value is the creature's base: its modifiers (Big, Resist*, Flame, ...) add their share on top, now and after
        /// every rebuild. The getters include that share, so a getter's value scaled and set back counts it twice.
        /// </remarks>
        /// <param name="creatureId">The creature's Character class</param>
        /// <param name="damageType">The enum value of which attribute to get: Blunt = 0, Slash = 1, Pierce = 2, Fire = 3, Frost = 4, Lightning = 5, Poison = 6, Spirit = 7, Chop = 8, Pickaxe = 9</param>
        /// <param name="value">The value this attribute will be set to (overrides existing)</param>
        /// returns>bool success</returns>
        public static bool SetCreatureDamageReceivedModifier(Character creatureId, int damageType, float value) {
            return (bool)UpdateCreatureDamageRecievedModifier.Invoke(null, new object[] { creatureId, damageType, value });
        }

        /// <summary>
        /// Gets all of the creature damage recieved modifiers as a dictionary with the key as the enum (Blunt = 0, Slash = 1, Pierce = 2, Fire = 3, Frost = 4, Lightning = 5, Poison = 6, Spirit = 7, Chop = 8, Pickaxe = 9)
        /// 1.0 = 100% damage taken, 0.5 = 50% damage taken, 2.0 = 200% damage taken
        /// </summary>
        /// <param name="creatureId">The creature's Character class</param>
        /// returns>Dictionary<int, float></returns>
        public static Dictionary<int, float> GetAllCreatureDamageReceivedModifiers(Character creatureId) {
            return (Dictionary<int, float>)GetAllDamageRecievedModifiers.Invoke(null, new object[] { creatureId });
        }

        /// <summary>
        /// Sets all of the creature damage recieved modifiers as a dictionary with the key as the enum (Blunt = 0, Slash = 1, Pierce = 2, Fire = 3, Frost = 4, Lightning = 5, Poison = 6, Spirit = 7, Chop = 8, Pickaxe = 9)
        /// 1.0 = 100% damage taken, 0.5 = 50% damage taken, 2.0 = 200% damage taken
        /// </summary>
        /// <remarks>
        /// Persisted on the creature whichever peer calls it, so the value survives a reload, an ownership handoff and a
        /// Star Level System config reload, and every other peer sees it. A call from a peer that does not own the
        /// creature applies there at once and is forwarded to the owner, which saves it.
        /// The value is the creature's base: its modifiers (Big, Resist*, Flame, ...) add their share on top, now and after
        /// every rebuild. The getters include that share, so a getter's value scaled and set back counts it twice.
        /// </remarks>
        /// <param name="creatureId">The creature's Character class</param>
        /// <param name="attributes">Dictionary<int, float> of creatures damage recived modifiers</param>
        public static bool SetAllCreatureDamageReceivedModifiers(Character creatureId, Dictionary<int, float> attributes) {
            return (bool)SetAllDamageRecievedModifiers.Invoke(null, new object[] { creatureId, attributes });
        }

        ////////////////////////////////////////
        /// CREATURE DAMAGE BONUSES
        ////////////////////////////////////////

        /// <summary>
        /// Allows retreiving damage bonuses values for a creature
        /// </summary>
        /// <param name="creatureId">The creature's Character class</param>
        /// <param name="damageType">The enum value of which attribute to get: Blunt = 0, Slash = 1, Pierce = 2, Fire = 3, Frost = 4, Lightning = 5, Poison = 6, Spirit = 7, Chop = 8, Pickaxe = 9</param>
        /// returns>float value of the base attribute</returns>
        public static float GetCreatureFlatDamageBonus(Character creatureId, int damageType) {
            return (float)GetCreatureDamageBonus.Invoke(null, new object[] { creatureId, damageType });
        }

        /// <summary>
        /// Allows setting flat damage bonus values for a creature (a flat addition to its damage)
        /// this applies immediately
        /// </summary>
        /// <remarks>
        /// Persisted on the creature whichever peer calls it, so the value survives a reload, an ownership handoff and a
        /// Star Level System config reload, and every other peer sees it. A call from a peer that does not own the
        /// creature applies there at once and is forwarded to the owner, which saves it.
        /// The value is the creature's base: its modifiers (Big, Resist*, Flame, ...) add their share on top, now and after
        /// every rebuild. The getters include that share, so a getter's value scaled and set back counts it twice.
        /// </remarks>
        /// <param name="creatureId">The creature's Character class</param>
        /// <param name="damageType">The enum value of which attribute to get: Blunt = 0, Slash = 1, Pierce = 2, Fire = 3, Frost = 4, Lightning = 5, Poison = 6, Spirit = 7, Chop = 8, Pickaxe = 9</param>
        /// <param name="value">The value this attribute will be set to (overrides existing)</param>
        /// returns>bool success</returns>
        public static bool SetCreatureFlatDamageBonus(Character creatureId, int damageType, float value) {
            return (bool)UpdateCreatureDamageBonus.Invoke(null, new object[] { creatureId, damageType, value });
        }

        /// <summary>
        /// Gets all of the creatures flat damage bonuses as a dictionary with the key as the enum (Blunt = 0, Slash = 1, Pierce = 2, Fire = 3, Frost = 4, Lightning = 5, Poison = 6, Spirit = 7, Chop = 8, Pickaxe = 9)
        /// </summary>
        /// <param name="creatureId">The creature's Character class</param>
        /// returns>Dictionary<int, float></returns>
        public static Dictionary<int, float> GetAllCreatureFlatDamageBonuses(Character creatureId) {
            return (Dictionary<int, float>)GetAllDamageBonus.Invoke(null, new object[] { creatureId });
        }

        /// <summary>
        /// Sets all of the creatures flat damage bonuses as a dictionary with the key as the enum (Blunt = 0, Slash = 1, Pierce = 2, Fire = 3, Frost = 4, Lightning = 5, Poison = 6, Spirit = 7, Chop = 8, Pickaxe = 9)
        /// this applies immediately
        /// </summary>
        /// <remarks>
        /// Persisted on the creature whichever peer calls it, so the value survives a reload, an ownership handoff and a
        /// Star Level System config reload, and every other peer sees it. A call from a peer that does not own the
        /// creature applies there at once and is forwarded to the owner, which saves it.
        /// The value is the creature's base: its modifiers (Big, Resist*, Flame, ...) add their share on top, now and after
        /// every rebuild. The getters include that share, so a getter's value scaled and set back counts it twice.
        /// </remarks>
        /// <param name="creatureId">The creature's Character class</param>
        /// <param name="attributes">Dictionary<int, float> of all creatures flat damage bonuses</param>
        /// returns>bool success</returns>
        public static bool SetAllCreatureFlatDamageBonuses(Character creatureId, Dictionary<int, float> attributes) {
            return (bool)SetAllDamageBonus.Invoke(null, new object[] { creatureId, attributes });
        }


        ////////////////////////////////////////
        /// APPLY ALL STAT CHANGES
        ////////////////////////////////////////

        /// <summary>
        /// Applies DamageBonuses, PerLevel, BaseAttributes, speed, size, health, damage, etc to the creature
        /// A peer that does not own the creature applies what it can see at once and forwards the call to the owner,
        /// which saves the results (size, health, damage) on the creature.
        /// </summary>
        /// <param name="creatureId">The creature's Character class</param>
        /// returns>bool success</returns>
        public static bool ApplyCreatureUpdates(Character creatureId) {
            return (bool)ApplyUpdatesToCreature.Invoke(null, new object[] { creatureId });
        }

        ////////////////////////////////////////
        /// SPAWN MANAGEMENT
        ////////////////////////////////////////

        /// <summary>
        /// Marks a creature your mod spawned and owns the existence and level of (a quest or bounty target, say).
        /// Star Level System keeps giving it stats, modifiers and colour, but never deletes or multiplies it for
        /// spawn-rate or disabled-spawn rules, and never rerolls or clamps its level.
        /// Saved on the creature whichever peer calls it: a peer that does not own the creature forwards the call to the
        /// owner. Call it in the frame you spawn the creature (Star Level System's own setup waits
        /// InitialDelayBeforeSetup), and again when it loads if it may have been spawned before your mod made this call.
        /// </summary>
        /// <param name="creatureId">The creature's Character class</param>
        /// <param name="managed">True to mark the creature, false to hand it back to Star Level System's spawn rules</param>
        /// returns>bool success; false when the creature is not networked or Star Level System is too old (see SupportsSpawnManaged)</returns>
        public static bool SetCreatureSpawnManaged(Character creatureId, bool managed = true) {
            return (bool)Call(SetCreatureSpawnManagedMethod, false, creatureId, managed);
        }

        ////////////////////////////////////////
        /// CREATURE EXCLUSION
        ////////////////////////////////////////

        // The parts of Star Level System a creature can be left out of. Combine them with |. See API/README.md, Guarantees.

        /// <summary>Its level: no roll, reroll, clamp, Evolve or level from a spawner; it keeps what vanilla or your mod gives it.</summary>
        public const int ExcludeLevel = 1;
        /// <summary>Its health, damage, damage taken, speed, attack speed and size. Brings ExcludeModifiers with it.</summary>
        public const int ExcludeStats = 2;
        /// <summary>Its modifiers and everything they do: effects, summons, splits, on-hit and on-death behaviour.</summary>
        public const int ExcludeModifiers = 4;
        /// <summary>Its colour and the modifier prefixes and suffixes in its name.</summary>
        public const int ExcludeAppearance = 8;
        /// <summary>Its enemy hud: vanilla's stars, no Star Level System stars, icons, evolve bar or health numbers.</summary>
        public const int ExcludeHud = 16;
        /// <summary>Its loot: vanilla's drop table and drops.</summary>
        public const int ExcludeLoot = 32;
        /// <summary>Its existence: never deleted, copied or turned into a Nemesis, and its death does not count toward area levels.</summary>
        public const int ExcludeSpawnRules = 64;
        public const int ExcludeAll = ExcludeLevel | ExcludeStats | ExcludeModifiers | ExcludeAppearance | ExcludeHud | ExcludeLoot | ExcludeSpawnRules;

        // What SetCreatureExcluded returns.
        public const int ExcludeResultRefused = 0;
        public const int ExcludeResultApplied = 1;
        /// <summary>Star Level System had already set the creature up: it makes no further changes but keeps what it did.</summary>
        public const int ExcludeResultLate = 2;

        /// <summary>
        /// Decides, for every creature, which parts of Star Level System leave it to your mod. Asked once per creature per
        /// machine, from Star Level System's Character.Awake postfix, before it changes anything, so return quickly. Return
        /// 0 for creatures you do not own. Every registered predicate is asked and their answers combined. A non-zero
        /// answer is saved on the creature by its owner, so later loads and other machines agree without asking again.
        /// Register from your plugin's Awake, on every machine. The same sourceId replaces an earlier predicate.
        /// A predicate that throws leaves the creature out of everything. Check SupportsCreatureExclusion first.
        /// </summary>
        /// <param name="sourceId">Your plugin GUID</param>
        /// <param name="features">Exclude* values combined with |, for the creature</param>
        /// returns>bool: false for an empty sourceId or predicate, or a Star Level System too old to have this</returns>
        public static bool RegisterCreatureExclusion(string sourceId, Func<Character, int> features) {
            return (bool)Call(RegisterCreatureExclusionMethod, false, sourceId, features);
        }

        /// <summary>Removes your predicate. Decisions already saved on creatures stay.</summary>
        public static bool UnregisterCreatureExclusion(string sourceId) {
            return (bool)Call(UnregisterCreatureExclusionMethod, false, sourceId);
        }

        /// <summary>
        /// Decides for one creature which parts of Star Level System leave it to your mod, in place of what any predicate
        /// answered; 0 hands it back. Saved on the creature whichever machine calls it: a machine that does not own the
        /// creature forwards the call to the owner, and sees the change once the owner's save reaches it. Call it in the
        /// frame you spawn the creature, before Star Level System sets it up.
        /// </summary>
        /// <param name="creatureId">The creature's Character class</param>
        /// <param name="features">Exclude* values combined with |</param>
        /// returns>ExcludeResultApplied; ExcludeResultLate when Star Level System had already set the creature up (it stops,
        /// but does not undo); ExcludeResultRefused for a player, a creature that is not networked, or a Star Level System
        /// too old to have this</returns>
        public static int SetCreatureExcluded(Character creatureId, int features) {
            return (int)Call(SetCreatureExcludedMethod, ExcludeResultRefused, creatureId, features);
        }

        /// <summary>
        /// True when Star Level System leaves every one of `features` alone for this creature. A read with no side
        /// effects that allocates nothing, safe on any machine and before Star Level System has set the creature up, and
        /// cheap enough to call every frame. A level mod that steps aside for Star Level System can ask
        /// IsExcluded(creature, ExcludeLevel) and keep its own levels for the creatures that returns true for.
        /// </summary>
        public static bool IsExcluded(Character creatureId, int features = ExcludeAll) {
            return IsExcludedCall != null && IsExcludedCall(creatureId, features);
        }

        /// <summary>IsExcluded for a creature that is not loaded, from its saved decision.</summary>
        public static bool IsExcluded(ZDO zdo, int features = ExcludeAll) {
            return IsZdoExcludedCall != null && IsZdoExcludedCall(zdo, features);
        }

        /// <summary>The Exclude* values that apply to this creature, combined.</summary>
        public static int GetCreatureExclusion(Character creatureId) {
            return GetCreatureExclusionCall != null ? GetCreatureExclusionCall(creatureId) : 0;
        }

        ////////////////////////////////////////
        /// AREA AND OBJECT PROTECTION
        ////////////////////////////////////////

        // What an area protection keeps Star Level System from doing at a point. Your callback is asked about one at a time.

        /// <summary>Spawning creatures there: Nemesis bosses, raids, spawn-rate copies, summons and splits.</summary>
        public const int ProtectSpawns = 1;
        /// <summary>Picking a player standing there for a raid.</summary>
        public const int ProtectRaidTargets = 2;
        /// <summary>A location reset removing, refreshing or placing anything there, or reverting terrain there.</summary>
        public const int ProtectReset = 4;
        public const int ProtectAll = ProtectSpawns | ProtectRaidTargets | ProtectReset;

        /// <summary>
        /// Keeps Star Level System out of places your mod owns, such as an interior raised above outdoor ground. Asked
        /// with a full 3D point and one Protect* value; return true to keep Star Level System from doing that there. The
        /// ground under a protected interior stays outdoors. Asked often (once per object a location reset sweeps), so
        /// keep it quick and allocation-free. Register on every machine: the server asks about resets, raid targets and
        /// remote Nemesis placement, the owning client about raid waves, Nemesis bosses, copies and summons. The same
        /// sourceId replaces an earlier callback. A callback that throws counts as protecting.
        /// </summary>
        public static bool RegisterAreaProtection(string sourceId, Func<Vector3, int, bool> isProtected) {
            return (bool)Call(RegisterAreaProtectionMethod, false, sourceId, isProtected);
        }

        /// <summary>
        /// Keeps Star Level System's hands off saved objects your mod owns, loaded or not: a location reset never removes,
        /// refreshes or rewrites an object this returns true for, and it no longer holds a reset back. Given the ZDO
        /// alone. Register on the server at least. The same sourceId replaces an earlier callback.
        /// </summary>
        public static bool RegisterObjectProtection(string sourceId, Func<ZDO, bool> isProtected) {
            return (bool)Call(RegisterObjectProtectionMethod, false, sourceId, isProtected);
        }

        /// <summary>Removes your area and object protections.</summary>
        public static bool UnregisterProtection(string sourceId) {
            return (bool)Call(UnregisterProtectionMethod, false, sourceId);
        }

        /// <summary>Whether any registered area protection covers the point for any of the Protect* values given.</summary>
        public static bool IsAreaProtected(Vector3 point, int purpose = ProtectAll) {
            return IsAreaProtectedCall != null && IsAreaProtectedCall(point, purpose);
        }

        /// <summary>Whether any registered object protection covers the object.</summary>
        public static bool IsObjectProtected(ZDO zdo) {
            return IsObjectProtectedCall != null && IsObjectProtectedCall(zdo);
        }

        ////////////////////////////////////////
        /// Creature Modifier Management
        ////////////////////////////////////////

        /// <summary>
        /// Gets all of the loaded modifiers that are available for a particular type
        /// types = 0 = Major, 1 = Minro, 2 = Boss
        /// </summary>
        /// <param name="modType">The type of modifier to get (types = 0 = Major, 1 = Minro, 2 = Boss)</param>
        /// returns>List<string> of modifier names</returns>
        public static List<string> GetPossibleModifiers(int modType = 0) {
            return (List<string>)GetPossibleModifiersForType.Invoke(null, new object[] { modType });
        }

        /// <summary>
        /// Gets all of the modifiers currently applied to a creature
        /// Dictionary key = modifier name, value = modifier type
        /// </summary>
        /// <param name="creatureId">The creature's Character class</param>
        /// returns>Dictionary<string, int> of modifier names and type int</returns>
        public static Dictionary<string, int> GetCreaturesModifiers(Character creatureId) {
            return (Dictionary<string, int>)GetAllModifiersForCreature.Invoke(null, new object[] { creatureId });
        }

        /// <summary>
        /// Adds a modifier to a creature, by default this applies immediately
        /// Requires a valid modifer name, which can be retrieved with GetPossibleModifiers
        /// Modifiers are sorted into 3 types, Major (0), Minor (1), and Boss (2)
        /// <param name="creatureId">The creature's Character class</param>
        /// <param name="modifierName">The modifiers name</param>
        /// <param name="modifierType">The modifiers type Major (0), Minor (1), and Boss (2)</param>
        /// <param name="update">If true applies updates to the creature to rebuild the creatures name and other stats</param>
        /// returns>bool success, as this peer saw it. Saved on the creature whichever peer calls it: a peer that does not
        /// own the creature forwards the call to the owner.</returns>
        public static bool AddModifierToTargetCreature(Character creatureId, string modifierName, int modifierType, bool update = true) {
            return (bool)AddModifierToCreature.Invoke(null, new object[] { creatureId, modifierName, modifierType, update });
        }

        /// <summary>
        /// Takes a modifier off a creature. It stops on every machine with the creature loaded, and its share of the
        /// creature's stats goes. Values given to the creature for that modifier (SetCreatureModifierConfig) are kept.
        /// Check SupportsModifierConfig first.
        /// </summary>
        /// <param name="creatureId">The creature's Character class</param>
        /// <param name="modifierName">The modifiers name</param>
        /// returns>bool: true when removed, or sent to the creature's owner from a machine that does not own it; false
        /// when the creature does not carry it or Star Level System is too old</returns>
        public static bool RemoveModifierFromTargetCreature(Character creatureId, string modifierName) {
            return (bool)Call(RemoveModifierFromCreatureMethod, false, creatureId, modifierName);
        }

        ////////////////////////////////////////
        /// Per-creature Modifier Values
        ////////////////////////////////////////

        /// <summary>
        /// Gives one creature its own values for a modifier, in place of the ones in Modifiers.yaml. Keys are "BasePower",
        /// "PerlevelPower", or any key of that modifier's Config (for example "RegenDelay" for Shielded); keys you leave
        /// out keep the configured value. Merged into what the creature already has. Kept on the creature whether or not
        /// it carries the modifier now, so it can be set before the creature rolls and survives the modifier being
        /// removed and given again. Check SupportsModifierConfig first.
        /// </summary>
        /// <param name="creatureId">The creature's Character class</param>
        /// <param name="modifierName">The modifiers name</param>
        /// <param name="values">Value name to value</param>
        /// returns>bool: true when stored, or sent to the creature's owner; false for an unknown modifier, a value that is
        /// not a finite number, or a Star Level System too old to have this</returns>
        public static bool SetCreatureModifierConfig(Character creatureId, string modifierName, Dictionary<string, float> values) {
            return (bool)Call(SetCreatureModifierConfigMethod, false, creatureId, modifierName, values);
        }

        /// <summary>
        /// Drops values given with SetCreatureModifierConfig, so the modifier goes back to its configured ones.
        /// </summary>
        /// <param name="creatureId">The creature's Character class</param>
        /// <param name="modifierName">The modifiers name</param>
        /// <param name="key">One value to drop ("BasePower", "PerlevelPower" or a Config key), or null for all of them</param>
        /// returns>bool: true when dropped, or sent to the creature's owner; false when there was nothing to drop</returns>
        public static bool ClearCreatureModifierConfig(Character creatureId, string modifierName, string key = null) {
            return (bool)Call(ClearCreatureModifierConfigMethod, false, creatureId, modifierName, key);
        }

        /// <summary>
        /// The values a modifier runs with on this creature: "BasePower", "PerlevelPower" and each Config key, with the
        /// creature's own values in place of the configured ones.
        /// </summary>
        /// <param name="creatureId">The creature's Character class</param>
        /// <param name="modifierName">The modifiers name</param>
        /// <param name="modifierType">Which configured entry to start from: Major (0), Minor (1), Boss (2), or -1 for the
        /// type the creature carries the modifier as (Major when it does not carry it)</param>
        /// returns>Dictionary of value name to value, or null when Star Level System is too old</returns>
        public static Dictionary<string, float> GetCreatureModifierConfig(Character creatureId, string modifierName, int modifierType = -1) {
            return (Dictionary<string, float>)Call(GetCreatureModifierConfigMethod, null, creatureId, modifierName, modifierType);
        }

        ////////////////////////////////////////
        /// Enemy Hud
        ////////////////////////////////////////

        // The changes Star Level System makes to the enemy hud, for SetEnemyHudChangesDisabled. Combine them with |.

        /// <summary>Scaling the normal health bar, and sizing, stacking and reparenting the boss bars with their name and
        /// background images. With this off Star Level System adds its own objects but changes none of the hud's, and its
        /// stars sit centred on the hud's own level_2 row, following it wherever it goes.</summary>
        public const int EnemyHudBarLayout = 1;
        /// <summary>The star per level, the numbered star above five stars with its modifier icons, and hiding the hud's own
        /// level_2 and level_3. With this off those two work as in vanilla.</summary>
        public const int EnemyHudStars = 2;
        /// <summary>The bar under an Evolving creature's health bar.</summary>
        public const int EnemyHudEvolveBar = 4;
        /// <summary>The health numbers on the health bar.</summary>
        public const int EnemyHudHealthNumbers = 8;
        public const int EnemyHudAll = EnemyHudBarLayout | EnemyHudStars | EnemyHudEvolveBar | EnemyHudHealthNumbers;

        /// <summary>
        /// Turns off changes Star Level System makes to the enemy hud, for a UI mod that lays out or draws the hud itself.
        /// `changes` replaces what an earlier call with the same sourceId turned off, so 0 turns them back on; a change
        /// stays off while any mod has it off. Project Auga gets EnemyHudBarLayout without asking, until it calls this.
        /// Call it from your plugin's Awake: everything except EnemyHudHealthNumbers applies when the enemy hud is next
        /// built, which every world load does. Check SupportsEnemyHud first.
        /// </summary>
        /// <param name="sourceId">Your plugin GUID</param>
        /// <param name="changes">EnemyHud* values combined with |</param>
        /// returns>bool: false for an empty sourceId, or a Star Level System too old to have this</returns>
        public static bool SetEnemyHudChangesDisabled(string sourceId, int changes) {
            return (bool)Call(SetEnemyHudChangesDisabledMethod, false, sourceId, changes);
        }

        /// <summary>
        /// The enemy hud changes turned off now, by every mod together (EnemyHud* values combined), Auga's default included.
        /// </summary>
        /// returns>int, 0 when nothing is turned off or Star Level System is too old to have this</returns>
        public static int GetDisabledEnemyHudChanges() {
            return (int)Call(GetDisabledEnemyHudChangesMethod, 0);
        }

        /// <summary>
        /// What Star Level System's star row shows for a creature, for a UI mod that draws it itself. Only reads, and is safe
        /// to call before Star Level System has set the creature up. Check SupportsEnemyHud first.
        /// Keys:
        ///   "ready" (bool): Star Level System has set the creature up. Until then its modifiers may be missing.
        ///   "level" (int): the creature's level, 1 for no stars.
        ///   "stars" (int): level - 1, the number the star row counts.
        ///   "highLevel" (bool): above five stars. Star Level System then shows one star numbered "stars", and the
        ///     modifier icons after it, instead of a star per level.
        ///   "name" (string): the localized name it puts on the hud, with its modifiers' prefixes and suffixes.
        ///   "modifiers" (List&lt;string&gt;), "modifierTypes" (List&lt;int&gt;, Major 0, Minor 1, Boss 2) and
        ///     "modifierIcons" (List&lt;Sprite&gt;): the creature's modifiers in the order the stars show them, an icon
        ///     null when the modifier has none or icons are turned off.
        ///   "starIcons" (List&lt;Sprite&gt;): one per star when not highLevel, null for a plain star.
        ///   "highLevelIcons" (List&lt;Sprite&gt;): the icons after the numbered star when highLevel, at most five.
        ///   "evolveProgress" (float): the evolve bar's fill, 0 to 1, or -1 when it shows no bar.
        ///   "healthNumbers" (bool): the server wants health numbers on enemy health bars. Star Level System draws them
        ///     unless EnemyHudHealthNumbers is turned off.
        /// Builds new lists on every call, so ask when a hud is shown and when the creature's level changes or "ready" was
        /// false, not every frame.
        /// </summary>
        /// <param name="creatureId">The creature's Character class</param>
        /// returns>Dictionary of the keys above, or null for a player, a creature that is not networked, or a Star Level System
        /// too old to have this</returns>
        public static Dictionary<string, object> GetCreatureHudInfo(Character creatureId) {
            return (Dictionary<string, object>)Call(GetCreatureHudInfoMethod, null, creatureId);
        }

        /// <summary>
        /// The fill of the creature's evolve bar, 0 to 1 (1 once it can't evolve any further), or -1 when Star Level System
        /// shows no evolve bar for it. Reads the creature's biome settings, so redraw when its level or kills change, or every
        /// couple of seconds, rather than every frame.
        /// </summary>
        /// <param name="creatureId">The creature's Character class</param>
        /// returns>float fill, or -1</returns>
        public static float GetCreatureEvolveProgress(Character creatureId) {
            return (float)Call(GetCreatureEvolveProgressMethod, -1f, creatureId);
        }

        ////////////////////////////////////////
        /// Modifier Creation | In-development
        ////////////////////////////////////////


        /// <summary>
        /// Add a new modifier to Star Level System
        /// This modifier can then be applied to creatures using the API, or it can be randomly applied based on the configuration parameters
        /// Every modifier of a particular type with a weight that is above 0 has a chance to be applied when a creature selects that type of modifier
        /// <param name="modifierID">[Required] An integer ID for the modifier, must be unique, used to save and load this modifier</param>
        /// <param name="modifier_name">[Required] The name of the modifier, must be unique, used to reference the config for this modifier</param>
        /// <param name="setupMethod">The name of the class containing a Setup method (if needed) Should specify the assembly name. eg: Midnight.TestPluginClass, TestPlugin </param>
        /// <param name="selectionWeight">The weight of this modifier when randomly selecting modifiers, higher weights increase the chance of being selected</param>
        /// <param name="basepower">The base power of this modifier, this is applied once</param>
        /// <param name="perlevelpower">The per level power of this modifier, this is applied once for each level of the creature.</param>
        /// <param name="biomeConfig">A dictionary of biomes with string values, optional configuration specific to each biome for this modifier.</param>
        /// <param name="namingStyle">The naming style of this modifier, 0 = prefix only, 1 = suffix only, 2 = prefix and suffix</param>
        /// <param name="name_suffixes">A list of suffixes to use for this modifier, can be localized</param>
        /// <param name="name_prefixes">A list of prefixes to use for this modifier, can be localized</param>
        /// <param name="visualStyle">At what point visual effects are attached to the creature</param>
        /// <param name="starIcon">The icon to use for this modifier in the star display</param>
        /// <param name="visualEffect">The visual effect to attach to the creature </param>
        /// <param name="allowed_creatures">A list of creature names that this modifier can be applied to, if null or empty, all creatures are allowed</param>
        /// <param name="unallowed_creatures">A list of creature names that this modifier will not be applied to, if null or empty, no creatures are excluded</param>
        /// returns>bool success</returns>
        public static bool AddNewModifier(
            int modifierID,
            string modifier_name,
            Delegate setupMethod = null,
            float selectionWeight = 10f,
            float basepower = 0f,
            float perlevelpower = 0f,
            Dictionary<Heightmap.Biome, List<string>> biomeConfig = null,
            int namingStyle = 2,
            string name_suffixes = null,
            string name_prefixes = null,
            int visualStyle = 0,
            Sprite starIcon = null,
            GameObject visualEffect = null,
            List<string> allowed_creatures = null,
            List<string> unallowed_creatures = null,
            List<Heightmap.Biome> allowed_biomes = null) {
            return (bool)AddNewModifierToSLS.Invoke(null, new object[] { modifierID, modifier_name, setupMethod, selectionWeight, basepower, perlevelpower, biomeConfig, namingStyle,
                name_suffixes, name_prefixes, visualStyle, starIcon, visualEffect, allowed_creatures, unallowed_creatures, allowed_biomes });
        }

        ////////////////////////////////////////
        /// CUSTOM BIOMES
        ////////////////////////////////////////

        /// <summary>
        /// Tells Star Level System about a biome your mod adds, for mods that do not make it visible through
        /// Enum.GetValues(typeof(Heightmap.Biome)) the way Expand World Data does. Admins can then name it in config files.
        /// Check SupportsCustomBiomes first.
        /// </summary>
        /// <param name="name">The name config files use for the biome</param>
        /// <param name="biome">A single bit no vanilla biome uses</param>
        /// <param name="settingsFrom">The biome whose settings it uses when it has no entry of its own. An admin's
        /// BiomeFallbacks entry beats this. None leaves it on the All entry alone.</param>
        /// returns>bool: false when the name is empty or vanilla's, or the value is not a single unused bit</returns>
        public static bool RegisterBiome(string name, Heightmap.Biome biome, Heightmap.Biome settingsFrom = Heightmap.Biome.None) {
            return (bool)Call(RegisterBiomeMethod, false, name, biome, settingsFrom);
        }

        /// <summary>
        /// The biome with this name, vanilla or custom, as it is in this world right now. Expand World Data assigns values
        /// by the order of its file, so look this up rather than keeping a number.
        /// </summary>
        public static bool TryGetBiomeByName(string name, out Heightmap.Biome biome) {
            biome = Heightmap.Biome.None;
            if (TryGetBiomeByNameMethod == null) { return false; }
            object[] arguments = { name, biome };
            bool found = (bool)TryGetBiomeByNameMethod.Invoke(null, arguments);
            biome = (Heightmap.Biome)arguments[1];
            return found;
        }

        /// <summary>
        /// The biome's name as players read it, which for a custom biome is the name its mod gave it.
        /// </summary>
        public static string GetBiomeName(Heightmap.Biome biome) {
            return (string)Call(GetBiomeNameMethod, null, biome);
        }

        ////////////////////////////////////////
        /// LOCATION RESET
        ////////////////////////////////////////
        ///
        /// Star Level System can restore looted locations, dungeons, ore, pickables and vegetation on
        /// a schedule. This section lets your mod register its own targets for that sweep, ask for a
        /// reset directly, and find out when something was last reset.
        ///
        /// ALL OF IT WORKS FROM A CLIENT. The work happens on the server - it owns the world objects -
        /// but calling from a client relays the request and brings the answer back, so an item that
        /// resets a dungeon can run its logic on whoever used it.
        ///
        /// That is why every method here takes a callback and returns bool rather than returning the
        /// answer directly: on a client the answer arrives over the network a moment later.
        ///
        /// THE CALLBACK ALWAYS FIRES, EXACTLY ONCE - on success, on a deferral, on a refusal, on a
        /// timeout, and when there is no server to ask. Refusals arrive as a result carrying
        /// "outcome" = "refused", a human-readable "reason" and a machine-readable "refusalCode", so
        /// your follow-up logic lives in the callback and nowhere else. The bool return only tells
        /// you whether the work started; when it is false the reason has already been delivered.
        ///
        /// On the server, and for anything refused before it leaves this machine, the callback runs
        /// before the call returns.
        ///
        /// Guard on SupportsLocationReset, not just IsAvailable.

        /// <summary>
        /// Register a location or vegetation prefab as a recurring reset target. It joins Star Level
        /// System's normal background sweep exactly as a configured target would, timed off the
        /// location's own world data, and survives config reloads and world reloads.
        ///
        /// Safe to call at any point, including before a world is loaded, if you are the server. From
        /// a client this relays, so it needs a live server connection - register on connect rather
        /// than in your Awake if your mod is client-side.
        ///
        /// The server owner's LocationResetSettings.yaml always wins: if they add an entry for this
        /// prefab name, their settings replace yours entirely. Protection rules (what player-built
        /// content blocks a reset) are theirs alone and cannot be set from here.
        /// </summary>
        /// <param name="prefabName">Location or vegetation prefab name, e.g. "Crypt2"</param>
        /// <param name="sourceId">Your plugin GUID. Used in logs and to scope unregistration</param>
        /// <param name="resetHours">Hours between resets. 0 uses the server's default interval. Minimum 0.25</param>
        /// <param name="resetSchedule">A 5-field cron expression instead of an interval, e.g. "0 3 * * *". Wins over resetHours</param>
        /// <param name="enabled">Whether the target is active</param>
        /// <param name="mode">0 = Full (clear and rebuild), 1 = TerrainOnly (undo terraforming, leave the location)</param>
        /// <param name="resetTerrain">Also revert player terraforming around the location</param>
        /// <param name="terrainRadius">Terrain reset radius. 0 uses the location's own exterior radius</param>
        /// <param name="extraTerrainRadius">Extra metres of terrain reset beyond that radius</param>
        /// <param name="resetInterior">Whether a dungeon interior may be regenerated. False leaves such locations alone entirely</param>
        /// <param name="minDistance">Only apply beyond this distance from the world's reset centre. 0 = no limit</param>
        /// <param name="maxDistance">Only apply within this distance. 0 = no limit</param>
        /// <param name="onResult">Receives whether the server accepted the registration</param>
        /// <returns>bool - whether the request was dispatched</returns>
        public static bool RegisterLocationReset(string prefabName, string sourceId,
            float resetHours = 0f, string resetSchedule = null, bool enabled = true, int mode = 0,
            bool resetTerrain = false, float terrainRadius = 0f, float extraTerrainRadius = 0f,
            bool resetInterior = true, float minDistance = 0f, float maxDistance = 0f,
            Action<bool> onResult = null) {
            return (bool)Call(RegisterLocationResetTargetMethod, false,
                prefabName, sourceId, resetHours, resetSchedule, mode, resetTerrain, terrainRadius,
                extraTerrainRadius, resetInterior, minDistance, maxDistance, enabled, onResult);
        }

        /// <summary>
        /// Remove a target you registered. Refused if another mod owns that registration.
        /// </summary>
        /// <returns>bool - whether the request was dispatched</returns>
        public static bool UnregisterLocationReset(string prefabName, string sourceId, Action<bool> onResult = null) {
            return (bool)Call(UnregisterLocationResetTargetMethod, false, prefabName, sourceId, onResult);
        }

        /// <summary>
        /// Every prefab name registered through this API. Pass your plugin GUID to see only your own,
        /// or null for all of them.
        /// </summary>
        /// <returns>bool - whether the request was dispatched</returns>
        public static bool GetRegisteredLocationResets(string sourceId, Action<List<string>> onResult) {
            return (bool)Call(GetRegisteredLocationResetTargetsMethod, false, sourceId, onResult);
        }

        /// <summary>
        /// How a reset target actually resolved, whoever registered it. Keys include: name, known,
        /// configured, enabled, source ("entry", "group", "api", "defaults", "none"), registeredBy,
        /// hardBlocked, isLocation, isVegetation, resetSeconds, schedule, mode, resetTerrain,
        /// terrainRadius, extraTerrainRadius, resetInterior.
        ///
        /// "source" is the one to check if your registration does not seem to be taking effect:
        /// anything other than "api" means the server's config is overriding it.
        /// </summary>
        /// <returns>bool - whether the request was dispatched</returns>
        public static bool GetLocationResetTargetInfo(string prefabName, Action<Dictionary<string, object>> onResult) {
            return (bool)Call(GetLocationResetTargetInfoMethod, false, prefabName, onResult);
        }

        /// <summary>
        /// Whether a reset request would currently be accepted by the server: a world is loaded and
        /// no conflicting reset mod is installed.
        /// </summary>
        /// <returns>bool - whether the request was dispatched</returns>
        public static bool IsLocationResetReady(Action<bool> onResult) {
            return (bool)Call(IsLocationResetReadyMethod, false, onResult);
        }

        /// <summary>
        /// Location Reset state on the server. Keys include: available, isServer, ready, sweepAllowed,
        /// masterSwitchEnabled, configEnabled, blockedByModConflict, resetRunning, trackedZones,
        /// generatedZones, sweepFloorSeconds, apiRegistrations, and the limits applied to client
        /// requests: clientMaxRadius, clientMaxDistance, clientCooldownSeconds.
        /// </summary>
        /// <returns>bool - whether the request was dispatched</returns>
        public static bool GetLocationResetStatus(Action<Dictionary<string, object>> onResult) {
            return (bool)Call(GetLocationResetStatusMethod, false, onResult);
        }

        /// <summary>
        /// Whether this world has any location, vegetation entry or prefab by that name. Use it to
        /// catch a prefab name that a game update renamed out from under you.
        /// </summary>
        /// <returns>bool - whether the request was dispatched</returns>
        public static bool IsKnownLocationResetTarget(string prefabName, Action<bool> onResult) {
            return (bool)Call(IsKnownResetTargetNameMethod, false, prefabName, onResult);
        }

        /// <summary>
        /// When the named location nearest `center` was last reset, as Unix seconds UTC.
        /// The callback receives -1 if no location of that name is within `radius` (or it has nothing
        /// to time from), and 0 if it exists but has never been reset.
        /// </summary>
        /// <returns>bool - whether the request was dispatched</returns>
        public static bool GetLocationLastReset(string locationName, Vector3 center, float radius, Action<long> onResult) {
            return (bool)Call(GetLocationLastResetMethod, false, locationName, center, radius, onResult);
        }

        /// <summary>
        /// Seconds until the named location is next due for a reset. The callback receives 0 for due
        /// now, and -1 for unknown - not found, never reset, or nothing has it configured.
        /// </summary>
        /// <returns>bool - whether the request was dispatched</returns>
        public static bool GetSecondsUntilLocationReset(string locationName, Vector3 center, float radius, Action<double> onResult) {
            return (bool)Call(GetSecondsUntilLocationResetMethod, false, locationName, center, radius, onResult);
        }

        /// <summary>
        /// Full reset state for the named location nearest `center`. Keys include: found, name,
        /// zoneX, zoneZ, positionX/Y/Z, distance, configured, enabled, hardBlocked, source,
        /// groupName, schedule, mode, resetTerrain, resetInterior, hasProxy, lastResetUnix,
        /// secondsSinceReset, secondsUntilDue, dueNow, rateMultiplier, rateDescription,
        /// locationScope, locationHeldReason.
        ///
        /// locationScope is what a reset would do if the location came due now: "full", "interior"
        /// (a dungeon whose surface is held back, so only its interior is rebuilt), "held", or "none"
        /// when it is not a reset target. locationHeldReason says what is holding it back.
        ///
        /// Always check "found" first.
        /// </summary>
        /// <returns>bool - whether the request was dispatched</returns>
        public static bool GetLocationResetInfo(string locationName, Vector3 center, float radius,
            Action<Dictionary<string, object>> onResult) {
            return (bool)Call(GetLocationResetInfoMethod, false, locationName, center, radius, onResult);
        }

        /// <summary>
        /// Reset state for the map chunk containing `position`. Keys include: zoneX, zoneZ, centerX,
        /// centerZ, biome, generated, loaded, tracked, lastExaminedUnix, secondsSinceExamined,
        /// deferredUntilUnix, retryAtUnix, retryCount, rateMultiplier, rateDescription,
        /// protectionBlocked, protectionReason, locationName, locationLastResetUnix,
        /// locationSecondsUntilDue, locationScope, locationHeldReason.
        ///
        /// protectionBlocked is the chunk's own protection, which holds back its ore, pickables and
        /// vegetation. The chunk's location is judged on its own ground: see locationScope, as in
        /// GetLocationResetInfo.
        ///
        /// Note that lastExaminedUnix is when the sweep last LOOKED at this chunk, which is not the
        /// same as anything in it having been reset - for that, read locationLastResetUnix or use
        /// GetLocationLastReset. When the chunk has been deferred (a player build is blocking it, for
        /// instance) lastExaminedUnix is 0 and deferredUntilUnix carries the time it comes back up.
        /// </summary>
        /// <param name="includePrefabs">Also return a "prefabs" list of per-prefab census rows
        /// (name, lastResetUnix, baseline, live). This costs a full scan of the chunk</param>
        /// <returns>bool - whether the request was dispatched</returns>
        public static bool GetChunkResetInfo(Vector3 position, bool includePrefabs,
            Action<Dictionary<string, object>> onResult) {
            return (bool)Call(GetChunkResetInfoMethod, false, position, includePrefabs, onResult);
        }

        /// <summary>
        /// Reset the named location nearest `center`, within `radius`.
        ///
        /// Unlike the background sweep this works on a location the server has not configured for
        /// resets at all - you named it, so it is reset. Locations that can never be reset (the
        /// starting temple) are still refused.
        ///
        /// SAFETY. safety 0 (Safe, the default) waits for players to leave the affected chunks before
        /// touching anything, and gives up without resetting if they do not. safety 1 (Force) resets
        /// immediately, working on chunks that are loaded around a player - use this when you want a
        /// location restored before somebody walks back into it. Player-built structures block a
        /// reset in BOTH modes and there is no way to override that; for a location, only those
        /// near the ground it resets count, and a dungeon held back that way still has its interior
        /// rebuilt (counted in locationsInteriorOnly).
        ///
        /// A dungeon is never rebuilt around a player inside it, in either mode, nor while one
        /// holding a tombstone, item or player build is loaded by a nearby player.
        ///
        /// CALLING FROM A CLIENT. The server clamps the radius, refuses a position further away than
        /// its configured limit, and rate-limits how often any one client may ask. Read
        /// clientMaxRadius / clientMaxDistance / clientCooldownSeconds from GetLocationResetStatus to
        /// size your requests. Every refusal reaches onComplete with a refusalCode - "too_far",
        /// "cooldown", "no_such_location", "already_running" and so on - so a caller can retry,
        /// explain, or refund without guessing why.
        /// </summary>
        /// <param name="locationName">Location prefab name, e.g. "Crypt2"</param>
        /// <param name="center">World position to search around</param>
        /// <param name="radius">Search radius in metres</param>
        /// <param name="safety">0 = Safe (wait for players), 1 = Force (reset now)</param>
        /// <param name="resetAllMatches">Reset every match in range rather than just the nearest</param>
        /// <param name="safeWaitSeconds">How long Safe waits before giving up. 0 uses the default (300s)</param>
        /// <param name="includeDetail">Include a per-chunk "zones" list in the result</param>
        /// <param name="onComplete">Called exactly once: with the result summary when the reset
        /// finishes, or with a refusal carrying outcome/reason/refusalCode if it never ran</param>
        /// <returns>bool - whether the reset started. False means onComplete has already been given
        /// the reason</returns>
        public static bool ResetNamedLocation(string locationName, Vector3 center, float radius = 128f,
            int safety = 0, bool resetAllMatches = false, float safeWaitSeconds = 0f,
            bool includeDetail = false, Action<Dictionary<string, object>> onComplete = null) {
            return (bool)Call(ResetNamedLocationMethod, false,
                locationName, center, radius, safety, resetAllMatches, safeWaitSeconds, includeDetail, onComplete);
        }

        /// <summary>
        /// Reset everything the server has configured for resets within `radius` of `center`. Same
        /// safety rules and same client limits as ResetNamedLocation.
        /// </summary>
        /// <returns>bool - whether the request was dispatched</returns>
        public static bool ResetLocationsInRadius(Vector3 center, float radius = 128f, int safety = 0,
            float safeWaitSeconds = 0f, bool includeDetail = false,
            Action<Dictionary<string, object>> onComplete = null) {
            return (bool)Call(ResetLocationsInRadiusMethod, false,
                center, radius, safety, safeWaitSeconds, includeDetail, onComplete);
        }
    }
}
