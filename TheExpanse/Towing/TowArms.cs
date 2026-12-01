using System.Collections.Generic;
using UnityEngine;

namespace TheExpanse
{
    // The tow truck's limbs, made to move: two arms folded across its nose and two legs hanging under it.
    //
    // The truck is one mesh, but each limb is made of pieces of its own in it (no shared vertices with the hull):
    //   right arm (upper):  shoulder drum, the drum's cap, beam
    //   left arm (lower):   shoulder drum, beam, ball joint, claw
    //   each leg:           hip ball, strut, knee drum, long pipe, ball, foot
    // The pieces are found by welding the mesh's vertices by position and following the triangles (connected pieces),
    // then picked by where each piece's middle is (model units, nose at -X, right +Z). Each limb becomes its own mesh
    // (and collider) under a pivot at its shoulder or hip; the hull keeps the rest. Each limb has a Tip, at its far end,
    // pointing along it: the tools are mounted there (TowTools).
    //
    // Arms: on the truck the weapon slot for torpedoes is ARMS (key 3, or the weapon wheel). In it the aim cursor moves
    // as for a weapon and both arms swing from their shoulders to point at the aim point (no more than [Towing]
    // ArmMaxAngle off the truck's nose, at [Towing] ArmSpeed). Out of ARMS they fold back.
    // Legs: turned to point to the tail (the truck tows from behind, its drive ahead of the load), unless something is
    // holding them (the grapple beam): then they swing to point at it.
    internal static class TowArms
    {
        internal enum Kind { Arm, Leg }

        internal sealed class Limb
        {
            internal string Name = "";
            internal Kind Kind;
            internal Transform Pivot = null!;
            internal Transform Tip = null!;         // at the far end, forward along the limb as modelled
            internal Vector3 PivotLocal;            // model units
            internal Vector3 Rest;                  // pivot to tip as modelled, model units
            internal Vector3? PullTo;               // a leg: the world point its line pulls toward (null: held still)
            internal float Thickness;               // across its end, model units (0: not measured)
        }

        sealed class Def
        {
            internal string Name = "";
            internal Kind Kind;
            internal Vector3 Pivot;
            internal Vector3[] Pieces = new Vector3[0];     // the middles of its pieces
            internal Vector3[] Hide = new Vector3[0];       // pieces taken off (the little claws the tools replace)
            internal Vector3[] Mount = new Vector3[0];      // pieces that move with the limb's shift but do not turn (a leg's hip ball and plate)
        }

        static readonly Def[] Defs =
        {
            new Def { Name = "RightArm", Kind = Kind.Arm, Pivot = new Vector3(-11.94f, -2.125f, 4.04f),
                      Pieces = new[] { new Vector3(-11.918f, -2.121f, 4.026f), new Vector3(-11.626f, -2.208f, 4.907f), new Vector3(-12.721f, -2.302f, 1.551f) } },
            new Def { Name = "LeftArm", Kind = Kind.Arm, Pivot = new Vector3(-12.24f, -3.705f, -2.15f),
                      Pieces = new[] { new Vector3(-12.223f, -3.699f, -2.167f), new Vector3(-12.799f, -3.648f, -0.624f) },
                      // its claw and the wrist ball it hung from: the saw takes their place
                      Hide = new[] { new Vector3(-13.47f, -3.396f, 1.922f), new Vector3(-13.247f, -3.611f, 1.242f) } },
            new Def { Name = "LeftLeg", Kind = Kind.Leg, Pivot = new Vector3(-8.995f, -4.208f, -0.798f),
                      Pieces = new[] { new Vector3(-9.025f, -4.559f, -1.502f), new Vector3(-9f, -4.835f, -2.201f),
                                       new Vector3(-10.455f, -4.852f, -2.207f) },
                      Mount = new[] { new Vector3(-8.995f, -4.208f, -0.798f), new Vector3(-8.995f, -3.837f, -0.803f) },
                      // its claw and the ankle ball it hung from: the grappler takes their place
                      Hide = new[] { new Vector3(-12.314f, -4.682f, -2.241f), new Vector3(-11.788f, -4.855f, -2.169f) } },
            new Def { Name = "RightLeg", Kind = Kind.Leg, Pivot = new Vector3(-8.995f, -4.209f, 1.161f),
                      Pieces = new[] { new Vector3(-9.025f, -4.432f, 1.916f), new Vector3(-9f, -4.583f, 2.651f),
                                       new Vector3(-10.455f, -4.598f, 2.66f) },
                      Mount = new[] { new Vector3(-8.995f, -4.209f, 1.161f), new Vector3(-8.995f, -3.837f, 1.166f) },
                      Hide = new[] { new Vector3(-12.314f, -4.425f, 2.664f), new Vector3(-11.788f, -4.608f, 2.624f) } },
        };
        const float MatchTolerance = 0.05f;
        // the legs as they rest: turned about the truck's up from the model's (pointing to the nose) to point to the tail
        static readonly Quaternion LegBack = Quaternion.Euler(0f, 180f, 0f);

        static readonly List<Limb> sLimbs = new List<Limb>();
        static Transform? sTruck;

        internal static IReadOnlyList<Limb> Limbs => sLimbs;
        internal static bool Ready => sLimbs.Exists(l => l.Kind == Kind.Arm);
        internal static Limb? Get(string name) => sLimbs.Find(l => l.Name == name);

        internal static void Clear()
        {
            sLimbs.Clear();      // their objects go with the truck
            sTruck = null;
        }

        // Splits the limbs out of the truck's mesh: makes their objects under the truck and returns the hull's mesh
        // without them (null: nothing found, the mesh is left whole).
        internal static Mesh? Build(Transform truck, Mesh mesh, MeshRenderer renderer)
        {
            Clear();
            sTruck = truck;
            var vertices = mesh.vertices;
            var triangles = mesh.triangles;
            var pieceOf = Pieces(vertices, triangles, out int count);

            // each piece's middle: the mean of the vertices its triangles use
            var sum = new Vector3[count];
            var n = new int[count];
            var seen = new HashSet<long>();
            for (int t = 0; t < triangles.Length / 3; t++)
                for (int k = 0; k < 3; k++)
                {
                    int v = triangles[t * 3 + k];
                    if (!seen.Add(((long)pieceOf[t] << 32) | (uint)v)) continue;
                    sum[pieceOf[t]] += vertices[v]; n[pieceOf[t]]++;
                }

            var limbOfPiece = new int[count];
            for (int p = 0; p < count; p++) limbOfPiece[p] = -1;
            var found = new int[Defs.Length];
            for (int p = 0; p < count; p++)
            {
                if (n[p] == 0) continue;
                var middle = sum[p] / n[p];
                for (int a = 0; a < Defs.Length; a++)
                {
                    foreach (var want in Defs[a].Pieces)
                        if ((middle - want).sqrMagnitude < MatchTolerance * MatchTolerance) { limbOfPiece[p] = a; found[a]++; }
                    foreach (var want in Defs[a].Hide)
                        if ((middle - want).sqrMagnitude < MatchTolerance * MatchTolerance) limbOfPiece[p] = -2 - a;
                    foreach (var want in Defs[a].Mount)
                        if ((middle - want).sqrMagnitude < MatchTolerance * MatchTolerance) limbOfPiece[p] = -1000 - a;
                }
            }

            var hull = new List<int>();
            var limbTriangles = new List<int>[Defs.Length];
            for (int a = 0; a < Defs.Length; a++) limbTriangles[a] = new List<int>();
            var mountTriangles = new List<int>[Defs.Length];
            for (int a = 0; a < Defs.Length; a++) mountTriangles[a] = new List<int>();
            for (int t = 0; t < triangles.Length / 3; t++)
            {
                int a = limbOfPiece[pieceOf[t]];
                // a mount piece: shifted with its limb, not turned
                if (a <= -1000)
                {
                    int owner = -1000 - a;
                    var list = found[owner] == Defs[owner].Pieces.Length ? mountTriangles[owner] : hull;
                    list.Add(triangles[t * 3]); list.Add(triangles[t * 3 + 1]); list.Add(triangles[t * 3 + 2]);
                    continue;
                }
                // a claw taken off: dropped, when its limb was found (else left on the hull with it)
                if (a <= -2) { int owner = -2 - a; if (found[owner] == Defs[owner].Pieces.Length) continue; a = -1; }
                var into = a >= 0 && found[a] == Defs[a].Pieces.Length ? limbTriangles[a] : hull;
                into.Add(triangles[t * 3]); into.Add(triangles[t * 3 + 1]); into.Add(triangles[t * 3 + 2]);
            }

            var report = new List<string>();
            for (int a = 0; a < Defs.Length; a++)
            {
                var def = Defs[a];
                if (found[a] != def.Pieces.Length) { report.Add($"{def.Name}: {found[a]} of {def.Pieces.Length} piece(s) found, left in the hull"); continue; }
                var limbMesh = Subset(mesh, limbTriangles[a], "TheExpanse_Truck" + def.Name);
                var pivot = new GameObject("TheExpanse_" + def.Name).transform;
                pivot.SetParent(truck, false);
                // the legs set wider and further aft than modelled ([Towing] LegSpread, LegAft; model units)
                var shift = def.Kind == Kind.Leg ? new Vector3(Plugin.TowingLegAft.Value, 0f, Mathf.Sign(def.Pivot.z - 0.18f) * Plugin.TowingLegSpread.Value) : Vector3.zero;
                pivot.localPosition = def.Pivot + shift;
                if (mountTriangles[a].Count > 0)
                {
                    var mountMesh = Subset(mesh, mountTriangles[a], "TheExpanse_Truck" + def.Name + "Mount");
                    var mount = new GameObject("TheExpanse_" + def.Name + "Mount");
                    mount.layer = truck.gameObject.layer;
                    mount.transform.SetParent(truck, false);
                    mount.transform.localPosition = shift;
                    mount.AddComponent<MeshFilter>().sharedMesh = mountMesh;
                    var mr = mount.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = renderer.sharedMaterials;
                    mr.shadowCastingMode = renderer.shadowCastingMode;
                    mr.receiveShadows = renderer.receiveShadows;
                    mount.AddComponent<MeshCollider>().sharedMesh = mountMesh;
                }
                pivot.gameObject.layer = truck.gameObject.layer;
                var shape = new GameObject("Mesh");
                shape.layer = truck.gameObject.layer;
                shape.transform.SetParent(pivot, false);
                shape.transform.localPosition = -def.Pivot;
                shape.AddComponent<MeshFilter>().sharedMesh = limbMesh;
                var r = shape.AddComponent<MeshRenderer>();
                r.sharedMaterials = renderer.sharedMaterials;
                r.shadowCastingMode = renderer.shadowCastingMode;
                r.receiveShadows = renderer.receiveShadows;
                shape.AddComponent<MeshCollider>().sharedMesh = limbMesh;
                // the tip: the limb's vertex farthest from its pivot
                Vector3 tip = def.Pivot; float far = 0f;
                foreach (int v in limbTriangles[a])
                {
                    float d = (vertices[v] - def.Pivot).sqrMagnitude;
                    if (d > far) { far = d; tip = vertices[v]; }
                }
                var rest = tip - def.Pivot;
                var tipT = new GameObject("Tip").transform;
                tipT.SetParent(pivot, false);
                tipT.localPosition = rest;
                tipT.localRotation = Quaternion.LookRotation(rest.normalized, Mathf.Abs(rest.normalized.y) > 0.9f ? Vector3.left : Vector3.up);
                if (def.Kind == Kind.Leg) { var b0 = (LegBack * rest).normalized; var f0 = new Vector3(b0.x, 0f, b0.z).normalized; float d0 = Mathf.Clamp(Plugin.TowingLegDown.Value, 0f, 80f) * Mathf.Deg2Rad; pivot.localRotation = Quaternion.FromToRotation(b0, (f0 * Mathf.Cos(d0) + Vector3.down * Mathf.Sin(d0)).normalized) * LegBack; }
                float thickness = EndThickness(vertices, limbTriangles[a], def.Pivot, rest);
                sLimbs.Add(new Limb { Name = def.Name, Kind = def.Kind, Pivot = pivot, Tip = tipT, PivotLocal = def.Pivot + shift, Rest = rest, Thickness = thickness });
                report.Add($"{def.Name}: {limbTriangles[a].Count / 3} triangles, pivot {def.Pivot}, reach {Mathf.Sqrt(far) * TowTruck.Scale:0.0} m, tip {tip}, " +
                           $"end {thickness * TowTruck.Scale:0.00} m thick");
            }
            Plugin.Log.LogInfo($"[Towing] limbs: the mesh has {count} piece(s); " + string.Join("; ", report) + ".");
            if (sLimbs.Count == 0) return null;
            return Subset(mesh, hull, "TheExpanse_TruckHull");
        }

        // How thick a limb is near its end (model units): its vertices in the last stretch toward the tip (60 to 90% of the
        // way, short of any knob at the very end), their spread across the pivot-to-tip line, the two cross axes averaged.
        static float EndThickness(Vector3[] vertices, List<int> triangles, Vector3 pivot, Vector3 rest)
        {
            float length = rest.magnitude;
            if (length < 1e-4f) return 0f;
            var axis = rest / length;
            var u = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            var w = Vector3.Cross(axis, u);
            float uMin = float.MaxValue, uMax = float.MinValue, wMin = float.MaxValue, wMax = float.MinValue;
            foreach (int v in triangles)
            {
                var d = vertices[v] - pivot;
                float along = Vector3.Dot(d, axis) / length;
                if (along < 0.6f || along > 0.9f) continue;
                float a = Vector3.Dot(d, u), b = Vector3.Dot(d, w);
                uMin = Mathf.Min(uMin, a); uMax = Mathf.Max(uMax, a); wMin = Mathf.Min(wMin, b); wMax = Mathf.Max(wMax, b);
            }
            return uMax < uMin ? 0f : ((uMax - uMin) + (wMax - wMin)) * 0.5f;
        }

        // Every frame (LateUpdate, after the truck has moved and the aim point is found).
        internal static void Frame()
        {
            if (sLimbs.Count == 0 || sTruck == null) return;
            bool aiming = Weapons.Allowed && Weapons.ArmsMode;
            float step = Mathf.Max(1f, Plugin.TowingArmSpeed.Value) * Time.deltaTime;
            var aim = sTruck.InverseTransformPoint(Pdc.AimPoint);         // model units
            var nose = Vector3.left;
            float limit = Mathf.Clamp(Plugin.TowingArmMaxAngle.Value, 0f, 170f);
            foreach (var limb in sLimbs)
            {
                if (limb.Pivot == null) continue;
                if (limb.Kind == Kind.Leg)
                {
                    // turned to point back (the truck tows from behind: the drive pushes it ahead of the load) and down from
                    // the hip ([Towing] LegDownAngle), clear of the belly; hanging toward what pulls it, never higher than that
                    var back = LegBack * limb.Rest.normalized;
                    var flat = new Vector3(back.x, 0f, back.z).normalized;
                    float downAngle = Mathf.Clamp(Plugin.TowingLegDown.Value, 0f, 80f) * Mathf.Deg2Rad;
                    var rest = (flat * Mathf.Cos(downAngle) + Vector3.down * Mathf.Sin(downAngle)).normalized;
                    var restPose = Quaternion.FromToRotation(back, rest) * LegBack;
                    if (limb.PullTo == null)
                    {
                        limb.Pivot.localRotation = Quaternion.Slerp(limb.Pivot.localRotation, restPose, 1f - Mathf.Exp(-4f * Time.deltaTime));
                        continue;
                    }
                    var to = sTruck.InverseTransformPoint(limb.PullTo.Value) - limb.PivotLocal;
                    if (to.sqrMagnitude < 1e-6f) continue;
                    // rigid, no farther than [Towing] LegMaxAngle from the rest, and never pulled up past it (into the hull)
                    var dir = to.normalized;
                    if (dir.y > rest.y) dir = (new Vector3(dir.x, 0f, dir.z).normalized * Mathf.Sqrt(1f - rest.y * rest.y) + Vector3.up * rest.y).normalized;
                    float legLimit = Mathf.Clamp(Plugin.TowingLegMaxAngle.Value, 0f, 90f);
                    float legOff = Vector3.Angle(rest, dir);
                    if (legOff > legLimit) dir = Vector3.Slerp(rest, dir, legLimit / legOff).normalized;
                    // the small turn from the rest, after the turn to it (a turn straight from the modelled pose went over
                    // the top and swung the hip up into the hull)
                    var hang = Quaternion.FromToRotation(rest, dir) * restPose;
                    limb.Pivot.localRotation = Quaternion.Slerp(limb.Pivot.localRotation, hang, 1f - Mathf.Exp(-4f * Time.deltaTime));
                    continue;
                }
                var want = Quaternion.identity;
                // CUTTER mode: the arm of the cutter not in use swung out to its side and down, out of the way
                bool stowed = aiming && Weapons.Mode == WeaponMode.Cutter &&
                              (limb.Name == "RightArm" ? !TowCutter.ScalpelInUse : limb.Name == "LeftArm" && TowCutter.ScalpelInUse);
                if (stowed)
                {
                    var outward = new Vector3(0f, 0f, Mathf.Sign(limb.PivotLocal.z == 0f ? 1f : limb.PivotLocal.z));
                    var down = (outward * 0.6f + Vector3.down + nose * 0.15f).normalized;
                    want = Quaternion.FromToRotation(limb.Rest.normalized, down);
                }
                else if (aiming)
                {
                    var dir = aim - limb.PivotLocal;
                    if (dir.sqrMagnitude > 1e-6f)
                    {
                        dir.Normalize();
                        // no farther off the nose than the limit
                        float off = Vector3.Angle(nose, dir);
                        if (off > limit) dir = Vector3.Slerp(nose, dir, limit / off).normalized;
                        want = Quaternion.FromToRotation(limb.Rest.normalized, dir);
                    }
                }
                limb.Pivot.localRotation = Quaternion.RotateTowards(limb.Pivot.localRotation, want, step);
            }
        }

        // ---- the mesh ----------------------------------------------------------------------------------------------------

        // The connected pieces of the mesh: vertices at the same place (to 1 mm) are one; triangles sharing one are one
        // piece. The piece of each triangle, and how many pieces.
        static int[] Pieces(Vector3[] vertices, int[] triangles, out int count)
        {
            var weld = new int[vertices.Length];
            var byPlace = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < vertices.Length; i++)
            {
                var key = Vector3Int.RoundToInt(vertices[i] * 1000f);
                if (!byPlace.TryGetValue(key, out int w)) byPlace[key] = w = byPlace.Count;
                weld[i] = w;
            }
            var parent = new int[byPlace.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            int tris = triangles.Length / 3;
            for (int t = 0; t < tris; t++)
            {
                int a = Find(weld[triangles[t * 3]]);
                parent[Find(weld[triangles[t * 3 + 1]])] = a;
                parent[Find(weld[triangles[t * 3 + 2]])] = a;
            }
            var label = new Dictionary<int, int>();
            var pieceOf = new int[tris];
            for (int t = 0; t < tris; t++)
            {
                int root = Find(weld[triangles[t * 3]]);
                if (!label.TryGetValue(root, out int p)) label[root] = p = label.Count;
                pieceOf[t] = p;
            }
            count = label.Count;
            return pieceOf;
        }

        // A copy of the mesh's vertices with only some of its triangles.
        static Mesh Subset(Mesh source, List<int> triangles, string name)
        {
            var mesh = new Mesh { name = name, indexFormat = source.indexFormat };
            mesh.vertices = source.vertices;
            mesh.normals = source.normals;
            mesh.tangents = source.tangents;
            var uv = new List<Vector2>();
            for (int channel = 0; channel < 4; channel++)
            {
                uv.Clear();
                source.GetUVs(channel, uv);
                if (uv.Count == source.vertexCount) mesh.SetUVs(channel, uv);
            }
            if (source.colors.Length == source.vertexCount) mesh.colors = source.colors;
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
