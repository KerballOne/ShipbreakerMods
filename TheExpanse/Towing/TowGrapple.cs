using System.Collections.Generic;
using System.Reflection;
using BBI.Unity.Core.Utility;
using BBI.Unity.Game;
using BBI.Unity.Game.Data;
using BBI.Unity.Game.Utilities;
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
        static bool sCheckNext;
        static float sNextReport, sKicked;
        static int sPulls;
        static float sForce, sRawMod;
        static Vector3 sRawForce;
        static int sRawSeen;
        static string sModeSeen = "";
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
        internal static Vector3 HeldPoint => Holding ? sSuitRope!.EndPoint : Vector3.zero;
        internal static string Status { get; private set; } = "";
        internal static float StatusUntil { get; private set; }
        internal static float Taut => Holding ? 1f : 0f;
        internal static string State => !Holding ? "" : sSuit!.GrappledMassRatio >= 1f ? "PULLING THE TRUCK" : "HELD";

        internal static bool KeepsOn(string action) => InMode && !WeaponWheel.Open && !Weapons.Looking && System.Array.IndexOf(Inputs, action) >= 0;

        internal static void Reset()
        {
            Restore();
            Threshold(false);
            if (sCopy != null)
            {
                if (fLineParent?.GetValue(sCopy) is GameObject parent && parent != null) Object.Destroy(parent);
                Object.Destroy(sCopy.gameObject);
            }
            sCopy = null; sSuit = null; sSuitRope = null; sEquipped = false;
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

        // Every frame (Update).
        // The game makes every body at or over its kinematic mass threshold (HierarchyProcessor, from its hierarchy
        // settings) unmovable until cuts bring it under. In the truck the threshold is the truck's limit
        // ([Towing] GrappleLimitTonnes), so what the truck can move moves; out of it, the game's own again.
        static float sStockThreshold = -1f;

        static void Threshold(bool truck)
        {
            if (truck && sStockThreshold < 0f)
            {
                sStockThreshold = HierarchyProcessor.sKinematicMassThreshold;
                HierarchyProcessor.sKinematicMassThreshold = Mathf.Max(sStockThreshold, Mathf.Max(1f, Plugin.TowingGrappleLimit.Value) * 1000f);
                Plugin.Log.LogInfo($"[Towing] the game's kinematic mass threshold {sStockThreshold / 1000f:N1} t raised to {HierarchyProcessor.sKinematicMassThreshold / 1000f:N0} t while in the truck.");
                Unpin();
            }
            else if (!truck && sStockThreshold >= 0f)
            {
                HierarchyProcessor.sKinematicMassThreshold = sStockThreshold;
                Plugin.Log.LogInfo($"[Towing] the game's kinematic mass threshold back to {sStockThreshold / 1000f:N1} t.");
                sStockThreshold = -1f;
                Repin();
            }
        }

        // The towed ship's parts whose own rigidbody setting makes them kinematic (the Kinematic tag, from the part's
        // rigidbody asset or put on by the game): the tag taken off them and off the bodies they make up while in the truck,
        // and the bodies under the truck's limit made free bodies, so the grapple beam moves them by weight; all put back
        // out of the truck.
        static readonly List<Entity> sUntagged = new List<Entity>();
        static readonly List<Rigidbody> sFreed = new List<Rigidbody>();

        static void Unpin()
        {
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return;
            var em = world.EntityManager;
            sUntagged.Clear(); sFreed.Clear();
            float limit = Mathf.Max(1f, Plugin.TowingGrappleLimit.Value) * 1000f;
            var bodies = new HashSet<Rigidbody>();
            int parts = 0;
            foreach (var part in Object.FindObjectsOfType<StructurePart>())
            {
                if (!FlightModel.IsShipPart(part)) continue;
                parts++;
                var e = part.Entity;
                if (e != Entity.Null && em.Exists(e) && em.HasComponent<Kinematic>(e)) { em.RemoveComponent<Kinematic>(e); sUntagged.Add(e); }
                var body = part.GetComponentInParent<Rigidbody>();
                if (body != null && body != TowTruck.Body) bodies.Add(body);
            }
            int heavy = 0;
            foreach (var body in bodies)
            {
                var blueprint = body.GetComponent<EntityBlueprintComponent>();
                if (blueprint != null && EntityBlueprintComponent.IsValid(blueprint) && em.Exists(blueprint.Entity) && em.HasComponent<Kinematic>(blueprint.Entity))
                { em.RemoveComponent<Kinematic>(blueprint.Entity); sUntagged.Add(blueprint.Entity); }
                if (!body.isKinematic) continue;
                if (body.mass >= limit) { heavy++; continue; }
                body.isKinematic = false;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                sFreed.Add(body);
            }
            Plugin.Log.LogInfo($"[Towing] in the truck: the Kinematic tag taken off {sUntagged.Count} of the ship's {parts} part(s) and bodies; " +
                               $"{sFreed.Count} of its {bodies.Count} bodies made free to move ({heavy} over the {limit / 1000f:N0} t limit left as they are).");
        }

        static void Repin()
        {
            var world = World.DefaultGameObjectInjectionWorld;
            if (world != null)
            {
                var em = world.EntityManager;
                foreach (var e in sUntagged) if (em.Exists(e) && !em.HasComponent<Kinematic>(e)) em.AddComponent<Kinematic>(e);
            }
            int n = 0;
            foreach (var body in sFreed) if (body != null && !body.isKinematic) { body.isKinematic = true; n++; }
            Plugin.Log.LogInfo($"[Towing] out of the truck: the Kinematic tag back on {sUntagged.Count} part(s) and bodies, {n} body(ies) kinematic again.");
            sUntagged.Clear(); sFreed.Clear();
        }

        internal static void Tick()
        {
            Threshold(Piloting);
            if (!Piloting)
            {
                // out of the truck the suit holds the line, as in stock (it runs from the suit's own gun again)
                if (sOffsetSet && Holding) Plugin.Log.LogInfo("[Towing] grapple: out of the truck; the suit holds the line now.");
                if (sOffsetSet) Restore();
                sEquipped = false;
                return;
            }
            if (!Find()) return;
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
            // diagnostic (until confirmed in game): each Fire press in GRAPPLE mode, and the frame after it
            if (sCheckNext) { sCheckNext = false; Plugin.Log.LogInfo($"[Towing] grapple check, the frame after: beam {(sSuitRope!.IsInitialized ? "attached" : "not attached")}, holding '{(sSuit!.GrappledRigidbody != null ? sSuit.GrappledRigidbody.name : "nothing")}'."); }
            if (InMode && FlightControls.WasPressed(FlightAction.Fire))
            {
                var equipment = Object.FindObjectOfType<EquipmentController>();
                var action = LynxControls.Instance?.TryGetLoadedPlayerAction(LynxControls.ActionSetAndId.FromEnum(GameplayActions.GameplayActionSet.GrappleFire));
                Plugin.Log.LogInfo($"[Towing] grapple check, Fire pressed: equipment {(equipment != null ? equipment.CurrentEquipment.ToString() : "?")} " +
                                   $"(nothing out: {(equipment != null && equipment.IsNothingEquipped)}), GrappleFire action {(action == null ? "not loaded" : action.Enabled ? "on" : "OFF")} " +
                                   $"(pressed {(action != null && action.WasPressed)}); aim hit '{(sSuit!.HitRigidbody != null ? sSuit.HitRigidbody.name : "nothing")}' at {sSuit.HitPoint} " +
                                   $"({(sSuit.HitRigidbody != null ? $"{sSuit.HitRigidbody.mass / 1000f:N1} t, {(sSuit.HitRigidbody.isKinematic ? "kinematic" : "free")}" : "-")}); " +
                                   $"beam {(sSuitRope!.IsInitialized ? "already attached" : "free")}, mode aim point {Pdc.AimPoint}.");
                sCheckNext = true;
            }
            if (Holding && Time.unscaledTime >= sNextReport)
            {
                sNextReport = Time.unscaledTime + 1f;
                sSuitRope!.GetForceMods(out float startMod, out float endMod);
                var start = sSuitRope.StartAnchorData; var end = sSuitRope.EndAnchorData;
                float distance = Vector3.Distance(start.WorldAttachPoint, end.WorldAttachPoint);
                Plugin.Log.LogInfo($"[Towing] grapple: holding '{sSuit!.GrappledRigidbody.name}' ({sSuit.GrappledRigidbody.mass / 1000f:N1} t, {(sSuit.GrappledRigidbody.isKinematic ? "kinematic" : "free")}); " +
                                   $"beam {sSuitRope.TotalLength:0.0} m, ends {distance:0.0} m apart; share: truck end {startMod:0.00}, load end {endMod:0.00}; " +
                                   $"pulls on the suit {sPulls} (largest {sForce:0.000} as {sModeSeen}; {sKicked:0.00} m/s handed to the truck) in the last second; " +
                                   $"beam state {fState?.GetValue(sSuitRope)}, spring {fSpring?.GetValue(sSuitRope)}, stretch {fStretch?.GetValue(sSuitRope)}, " +
                                   $"suit end holds {start.IsManipulator}, load {(sSuit.GrappledRigidbody.isKinematic ? "kinematic" : "free")}; " +
                                   $"raw on the suit: {sRawSeen} call(s), last force mod {sRawMod:R}, force {sRawForce} ({sRawForce.magnitude:0.000}); " +
                                   $"truck {(FlightModel.UnderWay ? FlightModel.Parked ? "parked" : $"under way at {FlightModel.Speed:0.0} m/s" : "not flown yet")}.");
                sPulls = 0; sKicked = 0f; sForce = 0f; sRawSeen = 0;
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
            if (Holding && FlightControls.WasPressed(FlightAction.GrappleRelease))
            {
                sSuit!.OnGrappleReleased();
                Note("RELEASED");
                Plugin.Log.LogInfo("[Towing] grapple let go (Grapple Release).");
            }
        }

        static void Note(string text) { Status = text; StatusUntil = Time.unscaledTime + 3f; }

        // Every frame (LateUpdate): the legs hang toward the point held; the right leg's line drawn.
        internal static void Frame()
        {
            bool holding = Piloting && Holding;
            var held = holding ? HeldPoint : Vector3.zero;
            foreach (var limb in TowArms.Limbs)
                if (limb.Kind == TowArms.Kind.Leg) limb.PullTo = holding ? held : (Vector3?)null;
            DrawCopy(holding);
        }

        static void DrawCopy(bool holding)
        {
            if (!holding || TowTools.RightGrapple == null || TowTruck.Body == null)
            {
                if (sCopy != null && sCopy.IsInitialized) sCopy.ReleaseRope(LaserRope.RopeReleaseType.LetGo);
                return;
            }
            if (sCopy == null) sCopy = MakeCopy();
            if (sCopy == null || mVisuals == null) return;
            var body = sSuit!.GrappledRigidbody;
            if (!sCopy.IsInitialized)
            {
                sCopy.SetStartAnchorVisualOffsetTransform(TowTools.RightGrapple);
                var muzzle = TowTools.RightGrapple.position;
                if (!sCopy.InitializeRope(TowTruck.Body, body, null, sSuit.GrappledStructurePart, muzzle, HeldPoint, false, false,
                                          new RangeDefinition(0f, 1f), (HeldPoint - muzzle).normalized, sSuit.GrappledRigidbodyNormal)) return;
            }
            try { mVisuals.Invoke(sCopy, null); } catch { }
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
            static void Postfix(ref bool __result) { if (Piloting) __result = true; }
        }

        // what it holds may be off the screen (behind the truck, from the outside view): not let go for that
        [HarmonyPatch(typeof(GrapplingHook), "CheckIfObjectInBounds")]
        static class KeepOffScreen
        {
            static bool Prefix() => !Piloting;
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
                if (Piloting && suit != null && forceAnchor.Anchor == suit) { sRawMod = forceMod; sRawForce = force; sRawSeen++; }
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
                sPulls++; sKicked += change.magnitude; sForce = Mathf.Max(sForce, applied.magnitude); sModeSeen = mode.ToString();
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

        // Physics is the stock beam's own.
        internal static void FixedStep() { }
    }
}
