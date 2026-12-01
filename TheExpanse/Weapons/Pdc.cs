using System.Collections.Generic;
using BBI.Unity.Game;
using InControl;
using UnityEngine;

namespace TheExpanse
{
    // Point defense cannons, step 2: the turrets track the aim point (no firing yet).
    //   aim:     in PDC (and torpedo) mode the right stick / mouse moves an aim cursor over the view; the aim point is
    //            where the ray through it first hits something not of the ship, else a point at PdcRange;
    //   turrets: each PDC is a chain of three pieces, as built in the model:
    //              PDC_<name>_New_Truss  turns about its own long axis, through the middle of its mesh, carrying the
    //                                    body and the barrel;
    //              PDC_<name>_Body_01    turns through its pivot about its own axis square to both the truss axis and
    //                                    the barrel (the bottom plate's normal: local z on the side PDCs; the aft PDCs
    //                                    in Engineering Objects are turned differently), carrying the barrel;
    //              PDC_<name>_Barrel_01  points along its long axis, away from the body.
    //            Their transforms are moved; their joints are kept. Out of PDC mode they turn back to rest and are then
    //            left alone;
    //   sight:   a turret only turns while the aim point can see the middle of its body (a ray from the body to the aim
    //            point meets nothing but the turret's own PDC_<name>_* pieces); otherwise it stays at rest.
    internal enum TurretState { Rest, Tracking, OnTarget }

    internal static class Pdc
    {
        internal sealed class Turret
        {
            internal string Name = "", Prefix = "";                            // Prefix PDC_<name>_: its own pieces
            internal Transform Truss = null!, Body = null!, Barrel = null!, Frame = null!;   // Frame: the truss's parent
            // at rest, in Frame's space
            internal Vector3 TrussAxis, TrussCenter, BodyAxis, Pointing;
            internal Vector3 TrussPos, BodyPos, BarrelPos;
            internal Quaternion TrussRot, BodyRot, BarrelRot;
            internal float TrussAngle, BodyAngle;                               // degrees turned now
            internal bool Driven;
            internal TurretState State;
            internal Vector3 MuzzleWorld, PointingWorld;
            internal float BarrelHalf;
            internal float MinBody = -BodyLimit, MaxBody = BodyLimit;          // the body's turn limits
            internal Transform? Spinner;                                        // a placed turret's barrels, spun while firing
            internal StructurePart? Mount;                                      // a placed turret: the hull part it stands on
            internal bool Placed;
        }

        // A turret placed in setup mode (PdcTurrets): base, gun and barrels under one frame, its axes known: the base
        // turns about the frame's up, the gun pitches about its left (positive raises it), the barrels point forward.
        internal static void AddPlaced(string name, Transform frame, Transform bas, Transform gun, Transform barrels, Transform spinner,
                                       StructurePart? mount, float barrelHalf)
        {
            var t = new Turret
            {
                Name = name, Prefix = "PDC_" + name + "_", Truss = bas, Body = gun, Barrel = barrels, Frame = frame,
                TrussAxis = Vector3.up, TrussCenter = Vector3.zero, BodyAxis = Vector3.left, Pointing = Vector3.forward,
                TrussPos = bas.localPosition, BodyPos = gun.localPosition, BarrelPos = barrels.localPosition,
                TrussRot = Quaternion.identity, BodyRot = Quaternion.identity, BarrelRot = Quaternion.identity,
                BarrelHalf = barrelHalf, MinBody = PdcTurrets.MinPitch, MaxBody = PdcTurrets.MaxPitch,
                Spinner = spinner, Mount = mount, Placed = true,
            };
            Place(t);
            sTurrets.Add(t);
            if (!sKnown.Contains(name)) sKnown.Add(name);
        }

        const float BodyLimit = 110f;                                           // the body's turn either way from rest
        static readonly List<Turret> sTurrets = new List<Turret>();
        static readonly RaycastHit[] sHits = new RaycastHit[32];
        static float sCursorYaw, sCursorPitch;                                  // degrees off the camera's forward
        static bool sLoggedNone;

        internal static IReadOnlyList<Turret> Turrets => sTurrets;
        internal static Vector3 AimPoint { get; private set; }
        internal static bool AimHit { get; private set; }
        internal static string AimName { get; private set; } = "";
        internal static Collider? AimCollider { get; private set; }

        // A turret's pieces moved to another parent (the ship's structure rebuilt): the mounts are looked for again.
        internal static bool Lost;
        internal static int OnTarget { get; private set; }

        // Every PDC this ship had this level, in the order found: one HUD segment each, kept (crossed out) after it is
        // cut off or broken. Cleared only at a level load (Forget).
        static readonly List<string> sKnown = new List<string>();
        internal static IReadOnlyList<string> Known => sKnown;
        internal static void Forget() => sKnown.Clear();
        internal static Turret? Find(string name) => sTurrets.Find(t => t.Name == name);

        internal static void Reset()
        {
            sTurrets.Clear();
            sCursorYaw = sCursorPitch = 0f;
            sLoggedNone = false;
        }

        // From WeaponMounts' scan: the three pieces of one PDC, at rest (as built).
        internal static void Add(string name, Transform truss, Transform body, Transform barrel)
        {
            var frame = truss.parent;
            if (frame == null) return;
            if (!LongAxis(truss, out var trussAxis, out var trussCenter, out _, out var trussHow)) { Plugin.Log.LogWarning($"[Weapons] PDC '{name}': its truss has no mesh; not driven."); return; }
            if (!LongAxis(barrel, out var barrelAxis, out var barrelCenter, out float barrelLength)) { Plugin.Log.LogWarning($"[Weapons] PDC '{name}': its barrel has no mesh; not driven."); return; }
            // the barrel points away from the body
            if (Vector3.Dot(barrelAxis, barrelCenter - body.position) < 0f) barrelAxis = -barrelAxis;
            // the body's own axis nearest square to the truss axis and the barrel
            var across = Vector3.Cross(trussAxis, barrelAxis);
            string bodyLocal = "z";
            var bodyAxis = body.forward;
            if (across.sqrMagnitude > 1e-4f)
            {
                across.Normalize();
                float bx = Mathf.Abs(Vector3.Dot(body.right, across)), by = Mathf.Abs(Vector3.Dot(body.up, across)), bz = Mathf.Abs(Vector3.Dot(body.forward, across));
                if (bx >= by && bx >= bz) { bodyAxis = body.right; bodyLocal = "x"; }
                else if (by >= bz) { bodyAxis = body.up; bodyLocal = "y"; }
            }
            // kept square to the truss axis (a slanted truss leaves the body's own axes a little off it)
            var square = bodyAxis - Vector3.Dot(bodyAxis, trussAxis) * trussAxis;
            if (square.sqrMagnitude > 1e-4f) bodyAxis = square.normalized;
            var t = new Turret
            {
                Name = name, Prefix = "PDC_" + name + "_", Truss = truss, Body = body, Barrel = barrel, Frame = frame,
                TrussAxis = frame.InverseTransformDirection(trussAxis).normalized,
                TrussCenter = frame.InverseTransformPoint(trussCenter),
                BodyAxis = frame.InverseTransformDirection(bodyAxis).normalized,
                Pointing = frame.InverseTransformDirection(barrelAxis).normalized,
                TrussPos = frame.InverseTransformPoint(truss.position),
                BodyPos = frame.InverseTransformPoint(body.position),
                BarrelPos = frame.InverseTransformPoint(barrel.position),
                TrussRot = Quaternion.Inverse(frame.rotation) * truss.rotation,
                BodyRot = Quaternion.Inverse(frame.rotation) * body.rotation,
                BarrelRot = Quaternion.Inverse(frame.rotation) * barrel.rotation,
                BarrelHalf = barrelLength * 0.5f,
            };
            sTurrets.Add(t);
            if (!sKnown.Contains(name)) sKnown.Add(name);
            // its size, for the placed turrets' default (PdcTurrets): the truss, body and barrel's drawn box together
            var box = new Bounds(body.position, Vector3.zero);
            foreach (var piece in new[] { truss, body, barrel })
                foreach (var r in piece.GetComponentsInChildren<Renderer>()) box.Encapsulate(r.bounds);
            Plugin.Log.LogInfo($"[Weapons] PDC '{name}' size: {box.size.x:0.00} x {box.size.y:0.00} x {box.size.z:0.00} m (world box), barrel {barrelLength:0.00} m.");
            var ship = FlightModel.Frame;
            Plugin.Log.LogInfo($"[Weapons] PDC '{name}': truss turns about {Describe(trussAxis, ship)} through {trussCenter} (axis from {trussHow}), body about its local {bodyLocal} " +
                               $"{Describe(bodyAxis, ship)} ({Vector3.Angle(trussAxis, bodyAxis):0} deg to the truss axis), barrel points " +
                               $"{Describe(barrelAxis, ship)}, {barrelLength:0.0} m long; parents: truss '{frame.name}', body '{(body.parent != null ? body.parent.name : "none")}', " +
                               $"barrel '{(barrel.parent != null ? barrel.parent.name : "none")}'{(body.parent != frame || barrel.parent != frame ? " (differ: placed in world space)" : "")}.");
        }

        // The long axis of a piece's mesh: its direction and middle in world space, and its length. From the mesh's
        // vertices when they can be read (a piece modeled tilted inside an unturned transform, like the fore trusses,
        // turns about its real slant); else the longest side of the mesh's box, along one of the transform's axes.
        static bool LongAxis(Transform t, out Vector3 axis, out Vector3 center, out float length) => LongAxis(t, out axis, out center, out length, out _);

        static bool LongAxis(Transform t, out Vector3 axis, out Vector3 center, out float length, out string how)
        {
            axis = center = Vector3.zero; length = 0f; how = "";
            var filter = t.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return false;
            var mesh = filter.sharedMesh;
            var b = mesh.bounds;
            var scale = t.lossyScale;
            var size = Vector3.Scale(b.size, scale);
            int k = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
            var boxLocal = k == 0 ? Vector3.right : k == 1 ? Vector3.up : Vector3.forward;
            axis = (t.rotation * boxLocal).normalized;
            center = t.TransformPoint(b.center);
            length = k == 0 ? size.x : k == 1 ? size.y : size.z;
            how = "the mesh's box (vertices not readable)";
            if (!mesh.isReadable) return true;
            var verts = mesh.vertices;
            if (verts.Length < 4) return true;

            // principal axis of the vertices (in the piece's space, scaled): power iteration on their spread
            var mean = Vector3.zero;
            for (int i = 0; i < verts.Length; i++) mean += Vector3.Scale(verts[i], scale);
            mean /= verts.Length;
            float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            for (int i = 0; i < verts.Length; i++)
            {
                var d = Vector3.Scale(verts[i], scale) - mean;
                xx += d.x * d.x; xy += d.x * d.y; xz += d.x * d.z; yy += d.y * d.y; yz += d.y * d.z; zz += d.z * d.z;
            }
            var dir = Vector3.Scale(boxLocal, size).normalized;
            for (int n = 0; n < 32; n++)
            {
                var next = new Vector3(xx * dir.x + xy * dir.y + xz * dir.z, xy * dir.x + yy * dir.y + yz * dir.z, xz * dir.x + yz * dir.y + zz * dir.z);
                if (next.sqrMagnitude < 1e-12f) return true;
                dir = next.normalized;
            }
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < verts.Length; i++)
            {
                float p = Vector3.Dot(Vector3.Scale(verts[i], scale) - mean, dir);
                if (p < lo) lo = p; if (p > hi) hi = p;
            }
            var mid = mean + dir * ((lo + hi) * 0.5f);
            axis = (t.rotation * dir).normalized;
            center = t.position + t.rotation * mid;
            length = hi - lo;
            float off = Vector3.Angle(dir, boxLocal);
            if (off > 90f) off = 180f - off;
            how = $"the mesh's vertices ({off:0.0} deg off its transform's axis)";
            return true;
        }

        static string Describe(Vector3 dir, Transform? frame)
        {
            if (frame == null) return dir.ToString();
            float f = Vector3.Dot(dir, frame.forward), u = Vector3.Dot(dir, frame.up), r = Vector3.Dot(dir, frame.right);
            float m = Mathf.Max(Mathf.Abs(f), Mathf.Abs(u), Mathf.Abs(r));
            string name = m == Mathf.Abs(f) ? (f > 0 ? "fore" : "aft") : m == Mathf.Abs(u) ? (u > 0 ? "dorsal" : "ventral") : (r > 0 ? "starboard" : "port");
            return $"{name} ({f:0.00} fwd, {u:0.00} up, {r:0.00} right)";
        }

        // ---- aim (every frame while seated, from Weapons.Tick) -----------------------------------------------------

        internal static void ReadAim()
        {
            if (!Weapons.Aiming || FlightControls.Suppressed) return;
            var pad = InputManager.ActiveDevice;
            float rate = Mathf.Max(1f, Plugin.WeaponsAimSpeed.Value) * Time.unscaledDeltaTime;
            float invert = FlightControls.InvertAim ? -1f : 1f;
            if (pad != null) { sCursorYaw += pad.RightStickX.Value * rate; sCursorPitch += pad.RightStickY.Value * rate * invert; }
            float mouse = Mathf.Max(0f, Plugin.FlightMouseSensitivity.Value) * 0.5f;
            sCursorYaw += MouseAxis("mouse x", "Mouse X") * mouse;
            sCursorPitch += MouseAxis("mouse y", "Mouse Y") * mouse * invert;
            var camera = Camera.main;
            float halfV = camera != null ? FlightCamera.ViewFov(camera) * 0.5f : 30f;
            float halfH = camera != null ? Mathf.Atan(Mathf.Tan(halfV * Mathf.Deg2Rad) * camera.aspect) * Mathf.Rad2Deg : 50f;
            sCursorYaw = Mathf.Clamp(sCursorYaw, -halfH * 0.95f, halfH * 0.95f);
            sCursorPitch = Mathf.Clamp(sCursorPitch, -halfV * 0.95f, halfV * 0.95f);
        }

        static float MouseAxis(string name, string fallback)
        {
            try { return Input.GetAxisRaw(name); }
            catch (System.ArgumentException)
            {
                try { return Input.GetAxisRaw(fallback); }
                catch (System.ArgumentException) { return 0f; }
            }
        }

        // The view the player sees: the outside / nose camera, or the seat's.
        internal static bool View(out Vector3 position, out Quaternion rotation)
        {
            if (FlightCamera.OffSeat) { position = FlightCamera.CameraPosition; rotation = FlightCamera.CameraRotation; return true; }
            var camera = Camera.main;
            position = camera != null ? camera.transform.position : Vector3.zero;
            rotation = camera != null ? camera.transform.rotation : Quaternion.identity;
            return camera != null;
        }

        internal static Vector3 CursorDirection(Quaternion view) => view * Quaternion.Euler(-sCursorPitch, sCursorYaw, 0f) * Vector3.forward;

        // ---- turrets (every frame, LateUpdate after the ship's frame is placed) ------------------------------------

        internal static void Frame()
        {
            // the aim point: for the PDCs, and for the torpedoes (their lock) at their own range
            if (Weapons.Aiming) FindAimPoint();
            if (sTurrets.Count == 0) return;
            bool aiming = Weapons.Allowed && Weapons.Mode == WeaponMode.Pdc;
            float slew = Mathf.Max(1f, Plugin.WeaponsPdcSlewRate.Value) * Time.deltaTime;
            int onTarget = 0;
            for (int i = sTurrets.Count - 1; i >= 0; i--)
            {
                var t = sTurrets[i];
                // cut off or gone: no longer driven
                if (t.Placed && (t.Truss == null || !PdcTurrets.OnBoard(t.Name)))
                {
                    // a placed turret whose hull part was cut loose: out (it rides that part away)
                    Plugin.Log.LogInfo($"[Weapons] placed PDC '{t.Name}' is off the ship; out.");
                    sTurrets.RemoveAt(i);
                    continue;
                }
                if (t.Truss == null || t.Body == null || t.Barrel == null || t.Frame == null || t.Truss.parent != t.Frame)
                {
                    Plugin.Log.LogInfo($"[Weapons] PDC '{t.Name}' is no longer on its mount; left alone.");
                    Lost = true;
                    sTurrets.RemoveAt(i);
                    continue;
                }
                t.State = TurretState.Rest;
                float trussTo = 0f, bodyTo = 0f;
                var bodyWorld = t.Body.position;
                bool sees = aiming && Sees(t, bodyWorld);
                if (sees && !Solve(t, t.Frame.InverseTransformPoint(AimPoint), out trussTo, out bodyTo))
                {
                    sees = false;
                    NoteBlocked(t, "out of its turning range");
                }
                if (!sees)
                {
                    trussTo = bodyTo = 0f;
                    if (!t.Driven) continue;
                }
                t.TrussAngle = Mathf.MoveTowardsAngle(t.TrussAngle, trussTo, slew);
                t.BodyAngle = Mathf.MoveTowards(t.BodyAngle, bodyTo, slew);
                Place(t);
                bool atRest = Mathf.Abs(t.TrussAngle) < 0.01f && Mathf.Abs(t.BodyAngle) < 0.01f;
                t.Driven = sees || !atRest;
                if (sees)
                {
                    bool on = Vector3.Angle(t.PointingWorld, AimPoint - t.MuzzleWorld) < 1.5f;
                    t.State = on ? TurretState.OnTarget : TurretState.Tracking;
                    if (on) onTarget++;
                }
            }
            OnTarget = onTarget;
        }

        // The truss and body angles that point the barrel at a point (all in Frame's space). The truss turn decides the
        // plane the barrel can sweep (the plane across the turned body axis); the body turn then points it in that plane.
        // Of the two truss turns that put the point in that plane, the one needing the smaller body turn (then the nearer)
        // is taken. False when the point can't be reached within the body's limit.
        static bool Solve(Turret t, Vector3 target, out float truss, out float body)
        {
            truss = body = 0f;
            var a = t.TrussAxis;
            var b = t.BodyAxis;
            var bPar = Vector3.Dot(b, a) * a;
            var bPerp = b - bPar;
            float bPerpLen = bPerp.magnitude;
            if (bPerpLen < 1e-3f) return false;
            var u = bPerp / bPerpLen;
            var w = Vector3.Cross(a, u);
            bool found = false;
            // the body's pivot moves with the truss turn: solved twice, from the current pose then from the first answer
            float guess = t.TrussAngle;
            for (int pass = 0; pass < 2; pass++)
            {
                var pivot = t.TrussCenter + Quaternion.AngleAxis(guess, a) * (t.BodyPos - t.TrussCenter);
                var d = (target - pivot).normalized;
                // the turned body axis must be square to the direction: cos(alpha) x + sin(alpha) y = c
                float c = -Vector3.Dot(bPar, d) / bPerpLen;
                float x = Vector3.Dot(u, d), y = Vector3.Dot(w, d);
                float rho = Mathf.Sqrt(x * x + y * y);
                if (rho < 1e-4f || Mathf.Abs(c) > rho) return false;
                float phi = Mathf.Atan2(y, x), spread = Mathf.Acos(Mathf.Clamp(c / rho, -1f, 1f));
                found = false;
                float best = float.MaxValue;
                for (int s = -1; s <= 1; s += 2)
                {
                    float alpha = Mathf.DeltaAngle(0f, (phi + s * spread) * Mathf.Rad2Deg);
                    var q = Quaternion.AngleAxis(alpha, a);
                    var bNow = q * b;
                    var fNow = q * t.Pointing;
                    float beta = Mathf.Atan2(Vector3.Dot(d, Vector3.Cross(bNow, fNow)), Vector3.Dot(d, fNow)) * Mathf.Rad2Deg;
                    if (beta < t.MinBody || beta > t.MaxBody) continue;
                    float cost = Mathf.Abs(beta) + 0.25f * Mathf.Abs(Mathf.DeltaAngle(t.TrussAngle, alpha));
                    if (cost < best) { best = cost; truss = alpha; body = beta; found = true; }
                }
                if (!found) return false;
                guess = truss;
            }
            return found;
        }

        static void Place(Turret t)
        {
            var qT = Quaternion.AngleAxis(t.TrussAngle, t.TrussAxis);
            var c = t.TrussCenter;
            // the truss turns about its long axis, carrying the body and barrel
            var bodyPos = c + qT * (t.BodyPos - c);
            var barrelPos = c + qT * (t.BarrelPos - c);
            // the body turns about its own (turned) axis through its pivot, carrying the barrel
            var qB = Quaternion.AngleAxis(t.BodyAngle, qT * t.BodyAxis);
            barrelPos = bodyPos + qB * (barrelPos - bodyPos);
            var frameRot = t.Frame.rotation;
            t.Truss.SetPositionAndRotation(t.Frame.TransformPoint(c + qT * (t.TrussPos - c)), frameRot * (qT * t.TrussRot));
            t.Body.SetPositionAndRotation(t.Frame.TransformPoint(bodyPos), frameRot * (qB * qT * t.BodyRot));
            t.Barrel.SetPositionAndRotation(t.Frame.TransformPoint(barrelPos), frameRot * (qB * qT * t.BarrelRot));
            t.PointingWorld = t.Frame.TransformDirection(qB * qT * t.Pointing);
            t.MuzzleWorld = t.Barrel.position + t.PointingWorld * t.BarrelHalf;
        }

        // Only the own ship blocks a turret's line of fire (past its own pieces): anything else in the way is the target's
        // side (the hull an enemy turret sits on, a station, debris), and rounds that hit it hit something worth hitting.
        // (Before, any other collider blocked: with the aim assist on an enemy turret, the ship it sits on blocked every
        // turret, and they all went back to rest.) The hits come unordered, so every one is looked at.
        static bool Sees(Turret t, Vector3 from)
        {
            var to = AimPoint - from;
            float distance = to.magnitude - 0.5f;
            if (distance <= 0f) return true;
            int n = Physics.RaycastNonAlloc(from, to / (distance + 0.5f), sHits, distance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = sHits[i].collider;
                if (c == null) continue;
                if (FlightSeat.PlayerCollider != null && c == FlightSeat.PlayerCollider) continue;
                if (c == AimCollider || EnemyTurrets.IsEnemy(c)) continue;
                if (c.name.StartsWith(t.Prefix, System.StringComparison.OrdinalIgnoreCase)) continue;
                if (t.Placed && c.transform.IsChildOf(t.Frame)) continue;          // a placed turret's own base, drum, barrels
                var part = c.GetComponentInParent<StructurePart>();
                if (part == null || !FlightModel.IsShipPart(part)) continue;       // not the own ship
                if (part.name.StartsWith(t.Prefix, System.StringComparison.OrdinalIgnoreCase)) continue;
                NoteBlocked(t, $"own part '{part.name}' in the way");
                return false;
            }
            return true;
        }

        // Diagnostic ([Space] DebugPrint): why a turret can't fire at the aim point, logged when it changes (at most once a second per turret).
        static readonly Dictionary<Turret, (string part, float at)> sBlocked = new Dictionary<Turret, (string, float)>();
        static void NoteBlocked(Turret t, string part)
        {
            if (!Plugin.SpaceDebugPrint.Value) return;
            if (sBlocked.TryGetValue(t, out var last) && (last.part == part || Time.time - last.at < 1f)) return;
            sBlocked[t] = (part, Time.time);
            Plugin.Log.LogInfo($"[Weapons] PDC '{t.Name}' can't see the aim point ({(AimName.Length > 0 ? AimName : "a point in space")}): {part}.");
        }

        static void FindAimPoint()
        {
            bool torpedoes = Weapons.Mode == WeaponMode.Torpedo && !Weapons.ArmsMode;
            float range = Mathf.Max(50f, torpedoes ? Plugin.WeaponsTorpedoRange.Value : Plugin.WeaponsPdcRange.Value);
            if (!View(out var position, out var rotation)) return;
            var dir = CursorDirection(rotation);
            AimHit = false;
            AimCollider = null;
            AimPoint = position + dir * range;
            // PDC aim assist: an enemy turret inside the reticle is the target
            if (Weapons.Mode == WeaponMode.Pdc && Plugin.WeaponsPdcAimAssist.Value
                && EnemyTurrets.InReticle(position, dir, Mathf.Max(0.005f, BoxTan), range, out var at, out var enemy, out var enemyName))
            {
                AimPoint = at; AimHit = true; AimCollider = enemy; AimName = enemyName;
                return;
            }
            if (Cast(position, dir, range)) return;
            // torpedoes: anything inside the box will do (a grid of rays over it, the nearest the middle first)
            if (!torpedoes) return;
            var right = rotation * Vector3.right;
            var up = rotation * Vector3.up;
            float tan = Mathf.Max(0.005f, BoxTan);
            for (int ring = 1; ring <= 3; ring++)
                for (int gx = -ring; gx <= ring; gx++)
                    for (int gy = -ring; gy <= ring; gy++)
                    {
                        if (Mathf.Max(Mathf.Abs(gx), Mathf.Abs(gy)) != ring) continue;
                        var d = (dir + right * (tan * gx / 3f) + up * (tan * gy / 3f)).normalized;
                        if (Cast(position, d, range)) return;
                    }
        }

        // How wide the reticle (the PDC's ring, the torpedoes' box) is, half of it, as the tangent of its angle off the
        // middle of the view: set by the HUD as it draws it.
        internal static float BoxTan = 0.03f;

        // The nearest thing a ray from the eye meets that is not the own ship: the aim point on it.
        static bool Cast(Vector3 position, Vector3 dir, float range)
        {
            int n = Physics.RaycastNonAlloc(position, dir, sHits, range, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var hit = sHits[i];
                if (hit.distance >= best || hit.collider == null) continue;
                var part = hit.collider.GetComponentInParent<StructurePart>();
                // our own ship; flying the tow truck, the truck (the ship being towed is a target)
                if (TowTruck.Present ? TowTruck.IsTruck(hit.collider) : part != null && FlightModel.IsShipPart(part)) continue;
                if (FlightSeat.PlayerCollider != null && hit.collider == FlightSeat.PlayerCollider) continue;
                best = hit.distance;
                AimPoint = hit.point;
                AimHit = true;
                AimCollider = hit.collider;
                AimName = part != null ? part.name : hit.collider.name;
            }
            return AimHit;
        }

        internal static void LogNoneOnce()
        {
            if (sLoggedNone || sTurrets.Count > 0) return;
            sLoggedNone = true;
            Plugin.Log.LogInfo("[Weapons] no PDC turrets found on this ship (looked for PDC_<name>_New_Truss, _Body_01 and _Barrel_01).");
        }
    }
}
