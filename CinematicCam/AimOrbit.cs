using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CinematicCam
{
    // A shot around the point the pilot aimed at (TheExpanse's torpedo lock), wherever that is:
    //
    //   aimorbit 220 | 12 | -45 60 | 6 | 45
    //          meters from the point | degrees above it | from and to: degrees around it, 0 = the side facing your ship,
    //          + counterclockwise seen from above | degrees per second | field of view
    //
    // Until a torpedo flies it uses the live aim point, from then on that torpedo's lock. Only read, by reflection, from
    // TheExpanse (nothing of it is patched). If something stands between the point and the camera, the camera comes in.
    internal static class AimOrbit
    {
        const float Closest = 60f;
        static bool sOn;
        static float sDistance, sHeight, sFrom, sTo, sSpeed, sFov;

        static bool sStarted, sLocked, sWarned;
        static Vector3 sPoint, sToShip;
        static float sAngle, sOut, sNextLook, sTime;
        static PropertyInfo? sLastLock, sAimPoint;
        static bool sLooked;

        internal static void SetScript(float distance, float height, float from, float to, float speed, float fov)
        {
            sOn = true; sDistance = distance; sHeight = height; sFrom = from; sTo = to; sSpeed = Mathf.Abs(speed); sFov = fov;
            Restart();
        }
        internal static void Clear() { sOn = false; Restart(); }
        internal static void Restart() { sStarted = sLocked = sWarned = false; sNextLook = 0f; sTime = 0f; }

        static void Find()
        {
            if (sLooked) return;
            sLooked = true;
            sLastLock = AccessTools.Property(AccessTools.TypeByName("TheExpanse.Torpedo"), "LastLock");
            sAimPoint = AccessTools.Property(AccessTools.TypeByName("TheExpanse.Pdc"), "AimPoint");
            Plugin.Log.LogInfo($"[Director] aimorbit: TheExpanse's torpedo lock {(sLastLock != null ? "found" : "NOT found")}, aim point {(sAimPoint != null ? "found" : "NOT found")}.");
        }

        // After the shot's own pose: the camera around the aim point instead.
        internal static void After(Transform ship, float dt)
        {
            if (!sOn) return;
            try { Run(ship, dt); }
            catch (Exception e) { sOn = false; Plugin.Log.LogError("[Director] aimorbit: " + e); }
        }

        static void Run(Transform ship, float dt)
        {
            Find();
            if (!sLocked)
            {
                Vector3? point = null;
                if (Time.unscaledTime >= sNextLook)
                {
                    sNextLook = Time.unscaledTime + 0.1f;
                    foreach (var go in SceneManager.GetActiveScene().GetRootGameObjects())
                        if (go != null && go.name == "TheExpanse_Torpedo" && sLastLock?.GetValue(null) is Vector3 l) { point = l; sLocked = true; break; }
                }
                if (point == null && !sStarted && sAimPoint?.GetValue(null) is Vector3 a && a != Vector3.zero) point = a;
                if (point == null && !sStarted)
                {
                    if (!sWarned) { sWarned = true; Plugin.Log.LogWarning("[Director] aimorbit: no aim point yet (pick TORP and aim)."); }
                    return;
                }
                if (point != null && (!sStarted || Vector3.Distance(point.Value, sPoint) > 1f))
                {
                    sPoint = point.Value;
                    sToShip = Vector3.ProjectOnPlane(ship.position - sPoint, Vector3.up);
                    sToShip = sToShip.sqrMagnitude > 1f ? sToShip.normalized : Vector3.forward;
                    if (!sStarted) { sAngle = sFrom; sTime = 0f; sOut = sDistance; }
                    sStarted = true;
                    Plugin.Log.LogInfo($"[Director] aimorbit: around {sPoint} ({(sLocked ? "the torpedo's lock" : "the aim point, no torpedo yet")}), {Vector3.Distance(ship.position, sPoint):0} m from the ship.");
                }
            }

            // around at a steady speed, eased at both ends of the arc
            sTime += dt;
            float ramp = Mathf.SmoothStep(0f, 1f, sTime / 1.5f) * Mathf.Clamp01(Mathf.Abs(sTo - sAngle) / 8f);
            sAngle = Mathf.MoveTowards(sAngle, sTo, sSpeed * ramp * dt);

            var flat = Quaternion.AngleAxis(-sAngle, Vector3.up) * sToShip;
            float h = sHeight * Mathf.Deg2Rad;
            var dir = flat * Mathf.Cos(h) + Vector3.up * Mathf.Sin(h);
            // clear of the station's other parts (from a little off the surface hit, which is the point itself)
            float want = sDistance;
            if (Physics.SphereCast(sPoint + dir * 25f, 4f, dir, out var hit, Mathf.Max(sDistance - 25f, 1f), ~0, QueryTriggerInteraction.Ignore))
                want = Mathf.Max(Closest, 25f + hit.distance - 5f);
            sOut = Mathf.Lerp(sOut, want, 1f - Mathf.Exp(-dt / 0.6f));
            Director.Position = sPoint + dir * sOut;
            Director.Rotation = Quaternion.LookRotation(-dir, Vector3.up);
            Director.Fov = sFov;
        }
    }
}
