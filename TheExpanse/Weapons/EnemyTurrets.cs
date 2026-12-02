using System.Collections.Generic;
using BBI.Unity.Game;
using Unity.Entities;
using UnityEngine;

namespace TheExpanse
{
    // Enemy PDC turrets ([Enemies]): small turrets (the placed turrets' model, dark with a red slot) floating around the
    // salvage stations, the Polaris and the village ships (riding with them), set up with the stations (StationDamage).
    //   target:  your ship while you fly it, or a torpedo of yours in flight, whichever is nearer, tracked within
    //            TrackingRange and fired on as a threat (within CloseRange, or closing to reach it within
    //            ThreatSeconds), in bursts of BurstSeconds with HoldSeconds between;
    //   aim:     poor: the gun turns at EnemyTurnRate toward where the target was a moment ago (it lags a moving
    //            target), and each round lands up to ScatterMeters off where it aims (meters, not degrees: as
    //            likely to miss close in as far out);
    //   fire:    EnemyFireRate rounds a second, every one a red tracer, no sound. A round hitting your ship heats the
    //            part it hits (EnemyDamagePerRound); one meeting a torpedo sets it off. Ammunition is unlimited; a
    //            turret that has hit your ship tracks it EnemyBurstAfterHit seconds more, then only your torpedoes;
    //   hit:     one hit of anything (a PDC round, the rail gun's slug, a torpedo's blast) destroys it: a small blast,
    //            and it may spill loot as the stations do;
    //   HUD:     a red hexagon on each live one, with its distance, while seated (FlightHud).
    internal static class EnemyTurrets
    {
        sealed class Enemy
        {
            internal string Name = "";
            internal PdcTurrets.Built B;
            internal float Yaw, Pitch;                  // degrees, the gun's turn and raise in the turret's own frame
            internal Vector3 AimAt;                     // where it believes the target is (lagging)
            internal bool HasAim;
            internal float Due;                         // rounds owed this frame
            internal float OutAt = -1f;                 // Time.time it runs out (after first hitting your ship)
            internal float Burst;                       // seconds fired in this burst (cools while not firing)
            internal float HoldUntil = -1f;             // Time.time its overheat hold ends
            internal Vector3 LastPos, ParentScale;      // last frame's place (its velocity), its parent's scale undone
            internal bool HasLast;
            internal float Spread;                      // degrees each round may fly off, from the target's crossing speed
            internal bool TrackingYou, CloseToYou;     // this frame, for the HUD: its gun on you; you within its close range
            internal float FiredAt = -10f;              // Time.time of its last round
            internal bool FiredAtYou;                   // logged once: it opened fire on you in your suit
            internal bool Dead;
        }

        sealed class Round
        {
            internal Vector3 Position, Velocity;
            internal float Travelled;
            internal Enemy Owner = null!;
            internal LineRenderer Tracer = null!;
        }

        const float MuzzleSpeed = 900f, TracerLength = 30f, TracerWidth = 0.5f, TorpedoHitRadius = 6f;
        static readonly List<Enemy> sEnemies = new List<Enemy>();
        static readonly Dictionary<Collider, Enemy> sByCollider = new Dictionary<Collider, Enemy>();
        static readonly List<Round> sRounds = new List<Round>();
        static readonly Stack<LineRenderer> sFreeTracers = new Stack<LineRenderer>();
        static readonly List<(Vector3, Vector3)> sTorpedoes = new List<(Vector3, Vector3)>();
        static readonly RaycastHit[] sHits = new RaycastHit[16];
        static Material? sTracerMaterial;
        static Transform? sTracerRoot;
        static int sSpawned, sKilled;

        internal static void Reset()
        {
            sEnemies.Clear();
            sByCollider.Clear();
            sRounds.Clear();
            sFreeTracers.Clear();
            if (sTracerRoot != null) Object.Destroy(sTracerRoot.gameObject);
            sTracerRoot = null;
            sSpawned = sKilled = 0;
            sSuit = null;
            sSuitTarget = false;
            sSparks.Clear();
            sShown = true;
            sHitsLogged.Clear();
            sHitChecks.Clear();
            sFreeSparks.Clear();
        }

        // The live ones, for the HUD's red hexagons.
        // For the HUD: how many live turrets have their guns on you, how many are firing (at you or your torpedoes),
        // and whether you are in the safe zone round the bay.
        internal static int Tracked { get; private set; }
        internal static int Firing { get; private set; }
        // enemy rounds that landed on your ship, this session (CinematicCam's "arm hit" reads it, by reflection)
        internal static int ShipHits { get; private set; }
        internal static bool SafeNow { get; private set; }
        static bool IsFiring(Enemy e) => Time.time - e.FiredAt < 0.3f;

        internal struct Marker { internal Vector3 At; internal bool Tracking, Firing, Close; }

        internal static void Live(List<Marker> into)
        {
            into.Clear();
            foreach (var e in sEnemies)
                if (!e.Dead && e.B.Root != null && e.B.Root.gameObject.activeInHierarchy)
                    into.Add(new Marker { At = e.B.Holder.position, Tracking = e.TrackingYou, Firing = IsFiring(e), Close = e.CloseToYou });
        }

        internal static void LivePositions(List<Vector3> into)
        {
            into.Clear();
            foreach (var e in sEnemies) if (!e.Dead && e.B.Root != null && e.B.Root.gameObject.activeInHierarchy) into.Add(e.B.Holder.position);
        }

        // From StationDamage's setup: count turrets around a target, out of its drawn box, riding with it.
        // station: a salvage station's turrets sit closer in (0.7 of its box's half-diagonal, not 1.2) and lean toward
        // the work bay (the side you come from).
        internal static void SpawnAround(Transform owner, Bounds box, int count, string name, bool station = false, List<Collider>? skin = null, bool carrier = false)
        {
            if (!Plugin.Enabled.Value || count <= 0 || owner == null) return;          // made even with Enemy Turrets off: shown when it is switched on
            // a station: a tight diamond floating off its face toward the bay
            if (station) { Diamond(owner, box, count, name, skin); return; }
            if (skin != null && skin.Count > 0)
            {
                // the Polaris: on its hull like a battleship's guns (rows along both sides, one on top, one under);
                // a village ship: along its length, from any side
                if (carrier ? OnSkin(owner, box, count, name, false, skin, Battleship(box, count)) : OnSkin(owner, box, count, name, station, skin)) return;
                Plugin.Log.LogInfo($"[Enemies] no ray met the skin of '{owner.name}' ({skin.Count} collider(s)); floating round it instead.");
            }
            float radius = Mathf.Max(5f, box.extents.magnitude) * (station ? 0.7f : 1.2f);
            float size = Mathf.Max(0.5f, Plugin.EnemySize.Value);
            var toBay = Vector3.zero;
            if (station)
            {
                var bay = SceneLookup.Root(BackgroundConstants.BayRootObjectName);
                var bayAt = bay != null ? bay.position : Vector3.zero;
                if ((bayAt - box.center).sqrMagnitude > 1f) toBay = (bayAt - box.center).normalized;
            }
            for (int i = 0; i < count; i++)
            {
                // spread round it: a golden-angle spiral over the sphere, turned at random
                float k = (i + 0.5f) / count;
                float theta = Mathf.Acos(1f - 2f * k), phi = i * 2.39996f + Random.value * 6.283f;
                var dir = new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi), Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Sin(phi)).normalized;
                // a station's: mostly on the bay's side, still spread round
                if (toBay != Vector3.zero) dir = (dir * 0.45f + toBay).normalized;
                // a station: on a sphere round it; a ship (the Polaris, the big village ships): just off its hull, on the
                // box it fills (a long ship's turrets along its length, not a sphere as wide as it is long)
                var at = station ? box.center + dir * radius : box.center + Vector3.Scale(dir, box.extents) * 1.15f + dir * size;
                // standing on nothing: its base faces the station, its gun away from it
                var up = dir;
                var forward = Vector3.ProjectOnPlane(Random.onUnitSphere, up);
                if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(Vector3.forward, up);
                var built = PdcTurrets.Build(owner, at, up, forward.normalized, size, enemy: true);
                var e = new Enemy { Name = $"{name} turret {i + 1}", B = built };
                foreach (var c in built.Colliders) sByCollider[c] = e;
                sEnemies.Add(e);
                sSpawned++;
            }
            Plugin.Log.LogInfo($"[Enemies] {count} turret(s) around '{owner.name}' ({name}), its box {box.size.x:0} x {box.size.y:0} x {box.size.z:0} m, " +
                               (station ? $"{radius:0} m out" : "just off its hull") + $" ({sSpawned} in all).");
        }

        // On the target's skin: spread evenly along its longest side (the middle 80 %), each standing on the hull where a
        // ray from outside toward that point of the long axis first meets it, from a side picked at random (a station's
        // mostly from the work bay's side). False when none could be placed (then they float round it).
        // A station's turrets: count of them in a ring (a diamond for 4: top, right, bottom, left) StationSpacing out
        // from its middle, in a plane facing the work bay, StationStandoff off the station's face toward the bay (where
        // a ray from the bay's side toward its middle first meets it). Each stands facing the bay: the whole bay side
        // in its sight.
        static void Diamond(Transform owner, Bounds box, int count, string name, List<Collider>? skin)
        {
            float size = Mathf.Max(0.5f, Plugin.EnemySize.Value);
            var toBay = BayAt() - box.center;
            toBay = toBay.sqrMagnitude > 1f ? toBay.normalized : Vector3.up;
            Physics.SyncTransforms();
            var ray = new Ray(box.center + toBay * (box.extents.magnitude + 50f), -toBay);
            float best = float.MaxValue;
            string on = "its box";
            if (skin != null)
            {
                bool hasMesh = skin.Exists(c => c is MeshCollider);
                foreach (var c in skin)
                    if (c != null && c.enabled && (!hasMesh || !(c is BoxCollider)) && c.Raycast(ray, out var hit, box.extents.magnitude * 2f + 100f) && hit.distance < best)
                    { best = hit.distance; on = $"'{c.name}'"; }
            }
            if (best == float.MaxValue && !box.IntersectRay(ray, out best)) best = box.extents.magnitude + 50f;
            var face = ray.GetPoint(best);
            float standoff = Mathf.Max(0f, Plugin.EnemyStationStandoff.Value), spacing = Mathf.Max(0f, Plugin.EnemyStationSpacing.Value);
            var middle = face + toBay * standoff;
            var right = Vector3.Cross(Vector3.up, toBay);
            if (right.sqrMagnitude < 1e-4f) right = Vector3.Cross(Vector3.forward, toBay);
            right.Normalize();
            var up2 = Vector3.Cross(toBay, right);
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.PI * 2f / count;
                var at = count == 1 ? middle : middle + (up2 * Mathf.Cos(a) + right * Mathf.Sin(a)) * spacing;
                var built = PdcTurrets.Build(owner, at, toBay, up2, size, enemy: true);
                var e = new Enemy { Name = $"{name} turret {i + 1}", B = built };
                foreach (var c in built.Colliders) sByCollider[c] = e;
                sEnemies.Add(e);
                sSpawned++;
            }
            Plugin.Log.LogInfo($"[Enemies] {count} turret(s) in a ring {spacing:0} m wide-radius facing the bay, {standoff:0} m off the face of '{owner.name}' ({name}) on {on} " +
                               $"at {face} ({Vector3.Distance(middle, BayAt()):0} m from the bay) ({sSpawned} in all).");
        }

        // The Polaris's layout: (along its length -1..1, which way out) for each turret: one on top and one under, in the
        // middle; the rest in rows along both sides (3 a side for 8). Its long axis is the box's longest, its height the
        // shortest, its sides the other.
        static List<(float along, Vector3 side)> Battleship(Bounds box, int count)
        {
            var s = box.size;
            int k = s.x >= s.y && s.x >= s.z ? 0 : s.y >= s.z ? 1 : 2;
            int a = (k + 1) % 3, b = (k + 2) % 3;
            int upAxis = s[a] <= s[b] ? a : b, sideAxis = upAxis == a ? b : a;
            var up = Vector3.zero; up[upAxis] = 1f;
            var side = Vector3.zero; side[sideAxis] = 1f;
            var list = new List<(float, Vector3)>();
            int rows = count >= 2 ? count - 2 : 0;
            int perSide = rows / 2, extra = rows - perSide * 2;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                int n = perSide + (sign > 0 ? extra : 0);
                for (int i = 0; i < n; i++) list.Add((n == 1 ? 0f : Mathf.Lerp(-0.75f, 0.75f, i / (float)(n - 1)), side * sign));
            }
            if (count >= 1) list.Add((0f, up));
            if (count >= 2) list.Add((0f, -up));
            return list;
        }

        static bool OnSkin(Transform owner, Bounds box, int count, string name, bool station, List<Collider> skin, List<(float along, Vector3 side)>? layout = null)
        {
            if (layout != null) count = layout.Count;
            var size3 = box.size;
            int k = size3.x >= size3.y && size3.x >= size3.z ? 0 : size3.y >= size3.z ? 1 : 2;
            var axis = Vector3.zero; axis[k] = 1f;
            float half = box.extents[k] * 0.8f, reach = box.extents.magnitude * 2f + 10f;
            float size = Mathf.Max(0.5f, Plugin.EnemySize.Value);
            var toBay = Vector3.zero;
            if (station)
            {
                var bay = SceneLookup.Root(BackgroundConstants.BayRootObjectName);
                var bayAt = bay != null ? bay.position : Vector3.zero;
                toBay = Vector3.ProjectOnPlane(bayAt - box.center, axis);
                if (toBay.sqrMagnitude > 1f) toBay.Normalize(); else toBay = Vector3.zero;
            }
            int placed = 0;
            // the colliders were just made: their places known to the physics before rays are cast at them
            Physics.SyncTransforms();
            var spots = new List<string>();
            bool hasMesh = skin.Exists(c => c is MeshCollider);
            int rayHits = 0;
            var meshes = new Dictionary<Mesh, (Vector3[] v, Vector3[] n)>();
            for (int i = 0; i < count; i++)
            {
                var along0 = layout != null ? box.center + axis * (layout[i].along * box.extents[k])
                           : box.center + axis * (count == 1 ? 0f : Mathf.Lerp(-half, half, i / (float)(count - 1)));
                bool done = false;
                for (int tries = 0; tries < 32 && !done; tries++)
                {
                    var side = layout != null ? layout[i].side : Vector3.ProjectOnPlane(Random.onUnitSphere, axis);
                    if (side.sqrMagnitude < 1e-3f) continue;
                    side.Normalize();
                    if (toBay != Vector3.zero && tries < 20) side = (side * 0.5f + toBay).normalized;
                    // the middle of a ring or a frame may be open: after a few misses, aimed off the axis (within the
                    // middle of the box's cross section) and a little along it
                    var along = along0;
                    if (tries >= 6)
                    {
                        var across = Vector3.ProjectOnPlane(Random.insideUnitSphere, axis);
                        if (layout != null) across = Vector3.ProjectOnPlane(across, side);       // its side kept
                        along += Vector3.Scale(across, box.extents) * 0.6f + axis * (Random.Range(-0.15f, 0.15f) * box.size[k]);
                    }
                    var ray = new Ray(along + side * reach, -side);
                    RaycastHit best = default;
                    float bestDistance = float.MaxValue;
                    // the real shapes first: a box stands in for a piece whose mesh could not be read, and its faces
                    // may be well off the drawn hull (a turret on one would float); boxes only in the last tries
                    bool boxesToo = !hasMesh || tries >= 26;
                    foreach (var c in skin)
                        if (c != null && c.enabled && (boxesToo || !(c is BoxCollider)) && c.Raycast(ray, out var hit, reach * 2f) && hit.distance < bestDistance) { best = hit; bestDistance = hit.distance; }
                    if (bestDistance == float.MaxValue) continue;
                    rayHits++;
                    var up = best.normal.sqrMagnitude > 0.5f ? best.normal.normalized : side;
                    if (Vector3.Dot(up, side) < 0f) up = -up;           // facing out, toward where the ray came from
                    Place(best.point, up, i);
                    done = true;
                    spots.Add($"#{i + 1} on '{best.collider.name}' ({(best.collider is BoxCollider ? "box" : "shape")}) at {best.point} ({Vector3.Distance(best.point, box.center):0} m from the middle, {Vector3.Distance(best.point, BayAt()):0} m from the bay, try {tries + 1})");
                }
                // no ray met it: the outermost point of its meshes on a side, in that slice of its length (read from
                // the meshes themselves, not the physics)
                for (int sides = 0; sides < 4 && !done; sides++)
                {
                    var side = layout != null ? layout[i].side : Vector3.ProjectOnPlane(Random.onUnitSphere, axis);
                    if (side.sqrMagnitude < 1e-3f) continue;
                    side.Normalize();
                    if (toBay != Vector3.zero && sides < 3) side = (side * 0.5f + toBay).normalized;
                    if (!MeshSpot(skin, along0, axis, side, Mathf.Max(5f, box.size[k] * 0.04f), meshes, out var point, out var up, out var on)) continue;
                    Place(point, up, i);
                    done = true;
                    spots.Add($"#{i + 1} on '{on}' (by its mesh) at {point} ({Vector3.Distance(point, box.center):0} m from the middle, {Vector3.Distance(point, BayAt()):0} m from the bay)");
                }
                if (!done) spots.Add($"#{i + 1} missed (32 rays, 4 mesh sides)");
            }
            if (rayHits == 0) Diagnose(owner, skin, box);
            if (placed == 0) return false;
            Plugin.Log.LogInfo($"[Enemies] {placed} of {count} turret(s) on the skin of '{owner.name}' ({name}), its box {size3.x:0} x {size3.y:0} x {size3.z:0} m, " +
                               $"along its {"xyz"[k]} ({box.size[k]:0} m) ({sSpawned} in all): {string.Join("; ", spots)}.");
            return true;

            void Place(Vector3 point, Vector3 up, int idx)
            {
                var forward = Vector3.ProjectOnPlane(axis, up);
                if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(Random.onUnitSphere, up);
                var built = PdcTurrets.Build(owner, point, up, forward.normalized, size, enemy: true);
                var e = new Enemy { Name = $"{name} turret {idx + 1}", B = built };
                foreach (var c in built.Colliders) sByCollider[c] = e;
                sEnemies.Add(e);
                sSpawned++;
                placed++;
            }
        }

        // The outermost vertex of the skin's readable meshes toward side, within slice of along on the axis: its world
        // point and normal (facing out), and the piece's name.
        static bool MeshSpot(List<Collider> skin, Vector3 along, Vector3 axis, Vector3 side, float slice,
                             Dictionary<Mesh, (Vector3[] v, Vector3[] n)> cache, out Vector3 point, out Vector3 up, out string on)
        {
            point = Vector3.zero; up = side; on = "";
            float best = float.MinValue;
            float at = Vector3.Dot(along, axis);
            foreach (var c in skin)
            {
                if (c == null) continue;
                var filter = c.GetComponent<MeshFilter>();
                var renderer = c.GetComponent<Renderer>();
                if (filter == null || renderer == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable) continue;
                var b = renderer.bounds;
                // only pieces reaching into the slice
                float lo = Vector3.Dot(b.center, axis) - Vector3.Dot(b.extents, new Vector3(Mathf.Abs(axis.x), Mathf.Abs(axis.y), Mathf.Abs(axis.z)));
                float hi = 2f * Vector3.Dot(b.center, axis) - lo;
                if (hi < at - slice || lo > at + slice) continue;
                var mesh = filter.sharedMesh;
                if (!cache.TryGetValue(mesh, out var data)) cache[mesh] = data = (mesh.vertices, mesh.normals);
                var m = c.transform.localToWorldMatrix;
                for (int v = 0; v < data.v.Length; v++)
                {
                    var w = m.MultiplyPoint3x4(data.v[v]);
                    if (Mathf.Abs(Vector3.Dot(w, axis) - at) > slice) continue;
                    float score = Vector3.Dot(w - along, side);
                    if (score <= best) continue;
                    best = score;
                    point = w;
                    up = data.n != null && data.n.Length == data.v.Length ? m.MultiplyVector(data.n[v]).normalized : side;
                    on = c.name;
                }
            }
            if (best == float.MinValue) return false;
            if (Vector3.Dot(up, side) < 0.2f) up = side;            // a vertex's normal facing in or along: stand it out from the side
            return true;
        }

        // Why no ray met a target's skin: a few of its colliders as the physics has them.
        static void Diagnose(Transform owner, List<Collider> skin, Bounds box)
        {
            var lines = new List<string>();
            for (int i = 0; i < skin.Count && lines.Count < 4; i++)
            {
                var c = skin[i];
                if (c == null) { lines.Add("(gone)"); continue; }
                var b = c.bounds;
                var r = c.GetComponent<Renderer>();
                bool self = c.Raycast(new Ray(b.center + Vector3.up * (b.extents.y + 50f), Vector3.down), out _, b.size.y + 100f);
                lines.Add($"'{c.name}' {c.GetType().Name} enabled {c.enabled} active {c.gameObject.activeInHierarchy} trigger {c.isTrigger} " +
                          $"body {(c.attachedRigidbody != null ? c.attachedRigidbody.name + (c.attachedRigidbody.isKinematic ? " (kinematic)" : "") : "none")} " +
                          $"bounds {b.center} size {b.size}, drawn {(r != null ? r.bounds.center + " size " + r.bounds.size : "-")}, a ray straight down at it hits: {self}");
            }
            Plugin.Log.LogInfo($"[Enemies] no ray met '{owner.name}' (box middle {box.center}, {skin.Count} collider(s)); first ones: {string.Join("; ", lines)}.");
        }

        // PDC aim assist: the live turret nearest the middle of the reticle (within tan of the aim line), in range and
        // in sight from the eye (the first thing a ray toward it meets is the turret, or nothing nearer than it).
        static bool sShown = true;                  // the turrets shown (Enemy Turrets on)
        static Enemy? sAssisted;                    // the PDC aim assist's current pick

        internal static bool InReticle(Vector3 eye, Vector3 dir, float tan, float range, out Vector3 at, out Collider? collider, out string name)
        {
            at = Vector3.zero; collider = null; name = "";
            float best = tan;
            Enemy? found = null;
            foreach (var e in sEnemies)
            {
                if (e.Dead || e.B.Holder == null || !e.B.Holder.gameObject.activeInHierarchy) continue;
                var to = e.B.Holder.position - eye;
                float along = Vector3.Dot(to, dir);
                if (along <= 1f || along > range) continue;
                float off = (to - dir * along).magnitude / along;
                if (e == sAssisted ? off >= tan * 1.5f : off >= best) continue;
                // in sight
                float distance = to.magnitude;
                if (Physics.Raycast(eye, to / distance, out var hit, distance, ~0, QueryTriggerInteraction.Ignore)
                    && hit.distance < distance - 3f * Mathf.Max(0.5f, Plugin.EnemySize.Value) && !sByCollider.ContainsKey(hit.collider))      // another turret in the way is a target too
                {
                    var part = hit.collider.GetComponentInParent<StructurePart>();
                    bool own = (part != null && FlightModel.IsShipPart(part)) || (FlightSeat.PlayerCollider != null && hit.collider == FlightSeat.PlayerCollider);
                    if (!own) continue;
                }
                // held on the one it already has while that stays in (half as wide again), so the guns do not swing between
                // turrets close together
                if (e == sAssisted && off < tan * 1.5f) { found = e; break; }
                best = off; found = e;
            }
            sAssisted = found;
            if (found == null) return false;
            at = found.B.Holder.position;
            collider = found.B.Colliders.Length > 0 ? found.B.Colliders[0] : null;
            name = found.Name;
            return true;
        }

        // ---- being hit -------------------------------------------------------------------------------------------

        internal static bool Hit(Collider? c, Vector3 point, Vector3 dir)
        {
            if (c == null || !sByCollider.TryGetValue(c, out var e)) return false;
            Kill(e, point, dir);
            return true;
        }

        internal static void Blast(Vector3 at, float radius)
        {
            foreach (var e in sEnemies.ToArray())
                if (!e.Dead && e.B.Holder != null && (e.B.Holder.position - at).sqrMagnitude <= radius * radius)
                    Kill(e, e.B.Holder.position, (e.B.Holder.position - at).normalized);
        }

        static void Kill(Enemy e, Vector3 point, Vector3 dir)
        {
            if (e.Dead || e.B.Root == null) return;
            e.Dead = true;
            sKilled++;
            var middle = e.B.Holder.position;
            StationDamage.Boom(middle, Mathf.Clamp(Plugin.EnemySize.Value / 4f, 0.3f, 2f));
            try { StationLoot.OnBroken(e.Name, middle, -dir.normalized, anyPiece: true, inherit: Vector3.zero); }
            catch (System.Exception ex) { Plugin.Log.LogWarning("[Enemies] loot: " + ex.Message); }
            e.B.Root.gameObject.SetActive(false);
            Plugin.Log.LogInfo($"[Enemies] '{e.Name}' destroyed ({sKilled} of {sSpawned}).");
        }

        // ---- every frame (LateUpdate, before the ship's weapons) ------------------------------------------------

        internal static void Frame()
        {
            FlySparks(Time.deltaTime);
            CheckHits();
            FadeFlash();
            if (sEnemies.Count == 0 && sRounds.Count == 0) return;
            // Enemy Turrets switched off (or back on) in the options: all of them hidden (or shown again), their rounds gone
            bool on = Plugin.Enabled.Value && Plugin.EnemiesEnabled.Value;
            if (on != sShown)
            {
                sShown = on;
                foreach (var e in sEnemies) if (!e.Dead && e.B.Root != null) e.B.Root.gameObject.SetActive(on);
                if (!on) { foreach (var r in sRounds) Free(r.Tracer); sRounds.Clear(); }
                Plugin.Log.LogInfo($"[Enemies] turrets {(on ? "shown" : "hidden")} ({sEnemies.Count} in all).");
            }
            if (!on) { Tracked = Firing = 0; SafeNow = false; return; }
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            var shipCenter = Vector3.zero;
            bool flying = FlightModel.Flying && FlightCamera.TryShipFrame(out shipCenter, out _, out _);
            // the safe bubble round the work bay: your ship in it is not fired on
            SafeNow = false;
            if (flying && Plugin.EnemySafeZone.Value && InSafeZone(shipCenter)) { flying = false; SafeNow = true; }
            var shipVelocity = flying ? FlightModel.PointVelocity(shipCenter) : Vector3.zero;
            // or you in your suit (PlayerDamage on, not seated): the same target, your body
            sSuitTarget = false;
            if (!FlightModel.Flying && !FlightSeat.Seated && Plugin.EnemyPlayerDamageOn.Value && Suit() is Collider suit && suit.gameObject.activeInHierarchy)
            {
                var at = suit.bounds.center;
                if (Plugin.EnemySafeZone.Value && InSafeZone(at)) SafeNow = true;
                else
                {
                    sSuitTarget = flying = true;
                    shipCenter = at;
                    shipVelocity = suit.attachedRigidbody != null ? suit.attachedRigidbody.velocity : Vector3.zero;
                }
            }
            if (sSuitTarget != sWasSuitTarget)
            {
                sWasSuitTarget = sSuitTarget;
                Plugin.Log.LogInfo(sSuitTarget ? $"[Enemies] you are a target in your suit (at {shipCenter})." : "[Enemies] you are no longer a target in your suit.");
            }
            Torpedo.FlyingPositions(sTorpedoes);
            float range = Mathf.Max(50f, Plugin.EnemyRange.Value);
            float close = Mathf.Clamp(Plugin.EnemyCloseRange.Value, 0f, range), suitClose = Mathf.Clamp(Plugin.EnemySuitCloseRange.Value, 0f, range);
            float threatSeconds = Mathf.Max(0f, Plugin.EnemyThreatSeconds.Value);
            foreach (var e in sEnemies)
            {
                if (e.Dead || e.B.Root == null || !e.B.Root.gameObject.activeInHierarchy) continue;
                KeepSize(e);
                var from = e.B.Holder.position;
                // its own velocity (riding the Polaris or a ship), for how fast a target closes on it
                var own = e.HasLast ? (from - e.LastPos) / dt : Vector3.zero;
                // for the HUD: inside its close range of you (you can be fired on however slowly you come)
                e.TrackingYou = false;
                float closeYou = sSuitTarget ? suitClose : close;
                e.CloseToYou = flying && (shipCenter - from).sqrMagnitude <= closeYou * closeYou;
                e.LastPos = from; e.HasLast = true;
                // the target: your ship, or a torpedo nearer than it, within reach
                bool has = false;
                Vector3 target = Vector3.zero, targetVelocity = Vector3.zero;
                float best = range * range;
                // done with your ship (BurstAfterHit after first hitting it): torpedoes only; you in your suit are not
                // under that limit
                bool shipOff = !sSuitTarget && e.OutAt >= 0f && Time.time > e.OutAt;
                if (flying && !shipOff && (shipCenter - from).sqrMagnitude <= best) { target = shipCenter; targetVelocity = shipVelocity; best = (shipCenter - from).sqrMagnitude; has = true; }
                bool torpedo = false;
                foreach (var (t, v) in sTorpedoes)
                    if ((t - from).sqrMagnitude < best)
                    {
                        // a torpedo: led, where it will be when a round gets there
                        float flight = Mathf.Sqrt((t - from).sqrMagnitude) / MuzzleSpeed;
                        target = t + v * flight; targetVelocity = v; best = (t - from).sqrMagnitude; has = true; torpedo = true;
                    }
                if (!has) { e.HasAim = false; e.Due = 0f; continue; }
                e.TrackingYou = !torpedo;
                // the threat: how soon it would be on the turret at the speed it closes (ThreatSeconds of closing), or
                // anything within CloseRange; a slow ship has to come close, a torpedo is a threat as soon as it is seen
                float distance = Mathf.Sqrt(best);
                float closing = distance > 1e-3f ? -Vector3.Dot(targetVelocity - own, (target - from) / distance) : 0f;
                bool threat = distance <= Mathf.Max(!torpedo && sSuitTarget ? suitClose : close, closing * threatSeconds);
                // the spread: tight on a target holding its bearing, wide on one crossing (its speed across the line of
                // fire, ScatterMin degrees at rest up to ScatterMax at ScatterSpeed)
                if (distance > 1e-3f)
                {
                    var rel = targetVelocity - own;
                    var dir = (target - from) / distance;
                    float across = (rel - dir * Vector3.Dot(rel, dir)).magnitude;
                    float k = Mathf.Clamp01(across / Mathf.Max(0.1f, Plugin.EnemyScatterSpeed.Value));
                    e.Spread = Mathf.Lerp(Mathf.Max(0f, Plugin.EnemyScatter.Value), Mathf.Max(0f, Plugin.EnemyScatterMax.Value), k);
                }
                // where it thinks the target is: catching up slowly on your ship (poor tracking), quickly on a torpedo
                float lag = Mathf.Max(0f, torpedo ? Plugin.EnemyTorpedoLag.Value : Plugin.EnemyShipLag.Value);
                e.AimAt = e.HasAim && lag > 0f ? Vector3.Lerp(e.AimAt, target, Mathf.Clamp01(dt / lag)) : target;
                e.HasAim = true;
                Turn(e, dt);
                // fire: only on a threat, on target, and not in its overheat hold (bursts of BurstSeconds, then
                // HoldSeconds to cool; a burst cut short cools off as long as it ran)
                var muzzleDir = e.B.Barrels.forward;
                bool holding = Time.time < e.HoldUntil;
                if (holding || !threat || Vector3.Angle(muzzleDir, e.AimAt - MuzzleOf(e)) > 4f)
                {
                    e.Due = 0f;
                    if (!holding) e.Burst = Mathf.Max(0f, e.Burst - dt);
                    continue;
                }
                e.Burst += dt;
                if (e.Burst >= Mathf.Max(0.2f, Plugin.EnemyBurstSeconds.Value)) { e.Burst = 0f; e.HoldUntil = Time.time + Mathf.Max(0f, Plugin.EnemyHoldSeconds.Value); }
                if (sSuitTarget && !torpedo && !e.FiredAtYou)
                {
                    e.FiredAtYou = true;
                    Plugin.Log.LogInfo($"[Enemies] '{e.Name}' firing at you in your suit at {distance:0} m (spread {e.Spread:0.#} deg).");
                }
                e.Due += dt * Mathf.Max(0.5f, Plugin.EnemyFireRate.Value);
                while (e.Due >= 1f) { e.Due -= 1f; Fire(e); }
                if (e.B.Spinner != null) e.B.Spinner.Rotate(0f, 0f, 1500f * dt, Space.Self);
            }
            Tracked = Firing = 0;
            foreach (var e in sEnemies)
            {
                if (e.Dead || e.B.Root == null || !e.B.Root.gameObject.activeInHierarchy) continue;
                if (e.TrackingYou) Tracked++;
                if (IsFiring(e)) Firing++;
            }
            Fly(dt);
        }

        // Its own size whatever its carrier's scale does (the Polaris's animation may scale it): the root's scale
        // undoes the parent's whenever that changes.
        static void KeepSize(Enemy e)
        {
            var parent = e.B.Root.parent;
            if (parent == null) return;
            var s = parent.lossyScale;
            if ((s - e.ParentScale).sqrMagnitude < 1e-8f) return;
            e.ParentScale = s;
            e.B.Root.localScale = new Vector3(1f / Mathf.Max(1e-6f, Mathf.Abs(s.x)), 1f / Mathf.Max(1e-6f, Mathf.Abs(s.y)), 1f / Mathf.Max(1e-6f, Mathf.Abs(s.z)));
        }

        static Transform? sBay;
        static float sNextBayLook;

        static Vector3 BayAt()
        {
            var bay = SceneLookup.Root(BackgroundConstants.BayRootObjectName);
            return bay != null ? bay.position : Vector3.zero;
        }

        static bool InSafeZone(Vector3 point)
        {
            if (sBay == null && Time.unscaledTime >= sNextBayLook)
            {
                sNextBayLook = Time.unscaledTime + 5f;
                sBay = SceneLookup.Root(BackgroundConstants.BayRootObjectName);
            }
            var bay = sBay != null ? sBay.position : Vector3.zero;
            float r = Mathf.Max(0f, Plugin.EnemySafeRadius.Value);
            return (point - bay).sqrMagnitude <= r * r;
        }

        static Vector3 MuzzleOf(Enemy e) => e.B.Barrels.position + e.B.Barrels.forward * PdcTurrets.BarrelHalf * e.B.Holder.lossyScale.x;

        // The gun turned toward its aim point at EnemyTurnRate: the base about its up, the gun about its pin.
        static void Turn(Enemy e, float dt)
        {
            var holder = e.B.Holder;
            var pivotWorld = holder.TransformPoint(PdcTurrets.Pivot);
            var local = Quaternion.Inverse(holder.rotation) * (e.AimAt - pivotWorld);
            float yawTo = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            float pitchTo = Mathf.Clamp(Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg, -85f, 85f);
            float step = Mathf.Max(1f, Plugin.EnemyTurnRate.Value) * dt;
            e.Yaw = Mathf.MoveTowardsAngle(e.Yaw, yawTo, step);
            e.Pitch = Mathf.MoveTowards(e.Pitch, pitchTo, step);
            var qYaw = Quaternion.AngleAxis(e.Yaw, Vector3.up);
            var q = qYaw * Quaternion.AngleAxis(-e.Pitch, Vector3.right);
            e.B.Base.localRotation = qYaw;
            e.B.Gun.localRotation = q;
            e.B.Barrels.localPosition = PdcTurrets.Pivot + q * new Vector3(0f, 0f, PdcTurrets.BarrelMiddle);
            e.B.Barrels.localRotation = q;
        }

        // How far out across the cone a round goes, 0 (dead center) to 1 (its edge): a 2D bell curve's radius (spread 0.4
        // of the edge), drawn again when past the edge. About a fifth of the rounds land within a quarter of the cone.
        static float CenterWeighted()
        {
            for (int i = 0; i < 4; i++)
            {
                float r = 0.4f * Mathf.Sqrt(-2f * Mathf.Log(Mathf.Max(1e-6f, Random.value)));
                if (r <= 1f) return r;
            }
            return Random.value;
        }

        static void Fire(Enemy e)
        {
            if (sRounds.Count >= 400) return;
            // scatter in degrees (a tighter group close in), within a cone of the turret's Spread, most rounds near its
            // middle (a bell curve, not even over the cone)
            var muzzle = MuzzleOf(e);
            var forward = e.B.Barrels.forward;
            var across = Vector3.ProjectOnPlane(Random.onUnitSphere, forward);
            if (across.sqrMagnitude > 1e-6f) across.Normalize();
            var off = across * (Mathf.Tan(Mathf.Min(e.Spread, 60f) * Mathf.Deg2Rad) * CenterWeighted());
            var dir = (forward + off).normalized;
            sRounds.Add(new Round { Position = muzzle, Velocity = dir * MuzzleSpeed, Owner = e, Tracer = TakeTracer() });
            e.FiredAt = Time.time;
        }

        static void Fly(float dt)
        {
            float range = Mathf.Max(50f, Plugin.EnemyRange.Value) * 1.2f;
            for (int i = sRounds.Count - 1; i >= 0; i--)
            {
                var r = sRounds[i];
                var step = r.Velocity * dt;
                float length = step.magnitude;
                bool done = false;
                if (length > 0f)
                {
                    // a torpedo on the way: shot down
                    if (Torpedo.ShootDown(r.Position, r.Position + step, TorpedoHitRadius)) done = true;
                    else
                    {
                        int n = Physics.RaycastNonAlloc(r.Position, step / length, sHits, length, ~0, QueryTriggerInteraction.Ignore);
                        float nearest = float.MaxValue;
                        RaycastHit hit = default;
                        bool found = false;
                        for (int k = 0; k < n; k++)
                        {
                            var h = sHits[k];
                            if (h.collider == null || h.distance >= nearest) continue;
                            if (sByCollider.ContainsKey(h.collider)) continue;                  // the turrets themselves
                            // you: hit only in your suit with PlayerDamage on (seated, the ship takes it)
                            if (h.collider == sSuit || (FlightSeat.PlayerCollider != null && h.collider == FlightSeat.PlayerCollider))
                                if (!(sSuitTarget && h.collider == sSuit)) continue;
                            nearest = h.distance; hit = h; found = true;
                        }
                        if (found) { OnHit(r, hit); done = true; }
                    }
                }
                r.Position += step;
                r.Travelled += length;
                if (done || r.Travelled > range) { Free(r.Tracer); sRounds.RemoveAt(i); continue; }
                var dir = r.Velocity.normalized;
                r.Tracer.SetPosition(0, r.Position - dir * Mathf.Min(TracerLength, r.Travelled));
                r.Tracer.SetPosition(1, r.Position);
                r.Tracer.enabled = true;
            }
        }

        // Your ship: the part heats, and the turret's last burst starts. Anything else (a station, a wreck) just stops it.
        static void OnHit(Round r, RaycastHit hit)
        {
            Sparks(hit.point, hit.normal, r.Velocity, 7, 18f);
            if (sSuit != null && hit.collider == sSuit) { HitPlayer(r); return; }
            var part = hit.collider.GetComponentInParent<StructurePart>();
            if (part == null || !FlightModel.IsShipPart(part)) return;
            ShipHits++;
            NoteHit(part);
            try { ReactorFire.HeatPart(part, Mathf.Max(0f, Plugin.EnemyDamagePerRound.Value)); }
            catch (System.Exception ex) { Plugin.Log.LogWarning("[Enemies] hit damage failed: " + ex.Message); }
            WeaponSounds.ShipHit();
            if (r.Owner.OutAt < 0f)
            {
                r.Owner.OutAt = Time.time + Mathf.Max(0f, Plugin.EnemyBurstAfterHit.Value);
                Plugin.Log.LogInfo($"[Enemies] '{r.Owner.Name}' hit your ship ('{part.name}'): {Plugin.EnemyBurstAfterHit.Value:0.#} s of fire left.");
            }
        }

        // ---- what a hit does to a part (a log for the first few hits on each kind of part) ----------------------
        // Each logged hit: the part, whether it can take damage (a vitality controller), its integrity before, and again
        // a second later (the game applies the change in its own systems): how much one round really took off.

        sealed class HitCheck { internal StructurePart Part = null!; internal Entity Entity; internal float Before; internal float At; internal string Name = ""; }
        static readonly Dictionary<string, int> sHitsLogged = new Dictionary<string, int>();
        static readonly List<HitCheck> sHitChecks = new List<HitCheck>();
        const int HitsLoggedPerKind = 3;

        static string KindOf(StructurePart part)
        {
            var name = part.name;
            int cut = name.IndexOfAny(new[] { ' ', '(' });
            return cut > 0 ? name.Substring(0, cut) : name;
        }

        static void NoteHit(StructurePart part)
        {
            try
            {
                string kind = KindOf(part);
                sHitsLogged.TryGetValue(kind, out int n);
                if (n >= HitsLoggedPerKind) return;
                sHitsLogged[kind] = n + 1;
                var vitality = part.VitalityController;
                var world = World.DefaultGameObjectInjectionWorld;
                var entity = vitality != null && vitality.EntityBlueprintComponent != null ? vitality.EntityBlueprintComponent.Entity : Entity.Null;
                string state = "no vitality controller (takes no damage)";
                float before = float.NaN;
                if (entity != Entity.Null && world != null && world.EntityManager.Exists(entity))
                {
                    var em = world.EntityManager;
                    if (em.HasComponent<ObjectIntegrityComponent>(entity))
                    {
                        var oi = em.GetComponentData<ObjectIntegrityComponent>(entity);
                        before = oi.Current;
                        state = $"integrity {oi.Current:0.#} (min {oi.Min:0.#}, max {oi.Max:0.#})";
                        sHitChecks.Add(new HitCheck { Part = part, Entity = entity, Before = oi.Current, At = Time.time + 1f, Name = part.name });
                    }
                    else state = "a vitality controller but no integrity";
                }
                Plugin.Log.LogInfo($"[Enemies] hit #{n + 1} on a '{kind}' ('{part.name}'): {state}; {Plugin.EnemyDamagePerRound.Value:0.#} heat damage.");
            }
            catch (System.Exception ex) { Plugin.Log.LogWarning("[Enemies] hit log: " + ex.Message); }
        }

        static void CheckHits()
        {
            if (sHitChecks.Count == 0) return;
            var world = World.DefaultGameObjectInjectionWorld;
            for (int i = sHitChecks.Count - 1; i >= 0; i--)
            {
                var h = sHitChecks[i];
                if (Time.time < h.At) continue;
                sHitChecks.RemoveAt(i);
                if (world == null || !world.EntityManager.Exists(h.Entity) || !world.EntityManager.HasComponent<ObjectIntegrityComponent>(h.Entity))
                { Plugin.Log.LogInfo($"[Enemies]   '{h.Name}' a second later: gone."); continue; }
                float now = world.EntityManager.GetComponentData<ObjectIntegrityComponent>(h.Entity).Current;
                Plugin.Log.LogInfo($"[Enemies]   '{h.Name}' a second later: integrity {now:0.#} ({now - h.Before:+0.#;-0.#;0} since the hit, more rounds included).");
            }
        }

        // ---- you, in your suit (PlayerDamage) --------------------------------------------------------------------

        static Collider? sSuit;
        internal static bool IsEnemy(Collider c) => sByCollider.ContainsKey(c);
        static bool sSuitTarget, sWasSuitTarget;                    // this frame: you in your suit are the target (rounds can hit you)
        static float sNextSuitLook;
        static Unity.Entities.Entity sPlayerEntity;
        static AssetTypeID<DamageTypeAsset> sDamageType;
        static bool sDamageTypeLooked;

        // Your body's collider (the game's Player), looked for every few seconds until found.
        static Collider? Suit()
        {
            if (sSuit != null) return sSuit;
            if (Time.unscaledTime < sNextSuitLook) return null;
            sNextSuitLook = Time.unscaledTime + 3f;
            var player = Object.FindObjectOfType<Player>();
            sSuit = player != null ? player.PlayerCollider : null;
            return sSuit;
        }

        // A round in you: PlayerDamagePerRound % of your full health, through the game's own health changes (its
        // damage type for bullets/impacts if it has one), so your suit, your health and dying are the game's.
        static void HitPlayer(Round r)
        {
            try
            {
                var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
                var player = PlayerProfileService.Instance?.Profile?.PlayerEntity ?? Unity.Entities.Entity.Null;
                if (world == null || !world.IsCreated || player == Unity.Entities.Entity.Null) return;
                var em = world.EntityManager;
                if (!em.Exists(player) || !em.HasComponent<HealthComponent>(player)) return;
                FindDamageType();
                var health = em.GetComponentData<HealthComponent>(player);
                float amount = Mathf.Max(0f, Plugin.EnemyPlayerDamage.Value) / 100f * health.Max;
                if (amount <= 0f) return;
                var changes = em.HasComponent<ModifyHealth>(player) ? em.GetBuffer<ModifyHealth>(player) : em.AddBuffer<ModifyHealth>(player);
                changes.Add(new ModifyHealth
                {
                    DamageType = sDamageType,
                    Instigator = Unity.Entities.Entity.Null,
                    Amount = -amount,
                    ModType = VitalityData.ModType.Relative,
                    DamageDirection = default
                });
                Flash();
                WeaponSounds.PlayerHit();
                if (player != sPlayerEntity || Time.unscaledTime >= sNextHitLog)
                {
                    sPlayerEntity = player;
                    sNextHitLog = Time.unscaledTime + 2f;
                    Plugin.Log.LogInfo($"[Enemies] '{r.Owner.Name}' hit you: -{amount:0.#} health ({health.Current:0.#} of {health.Max:0.#} before).");
                }
            }
            catch (System.Exception ex) { Plugin.Log.LogWarning("[Enemies] player damage failed: " + ex.Message); }
        }

        static float sNextHitLog;

        static void FindDamageType()
        {
            if (sDamageTypeLooked) return;
            sDamageTypeLooked = true;
            sDamageType = AssetTypeID<DamageTypeAsset>.None;
            var names = new List<string>();
            DamageTypeAsset? pick = null;
            foreach (var asset in Resources.FindObjectsOfTypeAll<DamageTypeAsset>())
            {
                if (asset == null) continue;
                names.Add(asset.name);
                var n = asset.name.ToLowerInvariant();
                if (pick == null && (n.Contains("kinetic") || n.Contains("impact") || n.Contains("physical") || n.Contains("collision") || n.Contains("blunt"))) pick = asset;
            }
            if (pick != null) sDamageType = pick.ID;
            Plugin.Log.LogInfo($"[Enemies] rounds in you deal {(pick != null ? $"the game's '{pick.name}' damage" : "untyped damage")} (damage types: {string.Join(", ", names)}).");
        }

        // ---- hit effects: sparks where a round strikes, a red flash on your screen when it is you ---------------

        sealed class Spark
        {
            internal LineRenderer Line = null!;
            internal Vector3 Position, Velocity;
            internal float Age, Life;
        }

        static readonly List<Spark> sSparks = new List<Spark>();
        static readonly Stack<LineRenderer> sFreeSparks = new Stack<LineRenderer>();
        static Material? sSparkMaterial;

        // A spray of short bright streaks off the surface (around its normal, back toward where the round came from).
        static void Sparks(Vector3 at, Vector3 normal, Vector3 incoming, int count, float speed)
        {
            if (sSparks.Count > 200) return;
            var bounce = Vector3.Reflect(incoming.normalized, normal.sqrMagnitude > 0.5f ? normal.normalized : -incoming.normalized);
            for (int i = 0; i < count; i++)
            {
                var dir = (bounce + Random.insideUnitSphere * 0.9f).normalized;
                if (Vector3.Dot(dir, normal) < 0f) dir = Vector3.Reflect(dir, normal);
                sSparks.Add(new Spark { Line = TakeSpark(), Position = at, Velocity = dir * speed * Random.Range(0.4f, 1f), Life = Random.Range(0.15f, 0.4f) });
            }
        }

        static void FlySparks(float dt)
        {
            for (int i = sSparks.Count - 1; i >= 0; i--)
            {
                var s = sSparks[i];
                s.Age += dt;
                if (s.Age >= s.Life || s.Line == null) { if (s.Line != null) { s.Line.enabled = false; sFreeSparks.Push(s.Line); } sSparks.RemoveAt(i); continue; }
                s.Position += s.Velocity * dt;
                float fade = 1f - s.Age / s.Life;
                s.Line.SetPosition(0, s.Position - s.Velocity * 0.03f);
                s.Line.SetPosition(1, s.Position);
                s.Line.startWidth = s.Line.endWidth = 0.08f * fade + 0.02f;
                s.Line.enabled = true;
            }
        }

        static LineRenderer TakeSpark()
        {
            if (sFreeSparks.Count > 0) { var l = sFreeSparks.Pop(); if (l != null) return l; }
            if (sTracerRoot == null) sTracerRoot = new GameObject("TheExpanse_EnemyTracers").transform;
            if (sSparkMaterial == null) sSparkMaterial = DrivePlume.AdditiveMaterial(Streak(new Color(8f, 4.5f, 1.2f)));
            var go = new GameObject("Spark");
            go.transform.SetParent(sTracerRoot, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.alignment = LineAlignment.View;
            line.textureMode = LineTextureMode.Stretch;
            line.sharedMaterial = sSparkMaterial;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            return line;
        }

        // The red flash: a vignette over the whole screen (its own overlay canvas, shown in the suit or the seat),
        // at full strength on a hit and fading out over FlashSeconds.
        const float FlashSeconds = 0.45f;
        static UnityEngine.UI.RawImage? sFlash;
        static float sFlashAt = -10f;

        static void Flash()
        {
            if (sFlash == null)
            {
                var go = new GameObject("TheExpanse_HitFlash");
                Object.DontDestroyOnLoad(go);
                var canvas = go.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 30000;
                var image = new GameObject("Vignette", typeof(RectTransform)).AddComponent<UnityEngine.UI.RawImage>();
                image.transform.SetParent(go.transform, false);
                var rect = image.rectTransform;
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                image.texture = Vignette();
                image.raycastTarget = false;
                image.color = new Color(1f, 0.1f, 0.05f, 0f);
                sFlash = image;
            }
            sFlashAt = Time.unscaledTime;
        }

        static void FadeFlash()
        {
            if (sFlash == null) return;
            float k = 1f - (Time.unscaledTime - sFlashAt) / FlashSeconds;
            var c = sFlash.color;
            c.a = Mathf.Clamp01(k) * 0.75f;
            sFlash.color = c;
            sFlash.enabled = c.a > 0.001f;
        }

        // clear in the middle, red toward the edges
        static Texture2D Vignette()
        {
            const int N = 64;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "TheExpanse_HitVignette" };
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v) / 1.4142f;
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, r));
                    px[y * N + x] = new Color(1f, 1f, 1f, a);
                }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }

        // ---- tracers ---------------------------------------------------------------------------------------------

        static LineRenderer TakeTracer()
        {
            if (sFreeTracers.Count > 0) return sFreeTracers.Pop();
            if (sTracerRoot == null) sTracerRoot = new GameObject("TheExpanse_EnemyTracers").transform;
            if (sTracerMaterial == null) sTracerMaterial = DrivePlume.AdditiveMaterial(Streak(new Color(6f, 0.5f, 0.3f)));
            var go = new GameObject("Tracer");
            go.transform.SetParent(sTracerRoot, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.alignment = LineAlignment.View;
            line.textureMode = LineTextureMode.Stretch;
            line.sharedMaterial = sTracerMaterial;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.startWidth = line.endWidth = TracerWidth;
            line.enabled = false;
            return line;
        }

        static void Free(LineRenderer line)
        {
            if (line == null) return;
            line.enabled = false;
            sFreeTracers.Push(line);
        }

        // a streak: bright head, fading tail, soft across
        static Texture2D Streak(Color color)
        {
            const int W = 8, H = 64;
            var tex = new Texture2D(W, H, TextureFormat.RGBAHalf, false) { wrapMode = TextureWrapMode.Clamp, name = "TheExpanse_EnemyTracer" };
            var px = new Color[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = (x + 0.5f) / W * 2f - 1f, v = (y + 0.5f) / H;
                    float a = Mathf.Exp(-u * u * 4f) * v * v;
                    px[y * W + x] = new Color(color.r * a, color.g * a, color.b * a, a);
                }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }
    }
}
