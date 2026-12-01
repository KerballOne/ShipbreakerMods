using System;
using System.Collections.Generic;
using System.Linq;
using BBI.Unity.Game;
using BBI.Unity.Game.UI.Config.Controllers;
using BepInEx.Configuration;
using Doozy.Engine.UI;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TheExpanse
{
    // Three rows in the game's own Options > Controls page, right under its Invert Y: INVERT FLIGHT (pitching the ship from
    // the seat), INVERT AIM (the PDC reticle) and CONTROL HINTS (the flight HUD's key hints, [Flight] KeyHints). Clones of
    // the stock Invert Y row. The invert settings are On, Off or Game (as the game's Invert Y, the default): the row shows
    // what applies now, and a click sets it On or Off. Changes wait for the page's own Save, Discard and Reset to Defaults,
    // as the stock rows do.
    internal static class InvertOptions
    {
        internal const int Flight = 0, Aim = 1, Hints = 2;
        static readonly int[] Kinds = { Flight, Aim, Hints };

        internal sealed class Row : MonoBehaviour
        {
            internal int Kind;
        }

        static readonly Dictionary<int, string> sPending = new Dictionary<int, string>();
        static readonly List<OptionEntryBool> sRows = new List<OptionEntryBool>();

        internal static bool Dirty => sPending.Count > 0;

        static ConfigEntry<string>? Entry(int kind) => kind == Aim ? FlightControls.InvertAimEntry : kind == Flight ? FlightControls.InvertFlightEntry : null;
        static string Name(int kind) => kind == Aim ? "Invert Aim" : kind == Flight ? "Invert Flight" : "Control Hints";

        // the saved value as text (On / Off / Game), the hints' as On / Off
        static string? Saved(int kind) => kind == Hints ? (Plugin.FlightHints.Value ? "On" : "Off") : Entry(kind)?.Value;
        static string Default(int kind) => kind == Hints ? ((bool)Plugin.FlightHints.DefaultValue ? "On" : "Off") : FlightControls.InvertDefault;

        internal static bool Current(int kind)
        {
            var value = sPending.TryGetValue(kind, out var p) ? p : Saved(kind);
            if (kind == Hints) return string.Equals(value, "On", StringComparison.OrdinalIgnoreCase);
            return FlightControls.ResolveInvert(value);
        }

        internal static void Flip(int kind)
        {
            sPending[kind] = Current(kind) ? "Off" : "On";
            Plugin.Log.LogInfo($"[Controls] {Name(kind)}: {sPending[kind]} (not saved yet).");
        }

        internal static void Save()
        {
            if (!Dirty) return;
            var config = Plugin.Instance.Config;
            bool before = config.SaveOnConfigSet;
            config.SaveOnConfigSet = false;
            try
            {
                foreach (var pair in sPending)
                {
                    if (pair.Key == Hints) { Plugin.FlightHints.Value = string.Equals(pair.Value, "On", StringComparison.OrdinalIgnoreCase); continue; }
                    var entry = Entry(pair.Key);
                    if (entry != null) entry.Value = pair.Value;
                }
                config.Save();
                Plugin.OwnWriteTimeUtc = System.IO.File.GetLastWriteTimeUtc(config.ConfigFilePath);
                Plugin.Log.LogInfo($"[Controls] saved {string.Join(", ", sPending.Select(p => $"{Name(p.Key)} {p.Value}"))}.");
            }
            catch (Exception ex) { Plugin.Log.LogError($"[Controls] could not save the invert / hints settings: {ex}"); }
            finally { config.SaveOnConfigSet = before; sPending.Clear(); }
            RefreshRows();
        }

        internal static void Discard()
        {
            if (Dirty) Plugin.Log.LogInfo($"[Controls] {sPending.Count} unsaved invert change(s) dropped.");
            sPending.Clear();
            RefreshRows();
        }

        internal static void Defaults()
        {
            foreach (var kind in Kinds)
            {
                var now = sPending.TryGetValue(kind, out var p) ? p : Saved(kind);
                if (!string.Equals(now, Default(kind), StringComparison.OrdinalIgnoreCase)) sPending[kind] = Default(kind);
            }
        }

        internal static void RefreshRows()
        {
            sRows.RemoveAll(r => r == null);
            foreach (var r in sRows) r.RefreshOptionData();
        }

        // ---- the rows ----------------------------------------------------------------------------------------------------

        static readonly AccessTools.FieldRef<OptionEntryBool, OptionEntryBool.ControlsBoolOptions> sControlsOption =
            AccessTools.FieldRefAccess<OptionEntryBool, OptionEntryBool.ControlsBoolOptions>("m_ControlsOption");
        static readonly AccessTools.FieldRef<OptionEntryBool, OptionEntryBool.OptionCategory> sCategory =
            AccessTools.FieldRefAccess<OptionEntryBool, OptionEntryBool.OptionCategory>("m_OptionCategory");
        static readonly AccessTools.FieldRef<OptionEntry, TextMeshProUGUI> sOptionName =
            AccessTools.FieldRefAccess<OptionEntry, TextMeshProUGUI>("m_OptionNameText");
        static readonly AccessTools.FieldRef<OptionEntry, bool> sIsTopItem =
            AccessTools.FieldRefAccess<OptionEntry, bool>("m_IsTopItem");
        static readonly AccessTools.FieldRef<OptionEntry, UIButton> sBackgroundButton =
            AccessTools.FieldRefAccess<OptionEntry, UIButton>("m_BackgroundButton");
        internal static readonly AccessTools.FieldRef<OptionEntryBool, LocalizedTextMeshProUGUI> LocValueText =
            AccessTools.FieldRefAccess<OptionEntryBool, LocalizedTextMeshProUGUI>("m_LocEnabledDisabledText");
        internal static readonly AccessTools.FieldRef<OptionEntryBool, TextMeshProUGUI> ValueText =
            AccessTools.FieldRefAccess<OptionEntryBool, TextMeshProUGUI>("m_EnabledDisabledText");
        internal static readonly AccessTools.FieldRef<OptionEntryBool, Image> ToggleFill =
            AccessTools.FieldRefAccess<OptionEntryBool, Image>("m_ToggleFill");

        internal static void TryInstall(ControlsOptionsScreenController screen)
        {
            try { Install(screen); }
            catch (Exception ex) { Plugin.Log.LogError($"[Controls] could not add the invert rows: {ex}"); }
        }

        static void Install(ControlsOptionsScreenController screen)
        {
            if (screen.GetComponentsInChildren<Row>(true).Length > 0) { RefreshRows(); return; }
            var invertY = screen.GetComponentsInChildren<OptionEntryBool>(true)
                .FirstOrDefault(e => sCategory(e) == OptionEntryBool.OptionCategory.Controls && sControlsOption(e) == OptionEntryBool.ControlsBoolOptions.InvertYAxis);
            if (invertY == null) { Plugin.Log.LogWarning("[Controls] no Invert Y row on the Controls page: no invert rows added."); return; }

            var staging = new GameObject("TheExpanse Invert Rows Staging");
            staging.SetActive(false);
            var made = new List<OptionEntryBool>();
            try
            {
                var parent = invertY.transform.parent;
                int index = invertY.transform.GetSiblingIndex();
                foreach (var kind in Kinds)
                {
                    var go = Object.Instantiate(invertY.gameObject, staging.transform, false);
                    go.name = "TheExpanse " + Name(kind).Replace(" ", "");
                    go.AddComponent<Row>().Kind = kind;
                    var entry = go.GetComponent<OptionEntryBool>();
                    var name = sOptionName(entry);
                    if (name != null)
                    {
                        var loc = name.GetComponent<LocalizedTextMeshProUGUI>();
                        if (loc != null) loc.enabled = false;
                        name.text = Name(kind).ToUpperInvariant();
                    }
                    sIsTopItem(entry) = false;
                    go.transform.SetParent(parent, false);
                    go.transform.SetSiblingIndex(++index);
                    made.Add(entry);
                }
            }
            finally { Object.Destroy(staging); }

            // the page's own list, for its Save / Discard / Reset refreshes
            var options = Traverse.Create(screen).Property("Options").GetValue<OptionEntry[]>();
            if (options != null) Traverse.Create(screen).Property("Options").SetValue(options.Concat(made).ToArray());

            Relink(invertY, made);
            sRows.AddRange(made);
            RefreshRows();
            Plugin.Log.LogInfo("[Controls] Invert Flight, Invert Aim and Control Hints rows added under Invert Y.");
        }

        // Stock rows with explicit up / down: ours go in between Invert Y and the row below it.
        static void Relink(OptionEntryBool invertY, List<OptionEntryBool> made)
        {
            var top = sBackgroundButton(invertY)?.Button;
            if (top == null || top.navigation.mode != Navigation.Mode.Explicit) return;
            var below = top.navigation.selectOnDown;
            var chain = new List<Selectable> { top };
            foreach (var m in made) { var b = sBackgroundButton(m)?.Button; if (b != null) chain.Add(b); }
            if (below != null) chain.Add(below);
            for (int i = 0; i < chain.Count; i++)
            {
                var nav = chain[i].navigation;
                nav.mode = Navigation.Mode.Explicit;
                if (i > 0) nav.selectOnUp = chain[i - 1];
                if (i < chain.Count - 1) nav.selectOnDown = chain[i + 1];
                chain[i].navigation = nav;
            }
        }
    }

    // ---- hooks -------------------------------------------------------------------------------------------------------------

    [HarmonyPatch(typeof(OptionsScreenController), "OnEnable")]
    internal static class OptionsScreen_OnEnable_Invert_Patch
    {
        private static void Postfix(OptionsScreenController __instance)
        {
            if (__instance is ControlsOptionsScreenController controls) InvertOptions.TryInstall(controls);
        }
    }

    [HarmonyPatch(typeof(ControlsOptionsScreenController), nameof(ControlsOptionsScreenController.OptionsAreDirty), MethodType.Getter)]
    internal static class ControlsOptions_OptionsAreDirty_Patch
    {
        private static void Postfix(ref bool __result) { if (InvertOptions.Dirty) __result = true; }
    }

    [HarmonyPatch(typeof(ControlsOptionsScreenController), nameof(ControlsOptionsScreenController.SaveAndApplyOptions))]
    internal static class ControlsOptions_Save_Patch
    {
        private static void Postfix() => InvertOptions.Save();
    }

    [HarmonyPatch(typeof(ControlsOptionsScreenController), nameof(ControlsOptionsScreenController.CancelAndReloadOptions))]
    internal static class ControlsOptions_Cancel_Patch
    {
        private static void Postfix() => InvertOptions.Discard();
    }

    [HarmonyPatch(typeof(ControlsOptionsScreenController), nameof(ControlsOptionsScreenController.ResetOptionsToDefaults))]
    internal static class ControlsOptions_Defaults_Patch
    {
        // before the stock reset refreshes the rows
        private static void Prefix() => InvertOptions.Defaults();
    }

    [HarmonyPatch(typeof(UnifiedOptionsScreen), "OnDisable")]
    internal static class UnifiedOptionsScreen_OnDisable_Invert_Patch
    {
        private static void Postfix() => InvertOptions.Discard();
    }

    [HarmonyPatch(typeof(OptionEntryBool), nameof(OptionEntryBool.RefreshOptionData))]
    internal static class OptionEntryBool_RefreshOptionData_Invert_Patch
    {
        private const int kLocEnabled = 481, kLocDisabled = 482;

        private static bool Prefix(OptionEntryBool __instance)
        {
            var row = __instance.GetComponent<InvertOptions.Row>();
            if (row == null) return true;
            bool on = InvertOptions.Current(row.Kind);
            var loc = InvertOptions.LocValueText(__instance);
            if (loc != null) loc.ChangeFieldByIntID(on ? kLocEnabled : kLocDisabled);
            else if (InvertOptions.ValueText(__instance) != null) InvertOptions.ValueText(__instance).text = on ? "ENABLED" : "DISABLED";
            var fill = InvertOptions.ToggleFill(__instance);
            if (fill != null) fill.gameObject.SetActive(on);
            return false;
        }
    }

    [HarmonyPatch(typeof(OptionEntryBool), "ToggleOption")]
    internal static class OptionEntryBool_ToggleOption_Invert_Patch
    {
        private static bool Prefix(OptionEntryBool __instance)
        {
            var row = __instance.GetComponent<InvertOptions.Row>();
            if (row == null) return true;
            InvertOptions.Flip(row.Kind);
            __instance.RefreshOptionData();
            __instance.OnDataChanged?.Invoke(__instance);
            return false;
        }

        // the stock Invert Y changed: rows still on Game show the new value
        private static void Postfix(OptionEntryBool __instance)
        {
            if (__instance.GetComponent<InvertOptions.Row>() == null) InvertOptions.RefreshRows();
        }
    }
}
