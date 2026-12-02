using System.Collections.Generic;
using UnityEngine;

namespace CinematicCam
{
    // A long-lens documentary look, on top of any shot: a hand-held shake, and snap zooms (the zoom snapped to a new
    // field of view in a fraction of a second, overshooting a touch and settling, with a small jolt).
    //
    // It only changes the picture (the camera's final aim and zoom), never the shot's own pose, so tracking and
    // paths are not thrown off by it.
    //   script:  shake 1             strength (1 = a steady hand on a long lens; 0 = off)
    //            snap 2.5 5 0.25     at 2.5 s into the shot, zoom to FOV 5 over 0.25 s (as many as you like)
    //   pad:     Back + LT           shake on / off;   Back + RT   snap zoom in to half the field of view
    internal static class Handheld
    {
        internal static float Shake;                    // strength; 0 = off
        static readonly List<(float at, float fov, float over)> sSnaps = new List<(float, float, float)>();
        static int sNextSnap;
        static float sClock;                            // seconds since the shot (or free camera) started
        static float sSnapFrom, sSnapTo, sSnapStart = -1f, sSnapOver;
        static float sJolt;                             // a decaying bump at each snap
        static float sZoomFactor = 1f;                  // the snap zoom, as a factor on the shot's own field of view
        static float sSeed = Random.value * 100f;

        internal static void SetScript(float shake, IEnumerable<(float at, float fov, float over)> snaps)
        {
            Shake = shake;
            sSnaps.Clear();
            sSnaps.AddRange(snaps);
            sSnaps.Sort((a, b) => a.at.CompareTo(b.at));
            Restart();
        }

        internal static void ClearScript() { sSnaps.Clear(); Restart(); }

        // A shot (re)starting: the snaps count from here, the zoom back to the shot's own.
        internal static void Restart()
        {
            sClock = 0f; sNextSnap = 0; sSnapStart = -1f; sZoomFactor = 1f; sJolt = 0f;
        }

        internal static void ToggleShake()
        {
            Shake = Shake > 0f ? 0f : 1f;
            Director.Say($"hand-held shake {(Shake > 0f ? "on" : "off")}.");
        }

        // Back + RT: snap to half the field of view now (again: half again).
        internal static void SnapIn()
        {
            float now = Director.Fov * sZoomFactor;
            StartSnap(now, Mathf.Max(now * 0.5f, 3f), 0.22f);
        }

        static void StartSnap(float from, float to, float over)
        {
            sSnapFrom = from; sSnapTo = to; sSnapOver = Mathf.Max(over, 0.05f); sSnapStart = sClock;
            sJolt = 1f;
        }

        // Each drawn frame: the final aim and field of view from the shot's own.
        internal static void Apply(ref Quaternion rotation, ref float fov, float dt)
        {
            sClock += dt;
            float shotFov = fov;

            // scripted snaps, as their time comes
            while (sNextSnap < sSnaps.Count && sClock >= sSnaps[sNextSnap].at)
            {
                var s = sSnaps[sNextSnap++];
                StartSnap(shotFov * sZoomFactor, s.fov, s.over);
            }
            if (sSnapStart >= 0f)
            {
                float u = (sClock - sSnapStart) / sSnapOver;
                float target;
                if (u < 1f)
                {
                    // fast ease-out with an 8% overshoot past the new zoom
                    float e = 1f - (1f - u) * (1f - u) * (1f - u);
                    target = Mathf.Lerp(sSnapFrom, sSnapTo * 0.92f, e);
                }
                else
                {
                    // settle from the overshoot to the new zoom over 0.3 s
                    float v = Mathf.Clamp01((u - 1f) * sSnapOver / 0.3f);
                    target = Mathf.Lerp(sSnapTo * 0.92f, sSnapTo, v * v * (3f - 2f * v));
                    if (v >= 1f) sSnapStart = -1f;
                }
                sZoomFactor = target / Mathf.Max(shotFov, 0.1f);
            }
            fov = Mathf.Clamp(shotFov * sZoomFactor, 2f, 100f);

            // shake: a slow hand drift and a faster jitter, in degrees, a little less as the lens gets longer, plus
            // the snap's jolt
            sJolt = Mathf.Max(0f, sJolt - dt * 4f);
            if (Shake <= 0f && sJolt <= 0f) return;
            float lens = Mathf.Clamp(fov / 40f, 0.25f, 1f);
            float amp = Shake * 0.55f * lens + sJolt * sJolt * 0.8f * lens;
            float t = sClock;
            float N(float f, float o) => (Mathf.PerlinNoise(t * f + o, sSeed) - 0.5f) * 2f;
            var euler = new Vector3(
                (N(0.55f, 0f) * 1f + N(5.5f, 10f) * 0.18f) * amp,
                (N(0.45f, 20f) * 1f + N(6.5f, 30f) * 0.18f) * amp,
                (N(0.35f, 40f) * 0.4f) * amp);
            rotation = rotation * Quaternion.Euler(euler);
        }
    }
}
