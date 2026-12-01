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
            sDoneSaid = false;
            if (type == Director.ShotType.Path)
            {
                if (Slots.Keys.Count < 2) { Director.Say($"slot {Slots.Current} needs at least 2 keyframes (A adds one)."); return false; }
                Weigh();
                Director.Say($"playing slot {Slots.Current}: {Slots.Keys.Count} keyframes over {Slots.Seconds:0} s.");
                return true;
            }

            if (!Aim(out var hit, out var target))
            {
                Director.Say("nothing at the center of the screen to track (aim the free camera at it, within 5 km).");
                return false;
            }
            sTarget = target;
            sPivotLocal = target.InverseTransformPoint(hit);
            var pivot = Pivot;
            switch (type)
            {
                case Director.ShotType.Orbit:
                    sOrbitOffset = Director.Position - pivot;
                    sOrbitAngle = 0f;
                    sOrbitRate = Plugin.OrbitSpeed.Value;
                    sOrbitScale = 1f;
                    break;
                case Director.ShotType.Chase:
                    sOffsetLocal = target.InverseTransformPoint(Director.Position);
                    sRotationLocal = Quaternion.Inverse(target.rotation) * Director.Rotation;
                    break;
            }
            Director.Say($"{type} on '{target.name}', {Vector3.Distance(Director.Position, pivot):0} m away.");
            return true;
        }

        internal static void Stop() { sTarget = null; }

        // An armed shot rolling: from its start again (the setup taken when it was armed stays).
        internal static void Restart() { sTime = 0f; sDoneSaid = false; }

        // What is at the middle of the screen: the moving body it belongs to (so the shot follows it) and the point hit.
        static bool Aim(out Vector3 point, out Transform target)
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
            if (sType == Director.ShotType.Path) { EvaluatePath(); return; }
            if (sTarget == null) { Director.StopShot("the target is gone, shot stopped."); return; }

            var pivot = Pivot;
            switch (sType)
            {
                case Director.ShotType.Orbit:
                {
                    float ramp = Mathf.SmoothStep(0f, 1f, sTime / 1.5f);      // ease into the turn
                    sOrbitAngle += sOrbitRate * ramp * dt;
                    Director.Position = pivot + Quaternion.AngleAxis(sOrbitAngle, Vector3.up) * sOrbitOffset * sOrbitScale;
                    Director.Rotation = Quaternion.LookRotation(pivot - Director.Position, Vector3.up);
                    break;
                }
                case Director.ShotType.Chase:
                {
                    var wantPos = sTarget.TransformPoint(sOffsetLocal);
                    var wantRot = sTarget.rotation * sRotationLocal;
                    // the first frame of a shot starts on its spot (an armed chase's target has moved since it was armed)
                    float k = sTime <= dt ? 1f : Follow(Plugin.ChaseLag.Value, dt);
                    Director.Position = Vector3.Lerp(Director.Position, wantPos, k);
                    Director.Rotation = Quaternion.Slerp(Director.Rotation, wantRot, k);
                    break;
                }
                case Director.ShotType.Tripod:
                {
                    var to = pivot - Director.Position;
                    if (to.sqrMagnitude < 0.01f) break;
                    var want = Quaternion.LookRotation(to, Vector3.up);
                    Director.Rotation = Quaternion.Slerp(Director.Rotation, want, Follow(Plugin.TripodLag.Value, dt));
                    break;
                }
            }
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
