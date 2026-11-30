using System.Collections.Generic;
using BBI.Unity.Game;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.VFX;

namespace TheExpanse
{
    // Destructible stations, step 1: the nearby salvage bays (PRF_CampaingAct1_SupportStation, (1)-(3): low-detail 3D
    // bays 0.7-2.6 km out, each a bay frame, a green barge, six jacks and crates, with a sparks effect; no colliders).
    //   pieces:  every mesh under the station's PRF_SupportStation_01 is a piece. Each gets a box collider (from its
    //            mesh box) so the weapons' rays find it (out there nothing collides physically, but rays still hit),
    //            and health: StationHealth for a 50 m piece, more for bigger ones;
    //   damage:  PDC rounds StationPdcDamage each, a torpedo StationTorpedoDamage to every piece within
    //            StationTorpedoRadius of where it goes off (a big hit shows a small blast); the rail gun's slug breaks
    //            every piece on its line and goes on through;
    //   broken:  an explosion (the reactor core's effect, sized to the piece) and the piece breaks off and drifts away
    //            with the hit's push, turning slowly; when the bay frame goes, the station's sparks go out. Everything
    //            is back at the next level load.
    internal static class StationDamage
    {
        sealed class Piece
        {
            internal Transform T = null!;
            internal Transform Station = null!;
            internal Renderer Renderer = null!;
            internal float Health, Max, Size;
            internal bool Broken;
            internal bool Wreck;                        // broken off whole and drifting: the next break blows it apart
            internal Vector3 Velocity, Spin;
            internal bool Batched;
            internal bool Anchored;                     // a chunk of the bay frame left standing: it never drifts
            internal TargetKind Kind;
            internal Transform? Ship;                   // a village ship: its own node (detached when first hit)
            internal Transform? Carrier;                // the Polaris: its moving root (debris and loot take its speed)
        }

        // Station: a salvage station (as before). Mover: a small ship flying a path (stops dead when first hit).
        // Carrier: a big ship flying on (only the area hit breaks out; debris and loot leave at its speed).
        internal enum TargetKind { Station, Mover, Carrier }

        // the moving roots' speeds, measured each frame
        static readonly Dictionary<Transform, (Vector3 last, Vector3 velocity)> sCarriers = new Dictionary<Transform, (Vector3, Vector3)>();
        static readonly HashSet<Transform> sStopped = new HashSet<Transform>();

        static Vector3 CarrierVelocity(Piece p) =>
            p.Carrier != null && sCarriers.TryGetValue(p.Carrier, out var c) ? c.velocity : Vector3.zero;

        // A village ship hit for the first time: off its path, where it is, and its animation stopped.
        static void StopShip(Piece p)
        {
            var ship = p.Ship;
            if (ship == null || !sStopped.Add(ship)) return;
            ship.SetParent(null, true);
            foreach (var a in ship.GetComponentsInChildren<Animator>(true)) a.enabled = false;
            foreach (var a in ship.GetComponentsInChildren<Animation>(true)) a.enabled = false;
            Plugin.Log.LogInfo($"[Stations] '{ship.name}' hit: stopped where it is.");
        }

        const string ExplosionGuid = "c620190dd56b9b64badf8501cd8939ef";    // FX_Explosion_ReactorCore
        const float AnchorSize = 600f;                                     // m across: pieces this big don't move
        static readonly Dictionary<Collider, Piece> sPieces = new Dictionary<Collider, Piece>();
        static readonly List<Piece> sDrifting = new List<Piece>();
        static bool sSetUp, sWarnedMissing;
        static float sNextLook;
        static GameObject? sExplosionPrefab;
        static bool sExplosionLoading;
        static readonly List<(Vector3 at, float scale)> sPendingBooms = new List<(Vector3, float)>();

        internal static void Reset()
        {
            sPieces.Clear();
            sDrifting.Clear();
            sSetUp = sWarnedMissing = false;
            sNextLook = 0f;
            sDone.Clear();
            sFirstLook = -1f;
            sSurveyed = false;
            sCarriers.Clear();
            sMissing.Clear();
            sStopped.Clear();
        }

        // Every frame (LateUpdate): set the stations up once they are there; move the broken pieces.
        internal static void Frame()
        {
            if (!Plugin.Enabled.Value || !Plugin.StationDamageEnabled.Value) return;
            if (!sSetUp && Time.unscaledTime >= sNextLook) { sNextLook = Time.unscaledTime + 5f; SetUp(); }
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            // the moving targets' speeds (for what breaks off them)
            if (sCarriers.Count > 0)
                foreach (var root in new List<Transform>(sCarriers.Keys))
                {
                    if (root == null) { sCarriers.Remove(root!); continue; }
                    var c = sCarriers[root];
                    sCarriers[root] = (root.position, (root.position - c.last) / dt);
                }
            foreach (var p in sDrifting)
            {
                if (p.T == null) continue;
                p.T.position += p.Velocity * dt;
                p.T.rotation = Quaternion.Euler(p.Spin * dt) * p.T.rotation;
            }
        }

        // Each station once, as it turns up: looked for every 5 s until all four are set up (or for two minutes).
        static readonly HashSet<Transform> sDone = new HashSet<Transform>();
        static float sFirstLook = -1f;
        const int Expected = 4;

        static float Longest(Bounds b) => Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));

        static bool OnPath(Transform ship)
        {
            for (var t = ship; t != null; t = t.parent) if (t.name == "LoneSequenceShips") return true;
            return false;
        }

        static void Kinematic(Transform t)
        {
            var body = t.GetComponent<Rigidbody>();
            if (body == null) body = t.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
        }

        // A village ship's own node: the top "BGShip..." below the target (under its pather), or the piece's own top
        // node below the target.
        static Transform? ShipNode(Transform piece, Transform target)
        {
            Transform? ship = null, top = null;
            for (var t = piece; t != null && t != target; t = t.parent)
            {
                if (t.name.StartsWith("BGShip", System.StringComparison.OrdinalIgnoreCase)) ship = t;
                top = t;
            }
            return ship ?? top;
        }

        static string Owner(Piece p) => p.Station == null ? "?" : p.Station.parent != null ? p.Station.parent.name : p.Station.name;

        // The other targets ([Stations] ExtraTargets): scene paths, "Root" or "Root/Child/...", the root matched by its
        // exact name (so the Hab's copies, "..._HAB", are left alone).
        static List<(Transform target, string name)> ExtraTargets(List<Transform> roots)
        {
            var list = new List<(Transform, string)>();
            foreach (var entry in Plugin.StationExtraTargets.Value.Split(','))
            {
                string path = entry.Trim();
                if (path.Length == 0) continue;
                int slash = path.IndexOf('/');
                string rootName = slash < 0 ? path : path.Substring(0, slash);
                bool found = false;
                foreach (var root in roots)
                {
                    if (root.name != rootName && root.name != rootName + "(Clone)") continue;
                    var t = slash < 0 ? root : root.Find(path.Substring(slash + 1));
                    // not at that exact path: the last name anywhere under the root (the levels differ in between)
                    if (t == null && slash >= 0) t = Descendant(root, path.Substring(path.LastIndexOf('/') + 1));
                    if (t != null) { list.Add((t, path)); found = true; }
                }
                if (!found) sMissing.Add(path); else sMissing.Remove(path);
            }
            return list;
        }

        static readonly HashSet<string> sMissing = new HashSet<string>();

        static Transform? Descendant(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name || t.name == name + "(Clone)") return t;
            return null;
        }

        static bool sSurveyed;

        // Once: every scene root with meshes, its size and distance from the bay, to name new targets by.
        static void Survey(List<Transform> roots)
        {
            if (sSurveyed) return;
            sSurveyed = true;
            var lines = new List<(float d, string text)>();
            foreach (var root in roots)
            {
                if (root.name == "Work") continue;
                var renderers = root.GetComponentsInChildren<MeshRenderer>(false);
                if (renderers.Length == 0) continue;
                var b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                float d = b.center.magnitude;
                lines.Add((d, $"{root.name}: {renderers.Length} mesh(es), {b.size.x:0} x {b.size.y:0} x {b.size.z:0} m, {d:0} m out"));
                // its children with meshes, one level down
                foreach (Transform child in root)
                {
                    var cr = child.GetComponentsInChildren<MeshRenderer>(false);
                    if (cr.Length == 0 || cr.Length == renderers.Length) continue;
                    var cb = cr[0].bounds;
                    foreach (var r in cr) cb.Encapsulate(r.bounds);
                    lines.Add((d + 0.001f, $"    {root.name}/{child.name}: {cr.Length} mesh(es), {cb.size.x:0} x {cb.size.y:0} x {cb.size.z:0} m, {cb.center.magnitude:0} m out"));
                }
            }
            lines.Sort((a, c) => a.d.CompareTo(c.d));
            var text = new List<string>();
            foreach (var l in lines) text.Add(l.text);
            Plugin.Log.LogInfo("[Stations] scene survey (roots with visible meshes, nearest first):\n" + string.Join("\n", text));
        }

        // The game's Polaris visits (PolarisBehaviour, internal): every few shifts (a random count from its shift range,
        // kept in the profile), a random delay into the shift, on one of its animation clips picked at random.
        static void LogPolaris(Transform root)
        {
            try
            {
                var type = HarmonyLib.AccessTools.TypeByName("BBI.Unity.Game.PolarisBehaviour");
                if (type == null) { Plugin.Log.LogInfo("[Stations] Polaris: no PolarisBehaviour type."); return; }
                var behaviour = Object.FindObjectOfType(type) as Component;
                if (behaviour == null) { Plugin.Log.LogInfo("[Stations] Polaris: no PolarisBehaviour in the scene."); return; }
                object? Get(string field) => HarmonyLib.AccessTools.Field(type, field)?.GetValue(behaviour);
                var animator = Get("m_PolarisAnimController") as Animator;
                var clips = new List<string>();
                if (animator != null && animator.runtimeAnimatorController != null)
                    foreach (var clip in animator.runtimeAnimatorController.animationClips) clips.Add($"'{clip.name}' {clip.length:0} s");
                int shifts = -99;
                try { shifts = PlayerProfileService.Instance.Profile.ShiftsUntilPolaris; } catch { }
                Plugin.Log.LogInfo($"[Stations] Polaris: on '{behaviour.name}' (the target '{root.name}'{(behaviour.transform.IsChildOf(root) || root.IsChildOf(behaviour.transform) ? ", same tree" : "")}), " +
                                   $"visits every {Get("m_ShiftDelayRange")} shifts (random; {shifts} to go), {Get("m_AnimationDelayRange")} s into the shift (random), " +
                                   $"will visit this shift: {Get("mPolarisWillVisit")}, delay left {Get("mDelay"):0} s, allowed {Get("mOverrideEnablePolaris")}; " +
                                   $"animator on '{(animator != null ? animator.name : "-")}', clips {string.Join(", ", clips)}.");
            }
            catch (System.Exception ex) { Plugin.Log.LogWarning("[Stations] Polaris: " + ex.Message); }
        }

        static void SetUp()
        {
            if (sFirstLook < 0f) sFirstLook = Time.unscaledTime;
            int pieces = 0, batched = 0, shaped = 0;
            var names = new List<string>();
            var roots = new List<Transform>(SceneLookup.Roots());
            if (Plugin.SpaceDebugPrint.Value) Survey(roots);
            var targets = new List<(Transform target, Transform station, string name)>();
            foreach (var root in roots)
            {
                if (!root.name.StartsWith("PRF_CampaingAct1_SupportStation") || root.name.Contains("Hab")) continue;
                var station = root.Find("PRF_SupportStation_01");
                if (station != null) targets.Add((root, station, root.name));
            }
            var extras = ExtraTargets(roots);
            foreach (var (t, name) in extras) targets.Add((t, t, name));
            int expected = Expected + Plugin.StationExtraTargets.Value.Split(',').Length;
            var boxes = new Dictionary<Transform, Bounds>();
            var skins = new Dictionary<Transform, List<Collider>>();
            foreach (var (root, station, name) in targets)
            {
                if (sDone.Contains(station)) continue;
                sDone.Add(station);
                names.Add(name);
                var kind = root == station ? (name.Contains("Polaris") ? TargetKind.Carrier : TargetKind.Mover) : TargetKind.Station;
                // a moving target's colliders ride one kinematic body (moved as one, not re-inserted as static ones):
                // the Polaris as a whole, each village ship on its own
                // the Polaris: the ship itself is the animated node under the event's root (PRF_Polaris, moved by its
                // Animator); the root stays put, with other things under it (cargo crates by the bay). The ship is what
                // flies, carries its pieces and turrets, and has the turrets' box
                Transform? mover = null;
                if (kind == TargetKind.Carrier)
                {
                    var animator = root.GetComponentInChildren<Animator>(true);
                    mover = animator != null ? animator.transform : root;
                    Kinematic(mover);
                    sCarriers[mover] = (mover.position, Vector3.zero);
                    LogPolaris(root);
                }
                // the whole station: the bay with its barge, jacks and crates, and the stripped ship beside it
                // (Narrative_MackerelShelledOut_PREFAB); or the whole of an extra target
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var filter = renderer.GetComponent<MeshFilter>();
                    if (filter == null || filter.sharedMesh == null) continue;
                    var go = renderer.gameObject;
                    Collider collider;
                    // its real shape when the mesh can be read (shots inside an open bay pass through); else its box
                    if (!renderer.isPartOfStaticBatch && filter.sharedMesh.isReadable)
                    {
                        var mc = go.GetComponent<MeshCollider>();
                        if (mc == null) mc = go.AddComponent<MeshCollider>();
                        mc.sharedMesh = filter.sharedMesh;
                        collider = mc;
                        shaped++;
                    }
                    else
                    {
                        var box = go.GetComponent<BoxCollider>();
                        if (box == null) box = go.AddComponent<BoxCollider>();
                        var local = renderer.isPartOfStaticBatch ? LocalBox(renderer) : filter.sharedMesh.bounds;
                        box.center = local.center;
                        box.size = local.size;
                        collider = box;
                    }
                    float size = renderer.bounds.size.magnitude;
                    float health = Mathf.Max(1f, Plugin.StationHealth.Value) * Mathf.Clamp(size / 50f, 0.3f, 6f);
                    var piece = new Piece { T = go.transform, Station = station, Renderer = renderer, Health = health, Max = health, Size = size, Batched = renderer.isPartOfStaticBatch, Kind = kind };
                    bool onShip = kind == TargetKind.Carrier && mover != null && go.transform.IsChildOf(mover);
                    if (onShip) { piece.Carrier = mover; piece.Anchored = true; }      // only the area hit breaks out
                    if (kind == TargetKind.Mover)
                    {
                        piece.Ship = ShipNode(go.transform, root);
                        if (piece.Ship != null) Kinematic(piece.Ship);
                    }
                    sPieces[collider] = piece;
                    pieces++;
                    if (renderer.isPartOfStaticBatch) batched++;
                    // its drawn box, for the enemy turrets around it (the whole target, or each village ship)
                    if (renderer.gameObject.activeInHierarchy && (kind != TargetKind.Carrier || onShip))
                    {
                        var owner = kind == TargetKind.Mover && piece.Ship != null ? piece.Ship : onShip ? mover! : station;
                        if (boxes.TryGetValue(owner, out var b)) { b.Encapsulate(renderer.bounds); boxes[owner] = b; }
                        else boxes[owner] = renderer.bounds;
                        if (!skins.TryGetValue(owner, out var skin)) skins[owner] = skin = new List<Collider>();
                        skin.Add(collider);
                    }
                }
                // the enemy turrets floating around it
                int turrets = kind == TargetKind.Station ? Plugin.EnemyStationTurrets.Value
                            : kind == TargetKind.Carrier ? Plugin.EnemyPolarisTurrets.Value : Plugin.EnemyShipTurrets.Value;
                // village ships: the big background ones only, not the small ones flying paths (under LoneSequenceShips)
                foreach (var pair in boxes)
                {
                    string skip = kind != TargetKind.Mover ? ""
                                : OnPath(pair.Key) ? "flies a path"
                                : Longest(pair.Value) < Plugin.EnemyMinShipSize.Value ? $"under {Plugin.EnemyMinShipSize.Value:0} m" : "";
                    if (skip.Length == 0) { EnemyTurrets.SpawnAround(pair.Key, pair.Value, turrets, name, kind == TargetKind.Station, skins.TryGetValue(pair.Key, out var hull) ? hull : null, carrier: kind == TargetKind.Carrier); continue; }
                    var s = pair.Value.size;
                    Plugin.Log.LogInfo($"[Enemies] no turrets for '{pair.Key.name}': its box {s.x:0} x {s.y:0} x {s.z:0} m, {skip}.");
                }
                boxes.Clear();
                skins.Clear();
            }
            if (names.Count > 0)
                Plugin.Log.LogInfo($"[Stations] {string.Join(", ", names)} made destructible ({sDone.Count} of {expected} now): {pieces} piece(s), " +
                                   $"{shaped} with their real shape, {pieces - shaped} with a box" +
                                   (batched > 0 ? $", {batched} statically batched (those can only vanish, not drift)" : "") + ".");
            // all found: done looking. Else looked for on (every 5 s, a cheap pass over the scene roots): a long load
            // (4 minutes with a big ship) brings the bay's station and the village in late; what is still missing
            // after 2 minutes is named once
            if (sDone.Count >= expected) sSetUp = true;
            else if (!sWarnedMissing && Time.unscaledTime - sFirstLook > 120f)
            {
                sWarnedMissing = true;
                Plugin.Log.LogWarning($"[Stations] {sDone.Count} of {expected} targets after 2 minutes; still looking.");
                if (sMissing.Count > 0)
                {
                    // what is there instead: the scene roots, to name the target by
                    var rootNames = new List<string>();
                    foreach (var r in roots) rootNames.Add(r.name);
                    Plugin.Log.LogWarning($"[Stations] extra target(s) not found: {string.Join(", ", sMissing)}. Scene roots: {string.Join(", ", rootNames)}.");
                }
            }
        }

        static Bounds LocalBox(Renderer renderer)
        {
            var t = renderer.transform;
            var w = renderer.bounds;
            var b = new Bounds(t.InverseTransformPoint(w.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                b.Encapsulate(t.InverseTransformPoint(w.center + Vector3.Scale(w.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            return b;
        }

        // ---- hits from the weapons --------------------------------------------------------------------------------

        // A hit on a collider; true when it is a station piece (the caller then knows it hit a station).
        internal static bool Hit(Collider? c, float damage, Vector3 point, Vector3 dir)
        {
            if (EnemyTurrets.Hit(c, point, dir)) return true;          // an enemy turret: one hit destroys it
            if (c == null || !sPieces.TryGetValue(c, out var piece)) return false;
            Damage(piece, damage, point, dir);
            return true;
        }

        // The rail gun's slug: every station piece on its line breaks at once; true when it was a station piece.
        internal static bool Pierce(Collider? c, Vector3 point, Vector3 dir)
        {
            if (EnemyTurrets.Hit(c, point, dir)) return true;
            if (c == null || !sPieces.TryGetValue(c, out var piece)) return false;
            StopShip(piece);
            if (!piece.Broken && piece.T != null) Break(piece, point, dir);
            return true;
        }

        // A blast: every piece whose drawn box is within the radius takes the damage.
        internal static void Blast(Vector3 at, float radius, float damage)
        {
            EnemyTurrets.Blast(at, radius);
            var hit = new List<Piece>();
            foreach (var p in sPieces.Values)
                if (!p.Broken && p.Renderer != null && (p.Renderer.bounds.ClosestPoint(at) - at).sqrMagnitude <= radius * radius) hit.Add(p);
            foreach (var p in hit) Damage(p, damage, at, (p.T.position - at).normalized);
        }

        static void Damage(Piece p, float damage, Vector3 point, Vector3 dir)
        {
            if (p.Broken || p.T == null || damage <= 0f) return;
            StopShip(p);
            p.Health -= damage;
            // a hit that takes a tenth or more of what it can take shows: a small blast where it struck
            if (damage >= p.Max * 0.1f && p.Health > 0f) Boom(point, Mathf.Clamp(p.Size / 150f, 0.3f, 2f));
            if (p.Health > 0f) return;
            Break(p, point, dir);
        }

        static void Break(Piece p, Vector3 point, Vector3 dir)
        {
            p.Broken = true;
            Boom(point, Mathf.Clamp(p.Size / 25f, 0.5f, 8f));
            if (p.Wreck)
            {
                // a piece already broken off whole (its mesh can't be cut), shot to pieces now: it blows apart
                Boom(p.Renderer != null ? p.Renderer.bounds.center : p.T.position, Mathf.Clamp(p.Size / 15f, 1f, 10f));
                try { StationLoot.OnBroken(p.T.name, point - dir.normalized * 2f, -dir.normalized, p.Kind != TargetKind.Station, p.Velocity); }
                catch (System.Exception ex) { Plugin.Log.LogWarning("[Stations] loot: " + ex.Message); }
                p.T.gameObject.SetActive(false);
                sDrifting.Remove(p);
                Plugin.Log.LogInfo($"[Stations] wreck '{p.T.name}' of '{Owner(p)}' blown apart.");
                return;
            }
            try
            {
                // spilled on the hit side, drifting out of the wreck
                var lootMiddle = p.Renderer != null ? p.Renderer.bounds.center : p.T.position;
                var outOf = (point - lootMiddle).sqrMagnitude > 0.01f ? (point - lootMiddle).normalized : -dir.normalized;
                // the extra targets (village ships, the Polaris) spill from any piece; the Polaris's loot leaves at its speed
                StationLoot.OnBroken(p.T.name, point - dir.normalized * 2f, outOf, p.Kind != TargetKind.Station, CarrierVelocity(p));
            }
            catch (System.Exception ex) { Plugin.Log.LogWarning("[Stations] loot: " + ex.Message); }
            // the bay frame going puts the station's sparks out
            if (p.T.name == "SM_Bay_GenericBackground_V01")
            {
                var sparks = p.Station.Find("FX_SupportStation");
                if (sparks != null) sparks.gameObject.SetActive(false);
            }
            if (p.Batched)
            {
                // drawn as part of a combined mesh: it can't be moved, only hidden
                var r = p.T.GetComponent<Renderer>();
                if (r != null) r.forceRenderingOff = true;
                foreach (var c in p.T.GetComponents<Collider>()) c.enabled = false;
                Plugin.Log.LogInfo($"[Stations] '{p.T.name}' of '{Owner(p)}' destroyed (batched: hidden).");
                return;
            }
            // the bay's frame itself (the biggest piece by far) is too massive to be shoved: if it can't be cut, it stays
            bool massive = p.Size >= AnchorSize || p.Anchored;
            // shattered with the game's own cutter (the one that splits salvage-ship panels, cut faces filled): the
            // chunks fly apart from the hit
            if (Shatter(p, point, dir)) return;
            if (massive)
            {
                Plugin.Log.LogInfo($"[Stations] '{p.T.name}' of '{Owner(p)}' destroyed ({p.Max:0} health, {p.Size:0} m): too massive to move, it stays.");
                return;
            }
            // else it breaks off whole and drifts: pushed away from the hit, turning slowly; the bigger, the slower
            p.T.SetParent(null, true);
            float speed = Mathf.Max(0f, Plugin.StationDriftSpeed.Value) * Mathf.Clamp(100f / Mathf.Max(1f, p.Size), 0.15f, 1.5f);
            var away = (p.T.position - point).normalized;
            if (away.sqrMagnitude < 0.01f) away = dir;
            p.Velocity = (away * 0.6f + dir.normalized * 0.4f).normalized * speed * Random.Range(0.7f, 1.3f);
            p.Spin = Random.onUnitSphere * Random.Range(8f, 25f) * Mathf.Clamp(50f / Mathf.Max(1f, p.Size), 0.3f, 2f);
            sDrifting.Add(p);
            // still a target as it drifts: half its health again, then it blows apart
            p.Wreck = true;
            p.Broken = false;
            p.Health = p.Max * 0.5f;
            Plugin.Log.LogInfo($"[Stations] '{p.T.name}' of '{Owner(p)}' destroyed ({p.Max:0} health, {p.Size:0} m): breaks off at {p.Velocity.magnitude:0.0} m/s (can be shot apart).");
        }

        // ---- shattering ------------------------------------------------------------------------------------------

        static UvMapperBase? sUv;
        static ColorMapperBase? sColor;
        static Material? sFill;
        const float StaySize = 150f;        // m across: a chunk of the bay frame this big stays where it is
        static bool sMappersLooked;

        // The game's own texture and color mapping for cut faces, from any shatter setup it has loaded.
        static bool Mappers()
        {
            if (!sMappersLooked)
            {
                sMappersLooked = true;
                // a setup whose cut faces get the game's own fill material, a metal one first (the hull panels')
                ShatterableComponentAsset? best = null;
                int bestScore = -1;
                var seen = new List<string>();
                foreach (var asset in Resources.FindObjectsOfTypeAll<ShatterableComponentAsset>())
                {
                    if (asset == null || asset.Data == null || asset.Data.UvMapper == null) continue;
                    var fill = asset.Data.UvMapper.FillMaterial;
                    string names = (asset.name + " " + (fill != null ? fill.name : "")).ToLowerInvariant();
                    int score = fill == null ? 0 : names.Contains("metal") || names.Contains("steel") || names.Contains("hull") ? 3 : names.Contains("panel") ? 2 : 1;
                    if (seen.Count < 12) seen.Add($"{asset.name} (fill '{(fill != null ? fill.name : "none")}')");
                    if (score > bestScore) { bestScore = score; best = asset; }
                }
                if (best != null)
                {
                    sUv = best.Data.UvMapper;
                    sColor = best.Data.ColorMapper;
                    sFill = sUv.FillMaterial;
                    Plugin.Log.LogInfo($"[Stations] cut faces as '{best.name}', fill material '{(sFill != null ? sFill.name : "none")}'; setups seen: {string.Join("; ", seen)}.");
                }
                if (sUv == null) Plugin.Log.LogWarning("[Stations] no shatter setup of the game's loaded: pieces break off whole.");
            }
            return sUv != null;
        }

        // Cuts the piece's mesh with ShatterCuts planes through the area around the hit (each cut splits every chunk
        // it crosses, so up to 2^cuts chunks) with the game's hull splitter (PooledFastHull, as CuttingService does for
        // salvage parts: the cut faces filled). The piece is switched off; each chunk is a new object drifting away from
        // the hit with its own spin. False when the mesh can't be read or cut.
        static bool Shatter(Piece p, Vector3 point, Vector3 dir)
        {
            var filter = p.T.GetComponent<MeshFilter>();
            var renderer = p.T.GetComponent<MeshRenderer>();
            var mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null || renderer == null || !mesh.isReadable || !Mappers()) return false;
            var hulls = new List<PooledFastHull>();
            // the bay's frame (and what is left of it): immovable. Only a box around the hit is broken out of it; the
            // rest stays, as the pieces outside that box
            bool anchored = p.Size >= AnchorSize || p.Anchored;
            int stayed = 0;
            var materials = renderer.sharedMaterials;
            var local = p.T.InverseTransformPoint(point);
            try
            {
                var first = PooledFastHull.Reserve();
                first.RefreshHullFromMesh(mesh, false);
                PooledFastHull? region = first;
                if (anchored)
                {
                    // six cuts, the faces of a box CarveSize across around the hit: each takes off what is outside that
                    // face (it stays, without the cut faces: those would cross the whole frame) and keeps carving the
                    // inside
                    var scale = p.T.lossyScale;
                    float carve = Mathf.Max(5f, Plugin.StationCarveSize.Value) * 0.5f;
                    var half = new Vector3(carve / Mathf.Max(1e-4f, Mathf.Abs(scale.x)), carve / Mathf.Max(1e-4f, Mathf.Abs(scale.y)), carve / Mathf.Max(1e-4f, Mathf.Abs(scale.z)));
                    for (int k = 0; k < 3 && region != null; k++)
                        for (int s = -1; s <= 1 && region != null; s += 2)
                        {
                            var normal = Vector3.zero; normal[k] = s;
                            var at = local + normal * half[k];
                            var a = PooledFastHull.Reserve();
                            var b = PooledFastHull.Reserve();
                            region.Split(at, normal, 0f, true, false, sUv!, sColor!, ref a, ref b);
                            region.Release();
                            region = null;
                            // which side is outside the box: the one whose middle lies past the face
                            PooledFastHull? outside = null, inside = null;
                            foreach (var h in new[] { a, b })
                            {
                                if (h.IsEmpty) { h.Release(); continue; }
                                var m = h.GetMesh();
                                bool past = m != null && Vector3.Dot(m.bounds.center - at, normal) > 0f;
                                if (past && outside == null)
                                {
                                    outside = h;
                                    if (m != null && Stay(p, m, materials)) stayed++;      // Stay keeps the mesh
                                    continue;
                                }
                                if (m != null) Object.Destroy(m);
                                if (inside == null) inside = h; else h.Release();
                            }
                            outside?.Release();
                            region = inside;
                        }
                    if (region == null)
                    {
                        // the box held nothing of the frame: what was cut off stays, nothing flies
                        p.T.gameObject.SetActive(false);
                        Plugin.Log.LogInfo($"[Stations] '{p.T.name}' hit: nothing of it inside the {carve * 2f:0} m box; {stayed} piece(s) left standing.");
                        return true;
                    }
                }
                hulls.Add(region!);
                // the part that breaks up (the whole piece, or the box carved out of the frame): cut at random angles
                var middle = anchored ? local : mesh.bounds.center;
                int cuts = Mathf.Clamp(Plugin.StationShatterCuts.Value - (anchored ? 1 : 0), 1, 4);
                for (int c = 0; c < cuts; c++)
                {
                    var at = Vector3.Lerp(local, middle, Random.Range(0.3f, 0.8f)) + Vector3.Scale(Random.insideUnitSphere * 0.15f, anchored ? Vector3.one * 5f : mesh.bounds.size);
                    var normal = Random.onUnitSphere;
                    int count = hulls.Count;
                    for (int i = 0; i < count; i++)
                    {
                        var h = hulls[0];
                        hulls.RemoveAt(0);
                        var a = PooledFastHull.Reserve();
                        var b = PooledFastHull.Reserve();
                        h.Split(at, normal, 0f, true, false, sUv!, sColor!, ref a, ref b);
                        h.Release();
                        if (a.IsEmpty) a.Release(); else hulls.Add(a);
                        if (b.IsEmpty) b.Release(); else hulls.Add(b);
                    }
                }
                if (hulls.Count < 2 && !anchored) { foreach (var h in hulls) h.Release(); return false; }
                float speed = Mathf.Max(0f, Plugin.StationDriftSpeed.Value) * Mathf.Clamp(100f / Mathf.Max(1f, anchored ? 20f : p.Size), 0.3f, 1.5f);
                int flying = 0;
                foreach (var h in hulls)
                {
                    var chunkMesh = h.GetMesh();
                    h.Release();
                    if (chunkMesh == null) continue;
                    Fly(p, chunkMesh, materials, point, dir, speed);
                    flying++;
                }
                p.T.gameObject.SetActive(false);
                Plugin.Log.LogInfo($"[Stations] '{p.T.name}' of '{Owner(p)}' destroyed ({p.Max:0} health, {p.Size:0} m): " +
                                   (anchored ? $"a {Plugin.StationCarveSize.Value:0} m piece broke out into {flying} chunk(s), {stayed} part(s) of it left standing (they can be shot again)."
                                             : $"shattered into {flying} chunk(s)."));
                return true;
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"[Stations] could not shatter '{p.T.name}': {ex.Message}; it breaks off whole.");
                return false;
            }
        }

        // What is left of the frame after a carve: stays where it is, with its own materials only (the cut faces of
        // the frame-wide cuts dropped), a collider and health, so it can be shot again.
        static bool Stay(Piece p, Mesh m, Material[] materials)
        {
            if (m.subMeshCount > materials.Length) m.subMeshCount = materials.Length;
            if (m.vertexCount == 0) { Object.Destroy(m); return false; }
            var go = new GameObject(p.T.name.Replace("_Chunk", "").Replace("_Left", "") + "_Left");
            go.transform.SetPositionAndRotation(p.T.position, p.T.rotation);
            go.transform.localScale = p.T.lossyScale;
            // it stays with what carried the piece (the Polaris flies on with it)
            if (p.T.parent != null) go.transform.SetParent(p.T.parent, true);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = materials;
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = m;
            float size = Vector3.Scale(m.bounds.size, go.transform.lossyScale).magnitude;
            float health = Mathf.Max(1f, Plugin.StationHealth.Value) * Mathf.Clamp(size / 50f, 0.3f, 6f);
            sPieces[mc] = new Piece { T = go.transform, Station = p.Station, Renderer = r, Health = health, Max = health, Size = size, Anchored = true,
                                      Kind = p.Kind, Ship = p.Ship, Carrier = p.Carrier };
            return true;
        }

        // A broken-off chunk: drifts away from the hit and tumbles about its own middle (its mesh hangs under a pivot
        // at its middle: turning the piece's own pivot made chunks swing round the old piece's origin).
        static void Fly(Piece p, Mesh chunkMesh, Material[] materials, Vector3 point, Vector3 dir, float speed)
        {
            var center = p.T.TransformPoint(chunkMesh.bounds.center);
            var pivot = new GameObject(p.T.name.Replace("_Left", "") + "_Chunk").transform;
            pivot.position = center;
            var go = new GameObject("Mesh");
            go.transform.SetParent(pivot, false);
            go.transform.SetPositionAndRotation(p.T.position, p.T.rotation);
            go.transform.localScale = p.T.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = chunkMesh;
            var r = go.AddComponent<MeshRenderer>();
            // the piece's own materials; the cut faces (the extra submesh at the end) the game's fill material
            var mats = new Material[Mathf.Max(1, chunkMesh.subMeshCount)];
            for (int i = 0; i < mats.Length; i++)
                mats[i] = i >= materials.Length && sFill != null ? sFill : materials.Length > 0 ? materials[Mathf.Min(i, materials.Length - 1)] : null!;
            r.sharedMaterials = mats;
            var away = (center - point).normalized;
            if (away.sqrMagnitude < 0.01f) away = Random.onUnitSphere;
            sDrifting.Add(new Piece
            {
                T = pivot, Station = p.Station, Renderer = r, Broken = true, Size = Vector3.Scale(chunkMesh.bounds.size, p.T.lossyScale).magnitude,
                Velocity = (away * 0.7f + dir.normalized * 0.3f).normalized * speed * Random.Range(0.6f, 1.4f) + CarrierVelocity(p),
                Spin = Random.onUnitSphere * Random.Range(10f, 40f),
            });
        }

        // ---- the explosion -----------------------------------------------------------------------------------------

        internal static void Boom(Vector3 at, float scale)
        {
            if (sExplosionPrefab != null) { Spawn(at, scale); return; }
            sPendingBooms.Add((at, scale));
            if (sExplosionLoading) return;
            sExplosionLoading = true;
            Addressables.LoadAssetAsync<GameObject>(ExplosionGuid).Completed += handle =>
            {
                sExplosionLoading = false;
                if (handle.Status != AsyncOperationStatus.Succeeded || handle.Result == null) { sPendingBooms.Clear(); return; }
                sExplosionPrefab = handle.Result;
                foreach (var (a, s) in sPendingBooms) Spawn(a, s);
                sPendingBooms.Clear();
            };
        }

        static void Spawn(Vector3 at, float scale)
        {
            var boom = Object.Instantiate(sExplosionPrefab!, at, Quaternion.identity);
            boom.name = "TheExpanse_StationBlast";
            boom.transform.localScale = Vector3.one * scale;
            boom.SetActive(true);
            foreach (var effect in boom.GetComponentsInChildren<VisualEffect>(true))
            { effect.enabled = true; effect.Reinit(); effect.Play(); effect.SendEvent("Start"); effect.SendEvent("OnPlay"); }
            foreach (var system in boom.GetComponentsInChildren<ParticleSystem>(true)) system.Play(true);
            Object.Destroy(boom, 12f);
        }
    }
}
