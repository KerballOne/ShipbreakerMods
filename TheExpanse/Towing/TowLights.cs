using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace TheExpanse
{
    // The tow truck's lights ([Towing] Lights): two headlights on the front of its body, looking ahead past the arms, and
    // floodlights in a 6 x 3 grid just under its belly, each a wide cone straight down, overlapping so the whole
    // underside is lit. No shadows (cheap, and the hull's own mesh would block a light sitting on it). Children of the
    // truck, so they go where it goes. Positions in the truck model's units (nose at -X, up +Y, right +Z).
    internal static class TowLights
    {
        static readonly Vector3[] Headlights = { new Vector3(-10.6f, 0.3f, -3.4f), new Vector3(-10.6f, 0.3f, 3.4f) };
        static readonly float[] FloodX = { -9f, -5f, -1f, 3f, 7f, 11f };
        static readonly float[] FloodZ = { -4f, 0f, 4f };
        const float FloodY = -4.6f;

        static readonly List<HDAdditionalLightData> sHead = new List<HDAdditionalLightData>();
        static readonly List<HDAdditionalLightData> sFlood = new List<HDAdditionalLightData>();
        static GameObject? sRoot;

        internal static void Build(Transform truck)
        {
            Clear();
            sRoot = new GameObject("TheExpanse_TowLights");
            sRoot.transform.SetParent(truck, false);
            foreach (var p in Headlights)
                sHead.Add(Spot("Headlight", p, Vector3.left, 50f, 400f, new Color(1f, 0.96f, 0.88f)));
            foreach (var x in FloodX)
                foreach (var z in FloodZ)
                    sFlood.Add(Spot("Floodlight", new Vector3(x, FloodY, z), Vector3.down, 130f, 120f, new Color(0.92f, 0.95f, 1f)));
            Apply();
            Plugin.Log.LogInfo($"[Towing] truck lights: {sHead.Count} headlight(s), {sFlood.Count} floodlight(s) under the belly.");
        }

        internal static void Clear()
        {
            if (sRoot != null) Object.Destroy(sRoot);
            sRoot = null;
            sHead.Clear();
            sFlood.Clear();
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
            int n = 0;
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
                n++;
            }
            Plugin.Log.LogInfo($"[Towing] {n} lamp housing(s) fitted.");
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
