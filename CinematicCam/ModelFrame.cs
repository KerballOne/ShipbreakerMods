using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CinematicCam
{
    // The ship builder's own coordinates (placement_manifest.json's shipLocalPos), found in the running game. The spawned
    // ship is flattened (every part straight under its root, in other axes), so the builder's frame is fitted from
    // anchors: fixed props whose builder positions the script lists, found by name in the ship. Three well-spread ones
    // give the fit; the rest check it, and any prop that has moved (more than 1 m off) is left out and the fit redone.
    internal static class ModelFrame
    {
        internal struct Fit { internal Quaternion R; internal Vector3 T; internal float Scale; internal int Used; internal float Worst; }

        internal static Vector3 Apply(in Fit f, Vector3 v) => f.R * (v * f.Scale) + f.T;

        internal static bool Solve(Transform root, List<(string name, Vector3 at)> anchors, out Fit fit, out string report)
        {
            fit = default;
            var byName = new Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (!byName.ContainsKey(t.name)) byName[t.name] = t;
            var pairs = new List<(string name, Vector3 m, Vector3 w)>();
            var missing = new List<string>();
            foreach (var (name, at) in anchors)
            {
                if (byName.TryGetValue(name, out var t) || byName.TryGetValue(name + "(Clone)", out t)) pairs.Add((name, at, t.position));
                else missing.Add(name);
            }
            report = $"{pairs.Count} of {anchors.Count} anchor(s) found" + (missing.Count > 0 ? $" (missing: {string.Join(", ", missing)})" : "");
            for (int round = 0; round < 4; round++)
            {
                if (pairs.Count < 3) { report += "; too few to fit (3 needed)"; return false; }
                if (!FromThree(pairs, out var f)) { report += "; the anchors are in a line"; return false; }
                fit = f;
                var errors = pairs.Select(p => (p.name, e: Vector3.Distance(Apply(f, p.m), p.w))).ToList();
                fit.Used = pairs.Count; fit.Worst = errors.Max(x => x.e);
                var off = errors.Where(x => x.e > 1f).Select(x => x.name).ToList();
                if (off.Count == 0)
                {
                    report += $"; fitted on {pairs.Count}, worst {fit.Worst:0.00} m, scale {fit.Scale:0.000}";
                    return true;
                }
                report += $"; left out (moved): {string.Join(", ", off.Select(n => $"{n} {errors.First(x => x.name == n).e:0.0} m"))}";
                // drop the worst one only, then fit again (one bad anchor can make good ones look off)
                var worst = errors.OrderByDescending(x => x.e).First().name;
                pairs.RemoveAll(p => p.name == worst);
            }
            report += "; no clean fit";
            return false;
        }

        // A rigid fit (plus a uniform scale) from the three most spread anchors: their frames, in both spaces, lined up.
        static bool FromThree(List<(string name, Vector3 m, Vector3 w)> p, out Fit fit)
        {
            fit = default;
            int a = 0, b = 0, c = 0; float best = 0f;
            for (int i = 0; i < p.Count; i++)
                for (int j = i + 1; j < p.Count; j++)
                {
                    float d = (p[i].m - p[j].m).sqrMagnitude;
                    if (d > best) { best = d; a = i; b = j; }
                }
            var ab = (p[b].m - p[a].m).normalized; best = 0f;
            for (int k = 0; k < p.Count; k++)
            {
                if (k == a || k == b) continue;
                float d = Vector3.Cross(ab, p[k].m - p[a].m).sqrMagnitude;
                if (d > best) { best = d; c = k; }
            }
            if (best < 1f) return false;
            var qm = Frame(p[a].m, p[b].m, p[c].m);
            var qw = Frame(p[a].w, p[b].w, p[c].w);
            float lm = (p[b].m - p[a].m).magnitude, lw = (p[b].w - p[a].w).magnitude;
            fit.Scale = lm > 1e-3f ? lw / lm : 1f;
            fit.R = qw * Quaternion.Inverse(qm);
            fit.T = p[a].w - fit.R * (p[a].m * fit.Scale);
            return true;
        }

        static Quaternion Frame(Vector3 a, Vector3 b, Vector3 c)
        {
            var f = (b - a).normalized;
            var u = Vector3.ProjectOnPlane(c - a, f).normalized;
            return Quaternion.LookRotation(f, u);
        }
    }
}
