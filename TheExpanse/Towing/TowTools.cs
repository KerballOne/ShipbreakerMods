using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace TheExpanse
{
    // The tools on the tow truck's limbs and the lamp housings on its lights, from the game's own models:
    //   right arm:  laser cutter (scalpel)   the suit's own cutter (PRF_CuttingTool_02's SM_CuttingTool_02, 1.5 m, nozzle +Z)
    //   left arm:   laser cutter (saw)       the same cutter, with the split saw's rail on its barrel (SM_CuttingToolRail_04)
    //   each leg:   grappler                 the Hab workbench's grapple gun (SM_Hab_Prop_WorkbenchTool_GrappleGun, 0.9 m,
    //                                        claws +Z), twice the cutters' size
    //   lights:     the bay grain elevator's floodlight housing (SM_Bay_ElevatorGrain_FloodLight, 2.3 m wide, base at y 0)
    // Loaded by their addresses once the truck is built (the bay's own bundle, already loaded), only the mesh and its
    // materials taken (the props' scripts and colliders left out). Each tool sits on its limb's tip, pointing along the
    // limb, its back end at the tip; [Towing] ToolScale sizes the cutters (the grapplers are twice that).
    internal static class TowTools
    {
        // the suit's own cutter (PRF_CuttingTool_02: the cutter and, on its barrel, the split saw's rail)
        const string CutterGuid = "597066e88e2dc2f4ca7fa9e03ac4a41b";
        const string RailMesh = "SM_CuttingToolRail_04";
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
                    case "RightArm": if (cutter != null) { Scalpel = Mount(limb, cutter.Value, scale, "Scalpel", fitted); fitted.Add("scalpel on the right arm"); } break;
                    case "LeftArm":
                        if (cutter != null)
                        {
                            Saw = Mount(limb, cutter.Value, scale, "Saw", fitted);
                            // the split saw's rail on its barrel, where the suit's cutter has it in saw mode
                            if (Rail(sHandles[0], out var rail, out var place) && Saw.parent != null)
                            {
                                var go = new GameObject("Rail");
                                go.layer = Saw.gameObject.layer;
                                go.transform.SetParent(Saw.parent, false);
                                go.transform.localPosition = place.GetColumn(3);
                                go.transform.localRotation = place.rotation;
                                go.transform.localScale = place.lossyScale;
                                go.AddComponent<MeshFilter>().sharedMesh = rail.mesh;
                                go.AddComponent<MeshRenderer>().sharedMaterials = rail.materials;
                                fitted.Add("saw (with its rail) on the left arm");
                            }
                            else fitted.Add("saw on the left arm (no rail found)");
                        }
                        break;
                    // the grapplers turned out a little ([Towing] GrapplerSplay), so they stay clear of each other (the leg's
                    // right is outward for the left leg once turned to point back, inward for the right)
                    case "LeftLeg": if (grapple != null) { LeftGrapple = Splay(AtEmitters(Mount(limb, grapple.Value, scale * 2f, "Grapple", fitted)), 1f); fitted.Add("grappler on the left leg"); } break;
                    case "RightLeg": if (grapple != null) { RightGrapple = Splay(AtEmitters(Mount(limb, grapple.Value, scale * 2f, "Grapple", fitted)), -1f); fitted.Add("grappler on the right leg"); } break;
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

        // The grapple gun's four emitters stand above the middle of its box (its grip and carabiner hang below): the beam
        // starts in the middle between them, at their front (measured on SM_Hab_Prop_WorkbenchTool_GrappleGun: x +-0.160,
        // y 0.084 and 0.289, front z 0.453).
        static readonly Vector3 GrappleEmitters = new Vector3(0f, 0.187f, 0.453f);

        static Transform AtEmitters(Transform muzzle) { muzzle.localPosition = GrappleEmitters; return muzzle; }

        // A tool turned about its limb tip's up, its back end staying on the tip.
        static Transform Splay(Transform muzzle, float side)
        {
            var tool = muzzle.parent;
            if (tool == null) return muzzle;
            var turn = Quaternion.AngleAxis(side * Mathf.Clamp(Plugin.TowingGrapplerSplay.Value, -60f, 60f), Vector3.up);
            tool.localPosition = turn * tool.localPosition;
            tool.localRotation = turn * tool.localRotation;
            return muzzle;
        }

        // The split saw's rail in the suit's cutter prefab, and its place in the cutter's own frame.
        static bool Rail(AsyncOperationHandle<GameObject> handle, out (Mesh mesh, Material[] materials) rail, out Matrix4x4 place)
        {
            rail = default; place = Matrix4x4.identity;
            if (handle.Status != AsyncOperationStatus.Succeeded || handle.Result == null) return false;
            var root = handle.Result.transform;
            foreach (var f in handle.Result.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f == null || f.name != RailMesh || f.sharedMesh == null) continue;
                var r = f.GetComponent<MeshRenderer>();
                if (r == null) continue;
                rail = (f.sharedMesh, r.sharedMaterials);
                place = root.worldToLocalMatrix * f.transform.localToWorldMatrix;
                return true;
            }
            return false;
        }

        // A tool on a limb's tip: pointing along the limb (its +Z), its back end at the tip. Returns its muzzle.
        // Sized so its back (the part sunk into the limb) is as thick as the limb's end ([Towing] ToolFit), and sunk into
        // the limb's end ([Towing] ToolInset of its length) where the wrist or ankle ball was, so limb and tool read as
        // one. A limb not measured: [Towing] ToolScale instead.
        static Transform Mount(TowArms.Limb limb, (Mesh mesh, Material[] materials) part, float fallbackScale, string name, List<string> report)
        {
            var tip = limb.Tip;
            var go = new GameObject("TheExpanse_" + name);
            go.layer = tip.gameObject.layer;
            go.transform.SetParent(tip, false);
            var b = part.mesh.bounds;
            float back = BackThickness(part.mesh);
            // tip's local units are the truck model's: the limb's thickness is in them already
            float s = limb.Thickness > 0f && back > 1e-4f
                ? limb.Thickness * Mathf.Max(0.05f, Plugin.TowingToolFit.Value) / back
                : fallbackScale / Mathf.Max(1e-4f, tip.lossyScale.x);
            go.transform.localScale = Vector3.one * s;
            go.transform.localPosition = -s * new Vector3(b.center.x, b.center.y, b.center.z - b.extents.z);
            go.transform.localPosition -= Vector3.forward * (b.size.z * s * Mathf.Clamp01(Plugin.TowingToolInset.Value));
            report.Add($"{name} {b.size.z * s * tip.lossyScale.x:0.0} m long (back {back * s * tip.lossyScale.x:0.00} m thick, limb end {limb.Thickness * tip.lossyScale.x:0.00} m)");
            go.AddComponent<MeshFilter>().sharedMesh = part.mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = part.materials;
            var muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(go.transform, false);
            muzzle.localPosition = new Vector3(b.center.x, b.center.y, b.max.z);
            return muzzle;
        }

        // How thick a tool's back is (mesh units): its vertices in the back quarter of its length, their spread across
        // (x and y averaged); the box's smaller side when its mesh cannot be read.
        static float BackThickness(Mesh mesh)
        {
            var b = mesh.bounds;
            if (!mesh.isReadable) return Mathf.Min(b.size.x, b.size.y);
            float xMin = float.MaxValue, xMax = float.MinValue, yMin = float.MaxValue, yMax = float.MinValue;
            foreach (var v in mesh.vertices)
            {
                if (v.z > b.min.z + b.size.z * 0.25f) continue;
                xMin = Mathf.Min(xMin, v.x); xMax = Mathf.Max(xMax, v.x); yMin = Mathf.Min(yMin, v.y); yMax = Mathf.Max(yMax, v.y);
            }
            return xMax < xMin ? Mathf.Min(b.size.x, b.size.y) : ((xMax - xMin) + (yMax - yMin)) * 0.5f;
        }
    }
}
