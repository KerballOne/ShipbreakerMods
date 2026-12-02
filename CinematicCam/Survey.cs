using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using BBI.Unity.Game;

namespace CinematicCam
{
    // A map of the level for writing the trailer script: where the ship is, how long it is and which way its nose
    // points, and every landmark (each scene root's name, position and size). Written to Shots\survey.txt the first
    // time the director camera turns on in a level (and again with Back + Y in the free camera). One scan, once.
    //
    // The ship: the moving parts (rigidbodies) in the bay that are not the player's, the Master Jack's or the
    // cameras'. Its long axis is the main axis of their positions; its stern is the end with the engines (parts named
    // like Engine / Thruster / Drive / Nozzle / Exhaust).
    internal static class Survey
    {
        internal static bool HaveShip;
        internal static Vector3 ShipCenter, ShipStern, ShipForward = Vector3.forward, ShipUp = Vector3.up;
        internal static float ShipLength = 60f;
        internal static Transform? ShipRoot;     // the ship's scene root (what tracking shots of the ship follow)
        static string sSurveyedScene = "";

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string F(Vector3 v) => string.Format(Inv, "({0:0.0}, {1:0.0}, {2:0.0})", v.x, v.y, v.z);

        internal static void OnEnter()
        {
            var scene = SceneManager.GetActiveScene().name;
            if (scene != sSurveyedScene) { sSurveyedScene = scene; Write(); }
            else FindShip(null, out _);
        }

        // The ship around a point (what the camera is aimed at), or in the bay; false if none found.
        internal static bool FindShip(Vector3? around, out string how)
        {
            // The ship is one scene root (the game spawns it as 'HierarchyParent(Clone)'): the root of what the camera is
            // aimed at, else that root. Only its own parts count, so nothing else in the bay stretches it.
            Transform? root = null;
            if (around.HasValue)
            {
                var hits = Physics.OverlapSphere(around.Value, 2f, ~0, QueryTriggerInteraction.Ignore);
                foreach (var h in hits)
                {
                    if (h == null || !Usable(h.transform)) continue;
                    var r = h.transform; while (r.parent != null) r = r.parent;
                    root = r; break;
                }
            }
            // Every piece cut loose is its own 'HierarchyParent(Clone)' too (the survey found about 170), so a small
            // root (a loose piece, or what the camera is aimed at) is replaced by the one with the most parts: the ship.
            if (root == null || root.GetComponentsInChildren<Renderer>().Length < 200)
            {
                Transform? best = null; int most = 0;
                for (int s = 0; s < SceneManager.sceneCount; s++)
                {
                    var scene = SceneManager.GetSceneAt(s);
                    if (!scene.isLoaded) continue;
                    foreach (var go in scene.GetRootGameObjects())
                    {
                        if (go == null || !go.activeInHierarchy || !go.name.StartsWith("HierarchyParent")) continue;
                        int n = go.GetComponentsInChildren<Renderer>().Length;
                        if (n > most) { most = n; best = go.transform; }
                    }
                }
                if (best != null && most >= 200) root = best;
            }
            List<Renderer> pick;   // the ship's parts: its renderers (the whole ship has one Rigidbody, on its root)
            if (root != null) pick = root.GetComponentsInChildren<Renderer>().Where(b => b != null).ToList();
            else
            {
                var bay = new Vector3(-6f, 0f, 0f);
                pick = UnityEngine.Object.FindObjectsOfType<Renderer>().Where(b => b != null && Usable(b.transform) &&
                    Vector3.Distance(b.bounds.center, around ?? bay) < (around.HasValue ? 120f : 260f)).ToList();
            }
            how = $"{pick.Count} part(s) of '{(root != null ? root.name : "whatever is near")}'";
            if (pick.Count < 3) { HaveShip = false; return false; }
            // the nose: the end with the command chairs (the bridge), if the ship has any
            var chairs = root != null ? root.GetComponentsInChildren<Transform>().Where(t => t.name.Contains("Command_Chair")).Select(t => t.position).ToList() : new List<Vector3>();

            var pos = pick.Select(b => b.bounds.center).ToList();
            var center = pos.Aggregate(Vector3.zero, (a, b) => a + b) / pos.Count;
            // main axis: power iteration on the covariance
            float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            foreach (var p in pos) { var d = p - center; xx += d.x * d.x; xy += d.x * d.y; xz += d.x * d.z; yy += d.y * d.y; yz += d.y * d.z; zz += d.z * d.z; }
            var axis = new Vector3(0.1f, 0.05f, 1f).normalized;
            for (int i = 0; i < 30; i++)
            {
                axis = new Vector3(xx * axis.x + xy * axis.y + xz * axis.z, xy * axis.x + yy * axis.y + yz * axis.z, xz * axis.x + yz * axis.y + zz * axis.z);
                if (axis.sqrMagnitude < 1e-9f) { axis = Vector3.forward; break; }
                axis.Normalize();
            }
            // extent along the axis, 5th to 95th percentile
            var along = pos.Select(p => Vector3.Dot(p - center, axis)).OrderBy(v => v).ToList();
            float lo = along[(int)(0.05f * (along.Count - 1))], hi = along[(int)(0.95f * (along.Count - 1))];
            // the stern: where the engines are
            var engines = pick.Where(b => IsEngine(b.name) || IsEngine(b.transform.parent != null ? b.transform.parent.name : "")).Select(b => Vector3.Dot(b.bounds.center - center, axis)).ToList();
            var chairsAlong = chairs.Select(p => Vector3.Dot(p - center, axis)).ToList();
            float sign = chairsAlong.Count > 0 ? (chairsAlong.Average() >= 0f ? 1f : -1f)
                       : engines.Count > 0 ? (engines.Average() > 0f ? -1f : 1f)
                       : (Vector3.Dot(axis, Vector3.forward) >= 0f ? 1f : -1f);
            ShipForward = axis * sign;
            ShipCenter = center + axis * ((lo + hi) * 0.5f);
            ShipLength = Mathf.Max((hi - lo) * 1.1f, 10f);
            // the stern (the drive bell's end): the rearmost part edges along the ship's axis, on the axis line; the
            // 0.5th percentile so a stray loose piece behind the ship doesn't count
            var behind = pick.Select(b =>
            {
                var e = b.bounds.extents;
                float reach = Mathf.Abs(e.x * ShipForward.x) + Mathf.Abs(e.y * ShipForward.y) + Mathf.Abs(e.z * ShipForward.z);
                return Vector3.Dot(b.bounds.center - ShipCenter, ShipForward) - reach;
            }).OrderBy(v => v).ToList();
            float sternAlong = behind[Mathf.Clamp((int)(0.005f * (behind.Count - 1)), 0, behind.Count - 1)];
            ShipStern = ShipCenter + ShipForward * sternAlong;
            var plume = GameObject.Find("TheExpanse_DrivePlume");
            string plumeAt = plume == null ? "no TheExpanse drive plume object" :
                string.Join(", ", plume.GetComponentsInChildren<Transform>().Where(t => t != plume.transform && t.parent == plume.transform).Select(t => $"{t.name} {t.position}"));
            Plugin.Log.LogInfo($"[Director] ship's stern at {ShipStern} ({-sternAlong:0} m behind its center {ShipCenter}); drive plume: {plumeAt}.");
            // the ship's own up (its root turns with it: the whole ship is one rigidbody on its root), so a shot framed
            // on a ship rolled over out in space rolls with it instead of seeing it upside down; world up if that fails
            var ownUp = root != null ? Vector3.ProjectOnPlane(root.up, ShipForward) : Vector3.zero;
            var worldUp = Vector3.ProjectOnPlane(Vector3.up, ShipForward);
            ShipUp = ownUp.sqrMagnitude > 0.01f ? ownUp.normalized : worldUp.sqrMagnitude > 0.01f ? worldUp.normalized : Vector3.up;
            Plugin.Log.LogInfo($"[Director] ship's up {ShipUp} (its root's up {(root != null ? root.up.ToString() : "-")}, {Vector3.Angle(ShipUp, Vector3.up):0} deg from world up).");
            HaveShip = true;
            ShipRoot = root;
            how += $", nose from {(chairsAlong.Count > 0 ? $"{chairsAlong.Count} command chair(s)" : engines.Count > 0 ? $"{engines.Count} engine part(s) at the other end" : "the bay's direction")}";
            return true;
        }

        static bool IsEngine(string n) =>
            n.IndexOf("Engine", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Thruster", StringComparison.OrdinalIgnoreCase) >= 0 ||
            n.IndexOf("Drive", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Nozzle", StringComparison.OrdinalIgnoreCase) >= 0 ||
            n.IndexOf("Exhaust", StringComparison.OrdinalIgnoreCase) >= 0;

        static bool Usable(Transform t)
        {
            var root = t; while (root.parent != null) root = root.parent;
            return root.name != "Player" && !root.name.StartsWith("PRF_MasterJack") && !root.name.StartsWith("GameCameras") &&
                   !root.name.StartsWith("TheExpanse_");
        }

        internal static void Write()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine($"# CinematicCam survey, {DateTime.Now:yyyy-MM-dd HH:mm}, scene '{SceneManager.GetActiveScene().name}'");
                var cam = LynxCameraController.MainCamera;
                if (cam != null) sb.AppendLine($"player camera {F(cam.transform.position)} facing {F(cam.transform.forward)}");
                if (FindShip(null, out var how))
                    sb.AppendLine($"ship center {F(ShipCenter)} length {ShipLength.ToString("0.0", Inv)} nose {F(ShipForward)} up {F(ShipUp)}  ({how})");
                else sb.AppendLine($"ship: none found ({how})");

                sb.AppendLine("# scene roots: name | position | renderer bounds center | size | renderers");
                for (int s = 0; s < SceneManager.sceneCount; s++)
                {
                    var scene = SceneManager.GetSceneAt(s);
                    if (!scene.isLoaded) continue;
                    sb.AppendLine($"[scene {scene.name}]");
                    foreach (var root in scene.GetRootGameObjects())
                    {
                        if (root == null || !root.activeInHierarchy) continue;
                        var rs = root.GetComponentsInChildren<Renderer>(false);
                        if (rs.Length == 0) { sb.AppendLine($"{root.name} | {F(root.transform.position)} | - | - | 0"); continue; }
                        var b = rs[0].bounds;
                        foreach (var r in rs) b.Encapsulate(r.bounds);
                        sb.AppendLine($"{root.name} | {F(root.transform.position)} | {F(b.center)} | {F(b.size)} | {rs.Length}");
                        // big roots: their direct children too, so the bay's parts are named
                        if (rs.Length > 40 && root.transform.childCount <= 80)
                            foreach (Transform c in root.transform)
                            {
                                if (!c.gameObject.activeInHierarchy) continue;
                                var cr = c.GetComponentsInChildren<Renderer>(false);
                                if (cr.Length == 0) continue;
                                var cb = cr[0].bounds;
                                foreach (var r in cr) cb.Encapsulate(r.bounds);
                                sb.AppendLine($"  {c.name} | {F(c.position)} | {F(cb.center)} | {F(cb.size)} | {cr.Length}");
                            }
                    }
                }
                var dir = Path.Combine(Path.GetDirectoryName(Plugin.Instance.Info.Location)!, "Shots");
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "survey.txt"), sb.ToString());
                Plugin.Log.LogInfo($"[Director] survey written to Shots\\survey.txt ({(HaveShip ? $"ship {ShipLength:0} m at {ShipCenter}, nose {ShipForward}" : "no ship found")}).");
                Director.Say("survey written (Shots\\survey.txt).");
            }
            catch (Exception e) { Plugin.Log.LogError("[Director] survey: " + e); }
        }
    }
}
