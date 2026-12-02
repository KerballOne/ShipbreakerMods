using System.Collections.Generic;
using BBI.Unity.Game;
using HarmonyLib;
using InControl;
using UnityEngine;

namespace TheExpanse
{
    // Flight Control, step 1: sitting in one of the Corvette's command chairs (PRF_Command_Chair_A_Arm*).
    //   sit:   come within SitDistance of a chair and press Interact (F / X / Square);
    //   seated: the suit is held in the chair (it goes where the chair goes), every suit action is switched off except
    //           Interact and Pause, and the view goes outside the ship (FlightCamera);
    //   view:  V / D-pad right cycles outside, nose, seat;
    //   exit:  Interact again.
    // The flight controls themselves come later.
    internal static class FlightSeat
    {
        const string ChairPrefix = "PRF_Command_Chair_A_Arm";
        const float ExitGrace = 0.4f;           // after sitting, Interact is ignored this long (the same press sat you down)

        static readonly List<Transform> sChairs = new List<Transform>();
        static float sNextChairLook;
        static bool sChairsLogged;
        static int sChairTries;

        static Transform? sSeat;                // the chair sat in
        static float sSatAt;
        static Rigidbody? sBody;
        internal static Rigidbody? PlayerBody => FindBody() ? sBody : null;
        internal static Collider? PlayerCollider => sBodyCollider;

        // The seat on the ship's smoothed frame, while seated in a ship under way (not parked).
        internal static bool TrySeatPoint(out Vector3 point)
        {
            point = Vector3.zero;
            var frame = FlightModel.Frame;
            if (!Seated || frame == null || FlightModel.Parked) return false;
            point = frame.TransformPoint(sSeatLocalPosition);
            return true;
        }
        static Collider? sBodyCollider;
        static bool sColliderWasEnabled;
        static readonly Dictionary<PlayerAction, bool> sDisabled = new Dictionary<PlayerAction, bool>();
        static Transform? sNearest;             // the chair in reach, for the prompt

        static Vector3 sStandLocalPosition;     // where the player stood before sitting, in the ship's frame (or the chair's)
        static Quaternion sStandLocalRotation;
        static bool sStandOnFrame;
        static Vector3 sSeatLocalPosition;      // the seat in the ship's frame, while the flight model carries it
        static Quaternion sSeatLocalRotation;

        internal static bool Seated => sSeat != null;
        internal static Transform? Seat => sSeat;

        // Every command chair found (the flight model carries the ones not on a body of the ship along with it).
        internal static IEnumerable<Transform> Chairs => sChairs;

        static bool Allowed => Plugin.Enabled.Value && Plugin.FlightControl.Value && (PartSeparation.CustomShip || ShipSetup.Seats.Count > 0);

        // When the ship finished spawning (ShipAllSpawnWrapperEvent Complete), -1 while a level loads.
        internal static float ShipSpawnedAt = -1f;

        internal static void Reset()
        {
            ShipSpawnedAt = -1f;
            if (Seated) Stand("level change");
            if (sGiveBackPending) GiveSuitBack();
            FlightModel.Reset();
            sChairs.Clear();
            sChairsLogged = false;
            sChairTries = 0;
            sNextChairLook = 0f;
            sNearest = null;
            sBody = null;
            sBodyCollider = null;
        }

        static bool sGiveBackPending;
        static float sNextSeatNote;

        static void GiveSuitBack()
        {
            sGiveBackPending = false;
            Main.EventSystem.Post(ForceEquipEvent.GetEvent(ForceEquipEvent.EquipState.Equip));
            // each action's held state is cleared as it comes back: one held when the seat took it (the Interact press
            // that sat the player down is also the grapple's push) would otherwise come back "released" and fire
            foreach (var pair in sDisabled)
                if (pair.Key != null) { pair.Key.ClearInputState(); pair.Key.Enabled = pair.Value; }
            sDisabled.Clear();
        }

        static bool InteractHeld(LynxControls controls)
        {
            if (controls.GetInputIsPressed(GameplayActions.GameplayActionSet.Interact)) return true;
            var pad = InputManager.ActiveDevice;
            return FlightControls.Value(FlightAction.StandUp) > 0.5f;
        }

        // Every frame (Update).
        internal static void Tick()
        {
            if (sGiveBackPending)
            {
                var c = LynxControls.Instance;
                if (c != null && InteractHeld(c)) { KeepActionsOff(); return; }
                GiveSuitBack();
            }
            if (!Allowed) { if (Seated) Stand("Flight Control turned off"); sNearest = null; return; }
            ShipSystems.Tick(Seated);
            var controls = LynxControls.Instance;
            if (controls == null || !FindBody()) return;

            if (Seated)
            {
                if (sSeat == null || !sSeat.gameObject.activeInHierarchy) { Stand("the chair is gone"); return; }
                KeepActionsOff();
                if (Time.unscaledTime > sSatAt + ExitGrace && controls.GetInputWasPressed(GameplayActions.GameplayActionSet.Interact))
                {
                    Stand("Interact");
                    return;
                }
                if (ViewTogglePressed()) FlightCamera.CycleView();
                try { Weapons.Tick(); }
                catch (System.Exception ex) { Plugin.Log.LogError("[Weapons] " + ex); }
                FlightModel.ReadInput();
                return;
            }

            FindChairs();
            // towing, for finding the truck's seat: how far it is, every 3 s while within 40 m
            if (TowTruck.Present && Plugin.TowingLog.Value && Time.unscaledTime >= sNextSeatNote && sChairs.Count > 0 && sChairs[0] != null)
            {
                sNextSeatNote = Time.unscaledTime + 3f;
                float d = Vector3.Distance(sBody!.position, sChairs[0].position);
                if (d < 40f) Plugin.Log.LogInfo($"[Towing] you are {d:0.0} m from the truck's seat at {sChairs[0].position} (you at {sBody.position}); " +
                                                $"{sChairs.Count} seat(s), sit within {Mathf.Max(Plugin.FlightSitDistance.Value, Plugin.TowingSitDistance.Value):0.0} m.");
            }
            sNearest = NearestChair(sBody!.position, Mathf.Max(0.5f, TowTruck.Present ? Mathf.Max(Plugin.FlightSitDistance.Value, Plugin.TowingSitDistance.Value) : Plugin.FlightSitDistance.Value));
            if (sNearest != null && controls.GetInputWasPressed(GameplayActions.GameplayActionSet.Interact)) { Sit(sNearest); return; }
            // for testing: straight into the nearest seat, however far (F4), every time it is pressed on foot
            if (Plugin.QuickSit.Value && QuickSitPressed())
            {
                // not while the level is still loading: the ship's bodies, the suit's controls and HUD aren't all
                // there yet (sitting then left suit HUD pieces behind and the weapons on a half-built ship)
                if (ShipSpawnedAt < 0f || Time.unscaledTime - ShipSpawnedAt < 3f)
                {
                    Plugin.Log.LogInfo("[Flight] quick sit: the ship is still loading; try again in a few seconds.");
                    return;
                }
                if (sChairs.Count == 0) { sNextChairLook = 0f; sChairTries = 0; FindChairs(); }
                var chair = NearestChair(sBody.position, float.MaxValue);
                if (chair != null)
                {
                    Plugin.Log.LogInfo($"[Flight] quick sit: into '{chair.name}', {Vector3.Distance(sBody.position, chair.position):0} m away.");
                    Sit(chair);
                }
                else Plugin.Log.LogInfo("[Flight] quick sit: no seat found on this ship.");
            }
        }

        // Every physics step: the suit stays in the chair.
        internal static void FixedTick()
        {
            FlightModel.FixedStep();
            if (!Seated || sBody == null || sSeat == null) return;
            CurrentSeatPose(out var position, out var rotation);
            sBody.rotation = rotation;
            if (FlightModel.Frame != null)
            {
                // the frame is already where the ship will be after this step: arrive there with it
                if ((position - sBody.position).sqrMagnitude > 1f) sBody.position = position - FlightModel.PointVelocity(position) * Time.fixedDeltaTime;
                sBody.velocity = (position - sBody.position) / Time.fixedDeltaTime;
                sBody.angularVelocity = Vector3.zero;
                return;
            }
            sBody.position = position;
            var chairBody = sSeat.GetComponentInParent<Rigidbody>();
            sBody.velocity = chairBody != null ? chairBody.GetPointVelocity(position) : Vector3.zero;
            sBody.angularVelocity = chairBody != null ? chairBody.angularVelocity : Vector3.zero;
        }

        // A command chair in reach (FlightHud shows the prompt).
        internal static bool NearChair => !Seated && sNearest != null && Allowed;

        // ---- sitting -----------------------------------------------------------------------------------------------

        static void Sit(Transform chair)
        {
            // where the player stood, to put them back there on standing up
            var stoodAt = sBody != null ? sBody.position : chair.position;
            var stoodFacing = sBody != null ? sBody.rotation : chair.rotation;
            sSeat = chair;
            sSatAt = Time.unscaledTime;
            WeaponSounds.Seated();
            if (sBodyCollider != null) { sColliderWasEnabled = sBodyCollider.enabled; sBodyCollider.enabled = false; }
            sDisabled.Clear();
            KeepActionsOff();
            // put the tool away the way the game does for its own scenes; it comes back on standing up
            Main.EventSystem.Post(ForceEquipEvent.GetEvent(ForceEquipEvent.EquipState.Unequip));
            // a ship at rest whose drives were set up since the last sitting: its flight starts over along them
            if (chair.name == SetupSeatName) FlightModel.DropStaleAxis();
            // where the player stood, in the ship's frame as it is now: sitting may move the ship (a parked ship catches up
            // to where the flight has it), and the player stood up 1.2 km from it after that
            var frameBefore = FlightModel.Frame;
            var stoodLocal = frameBefore != null ? frameBefore.InverseTransformPoint(stoodAt) : Vector3.zero;
            var stoodLocalRotation = frameBefore != null ? Quaternion.Inverse(frameBefore.rotation) * stoodFacing : Quaternion.identity;
            FlightCamera.Begin(chair);
            FlightModel.Begin(chair);
            ShipSystems.Report(FlightModel.ShipBodies());
            FlightCamera.UseFrame(FlightModel.Frame);
            var frame = FlightModel.Frame;
            if (frame != null)
            {
                SeatPose(chair, out var seatPosition, out var seatRotation);
                sSeatLocalPosition = frame.InverseTransformPoint(seatPosition);
                sSeatLocalRotation = Quaternion.Inverse(frame.rotation) * seatRotation;
            }
            // kept in the ship's frame (it goes where the ship goes), or the chair's if the ship is not carried
            var keep = frame != null ? frame : chair;
            if (frameBefore != null && frame == frameBefore)
            {
                sStandLocalPosition = stoodLocal;
                sStandLocalRotation = stoodLocalRotation;
            }
            else
            {
                sStandLocalPosition = keep.InverseTransformPoint(stoodAt);
                sStandLocalRotation = Quaternion.Inverse(keep.rotation) * stoodFacing;
            }
            sStandOnFrame = frame != null;
            Plugin.Log.LogInfo($"[Flight] seated in '{Path(chair)}' at {chair.position}; chair axes fwd {chair.forward} up {chair.up}; " +
                               $"{sDisabled.Count} suit action(s) switched off.");
        }

        static void Stand(string why)
        {
            var chair = sSeat;
            WeaponSounds.Stood();
            Weapons.Stand();
            // the flight model first: leaving the controls parks the ship, which may move it (onto the parking sphere),
            // and the player is stood up where the ship is after that (it was left 15 km behind the parked ship)
            FlightModel.End();
            // where the seat is now: on the ship's frame if it has been flown (the chair itself may not have moved)
            // back where the player stood before sitting down (on the ship, wherever it has gone since)
            var outPosition = Vector3.zero; var outRotation = Quaternion.identity;
            var keep = sStandOnFrame ? FlightModel.Frame : chair;
            if (keep != null)
            {
                outPosition = keep.TransformPoint(sStandLocalPosition);
                outRotation = keep.rotation * sStandLocalRotation;
            }
            else if (chair != null)
            {
                CurrentSeatPose(out outPosition, out outRotation);
                outPosition += outRotation * Vector3.forward * 0.6f;
            }
            sSeat = null;
            FlightCamera.End();
            // the suit's actions and tool come back once the Interact button that stood the player up is let go: it is
            // also the grapple's push, and the held press fired it on the way out
            sGiveBackPending = true;
            if (sBodyCollider != null) sBodyCollider.enabled = sColliderWasEnabled;
            if (sBody != null && chair != null)
            {
                // step out in front of the seat, moving with the ship
                sBody.position = outPosition;
                sBody.rotation = outRotation;
                if (FlightModel.Frame != null) sBody.velocity = FlightModel.PointVelocity(outPosition);
            }
            Plugin.Log.LogInfo($"[Flight] left the seat ({why}).");
        }

        // Every gameplay action off but Interact and Pause; remembered so they go back exactly as they were. Checked
        // every frame because the game turns actions on and off itself.
        static void KeepActionsOff()
        {
            var set = LynxControls.Instance?.TryGetLoadedActionSet(LynxControls.PlayerActionSetTypes.GameplayActions);
            if (set == null) return;
            string interact = GameplayActions.GameplayActionSet.Interact.ToString();
            string pause = GameplayActions.GameplayActionSet.Pause.ToString();
            foreach (var action in set.Actions)
            {
                if (action == null || action.Name == interact || action.Name == pause) continue;
                if (WeaponWheel.KeepsOn(action.Name)) continue;     // the weapon wheel's mouse / stick, while it is open
                // the truck's GRAPPLE mode: the suit grapple's own inputs on again, as they were before sitting down
                if (TowGrapple.KeepsOn(action.Name) || FlightScanner.KeepsOn(action.Name))
                {
                    if (!action.Enabled && sDisabled.TryGetValue(action, out bool was) && was) action.Enabled = true;
                    continue;
                }
                if (!sDisabled.ContainsKey(action)) { sDisabled[action] = action.Enabled; action.ClearInputState(); }
                if (action.Enabled) action.Enabled = false;
            }
        }

        // The key only (both stick clicks are the flight's brake).
        static bool QuickSitPressed()
        {
            if (!Plugin.QuickSitKey.Value.IsDown()) return false;
            Plugin.Log.LogInfo($"[Flight] quick sit: by the key {Plugin.QuickSitKey.Value}.");
            return true;
        }

        static bool ViewTogglePressed()
        {
            return FlightControls.WasPressed(FlightAction.ChangeView);
        }

        // ---- where -------------------------------------------------------------------------------------------------

        static bool FindBody()
        {
            if (sBody != null) return true;
            var player = Object.FindObjectOfType<Player>();
            if (player == null) return false;
            sBody = Traverse.Create(player).Field("mPlayerRigidbody").GetValue<Rigidbody>() ?? player.GetComponent<Rigidbody>();
            sBodyCollider = player.PlayerCollider;
            return sBody != null;
        }

        static void FindChairs()
        {
            // seats set up for this ship (ships.json) replace the command chairs found by name
            if (ShipSetup.Seats.Count > 0)
            {
                if (sChairs.Count != ShipSetup.Seats.Count || sChairs.Exists(c => c == null || c.name != SetupSeatName))
                {
                    sChairs.Clear();
                    sChairs.AddRange(ShipSetup.Seats);
                }
                return;
            }
            if (sChairs.Exists(c => c != null && c.name == SetupSeatName)) sChairs.Clear();
            if (Time.unscaledTime < sNextChairLook) return;
            sNextChairLook = Time.unscaledTime + 5f;
            sChairs.RemoveAll(c => c == null);
            if (sChairs.Count > 0) return;
            // a search of every object in the scene (a hitch): a ship with no command chairs is given up on after three
            // tries, 5 s apart
            if (++sChairTries > 3) return;
            foreach (var t in Object.FindObjectsOfType<Transform>())
                if (t != null && t.name.StartsWith(ChairPrefix, System.StringComparison.Ordinal)
                    && (t.parent == null || !t.parent.name.StartsWith(ChairPrefix, System.StringComparison.Ordinal)))
                    sChairs.Add(t);
            if (!sChairsLogged && sChairs.Count > 0)
            {
                sChairsLogged = true;
                Plugin.Log.LogInfo($"[Flight] {sChairs.Count} command chair(s): " + string.Join("; ", sChairs.ConvertAll(c => $"{Path(c)} at {c.position}")));
            }
        }

        static Transform? NearestChair(Vector3 from, float within)
        {
            Transform? best = null;
            float bestDistance = within * within;
            foreach (var chair in sChairs)
            {
                if (chair == null || !chair.gameObject.activeInHierarchy) continue;
                SeatPose(chair, out var seat, out _);
                float d = (seat - from).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = chair; }
            }
            return best;
        }

        // The seat point and the way the suit faces, from the chair: [Flight] SeatOffset in the chair's own axes and
        // SeatYaw turning it about the chair's up.
        const string SetupSeatName = "TheExpanse_Seat";

        static void SeatPose(Transform chair, out Vector3 position, out Quaternion rotation)
        {
            // a seat set up for the ship is the pose itself
            if (chair.name == SetupSeatName) { position = chair.position; rotation = chair.rotation; return; }
            position = chair.TransformPoint(Plugin.FlightSeatOffset.Value);
            rotation = chair.rotation * Quaternion.Euler(0f, Plugin.FlightSeatYaw.Value, 0f);
        }

        static void CurrentSeatPose(out Vector3 position, out Quaternion rotation)
        {
            var frame = FlightModel.Frame;
            if (frame == null) { SeatPose(sSeat!, out position, out rotation); return; }
            position = frame.TransformPoint(sSeatLocalPosition);
            rotation = frame.rotation * sSeatLocalRotation;
        }

        static Vector3 SeatForward() => Quaternion.Euler(0f, Plugin.FlightSeatYaw.Value, 0f) * Vector3.forward;

        static string Path(Transform t)
        {
            var names = new List<string>();
            for (int i = 0; t != null && i < 4; t = t.parent, i++) names.Add(t.name);
            names.Reverse();
            return string.Join("/", names);
        }
    }
}
