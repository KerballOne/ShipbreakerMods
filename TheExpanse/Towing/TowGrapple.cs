using System.Collections.Generic;
using System.Reflection;
using BBI.Unity.Core.Utility;
using BBI.Unity.Game;
using BBI.Unity.Game.Data;
using BBI.Unity.Game.Utilities;
using Carbon.Audio;
using HarmonyLib;
using Unity.Entities;
using UnityEngine;

namespace TheExpanse
{
    // The tow truck's grapple is the suit's own grapple (GrapplingHook and its LaserRope), run as in stock. In GRAPPLE mode
    // at the truck's controls the suit has its grapple out and the stock grapple inputs are live (GrappleFire, Retract
    // Beam); the rest of stock play is unchanged: what moves and how fast, by weight; momentum; a load let go keeps going;
    // a hull too heavy pulls you to it. Only these are changed while you sit in the truck:
    //   aim:        the grapple's screen raycast (GrappleRaycastSystem) is cast from the truck's leg grapplers toward the
    //               aim cursor, not from the helmet;
    //   the line:   drawn from the left leg's grapple gun (and a copy from the right leg's, drawn only);
    //   the weight: the suit's weight in the grapple's mass sharing (RigidbodyUtils.MassRatio) is the truck's
    //               ([Towing] TruckTonnes), the most it can move ([Towing] GrappleLimitTonnes) the grapple's mass range,
    //               and the rope's pull on the suit (held in its seat) goes to the truck instead (FlightModel.Kick);
    //   holding:    the grapple holds until Grapple Release (LB / B) rather than while the trigger is held, and through the
    //               other modes; no push; the grapple is not let go when what it holds leaves the screen.
    internal static class TowGrapple
    {
        static readonly FieldInfo? fRope = AccessTools.Field(typeof(GrapplingHook), "m_GrapplingRope");
        static readonly FieldInfo? fBarrel = AccessTools.Field(typeof(GrapplingHook), "m_GrapplingGunBarrel");
        static readonly FieldInfo? fInstance = AccessTools.Field(typeof(LaserRope), "mRopeInstance");
        static readonly FieldInfo? fLevel = AccessTools.Field(typeof(LaserRope), "mCurrentRopeLevel");
        static readonly FieldInfo? fLineParent = AccessTools.Field(typeof(LaserRope), "mLineRendererParent");
        static readonly MethodInfo? mVisuals = AccessTools.Method(typeof(LaserRope), "HandleRopeVisuals");
        static readonly PropertyInfo? pForceMode = AccessTools.Property(typeof(LaserRope), "PositionForceMode");
        static readonly MethodInfo? mCalculate = AccessTools.Method(typeof(RigidbodyUtils), "CalculateMassRatio");

        static GrapplingHook? sSuit;
        // where the suit's grapple would snap its crosshair (its reticle point), for the HUD's log
        internal static Vector3? HookPoint => sSuit != null && sSuit.HitTransform != null ? sSuit.ReticleObjectPosition : (Vector3?)null;
        static LaserRope? sSuitRope;
        static LaserRope? sCopy;                  // the right leg's line, drawn only
        static bool sEquipped, sOffsetSet;
        static readonly FieldInfo? fState = AccessTools.Field(typeof(LaserRope), "mRopeState");
        static readonly FieldInfo? fSpring = AccessTools.Field(typeof(LaserRope), "m_RopeSpringStrength");
        static readonly FieldInfo? fStretch = AccessTools.Field(typeof(LaserRope), "m_RopeStretchLength");
        static RangeDefinition? sRange;

        // the stock grapple inputs kept on while seated in GRAPPLE mode (FlightSeat switches the others off)
        static readonly string[] Inputs = { GameplayActions.GameplayActionSet.GrappleFire.ToString(), GameplayActions.GameplayActionSet.RetractionModifier.ToString() };

        static bool Piloting => TowTruck.Piloting;
        internal static bool InMode => Piloting && Weapons.Allowed && Weapons.Mode == WeaponMode.Grapple;

        internal static bool Ready => TowTools.LeftGrapple != null || TowTools.RightGrapple != null;
        // the body on the grapple beam, if any
        internal static Rigidbody? HeldBody => Holding ? sSuit!.GrappledRigidbody : null;
        internal static bool Holding => sSuitRope != null && sSuitRope.IsInitialized && sSuit != null && sSuit.GrappledRigidbody != null;
        internal static float LoadTonnes => Holding ? sSuit!.GrappledRigidbody.mass / 1000f : 0f;
        // what is held can't be moved at all (kinematic: the bay's fixtures, a hull over the limit)
        internal static bool HeldFixed => Holding && sSuit!.GrappledRigidbody.isKinematic;
        internal static Vector3 HeldPoint => Holding ? sSuitRope!.EndPoint : Vector3.zero;
        internal static string Status { get; private set; } = "";
        internal static float StatusUntil { get; private set; }
        internal static float Taut => Holding ? 1f : 0f;
        internal static string State => !Holding ? "" : sSuit!.GrappledMassRatio >= 1f ? "PULLING THE TRUCK" : "HELD";

        internal static bool KeepsOn(string action) => InMode && !WeaponWheel.Open && !Weapons.Looking && System.Array.IndexOf(Inputs, action) >= 0;

        internal static void Reset()
        {
            Restore();
            sFreed.Clear();
            sParked = null; sKeep = false;
            if (sCopy != null)
            {
                if (fLineParent?.GetValue(sCopy) is GameObject parent && parent != null) Object.Destroy(parent);
                Object.Destroy(sCopy.gameObject);
            }
            if (sParkLine != null)
            {
                if (fLineParent?.GetValue(sParkLine) is GameObject parent && parent != null) Object.Destroy(parent);
                Object.Destroy(sParkLine.gameObject);
            }
            sCopy = null; sParkLine = null; sCopyBody = sParkLineBody = null; sSuit = null; sSuitRope = null; sEquipped = false;
        }

        static bool Find()
        {
            if (sSuit != null && sSuitRope != null) return true;
            sSuit = Object.FindObjectOfType<GrapplingHook>();
            sSuitRope = sSuit != null ? fRope?.GetValue(sSuit) as LaserRope : null;
            return sSuit != null && sSuitRope != null;
        }

        // the line back on the suit's own gun
        static void Restore()
        {
            if (sOffsetSet && sSuit != null && sSuitRope != null && fBarrel?.GetValue(sSuit) is Transform barrel) sSuitRope.SetStartAnchorVisualOffsetTransform(barrel);
            sOffsetSet = false;
        }

        // ---- what the beam can move: only the piece it holds -----------------------------------------------------------------

        // The towed ship stays as stock (its big pieces fixed: bumping them does nothing). The piece the grapple hooks, if
        // under the truck's limit ([Towing] GrappleLimitTonnes), is made a free body just before the beam takes it (the
        // Kinematic tag off its parts and itself), so the beam moves it by its weight. Let go, it drifts on; once nearly
        // still for SettleSeconds it is fixed again as it was.
        sealed class Freed { internal readonly List<Entity> Untagged = new List<Entity>(); internal float StillSince = -1f; }
        static readonly Dictionary<Rigidbody, Freed> sFreed = new Dictionary<Rigidbody, Freed>();
        const float SettleSeconds = 3f, SettleSpeed = 0.05f, SettleSpin = 0.01f;

        static bool IsTowed(Rigidbody body)
        {
            if (body == null || body == TowTruck.Body) return false;
            var part = body.GetComponentInChildren<StructurePart>();
            return part != null && FlightModel.IsShipPart(part);
        }

        // true: it is free now (made free, or was already)
        static bool Free(Rigidbody body, string why)
        {
            if (body == null) return false;
            if (!body.isKinematic) return true;
            float limit = Mathf.Max(1f, Plugin.TowingGrappleLimit.Value) * 1000f;
            if (body.mass >= limit || !IsTowed(body)) return false;
            var world = World.DefaultGameObjectInjectionWorld;
            var freed = new Freed();
            if (world != null)
            {
                var em = world.EntityManager;
                foreach (var part in body.GetComponentsInChildren<StructurePart>())
                {
                    var e = part.Entity;
                    if (e != Entity.Null && em.Exists(e) && em.HasComponent<Kinematic>(e)) { em.RemoveComponent<Kinematic>(e); freed.Untagged.Add(e); }
                }
                var blueprint = body.GetComponent<EntityBlueprintComponent>();
                if (blueprint != null && EntityBlueprintComponent.IsValid(blueprint) && em.Exists(blueprint.Entity) && em.HasComponent<Kinematic>(blueprint.Entity))
                { em.RemoveComponent<Kinematic>(blueprint.Entity); freed.Untagged.Add(blueprint.Entity); }
            }
            body.isKinematic = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.velocity = Vector3.zero; body.angularVelocity = Vector3.zero;
            if (sFreed.TryGetValue(body, out var before)) freed.Untagged.AddRange(before.Untagged);
            sFreed[body] = freed;
            Plugin.Log.LogInfo($"[Towing] grapple: '{body.name}' ({body.mass / 1000f:N1} t) made free to move ({why}; Kinematic tag off {freed.Untagged.Count} part(s) and body).");
            return true;
        }

        static void Fix(Rigidbody body, Freed freed, string why)
        {
            var world = World.DefaultGameObjectInjectionWorld;
            if (world != null)
            {
                var em = world.EntityManager;
                foreach (var e in freed.Untagged) if (em.Exists(e) && !em.HasComponent<Kinematic>(e)) em.AddComponent<Kinematic>(e);
            }
            if (body != null)
            {
                body.velocity = Vector3.zero; body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
                Plugin.Log.LogInfo($"[Towing] grapple: '{body.name}' fixed again ({why}).");
            }
        }

        // Every frame: pieces let go fixed again once settled; the one held kept free (a cut can hand the beam a new body).
        static readonly List<Rigidbody> sSettled = new List<Rigidbody>();

        static void Settle()
        {
            var held = Holding ? sSuit!.GrappledRigidbody : null;
            if (held != null && held.isKinematic && Piloting && Free(held, "the beam's piece came back fixed")) Remass();
            sSettled.Clear();
            foreach (var kv in sFreed)
            {
                var body = kv.Key;
                if (body == null) { sSettled.Add(body!); continue; }
                if (body == held) { kv.Value.StillSince = -1f; continue; }
                if (body.isKinematic) { sSettled.Add(body); continue; }
                if (body.velocity.magnitude > SettleSpeed || body.angularVelocity.magnitude > SettleSpin) { kv.Value.StillSince = -1f; continue; }
                if (kv.Value.StillSince < 0f) kv.Value.StillSince = Time.time;
                else if (Time.time - kv.Value.StillSince >= SettleSeconds) { Fix(body, kv.Value, "settled after being let go"); sSettled.Add(body); }
            }
            foreach (var b in sSettled) sFreed.Remove(b);
        }

        static readonly MethodInfo? mRemass = AccessTools.Method(typeof(GrapplingHook), "CalculateMassRatioAndSetRopeData");
        static void Remass() { try { if (sSuit != null) mRemass?.Invoke(sSuit, null); } catch { } }

        // the piece hooked made free just before the beam takes it (stock then shares the pull by its weight)
        [HarmonyPatch(typeof(GrapplingHook), "SetHookPoint")]
        static class FreeOnHook
        {
            static void Prefix(Rigidbody attachedRigidbody)
            {
                if (Piloting && attachedRigidbody != null) Free(attachedRigidbody, "hooked");
            }
        }


        internal static void Tick()
        {
            Settle();
            if (!Piloting)
            {
                // leaving the seat with a load on the beam: the load stops with the truck (which parks) and waits; the beam
                // is taken up again from the legs when you sit back down (ParkTow / Rehook)
                if (sOffsetSet && Holding) ParkTow();
                sKeep = false;
                if (sOffsetSet) Restore();
                sEquipped = false;
                return;
            }
            if (!Find()) return;
            sKeep = Holding;
            Rehook();
            // the line from the left leg's grapple gun while in the truck
            if (!sOffsetSet && TowTools.LeftGrapple != null) { sSuitRope!.SetStartAnchorVisualOffsetTransform(TowTools.LeftGrapple); sOffsetSet = true; }
            if (InMode && !sEquipped)
            {
                // the suit's grapple out (seated, the tool was put away); it stays out through the other modes, so a hold lasts
                Main.EventSystem.Post(ForceEquipEvent.EquipSpecificEquipment(EquipmentController.Equipment.GrappleHook));
                // and taken out of its holster: with the grapple already the tool picked, the line above changes nothing
                Main.EventSystem.Post(ForceEquipEvent.GetEvent(ForceEquipEvent.EquipState.Equip));
                sEquipped = true;
                Plugin.Log.LogInfo("[Towing] grapple: the suit's grapple out, worked from the truck's legs.");
            }
            // safety: a load thrown off at runaway speed is let go and stopped (it went 10 million km once)
            if (Holding && sSuit!.GrappledRigidbody.velocity.magnitude > RunawaySpeed)
            {
                var body = sSuit.GrappledRigidbody;
                Plugin.Log.LogWarning($"[Towing] grapple beam: '{body.name}' running away at {body.velocity.magnitude:0} m/s: let go and stopped.");
                sSuit.OnGrappleReleased();
                body.velocity = Vector3.zero; body.angularVelocity = Vector3.zero;
                return;
            }
            if (Holding && InMode && FlightControls.WasPressed(FlightAction.GrappleRelease))
            {
                sSuit!.OnGrappleReleased();
                Note("RELEASED");
                Plugin.Log.LogInfo("[Towing] grapple let go (Grapple Release).");
            }
        }

        static void Note(string text) { Status = text; StatusUntil = Time.unscaledTime + 3f; }

        // ---- a tow kept while you are out of the seat --------------------------------------------------------------------

        // Holding a load as you stand up: the stock grapple would let go the moment you are out (its trigger is not held)
        // and the suit would then be the beam's end. Instead the load is stopped (the truck parks) and held still where it
        // is, and the beam let go; sitting back down, the grapple takes it up again from the legs at the same point.
        sealed class ParkedTow
        {
            internal Rigidbody Body = null!; internal StructurePart? Part; internal Vector3 LocalPoint; internal float Since;
            internal Vector3 TruckPosition; internal Quaternion TruckRotation;      // the load's pose in the truck's frame
            internal bool MadeKinematic;                                            // a free piece held kinematic here
            internal bool Ride;                                                     // moved with the truck (it was free: towed)
        }
        static ParkedTow? sParked;
        const float RehookDelay = 0.5f;
        static bool sKeep;              // a hold while seated: not let go in the frame you stand up
        static readonly MethodInfo? mSetHookPoint = AccessTools.Method(typeof(GrapplingHook), "SetHookPoint");

        static void ParkTow()
        {
            var body = sSuit!.GrappledRigidbody;
            var part = sSuit.GrappledStructurePart;
            var point = HeldPoint;
            sSilentUntil = Time.unscaledTime + 0.5f;            // not heard (its line is still drawn: Frame)
            sSuit.OnGrappleReleased();
            if (body == null) return;
            sParked = new ParkedTow { Body = body, Part = part, LocalPoint = body.transform.InverseTransformPoint(point) };
            // it rides with the truck, where it is now against it, while the truck slows to a stop and parks (stopped dead in
            // space, the truck coasted on away from it and the beam stretched to breaking on the way back)
            var truck = TowTruck.Transform;
            if (truck != null)
            {
                sParked.TruckPosition = truck.InverseTransformPoint(body.position);
                sParked.TruckRotation = Quaternion.Inverse(truck.rotation) * body.rotation;
            }
            if (!body.isKinematic)
            {
                sParked.Ride = true;
                body.velocity = Vector3.zero; body.angularVelocity = Vector3.zero;
                if (sFreed.TryGetValue(body, out var freed)) { Fix(body, freed, "riding with the truck while you are out of the seat"); sFreed.Remove(body); }
                else { body.isKinematic = true; sParked.MadeKinematic = true; }
            }
            Plugin.Log.LogInfo($"[Towing] grapple: out of the seat while towing '{body.name}': it rides with the truck as it parks; taken up again when you sit back down " +
                               $"(rides {sParked.Ride}, made kinematic here {sParked.MadeKinematic}, {sParked.TruckPosition.magnitude:0.0} m from the truck's middle).");
        }

        static void Rehook()
        {
            if (sParked == null) return;
            var p = sParked;
            if (p.Body == null) { sParked = null; Plugin.Log.LogInfo("[Towing] grapple: the parked tow is gone."); return; }
            if (p.Since <= 0f) p.Since = Time.unscaledTime;
            // not in the first half second back: the suit's body jumps with the truck as it catches up, and the beam reads
            // that jump as a huge speed for a step (the load was flung a kilometer ahead): it keeps riding with the truck
            if (Time.unscaledTime - p.Since < RehookDelay) return;
            // the suit's grapple out first (the hook is the grapple's own)
            var equipment = Object.FindObjectOfType<EquipmentController>();
            if (equipment == null || equipment.CurrentEquipment != EquipmentController.Equipment.GrappleHook)
            {
                if (!sEquipped)
                {
                    Main.EventSystem.Post(ForceEquipEvent.EquipSpecificEquipment(EquipmentController.Equipment.GrappleHook));
                    Main.EventSystem.Post(ForceEquipEvent.GetEvent(ForceEquipEvent.EquipState.Equip));
                    sEquipped = true;
                }
                if (Time.unscaledTime - p.Since > 3f) { sParked = null; Plugin.Log.LogWarning("[Towing] grapple: the parked tow could not be taken up again (the grapple did not come out)."); }
                return;
            }
            if (sSuitRope!.IsInitialized || mSetHookPoint == null) { if (p.MadeKinematic) p.Body.isKinematic = false; sParked = null; return; }
            // the truck, parked while you were out, catches up with where its flight has gone on to as you sit down (it
            // jumps ahead, hundreds of meters): the load put back where it was against it, moving with it
            var truck = TowTruck.Transform;
            if (p.Ride && truck != null)
            {
                var at = truck.TransformPoint(p.TruckPosition);
                var turn = truck.rotation * p.TruckRotation;
                float moved = Vector3.Distance(p.Body.position, at);
                p.Body.transform.SetPositionAndRotation(at, turn);
                p.Body.position = at; p.Body.rotation = turn;
                if (moved > 0.5f) Plugin.Log.LogInfo($"[Towing] grapple: the parked tow moved {moved:0} m with the truck as it caught up.");
            }
            if (p.MadeKinematic) p.Body.isKinematic = false;
            var point = p.Body.transform.TransformPoint(p.LocalPoint);
            sSilentUntil = Time.unscaledTime + 0.5f;            // taken up again quietly (its line was drawn all along)
            try { mSetHookPoint.Invoke(sSuit, new object?[] { point, p.Body, p.Part }); }
            catch (System.Exception e) { Plugin.Log.LogWarning($"[Towing] grapple: taking the parked tow up again failed: {e.InnerException?.Message ?? e.Message}"); }
            // and under way with it again
            if (p.Ride && !p.Body.isKinematic) p.Body.velocity = FlightModel.PointVelocity(p.Body.worldCenterOfMass);
            Plugin.Log.LogInfo($"[Towing] grapple: back in the seat; the tow of '{p.Body.name}' taken up again ({(Holding ? "holding" : "not holding")}).");
            sParked = null;
        }

        // the suit's grapple taken out again by GRAPPLE mode (after the scanner put it away)
        internal static void ReEquip() => sEquipped = false;

        // Every frame (LateUpdate): the legs hang toward the point held; the right leg's line drawn.
        internal static void Frame()
        {
            bool holding = Piloting && Holding;
            // a parked tow (out of the seat, or the first moments back in it): its beams still drawn, from both legs
            bool parked = !holding && sParked != null && sParked.Body != null;
            var point = holding ? HeldPoint : parked ? sParked!.Body.transform.TransformPoint(sParked.LocalPoint) : Vector3.zero;
            foreach (var limb in TowArms.Limbs)
                if (limb.Kind == TowArms.Kind.Leg) limb.PullTo = holding || parked ? point : (Vector3?)null;
            var body = holding ? sSuit!.GrappledRigidbody : parked ? sParked!.Body : null;
            var part = holding ? sSuit!.GrappledStructurePart : parked ? sParked!.Part : null;
            var normal = holding ? sSuit!.GrappledRigidbodyNormal : Vector3.up;
            Draw(ref sCopy, ref sCopyBody, TowTools.RightGrapple, body, part, point, normal);
            Draw(ref sParkLine, ref sParkLineBody, parked ? TowTools.LeftGrapple : null, body, part, point, normal);
        }

        static LaserRope? sParkLine;                    // the left leg's line while the tow is parked (the suit's beam is off)
        static Rigidbody? sCopyBody, sParkLineBody;

        // A drawn-only line from a leg's grapple gun to the point held on a body (none: taken away).
        static void Draw(ref LaserRope? line, ref Rigidbody? on, Transform? leg, Rigidbody? body, StructurePart? part, Vector3 point, Vector3 normal)
        {
            if (line != null && line.IsInitialized && (leg == null || body == null || body != on))
            {
                sSilentUntil = Time.unscaledTime + 0.25f;
                line.ReleaseRope(LaserRope.RopeReleaseType.LetGo);
            }
            if (leg == null || body == null || TowTruck.Body == null) return;
            if (line == null) line = MakeCopy();
            if (line == null || mVisuals == null) return;
            if (!line.IsInitialized)
            {
                line.SetStartAnchorVisualOffsetTransform(leg);
                var muzzle = leg.position;
                sSilentUntil = Time.unscaledTime + 0.25f;
                if (!line.InitializeRope(TowTruck.Body, body, null, part, muzzle, point, false, false,
                                         new RangeDefinition(0f, 1f), (point - muzzle).normalized, normal)) return;
                on = body;
            }
            try { mVisuals.Invoke(line, null); } catch { }
        }

        // Quiet: the beam taken down and put up again around standing up and sitting down is not heard (the game's grapple
        // sounds are left out for a moment then).
        static float sSilentUntil;

        [HarmonyPatch(typeof(MasterSFXEvent), nameof(MasterSFXEvent.GetEvent))]
        static class Quiet
        {
            static void Prefix(ref WwiseShortID eventID) { if (Time.unscaledTime < sSilentUntil) eventID = WwiseShortID.Invalid; }
        }

        // The right leg's line: a copy of the suit's rope (its settings and look), its own physics off (drawn only).
        static LaserRope? MakeCopy()
        {
            if (sSuitRope == null) return null;
            var go = new GameObject("TheExpanse_TowRopeRight");
            go.SetActive(false);
            var rope = go.AddComponent<LaserRope>();
            for (var t = typeof(LaserRope); t != null && t != typeof(MonoBehaviour); t = t.BaseType)
                foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (f.IsNotSerialized || f.IsInitOnly) continue;
                    if (!f.IsPublic && f.GetCustomAttribute<SerializeField>() == null) continue;
                    try { f.SetValue(rope, f.GetValue(sSuitRope)); } catch { }
                }
            go.SetActive(true);
            rope.enabled = false;
            if (fInstance?.GetValue(sSuitRope) is List<GrappleLineSettingsAsset> lines && lines != null)
                rope.SetRopesInstance(lines, fLevel?.GetValue(sSuitRope) is int level ? level : 0);
            return rope;
        }

        static float TruckMass => Mathf.Max(1f, Plugin.TowingTruckMass.Value) * 1000f;

        // The truck's drive and thrusters while it tows: its weight over its and the load's together, never under 10%.
        // (A hull the beam can't move, kinematic, is not towed: the beam pulls the truck to it as stock.)
        internal static float AccelFactor
        {
            get
            {
                if (!Piloting || !Holding) return 1f;
                var load = sSuit!.GrappledRigidbody;
                if (load == null || load.isKinematic) return 1f;
                return Mathf.Max(MinAccel, TruckMass / (TruckMass + load.mass));
            }
        }
        const float MinAccel = 0.1f;

        // ---- the changes to stock, while seated in the truck ----------------------------------------------------------------

        // aim: the grapple's raycast from the leg grapplers toward the aim cursor
        [HarmonyPatch(typeof(RaycastSystem), "OnUpdate")]
        static class AimFromLegs
        {
            static void Prefix(RaycastSystem __instance, out (bool moved, Vector3 position, Quaternion rotation) __state)
            {
                __state = default;
                if (!(__instance is GrappleRaycastSystem) || !InMode) return;
                var camera = LynxCameraController.MainCamera;
                var l = TowTools.LeftGrapple; var r = TowTools.RightGrapple;
                if (camera == null || (l == null && r == null)) return;
                var from = l != null && r != null ? (l.position + r.position) * 0.5f : (l ?? r)!.position;
                var dir = Pdc.AimPoint - from;
                if (dir.sqrMagnitude < 1e-4f) return;
                var t = camera.transform;
                __state = (true, t.position, t.rotation);
                t.SetPositionAndRotation(from, Quaternion.LookRotation(dir, TowTruck.Transform != null ? TowTruck.Transform.up : Vector3.up));
            }

            static void Postfix((bool moved, Vector3 position, Quaternion rotation) __state)
            {
                if (!__state.moved) return;
                var camera = LynxCameraController.MainCamera;
                if (camera != null) camera.transform.SetPositionAndRotation(__state.position, __state.rotation);
            }
        }

        // the weight: the truck's, not the suit's
        [HarmonyPatch(typeof(RigidbodyUtils), nameof(RigidbodyUtils.MassRatio))]
        static class TruckWeight
        {
            static bool Prefix(Rigidbody m1, Rigidbody m2, ref float forceRatio1, ref float forceRatio2, RangeDefinition relevantM1MassRange)
            {
                var suit = FlightSeat.PlayerBody;
                if (!Piloting || suit == null || mCalculate == null || m1 == null || m2 == null || (m1 != suit && m2 != suit)) return true;
                float mass1 = m1 == suit ? TruckMass : m1.mass, mass2 = m2 == suit ? TruckMass : m2.mass;
                bool k1 = m1 != suit && m1.isKinematic, k2 = m2 != suit && m2.isKinematic;
                var args = new object?[] { mass1, mass2, k1, k2, 0f, 0f, relevantM1MassRange };
                mCalculate.Invoke(null, args);
                forceRatio1 = (float)args[4]!; forceRatio2 = (float)args[5]!;
                return false;
            }
        }

        // the most it can move: [Towing] GrappleLimitTonnes
        [HarmonyPatch(typeof(GrapplingHookBuffableData), nameof(GrapplingHookBuffableData.GrappledMassRange), MethodType.Getter)]
        static class TruckLimit
        {
            static void Postfix(ref RangeDefinition __result)
            {
                if (__result == null) return;
                if (__result != sRange) sStockMax = __result.Max;      // the suit's own (its upgrades), for the beam's strength
                if (!Piloting) return;
                float max = Mathf.Max(1f, Plugin.TowingGrappleLimit.Value) * 1000f;
                if (sRange == null || sRange.Min != __result.Min || sRange.Max != max) sRange = new RangeDefinition(__result.Min, max);
                __result = sRange;
            }
        }

        // holding: until Grapple Release, not while the trigger is held
        [HarmonyPatch(typeof(GrapplingHookBuffableData), nameof(GrapplingHookBuffableData.GrappleButtonToggle), MethodType.Getter)]
        static class HoldUntilRelease
        {
            static void Postfix(ref bool __result) { if (Piloting || sKeep) __result = true; }
        }

        // what it holds may be off the screen (behind the truck, from the outside view): not let go for that
        [HarmonyPatch(typeof(GrapplingHook), "CheckIfObjectInBounds")]
        static class KeepOffScreen
        {
            static bool Prefix() => !Piloting && !sKeep;
        }

        // the beam's push on the load: as strong for the truck as the suit's is for the suit (the stock beam's spring is
        // a force, tuned for the suit; the truck's is that times its weight over the suit's)
        static bool sScaleLogged;

        [HarmonyPatch(typeof(LaserRope), "ApplyPositionForce")]
        static class TruckStrength
        {
            // The stock push stays as it is, at the beam's point (so the load swings as stock); a load heavier than the
            // heaviest the suit's beam can move gets the rest of what it needs to answer as that one does, at its center
            // of mass, so no extra turning (a push far off the center of a long hull spun it up and threw it off).
            static void Postfix(LaserRope __instance, LaserRope.AnchorData forceAnchor, LaserRope.AnchorData connectedAnchor, float forceMod, Vector3 force)
            {
                var suit = FlightSeat.PlayerBody;
                var load = forceAnchor.Anchor;
                if (!Piloting || suit == null || load == null || connectedAnchor.Anchor != suit || load == suit || load.isKinematic || forceMod == 0f) return;
                // the suit's body jumping with the truck (catching up with its flight) reads as a huge speed for a step: no
                // extra push from that
                if (FlightModel.UnderWay && (suit.velocity - FlightModel.PointVelocity(suit.position)).sqrMagnitude > 400f) return;
                float reference = Mathf.Max(1f, sStockMax);
                float scale = Mathf.Clamp(load.mass / reference, 1f, MaxScale);
                if (scale <= 1f) return;
                var mode = pForceMode?.GetValue(__instance) is ForceMode m ? m : ForceMode.Force;
                load.AddForce(force * forceMod * (scale - 1f), mode);
                if (!sScaleLogged) { sScaleLogged = true; Plugin.Log.LogInfo($"[Towing] grapple beam: {load.mass / 1000f:N1} t load pushed x{scale:N1} " +
                                                         $"(as the heaviest the suit's beam moves, {reference / 1000f:N1} t), the extra at its center of mass ({mode})."); }
            }
        }
        const float MaxScale = 2000f;
        const float RunawaySpeed = 300f;     // m/s
        static float sStockMax = 1000f;

        // the beam's pull on the suit (held in its seat) goes to the truck
        [HarmonyPatch(typeof(LaserRope), "ApplyPositionForce")]
        static class PullTheTruck
        {
            static void Postfix(LaserRope __instance, LaserRope.AnchorData forceAnchor, LaserRope.AnchorData connectedAnchor, float forceMod, Vector3 force)
            {
                var suit = FlightSeat.PlayerBody;
                if (!Piloting || suit == null || forceMod == 0f || forceAnchor.Anchor != suit || forceAnchor.Anchor == connectedAnchor.Anchor) return;
                if (!FlightModel.UnderWay || FlightModel.Parked) return;
                var applied = force * forceMod;
                var mode = pForceMode?.GetValue(__instance) is ForceMode m ? m : ForceMode.Acceleration;
                float dt = Time.fixedDeltaTime;
                Vector3 change = mode switch
                {
                    ForceMode.Force => applied / TruckMass * dt,
                    ForceMode.Impulse => applied / TruckMass,
                    ForceMode.VelocityChange => applied,
                    _ => applied * dt,          // Acceleration
                };
                FlightModel.Kick(change);
            }
        }

        // In the way of the beam: the stock beam breaks when something stays in its way (it glows red first); the truck
        // itself (its hull, arms, legs and fittings) is not in the way of its own beam, which is drawn from its leg.
        static readonly FieldInfo? fResolve = AccessTools.Field(typeof(LaserRope), "mResolveIntersection");
        static readonly FieldInfo? fHandle = AccessTools.Field(typeof(LaserRope), "mReduceRaycastsHandle");
        static readonly FieldInfo? fHits = AccessTools.Field(typeof(LaserRope), "mIntersectingHits");

        [HarmonyPatch(typeof(LaserRope), "ResolveRopeIntersection")]
        static class TruckNotInTheWay
        {
            static void Prefix(LaserRope __instance)
            {
                if (!Piloting || __instance != sSuitRope || fResolve == null || fHandle == null || fHits == null) return;
                if (!(fResolve.GetValue(__instance) is bool pending) || !pending) return;
                if (fHandle.GetValue(__instance) is Unity.Jobs.JobHandle handle) handle.Complete();
                if (!(fHits.GetValue(__instance) is Unity.Collections.NativeList<RaycastHit> hits) || !hits.IsCreated) return;
                for (int i = hits.Length - 1; i >= 0; i--)
                    if (TowTruck.IsTruck(hits[i].collider)) hits.RemoveAtSwapBack(i);
            }
        }

        // ---- the beam's end at the legs, its swing and its bounce ------------------------------------------------------------

        // The stock beam holds its load along the line from the suit's body (its end there) through the point hooked, the
        // line's direction kept in the suit's frame; reeling in pulls the load to that end. Seated in the truck that end is
        // the cab: moved to between the leg grapplers (in the suit's frame, which rides in the seat), the line's direction
        // from there to the hook and the beam's length that distance. The load then hangs off the legs and reels in to them.
        static readonly FieldInfo? fStartAnchor = AccessTools.Field(typeof(LaserRope), "mStartAnchorData");
        static readonly FieldInfo? fEndAnchor = AccessTools.Field(typeof(LaserRope), "mEndAnchorData");
        static readonly FieldInfo? fTotalLength = AccessTools.Field(typeof(LaserRope), "mTotalLength");

        [HarmonyPatch(typeof(GrapplingHook), "SetHookPoint")]
        static class EndAtTheLegs
        {
            static void Postfix(GrapplingHook __instance)
            {
                if (!Piloting || !(fRope?.GetValue(__instance) is LaserRope rope) || !rope.IsInitialized) return;
                var l = TowTools.LeftGrapple; var r = TowTools.RightGrapple;
                if ((l == null && r == null) || fStartAnchor == null || fEndAnchor == null || fTotalLength == null) return;
                var legs = l != null && r != null ? (l.position + r.position) * 0.5f : (l ?? r)!.position;
                var start = (LaserRope.AnchorData)fStartAnchor.GetValue(rope);
                var end = (LaserRope.AnchorData)fEndAnchor.GetValue(rope);
                if (start.Anchor == null || end.Anchor == null) return;
                var hook = end.WorldAttachPoint;
                var line = hook - legs;
                if (line.sqrMagnitude < 1e-4f) return;
                start.LocalAttachPoint = start.Anchor.transform.InverseTransformPoint(legs);
                start.LocalRopeDirection = start.Anchor.transform.InverseTransformDirection(line.normalized);
                end.LocalRopeDirection = end.Anchor.transform.InverseTransformDirection(-line.normalized);
                fStartAnchor.SetValue(rope, start);
                fEndAnchor.SetValue(rope, end);
                fTotalLength.SetValue(rope, line.magnitude);
                Plugin.Log.LogInfo($"[Towing] grapple beam: its end moved from the suit to the legs; held at {line.magnitude:0.0} m along the line to the hook.");
            }
        }

        // The stock swing (the suit's strafe inputs push the load sideways while reeling in, along the load's own axes, as
        // far as the beam is long) is the truck's RCS while seated: off; and the camera's tilt with it.
        [HarmonyPatch(typeof(LaserRope), nameof(LaserRope.SetSwingOffset))]
        static class NoSwing
        {
            static void Prefix(LaserRope __instance, ref bool isSwinging) { if (Piloting && __instance == sSuitRope) isSwinging = false; }
        }

        [HarmonyPatch(typeof(GrapplingHook), "UpdateCameraTilt")]
        static class NoTilt
        {
            static void Prefix(ref float swingHorizontal) { if (Piloting) swingHorizontal = 0f; }
        }

        // The bounce: the stock beam's spring with little damping (it swings the suit, light, back and forth); in the truck
        // the load's motion against the truck is damped by [Towing] GrappleDamping per second.
        static int sDampLogged;


        // A flip and burn turns the truck end for end. The stock beam holds its load like a rigid boom (at a set direction
        // and turn in the holder's frame), so the 180 degree turn swung the load's place round a half circle it could not
        // follow, and the beam stretched and broke. For the turn only, it is a tow line: each step its direction is where
        // the load is from the legs (only its length held), and the load is not turned with the truck. Once turned, the
        // boom takes the load as it then is (that direction and its turn against the truck).
        static bool sFlipping;
        static readonly FieldInfo? fReorient = AccessTools.Field(typeof(LaserRope), "m_ReorientObject");

        static void FlipLine(Rigidbody? body)
        {
            bool flipping = body != null && FlightModel.Flipping && sSuitRope != null && sSuitRope.IsInitialized;
            if (!flipping && !sFlipping) return;
            if (fStartAnchor == null || sSuitRope == null || !sSuitRope.IsInitialized) { sFlipping = false; return; }
            var start = (LaserRope.AnchorData)fStartAnchor.GetValue(sSuitRope);
            var end = sSuitRope.EndAnchorData;
            if (start.Anchor == null || end.Anchor == null) { sFlipping = false; return; }
            var line = end.WorldAttachPoint - start.WorldAttachPoint;
            if (line.sqrMagnitude > 1e-4f) start.LocalRopeDirection = start.Anchor.transform.InverseTransformDirection(line.normalized);
            if (!flipping)
            {
                // the turn is over: the load's turn against the truck as it is now is the one the boom keeps
                bool reorient = fReorient?.GetValue(sSuitRope) is bool b && b;
                if (!reorient)
                {
                    start.LocalAttachForward = start.Anchor.transform.InverseTransformDirection(end.WorldAnchorForward);
                    start.LocalAttachUp = start.Anchor.transform.InverseTransformDirection(end.WorldAnchorUp);
                }
                Plugin.Log.LogInfo($"[Towing] grapple: flip over; the beam holds the load rigidly again as it is now ({line.magnitude:0.0} m from the legs, beam {sSuitRope.TotalLength:0.0} m" +
                                   $"{(reorient ? "; its turn not re-based (the beam re-orients what it holds)" : "")}).");
            }
            else if (!sFlipping) Plugin.Log.LogInfo($"[Towing] grapple: flip and burn: the beam is a tow line while the truck turns ({line.magnitude:0.0} m from the legs, beam {sSuitRope.TotalLength:0.0} m).");
            fStartAnchor.SetValue(sSuitRope, start);
            sFlipping = flipping;
        }

        // in the flip the load keeps its own turn (the beam does not twist it round with the truck)
        [HarmonyPatch(typeof(LaserRope), "ApplyRotationForce")]
        static class NoTwistInFlip
        {
            static bool Prefix(LaserRope __instance) => !(sFlipping && Piloting && __instance == sSuitRope);
        }

        // The game's bodies have drag: it slows them against the world, not against anything moving, so at towing speeds
        // (150 m/s) it held the load back by a steady 1 m/s+ against the truck and stretched the beam. The towed load has
        // none while it is towed; its own back when let go.
        static Rigidbody? sDragBody;
        static float sDrag, sAngularDrag;

        static void NoDrag(Rigidbody? body)
        {
            if (sDragBody == body) return;
            if (sDragBody != null) { sDragBody.drag = sDrag; sDragBody.angularDrag = sAngularDrag; }
            sDragBody = body;
            if (body == null) return;
            sDrag = body.drag; sAngularDrag = body.angularDrag;
            body.drag = 0f;
            Plugin.Log.LogInfo($"[Towing] grapple: '{body.name}' towed without its drag (was {sDrag:0.####}, turning {sAngularDrag:0.####}; at {body.velocity.magnitude:0} m/s that held it back by {sDrag * body.velocity.magnitude:0.00} m/s²).");
        }

        internal static void FixedStep()
        {
            // a parked tow (you are out of the seat): kept where it was against the truck
            // (also the first moments back in the seat, until the beam takes it up again; a jump of the truck as it catches up
            // with its flight is followed by a jump of the load, not a slide)
            if (sParked != null && sParked.Ride && sParked.Body != null && sParked.Body.isKinematic && TowTruck.Transform != null)
            {
                var truck = TowTruck.Transform;
                var at = truck.TransformPoint(sParked.TruckPosition);
                var turn = truck.rotation * sParked.TruckRotation;
                if ((sParked.Body.position - at).sqrMagnitude > 25f)
                {
                    sParked.Body.transform.SetPositionAndRotation(at, turn);
                    sParked.Body.position = at; sParked.Body.rotation = turn;
                }
                else { sParked.Body.MovePosition(at); sParked.Body.MoveRotation(turn); }
            }
            var body = Piloting && Holding ? sSuit!.GrappledRigidbody : null;
            if (body != null && body.isKinematic) body = null;
            NoDrag(body);
            FlipLine(body);
            if (body == null) return;
            // the load given the truck's own acceleration (its drive and thrusters, already slowed by the load's weight), so
            // the two speed up together and the beam only swings and settles it: the beam alone could not speed up a heavy
            // load as fast as the truck, which then trailed by about 4.5 m/s and stretched the beam under a long burn
            if (FlightModel.UnderWay && !FlightModel.Parked) body.AddForce(FlightModel.Acceleration, ForceMode.Acceleration);
            float rate = Mathf.Max(0f, Plugin.TowingGrappleDamping.Value);
            if (rate <= 0f) return;
            // (in a flip, against the legs' own motion: the truck's turn does not drag the load round with it)
            var against = sFlipping && sSuitRope != null ? sSuitRope.StartAnchorData.WorldAttachPoint : body.worldCenterOfMass;
            var relative = body.velocity - FlightModel.PointVelocity(against);
            float keep = Mathf.Exp(-rate * Time.fixedDeltaTime);
            body.AddForce(-relative * (1f - keep), ForceMode.VelocityChange);
            if (sDampLogged < 1) { sDampLogged++; Plugin.Log.LogInfo($"[Towing] grapple beam: the load's motion against the truck damped at {rate:0.0}/s."); }
        }
    }
}
