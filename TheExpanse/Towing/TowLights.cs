using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace TheExpanse
{
    // The tow truck's lights ([Towing] Lights): two headlights on the front of its body, looking ahead past the arms, and
    // floodlights in a 6 x 3 grid under its belly, each a wide cone straight down, overlapping so the whole
    // underside is lit. No shadows (cheap, and the hull's own mesh would block a light sitting on it). Children of the
    // truck, so they go where it goes. Positions in the truck model's units (nose at -X, up +Y, right +Z).
    internal static class TowLights
    {
        static readonly Vector3[] Headlights = { new Vector3(-10.6f, 0.3f, -3.4f), new Vector3(-10.6f, 0.3f, 3.4f) };
        static readonly float[] FloodX = { -9f, -5f, -1f, 3f, 7f, 11f };
        static readonly float[] FloodZ = { -4f, 0f, 4f };
        const float FloodY = -4.6f;

        // Lamps set by hand (laid out offline on the truck rebuilt in Blender, TheExpanse/Towing/Blender/build_truck.py):
        //   Tucked:  cast onto the side at this one height, whatever the face's slant (under the overhang, as P2 / P3)
        //   Forward: slid forward until the housing's front side is flush with the hull ahead
        //   Placed:  exactly here (model units), not cast: P6 / S6 under the rear bumper, either side of the engine bell
        const float BellZ = -0.547f;        // the engine bell's middle across (model units)
        static readonly Dictionary<string, float> Tucked = new Dictionary<string, float> { { "P1", -2.6f }, { "S1", -2.6f }, { "P4", -2.6f } };
        static readonly HashSet<string> Forward = new HashSet<string> { "P5", "S5" };
        static readonly Dictionary<string, Vector3> Placed = new Dictionary<string, Vector3>
        {
            { "P6", new Vector3(11.7335f, -4.174f, BellZ - 0.774f) },
            { "S6", new Vector3(11.7335f, -4.174f, BellZ + 0.774f) },
        };
        static readonly Dictionary<Transform, string> sTag = new Dictionary<Transform, string>();

        static readonly List<HDAdditionalLightData> sHead = new List<HDAdditionalLightData>();
        // each light's way onto the hull (model axes): the headlights back onto the nose, the middle row up onto the
        // belly, the outer rows out and up onto the blue sides (the engine's grey sides at the tail)
        static readonly Dictionary<Transform, Vector3> sOnto = new Dictionary<Transform, Vector3>();
        static readonly List<HDAdditionalLightData> sFlood = new List<HDAdditionalLightData>();
        static GameObject? sRoot;

        internal static void Build(Transform truck)
        {
            Clear();
            sRoot = new GameObject("TheExpanse_TowLights");
            sRoot.transform.SetParent(truck, false);
            foreach (var p in Headlights)
            {
                var l = Spot("Headlight", p, Vector3.left, 50f, 400f, new Color(1f, 0.96f, 0.88f));
                sHead.Add(l); sOnto[l.transform] = Vector3.right;
            }
            for (int i = 0; i < FloodX.Length; i++)
                foreach (var z in FloodZ)
                {
                    // rows 1-6 fore to aft: P port (-Z), S starboard (+Z), C center
                    string tag = (z < 0f ? "P" : z > 0f ? "S" : "C") + (i + 1);
                    if (tag == "C6") continue;                      // no lamp there (P6 / S6 sit under the rear bumper)
                    var at = new Vector3(FloodX[i], FloodY, z);
                    if (Placed.TryGetValue(tag, out var fixedAt)) at = fixedAt;
                    var l = Spot("Floodlight " + tag, at, Vector3.down, 130f, 120f, new Color(0.92f, 0.95f, 1f));
                    sFlood.Add(l);
                    sTag[l.transform] = tag;
                    sOnto[l.transform] = z == 0f ? Vector3.up : new Vector3(0f, 1f, Mathf.Sign(z)).normalized;
                }
            Apply();
            Plugin.Log.LogInfo($"[Towing] truck lights: {sHead.Count} headlight(s), {sFlood.Count} floodlight(s) under the belly.");
        }

        internal static void Clear()
        {
            if (sRoot != null) Object.Destroy(sRoot);
            sRoot = null;
            sHead.Clear();
            sFlood.Clear();
            sOnto.Clear();
            sTag.Clear();
        }

        // After the settings change (every frame is cheap enough: a few lights).
        internal static void Apply()
        {
            if (sRoot == null) return;
            bool on = Plugin.Enabled.Value && Plugin.TowingLights.Value;
            if (sRoot.activeSelf != on) sRoot.SetActive(on);
            if (!on) return;
            foreach (var l in sHead) if (l != null) l.SetIntensity(Mathf.Max(0f, Plugin.TowingHeadlightLumens.Value), LightUnit.Lumen);
            foreach (var l in sFlood) if (l != null) l.SetIntensity(Mathf.Max(0f, Plugin.TowingFloodLumens.Value), LightUnit.Lumen);
        }

        // The lamp housings (TowTools, once loaded): one behind each light, its base on the hull and its face where the
        // light is, a soft glow on the face. Housing size [Towing] LampScale (1: the bay's own, 2.3 m wide).
        static Material? sGlow;

        internal static void Housings(Mesh mesh, Material[] materials)
        {
            if (sRoot == null) return;
            if (sGlow == null)
            {
                sGlow = DrivePlume.AdditiveMaterial(DrivePlume.RadialTexture());
                DrivePlume.SetBrightness(sGlow, 3f);
            }
            var b = mesh.bounds;
            int n = 0, flush = 0;
            Physics.SyncTransforms();
            foreach (var light in sHead.ConvertAll(l => l.transform).Concat(sFlood.ConvertAll(l => l.transform)))
            {
                if (light == null) continue;
                float s = Mathf.Max(0.05f, Plugin.TowingLampScale.Value) / Mathf.Max(1e-4f, light.lossyScale.x);
                // the housing's up (+Y, its face) along the light; its top face at the light
                var housing = new GameObject("Housing");
                housing.layer = light.gameObject.layer;
                housing.transform.SetParent(light, false);
                housing.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                housing.transform.localScale = Vector3.one * s;
                housing.transform.localPosition = -Vector3.forward * (b.max.y * s);
                housing.transform.localPosition += housing.transform.localRotation * (-new Vector3(b.center.x, 0f, b.center.z) * s);
                housing.AddComponent<MeshFilter>().sharedMesh = mesh;
                housing.AddComponent<MeshRenderer>().sharedMaterials = materials;
                // the glow on its face
                var glow = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.Destroy(glow.GetComponent<Collider>());
                glow.name = "Glow";
                glow.transform.SetParent(light, false);
                glow.transform.localPosition = Vector3.forward * 0.02f;
                glow.transform.localRotation = Quaternion.identity;
                glow.transform.localScale = Vector3.one * (Mathf.Min(b.size.x, b.size.z) * s * 1.2f);
                var gr = glow.GetComponent<MeshRenderer>();
                gr.sharedMaterial = sGlow;
                gr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (Flush(light, b, s)) flush++;
                n++;
            }
            Plugin.Log.LogInfo($"[Towing] {n} lamp housing(s) fitted, {flush} moved flush onto the hull.");
        }

        // A lamp moved along its way onto the hull until its housing touches it: the housing's box (in the light's own
        // axes: its face at the light, its depth behind) set against the surface hit, by its extent along the surface's
        // normal, so its top or side lies on the hull; the light still shines the way it did.
        static bool Flush(Transform light, Bounds b, float s)
        {
            var mesh = TowTruck.HullCollider != null ? TowTruck.HullCollider.sharedMesh : null;
            if (mesh == null || sRoot == null || !sOnto.TryGetValue(light, out var onto)) return false;
            sTag.TryGetValue(light, out var tag);
            if (tag != null && Placed.ContainsKey(tag)) return true;        // set by hand: exactly where it is
            bool tucked = tag != null && Tucked.TryGetValue(tag, out _);
            // from just outside (a floodlight's own place under the belly), or well out in front (a headlight, set in the nose)
            bool head = sHead.Exists(h => h != null && h.transform == light);
            var was = light.localPosition;
            bool hit = false;
            Vector3 point = default, normal = default;
            if (onto.z != 0f)
            {
                // an outer row: in from well outside the hull, level, onto its side (the blue sides, the grey engine
                // sides at the back), tried from mid-side upward (then lower); the first upright face found
                // (a slanted underside is passed over: the lamp is raised until it sits on the side itself)
                float side = Mathf.Sign(onto.z), outside = mesh.bounds.max.z + 3f;
                bool any = false;
                Vector3 firstPoint = default, firstNormal = default;
                foreach (var y in tucked ? new[] { Tucked[tag!] } : SideHeights)
                {
                    var start = new Vector3(was.x, y, side * Mathf.Max(outside, -mesh.bounds.min.z + 3f));
                    if (!HitHull(mesh, start, new Vector3(0f, 0f, -side), out var p, out var n)) continue;
                    if (!any) { any = true; firstPoint = p; firstNormal = n; }
                    if (Mathf.Abs(n.z) < UprightSide && !tucked) continue;
                    point = p; normal = n; hit = true; break;
                }
                if (!hit && any) { point = firstPoint; normal = firstNormal; hit = true; }
                if (hit) onto = new Vector3(0f, 0f, -side);
            }
            if (!hit) hit = HitHull(mesh, was - onto * (head ? 10f : 0.5f), onto, out point, out normal);
            if (!hit)
            {
                Plugin.Log.LogInfo($"[Towing] lamp at {light.localPosition}: no hull along {onto}; left where it is.");
                return false;
            }
            float depth = b.max.y * s;
            var half = new Vector3(b.size.x * s * 0.5f, b.size.z * s * 0.5f, depth * 0.5f);
            var r = light.localRotation;
            float extent = Mathf.Abs(Vector3.Dot(r * Vector3.right, normal)) * half.x + Mathf.Abs(Vector3.Dot(r * Vector3.up, normal)) * half.y
                         + Mathf.Abs(Vector3.Dot(r * Vector3.forward, normal)) * half.z;
            var center = point + normal * extent;
            // slid forward until its front side meets the hull ahead (by its box's reach along the truck)
            if (tag != null && Forward.Contains(tag))
            {
                float reachX = Mathf.Abs((r * Vector3.right).x) * half.x + Mathf.Abs((r * Vector3.up).x) * half.y + Mathf.Abs((r * Vector3.forward).x) * half.z;
                if (HitHull(mesh, center, Vector3.left, out var ahead, out _)) center.x = ahead.x + reachX;
            }
            light.localPosition = center - r * new Vector3(0f, 0f, -depth * 0.5f);
            if (Plugin.TowingLog.Value)
                Plugin.Log.LogInfo($"[Towing] lamp from {was} to {light.localPosition} (model units), on the hull at {point}, its normal {normal}.");
            return true;
        }

        // The nearest crossing of a line with the truck's hull mesh (model units, either side of each triangle; the
        // physics' own cast only meets a triangle's front and missed most of the hull from below).
        // the heights (model units) an outer-row lamp is tried at on the truck's side, upper first
        static readonly float[] SideHeights = { -2.4f, -2.1f, -1.8f, -1.5f, -1.2f, -0.9f, -0.6f, -0.3f, 0f, -3f, -3.6f };
        const float UprightSide = 0.95f;                   // a side face: its normal at most ~18 degrees off level

        static Vector3[]? sVerts;
        static int[]? sTris;
        static Mesh? sFor;

        static bool HitHull(Mesh mesh, Vector3 from, Vector3 dir, out Vector3 point, out Vector3 normal)
        {
            point = normal = Vector3.zero;
            if (sFor != mesh) { sVerts = mesh.vertices; sTris = mesh.triangles; sFor = mesh; }
            var v = sVerts!; var t = sTris!;
            dir = dir.normalized;
            float best = float.MaxValue;
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                Vector3 e1 = b - a, e2 = c - a;
                var p = Vector3.Cross(dir, e2);
                float det = Vector3.Dot(e1, p);
                if (Mathf.Abs(det) < 1e-8f) continue;
                float inv = 1f / det;
                var q = from - a;
                float u = Vector3.Dot(q, p) * inv;
                if (u < 0f || u > 1f) continue;
                var w = Vector3.Cross(q, e1);
                float vv = Vector3.Dot(dir, w) * inv;
                if (vv < 0f || u + vv > 1f) continue;
                float d = Vector3.Dot(e2, w) * inv;
                if (d <= 1e-4f || d >= best) continue;
                best = d;
                var n = Vector3.Cross(e1, e2).normalized;
                normal = Vector3.Dot(n, dir) > 0f ? -n : n;        // facing back along the line, out of the hull
            }
            if (best == float.MaxValue) return false;
            point = from + dir * best;
            return true;
        }

        static HDAdditionalLightData Spot(string name, Vector3 local, Vector3 direction, float angle, float range, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(sRoot!.transform, false);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.LookRotation(direction, Mathf.Abs(direction.y) > 0.9f ? Vector3.left : Vector3.up);
            var light = go.AddHDLight(HDLightTypeAndShape.ConeSpot);
            light.SetSpotAngle(angle);
            light.SetRange(range);
            light.SetColor(color);
            light.EnableShadows(false);
            light.affectsVolumetric = false;
            return light;
        }
    }
}
