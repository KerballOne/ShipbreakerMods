using System.Collections.Generic;
using BBI.Unity.Game;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace TheExpanse
{
    // Towing, part 2: the Space Tow Truck (Beulah), parked right behind the Master Jack (on the open end's side), nose toward the
    // ship waiting outside. It is the full model from the Hab's truck restoration screen (addressable
    // MAS_LynxTruck_Base, its SM_LynxTruck_Base mesh), drawn at [Towing] TruckScale (2: the size of the truck docked on
    // the claw outside the bay, about 56 m long), with a mesh collider of the same mesh (walkable) on a body held still
    // (kinematic): the flight model moves it like a ship's hull.
    //
    // The model's own axes: nose at -X (the grabber arms), the drive's bell at +X, up +Y, the cab window on the +Z (right) side.
    // The truck is a ship of its own to the rest of the mod: ShipSetup takes it as "the ship" (ships.json entry
    // "Space Tow Truck", positions in the truck's frame), so seats, RCS blocks and drives are set up on it as on any
    // ship, and it flies with the same controls, views and HUD. With nothing set up it has a seat outside the front cab
    // window ([Towing] SeatPoint) and a drive at its bell.
    internal static class TowTruck
    {
        const string TruckGuid = "11b26986c9545a543955bca2ac08e05b";        // MAS_LynxTruck_Base.prefab
        const string MeshObject = "SM_LynxTruck_Base";
        internal const string Model = "Space Tow Truck";  // its own name: Beulah
        const float WaitAfterSpawn = 3f;                                     // s: BiggerBays moves the jacks after the spawn

        // the model's drive bell (model units): the middle of its mouth and its width
        static readonly Vector3 BellPoint = new Vector3(13.93f, -1.63f, -0.55f);
        const float BellWidth = 2.4f;

        static AsyncOperationHandle<GameObject> sHandle;
        static bool sLoading, sTried;
        static GameObject? sTruck;
        static Rigidbody? sBody;
        static MeshCollider? sCollider;
        static Bounds sMeshBounds;                  // model units
        static Bounds sTargetBox;                   // the towed ship, world
        static bool sHaveTarget;

        internal static Transform? Transform => sTruck != null ? sTruck.transform : null;
        internal static Rigidbody? Body => sBody;
        internal static MeshCollider? HullCollider => sCollider;
        internal static bool Present => sTruck != null;
        internal static float Scale => Mathf.Max(0.1f, Plugin.TowingTruckScale.Value);
        // the truck's nose direction and size, in the world / meters
        internal static Vector3 Forward => sTruck != null ? -sTruck.transform.right : Vector3.forward;
        internal static Vector3 Center => sTruck != null ? sTruck.transform.TransformPoint(sMeshBounds.center) : Vector3.zero;
        internal static float Length => 2f * sMeshBounds.extents.x * Scale;
        // the box of the model, in the truck's own frame, in meters (x along, nose at -x)
        internal static Bounds LocalBox => new Bounds(sMeshBounds.center * Scale, sMeshBounds.size * Scale);

        // Seated at the truck's controls (in towing, the truck's are the only seats).
        internal static bool Piloting => sTruck != null && FlightSeat.Seated;

        // the truck's hull, its arms, or anything fitted on it
        internal static bool IsTruck(Collider? collider) => collider != null && sTruck != null && collider.transform.IsChildOf(sTruck.transform);

        // The ship to tow: its box (world), where it is now (TryTarget, below).


        internal static void Reset()
        {
            TowLights.Clear();
            TowArms.Clear();
            TowTools.Reset();
            TowCutter.Reset();
            TowGrapple.Reset();
            TowCutLevels.Reset();
            if (sTruck != null) Object.Destroy(sTruck);
            sTruck = null; sBody = null; sCollider = null;
            if (sHandle.IsValid()) Addressables.Release(sHandle);
            sHandle = default;
            sLoading = sTried = false;
            sHaveTarget = false;
            sPlannedBack = null;
            TowSpawn.Reset();
        }

        // Every frame (Update).
        internal static void Tick()
        {
            if (!TowSpawn.Active || sTruck != null || sTried) return;
            if (FlightSeat.ShipSpawnedAt < 0f || Time.unscaledTime - FlightSeat.ShipSpawnedAt < WaitAfterSpawn) return;
            if (!sLoading)
            {
                sLoading = true;
                sHandle = Addressables.LoadAssetAsync<GameObject>(TruckGuid);
                Plugin.Log.LogInfo("[Towing] loading the Space Tow Truck.");
                return;
            }
            if (!sHandle.IsDone) return;
            sTried = true;
            if (sHandle.Status != AsyncOperationStatus.Succeeded || sHandle.Result == null)
            {
                Plugin.Log.LogError($"[Towing] could not load the truck ({sHandle.OperationException?.Message ?? "no result"}).");
                return;
            }
            try { Build(sHandle.Result); }
            catch (System.Exception ex)
            {
                Plugin.Log.LogError("[Towing] could not build the truck: " + ex);
                if (sTruck != null) Object.Destroy(sTruck);
                sTruck = null;
            }
        }

        // Where the truck's nose will be, before the truck is made (for placing the ship in front of it): the Master Jack's
        // middle across and in height, the truck's length past the jack's far side (as Build places it).
        const float ModelHalfLength = 13.932f;     // SM_LynxTruck_Base's half length, model units
        // Its place is worked out once, as the ship spawns (from the Master Jack where the game put it), and kept: BiggerBays
        // may then move the jack (under the truck, [Towing] TruckAboveJackMeters above it) to fit the ship's bay.
        static Vector3? sPlannedBack;           // the middle of the truck's tail end, at the jack's middle across

        static bool JackBox(out Bounds box)
        {
            box = default;
            var jack = SceneLookup.Root("PRF_MasterJack_NoSpawner");
            if (jack == null) return false;
            bool any = false; box = new Bounds(jack.position, Vector3.zero);
            foreach (var c in jack.GetComponentsInChildren<Collider>(true))
            {
                if (c == null || c.isTrigger || !c.enabled) continue;
                if (!any) { box = c.bounds; any = true; } else box.Encapsulate(c.bounds);
            }
            return true;
        }

        static bool PlannedBack(out Vector3 back)
        {
            back = Vector3.zero;
            if (sPlannedBack is Vector3 kept) { back = kept; return true; }
            if (!JackBox(out var box)) return false;
            back = new Vector3(box.center.x, box.max.y + Mathf.Max(0f, Plugin.TowingTruckAbove.Value), box.max.z + Mathf.Max(0f, Plugin.TowingTruckGap.Value));
            sPlannedBack = back;
            Plugin.Log.LogInfo($"[Towing] the truck's place: tail at {back}, {Plugin.TowingTruckAbove.Value:0} m above the Master Jack's top (z {box.max.z:0}, top {box.max.y:0}).");
            return true;
        }

        internal static bool PlannedNose(out Vector3 nose)
        {
            nose = Vector3.zero;
            if (!PlannedBack(out var back)) return false;
            float length = 2f * ModelHalfLength * Scale;
            nose = back + new Vector3(0f, 0f, length) + Plugin.TowingTruckOffset.Value;
            return true;
        }

        static void Build(GameObject prefab)
        {
            MeshFilter? filter = null;
            foreach (var f in prefab.GetComponentsInChildren<MeshFilter>(true))
                if (f != null && f.name == MeshObject && f.sharedMesh != null) { filter = f; break; }
            if (filter == null) { Plugin.Log.LogError($"[Towing] the truck prefab has no '{MeshObject}' mesh."); return; }
            var renderer = filter.GetComponent<MeshRenderer>();
            var mesh = filter.sharedMesh;
            sMeshBounds = mesh.bounds;

            if (!JackBox(out var jackBox) || !PlannedBack(out var back)) { Plugin.Log.LogError("[Towing] no Master Jack in the bay: no truck."); return; }
            // the layer of the ship's hull, which the suit stands on and the tools aim at (the Master Jack's first collider
            // was on Static, which the suit went straight through)
            int layer = 0;
            foreach (var part in Object.FindObjectsOfType<StructurePart>())
            {
                if (!FlightModel.IsShipPart(part)) continue;
                var c = part.GetComponentInChildren<Collider>();
                if (c != null && !c.isTrigger) { layer = c.gameObject.layer; break; }
            }

            sTruck = new GameObject("TheExpanse_TowTruck");
            sTruck.layer = layer;
            var t = sTruck.transform;
            t.localScale = Vector3.one * Scale;
            // the model's nose (-X) along +Z, then [Towing] TruckYaw
            t.rotation = Quaternion.Euler(0f, Plugin.TowingTruckYaw.Value, 0f) * Quaternion.Euler(0f, 90f, 0f);
            var forward = Forward;
            float half = Length * 0.5f;
            var middle = back + new Vector3(0f, 0f, half);
            t.position = middle - t.rotation * (sMeshBounds.center * Scale) + Plugin.TowingTruckOffset.Value;

            sTruck.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = sTruck.AddComponent<MeshRenderer>();
            if (renderer != null)
            {
                r.sharedMaterials = renderer.sharedMaterials;
                r.shadowCastingMode = renderer.shadowCastingMode;
                r.receiveShadows = renderer.receiveShadows;
            }
            sCollider = sTruck.AddComponent<MeshCollider>();
            sCollider.sharedMesh = mesh;
            sBody = sTruck.AddComponent<Rigidbody>();
            sBody.isKinematic = true;
            sBody.useGravity = false;
            sBody.mass = 20000f;
            sBody.interpolation = RigidbodyInterpolation.Interpolate;
            // the two arms folded across the nose, taken out of the mesh to move on their own (TowArms)
            var body = TowArms.Build(t, mesh, r);
            if (body != null)
            {
                sTruck.GetComponent<MeshFilter>().sharedMesh = body;
                sCollider.sharedMesh = body;
            }

            Plugin.Log.LogInfo($"[Towing] the Space Tow Truck at {Center}, {Length:0} m long, nose along {forward}; the Master Jack reaches z {jackBox.max.z:0} " +
                               $"(its box {jackBox.size.x:0} x {jackBox.size.y:0} x {jackBox.size.z:0} m), layer {LayerMask.LayerToName(layer)} ({layer}); " +
                               $"materials: {(renderer != null ? string.Join(", ", System.Array.ConvertAll(renderer.sharedMaterials, m => m != null ? m.name + " (" + (m.shader != null ? m.shader.name : "no shader") + ")" : "none")) : "none")}.");
            TowLights.Build(t);
            LogOverlaps();
            FindTarget();
            ShipSetup.UseTruck(t);
        }

        // What the truck overlaps where it was put (a jack, the bay's structure), for placing it.
        static void LogOverlaps()
        {
            if (!Plugin.TowingLog.Value || sTruck == null) return;
            var box = LocalBox;
            var hits = Physics.OverlapBox(sTruck.transform.TransformPoint(sMeshBounds.center), box.extents, sTruck.transform.rotation, ~0, QueryTriggerInteraction.Ignore);
            var names = new System.Collections.Generic.List<string>();
            foreach (var h in hits)
                if (h != null && h != sCollider && names.Count < 15) names.Add($"{h.transform.root.name}/{h.name}");
            Plugin.Log.LogInfo($"[Towing] inside the truck's box: {(names.Count == 0 ? "nothing" : string.Join("; ", names))}.");
        }

        // The ship's box, from its parts: found once as spawned, then measured again from where those parts are now a few
        // times a second (the marker follows the ship as it is towed; parts gone are left out).
        static readonly List<Transform> sTargetParts = new List<Transform>();
        static float sNextMeasure;

        internal static bool TryTarget(out Bounds box)
        {
            if (sHaveTarget && Time.unscaledTime >= sNextMeasure) Measure();
            box = sTargetBox;
            return sHaveTarget;
        }

        // A part of the ship to tow within range of from, picked at random (for the enemy turrets' aim); null if none was
        // found in a few picks.
        internal static Transform? PartWithin(Vector3 from, float range)
        {
            if (!sHaveTarget || sTargetParts.Count == 0) return null;
            float r2 = range * range;
            for (int i = 0; i < 12; i++)
            {
                var t = sTargetParts[Random.Range(0, sTargetParts.Count)];
                if (t != null && (t.position - from).sqrMagnitude <= r2) return t;
            }
            return null;
        }

        // The ship in its loose sections: its parts grouped by the body that carries them (a piece cut free is a body of
        // its own), each section its box and mass. The heaviest is the ship itself, by its name; every other section of
        // at least [Towing] SectionMinTonnes is marked too, its name with " (n)" (numbered as first seen, kept).
        internal sealed class Section
        {
            internal Bounds Box;
            internal float Tonnes;
            internal int Number;                    // 1: the heaviest (the ship's name alone)
            internal Rigidbody? Body;
            internal Bounds LocalBox;               // in the body's own frame: moved with it every frame (Live)
            internal Bounds Live => Body != null ? new Bounds(Body.transform.TransformPoint(LocalBox.center), LocalBox.size) : Box;
        }

        internal static readonly List<Section> Sections = new List<Section>();
        static readonly Dictionary<Object, Section> sByBody = new Dictionary<Object, Section>();
        static readonly Dictionary<Rigidbody, int> sNumbers = new Dictionary<Rigidbody, int>();
        static int sNextNumber = 2, sLoggedSections = -1;

        static void Measure()
        {
            sNextMeasure = Time.unscaledTime + 0.25f;
            sTargetParts.RemoveAll(t => t == null);
            sByBody.Clear();
            bool any = false;
            foreach (var t in sTargetParts)
            {
                var p = t.position;
                if (!any) { sTargetBox = new Bounds(p, Vector3.zero); any = true; } else sTargetBox.Encapsulate(p);
                var body = t.GetComponentInParent<Rigidbody>();
                if (body == null || body == Body) continue;
                var lp = body.transform.InverseTransformPoint(p);
                if (sByBody.TryGetValue(body, out var s)) { s.Box.Encapsulate(p); s.LocalBox.Encapsulate(lp); }
                else sByBody[body] = new Section { Box = new Bounds(p, Vector3.zero), LocalBox = new Bounds(lp, Vector3.zero), Tonnes = body.mass / 1000f, Body = body };
            }
            sHaveTarget = any;
            Sections.Clear();
            float min = Mathf.Max(0f, Plugin.TowingSectionMin.Value);
            Section? heaviest = null;
            foreach (var s in sByBody.Values) if (heaviest == null || s.Tonnes > heaviest.Tonnes) heaviest = s;
            foreach (var s in sByBody.Values)
            {
                if (s != heaviest && s.Tonnes < min) continue;
                if (s == heaviest) s.Number = 1;
                else
                {
                    if (!sNumbers.TryGetValue(s.Body!, out var n)) sNumbers[s.Body!] = n = sNextNumber++;
                    s.Number = n;
                }
                Sections.Add(s);
            }
            Sections.Sort((a, b) => a.Number.CompareTo(b.Number));
            // nothing carried by a body (should not be): the whole ship as one
            if (Sections.Count == 0 && any) Sections.Add(new Section { Box = sTargetBox, Number = 1 });
            if (Sections.Count != sLoggedSections)
            {
                sLoggedSections = Sections.Count;
                Plugin.Log.LogInfo($"[Towing] the ship is in {Sections.Count} marked section(s) ({sByBody.Count} bodies in all): " +
                                   string.Join("; ", Sections.ConvertAll(s => $"({s.Number}) {s.Tonnes:N1} t, {s.Box.size.x:0} x {s.Box.size.y:0} x {s.Box.size.z:0} m")));
            }
        }

        static void FindTarget()
        {
            sHaveTarget = false;
            sTargetParts.Clear();
            Sections.Clear(); sNumbers.Clear(); sNextNumber = 2; sLoggedSections = -1;
            foreach (var part in Object.FindObjectsOfType<StructurePart>())
                if (FlightModel.IsShipPart(part)) sTargetParts.Add(part.transform);
            sHaveTarget = sTargetParts.Count > 0;
            if (sHaveTarget) Measure();
            if (sHaveTarget)
                Plugin.Log.LogInfo($"[Towing] the ship to tow: middle {sTargetBox.center}, {sTargetBox.size.x:0} x {sTargetBox.size.y:0} x {sTargetBox.size.z:0} m " +
                                   $"(planned z {TowSpawn.PlannedBox.min.z:0} to {TowSpawn.PlannedBox.max.z:0}, spawned z {sTargetBox.min.z:0} to {sTargetBox.max.z:0}).");
            else Plugin.Log.LogWarning("[Towing] no parts of the ship found to mark on the HUD.");
        }

        // The pilot's seat with nothing set up: inside the cab, behind its window ([Towing] SeatPoint3, model units), facing
        // the nose. The cab window is an opening; you sit from outside it, within [Towing] SitDistance.
        internal static bool DefaultSeat(out Vector3 position, out Vector3 forward, out Vector3 up)
        {
            position = forward = up = Vector3.zero;
            if (sTruck == null) return false;
            var t = sTruck.transform;
            forward = Forward;
            up = t.up;
            position = t.TransformPoint(Plugin.TowingSeatPoint.Value);
            if (Plugin.TowingLog.Value) Plugin.Log.LogInfo($"[Towing] default seat inside the cab at {position} (model {Plugin.TowingSeatPoint.Value}).");
            return true;
        }

        // The drive with nothing set up: the model's bell, exhaust out of the tail.
        internal static bool DefaultDrive(out Vector3 position, out Vector3 direction, out float diameter)
        {
            position = direction = Vector3.zero; diameter = 0f;
            if (sTruck == null) return false;
            position = sTruck.transform.TransformPoint(BellPoint);
            direction = -Forward;
            diameter = BellWidth * Scale;
            return true;
        }
    }
}
