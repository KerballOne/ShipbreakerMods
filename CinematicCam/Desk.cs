using UnityEngine;

namespace CinematicCam
{
    // The free camera with mouse and keyboard, next to the controller (both work at any time):
    //   mouse           look          W A S D       move             Space / Left Ctrl   up / down
    //   wheel           zoom          Q / E         roll             Left Shift          speed step
    //   left click      keyframe      right click   undo (hold: clear the slot)
    //   R               level the horizon, reset the zoom            , / .               darker / brighter
    //   T               next shot type                               PlayKey (F10)       play (hold: arm), roll, stop
    //   Page Up / Down  next / previous slot                         + / -               path length
    //   L letterbox   M slow motion   N render slow   O overlay   H own suit   J shot list   K shake   B snap zoom
    // The suit's own actions are off in the free camera, so these keys do nothing else in the game there. While a shot
    // plays, PlayKey stops it and Ctrl + L M N H K B change the picture.
    internal static class Desk
    {
        static bool Down(KeyCode k) => Input.GetKeyDown(k);
        static bool Held(KeyCode k) => Input.GetKey(k);
        static bool Ctrl => Held(KeyCode.LeftControl) || Held(KeyCode.RightControl);
        static bool Alt => Held(KeyCode.LeftAlt) || Held(KeyCode.RightAlt);

        internal static Vector3 Move => new Vector3((Held(KeyCode.D) ? 1f : 0f) - (Held(KeyCode.A) ? 1f : 0f),
                                                    (Held(KeyCode.Space) ? 1f : 0f) - (Held(KeyCode.LeftControl) ? 1f : 0f),
                                                    (Held(KeyCode.W) ? 1f : 0f) - (Held(KeyCode.S) ? 1f : 0f));
        internal static float Roll => (Held(KeyCode.Q) ? 1f : 0f) - (Held(KeyCode.E) ? 1f : 0f);

        // how far the mouse moved this frame (x right, y up), in degrees at MouseSpeed 1
        internal static Vector2 Look => new Vector2(Axis("mouse x", "Mouse X"), Axis("mouse y", "Mouse Y")) * Plugin.MouseSpeed.Value;

        internal static float Wheel => Input.mouseScrollDelta.y;

        // a key, a mouse button or the mouse itself used this frame
        internal static bool InUse => Input.anyKeyDown || Look.sqrMagnitude > 0.05f || Wheel != 0f;

        // the game's input settings have one name or the other
        static float Axis(string name, string fallback)
        {
            try { return Input.GetAxisRaw(name); }
            catch (System.ArgumentException)
            {
                try { return Input.GetAxisRaw(fallback); } catch (System.ArgumentException) { return 0f; }
            }
        }

        internal static bool KeyframeDown => Down(KeyCode.Mouse0);
        internal static bool UndoDown => Down(KeyCode.Mouse1);
        internal static bool UndoHeld => Held(KeyCode.Mouse1);
        internal static bool UndoUp => Input.GetKeyUp(KeyCode.Mouse1);
        internal static bool SpeedDown => Down(KeyCode.LeftShift);
        internal static bool LevelDown => Down(KeyCode.R);
        internal static bool TypeDown => Down(KeyCode.T);
        internal static float Exposure => (Held(KeyCode.Period) ? 1f : 0f) - (Held(KeyCode.Comma) ? 1f : 0f);

        // Read with GetKeyDown and not as a BepInEx shortcut: a shortcut is ignored while any other key is held, and this
        // one has to stop a shot while you fly with the keyboard.
        internal static bool PlayDown => Plugin.PlayKey.Value != KeyCode.None && Down(Plugin.PlayKey.Value);
        internal static bool PlayHeld => Plugin.PlayKey.Value != KeyCode.None && Held(Plugin.PlayKey.Value);
        internal static bool PlayUp => Plugin.PlayKey.Value != KeyCode.None && Input.GetKeyUp(Plugin.PlayKey.Value);

        // The functions that change the picture: the letter alone in the free camera, with Ctrl while a shot plays (the
        // plain letters belong to the game then).
        static void Picture()
        {
            if (Down(KeyCode.L)) CinematicCam.Look.ToggleLetterbox();
            if (Down(KeyCode.M)) CinematicCam.Look.ToggleSlowMotion();
            if (Down(KeyCode.N)) CinematicCam.Look.ToggleRenderSlow();
            if (Down(KeyCode.H)) CinematicCam.Look.ToggleBody();
            if (Down(KeyCode.K)) Handheld.ToggleShake();
            if (Down(KeyCode.B)) Handheld.SnapIn();
        }

        internal static void ShotKeys() { if (Ctrl && !Alt) Picture(); }

        // The Back + button functions, on keys of their own (free camera only).
        internal static void Keys()
        {
            if (Ctrl || Alt) return;                    // Ctrl is "down" in the free camera, and other mods' combos
            Picture();
            if (Down(KeyCode.O)) Director.ToggleOverlay();
            if (Down(KeyCode.J)) Menu.Toggle();
            if (Down(KeyCode.PageUp)) Slots.Select(1);
            if (Down(KeyCode.PageDown)) Slots.Select(-1);
            if (Down(KeyCode.Equals) || Down(KeyCode.KeypadPlus)) Slots.SetSeconds(Slots.Seconds + 1f);
            if (Down(KeyCode.Minus) || Down(KeyCode.KeypadMinus)) Slots.SetSeconds(Slots.Seconds - 1f);
        }
    }
}
