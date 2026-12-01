using System;
using System.Collections.Generic;
using System.Linq;
using BBI.Unity.Game;
using BepInEx.Configuration;
using InControl;
using UnityEngine;
using ConfigKey = BBI.Unity.Game.LynxConfigurableControlOptions.ConfigKey;

namespace TheExpanse
{
    // Every input Flight Control and the weapons read from the pilot's seat, rebindable in the game's own Controls screen
    // (the FLIGHT category, FlightControlsMenu). Each action has three slots, as the stock rows: a key, a second key and a
    // pad input. A slot holds the game's own input names (LynxConfigurableControlOptions.ConfigKey: keys, mouse buttons and
    // wheel, pad buttons, triggers and stick directions), so the rows show the game's key and button pictures. A slot may
    // also list alternatives with '|' (any of them) and chords with '+' (all held), for the defaults; the menu binds one.
    //
    // Saved in the settings file, [Flight Controls], one line per action: key, second key, pad.
    internal enum FlightAction
    {
        ThrustForward, ThrustBack, ThrustLeft, ThrustRight, ThrustUp, ThrustDown,
        PitchUp, PitchDown, YawLeft, YawRight, RollLeft, RollRight, Brake, BrakeTogether,
        ThrottleUp, ThrottleDown, FullThrottle, CutThrottle, HoldAttitude, FlipAndBurn,
        Look, ChangeView, StandUp,
        Fire, WeaponWheel, Helm, Pdc, Torpedo, RailGun,
        FireLeft, SawTurn, GrappleRelease,
    }

    internal static class FlightControls
    {
        internal const int Slots = 3;                      // key, second key, pad
        internal const int PadSlot = 2;

        internal sealed class Action
        {
            public FlightAction Id;
            public string Name = "";
            public string[] Defaults = new string[Slots];
            public ConfigEntry<string>? Entry;
            // parsed slots: alternatives of chords of inputs
            public ConfigKey[][][] Parsed = new ConfigKey[Slots][][];
            public string ParsedFrom = "\u0000";
            public bool Held, WasHeld, Blocked;     // Blocked: held through a pause, not counted until let go
        }

        static readonly Action[] sActions =
        {
            Def(FlightAction.ThrustForward, "Thrust Forward", "W", "None", "LeftStickUp"),
            Def(FlightAction.ThrustBack, "Thrust Back", "S", "None", "LeftStickDown"),
            Def(FlightAction.ThrustLeft, "Thrust Left", "A", "None", "LeftStickLeft"),
            Def(FlightAction.ThrustRight, "Thrust Right", "D", "None", "LeftStickRight"),
            Def(FlightAction.ThrustUp, "Thrust Up", "Space", "None", "Action1"),
            Def(FlightAction.ThrustDown, "Thrust Down", "C", "LeftShift", "Action2"),
            Def(FlightAction.PitchUp, "Pitch Up", "None", "None", "RightStickUp"),
            Def(FlightAction.PitchDown, "Pitch Down", "None", "None", "RightStickDown"),
            Def(FlightAction.YawLeft, "Yaw Left", "None", "None", "RightStickLeft"),
            Def(FlightAction.YawRight, "Yaw Right", "None", "None", "RightStickRight"),
            Def(FlightAction.RollLeft, "Roll Left", "Q", "None", "LeftStickButton"),
            Def(FlightAction.RollRight, "Roll Right", "E", "None", "RightStickButton"),
            Def(FlightAction.Brake, "Brake", "LeftControl", "Q", "LeftStickButton"),
            // set, it pairs with the same slot of the row above: both held together brake (Q + E, L3 + R3: the rolls' own inputs, the suit's defaults)
            Def(FlightAction.BrakeTogether, "Brake (Simultaneous Button Only)", "None", "E", "RightStickButton"),
            Def(FlightAction.ThrottleUp, "Throttle Up", "PositiveScrollWheel", "None", "RightTrigger"),
            Def(FlightAction.ThrottleDown, "Throttle Down", "NegativeScrollWheel", "None", "LeftTrigger"),
            Def(FlightAction.FullThrottle, "Full Throttle", "Z", "None", "NoneGamepad"),
            Def(FlightAction.CutThrottle, "Cut Throttle", "X", "None", "DPadDown"),
            // Helm mode only (G and the D-pad's left turn the truck's saw in cutter mode); T and the D-pad's up are the suit's scanner
            Def(FlightAction.HoldAttitude, "Hold Attitude (Helm)", "G", "None", "DPadLeft"),
            // not in the truck's tool modes (B / LB lets go of the grapple there)
            Def(FlightAction.FlipAndBurn, "Flip and Burn", "B", "None", "LeftBumper"),
            Def(FlightAction.Look, "Look Around (Hold)", "RightButton", "None", "GenericBack"),
            // the right bumper (the D-pad's right is the tow truck saw's turn, as the suit cutter's mode button is there)
            Def(FlightAction.ChangeView, "Change View", "V", "None", "RightBumper"),
            Def(FlightAction.StandUp, "Stand Up", "F", "None", "Action3"),
            Def(FlightAction.Fire, "Fire", "LeftButton", "None", "RightTrigger"),
            Def(FlightAction.WeaponWheel, "Weapon Wheel (Hold)", "R", "None", "Action4"),
            Def(FlightAction.Helm, "Helm", "Key1", "None", "NoneGamepad"),
            Def(FlightAction.Pdc, "PDC", "Key2", "None", "NoneGamepad"),
            Def(FlightAction.Torpedo, "Torpedo", "Key3", "None", "NoneGamepad"),
            Def(FlightAction.RailGun, "Rail Gun", "Key4", "None", "NoneGamepad"),
            // the tow truck's cutter mode, as the suit's cutter: Fire cuts with the cutter in use; this turns the saw's cut
            // (the suit's Rotate Angle: the right mouse button and LT)
            Def(FlightAction.FireLeft, "Rotate Saw (Tow Truck)", "RightButton", "None", "LeftTrigger"),
            // and this swaps between the scalpel (right arm) and the saw (left arm): the suit's Mode Swap is the D-pad's
            // right and V (V is Change View here: G, Hold Attitude's, which works at the helm only)
            Def(FlightAction.SawTurn, "Cutter Mode Swap (Tow Truck)", "G", "None", "DPadRight"),
            // the tow truck's grapple mode: lets go of what the grapplers hold (both bumpers are free while seated)
            Def(FlightAction.GrappleRelease, "Grapple Release (Tow Truck)", "B", "None", "LeftBumper"),
        };

        static Action Def(FlightAction id, string name, string key, string alt, string pad) =>
            new Action { Id = id, Name = name, Defaults = new[] { key, alt, pad } };

        internal static IReadOnlyList<Action> Actions => sActions;
        internal static Action Get(FlightAction id) => sActions[(int)id];

        internal static void Bind(ConfigFile config)
        {
            foreach (var a in sActions)
                a.Entry = config.Bind("Flight Controls", a.Id.ToString(), string.Join(", ", a.Defaults),
                    $"{a.Name}: key, second key, pad (the game's input names; also set in Options > Controls > FLIGHT). " +
                    "None for none; '|' between alternatives, '+' for inputs held together.");
            InvertFlightEntry = config.Bind("Flight Controls", "InvertFlight", InvertDefault,
                "Up and down reversed for pitching the ship: On, Off, or Game (as the game's own Invert Y; " +
                "also set in Options > Controls, Invert Flight).");
            InvertAimEntry = config.Bind("Flight Controls", "InvertAim", InvertDefault,
                "Up and down reversed for aiming the PDCs: On, Off, or Game (as the game's own Invert Y; " +
                "also set in Options > Controls, Invert Aim).");
            // lines still at an earlier test build's default take today's (the pad slot holds one button, as the menu
            // sets it, so the old "LB or L3" defaults went)
            foreach (var (id, old) in sOldDefaults)
            {
                var entry = Get(id).Entry;
                if (entry != null && entry.Value.Replace(" ", "") == old) entry.Value = string.Join(", ", Get(id).Defaults);
            }
        }

        // ---- invert flight and aim: On, Off, or Game (the game's own Invert Y, the default) -------------------------------

        internal static ConfigEntry<string>? InvertFlightEntry, InvertAimEntry;
        internal const string InvertDefault = "Game";
        internal static bool InvertFlight => ResolveInvert(InvertFlightEntry?.Value);
        internal static bool InvertAim => ResolveInvert(InvertAimEntry?.Value);

        internal static bool ResolveInvert(string? value)
        {
            var v = (value ?? "").Trim();
            if (v.Equals("On", StringComparison.OrdinalIgnoreCase) || v.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
            if (v.Equals("Off", StringComparison.OrdinalIgnoreCase) || v.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
            try { return LynxControlsUserOptions.InvertYAxis; } catch { return false; }
        }

        static readonly (FlightAction, string)[] sOldDefaults =
        {
            // the pad's look was InControl's "Command" (any small menu button, Start too); now the Back button alone
            (FlightAction.Look, "RightButton,None,CommandGamepad"),
            (FlightAction.RollLeft, "Q,None,LeftBumper|LeftStickButton"),
            (FlightAction.RollRight, "E,None,RightBumper|RightStickButton"),
            (FlightAction.Brake, "LeftControl,None,NoneGamepad"),
            (FlightAction.Brake, "LeftControl,Q,LeftBumper|LeftStickButton"),
            (FlightAction.BrakeTogether, "None,E,RightBumper|RightStickButton"),
            (FlightAction.Brake, "LeftControl,Q,LeftStickButton"),
            (FlightAction.BrakeTogether, "None,E,RightStickButton"),
            (FlightAction.RollLeft, "Q,None,LeftBumper"),
            (FlightAction.RollRight, "E,None,RightBumper"),
            (FlightAction.Brake, "LeftControl,Q,LeftBumper"),
            (FlightAction.BrakeTogether, "None,E,RightBumper"),
            (FlightAction.ChangeView, "V,None,DPadRight"),
            (FlightAction.HoldAttitude, "T,None,DPadUp"),
            (FlightAction.HoldAttitude, "B,None,LeftBumper"),
            (FlightAction.FlipAndBurn, "G,None,DPadLeft"),
        };

        // ---- the slots as text ----------------------------------------------------------------------------------------

        internal static string[] SplitSlots(string text)
        {
            var parts = (text ?? "").Split(',').Select(s => s.Trim()).ToList();
            while (parts.Count < Slots) parts.Add("None");
            return parts.Take(Slots).ToArray();
        }

        internal static string JoinSlots(string[] slots) => string.Join(", ", slots);

        static ConfigKey[][] ParseSlot(string text, int slot)
        {
            var alternatives = new List<ConfigKey[]>();
            foreach (var alt in text.Split('|'))
            {
                var chord = new List<ConfigKey>();
                foreach (var name in alt.Split('+'))
                {
                    var n = name.Trim();
                    if (n.Length == 0) continue;
                    if (!Enum.TryParse(n, true, out ConfigKey key))
                    {
                        Plugin.Log.LogWarning($"[Controls] unknown input '{n}' in [Flight Controls] (left out).");
                        continue;
                    }
                    if (IsNone(key)) continue;
                    chord.Add(key);
                }
                if (chord.Count > 0) alternatives.Add(chord.ToArray());
            }
            return alternatives.ToArray();
        }

        static void Parse(Action a)
        {
            string text = a.Entry != null ? a.Entry.Value : string.Join(", ", a.Defaults);
            if (text == a.ParsedFrom) return;
            a.ParsedFrom = text;
            var slots = SplitSlots(text);
            for (int i = 0; i < Slots; i++) a.Parsed[i] = ParseSlot(slots[i], i);
        }

        internal static bool IsNone(ConfigKey key) => key == ConfigKey.None || key == ConfigKey.NoneMouse || key == ConfigKey.NoneGamepad;
        internal static bool IsPad(ConfigKey key) => (int)key >= (int)ConfigKey.NoneGamepad;
        internal static bool IsWheel(ConfigKey key) => key == ConfigKey.PositiveScrollWheel || key == ConfigKey.NegativeScrollWheel;

        // ---- reading ---------------------------------------------------------------------------------------------------

        static readonly Dictionary<ConfigKey, BindingSource> sSources = new Dictionary<ConfigKey, BindingSource>();

        static BindingSource? Source(ConfigKey key)
        {
            if (IsNone(key)) return null;
            if (sSources.TryGetValue(key, out var s)) return s;
            int k = (int)key;
            if (k < (int)ConfigKey.NoneMouse) s = new KeyBindingSource((Key)k);
            else if (k < (int)ConfigKey.NoneGamepad) s = new MouseBindingSource((Mouse)(k - (int)ConfigKey.NoneMouse));
            else s = null;
            if (s != null) sSources[key] = s;
            return s;
        }

        // One input's value now, 0..1 (a stick direction or trigger as far as it is pushed, a wheel as far as it turned).
        internal static float InputValue(ConfigKey key, InputDevice? pad)
        {
            if (IsNone(key)) return 0f;
            try
            {
                if (IsPad(key))
                {
                    if (pad == null) return 0f;
                    switch (key)
                    {
                        case ConfigKey.LeftStickUp: return Mathf.Max(0f, pad.LeftStickY.Value);
                        case ConfigKey.LeftStickDown: return Mathf.Max(0f, -pad.LeftStickY.Value);
                        case ConfigKey.LeftStickRight: return Mathf.Max(0f, pad.LeftStickX.Value);
                        case ConfigKey.LeftStickLeft: return Mathf.Max(0f, -pad.LeftStickX.Value);
                        case ConfigKey.RightStickUp: return Mathf.Max(0f, pad.RightStickY.Value);
                        case ConfigKey.RightStickDown: return Mathf.Max(0f, -pad.RightStickY.Value);
                        case ConfigKey.RightStickRight: return Mathf.Max(0f, pad.RightStickX.Value);
                        case ConfigKey.RightStickLeft: return Mathf.Max(0f, -pad.RightStickX.Value);
                        case ConfigKey.CommandGamepad: return pad.CommandIsPressed ? 1f : 0f;
                        // the game's own "back" (its name for the small left menu button): Back, View, Select or Share on this pad
                        case ConfigKey.GenericBack:
                            return Mathf.Max(Mathf.Max(Mathf.Abs(pad.GetControl(InputControlType.Back).Value), Mathf.Abs(pad.GetControl(InputControlType.View).Value)),
                                             Mathf.Max(Mathf.Abs(pad.GetControl(InputControlType.Select).Value), Mathf.Abs(pad.GetControl(InputControlType.Share).Value)));
                    }
                    return Mathf.Abs(pad.GetControl((InputControlType)((int)key - (int)ConfigKey.NoneGamepad)).Value);
                }
                var source = Source(key);
                return source != null ? source.GetValue(pad) : 0f;
            }
            catch { return 0f; }
        }

        static float SlotValue(ConfigKey[][] slot, InputDevice? pad, bool wheels, bool others)
        {
            float best = 0f;
            foreach (var chord in slot)
            {
                bool wheel = chord.Length == 1 && IsWheel(chord[0]);
                if (wheel ? !wheels : !others) continue;
                if (Taken(chord)) continue;
                float v = 1f;
                foreach (var key in chord) v = Mathf.Min(v, InputValue(key, pad));
                best = Mathf.Max(best, v);
            }
            return best;
        }

        static float Read(FlightAction id, bool keys, bool pad, bool wheels = true, bool others = true)
        {
            var a = Get(id);
            if (Suppressed) return 0f;
            Parse(a);
            var device = InputManager.ActiveDevice;
            float best = 0f;
            if (id == FlightAction.Brake) Parse(Get(FlightAction.BrakeTogether));
            for (int i = 0; i < Slots; i++)
            {
                if (i == PadSlot ? !pad : !keys) continue;
                best = Mathf.Max(best, id == FlightAction.Brake ? BrakeSlot(i, device)
                                     : id == FlightAction.BrakeTogether ? 0f
                                     : SlotValue(a.Parsed[i], device, wheels, others));
            }
            return best;
        }

        // The brake's slot: alone if the row under it (Simultaneous Button Only) has nothing in the same slot; otherwise
        // only both held together, alternative by alternative (LB / L3 over RB / R3: LB + RB or L3 + R3).
        static float BrakeSlot(int slot, InputDevice? pad)
        {
            var own = Get(FlightAction.Brake).Parsed[slot];
            var with = Get(FlightAction.BrakeTogether).Parsed[slot];
            if (with.Length == 0) return SlotValue(own, pad, false, true);
            float best = 0f;
            for (int i = 0; i < own.Length; i++)
            {
                var partner = with[Math.Min(i, with.Length - 1)];
                if (Taken(own[i]) || Taken(partner)) continue;
                best = Mathf.Max(best, Mathf.Min(ChordValue(own[i], pad), ChordValue(partner, pad)));
            }
            return best;
        }

        static float ChordValue(ConfigKey[] chord, InputDevice? pad)
        {
            float v = 1f;
            foreach (var key in chord) v = Mathf.Min(v, InputValue(key, pad));
            return v;
        }

        // An input the suit's scanner has while seated (FlightScanner): no flight action reads it.
        static bool Taken(ConfigKey[] chord)
        {
            foreach (var key in chord) if (FlightScanner.Takes(key)) return true;
            return false;
        }

        // Every frame, before anything reads them: the held state of each action, for WasPressed.
        // Paused (the pause menu and anything else not in play): no flight input at all, and none for a moment after, so
        // the button that closes the menu does nothing in flight. Held buttons count as held, so letting one go and
        // pressing it again is needed for a press.
        internal static bool Suppressed => GameSession.CurrentGameState != GameSession.GameState.Gameplay || Time.unscaledTime < sPlayAgainAt;
        static float sPlayAgainAt;

        internal static void Frame()
        {
            if (GameSession.CurrentGameState != GameSession.GameState.Gameplay) sPlayAgainAt = Time.unscaledTime + 0.2f;
            if (FlightControlsMenu.Listening) { foreach (var a in sActions) a.WasHeld = a.Held = true; return; }
            if (Suppressed) { foreach (var a in sActions) { a.WasHeld = a.Held = false; a.Blocked = true; } return; }
            foreach (var a in sActions)
            {
                a.WasHeld = a.Held;
                bool held = Read(a.Id, true, true, wheels: false) > 0.5f;
                if (a.Blocked) { if (!held) a.Blocked = false; held = false; }
                a.Held = held;
            }
        }

        internal static float Value(FlightAction id) => Read(id, true, true, wheels: false);
        internal static float KeyValue(FlightAction id) => Read(id, true, false, wheels: false);
        internal static float PadValue(FlightAction id) => Read(id, false, true, wheels: false);
        internal static bool Held(FlightAction id) => Get(id).Held;
        internal static bool KeyHeld(FlightAction id) => Read(id, true, false, wheels: false) > 0.5f;
        internal static bool PadHeld(FlightAction id) => Read(id, false, true, wheels: false) > 0.5f;
        internal static bool WasPressed(FlightAction id) { var a = Get(id); return a.Held && !a.WasHeld; }
        // a mouse wheel bound to the action turned this frame
        internal static bool WheelTurned(FlightAction id) => Read(id, true, true, wheels: true, others: false) > 0.01f;

        // ---- names, for the HUD -------------------------------------------------------------------------------------------

        internal static string Label(FlightAction id, bool pad)
        {
            var a = Get(id);
            Parse(a);
            for (int i = 0; i < Slots; i++)
            {
                if ((i == PadSlot) != pad) continue;
                if (a.Parsed[i].Length > 0) return string.Join(" / ", a.Parsed[i].Select(c => string.Join("+", c.Select(InputName)))).ToUpperInvariant();
            }
            return "UNBOUND";
        }

        // The first input (or chord) bound to an action: the pad's slot, or the first keyboard/mouse slot that has one.
        internal static ConfigKey[]? FirstChord(FlightAction id, bool pad)
        {
            var a = Get(id);
            Parse(a);
            for (int i = 0; i < Slots; i++)
                if ((i == PadSlot) == pad && a.Parsed[i].Length > 0) return a.Parsed[i][0];
            return null;
        }

        internal static string InputName(ConfigKey key)
        {
            switch (key)
            {
                case ConfigKey.LeftButton: return "Left Mouse";
                case ConfigKey.RightButton: return "Right Mouse";
                case ConfigKey.MiddleButton: return "Middle Mouse";
                case ConfigKey.PositiveScrollWheel: return "Wheel Up";
                case ConfigKey.NegativeScrollWheel: return "Wheel Down";
                case ConfigKey.Action1: return "A";
                case ConfigKey.Action2: return "B";
                case ConfigKey.Action3: return "X";
                case ConfigKey.Action4: return "Y";
                case ConfigKey.LeftBumper: return "LB";
                case ConfigKey.RightBumper: return "RB";
                case ConfigKey.LeftTrigger: return "LT";
                case ConfigKey.RightTrigger: return "RT";
                case ConfigKey.LeftStickButton: return "L3";
                case ConfigKey.RightStickButton: return "R3";
                case ConfigKey.CommandGamepad: return "Back / Start";
                case ConfigKey.GenericBack: return "Back";
                case ConfigKey.DPadUp: return "D-pad Up";
                case ConfigKey.DPadDown: return "D-pad Down";
                case ConfigKey.DPadLeft: return "D-pad Left";
                case ConfigKey.DPadRight: return "D-pad Right";
            }
            var name = key.ToString();
            if (name.StartsWith("Key") && name.Length == 4) return name.Substring(3);
            return name;
        }
    }
}
