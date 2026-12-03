using System.Text;
using InControl;

namespace CinematicCam
{
    // The Xbox controller, read straight from InControl (the game's own actions are switched off while the director
    // camera has the pad, see SuitActions).
    //
    // Read from EVERY device InControl has, not just the active one (Steam Input can show one pad as several
    // devices, and the active one may not carry every control), taking the strongest value. A stick axis is also read
    // from its four halves (LeftStickRight - LeftStickLeft ...), for devices whose profile only defines those.
    internal static class Pad
    {
        static float Raw(InputDevice d, InputControlType c)
        {
            var control = d.GetControl(c);
            return control == null ? 0f : control.Value;
        }

        static float Axis(InputDevice d, InputControlType c)
        {
            float v = Raw(d, c);
            if (v != 0f) return v;
            switch (c)
            {
                case InputControlType.LeftStickX: return Raw(d, InputControlType.LeftStickRight) - Raw(d, InputControlType.LeftStickLeft);
                case InputControlType.LeftStickY: return Raw(d, InputControlType.LeftStickUp) - Raw(d, InputControlType.LeftStickDown);
                case InputControlType.RightStickX: return Raw(d, InputControlType.RightStickRight) - Raw(d, InputControlType.RightStickLeft);
                case InputControlType.RightStickY: return Raw(d, InputControlType.RightStickUp) - Raw(d, InputControlType.RightStickDown);
            }
            return 0f;
        }

        internal static float Value(InputControlType c)
        {
            float best = 0f;
            foreach (var d in InputManager.Devices)
            {
                if (d == null) continue;
                float v = Axis(d, c);
                if (System.Math.Abs(v) > System.Math.Abs(best)) best = v;
            }
            var active = InputManager.ActiveDevice;
            if (active != null && !InputManager.Devices.Contains(active))
            {
                float v = Axis(active, c);
                if (System.Math.Abs(v) > System.Math.Abs(best)) best = v;
            }
            return best;
        }

        static bool Any(System.Func<InputControl, bool> test, InputControlType c)
        {
            foreach (var d in InputManager.Devices)
                if (d != null && d.GetControl(c) is { } control && test(control)) return true;
            var active = InputManager.ActiveDevice;
            return active != null && active.GetControl(c) is { } a && test(a);
        }

        internal static bool Held(InputControlType c) => Any(x => x.IsPressed, c);
        internal static bool Pressed(InputControlType c) => Any(x => x.WasPressed, c);
        internal static bool Released(InputControlType c) => Any(x => x.WasReleased, c);

        // The Back button goes by several names depending on the controller driver.
        internal static bool ViewHeld => Held(InputControlType.View) || Held(InputControlType.Back) ||
                                         Held(InputControlType.Select) || Held(InputControlType.Share);

        static readonly InputControlType[] Sticks = { InputControlType.LeftStickX, InputControlType.LeftStickY, InputControlType.RightStickX, InputControlType.RightStickY,
                                                      InputControlType.LeftTrigger, InputControlType.RightTrigger };
        static readonly InputControlType[] Buttons =
        {
            InputControlType.Action1, InputControlType.Action2, InputControlType.Action3, InputControlType.Action4, InputControlType.LeftBumper, InputControlType.RightBumper,
            InputControlType.LeftStickButton, InputControlType.RightStickButton, InputControlType.DPadUp, InputControlType.DPadDown, InputControlType.DPadLeft, InputControlType.DPadRight,
        };

        // any stick, trigger or button in use now
        internal static bool InUse
        {
            get
            {
                if (ViewHeld) return true;
                foreach (var c in Sticks) if (System.Math.Abs(Value(c)) > 0.25f) return true;
                foreach (var c in Buttons) if (Held(c)) return true;
                return false;
            }
        }

        internal static float Stick(InputControlType c)
        {
            float v = Value(c);
            return System.Math.Abs(v) < 0.12f ? 0f : v;      // dead zone, so a resting stick never drifts the camera
        }

        // Diagnostic (kept until free-camera movement is confirmed in game): every device and every way of reading
        // the controls the free camera uses.
        internal static string Describe()
        {
            var sb = new StringBuilder($"{InputManager.Devices.Count} device(s), active '{InputManager.ActiveDevice?.Name}' ({InputManager.ActiveDevice?.DeviceClass})");
            foreach (var d in InputManager.Devices)
            {
                if (d == null) continue;
                sb.Append($"\n    '{d.Name}' ({d.DeviceClass}, {d.DeviceStyle}, attached {d.IsAttached}, active {d == InputManager.ActiveDevice}):" +
                          $" LSX {Raw(d, InputControlType.LeftStickX):0.00} LSY {Raw(d, InputControlType.LeftStickY):0.00}" +
                          $" LS l/r/u/d {Raw(d, InputControlType.LeftStickLeft):0.00}/{Raw(d, InputControlType.LeftStickRight):0.00}/{Raw(d, InputControlType.LeftStickUp):0.00}/{Raw(d, InputControlType.LeftStickDown):0.00}" +
                          $" LeftStick prop ({d.LeftStick.X:0.00}, {d.LeftStick.Y:0.00})" +
                          $" RSX {Raw(d, InputControlType.RightStickX):0.00} RSY {Raw(d, InputControlType.RightStickY):0.00} RightStick prop ({d.RightStick.X:0.00}, {d.RightStick.Y:0.00})" +
                          $" LT {Raw(d, InputControlType.LeftTrigger):0.00} RT {Raw(d, InputControlType.RightTrigger):0.00}" +
                          $" LB {Raw(d, InputControlType.LeftBumper):0} RB {Raw(d, InputControlType.RightBumper):0}" +
                          $" A {Raw(d, InputControlType.Action1):0} B {Raw(d, InputControlType.Action2):0} X {Raw(d, InputControlType.Action3):0} Y {Raw(d, InputControlType.Action4):0}" +
                          $" LS3 {Raw(d, InputControlType.LeftStickButton):0} RS3 {Raw(d, InputControlType.RightStickButton):0}" +
                          $" View {Raw(d, InputControlType.View):0}/{Raw(d, InputControlType.Back):0}");
            }
            sb.Append($"\n    combined: LSX {Value(InputControlType.LeftStickX):0.00} LSY {Value(InputControlType.LeftStickY):0.00} RSX {Value(InputControlType.RightStickX):0.00} " +
                      $"RSY {Value(InputControlType.RightStickY):0.00} LT {Value(InputControlType.LeftTrigger):0.00} RT {Value(InputControlType.RightTrigger):0.00}");
            return sb.ToString();
        }
    }
}
