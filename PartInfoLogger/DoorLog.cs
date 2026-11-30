using System;
using System.Collections.Generic;
using BBI.Unity.Game;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace PartInfoLogger
{
    // [DoorLog]: every door state change (with the two rooms it links) and every regulator press, to the BepInEx log.
    // Config [DoorLog] Enabled, default off. Polling only, no Harmony patches.
    // Mirrors the game's UpdateDoorSystem rule: if either room is an airlock, the door is driven automatically
    // (closed while the sides differ in pressure, one is decompressing, or a regulator is changing a room; open otherwise).
    // Positions are world space and, when the modded ship root (Tachi*(Clone)) is found, ship space (matches the Unity prefab).
    internal static class DoorLog
    {
        static readonly Dictionary<Entity, string> s_last = new Dictionary<Entity, string>();
        static readonly Dictionary<Entity, int> s_req = new Dictionary<Entity, int>();
        static float s_next, s_nextShipSearch;
        static Transform? s_ship;
        static World? s_world;

        internal static void Tick()
        {
            if (Plugin.DoorLogEnabled == null || !Plugin.DoorLogEnabled.Value) return;
            if (Time.unscaledTime < s_next) return;
            s_next = Time.unscaledTime + 0.25f;
            try { Poll(); } catch (Exception e) { Plugin.Log.LogWarning("[DoorLog] poll failed: " + e.Message); s_next = Time.unscaledTime + 5f; }
        }

        static void FindShip()
        {
            if (s_ship != null || Time.unscaledTime < s_nextShipSearch) return;
            s_nextShipSearch = Time.unscaledTime + 5f;
            foreach (var go in UnityEngine.Object.FindObjectsOfType<GameObject>())
                if (go.name.StartsWith("Tachi") && go.name.EndsWith("(Clone)"))
                {
                    var t = go.transform; while (t.parent != null && t.parent.name.StartsWith("Tachi")) t = t.parent;
                    s_ship = t; Plugin.Log.LogInfo($"[DoorLog] ship root: {t.name} at {t.position} rot {t.eulerAngles} (parent {(t.parent != null ? t.parent.name : "none")})"); return;
                }
        }

        static void Poll()
        {
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            if (world != s_world) { s_world = world; s_last.Clear(); s_req.Clear(); s_ship = null; }
            var em = world.EntityManager;
            FindShip();
            var seen = new HashSet<Entity>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Door>()))
            using (var ents = q.ToEntityArray(Allocator.TempJob))
                foreach (var e in ents)
                {
                    seen.Add(e);
                    var d = em.GetComponentData<Door>(e);
                    Entity ra = Entity.Null, rb = Entity.Null; bool hasOpening = em.HasComponent<OpeningComponent>(d.OpeningEntity);
                    if (hasOpening) { var o = em.GetComponentData<OpeningComponent>(d.OpeningEntity); ra = o.RoomA.Entity; rb = o.RoomB.Entity; }
                    string a = Room(em, ra, out bool airA), b = Room(em, rb, out bool airB);
                    bool locked = em.HasComponent<DoorLocked>(e);
                    string key = $"{d.CurrentState}/{d.DesiredState}/{d.ChangeState} imb={(bool)d.PressureImbalance} decomp={(bool)d.ActiveDecompression} req={(bool)d.RoomAirPressureChangeRequest} sealed={(bool)d.Sealed} locked={locked} A[{Key(em, ra)}] B[{Key(em, rb)}]";
                    if (s_last.TryGetValue(e, out var prev) && prev == key) continue;
                    bool first = prev == null; s_last[e] = key;
                    string why = (airA || airB)
                        ? ((d.PressureImbalance || d.ActiveDecompression || d.RoomAirPressureChangeRequest)
                            ? "AIRLOCK RULE holds it CLOSED (" + Reasons(d) + ")" : "airlock rule: opens (pressures match)")
                        : "normal door";
                    Plugin.Log.LogInfo($"[DoorLog] {(first ? "door" : "CHANGE")} {e.Index}:{e.Version} at {Pos(em, e)} | now {d.CurrentState} want {d.DesiredState} ({d.ChangeState}) | {why}{(locked ? " | LOCKED" : "")}{(hasOpening ? "" : " | no opening")}\n" +
                        $"           roomA {a}\n           roomB {b}");
                }
            // Regulator presses: a room's AirPressureChangeRequest goes non-zero (+1 fill, -1 empty), logged with where the
            // player is, so a regulator acting on the wrong room shows up (player in room X, request on room Y).
            using (var rq = em.CreateEntityQuery(ComponentType.ReadOnly<RoomComponent>()))
            using (var rooms = rq.ToEntityArray(Allocator.TempJob))
                foreach (var r in rooms)
                {
                    var rc = em.GetComponentData<RoomComponent>(r); int req = rc.AirPressureChangeRequest;
                    s_req.TryGetValue(r, out int was); s_req[r] = req;
                    if (req == was || req == 0) continue;
                    var cam = Camera.main;
                    string player = cam != null ? Fmt(new float3(cam.transform.position.x, cam.transform.position.y, cam.transform.position.z)) : "(no camera)";
                    Plugin.Log.LogInfo($"[DoorLog] REGULATOR {(req > 0 ? "FILL" : "EMPTY")} request on {Room(em, r, out _)}\n           player at {player}");
                }
            if (s_last.Count > seen.Count)
            {
                var gone = new List<Entity>();
                foreach (var k in s_last.Keys) if (!seen.Contains(k)) gone.Add(k);
                foreach (var k in gone) { s_last.Remove(k); Plugin.Log.LogInfo($"[DoorLog] door {k.Index}:{k.Version} removed"); }
            }
        }

        static string Reasons(Door d)
        {
            var r = new List<string>();
            if (d.PressureImbalance) r.Add("pressure differs between the sides");
            if (d.ActiveDecompression) r.Add("a side is decompressing/breaching");
            if (d.RoomAirPressureChangeRequest) r.Add("a regulator is changing a side");
            return string.Join(", ", r);
        }

        static void Pressure(EntityManager em, RoomComponent rc, out float p, out RoomPressurization s)
        {
            p = rc.AirPressure; s = rc.AirPressureState;
            if (rc.RoomGroupEntity != Entity.Null && em.HasComponent<RoomGroup>(rc.RoomGroupEntity))
            { var g = em.GetComponentData<RoomGroup>(rc.RoomGroupEntity); p = g.AirPressure; s = g.AirPressureState; }
        }

        static string Key(EntityManager em, Entity r)
        {
            if (r == Entity.Null || !em.HasComponent<RoomComponent>(r)) return "none";
            var rc = em.GetComponentData<RoomComponent>(r); Pressure(em, rc, out _, out var s);
            return $"{r.Index} {s} air={(bool)rc.IsAirlock} br={(bool)rc.Breached} req={rc.AirPressureChangeRequest}";
        }

        static string Room(EntityManager em, Entity r, out bool airlock)
        {
            airlock = false;
            if (r == Entity.Null) return "none (outside)";
            if (!em.HasComponent<RoomComponent>(r)) return $"{r.Index} (not a room)";
            var rc = em.GetComponentData<RoomComponent>(r); airlock = rc.IsAirlock; Pressure(em, rc, out float p, out var s);
            return $"room {r.Index} at {Fmt(rc.RigidTransform.pos)} | {s} pressure {p:0.000} | airlock={airlock} breached={(bool)rc.Breached} sealed={(bool)rc.Sealed} regulatorRequest={rc.AirPressureChangeRequest} doors {rc.SealedDoorCount}/{rc.InitialDoorCount} sealed";
        }

        static string Pos(EntityManager em, Entity e)
        {
            if (!em.HasComponent<LocalToWorld>(e)) return "(no position)";
            return Fmt(em.GetComponentData<LocalToWorld>(e).Position);
        }

        static string Fmt(float3 w)
        {
            string s = $"world ({w.x:0.00}, {w.y:0.00}, {w.z:0.00})";
            if (s_ship != null) { var l = s_ship.InverseTransformPoint(new Vector3(w.x, w.y, w.z)); s += $" ship ({l.x:0.00}, {l.y:0.00}, {l.z:0.00})"; }
            return s;
        }
    }
}
