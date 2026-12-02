using System;
using System.Collections.Generic;
using System.Reflection;
using BBI.Unity.Game;
using HarmonyLib;
using UnityEngine;

namespace CinematicCam
{
    // The suit's scanner in a shot, run by the game's own scanner code.
    //
    // Range: the scan highlight fades out past the scanner's range (50 m, then 10 m of fade), so from a camera out
    // beside a ship only its near end lights up. While the director camera is on, the range is raised to ScanRange
    // (the game's own HighlightService.SetScanRange, re-applied each time the scanner is turned on, since turning it
    // on sets the stock range again), and set back when the camera goes off.
    //
    // Modes: a script shot can switch the scanner's mode at set seconds into the shot:
    //   scan 0 structure | 5 object | 10 systems
    // The scanner must already be on (turn it on yourself: D-pad up, on foot or seated); a shot does not turn it on
    // or off. A mode is switched the way the game's mode cycle does it: the scanner's current mode, then its state
    // posted again (which repaints the highlights).
    internal static class Scan
    {
        static readonly List<(float at, ScanModeAsset.ScannerMode mode)> sSteps = new List<(float, ScanModeAsset.ScannerMode)>();
        static int sNext;
        static Scanner? sScanner;
        static float sSavedRange = -1f, sSavedBlur;
        static float sNextLook;
        static bool sWarnedOff;

        static readonly FieldInfo? fMode = AccessTools.Field(typeof(Scanner), "mCurrentScanMode");
        static readonly FieldInfo? fModeChanged = AccessTools.Field(typeof(Scanner), "m_OnScanModeChanged");

        // "0 structure | 5 object | 10 systems"
        internal static List<(float, ScanModeAsset.ScannerMode)> Parse(string rest)
        {
            var list = new List<(float, ScanModeAsset.ScannerMode)>();
            foreach (var part in rest.Split('|'))
            {
                var p = part.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 2) throw new FormatException($"'{part.Trim()}' is not 'seconds mode'");
                var name = p[1].TrimEnd('s', 'S');
                if (name.Equals("system", StringComparison.OrdinalIgnoreCase)) name = "Systems";
                var mode = (ScanModeAsset.ScannerMode)Enum.Parse(typeof(ScanModeAsset.ScannerMode), name, true);
                if (mode == ScanModeAsset.ScannerMode.None) throw new FormatException("mode 'none': a shot does not turn the scanner off");
                list.Add((float.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture), mode));
            }
            return list;
        }

        internal static void SetScript(IEnumerable<(float at, ScanModeAsset.ScannerMode mode)> steps)
        {
            sSteps.Clear();
            sSteps.AddRange(steps);
            sSteps.Sort((a, b) => a.at.CompareTo(b.at));
            Restart();
        }

        internal static void ClearScript() { sSteps.Clear(); Restart(); }

        internal static void Restart() { sNext = 0; sWarnedOff = false; }

        // A shot's clock: each mode switch as its time comes.
        internal static void Tick(float clock)
        {
            while (sNext < sSteps.Count && clock >= sSteps[sNext].at)
            {
                var step = sSteps[sNext++];
                SetMode(step.mode, clock);
            }
        }

        // Every frame while the director camera is on: the scan range raised (again, if turning the scanner on set
        // the stock range back).
        internal static void Keep()
        {
            float want = Plugin.ScanRange.Value;
            var hs = HighlightService.Instance;
            if (want <= 0f || hs == null) return;
            if (Mathf.Approximately(hs.ScanRange, want)) return;
            sSavedRange = hs.ScanRange; sSavedBlur = hs.ScanRangeBlurryDistance;      // the stock range (turning the scanner on sets it)
            hs.SetScanRange(want, Mathf.Max(sSavedBlur, 10f));
            var sc = FindScanner();
            bool on = sc != null && sc.State == Scanner.ScannerState.Activated;
            if (on) sc!.State = Scanner.ScannerState.Activated;      // repaint at the new range (the game's own state post)
            Plugin.Log.LogInfo($"[Director] scan range {sSavedRange:0} m -> {want:0} m (fade {Mathf.Max(sSavedBlur, 10f):0} m){(on ? ", scanner on: highlights repainted" : ", scanner off")}.");
        }

        // The director camera going off: the stock range back.
        internal static void Leave()
        {
            ClearScript();
            var hs = HighlightService.Instance;
            if (hs == null || sSavedRange < 0f) return;
            hs.SetScanRange(sSavedRange, sSavedBlur);
            var sc = FindScanner();
            if (sc != null && sc.State == Scanner.ScannerState.Activated) sc.State = Scanner.ScannerState.Activated;
            Plugin.Log.LogInfo($"[Director] scan range back to {sSavedRange:0} m.");
            sSavedRange = -1f;
        }

        static Scanner? FindScanner()
        {
            if (sScanner == null && Time.unscaledTime >= sNextLook)
            {
                sNextLook = Time.unscaledTime + 1f;
                sScanner = UnityEngine.Object.FindObjectOfType<Scanner>();
            }
            return sScanner;
        }

        static void SetMode(ScanModeAsset.ScannerMode mode, float clock)
        {
            var sc = FindScanner();
            if (sc == null) { Plugin.Log.LogWarning($"[Director] scan {mode} at {clock:0.0} s: no scanner found."); return; }
            if (sc.State != Scanner.ScannerState.Activated)
            {
                if (!sWarnedOff) { sWarnedOff = true; Director.Say("the scanner is off: turn it on (D-pad up) before calling a scan shot."); }
                Plugin.Log.LogWarning($"[Director] scan {mode} at {clock:0.0} s: the scanner is off.");
                return;
            }
            var modes = sc.UnlockedModes;
            int index = -1;
            var have = new List<string>();
            for (int i = 0; i < modes.Length; i++)
            {
                if (modes[i] == null) continue;
                have.Add(modes[i].ModeType.ToString());
                if (modes[i].ModeType == mode) index = i;
            }
            if (index < 0 || fMode == null)
            {
                Plugin.Log.LogWarning($"[Director] scan {mode} at {clock:0.0} s: not unlocked on this scanner (unlocked: {string.Join(", ", have)}){(fMode == null ? "; the scanner's mode field was not found" : "")}.");
                return;
            }
            fMode.SetValue(sc, index);
            sc.State = Scanner.ScannerState.Activated;                  // posts the new mode: the highlights repaint
            (fModeChanged?.GetValue(sc) as UnityEngine.Events.UnityEvent)?.Invoke();
            Plugin.Log.LogInfo($"[Director] scan mode {mode} at {clock:0.0} s of the shot (range {HighlightService.Instance?.ScanRange:0} m).");
        }
    }
}
