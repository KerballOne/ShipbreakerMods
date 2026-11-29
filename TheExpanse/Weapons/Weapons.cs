using UnityEngine;

namespace TheExpanse
{
    // Weapon control from the pilot's seat. The mode is picked on the weapon wheel (hold R / Y, as the suit's tool
    // wheel) or with 1-4:
    //   Helm     the flight controls as they are;
    //   PDC      the mouse aims the point defense cannons; the ship holds its attitude;
    //   Torpedo  the mouse aims; a torpedo is locked on the aim point when fired; the ship holds its attitude;
    //   Rail gun the flight controls stay; the gun fires along the ship's nose.
    internal enum WeaponMode { Helm, Pdc, Torpedo, RailGun }

    internal static class Weapons
    {
        internal static WeaponMode Mode { get; private set; } = WeaponMode.Helm;

        // The left stick picked a slice on the wheel: it moves the ship again only once let go (back near the middle),
        // as standing up waits for Interact to be let go.
        internal static bool StickLatched { get; set; }

        // Holding View (or the right mouse button) looks around and zooms with the triggers: no firing then.
        internal static bool Looking
        {
            get
            {
                var pad = InControl.InputManager.ActiveDevice;
                return FlightControls.Held(FlightAction.Look);
            }
        }

        internal static bool Allowed => Plugin.Enabled.Value && Plugin.WeaponsEnabled.Value && FlightModel.Flying;

        // the mouse (and right stick) aim instead of turning the ship
        internal static bool Aiming => Allowed && (Mode == WeaponMode.Pdc || Mode == WeaponMode.Torpedo);

        // the thrusters hold the ship's attitude while aiming
        internal static bool HoldAttitude => Aiming;

        internal static readonly string[] Names = { "HELM", "PDC", "TORPEDO", "RAIL GUN" };
        internal static string ModeName => Names[(int)Mode];

        internal static void SetMode(WeaponMode mode, string how)
        {
            if (mode == Mode) return;
            // a weapon this ship doesn't have: not picked, "NO ..." shown a moment instead
            if (!Has(mode))
            {
                Notice = "NO " + Names[(int)mode];
                NoticeUntil = Time.unscaledTime + 2f;
                Plugin.Log.LogInfo($"[Weapons] {Names[(int)mode]} picked ({how}), but this ship has none.");
                return;
            }
            Mode = mode;
            Plugin.Log.LogInfo($"[Weapons] mode {ModeName} ({how}).");
        }

        // Which weapons this ship has (found by their parts' names: the Tachi and the Gas Hauler have no rail gun).
        internal static bool Has(WeaponMode mode) => mode switch
        {
            WeaponMode.Pdc => Pdc.Turrets.Count > 0,
            WeaponMode.Torpedo => Torpedo.HasTubes,
            WeaponMode.RailGun => RailGun.HasMuzzle,
            _ => true,
        };

        // A short message in place of the mode name (the HUD shows it while it lasts).
        internal static string Notice { get; private set; } = "";
        internal static float NoticeUntil { get; private set; }
        internal static bool ShowingNotice => Time.unscaledTime < NoticeUntil;

        internal static void Reset()
        {
            Mode = WeaponMode.Helm;
            WeaponWheel.Reset();
            WeaponMounts.Reset();
            Ammo.Reset();
            Pdc.Forget();
            PdcFire.Reset();
            RailGun.Reset();
            Torpedo.Reset();
            WeaponSounds.Reset();
        }

        // Every frame while seated (from FlightSeat.Tick, before the flight controls are read).
        internal static void Tick()
        {
            if (!Allowed)
            {
                WeaponWheel.Close(cancel: true);
                if (Mode != WeaponMode.Helm) SetMode(WeaponMode.Helm, "weapons off");
                return;
            }
            if (Pdc.Lost) WeaponMounts.Rescan();
            WeaponMounts.LogOnce();
            WeaponWheel.Tick();
            if (!WeaponWheel.Open) { Pdc.ReadAim(); PdcFire.ReadInput(); RailGun.ReadInput(); Torpedo.ReadInput(); }
            if (WeaponWheel.Open) return;
            // 1-4 as on the suit, not with Alt (setup mode's keys)
            if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) return;
            if (FlightControls.WasPressed(FlightAction.Helm)) SetMode(WeaponMode.Helm, "its input");
            else if (FlightControls.WasPressed(FlightAction.Pdc)) SetMode(WeaponMode.Pdc, "its input");
            else if (FlightControls.WasPressed(FlightAction.Torpedo)) SetMode(WeaponMode.Torpedo, "its input");
            else if (FlightControls.WasPressed(FlightAction.RailGun)) SetMode(WeaponMode.RailGun, "its input");
        }

        // Leaving the seat: back to the helm, wheel shut.
        internal static void Stand()
        {
            WeaponWheel.Close(cancel: true);
            if (Mode != WeaponMode.Helm) SetMode(WeaponMode.Helm, "left the seat");
        }

        // After the game's own UI has updated (LateUpdate).
        internal static void LateFrame() => WeaponWheel.LateFrame();

        // After the ship's frame is placed for this frame (LateUpdate, after FlightModel.LateFrame).
        internal static void ShipFrame()
        {
            Pdc.Frame();
            PdcFire.Frame();
            RailGun.Frame();
            Torpedo.Frame();
            WeaponSounds.Frame();
        }
    }
}
