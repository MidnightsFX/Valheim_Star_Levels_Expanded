using HarmonyLib;
using Jotunn.Managers;
using StarLevelSystem.common;
using StarLevelSystem.Data;
using StarLevelSystem.modules.Exclusion;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using YamlDotNet.Core.Tokens;
using static StarLevelSystem.common.DataObjects;

namespace StarLevelSystem.modules.UI {
    internal static class UIPatches {

        // A UI mod that swaps the EnemyHud for its own prefab (Project Auga does) must keep these vanilla names, because
        // SLS finds them on the new hud:
        //   m_baseHud      level_2/star (a dark star Image with the lit star Image "star (1)" inside; SLS clones it for every
        //                  star and modifier icon it draws), level_3/star, Name (TMP), Health/health_slow/bar and
        //                  Health/health_fast/bar (each with a GuiBar on health_slow / health_fast)
        //   m_baseHudBoss  Name, Health/health_slow/bar, Health/health_fast/bar, and Health/bkg and Health/darken, which
        //                  SLS moves into Health/Background (then Background/bkg and Background/darken) to size them
        // Vanilla's ShowHud and UpdateHuds need level_2, level_3, Alerted and Aware on m_baseHud as well. A UI mod can turn
        // off what SLS changes on the hud through the API (EnemyHudChanges), and then needs fewer of these: with the bar
        // layout off SLS only adds its own objects and leaves every size and position above alone (Auga gets that by
        // default), and centres its stars in one SLS_stars object that sits on the hud's own level_2 row
        // (UIHudControl.GatherStarRow); with the stars off it needs neither star. See API/README.md.
        [HarmonyPatch(typeof(EnemyHud), nameof(EnemyHud.Awake))]
        public static class EnableLevelDisplay {
            public static void Postfix(EnemyHud __instance) {
                EnemyHudChanges.LatchForHudBuild();

                if (EnemyHudChanges.StarsOff == false) {
                    // Logger.LogDebug($"Updating Enemy Hud, expanding stars");
                    // Need a patch to show the number of stars something is
                    // Need to setup the 1-5 stars, and the 5-n stars
                    GameObject star = __instance.m_baseHud.transform.Find("level_2/star").gameObject;

                    // Destroys the extra star for level 3, so that we can just enable levels 2-6 to add their respective star
                    // Object.Destroy(__instance.m_baseHud.transform.Find("level_3/star").gameObject);
                    __instance.m_baseHud.transform.Find("level_3/star").gameObject.SetActive(false);

                    // Levels 1-5 get their stars, then we also get the n* setup
                    UIHudControl.StarLevelHudDisplay(star, __instance.m_baseHud.transform, __instance.m_baseHudBoss.transform);
                }
                if (EnemyHudChanges.EvolveBarOff == false) {
                    UIHudControl.SetupEvolveBars(__instance.m_baseHud.transform, __instance.m_baseHudBoss.transform);
                }

                // Everything below shapes the boss bar. Leaving BossHudRoot null also turns off the boss reparenting in
                // ShowHud and the stacking in UpdateHuds.
                if (EnemyHudChanges.BarLayoutOff) {
                    UIHudControl.BossHudRoot = null;
                    return;
                }

                // Setup boss huds for stacking support
                Logger.LogDebug("Setting BossHud root");
                UIHudControl.BossHudRoot = GameObject.Instantiate(new GameObject("BossHuds"), __instance.transform.Find("HudRoot").transform);
                UIHudControl.BossHudRoot.name = "BossHuds"; // remove the "Cloned"

                // Layout group (vertical = stacked, horizontal = squished) + spacing/top-buffer from config.
                UIHudControl.EnsureBossLayoutGroup(ValConfig.StackMultipleBossHealthbars.Value);

                // Pin the root to the top-center of the screen via anchors so it stays in place at any
                // resolution / GUI scale. The buffer below the top edge is the layout group's top padding.
                RectTransform rootRT = UIHudControl.BossHudRoot.GetComponent<RectTransform>();
                if (rootRT != null) {
                    rootRT.anchorMin = rootRT.anchorMax = rootRT.pivot = new Vector2(0.5f, 1f);
                    rootRT.anchoredPosition = Vector2.zero;
                }

                // Add a layout element to the top level of this, if it doesn't already exist
                Logger.LogDebug("Setting root layout element");
                if (__instance.m_baseHudBoss.GetComponent<LayoutElement>() == null) {
                    LayoutElement le = __instance.m_baseHudBoss.AddComponent<LayoutElement>();
                    le.minHeight = 50f;
                }

                // Pull down the name tag slightly (width is applied by SetBossBarWidth)
                Logger.LogDebug("Modifying name position");
                RectTransform nameRT = (RectTransform)__instance.m_baseHudBoss.transform.Find("Name");
                nameRT.localPosition = new Vector3(0, 42f, 0);

                // Create a container for scaling the background shaders
                Logger.LogDebug("Building boss health bar background container");
                Transform HealthTForm = __instance.m_baseHudBoss.transform.Find("Health");
                GameObject backgroundContainer = GameObject.Instantiate(new GameObject("Background"), HealthTForm);
                backgroundContainer.name = "Background";
                RectTransform bkgRT = (RectTransform)HealthTForm.Find("bkg").transform;
                RectTransform darkenRT = (RectTransform)HealthTForm.Find("darken").transform;
                bkgRT.SetParent(backgroundContainer.transform, false);
                darkenRT.SetParent(backgroundContainer.transform, false);
                // Setting as the first sibling to render behind other elements, ensuring this is the "background"
                backgroundContainer.transform.SetSiblingIndex(0);

                // Size the template (and request a re-layout on the next UpdateHuds for live bosses).
                float bossWidth = (Screen.width / UIHudControl.GetHudScaleFactor(__instance)) * ValConfig.BossHealthbarWidthPercent.Value;
                UIHudControl.SetBossBarWidth(__instance.m_baseHudBoss, bossWidth);
                UIHudControl.BossHudConfigDirty = true;
            }
        }

        // Runs after EnemyHud has updated every hud; stacks (vertical) or squishes (horizontal) the boss
        // bars depending on StackMultipleBossHealthbars. Gated on count/config change inside StackBossHuds.
        [HarmonyPatch(typeof(EnemyHud), nameof(EnemyHud.UpdateHuds))]
        public static class StackBossHealthbars {
            public static void Postfix(EnemyHud __instance) {
                UIHudControl.StackBossHuds(__instance);
            }
        }

        [HarmonyPatch(typeof(Tameable), nameof(Tameable.SetName))]
        public static class UpdateTamedName {
            public static void Postfix(Tameable __instance) {
                //Dictionary<string, ModifierType> mods = CompositeLazyCache.GetCreatureModifiers(__instance.m_character);
                //__instance.m_character.m_nview.GetZDO().Set(SLS_CHARNAME, CreatureModifiers.BuildCreatureLocalizableName(__instance.m_character, mods)); 
                UIHudControl.InvalidateCacheEntry(__instance.m_character);
            }
        }

        // EnemyHud.LateUpdate calls ShowHud every frame for every character in range, but vanilla only builds the hud
        // on the first call. The work below only needs doing on that call: the UpdateHuds transpiler below removes
        // vanilla's per-frame level_2/level_3 SetActive, so nothing turns those back on, and a reparented boss bar stays put.
        [HarmonyPatch(typeof(EnemyHud), nameof(EnemyHud.ShowHud))]
        public static class DisableVanillaStarsByDefault {
            public static void Prefix(EnemyHud __instance, Character c, out bool __state) {
                __state = __instance != null && c != null && __instance.m_huds.ContainsKey(c);
            }

            public static void Postfix(EnemyHud __instance, Character c, bool __state) {
                if (__state || __instance == null || c == null) { return; }
                __instance.m_huds.TryGetValue(c, out var value);
                if (CreatureExclusion.Has(c, Excluded.Hud)) {
                    if (value != null) { UIHudControl.RestoreVanillaStars(value); }
                    return;
                }
                // non-bosses and players
                if (!c.IsBoss()) {
                    // With SLS's stars turned off the hud's own level stars are left to vanilla (UpdateHudForAllLevels).
                    if (value != null && EnemyHudChanges.StarsOff == false) {
                        if (value.m_level2 == null || value.m_level3 == null) {
                            return;
                        }
                        value.m_level2?.gameObject?.SetActive(false);
                        value.m_level3?.gameObject?.SetActive(false);
                    }
                } else {
                    // Another mod can skip ShowHud for a boss (its prefix returning false), which leaves no hud built
                    // for it here, so there is nothing to reparent. A UI mod that lays out the boss bars itself
                    // (EnemyHudChanges.BarLayoutOff) leaves BossHudRoot null, so its boss huds stay where it put them.
                    if (value == null || value.m_gui == null || UIHudControl.BossHudRoot == null) { return; }
                    // Boss hud, setup elements
                    // Reparent to our container
                    // It is important that the world position is NOT KEPT. This allows existing, but extremely fragile scale settings to be kept
                    // Because valheims healthbar setup is entirely not structured (ie purely offset based and no layout elements used) it won't get resized
                    value.m_gui.transform.SetParent(UIHudControl.BossHudRoot.transform, false);

                    // Set the health bar display properly
                    //RectTransform rt = (RectTransform)value.m_gui.transform.Find("Health").transform;
                    //rt.sizeDelta = new Vector2(15, Screen.width);
                    //value.m_healthSlow.m_width = Screen.width;
                    //value.m_healthFast.m_width = Screen.width;
                    // Fix the health text display
                    // This needs to happen where the health text is added, since its not in this frame
                    //RectTransform healthNumRT = (RectTransform)rt.Find("HealthText(Clone)").transform;
                    //TextMeshPro healthTMP = healthNumRT.gameObject.GetComponent<TextMeshPro>();
                    //healthTMP.font = value.m_name.font;

                }
            }
        }

        [HarmonyPatch(typeof(EnemyHud))]
        public static class SetupCreatureLevelDisplay {
            //[HarmonyDebug]
            //[HarmonyEmitIL(".dump")]
            [HarmonyTranspiler]
            [HarmonyPatch(nameof(EnemyHud.UpdateHuds))]
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions /*, ILGenerator generator*/) {
                var codeMatcher = new CodeMatcher(instructions);
                codeMatcher.MatchForward(true,
                    new CodeMatch(OpCodes.Ldloc_S),
                    new CodeMatch(OpCodes.Ldfld),
                    new CodeMatch(OpCodes.Ldc_I4_1),
                    new CodeMatch(OpCodes.Callvirt),
                    new CodeMatch(OpCodes.Ldloc_S),
                    new CodeMatch(OpCodes.Ldfld),
                    new CodeMatch(OpCodes.Callvirt),
                    new CodeMatch(OpCodes.Stloc_S)
                    );
                if (codeMatcher.IsInvalid) { return codeMatcher.LeaveUnpatched("EnemyHud.UpdateHuds", "level star update", "creature huds show only vanilla's level stars"); }
                codeMatcher.InsertAndAdvance(
                    new CodeInstruction(OpCodes.Ldloc_S, (byte)6), // Load the hud instance that is being manipulated
                    Transpilers.EmitDelegate(UIHudControl.UpdateHudForAllLevels)
                    ).RemoveInstructions(23);

                return codeMatcher.Instructions();
            }
        }

        [HarmonyPatch(typeof(Character), nameof(Character.GetHoverName))]
        public static class DisplayCreatureNameChanges {

            private class HoverNameCache {
                public string Source;
                public string Localized;
                public Tameable Tame;
                public bool TameSearched;
            }

            // GetHoverName runs every frame while hovering (and from EnemyHud); memoize the Localize
            // result per source string and the Tameable lookup per character. Entries die with the
            // Character, so no eviction pass is needed.
            private static readonly ConditionalWeakTable<Character, HoverNameCache> hoverNameCache = new ConditionalWeakTable<Character, HoverNameCache>();

            public static bool Prefix(Character __instance, ref string __result) {
                CharacterCacheEntry cce = CompositeLazyCache.GetCacheEntry(__instance);
                if (cce == null || cce.CreatureNameLocalizable == null || CreatureExclusion.Has(__instance, Excluded.Appearance)) { return true; }
                HoverNameCache cache = hoverNameCache.GetOrCreateValue(__instance);
                if (cache.Source != cce.CreatureNameLocalizable) {
                    cache.Source = cce.CreatureNameLocalizable;
                    cache.Localized = Localization.instance.Localize(cce.CreatureNameLocalizable);
                }
                __result = cache.Localized;
                if (cache.TameSearched == false) {
                    cache.Tame = __instance.gameObject.GetComponent<Tameable>();
                    cache.TameSearched = true;
                }
                if (cache.Tame && __instance.IsTamed() && cache.Tame.m_nview != null && cache.Tame.m_nview.GetZDO() != null) {
                    __result = cache.Tame.m_nview.GetZDO().GetString(ZDOVars.s_tamedName, __result);
                }

                return false;
            }
        }

        // The Menu.Start patch that used to add the pause-menu button lives in the shared launcher now
        // (common/ConfigUI/QuickConfigBroker), which patches it once with a private Harmony instance
        // keyed on the launcher object name -- so several mods carrying that folder cannot double-patch it.

        // The first-time setup no longer needs a FejdStartup.Start hook: QuickConfigureTool.Init queues it on the shared
        // startup popup queue (common/ConfigUI), which waits for the main menu itself.

        // While the quick configure panel is open, Escape belongs to it. Skipping the pause menu's update on that frame
        // stops the same key press from also hiding the menu underneath.
        [HarmonyPatch(typeof(Menu), nameof(Menu.Update))]
        public static class QuickConfigureTakesEscape {
            public static bool Prefix() {
                return QuickConfigureTool.TakeEscape() == false;
            }
        }
    }
}
