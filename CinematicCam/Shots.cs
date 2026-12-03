using System.Collections.Generic;
using UnityEngine;

namespace CinematicCam
{
    // The four kinds of shot. Each one writes Director.Position / Rotation / Fov once a frame, just before drawing,
    // so it sees the target where the game has put it for this frame. Everything runs on real time, so slow motion
    // slows the world but not the camera.
    internal static class Shots
    {
        static Director.ShotType sType;
        static float sTime;

        // tracking shots: the thing aimed at, and the point on it, in its own axes
        static Transform? sTarget;
        static Vector3 sPivotLocal;
        static Vector3 sOffsetLocal;                // Chase: the camera in the target's axes
        static Quaternion sRotationLocal;           // Chase: the camera's aim in the target's axes
        static Vector3 sOffsetWorld, sUpWorld;      // Chase with no turn: camera minus pivot and its up, world axes
        static Vector3 sFlat0;                      //   its starting direction around the ship (flat, across the up)
        static float sElevation0, sRadius;          //   its starting height above that, in degrees, and its distance
        static Vector3 sLag, sLagVel, sLastPivot, sLastVel;   // momentum: the camera's lag behind the ship's speed changes
        static bool sHaveLast, sHaveVel;
        static Vector3 sOrbitOffset;                // Orbit: camera minus pivot, in world axes, at angle 0
        static float sOrbitAngle, sOrbitRate, sOrbitScale;

        // Path
        static readonly List<float> sSegmentEnd = new List<float>();   // cumulative weights
        static bool sDoneSaid;

        static Vector3 Pivot => sTarget != null ? sTarget.TransformPoint(sPivotLocal) : sPivotLocal;

        internal static bool Start(Director.ShotType type)
        {
            sType = type;
            sTime = 0f;
            Handheld.Restart();          // the script's snap zooms count from the start of the shot
            Scan.Restart();
            Pickup.Restart();
            Sight.ResetWatch();
            Particles.Reset();
            sDoneSaid = false;
            if (type == Director.ShotType.FirstPerson)
            {
                sTarget = null;
                Director.Say("first-person shot: your own view, HUD and tool as they are.");
                return true;
            }
            if (type == Director.ShotType.Path)
            {
                if (Slots.Keys.Count < 2) { Director.Say("a path needs at least 2 keyframes: fly somewhere and add one.", bad: true); return false; }
                Weigh();
                Director.Say($"playing slot {Slots.Current}: {Slots.Keys.Count} keyframes over {Slots.Seconds:0} s.");
                return true;
            }

            if (type == Director.ShotType.Rig)
            {
                if (ForcedTarget == null) { Director.Say("a rig shot needs its ship: call it from the script (number, Enter)."); return false; }
                sTarget = ForcedTarget;
                sPivotLocal = sTarget.InverseTransformPoint(ForcedPivot);
                Rig.Begin();
                Director.Say($"rig on '{sTarget.name}'.");
                return true;
            }

            Transform target;
            Vector3 hit;
            if (ForcedTarget != null)
            {
                // a script shot's own target (the ship), whatever the camera's center line happens to hit
                target = ForcedTarget;
                hit = ForcedPivot;
            }
            else if (!Aim(out hit, out target))
            {
                Director.Say("nothing under the crosshair to follow (it reaches 5 km).", bad: true);
                return false;
            }
            sTarget = target;
            sPivotLocal = target.InverseTransformPoint(hit);
            var pivot = Pivot;
            // Tripod drift: the script's own (world m/s), else a slow slide sideways and a little in, scaled to the
            // distance, so a tracking shot of something parked is never a still frame
            float distance = Vector3.Distance(Director.Position, pivot);
            var toPivot = distance > 0.01f ? (pivot - Director.Position) / distance : Director.Rotation * Vector3.forward;
            var side = Vector3.Cross(Vector3.up, toPivot).normalized;
            sDrift = ForcedDrift ?? (side * 1f + toPivot * 0.35f) * (distance * Mathf.Max(Plugin.TripodDrift.Value, 0f));
            sZoomFrom = distance; sZoomFov = Director.Fov;
            switch (type)
            {
                case Director.ShotType.Orbit:
                    sOrbitAngle = 0f;
                    sOrbitRate = ForcedOrbitSpeed ?? Plugin.OrbitSpeed.Value;
                    sOrbitScale = 1f;
                    if (ForcedOrbitAxis.HasValue)
                    {
                        // around an axis of the target's own (the ship's long axis): everything kept in the target's axes,
                        // so the circle turns and moves with it
                        sOrbitAxisLocal = target.InverseTransformDirection(ForcedOrbitAxis.Value).normalized;
                        sOrbitOffsetLocal = target.InverseTransformDirection(Director.Position - pivot);
                        sOrbitUpLocal = target.InverseTransformDirection(Director.Rotation * Vector3.up);
                    }
                    else sOrbitAxisLocal = Vector3.zero;
                    sOrbitOffset = Director.Position - pivot;
                    break;
                case Director.ShotType.Chase:
                    sOffsetLocal = target.InverseTransformPoint(Director.Position);
                    sRotationLocal = Quaternion.Inverse(target.rotation) * Director.Rotation;
                    sOffsetWorld = Director.Position - pivot;
                    sUpWorld = target.up;      // the ship's up as it starts (its root turns with it), kept in world axes
                    {
                        float upPart = Vector3.Dot(sOffsetWorld, sUpWorld);
                        var flat = sOffsetWorld - sUpWorld * upPart;
                        sElevation0 = Mathf.Atan2(upPart, flat.magnitude) * Mathf.Rad2Deg;
                        sFlat0 = flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector3.Cross(sUpWorld, Vector3.right).normalized;
                        sRadius = sOffsetWorld.magnitude;
                    }
                    sLag = sLagVel = Vector3.zero; sHaveLast = false; sHaveVel = false;
                    break;
            }
            Director.Say($"{type} on something {Vector3.Distance(Director.Position, pivot):0} m away.");
            Plugin.Log.LogInfo($"[Director] target: {target.name}.");
            return true;
        }

        internal static void Stop() { sTarget = null; Cards.Show(); }
        internal static Transform? Target => sTarget;

        // Set by a script shot: its tracking target and point on it, and its own tripod drift (world m/s).
        internal static Transform? ForcedTarget;
        internal static Vector3 ForcedPivot;
        internal static Vector3? ForcedDrift;
        internal static bool ForcedZoomFollow;           // tripod: zoom in as the target gets farther, keeping its size
        static float sZoomFrom, sZoomFov;
        static Vector3 sDrift;
        internal static Vector3? ForcedOrbitAxis;        // orbit around this world direction, taken into the target's axes
        internal static float? ForcedOrbitSpeed;
        static Vector3 sOrbitAxisLocal, sOrbitOffsetLocal, sOrbitUpLocal = Vector3.up;
        internal static bool ForcedNoTurn;               // chase: follow the target's position only, not its turning
        internal static float? ForcedCrane;              // no-turn chase: degrees per second the camera climbs (- sinks)
        internal static float? ForcedMomentum;           // no-turn chase: the spring (1/s) holding the camera to the ship
                                                         // when the ship speeds up or slows down; it lags, then catches up
        internal static void ClearForced() { ForcedTarget = null; ForcedDrift = null; ForcedZoomFollow = false; ForcedOrbitAxis = null; ForcedOrbitSpeed = null; ForcedNoTurn = false; ForcedCrane = null; ForcedMomentum = null; }

        // An armed shot rolling: from its start again (the setup taken when it was armed stays).
        internal static void Restart() { sTime = 0f; sDoneSaid = false; Handheld.Restart(); Scan.Restart(); Pickup.Restart(); AimOrbit.Restart(); }

        // What is at the middle of the screen: the moving body it belongs to (so the shot follows it) and the point hit.
        internal static bool Aim(out Vector3 point, out Transform target)
        {
            point = Vector3.zero; target = null!;
            var hits = Physics.RaycastAll(Director.Position, Director.Rotation * Vector3.forward, 5000f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            foreach (var h in hits)
            {
                if (h.collider == null || h.distance >= best) continue;
                var t = h.rigidbody != null ? h.rigidbody.transform : h.collider.transform;
                if (IsPlayer(t)) continue;
                best = h.distance; point = h.point; target = t;
            }
            return target != null;
        }

        static bool IsPlayer(Transform t)
        {
            for (var p = t; p != null; p = p.parent) if (p.name == "Player") return true;
            return false;
        }

        // Pad kept by the camera during a shot: left stick in/out, right stick the orbit's speed.
        internal static void Adjust(float inOut, float rate, float dt)
        {
            if (sType != Director.ShotType.Orbit) return;
            sOrbitScale = Mathf.Clamp(sOrbitScale * Mathf.Exp(-inOut * dt * 0.5f), 0.05f, 20f);
            sOrbitRate += rate * dt * 15f;
        }

        internal static void Evaluate(float dt)
        {
            sTime += dt;
            if (Plugin.TraceParticles.Value) Particles.Trace(sTime);       // diagnostic: what particle effects play near the camera (a whole-scene search, off by default)
            Cards.Keep();                 // a script shot's 'hide cards'
            Scan.Tick(sTime);             // a script shot's scanner mode switches
            if (sType == Director.ShotType.Path) { EvaluatePath(); return; }
            if (sType == Director.ShotType.FirstPerson) return;      // nothing to move: your own view
            if (sTarget != null) Sight.Watch(Director.Position, Pivot, sTarget, sTime);
            if (sTarget == null) { Director.StopShot("the target is gone, shot stopped."); return; }

            Pickup.Before();
            var pivot = Pivot;
            switch (sType)
            {
                case Director.ShotType.Rig:
                {
                    Rig.Pose(sTime, dt, out var p, out var r, out var f);
                    Director.Position = p; Director.Rotation = r; Director.Fov = f;
                    break;
                }
                case Director.ShotType.Orbit:
                {
                    float ramp = Mathf.SmoothStep(0f, 1f, sTime / 1.5f);      // ease into the turn
                    sOrbitAngle += sOrbitRate * ramp * dt;
                    if (sOrbitAxisLocal != Vector3.zero)
                    {
                        // around the target's own axis, rolling with the circle
                        var turn = Quaternion.AngleAxis(sOrbitAngle, sOrbitAxisLocal);
                        Director.Position = pivot + sTarget.TransformDirection(turn * sOrbitOffsetLocal * sOrbitScale);
                        Director.Rotation = Quaternion.LookRotation(pivot - Director.Position, sTarget.TransformDirection(turn * sOrbitUpLocal));
                    }
                    else
                    {
                        Director.Position = pivot + Quaternion.AngleAxis(sOrbitAngle, Vector3.up) * sOrbitOffset * sOrbitScale;
                        Director.Rotation = Quaternion.LookRotation(pivot - Director.Position, Vector3.up);
                    }
                    break;
                }
                case Director.ShotType.Chase:
                {
                    // no turn: rides alongside at the same world offset, aimed at the ship, so the ship turns in the
                    // frame (a flip reads) instead of space turning behind it
                    // (with orbitspeed it also swings around the ship, about the camera's starting up, at that many
                    // degrees per second: from ahead of the ship to behind it, say, to see both sides of a burn)
                    // (crane: it also climbs or sinks at that many degrees per second, so it doesn't stay in one plane)
                    // (momentum: it keeps its speed a while when the ship's changes, so as the ship brakes the camera
                    // runs on past it toward where it is going, then eases back once it stops)
                    var offset = sOffsetWorld;
                    var look = pivot;
                    if (ForcedNoTurn)
                    {
                        var flat = Quaternion.AngleAxis((ForcedOrbitSpeed ?? 0f) * sTime, sUpWorld) * sFlat0;
                        float elev = Mathf.Clamp(sElevation0 + (ForcedCrane ?? 0f) * sTime, -80f, 80f) * Mathf.Deg2Rad;
                        offset = (flat * Mathf.Cos(elev) + sUpWorld * Mathf.Sin(elev)) * sRadius;
                        if (ForcedMomentum.HasValue && dt > 1e-5f)
                        {
                            float w = Mathf.Max(ForcedMomentum.Value, 0.01f);
                            if (sHaveLast)
                            {
                                // the ship's own rigidbody speed (smooth); else from how far it moved this frame
                                var body = sTarget.GetComponent<Rigidbody>();
                                var vel = body != null ? body.velocity : (pivot - sLastPivot) / dt;
                                if (sHaveVel)
                                {
                                    sLagVel -= vel - sLastVel;          // the camera keeps the speed the ship just lost
                                    sLagVel += (-2f * w * sLagVel - w * w * sLag) * dt;
                                    sLag += sLagVel * dt;
                                }
                                sLastVel = vel; sHaveVel = true;
                            }
                            sLastPivot = pivot; sHaveLast = true;
                            offset += sLag;
                            look = pivot + sLag * 0.3f;               // the aim leads a little toward where it drifts
                        }
                    }
                    var wantPos = ForcedNoTurn ? pivot + offset : sTarget.TransformPoint(sOffsetLocal);
                    var wantRot = ForcedNoTurn ? Quaternion.LookRotation(look - wantPos, sUpWorld) : sTarget.rotation * sRotationLocal;
                    // the first frame of a shot starts on its spot (an armed chase's target has moved since it was armed)
                    float k = sTime <= dt ? 1f : Follow(Plugin.ChaseLag.Value, dt);
                    Director.Position = Vector3.Lerp(Director.Position, wantPos, k);
                    Director.Rotation = Quaternion.Slerp(Director.Rotation, wantRot, k);
                    break;
                }
                case Director.ShotType.Tripod:
                {
                    float ramp = Mathf.SmoothStep(0f, 1f, sTime / 1.5f);      // ease into the drift
                    Director.Position += sDrift * (ramp * dt);
                    var to = pivot - Director.Position;
                    if (to.sqrMagnitude < 0.01f) break;
                    var want = Quaternion.LookRotation(to, Vector3.up);
                    Director.Rotation = Quaternion.Slerp(Director.Rotation, want, Follow(Plugin.TripodLag.Value, dt));
                    if (ForcedZoomFollow && sZoomFrom > 0.1f)
                    {
                        // the target's size on screen kept from the start (narrower as it gets farther, never wider)
                        float d = to.magnitude;
                        float fov = 2f * Mathf.Atan(Mathf.Tan(sZoomFov * 0.5f * Mathf.Deg2Rad) * sZoomFrom / Mathf.Max(d, 0.1f)) * Mathf.Rad2Deg;
                        Director.Fov = Mathf.Clamp(fov, 6f, sZoomFov);
                    }
                    break;
                }
            }
            Pickup.After(sTarget, dt);
            AimOrbit.After(sTarget, dt);
        }

        static float Follow(float lag, float dt) => lag <= 0f ? 1f : 1f - Mathf.Exp(-dt / (lag * 0.33f));

        // ---- Path ------------------------------------------------------------------------------------------------

        // Each stretch between keyframes gets time in proportion to how far it moves, plus some for how far it turns,
        // so the camera keeps an even pace and a pan on the spot still gets time.
        static void Weigh()
        {
            sSegmentEnd.Clear();
            var keys = Slots.Keys;
            float total = 0f, travel = 0f;
            for (int i = 0; i + 1 < keys.Count; i++) travel += Vector3.Distance(keys[i].Position, keys[i + 1].Position);
            float perDegree = Mathf.Max(travel, 1f) / Mathf.Max(keys.Count - 1, 1) / 90f;    // a 90 degree turn = an average move
            for (int i = 0; i + 1 < keys.Count; i++)
            {
                float d = Vector3.Distance(keys[i].Position, keys[i + 1].Position);
                float a = Quaternion.Angle(keys[i].Rotation, keys[i + 1].Rotation);
                float zoom = Mathf.Abs(Mathf.Log(keys[i + 1].Fov / Mathf.Max(keys[i].Fov, 1f))) * 60f;   // a 2x zoom ~ a 40 degree turn
                total += Mathf.Max(d + (a + zoom) * perDegree, 0.001f);
                sSegmentEnd.Add(total);
            }
        }

        static void EvaluatePath()
        {
            var keys = Slots.Keys;
            if (keys.Count < 2 || sSegmentEnd.Count != keys.Count - 1) { Director.StopShot("the path changed, shot stopped."); return; }
            float length = Mathf.Max(Slots.Seconds, 0.1f);
            float u = sTime / length;
            if (u >= 1f)
            {
                if (Plugin.LoopPath.Value) { sTime %= length; u = sTime / length; }
                else
                {
                    u = 1f;
                    if (!sDoneSaid) { sDoneSaid = true; Plugin.Log.LogInfo("[Director] path finished, holding on the last keyframe."); }
                }
            }
            if (Plugin.EaseInOut.Value) u = u * u * (3f - 2f * u);

            float s = u * sSegmentEnd[sSegmentEnd.Count - 1];
            int i = 0;
            while (i < sSegmentEnd.Count - 1 && s > sSegmentEnd[i]) i++;
            float start = i == 0 ? 0f : sSegmentEnd[i - 1];
            float t = Mathf.Clamp01((s - start) / Mathf.Max(sSegmentEnd[i] - start, 1e-6f));

            Key k1 = keys[i], k2 = keys[i + 1];
            Key k0 = i > 0 ? keys[i - 1] : Mirror(k2, k1);
            Key k3 = i + 2 < keys.Count ? keys[i + 2] : Mirror(k1, k2);

            Director.Position = Centripetal(k0.Position, k1.Position, k2.Position, k3.Position, t);
            var forward = Uniform(Fwd(k0), Fwd(k1), Fwd(k2), Fwd(k3), t);
            var up = Uniform(Up(k0), Up(k1), Up(k2), Up(k3), t);
            if (forward.sqrMagnitude > 1e-6f && up.sqrMagnitude > 1e-6f) Director.Rotation = Quaternion.LookRotation(forward, up);
            Director.Fov = Mathf.Clamp(Mathf.Exp(Uniform(Mathf.Log(k0.Fov), Mathf.Log(k1.Fov), Mathf.Log(k2.Fov), Mathf.Log(k3.Fov), t)), 4f, 100f);
        }

        static Vector3 Fwd(Key k) => k.Rotation * Vector3.forward;
        static Vector3 Up(Key k) => k.Rotation * Vector3.up;

        // A made-up keyframe beyond the end of the path: `next` mirrored through `at`, so the path starts and ends
        // heading straight for its neighbor.
        static Key Mirror(Key next, Key at) =>
            new Key(2f * at.Position - next.Position,
                    at.Rotation * Quaternion.Inverse(next.Rotation) * at.Rotation,
                    Mathf.Max(at.Fov * at.Fov / Mathf.Max(next.Fov, 1f), 1f));

        // Centripetal Catmull-Rom (no loops or overshoot when keyframes are unevenly spaced).
        static Vector3 Centripetal(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t0 = 0f;
            float t1 = t0 + Knot(p0, p1);
            float t2 = t1 + Knot(p1, p2);
            float t3 = t2 + Knot(p2, p3);
            float tt = Mathf.Lerp(t1, t2, t);
            var a1 = Blend(p0, p1, t0, t1, tt);
            var a2 = Blend(p1, p2, t1, t2, tt);
            var a3 = Blend(p2, p3, t2, t3, tt);
            var b1 = Blend(a1, a2, t0, t2, tt);
            var b2 = Blend(a2, a3, t1, t3, tt);
            return Blend(b1, b2, t1, t2, tt);
        }

        static float Knot(Vector3 a, Vector3 b) => Mathf.Max(Mathf.Sqrt(Vector3.Distance(a, b)), 1e-3f);

        static Vector3 Blend(Vector3 a, Vector3 b, float ta, float tb, float t) =>
            (tb - t) / (tb - ta) * a + (t - ta) / (tb - ta) * b;

        static Vector3 Uniform(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        static float Uniform(float p0, float p1, float p2, float p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        // Points along the path, for the overlay's preview dots.
        internal static IEnumerable<Vector3> Preview(int count)
        {
            var keys = Slots.Keys;
            if (keys.Count < 2) yield break;
            for (int i = 0; i + 1 < keys.Count; i++)
            {
                Key k1 = keys[i], k2 = keys[i + 1];
                Key k0 = i > 0 ? keys[i - 1] : Mirror(k2, k1);
                Key k3 = i + 2 < keys.Count ? keys[i + 2] : Mirror(k1, k2);
                int n = Mathf.Max(count / (keys.Count - 1), 2);
                for (int j = 1; j < n; j++) yield return Centripetal(k0.Position, k1.Position, k2.Position, k3.Position, j / (float)n);
            }
        }
    }
}
