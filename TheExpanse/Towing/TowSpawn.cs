using System.Collections.Generic;
using BBI.Unity.Game;
using HarmonyLib;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace TheExpanse
{
    // Towing, part 1: in FreePlay with [Towing] Towing on, the ship spawns out in open space, in a random direction from the
    // bay, past the village and out of the enemy turrets' reach ([Towing] ShipDistanceKm): you fly the truck (which
    // waits behind and above the Master Jack) out through the village and tow the ship back. Outside the bay, so
    // BiggerBays sizes the bay and sets the jacks for it as if it were centered.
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

        // its model (the game's archetype, as the pause screen's "HAZARD LEVEL 6 - MACKEREL - EXOLAB" shows it), for the
        // HUD's damage list; the ship's name when it has none
        internal static string ShipModel { get; private set; } = "";

        internal static void Reset() => Active = false;

        static string ModelOf(ShipPreview preview)
        {
            string Localized(string? id)
            {
                if (string.IsNullOrWhiteSpace(id)) return "";
                try { if (Main.Instance.LocalizationService.TryLocalize(id, out var s) && !string.IsNullOrWhiteSpace(s)) return s.Trim(); } catch { }
                return id!.Trim();
            }
            string archetype = Localized(preview.Archetype), role = "", size = "", klass = "";
            try { role = Localized(preview.Role); size = Localized(preview.Size); klass = preview.ShipClassAsset != null ? Localized(preview.ShipClassAsset.ClassName) : ""; } catch { }
            Plugin.Log.LogInfo($"[Towing] '{preview.ShipName}': archetype '{archetype}', role '{role}', size '{size}', class '{klass}'.");
            return archetype.Length > 0 ? archetype : preview.ShipName ?? "";
        }

        internal static bool FreePlay
        {
            get
            {
                try { return SceneLoader.Instance.CurrentLevelData.SessionType == GameSession.SessionType.FreeMode; }
                catch { return false; }
            }
        }

        internal static bool Career
        {
            get
            {
                try { return SceneLoader.Instance.CurrentLevelData.SessionType == GameSession.SessionType.Career; }
                catch { return false; }
            }
        }

        // Career towing is there once Lou's Space Tow Truck is fully repaired (the story's last use of it) and only in Open
        // Shift (the Career mode whose timer counts up: no end of shift while you are out with the truck).
        internal static bool CareerAvailable
        {
            get
            {
                try
                {
                    var profile = PlayerProfileService.Instance?.Profile;
                    return profile != null && profile.SpaceTruckCompleted && profile.DifficultyMode != null && profile.DifficultyMode.TimerCountsUp;
                }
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
            if (!Plugin.Enabled.Value || shipPreview?.ModuleGroup == null) return;
            bool fromSave = ModuleService.Instance != null && ModuleService.Instance.ShipSpawningFromSaveInProgress;
            string name = shipPreview.ShipName ?? "";
            // FreePlay: the Towing checkbox. Career: Open Shift with the truck repaired, and the job board's Towing checkbox
            // for a new ship; a saved Career ship that was taken for towing keeps its truck whatever the checkbox says
            bool wanted = FreePlay ? Plugin.Towing.Value
                        : Career && CareerAvailable && (fromSave ? CareerTows.Has(name) : Plugin.CareerTowing.Value);
            if (!wanted) return;
            if (fromSave)
            {
                // a saved towing game (FreePlayPlus's ship saves): the ship stays where it was saved; the truck comes back
                // to its own place behind the Master Jack
                Active = true;
                ShipName = shipPreview.ShipName ?? "";
                ShipModel = ModelOf(shipPreview);
                TowTruck.PlannedNose(out _);        // its place, from the Master Jack where the game put it
                Plugin.Log.LogInfo($"[Towing] '{ShipName}' comes from a save: left where it was saved; the truck comes with it.");
                return;
            }
            if (!Measure(shipPreview, spawn, out var box))
            {
                Plugin.Log.LogWarning("[Towing] could not measure the ship; it spawns where the game puts it, no truck.");
                return;
            }
            // the truck's place (behind and above the Master Jack), worked out now while the jack is where the game put it
            if (!TowTruck.PlannedNose(out _))
            {
                Plugin.Log.LogWarning("[Towing] no Master Jack in the bay: the ship spawns where the game puts it, no truck.");
                return;
            }
            // [Towing] KeepShipInBay: the ship stays where the game (or BiggerBays) puts it; the truck waits in its own place
            if (Plugin.TowingKeepInBay.Value)
            {
                PlannedBox = box;
                Active = true;
                ShipName = shipPreview.ShipName ?? "";
                ShipModel = ModelOf(shipPreview);
                if (Career) CareerTows.Add(ShipName);
                Plugin.Log.LogInfo($"[Towing] '{ShipName}' stays in the bay (KeepShipInBay): its middle at {box.center}, {box.size.x:0} x {box.size.y:0} x {box.size.z:0} m; the truck comes with it.");
                return;
            }
            // out in open space, in a random direction from the bay, past the village and out of the enemy turrets' reach
            var bay = SceneLookup.Root(BackgroundConstants.BayRootObjectName);
            var bayAt = bay != null ? bay.position : Vector3.zero;
            float distance = Distance(bayAt, box, out string why);
            // anywhere on that sphere round the bay (a new direction every game)
            var direction = UnityEngine.Random.onUnitSphere;
            var target = bayAt + direction * distance;
            var shift = target - box.center;
            spawn = new RigidTransform(spawn.rot, spawn.pos + (float3)shift);
            box.center += shift;
            PlannedBox = box;
            Active = true;
            ShipName = shipPreview.ShipName ?? "";
            ShipModel = ModelOf(shipPreview);
            if (Career) CareerTows.Add(ShipName);       // its truck comes back with it every shift
            Plugin.Log.LogInfo($"[Towing] '{shipPreview.ShipName}' spawns {distance / 1000f:0.0} km from the bay, toward {direction} ({why}): its middle at {box.center}, " +
                               $"{box.size.x:0} x {box.size.y:0} x {box.size.z:0} m.");
        }

        const float MinDistance = 3000f, Margin = 500f, RandomExtra = 3200f;

        // How far out: as set ([Towing] ShipDistanceKm), or past the farthest of the village (its stations, ships, the
        // Polaris: their drawn boxes) by the enemy turrets' reach and a margin, and the ship's own half size.
        static float Distance(Vector3 bay, Bounds ship, out string why)
        {
            float parking = Mathf.Max(5f, Plugin.FlightParkingSphere.Value) * 1000f * 0.8f;
            if (Plugin.TowingShipDistance.Value > 0f)
            {
                why = "as set";
                return Mathf.Min(Plugin.TowingShipDistance.Value * 1000f, parking);
            }
            float village = 0f; int found = 0;
            foreach (var root in SceneLookup.Roots())
            {
                if (root == null) continue;
                string n = root.name;
                if (!(n.Contains("SupportStation") || n.Contains("Village") || n.Contains("Polaris") || n.Contains("BGShip"))) continue;
                found++;
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null) continue;
                    var b = r.bounds;
                    float far = Vector3.Distance(bay, b.center) + b.extents.magnitude;
                    if (far > village) village = far;
                }
            }
            float reach = Plugin.EnemiesEnabled.Value ? Mathf.Max(Plugin.EnemyRange.Value, Plugin.EnemyCloseRange.Value) : 0f;
            // and a random extra, 0 to RandomExtra, so it is not always the same distance
            float extra = UnityEngine.Random.Range(0f, RandomExtra);
            float d = Mathf.Clamp(Mathf.Max(MinDistance, village + reach + Margin + ship.extents.magnitude) + extra, MinDistance, parking);
            why = $"the village reaches {village / 1000f:0.0} km ({found} group(s) found), turrets reach {reach / 1000f:0.0} km{(Plugin.EnemiesEnabled.Value ? "" : " (off)")}, " +
                  $"{Margin:0} m margin, {extra / 1000f:0.0} km random extra";
            return d;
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
