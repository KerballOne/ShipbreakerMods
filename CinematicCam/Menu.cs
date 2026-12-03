using System.Collections.Generic;
using System.Linq;
using InControl;
using UnityEngine;

namespace CinematicCam
{
    // The shot list on screen: every shot of the script by name, with what to do for the chosen one.
    // Back + LB or J opens and closes it. Up / down: D-pad, arrow keys or the wheel. Choose: A, Enter or left click.
    // Close: B or right click. The free camera stands still while it is open.
    internal static class Menu
    {
        internal static bool Open { get; private set; }
        internal static int Index { get; private set; }
        internal static List<(int number, string title, string cue)> Shots => Script.List;

        internal static void Toggle()
        {
            if (Open) { Open = false; return; }
            if (Shots.Count == 0) { Director.Say($"no shots in {Script.FileName}.", bad: true); return; }
            Open = true;
            Index = Mathf.Max(0, Shots.FindIndex(s => s.number == Calls.Last));
        }

        internal static void Close() => Open = false;

        internal static void Tick()
        {
            int n = Shots.Count;
            if (n == 0) { Open = false; return; }
            if (Pad.Pressed(InputControlType.DPadDown) || Input.GetKeyDown(KeyCode.DownArrow) || Desk.Wheel < 0f) Index = (Index + 1) % n;
            if (Pad.Pressed(InputControlType.DPadUp) || Input.GetKeyDown(KeyCode.UpArrow) || Desk.Wheel > 0f) Index = (Index + n - 1) % n;
            if (Pad.Pressed(InputControlType.Action2) || Input.GetKeyDown(KeyCode.Mouse1)) { Open = false; return; }
            if (Pad.Pressed(InputControlType.Action1) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Mouse0))
            {
                Open = false;
                Script.Apply(Shots[Mathf.Clamp(Index, 0, n - 1)].number);
            }
        }
    }
}
