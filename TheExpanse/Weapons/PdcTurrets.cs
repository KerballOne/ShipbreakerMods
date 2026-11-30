using System.Collections.Generic;
using BBI.Unity.Game;
using UnityEngine;

namespace TheExpanse
{
    // PDC turrets placed in setup mode (ShipSetup, SetupPdcKey) on ships with no PDCs of their own, in the RCS blocks'
    // matte style. Sizes are in turret widths (S, ships.json "pdcSize", default the Corvette's PDC):
    //   base:  an octagonal prism, 8 walls, S across the flats, 0.45 S high, every top and bottom edge chamfered at 45
    //          degrees (0.06 S); a dark slot in the top from the middle to the front edge, 0.3 S wide. The whole base
    //          turns about the hull normal, a full turn;
    //   gun:   a receiver drum on a cross pin over the slot, and six barrels in a ring (1.1 S long) in a short shroud; the
    //          gun pitches from -5 to +85 degrees; the barrels spin while it fires.
    // Each is driven as one of the ship's PDCs (Pdc.AddPlaced): the same aim, sight, fire, tracers, heat and HUD square.
    // Ammunition: one pool of Ammo.TurretRounds for all of them; each needs the ship's power and the hull part it
    // stands on (it rides that part: cut loose, it goes with it and is out).
    internal static class PdcTurrets
    {
        internal const string Prefix = "Turret_";
        const float Height = 0.45f, Chamfer = 0.06f, SlotWidth = 0.3f, SlotDepth = 0.12f;
        const float PinHeight = Height + 0.02f, DrumRadius = 0.13f, DrumLength = 0.26f;
        const float BarrelStart = 0.05f, BarrelLength = 1.1f, BarrelRadius = 0.025f, BarrelRing = 0.06f;
        const float ShroudRadius = 0.1f, ShroudLength = 0.3f;
        internal const float MinPitch = -5f, MaxPitch = 85f;

        sealed class Placed
        {
            internal string Name = "";
            internal GameObject Root = null!;
            internal Transform Base = null!, Gun = null!, Barrels = null!, Spinner = null!;
            internal StructurePart? Mount;
            internal float Size;
        }

        static readonly List<Placed> sPlaced = new List<Placed>();
        static Mesh? sBaseMesh, sSlotMesh, sDrumMesh, sShroudMesh, sBarrelsMesh;
        static Material? sBaseMaterial, sDarkMaterial, sGunMaterial, sEnemyMaterial, sRedMaterial;

        internal static int Count => sPlaced.Count;

        internal static void Clear()
        {
            foreach (var p in sPlaced) if (p.Root != null) Object.Destroy(p.Root);
            sPlaced.Clear();
        }

        // From ShipSetup.Apply: one turret at a point on the hull, standing along up, its rest pointing along forward.
        internal static void Add(Transform fallbackParent, Vector3 position, Vector3 up, Vector3 forward, float size)
        {
            var mount = MountAt(position, up);
            var b = Build(mount != null ? mount.transform : fallbackParent, position, up, forward, size, enemy: false);
            sPlaced.Add(new Placed { Root = b.Root.gameObject, Base = b.Base, Gun = b.Gun, Barrels = b.Barrels, Spinner = b.Spinner, Mount = mount, Size = size });
        }

        internal struct Built { internal Transform Root, Holder, Base, Gun, Barrels, Spinner; internal Collider[] Colliders; }

        // One turret's objects: a root at the spot (forward, up), a holder sized to the turret's width, and under it the
        // base (with its slot), the gun on its pin and the barrels (spinning in their shroud). Solid: the base and drum by
        // their own (convex) shapes, the barrels as one box. The enemies' (EnemyTurrets) are painted darker, red striped.
        internal static Built Build(Transform? parent, Vector3 position, Vector3 up, Vector3 forward, float size, bool enemy)
        {
            Make();
            var root = new GameObject(enemy ? "TheExpanse_EnemyTurret" : "TheExpanse_PdcTurret");
            if (parent != null) root.transform.SetParent(parent, true);
            root.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward, up));
            // its own size whatever its parent's scale (the village ships are scaled up many times: a turret riding one
            // took that on and came out tens of meters wide)
            var parentScale = parent != null ? parent.lossyScale : Vector3.one;
            root.transform.localScale = new Vector3(1f / Mathf.Max(1e-6f, Mathf.Abs(parentScale.x)),
                                                    1f / Mathf.Max(1e-6f, Mathf.Abs(parentScale.y)),
                                                    1f / Mathf.Max(1e-6f, Mathf.Abs(parentScale.z)));
            var holder = new GameObject("Turret").transform;
            holder.SetParent(root.transform, false);
            holder.localScale = Vector3.one * size;
            var bas = Piece(holder, "Base", sBaseMesh!, enemy ? sEnemyMaterial! : sBaseMaterial!, Vector3.zero);
            Piece(bas, "Slot", sSlotMesh!, enemy ? sRedMaterial! : sDarkMaterial!, Vector3.zero);
            var gun = Piece(holder, "Gun", sDrumMesh!, sGunMaterial!, new Vector3(0f, PinHeight, 0f));
            var barrels = Piece(holder, "Barrels", sShroudMesh!, sGunMaterial!, new Vector3(0f, PinHeight, BarrelStart + BarrelLength * 0.5f));
            var spinner = Piece(barrels, "Spinner", sBarrelsMesh!, sGunMaterial!, Vector3.zero);
            var hull = bas.gameObject.AddComponent<MeshCollider>();
            hull.convex = true;
            hull.sharedMesh = sBaseMesh;
            var drum = gun.gameObject.AddComponent<MeshCollider>();
            drum.convex = true;
            drum.sharedMesh = sDrumMesh;
            var box = barrels.gameObject.AddComponent<BoxCollider>();
            box.center = Vector3.zero;
            box.size = new Vector3((BarrelRing + BarrelRadius) * 2f, (BarrelRing + BarrelRadius) * 2f, BarrelLength);
            return new Built { Root = root.transform, Holder = holder, Base = bas, Gun = gun, Barrels = barrels, Spinner = spinner,
                               Colliders = new Collider[] { hull, drum, box } };
        }

        // the gun's pivot and the barrels' middle, in turret widths (for EnemyTurrets' own aiming)
        internal static Vector3 Pivot => new Vector3(0f, PinHeight, 0f);
        internal static float BarrelMiddle => BarrelStart + BarrelLength * 0.5f;
        internal static float BarrelHalf => BarrelLength * 0.5f;

        static Transform Piece(Transform parent, string name, Mesh mesh, Material material, Vector3 localPosition)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            return go.transform;
        }

        // The hull part under the spot: a short cast down from just above it.
        static StructurePart? MountAt(Vector3 position, Vector3 up)
        {
            var hits = Physics.RaycastAll(position + up * 0.5f, -up, 1.5f, ~0, QueryTriggerInteraction.Ignore);
            StructurePart? best = null;
            float bestDistance = float.MaxValue;
            foreach (var hit in hits)
            {
                var part = hit.collider != null ? hit.collider.GetComponentInParent<StructurePart>() : null;
                if (part == null || !FlightModel.IsShipPart(part) || hit.distance >= bestDistance) continue;
                best = part; bestDistance = hit.distance;
            }
            return best;
        }

        // From WeaponMounts' scan, after the ship's own PDCs: the placed turrets join them, only on a ship with none of
        // its own. Each is named from where it sits on the ship (for its HUD square's side).
        internal static void Register()
        {
            if (sPlaced.Count == 0) return;
            if (Pdc.Turrets.Count > 0)
            {
                Plugin.Log.LogInfo($"[Weapons] {sPlaced.Count} placed PDC turret(s) not used: this ship has PDCs of its own.");
                return;
            }
            FlightCamera.TryShipFrame(out var center, out var forward, out var up);
            float length = 1f;
            if (forward.sqrMagnitude > 0.5f)
                foreach (var p in sPlaced)
                    if (p.Root != null) length = Mathf.Max(length, Mathf.Abs(Vector3.Dot(p.Root.transform.position - center, forward)));
            var used = new HashSet<string>();
            foreach (var p in sPlaced)
            {
                if (p.Root == null) continue;
                string side = "", along = "";
                if (forward.sqrMagnitude > 0.5f && up.sqrMagnitude > 0.5f)
                {
                    var right = Vector3.Cross(up, forward);
                    var n = p.Root.transform.up;
                    float u = Vector3.Dot(n, up), r = Vector3.Dot(n, right);
                    side = Mathf.Abs(u) >= Mathf.Abs(r) ? (u >= 0f ? "Dorsal" : "Ventral") : (r >= 0f ? "Stbd" : "Port");
                    float f = Vector3.Dot(p.Root.transform.position - center, forward) / length;
                    along = f > 0.33f ? "Fore" : f < -0.33f ? "Aft" : "Mid";
                }
                string name = Prefix + (side.Length > 0 ? side + "_" + along : "Hull");
                string unique = name;
                for (int k = 2; !used.Add(unique); k++) unique = name + "_" + k;
                p.Name = unique;
                Pdc.AddPlaced(p.Name, p.Root.transform.GetChild(0), p.Base, p.Gun, p.Barrels, p.Spinner, p.Mount,
                              p.Size * BarrelLength * 0.5f);
            }
            Plugin.Log.LogInfo($"[Weapons] {sPlaced.Count} placed PDC turret(s) ready, {Ammo.TurretRounds:N0} rounds shared: " +
                               string.Join(", ", sPlaced.ConvertAll(p => $"{p.Name} on '{(p.Mount != null ? p.Mount.name : "no part")}'")) + ".");
        }

        // On board: the part it stands on is still in the ship's main structure.
        internal static bool OnBoard(string name)
        {
            var p = sPlaced.Find(x => x.Name == name);
            if (p == null || p.Root == null) return false;
            return p.Mount == null || (p.Mount.gameObject.activeInHierarchy && FlightModel.IsMainShipPart(p.Mount));
        }

        // ---- the meshes ---------------------------------------------------------------------------------------------

        static void Make()
        {
            if (sBaseMesh != null) return;
            sBaseMesh = BaseMesh();
            sSlotMesh = Box("TheExpanse_PdcSlot", new Vector3(-SlotWidth * 0.5f, Height - SlotDepth, -0.02f), new Vector3(SlotWidth * 0.5f, Height + 0.003f, 0.5f - Chamfer * 0.5f));
            sDrumMesh = Cylinder("TheExpanse_PdcDrum", Vector3.right, Vector3.zero, DrumRadius, DrumLength, 16);
            sShroudMesh = Cylinder("TheExpanse_PdcShroud", Vector3.forward, new Vector3(0f, 0f, BarrelStart - (BarrelStart + BarrelLength * 0.5f) + ShroudLength * 0.5f), ShroudRadius, ShroudLength, 16);
            sBarrelsMesh = BarrelsMesh();
            sBaseMaterial = RcsBlocks.Matte(new Color(0.16f, 0.16f, 0.17f), RcsBlocks.PanelTexture(), 0.25f);
            sBaseMaterial.name = "TheExpanse_PdcTurret";
            sDarkMaterial = RcsBlocks.Matte(new Color(0.03f, 0.03f, 0.035f), null, 0.1f);
            sGunMaterial = RcsBlocks.Matte(new Color(0.09f, 0.09f, 0.095f), null, 0.5f);
            sEnemyMaterial = RcsBlocks.Matte(new Color(0.07f, 0.065f, 0.065f), RcsBlocks.PanelTexture(), 0.25f);
            sEnemyMaterial.name = "TheExpanse_EnemyTurret";
            sRedMaterial = RcsBlocks.Matte(new Color(0.55f, 0.04f, 0.03f), null, 0.3f);
            if (sRedMaterial.HasProperty("_EmissiveColor")) sRedMaterial.SetColor("_EmissiveColor", new Color(0.6f, 0.02f, 0.01f));
        }

        // The octagonal base: rings of the profile (inner bottom, chamfer, wall, chamfer, inner top) around 8 flats
        // (one facing forward), flat-shaded, each face its own 0..1 texture square; caps top and bottom.
        static Mesh BaseMesh()
        {
            float a = 0.5f, c = Chamfer, h = Height;
            var profile = new[] { new Vector2(a - c, 0f), new Vector2(a, c), new Vector2(a, h - c), new Vector2(a - c, h) };
            float toCorner = 1f / Mathf.Cos(22.5f * Mathf.Deg2Rad);
            Vector3 Corner(int k, Vector2 pr)
            {
                float angle = (k * 45f + 22.5f) * Mathf.Deg2Rad;
                return new Vector3(Mathf.Sin(angle) * pr.x * toCorner, pr.y, Mathf.Cos(angle) * pr.x * toCorner);
            }
            var b = new Builder(new Vector3(0f, h * 0.5f, 0f));
            for (int j = 0; j < profile.Length - 1; j++)
                for (int k = 0; k < 8; k++)
                    b.Quad(Corner(k, profile[j]), Corner(k + 1, profile[j]), Corner(k + 1, profile[j + 1]), Corner(k, profile[j + 1]));
            foreach (var (pr, y) in new[] { (profile[0], 0f), (profile[3], h) })
            {
                var middle = new Vector3(0f, y, 0f);
                for (int k = 0; k < 8; k++) b.Tri(middle, Corner(k, pr), Corner(k + 1, pr), true);
            }
            return b.Mesh("TheExpanse_PdcBase");
        }

        static Mesh BarrelsMesh()
        {
            var parts = new List<CombineInstance>();
            for (int i = 0; i < 6; i++)
            {
                float angle = i * 60f * Mathf.Deg2Rad;
                var at = new Vector3(Mathf.Cos(angle) * BarrelRing, Mathf.Sin(angle) * BarrelRing, 0f);
                parts.Add(new CombineInstance { mesh = Cylinder("barrel", Vector3.forward, at, BarrelRadius, BarrelLength, 8), transform = Matrix4x4.identity });
            }
            // a clamp ring near the muzzles
            parts.Add(new CombineInstance { mesh = Cylinder("clamp", Vector3.forward, new Vector3(0f, 0f, BarrelLength * 0.38f), BarrelRing + BarrelRadius * 1.6f, 0.04f, 16), transform = Matrix4x4.identity });
            var mesh = new Mesh { name = "TheExpanse_PdcBarrels" };
            mesh.CombineMeshes(parts.ToArray(), true, true);
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh Cylinder(string name, Vector3 axis, Vector3 center, float radius, float length, int sides)
        {
            var across = Mathf.Abs(Vector3.Dot(axis, Vector3.up)) > 0.9f ? Vector3.right : Vector3.up;
            var u = Vector3.Cross(axis, across).normalized;
            var v = Vector3.Cross(axis, u).normalized;
            var front = center + axis * length * 0.5f;
            var back = center - axis * length * 0.5f;
            Vector3 Ring(Vector3 end, int i)
            {
                float angle = i * Mathf.PI * 2f / sides;
                return end + (u * Mathf.Cos(angle) + v * Mathf.Sin(angle)) * radius;
            }
            var b = new Builder(center);
            for (int i = 0; i < sides; i++)
            {
                b.Quad(Ring(back, i), Ring(back, i + 1), Ring(front, i + 1), Ring(front, i), smooth: true);
                b.Tri(front, Ring(front, i), Ring(front, i + 1), true);
                b.Tri(back, Ring(back, i), Ring(back, i + 1), true);
            }
            return b.Mesh(name);
        }

        static Mesh Box(string name, Vector3 min, Vector3 max)
        {
            var b = new Builder((min + max) * 0.5f);
            Vector3 P(int i) => new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z);
            b.Quad(P(0), P(1), P(3), P(2)); b.Quad(P(4), P(5), P(7), P(6));      // back, front
            b.Quad(P(0), P(1), P(5), P(4)); b.Quad(P(2), P(3), P(7), P(6));      // bottom, top
            b.Quad(P(0), P(2), P(6), P(4)); b.Quad(P(1), P(3), P(7), P(5));      // left, right
            return b.Mesh(name);
        }

        // A convex piece: every face turned to look away from its middle.
        sealed class Builder
        {
            readonly Vector3 mMiddle;
            readonly List<Vector3> mVerts = new List<Vector3>();
            readonly List<Vector2> mUvs = new List<Vector2>();
            readonly List<int> mTris = new List<int>();
            internal Builder(Vector3 middle) { mMiddle = middle; }

            void Face(int i0, int i1, int i2)
            {
                var n = Vector3.Cross(mVerts[i1] - mVerts[i0], mVerts[i2] - mVerts[i0]);
                var mid = (mVerts[i0] + mVerts[i1] + mVerts[i2]) / 3f;
                // as the RCS blocks (seen right in game): the cross product of the winding points outward
                if (Vector3.Dot(n, mid - mMiddle) >= 0f) { mTris.Add(i0); mTris.Add(i1); mTris.Add(i2); }
                else { mTris.Add(i0); mTris.Add(i2); mTris.Add(i1); }
            }

            internal void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool smooth = false)
            {
                int i = mVerts.Count;
                mVerts.Add(a); mVerts.Add(b); mVerts.Add(c); mVerts.Add(d);
                mUvs.Add(new Vector2(0, 0)); mUvs.Add(new Vector2(1, 0)); mUvs.Add(new Vector2(1, 1)); mUvs.Add(new Vector2(0, 1));
                Face(i, i + 1, i + 2); Face(i, i + 2, i + 3);
            }

            internal void Tri(Vector3 a, Vector3 b, Vector3 c, bool cap)
            {
                int i = mVerts.Count;
                mVerts.Add(a); mVerts.Add(b); mVerts.Add(c);
                mUvs.Add(new Vector2(0.5f, 0.5f)); mUvs.Add(new Vector2(0.1f, 0.1f)); mUvs.Add(new Vector2(0.9f, 0.1f));
                Face(i, i + 1, i + 2);
            }

            internal Mesh Mesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(mVerts); mesh.SetUVs(0, mUvs); mesh.SetTriangles(mTris, 0);
                mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
