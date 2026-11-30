using System.Collections.Generic;
using BBI.Unity.Game;
using HarmonyLib;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace TheExpanse
{
    // Towing, part 1: in FreePlay with [Towing] Towing on, the ship spawns right in front of the truck (which waits
    // behind the Master Jack, nose to the bay's open end), ShipGapAhead past its nose, between the forks' long prongs:
    // outside the bay's floor, so BiggerBays sizes the bay for it as if it were centered and leaves the jacks be.
    //
    // A ship is built at the spawn point it is handed (ShipRandomizationHelper.SpawnShipAsync), and everything in it
    // (rooms, joints, entities) is made where its parts are as it spawns, so the point is moved before the ship exists.
    // The ship's box is worked out from its modules' prefabs (their parts' mesh boxes), loaded here and held only for
    // the measure.
    //
    // BiggerBays (custom ships) hands the spawn over to a second call of the same method with its own point. This prefix
    // runs after it (Priority.Last) and only on a call that goes on to spawn (__runOriginal), so the ship is moved once,
    // from wherever BiggerBays put it. Not for ships restored from a save: their parts come back where they were saved.
    internal static class TowSpawn
    {

        // This level's ship was spawned for towing (the truck comes with it).
        internal static bool Active { get; private set; }
        // Where the ship was meant to be (world box, from the prefabs), for the log.
        internal static Bounds PlannedBox { get; private set; }
        // the towed ship's name (its ShipPreview's), for the HUD's marker
        internal static string ShipName { get; private set; } = "";

        internal static void Reset() => Active = false;

        internal static bool FreePlay
        {
            get
            {
                try { return SceneLoader.Instance.CurrentLevelData.SessionType == GameSession.SessionType.FreeMode; }
                catch { return false; }
            }
        }

        [HarmonyPatch(typeof(ShipRandomizationHelper), nameof(ShipRandomizationHelper.SpawnShipAsync))]
        static class MoveSpawnPoint
        {
            [HarmonyPriority(Priority.Last)]
            static void Prefix(ShipPreview shipPreview, ref RigidTransform spawnTransform, bool __runOriginal)
            {
                if (!__runOriginal) return;                         // another mod spawns it itself (and calls back in)
                try { Move(shipPreview, ref spawnTransform); }
                catch (System.Exception ex) { Plugin.Log.LogError("[Towing] could not move the ship out of the bay; it spawns where the game puts it: " + ex); }
            }
        }

        static void Move(ShipPreview shipPreview, ref RigidTransform spawn)
        {
            if (!Plugin.Enabled.Value || !Plugin.Towing.Value || shipPreview?.ModuleGroup == null || !FreePlay) return;
            if (ModuleService.Instance != null && ModuleService.Instance.ShipSpawningFromSaveInProgress)
            {
                Plugin.Log.LogInfo("[Towing] the ship comes from a save: left where it was saved, no truck.");
                return;
            }
            if (!Measure(shipPreview, spawn, out var box))
            {
                Plugin.Log.LogWarning("[Towing] could not measure the ship; it spawns where the game puts it, no truck.");
                return;
            }
            // right in front of the truck: lined up with its nose (the Master Jack's middle across and in height),
            // ShipGapAhead past it, between the forks' long prongs
            if (!TowTruck.PlannedNose(out var nose))
            {
                Plugin.Log.LogWarning("[Towing] no Master Jack in the bay: the ship spawns where the game puts it, no truck.");
                return;
            }
            float gap = Mathf.Max(0f, Plugin.TowingShipGap.Value);
            var target = new Vector3(nose.x, nose.y, nose.z + gap + box.extents.z);
            var shift = target - box.center;
            spawn = new RigidTransform(spawn.rot, spawn.pos + (float3)shift);
            box.center += shift;
            PlannedBox = box;
            Active = true;
            ShipName = shipPreview.ShipName ?? "";
            Plugin.Log.LogInfo($"[Towing] '{shipPreview.ShipName}' moved by {shift} to right in front of the truck (its nose at {nose}): " +
                               $"it reaches x {box.min.x:0} to {box.max.x:0}, z {box.min.z:0} to {box.max.z:0} ({box.size.z:0} m long).");
        }

        // The ship's box in the world, from its modules' prefabs placed at the spawn point.
        static bool Measure(ShipPreview shipPreview, RigidTransform spawn, out Bounds box)
        {
            box = default;
            bool any = false;
            var held = new List<AsyncOperationHandle<GameObject>>();
            var root = Matrix4x4.TRS(spawn.pos, spawn.rot, Vector3.one);
            int modules = 0;
            try
            {
                foreach (var module in shipPreview.ModuleGroup.AllModules)
                {
                    if (module == null) continue;
                    GameObject? prefab = module.ModuleDefinition != null ? module.ModuleDefinition.gameObject : null;
                    if (prefab == null && module.IsValid)
                    {
                        var handle = Addressables.LoadAssetAsync<GameObject>(module.ModulePrefabRef);
                        held.Add(handle);
                        prefab = handle.WaitForCompletion();
                    }
                    if (prefab == null) continue;
                    modules++;
                    var toWorld = root * Matrix4x4.TRS(module.RigidTransform.pos, module.RigidTransform.rot, Vector3.one) * prefab.transform.worldToLocalMatrix;
                    foreach (var part in prefab.GetComponentsInChildren<StructurePart>(true))
                    {
                        if (!ActiveUnder(part.transform, prefab.transform)) continue;
                        bool mesh = false;
                        foreach (var renderer in part.GetComponentsInChildren<MeshRenderer>(true))
                        {
                            var filter = renderer.GetComponent<MeshFilter>();
                            if (!renderer.enabled || filter == null || filter.sharedMesh == null || !ActiveUnder(renderer.transform, prefab.transform)) continue;
                            var m = toWorld * renderer.transform.localToWorldMatrix;
                            var b = filter.sharedMesh.bounds;
                            for (int i = 0; i < 8; i++)
                                Add(ref box, ref any, m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
                            mesh = true;
                        }
                        if (!mesh) Add(ref box, ref any, (toWorld * part.transform.localToWorldMatrix).MultiplyPoint3x4(Vector3.zero));
                    }
                }
            }
            finally
            {
                foreach (var h in held) if (h.IsValid()) Addressables.Release(h);
            }
            if (Plugin.TowingLog.Value) Plugin.Log.LogInfo($"[Towing] measured {modules} module(s): box {box.center}, size {box.size}.");
            return any;
        }

        static void Add(ref Bounds box, ref bool any, Vector3 p)
        {
            if (!any) { box = new Bounds(p, Vector3.zero); any = true; } else box.Encapsulate(p);
        }

        static bool ActiveUnder(Transform t, Transform root)
        {
            for (var p = t; p != null; p = p.parent)
            {
                if (!p.gameObject.activeSelf) return false;
                if (p == root) break;
            }
            return true;
        }
    }
}
