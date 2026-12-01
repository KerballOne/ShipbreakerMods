using System.Collections.Generic;
using BBI.Unity.Game;
using HarmonyLib;
using UnityEngine;
using ConfigKey = BBI.Unity.Game.LynxConfigurableControlOptions.ConfigKey;

namespace TheExpanse
{
    // The suit's own scanner while seated, run by its own code, as on foot: its toggle (the game's Activate Scanner, T /
    // D-pad up) and its mode cycle (Scan Cycle Left / Right, LB / RB, the mouse buttons and wheel) stay live. Only these
    // are changed while seated:
    //   its inputs:  the toggle's inputs do no flight action while seated; the cycle's none while the scanner is on;
    //   its aim:     its raycast is cast from the flight view (the screen's middle of the view you see), not the helmet;
    //   its HUD:     shown through the suit HUD's fade (the outside and nose views fade the suit's HUD out).
    internal static class FlightScanner
    {
        static readonly string[] Actions =
        {
            GameplayActions.GameplayActionSet.ActivateScanner.ToString(),
            GameplayActions.GameplayActionSet.ScanCycleLeft.ToString(),
            GameplayActions.GameplayActionSet.ScanCycleRight.ToString(),
        };

        static Scanner? sScanner;
        static readonly HashSet<ConfigKey> sToggleKeys = new HashSet<ConfigKey>(), sCycleKeys = new HashSet<ConfigKey>();
        static float sNextKeys;
        static bool sWasOn, sLogged;

        static ScannerUIController? sHud;
        static CanvasGroup? sHudGroup;
        static bool sHudGroupAdded, sHudGroupIgnored, sHudShown;
        static float sHudGroupAlpha;

        internal static bool Seated => FlightSeat.Seated;
        internal static bool On => Seated && sScanner != null && sScanner.State == Scanner.ScannerState.Activated;

        internal static void Reset()
        {
            HudBack();
            sScanner = null; sHud = null;
            sToggleKeys.Clear(); sCycleKeys.Clear(); sNextKeys = 0f;
            sWasOn = false;
        }

        // The suit's scanner actions left on while seated (FlightSeat.KeepActionsOff).
        internal static bool KeepsOn(string action) => Seated && !WeaponWheel.Open && System.Array.IndexOf(Actions, action) >= 0;

        // An input the scanner has: no flight action reads it.
        internal static bool Takes(ConfigKey key)
        {
            if (!Seated) return false;
            return sToggleKeys.Contains(key) || (On && sCycleKeys.Contains(key));
        }

        // Every frame (Update).
        internal static void Tick()
        {
            if (!Seated) { HudBack(); sWasOn = false; return; }
            if (sScanner == null) sScanner = Object.FindObjectOfType<Scanner>();
            if (Time.unscaledTime >= sNextKeys) { sNextKeys = Time.unscaledTime + 2f; ReadKeys(); }
            bool on = On;
            if (on != sWasOn)
            {
                sWasOn = on;
                Plugin.Log.LogInfo($"[Flight] scanner {(on ? "on" : "off")} while seated; its keys: toggle {string.Join("/", sToggleKeys)}, cycle {string.Join("/", sCycleKeys)}.");
                // the tool the truck's mode had out comes back (stock puts the previous tool back; the truck's grapple is
                // taken out again by its own mode)
                if (!on) TowGrapple.ReEquip();
            }
        }

        // Every frame (LateUpdate): the scanner's HUD through the suit HUD's fade while it is on.
        internal static void Frame()
        {
            if (!On || !FlightCamera.HudHidden) { HudBack(); return; }
            if (sHud == null) sHud = Object.FindObjectOfType<ScannerUIController>();
            if (sHud == null || sHudShown) return;
            sHudGroup = sHud.GetComponent<CanvasGroup>();
            sHudGroupAdded = sHudGroup == null;
            if (sHudGroup == null) sHudGroup = sHud.gameObject.AddComponent<CanvasGroup>();
            sHudGroupIgnored = sHudGroup.ignoreParentGroups; sHudGroupAlpha = sHudGroup.alpha;
            sHudGroup.ignoreParentGroups = true; sHudGroup.alpha = 1f;
            sHudShown = true;
            if (!sLogged)
            {
                sLogged = true;
                var path = sHud.transform.name;
                for (var p = sHud.transform.parent; p != null; p = p.parent) path = p.name + "/" + path;
                Plugin.Log.LogInfo($"[Flight] scanner HUD '{path}' shown through the suit HUD's fade.");
            }
        }

        static void HudBack()
        {
            if (!sHudShown) return;
            sHudShown = false;
            if (sHudGroup != null)
            {
                if (sHudGroupAdded) Object.Destroy(sHudGroup);
                else { sHudGroup.ignoreParentGroups = sHudGroupIgnored; sHudGroup.alpha = sHudGroupAlpha; }
            }
            sHudGroup = null;
        }

        // The scanner's own bindings (every one: keys, mouse and pad, primary and secondary), as the game has them now.
        static void ReadKeys()
        {
            sToggleKeys.Clear(); sCycleKeys.Clear();
            Add(GameplayActions.GameplayActionSet.ActivateScanner, sToggleKeys);
            Add(GameplayActions.GameplayActionSet.ScanCycleLeft, sCycleKeys);
            Add(GameplayActions.GameplayActionSet.ScanCycleRight, sCycleKeys);
        }

        static void Add(GameplayActions.GameplayActionSet action, HashSet<ConfigKey> into)
        {
            try
            {
                if (!LynxConfigurableControlOptions.LoadableMappings.TryGetValue(action, out var mappings)) return;
                foreach (var m in mappings)
                    if (!FlightControls.IsNone(m.ConfigEnumVar.Value)) into.Add(m.ConfigEnumVar.Value);
            }
            catch (System.Exception) { }
        }

        // its aim: from the flight view
        [HarmonyPatch(typeof(Scanner), "HandleRaycasting")]
        static class AimFromView
        {
            static void Prefix(out (bool moved, Vector3 position, Quaternion rotation) __state)
            {
                __state = default;
                if (!Seated) return;
                var camera = LynxCameraController.MainCamera;
                if (camera == null || !Pdc.View(out var eye, out var rotation)) return;
                var t = camera.transform;
                __state = (true, t.position, t.rotation);
                t.SetPositionAndRotation(eye, rotation);
            }

            static void Postfix((bool moved, Vector3 position, Quaternion rotation) __state)
            {
                if (!__state.moved) return;
                var camera = LynxCameraController.MainCamera;
                if (camera != null) camera.transform.SetPositionAndRotation(__state.position, __state.rotation);
            }
        }
    }
}
