using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CinematicCam
{
    // hide cards: the village's flat pictures (PRF_Village: its sprites, and meshes thin as a card) are not drawn while the
    // shot runs. They are painted to be seen from the bay; from anywhere else they show as cardboard or edge-on slivers.
    // The salvage stations, the Polaris and the village's modeled ships are no cards and stay.
    internal static class Cards
    {
        const string Root = "PRF_Village";
        const float Thin = 0.02f;           // thinnest side over the longest: under this a mesh is a card

        static bool sWanted, sHidden;
        static readonly List<Renderer> sOff = new List<Renderer>();

        internal static void SetScript(bool hide) { if (!hide) Show(); sWanted = hide; }

        // Every frame of a shot: hidden once, at its start.
        internal static void Keep()
        {
            if (!sWanted || sHidden) return;
            sHidden = true;
            var root = GameObject.Find("/" + Root);
            if (root == null) { Plugin.Log.LogWarning($"[Director] hide cards: no '{Root}' in the scene."); return; }
            int seen = 0;
            foreach (var r in root.GetComponentsInChildren<Renderer>(false))
            {
                seen++;
                if (!r.enabled || !IsCard(r)) continue;
                r.enabled = false;
                sOff.Add(r);
            }
            Plugin.Log.LogInfo($"[Director] hide cards: {sOff.Count} of {seen} renderer(s) under {Root} hidden: " +
                               string.Join(", ", sOff.GroupBy(r => r.name.Split('(')[0].Trim()).OrderByDescending(g => g.Count()).Take(40).Select(g => $"{g.Key} x{g.Count()}")) + ".");
        }

        static bool IsCard(Renderer r)
        {
            if (r is SpriteRenderer) return true;
            if (!(r is MeshRenderer)) return false;
            var mesh = r.GetComponent<MeshFilter>()?.sharedMesh;
            if (mesh == null) return false;
            var s = Vector3.Scale(mesh.bounds.size, r.transform.lossyScale);
            float a = Mathf.Abs(s.x), b = Mathf.Abs(s.y), c = Mathf.Abs(s.z);
            float longest = Mathf.Max(a, b, c);
            return longest > 1f && Mathf.Min(a, b, c) < longest * Thin;
        }

        internal static void Show()
        {
            foreach (var r in sOff) if (r != null) r.enabled = true;
            sOff.Clear();
            sHidden = false;
        }
    }
}
