using UnityEngine;

namespace TheExpanse
{
    // Weapon control from the pilot's seat. The mode is picked on the weapon wheel (hold R / Y, as the suit's tool
    // wheel) or with 1-4:
    //   Helm     the flight controls as they are;
    //   PDC      the mouse aims the point defense cannons; the ship holds its attitude;
    //   Torpedo  the mouse aims; a torpedo is locked on the aim point when fired; the ship holds its attitude;
    //   Rail gun the flight controls stay; the gun fires along the ship's nose.
    // On the tow truck the four slots are Helm, Cutter (its arms' scalpel and saw), Grapple (its legs' grapplers) and PDC.
    internal enum WeaponMode { Helm, Pdc, Torpedo, RailGun, Cutter, Grapple }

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
                // the truck's cutter: the right mouse button is the saw's trigger, so only the pad's Look looks
                return Mode == WeaponMode.Cutter || Mode == WeaponMode.Grapple ? FlightControls.PadHeld(FlightAction.Look) : FlightControls.Held(FlightAction.Look);
            }
        }

        internal static bool Allowed => Plugin.Enabled.Value && Plugin.WeaponsEnabled.Value && FlightModel.Flying;

        // the mouse (and right stick) aim instead of turning the ship
        internal static bool Aiming => Allowed && (Mode == WeaponMode.Pdc || Mode == WeaponMode.Torpedo || Mode == WeaponMode.Cutter || Mode == WeaponMode.Grapple);

        // the thrusters hold the ship's attitude while aiming
        internal static bool HoldAttitude => Aiming;

        internal static readonly string[] Names = { "HELM", "PDC", "TORPEDO", "RAIL GUN", "CUTTER", "GRAPPLE" };
        internal static string ModeName => NameOf(Mode);
        // the tow truck's cutter mode: its arms point at the aim point (TowArms) and their cutters cut (TowCutter)
        internal static bool ArmsMode => Mode == WeaponMode.Cutter && TowTruck.Present;
        static string NameOf(WeaponMode mode) => Names[(int)mode];

        // Keys 1-4: the ship's weapons, or the truck's tools, in order.
        static readonly WeaponMode[] ShipKeys = { WeaponMode.Helm, WeaponMode.Pdc, WeaponMode.Torpedo, WeaponMode.RailGun };
        static readonly WeaponMode[] TruckKeys = { WeaponMode.Helm, WeaponMode.Cutter, WeaponMode.Grapple, WeaponMode.Pdc };
        internal static WeaponMode KeyMode(int key) => (TowTruck.Present ? TruckKeys : ShipKeys)[Mathf.Clamp(key, 0, 3)];
        // The wheel's four segments, clockwise from the top: rail gun (top), torpedoes (right), HELM (bottom), PDC (left), as the truck's.
        static readonly WeaponMode[] ShipSlots = { WeaponMode.RailGun, WeaponMode.Torpedo, WeaponMode.Helm, WeaponMode.Pdc };
        // the truck's as the suit's own wheel: the cutter and grapple where the suit has them, HELM at the bottom (the demo
        // charges' place), PDC on the left (the scanner's)
        static readonly WeaponMode[] TruckSlots = { WeaponMode.Cutter, WeaponMode.Grapple, WeaponMode.Helm, WeaponMode.Pdc };
        internal static WeaponMode SlotMode(int slot) => (TowTruck.Present ? TruckSlots : ShipSlots)[Mathf.Clamp(slot, 0, 3)];
        internal static int SlotOf(WeaponMode mode) => Mathf.Max(0, System.Array.IndexOf(TowTruck.Present ? TruckSlots : ShipSlots, mode));

        internal static void SetMode(WeaponMode mode, string how)
        {
            if (mode == Mode) return;
            // a weapon this ship doesn't have: not picked, "NO ..." shown a moment instead
            if (!Has(mode))
            {
                Notice = "NO " + NameOf(mode);
                NoticeUntil = Time.unscaledTime + 2f;
                Plugin.Log.LogInfo($"[Weapons] {NameOf(mode)} picked ({how}), but this ship has none.");
                return;
            }
            Mode = mode;
            FlightCamera.ToolView(mode);       // the tow truck's tools pick their view
            Plugin.Log.LogInfo($"[Weapons] mode {ModeName} ({how}).");
        }

        // Which weapons this ship has (found by their parts' names: the Tachi and the Gas Hauler have no rail gun).
        internal static bool Has(WeaponMode mode) => mode switch
        {
            WeaponMode.Pdc => Pdc.Turrets.Count > 0,
            WeaponMode.Torpedo => Torpedo.HasTubes,
            WeaponMode.Cutter => TowTruck.Present && TowArms.Ready,
            WeaponMode.Grapple => TowTruck.Present && TowGrapple.Ready,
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
            if (FlightControls.WasPressed(FlightAction.Helm)) SetMode(KeyMode(0), "its input");
            else if (FlightControls.WasPressed(FlightAction.Pdc)) SetMode(KeyMode(1), "its input");
            else if (FlightControls.WasPressed(FlightAction.Torpedo)) SetMode(KeyMode(2), "its input");
            else if (FlightControls.WasPressed(FlightAction.RailGun)) SetMode(KeyMode(3), "its input");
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
