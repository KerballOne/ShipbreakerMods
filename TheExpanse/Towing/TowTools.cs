using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace TheExpanse
{
    // The tools on the tow truck's limbs and the lamp housings on its lights, from the game's own models:
    //   right arm:  laser cutter (scalpel)   the Hab workbench's cutter (SM_Hab_Prop_WorkbenchTool_Cutter, 1.5 m, nozzle +Z)
    //   left arm:   laser cutter (saw)       the same cutter
    //   each leg:   grappler                 the Hab workbench's grapple gun (SM_Hab_Prop_WorkbenchTool_GrappleGun, 0.9 m,
    //                                        claws +Z), twice the cutters' size
    //   lights:     the bay grain elevator's floodlight housing (SM_Bay_ElevatorGrain_FloodLight, 2.3 m wide, base at y 0)
    // Loaded by their addresses once the truck is built (the bay's own bundle, already loaded), only the mesh and its
    // materials taken (the props' scripts and colliders left out). Each tool sits on its limb's tip, pointing along the
    // limb, its back end at the tip; [Towing] ToolScale sizes the cutters (the grapplers are twice that).
    internal static class TowTools
    {
        const string CutterGuid = "efb52849fb62c3640908d0c7f9f1998c";      // PRF_Hab_Prop_WorkbenchTool_Cutter
        const string GrappleGuid = "63156810e93f7634cbc52641e9c80614";     // PRF_Hab_Prop_WorkbenchTool_GrappleGun
        const string LampGuid = "7c2ccb329c5760645bb02eefc58a9194";        // PRF_Bay_ElevatorGrain_FloodLight

        static readonly List<AsyncOperationHandle<GameObject>> sHandles = new List<AsyncOperationHandle<GameObject>>();
        static bool sStarted, sDone;

        // the tools' muzzles (world): for the reticles and the beams later
        internal static Transform? Scalpel, Saw, LeftGrapple, RightGrapple;

        internal static void Reset()
        {
            foreach (var h in sHandles) if (h.IsValid()) Addressables.Release(h);
            sHandles.Clear();
            sStarted = sDone = false;
            Scalpel = Saw = LeftGrapple = RightGrapple = null;
        }

        // Every frame (Update): starts the loads once the truck is there, fits the parts when they are in.
        internal static void Tick()
        {
            if (!TowTruck.Present || sDone) return;
            if (!sStarted)
            {
                sStarted = true;
                foreach (var guid in new[] { CutterGuid, GrappleGuid, LampGuid }) sHandles.Add(Addressables.LoadAssetAsync<GameObject>(guid));
                return;
            }
            foreach (var h in sHandles) if (!h.IsDone) return;
            sDone = true;
            try { Fit(); }
            catch (System.Exception ex) { Plugin.Log.LogError("[Towing] could not fit the truck's tools: " + ex); }
        }

        static void Fit()
        {
            var cutter = Part(sHandles[0], "cutter");
            var grapple = Part(sHandles[1], "grapple gun");
            var lamp = Part(sHandles[2], "floodlight housing");
            float scale = Mathf.Max(0.1f, Plugin.TowingToolScale.Value);
            var fitted = new List<string>();
            foreach (var limb in TowArms.Limbs)
            {
                if (limb.Tip == null) continue;
                switch (limb.Name)
                {
                    case "RightArm": if (cutter != null) { Scalpel = Mount(limb.Tip, cutter.Value, scale, "Scalpel"); fitted.Add("scalpel on the right arm"); } break;
                    case "LeftArm": if (cutter != null) { Saw = Mount(limb.Tip, cutter.Value, scale, "Saw"); fitted.Add("saw on the left arm"); } break;
                    case "LeftLeg": if (grapple != null) { LeftGrapple = Mount(limb.Tip, grapple.Value, scale * 2f, "Grapple"); fitted.Add("grappler on the left leg"); } break;
                    case "RightLeg": if (grapple != null) { RightGrapple = Mount(limb.Tip, grapple.Value, scale * 2f, "Grapple"); fitted.Add("grappler on the right leg"); } break;
                }
            }
            if (lamp != null) TowLights.Housings(lamp.Value.mesh, lamp.Value.materials);
            Plugin.Log.LogInfo($"[Towing] fitted: {(fitted.Count > 0 ? string.Join(", ", fitted) : "no tools")}; lamp housings {(lamp != null ? "on" : "missing")}.");
        }

        // The first drawn mesh of a loaded prefab, with its materials.
        static (Mesh mesh, Material[] materials)? Part(AsyncOperationHandle<GameObject> handle, string what)
        {
            if (handle.Status != AsyncOperationStatus.Succeeded || handle.Result == null)
            {
                Plugin.Log.LogWarning($"[Towing] could not load the {what} ({handle.OperationException?.Message ?? "no result"}).");
                return null;
            }
            foreach (var f in handle.Result.GetComponentsInChildren<MeshFilter>(true))
            {
                var r = f.GetComponent<MeshRenderer>();
                if (f.sharedMesh != null && r != null) return (f.sharedMesh, r.sharedMaterials);
            }
            Plugin.Log.LogWarning($"[Towing] the {what} has no mesh.");
            return null;
        }

        // A tool on a limb's tip: pointing along the limb (its +Z), its back end at the tip. Returns its muzzle.
        static Transform Mount(Transform tip, (Mesh mesh, Material[] materials) part, float worldScale, string name)
        {
            var go = new GameObject("TheExpanse_" + name);
            go.layer = tip.gameObject.layer;
            go.transform.SetParent(tip, false);
            float s = worldScale / Mathf.Max(1e-4f, tip.lossyScale.x);
            go.transform.localScale = Vector3.one * s;
            var b = part.mesh.bounds;
            go.transform.localPosition = -s * new Vector3(b.center.x, b.center.y, b.center.z - b.extents.z);
            go.AddComponent<MeshFilter>().sharedMesh = part.mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = part.materials;
            var muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(go.transform, false);
            muzzle.localPosition = new Vector3(b.center.x, b.center.y, b.max.z);
            return muzzle;
        }
    }
}
