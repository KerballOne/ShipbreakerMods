using System.Linq;
using UnityEngine;

namespace CinematicCam
{
    // Line of sight, so a planned camera is not behind a wall (or inside one).
    //   - Clear: rays from the camera to the point(s) looked at; blocked by the first collider that is not the
    //     target's own (nor the player's).
    //   - Inside: the camera itself in a collider that is not the target's.
    //   - FindClear: from a blocked spot, the nearest clear one, searched upward and toward the target.
    //   - Watch: during a shot, logs when the view to the target becomes blocked or clears, and by what.
    // Physics only knows colliders: something drawn with none (thin glowing panels, holograms) is not seen.
    internal static class Sight
    {
        const float SubjectSlack = 3f;      // m: what is this close to the point looked at is the subject, not in its way
        static string Root(Transform t) { while (t.parent != null) t = t.parent; return t.name; }

        static bool Ours(Transform hit, Transform? target)
        {
            if (target != null && (hit == target || hit.IsChildOf(target))) return true;
            var root = Root(hit);
            return root == "Player" || root.StartsWith("GameCameras");
        }

        internal static bool Clear(Vector3 from, Vector3 to, Transform? target, out string blocker, out float at)
        {
            blocker = ""; at = 0f;
            var dir = to - from;
            float dist = dir.magnitude;
            if (dist < 0.5f) return true;
            var hits = Physics.RaycastAll(from, dir / dist, dist, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance);
            foreach (var h in hits)
            {
                if (h.collider == null || Ours(h.collider.transform, target)) continue;
                if (h.distance > dist - SubjectSlack) continue;     // within 3 m of the point looked at: the subject itself
                blocker = $"'{h.collider.name}' (in '{Root(h.collider.transform)}')";
                at = h.distance;
                return false;
            }
            return true;
        }

        internal static bool Inside(Vector3 p, Transform? target, out string what)
        {
            what = "";
            foreach (var c in Physics.OverlapSphere(p, 1.5f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (c == null || Ours(c.transform, target)) continue;
                what = $"'{c.name}' (in '{Root(c.transform)}')";
                return true;
            }
            return false;
        }

        // A clear spot near 'camera' with a view of 'look': the camera itself if clear, else the first clear one
        // going up (up to 120 m) and toward the target (up to half the way). Null if none.
        internal static Vector3? FindClear(Vector3 camera, Vector3 look, Transform? target, out string note)
        {
            note = "";
            bool inSomething = Inside(camera, target, out var inside);
            string b0 = ""; float d0 = 0f;
            if (!inSomething && Clear(camera, look, target, out b0, out d0)) return camera;
            string why = inside.Length > 0 ? $"inside {inside}" : $"view blocked by {b0} {d0:0} m out";
            // first close by: the nearest clear spot within 6 m, every way (inside a ship there is no room to go far)
            for (float r = 0.5f; r <= 6f; r += r < 2f ? 0.5f : 1f)
                for (int x = -1; x <= 1; x++)
                    for (int y = -1; y <= 1; y++)
                        for (int z = -1; z <= 1; z++)
                        {
                            if (x == 0 && y == 0 && z == 0) continue;
                            var p = camera + new Vector3(x, y, z).normalized * r;
                            if (Inside(p, target, out _)) continue;
                            if (!Clear(p, look, target, out _, out _)) continue;
                            note = $"{why}; moved {r:0.0} m to {p}";
                            return p;
                        }
            for (float toward = 0f; toward <= 0.5f; toward += 0.1f)
                for (float up = 0f; up <= 120f; up += 10f)
                {
                    var p = camera + Vector3.up * up + (look - camera) * toward;
                    if (Inside(p, target, out _)) continue;
                    if (!Clear(p, look, target, out _, out _)) continue;
                    note = $"{why}; moved {up:0} m up and {toward * 100f:0}% of the way in, to {p}";
                    return p;
                }
            note = $"{why}; no clear spot found nearby";
            return null;
        }

        // ---- during a shot -----------------------------------------------------------------------------------------

        static float sNextWatch, sBlockedSince = -1f;
        static string sBlocker = "";

        internal static void Watch(Vector3 camera, Vector3 look, Transform? target, float clock)
        {
            if (Time.unscaledTime < sNextWatch) return;
            sNextWatch = Time.unscaledTime + 0.25f;
            bool clear = Clear(camera, look, target, out var blocker, out var at);
            if (!clear && sBlockedSince < 0f)
            {
                sBlockedSince = clock; sBlocker = blocker;
                Plugin.Log.LogInfo($"[Director] sight: at {clock:0.0} s the view to the target is BLOCKED by {blocker}, {at:0} m from the camera at {camera}.");
            }
            else if (clear && sBlockedSince >= 0f)
            {
                Plugin.Log.LogInfo($"[Director] sight: at {clock:0.0} s the view is clear again (blocked {clock - sBlockedSince:0.0} s by {sBlocker}).");
                sBlockedSince = -1f;
            }
        }

        internal static void ResetWatch() { sBlockedSince = -1f; sNextWatch = 0f; }
    }
}
