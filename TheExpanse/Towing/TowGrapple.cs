using System.Collections.Generic;
using BBI.Unity.Game;
using Unity.Entities;
using UnityEngine;

namespace TheExpanse
{
    // The tow truck's grapplers, in GRAPPLE mode: Fire shoots both legs' grapplers at the aim point (within [Towing]
    // GrappleRange). They hold on (no push) until Interact (X / F) lets go; the hold stays through any other mode.
    //
    // What is held: a free piece (its own body) is towed by the game's physics; a piece the game holds fixed (the ship
    // itself, or a heavy piece cut off it: every body in the same structure) is moved by the mod as one piece, with a
    // speed of its own. Either way no more than [Towing] GrappleLimitTonnes.
    //
    // The line works like a rope between the truck's hips (the middle of its two legs' pivots) and the point held: as
    // long as it is no longer than it was when it caught, nothing pulls; once it is pulled straight, the speed apart is
    // shared out by weight (the truck, [Towing] TruckTonnes, against the load), so the truck drags the load, and a load
    // still coasting when the truck slows comes on until the line is straight again and drags the truck. The legs hang
    // toward the point held (TowArms), so they swing slack and straighten as the line does.
    internal static class TowGrapple
    {
        static Rigidbody? sBody;                    // the body held (for a group: the one hit)
        static readonly List<Rigidbody> sGroup = new List<Rigidbody>();     // a held-fixed structure moved by the mod
        static Vector3 sLocal;                      // the point held, in the hit body's frame
        static float sLength;                       // m, the line's length when it caught
        static float sMass;                         // kg, the load
        static Vector3 sGroupVelocity;
        static LineRenderer? sLeftLine, sRightLine;
        static Material? sLineMaterial;

        internal static bool Ready => TowTools.LeftGrapple != null || TowTools.RightGrapple != null;
        internal static bool Holding => sBody != null;
        internal static float LoadTonnes => sMass / 1000f;
        internal static Vector3 HeldPoint => sBody != null ? sBody.transform.TransformPoint(sLocal) : Vector3.zero;
        // for the HUD: a short line about the hold, and how taut the line is (0 slack .. 1 straight)
        internal static string Status { get; private set; } = "";
        internal static float StatusUntil { get; private set; }
        internal static float Taut { get; private set; }

        internal static void Reset()
        {
            Release("level change", quiet: true);
            if (sLeftLine != null) Object.Destroy(sLeftLine.gameObject);
            if (sRightLine != null) Object.Destroy(sRightLine.gameObject);
            sLeftLine = sRightLine = null;
        }

        static void Note(string text) { Status = text; StatusUntil = Time.unscaledTime + 3f; }

        // Every frame while seated (Update): fire and let go.
        internal static void Tick()
        {
            if (!TowTruck.Present || !Weapons.Allowed || Weapons.Mode != WeaponMode.Grapple || WeaponWheel.Open) return;
            if (FlightControls.WasPressed(FlightAction.StandUp) || (LynxControls.Instance != null && LynxControls.Instance.GetInputWasPressed(GameplayActions.GameplayActionSet.Interact)))
            {
                if (Holding) Release("Interact");
                return;
            }
            if (!Holding && FlightControls.WasPressed(FlightAction.Fire)) Fire();
        }

        static Vector3 Hips()
        {
            var t = TowTruck.Transform;
            var l = TowArms.Get("LeftLeg"); var r = TowArms.Get("RightLeg");
            if (t == null) return Vector3.zero;
            if (l == null || r == null) return t.TransformPoint(new Vector3(-9f, -4.2f, 0.2f));
            return t.TransformPoint((l.PivotLocal + r.PivotLocal) * 0.5f);
        }

        static void Fire()
        {
            var hips = Hips();
            float range = Mathf.Max(5f, Plugin.TowingGrappleRange.Value);
            var collider = Pdc.AimCollider;
            if (!Pdc.AimHit || collider == null || TowTruck.IsTruck(collider)) { Note("NOTHING TO GRAPPLE"); return; }
            var at = Pdc.AimPoint;
            float distance = Vector3.Distance(hips, at);
            if (distance > range) { Note($"OUT OF RANGE ({distance:0} M, {range:0} M MAX)"); return; }
            var body = collider.attachedRigidbody;
            if (body == null) { Note("CAN'T HOLD THAT"); return; }
            sGroup.Clear();
            float mass = body.mass;
            if (body.isKinematic)
            {
                // held fixed by the game: the whole structure it is part of goes as one piece
                Collect(body);
                mass = 0f;
                foreach (var b in sGroup) mass += b.mass;
            }
            float limit = Mathf.Max(1f, Plugin.TowingGrappleLimit.Value) * 1000f;
            if (mass > limit)
            {
                Note($"TOO HEAVY: {mass / 1000f:N0} T ({limit / 1000f:N0} T MAX)");
                Plugin.Log.LogInfo($"[Towing] grapple: '{body.name}' and what goes with it weigh {mass / 1000f:N0} t, over the {limit / 1000f:N0} t limit.");
                sGroup.Clear();
                return;
            }
            sBody = body;
            sLocal = body.transform.InverseTransformPoint(at);
            sLength = Mathf.Max(1f, distance);
            sMass = Mathf.Max(1f, mass);
            sGroupVelocity = Vector3.zero;
            Note($"GRAPPLED: {sMass / 1000f:N0} T");
            Plugin.Log.LogInfo($"[Towing] grapple: holding '{body.name}' at {at}, {sMass / 1000f:N1} t" +
                               (sGroup.Count > 0 ? $" ({sGroup.Count} body(ies) the game holds fixed, moved together)" : " (a free body)") +
                               $"; line {sLength:0.0} m.");
        }

        // Every body held fixed in the same structure as this one (or just it).
        static void Collect(Rigidbody body)
        {
            sGroup.Add(body);
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return;
            var em = world.EntityManager;
            int key = 0; bool haveKey = false;
            foreach (var part in body.GetComponentsInChildren<StructurePart>())
                if (part != null && FlightModel.TryGraphKey(em, part.Entity, out key)) { haveKey = true; break; }
            if (!haveKey) return;
            foreach (var other in Object.FindObjectsOfType<Rigidbody>())
            {
                if (other == null || other == body || !other.isKinematic || TowTruck.IsTruck(other.GetComponentInChildren<Collider>())) continue;
                foreach (var part in other.GetComponentsInChildren<StructurePart>())
                    if (part != null && FlightModel.TryGraphKey(em, part.Entity, out int k) && k == key) { sGroup.Add(other); break; }
            }
        }

        static void Release(string why, bool quiet = false)
        {
            if (sBody == null) return;
            if (!quiet) { Note("RELEASED"); Plugin.Log.LogInfo($"[Towing] grapple let go ({why})."); }
            sBody = null;
            sGroup.Clear();
            Taut = 0f;
            foreach (var limb in TowArms.Limbs) if (limb.Kind == TowArms.Kind.Leg) limb.PullTo = null;
        }

        // Every physics step, after the flight model has moved the truck: the line.
        internal static void FixedStep()
        {
            if (sBody == null) return;
            if (!TowTruck.Present) { Release("no truck"); return; }
            float dt = Time.fixedDeltaTime;
            // a held-fixed load coasts at its own speed
            if (sGroup.Count > 0 && sGroupVelocity.sqrMagnitude > 1e-8f)
            {
                var move = sGroupVelocity * dt;
                foreach (var b in sGroup) if (b != null) b.MovePosition(b.position + move);
            }
            var a = Hips();
            var bPoint = sBody.transform.TransformPoint(sLocal) + (sGroup.Count > 0 ? sGroupVelocity * dt : Vector3.zero);
            var d = bPoint - a;
            float dist = d.magnitude;
            Taut = Mathf.Clamp01(dist / sLength);
            if (dist <= sLength || dist < 1e-4f) return;
            var n = d / dist;
            // the truck: moved by the flight model (a parked truck holds still, like an anchor)
            bool truckMoves = FlightModel.UnderWay && !FlightModel.Parked;
            float truckMass = Mathf.Max(1f, Plugin.TowingTruckMass.Value) * 1000f;
            var vA = truckMoves ? FlightModel.PointVelocity(a) : Vector3.zero;
            var vB = sGroup.Count > 0 ? sGroupVelocity : sBody.GetPointVelocity(bPoint);
            // the speed apart along the line, plus a little to take up the stretch
            float apart = Vector3.Dot(vB - vA, n) + (dist - sLength) * 0.2f / dt;
            if (apart <= 0f) return;
            float inverseA = truckMoves ? 1f / truckMass : 0f, inverseB = 1f / sMass;
            float impulse = apart / (inverseA + inverseB);
            if (truckMoves) FlightModel.Kick(n * (impulse * inverseA));
            if (sGroup.Count > 0) sGroupVelocity -= n * (impulse * inverseB);
            else sBody.AddForceAtPosition(-n * impulse, bPoint, ForceMode.Impulse);
        }

        // Every frame (LateUpdate): the legs hang toward the point held, the lines drawn.
        internal static void Frame()
        {
            bool on = sBody != null && TowTruck.Present;
            var held = on ? HeldPoint : Vector3.zero;
            foreach (var limb in TowArms.Limbs)
                if (limb.Kind == TowArms.Kind.Leg) limb.PullTo = on ? held : (Vector3?)null;
            DrawLine(ref sLeftLine, TowTools.LeftGrapple, on, held);
            DrawLine(ref sRightLine, TowTools.RightGrapple, on, held);
        }

        static void DrawLine(ref LineRenderer? line, Transform? muzzle, bool on, Vector3 to)
        {
            if (!on || muzzle == null) { if (line != null && line.enabled) line.enabled = false; return; }
            if (line == null)
            {
                if (sLineMaterial == null) sLineMaterial = TowCutter.Glow(new Color(0.35f, 1f, 0.5f));
                var go = new GameObject("TheExpanse_GrappleLine");
                line = go.AddComponent<LineRenderer>();
                line.positionCount = 2;
                line.useWorldSpace = true;
                line.sharedMaterial = sLineMaterial;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.startWidth = line.endWidth = 0.25f;
            }
            line.enabled = true;
            line.SetPosition(0, muzzle.position);
            line.SetPosition(1, to);
            float w = 0.15f + 0.25f * Taut * Taut;
            line.startWidth = line.endWidth = w;
        }
    }
}
