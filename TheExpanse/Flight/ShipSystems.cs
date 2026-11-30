using System.Collections.Generic;
using System.Linq;
using BBI.Unity.Game;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace TheExpanse
{
    // Flight Control, step 1 of "fly only with a working ship": a report only, nothing is blocked.
    //
    // On sitting down, the log lists what the game's own machine networks say about the ship (read only, no patches):
    //   power:     the power generators (PowerGeneratorComponent.IsInert: powered down, safe or unsafe) and the breakers
    //              (BreakerComponent.IsInert: pulled);
    //   reactors:  every ReactorComponent part: dying or being destroyed, melting down (ActiveReactorComponent), and for
    //              each element it takes (electricity, coolant, fuel) whether it is still connected
    //              (ReactorDisconnectDataComponent.Awaiting*: what the game's meltdown logic uses);
    //   fuel:      every part that takes fuel, with how many live fuel sources it has (MachineFuelReceiverToSources: the
    //              game's own fuel network, cut pipes included), thrusters and engines named first;
    //   drives:    this ship's drive mounts from ships.json, with their fuel;
    //   Expanse:   the Expanse reactor game's phase.
    // Parts on the flown ship's bodies are marked "ship"; the rest (stations, loose pieces) "off".
    internal static class ShipSystems
    {
        // ---- the check (step 2): the ship flies only while it keeps what it had when it spawned ----------------------
        //
        // A few seconds after the ship spawns, what it has is noted (the baseline):
        //   generators running (stock power; none on small ships), the main reactor (one that takes coolant or fuel,
        //   else one named Reactor: the Rocinante's PDC bodies and torpedo parts are reactors too, taking electricity
        //   only) with the elements it was connected to, and every thruster that takes fuel, with whether it was fed.
        // While flying, once a second:
        //   no power:        it had generators and none is still running on the ship; or the reactor's electricity,
        //                    connected at spawn, is cut;
        //   reactor:         no main reactor on the ship, it is dying, melting down, an element it had is cut, or the
        //                    Expanse core is out (melted down, shut down);
        //   thrusters:       each one gone from the ship, or cut from the fuel it had, takes its share of the drive (when
        //                    no drive is set up in ships.json) and of the RCS (when no RCS blocks are set up);
        //   drives / RCS:    the share of this ship's drive mounts / RCS blocks (ships.json) still on the ship.
        // No power: nothing works (the ship drifts). Reactor out: no main drive; the RCS still works on power.
        // Read only: the game's own networks decide.
        internal static float DriveFactor { get; private set; } = 1f;
        internal static float RcsFactor { get; private set; } = 1f;
        internal static string Problem { get; private set; } = "";      // for the HUD: empty when all is well
        internal static bool Powered { get; private set; } = true;       // the ship has power (placed PDC turrets need it)

        const float BaselineDelay = 5f, CheckSeconds = 1f;
        static bool sBaseline;
        static float sNextCheck;
        static readonly List<Entity> sGenerators = new List<Entity>();
        static Entity sReactor = Entity.Null;
        static bool sReactorElectric, sReactorCryo, sReactorFuel;
        static readonly List<(Entity part, bool fed)> sThrusters = new List<(Entity, bool)>();
        static string sLastState = "";

        internal static void Reset()
        {
            sBaseline = false;
            sNextCheck = 0f;
            sGenerators.Clear();
            sReactor = Entity.Null;
            sReactorElectric = sReactorCryo = sReactorFuel = false;
            sThrusters.Clear();
            DriveFactor = RcsFactor = 1f;
            Powered = true;
            Problem = sLastState = "";
        }

        // Every frame (FlightSeat.Tick): the baseline once the ship has settled, then the check while seated.
        internal static void Tick(bool seated)
        {
            // towing: the truck always works (the ship's own systems are not its)
            if (TowTruck.Present)
            {
                if (Problem != "" || DriveFactor < 1f || RcsFactor < 1f || !Powered) { DriveFactor = RcsFactor = 1f; Powered = true; Problem = ""; Note("the truck (towing)"); }
                return;
            }
            if (!Plugin.FlightRequireWorkingShip.Value)
            {
                if (Problem != "" || DriveFactor < 1f || RcsFactor < 1f) { DriveFactor = RcsFactor = 1f; Problem = ""; Note("not required (RequireWorkingShip off)"); }
                return;
            }
            float now = Time.unscaledTime;
            if (now < sNextCheck) return;
            sNextCheck = now + CheckSeconds;
            try
            {
                var world = World.DefaultGameObjectInjectionWorld;
                if (world == null || !world.IsCreated) return;
                var em = world.EntityManager;
                if (!sBaseline)
                {
                    if (FlightSeat.ShipSpawnedAt < 0f || now - FlightSeat.ShipSpawnedAt < BaselineDelay) return;
                    TakeBaseline(em);
                }
                if (seated) Check(em, new HashSet<Rigidbody>(FlightModel.ShipBodies().Where(b => b != null)));
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogError("[Systems] check failed (flight left free): " + ex);
                DriveFactor = RcsFactor = 1f; Problem = "";
                sNextCheck = now + 10f;
            }
        }

        static void TakeBaseline(EntityManager em)
        {
            sBaseline = true;
            foreach (var e in All<PowerGeneratorComponent>(em))
                if (!em.GetComponentData<PowerGeneratorComponent>(e).IsInert && !Dying(em, e)) sGenerators.Add(e);

            var reactors = All<ReactorComponent>(em).Where(e => !Dying(em, e)).ToList();
            Entity pick = Entity.Null;
            foreach (var e in reactors)
                if (em.HasComponent<ReactorDisconnectDataComponent>(e))
                {
                    var d = em.GetComponentData<ReactorDisconnectDataComponent>(e);
                    if (d.ReceivesCryo || d.ReceivesFuel) { pick = e; break; }
                }
            if (pick == Entity.Null) pick = reactors.FirstOrDefault(e => PartName(em, e).ToLowerInvariant().Contains("reactor"));
            if (pick == Entity.Null && reactors.Count == 1) pick = reactors[0];
            sReactor = pick;
            if (pick != Entity.Null && em.HasComponent<ReactorDisconnectDataComponent>(pick))
            {
                var d = em.GetComponentData<ReactorDisconnectDataComponent>(pick);
                sReactorElectric = d.ReceivesElectricity && !d.AwaitingElectricalConnection;
                sReactorCryo = d.ReceivesCryo && !d.AwaitingCryoConnection;
                sReactorFuel = d.ReceivesFuel && !d.AwaitingFuelConnection;
            }

            using (var query = em.CreateEntityQuery(new EntityQueryDesc
            {
                Any = new[] { ComponentType.ReadOnly<MachineGlobalFuelReceiverComponent>(), ComponentType.ReadOnly<MachineLocalFuelReceiverComponent>() }
            }))
            using (var entities = query.ToEntityArray(Allocator.TempJob))
                foreach (var e in entities)
                    if (!Dying(em, e) && Thrusterish(PartName(em, e))) sThrusters.Add((e, Count<MachineFuelReceiverToSources>(em, e) > 0));

            Plugin.Log.LogInfo($"[Systems] baseline: {sGenerators.Count} generator(s) running; reactor " +
                               (pick == Entity.Null ? "NONE" : $"'{PartName(em, pick)}' (connected: {(sReactorElectric ? "electricity " : "")}{(sReactorCryo ? "coolant " : "")}{(sReactorFuel ? "fuel" : "")})") +
                               $"; {sThrusters.Count} thruster(s), {sThrusters.Count(t => t.fed)} fed; {ShipSetup.Drives.Count} drive mount(s) set up.");
        }

        static void Check(EntityManager em, HashSet<Rigidbody> ship)
        {
            string power = "", reactor = "";
            string detail = "";

            // the reactor (its loss stops the main drive; the RCS runs on power alone)
            bool reactorThere = sReactor != Entity.Null && em.Exists(sReactor) && !Dying(em, sReactor) && OnShip(em, sReactor, ship);
            if (!reactorThere) { reactor = "REACTOR MISSING"; detail = "no working main reactor on the ship"; }
            else if (em.HasComponent<ActiveReactorComponent>(sReactor)) { reactor = "REACTOR MELTDOWN"; detail = "the reactor is melting down"; }
            else if (ReactorControl.ExpanseCoreDown) { reactor = "REACTOR OFFLINE"; detail = $"the Expanse core is out ({ReactorControl.PhaseName})"; }
            else if (em.HasComponent<ReactorDisconnectDataComponent>(sReactor))
            {
                var d = em.GetComponentData<ReactorDisconnectDataComponent>(sReactor);
                if (sReactorCryo && d.AwaitingCryoConnection) { reactor = "REACTOR OFFLINE"; detail = "the reactor's coolant is cut"; }
                else if (sReactorFuel && d.AwaitingFuelConnection) { reactor = "REACTOR OFFLINE"; detail = "the reactor's fuel is cut"; }
                // power on a ship without generators: the reactor's electricity (cut: nothing is powered)
                else if (sGenerators.Count == 0 && sReactorElectric && d.AwaitingElectricalConnection) { power = "NO POWER"; detail = "the reactor's electricity is cut"; }
            }
            // power
            if (power == "" && sGenerators.Count > 0)
            {
                // no "on the ship" test: a generator's controller is not on the ship's bodies (the Rocinante's all read
                // "off"); the game powers a generator down itself when it is cut or pulled loose (unsafe), so its flag
                // says it all (a power-down asked for counts at once, before the game's system applies it)
                int running = sGenerators.Count(e =>
                {
                    if (!em.Exists(e) || Dying(em, e) || !em.HasComponent<PowerGeneratorComponent>(e)) return false;
                    var g = em.GetComponentData<PowerGeneratorComponent>(e);
                    return !g.IsInert && g.InertReason == PowerGeneratorComponent.PowerDownType.None;
                });
                if (running == 0) { power = "NO POWER"; detail = $"none of the {sGenerators.Count} generator(s) is running"; }
            }

            // the ship's thrusters (fuel takers): each gone, or cut from fuel it had, takes its share
            int working = 0;
            foreach (var (part, fed) in sThrusters)
                if (em.Exists(part) && !Dying(em, part) && OnShip(em, part, ship) && (!fed || Count<MachineFuelReceiverToSources>(em, part) > 0)) working++;
            float thrusters = sThrusters.Count > 0 ? (float)working / sThrusters.Count : 1f;
            // the drive: its mounts (ships.json) still on the ship, else the thrusters
            int mounts = 0, mountsOn = 0;
            foreach (var (mount, _) in ShipSetup.Drives)
            {
                mounts++;
                var body = mount != null ? mount.GetComponentInParent<Rigidbody>() : null;
                if (body != null && ship.Contains(body)) mountsOn++;
            }
            float drives = mounts > 0 ? (float)mountsOn / mounts : thrusters;
            // the RCS: its blocks (ships.json) still on the ship, else the thrusters
            int blocks = 0, blocksOn = 0;
            foreach (var block in RcsBlocks.Blocks)
            {
                blocks++;
                var body = block != null ? block.GetComponentInParent<Rigidbody>() : null;
                if (body != null && ship.Contains(body)) blocksOn++;
            }
            float rcs = blocks > 0 ? (float)blocksOn / blocks : thrusters;

            string problem;
            Powered = power == "";
            if (power != "") { DriveFactor = RcsFactor = 0f; problem = power; }
            else
            {
                DriveFactor = reactor != "" ? 0f : drives;
                RcsFactor = rcs;
                if (reactor != "") problem = RcsFactor <= 0f ? reactor + " - NO RCS" : reactor;
                else if (DriveFactor <= 0f && RcsFactor <= 0f) problem = "NO THRUSTERS";
                else if (DriveFactor <= 0f) problem = "NO DRIVE";
                else if (RcsFactor <= 0f) problem = "NO RCS";
                else if (DriveFactor < 1f || RcsFactor < 1f) problem = $"DRIVE {DriveFactor:P0}  RCS {RcsFactor:P0}";
                else problem = "";
            }
            Problem = problem;
            Note(problem == "" ? "all working" : $"{problem}{(detail != "" ? ": " + detail : "")}; drive {DriveFactor:P0} ({mountsOn} of {mounts} mount(s), " +
                                                  $"{working} of {sThrusters.Count} thruster(s) working), RCS {RcsFactor:P0} ({blocksOn} of {blocks} block(s))");
        }

        // Logged when the state changes, not every second.
        static void Note(string state)
        {
            if (state == sLastState) return;
            sLastState = state;
            Plugin.Log.LogInfo("[Systems] flight: " + state + ".");
        }

        static bool Dying(EntityManager em, Entity e)
            => !em.Exists(e) || em.HasComponent<DeathComponentData>(e) || em.HasComponent<PendingDestruction>(e);

        internal static void Report(IEnumerable<Rigidbody> shipBodies)
        {
            try { DoReport(new HashSet<Rigidbody>(shipBodies.Where(b => b != null))); }
            catch (System.Exception ex) { Plugin.Log.LogError("[Systems] report failed: " + ex); }
        }

        static void DoReport(HashSet<Rigidbody> ship)
        {
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) { Plugin.Log.LogInfo("[Systems] no ECS world."); return; }
            var em = world.EntityManager;
            Plugin.Log.LogInfo($"[Systems] ---- ship systems report ({ship.Count} ship bod(ies)) ----");

            // power
            foreach (var e in All<PowerGeneratorComponent>(em))
            {
                var g = em.GetComponentData<PowerGeneratorComponent>(e);
                Plugin.Log.LogInfo($"[Systems] power generator {Describe(em, e, ship)}: {(g.IsInert ? "POWERED DOWN" : "running")}, reason {g.InertReason}{Gone(em, e)}.");
            }
            int breakers = 0, breakersIn = 0, breakersShip = 0;
            foreach (var e in All<BreakerComponent>(em))
            {
                breakers++;
                if (!em.GetComponentData<BreakerComponent>(e).IsInert) breakersIn++;
                if (OnShip(em, e, ship)) breakersShip++;
            }
            Plugin.Log.LogInfo($"[Systems] breakers: {breakersIn} of {breakers} still in ({breakersShip} on the ship).");

            // reactors
            foreach (var e in All<ReactorComponent>(em))
            {
                string state = em.HasComponent<ActiveReactorComponent>(e) ? "MELTING DOWN" : "no meltdown";
                string links = "no disconnect data";
                if (em.HasComponent<ReactorDisconnectDataComponent>(e))
                {
                    var d = em.GetComponentData<ReactorDisconnectDataComponent>(e);
                    var parts = new List<string>();
                    if (d.ReceivesElectricity) parts.Add("electricity " + (d.AwaitingElectricalConnection ? "CUT" : "connected"));
                    if (d.ReceivesCryo) parts.Add("coolant " + (d.AwaitingCryoConnection ? "CUT" : "connected"));
                    if (d.ReceivesFuel) parts.Add("fuel " + (d.AwaitingFuelConnection ? "CUT" : "connected"));
                    links = parts.Count > 0 ? string.Join(", ", parts) : "takes no elements";
                }
                Plugin.Log.LogInfo($"[Systems] reactor {Describe(em, e, ship)}: {state}; {links}; sources now: {Sources(em, e)}{Gone(em, e)}.");
            }
            Plugin.Log.LogInfo($"[Systems] Expanse reactor game: {ReactorControl.PhaseName}.");

            // fuel takers: thrusters / engines / nozzles first, then a count of the rest
            var named = new List<string>();
            int fuelTakers = 0, fuelFed = 0, shipTakers = 0, shipFed = 0;
            using (var query = em.CreateEntityQuery(new EntityQueryDesc
            {
                Any = new[] { ComponentType.ReadOnly<MachineGlobalFuelReceiverComponent>(), ComponentType.ReadOnly<MachineLocalFuelReceiverComponent>() }
            }))
            using (var entities = query.ToEntityArray(Allocator.TempJob))
            {
                foreach (var e in entities)
                {
                    fuelTakers++;
                    int n = Count<MachineFuelReceiverToSources>(em, e);
                    if (n > 0) fuelFed++;
                    bool onShip = OnShip(em, e, ship);
                    if (onShip) { shipTakers++; if (n > 0) shipFed++; }
                    string name = PartName(em, e);
                    if (Thrusterish(name) && named.Count < 60)
                        named.Add($"{Describe(em, e, ship)}: {n} fuel source(s){(n == 0 ? " (NO FUEL)" : "")}{Gone(em, e)}");
                }
            }
            Plugin.Log.LogInfo($"[Systems] fuel takers: {fuelFed} of {fuelTakers} fed; on the ship {shipFed} of {shipTakers}. Thrusters / engines / nozzles among them ({named.Count}):");
            foreach (var line in named) Plugin.Log.LogInfo("[Systems]   " + line);

            // thruster-like parts on the ship that do not take fuel (what else might count as a thruster)
            var dry = new List<string>();
            foreach (var body in ship)
                foreach (var part in body.GetComponentsInChildren<StructurePart>())
                {
                    if (part == null || !Thrusterish(part.name)) continue;
                    if (!EntityBlueprintComponent.TryGetEntityBlueprint(part.gameObject, out var ebc) || !em.Exists(ebc.Entity)) continue;
                    var e = ebc.Entity;
                    if (em.HasComponent<MachineGlobalFuelReceiverComponent>(e) || em.HasComponent<MachineLocalFuelReceiverComponent>(e)) continue;
                    if (dry.Count < 40) dry.Add($"'{part.name}' ({Elements(em, e)})");
                }
            Plugin.Log.LogInfo($"[Systems] thruster / engine / nozzle parts on the ship that take no fuel ({dry.Count}): {string.Join(", ", dry)}.");

            // this ship's drive mounts (ships.json)
            foreach (var (mount, _) in ShipSetup.Drives)
            {
                if (mount == null) continue;
                var part = mount.GetComponentInParent<StructurePart>();
                if (part == null || !EntityBlueprintComponent.TryGetEntityBlueprint(part.gameObject, out var ebc) || !em.Exists(ebc.Entity))
                { Plugin.Log.LogInfo($"[Systems] drive mount '{mount.name}': no part found."); continue; }
                Plugin.Log.LogInfo($"[Systems] drive mount '{mount.name}' on {Describe(em, ebc.Entity, ship)}: {Elements(em, ebc.Entity)}; sources now: {Sources(em, ebc.Entity)}.");
            }
            Plugin.Log.LogInfo("[Systems] ---- end of report ----");
        }

        static bool Thrusterish(string name)
        {
            var n = name.ToLowerInvariant();
            return n.Contains("thruster") || (n.Contains("engine") && !n.Contains("engineering")) || n.Contains("nozzle");
        }

        static List<Entity> All<T>(EntityManager em)
        {
            var list = new List<Entity>();
            using (var query = em.CreateEntityQuery(ComponentType.ReadOnly<T>()))
            using (var entities = query.ToEntityArray(Allocator.TempJob))
                foreach (var e in entities) list.Add(e);
            return list;
        }

        static int Count<T>(EntityManager em, Entity e) where T : struct, IBufferElementData
            => em.HasComponent<T>(e) ? em.GetBuffer<T>(e).Length : -1;

        // Live sources by element, for whatever the part takes: "fuel 2, electricity 0" (-1 entries left out)
        static string Sources(EntityManager em, Entity e)
        {
            var parts = new List<string>();
            int f = Count<MachineFuelReceiverToSources>(em, e), el = Count<MachineElectricityReceiverToSources>(em, e), c = Count<MachineCryoReceiverToSources>(em, e);
            if (f >= 0) parts.Add($"fuel {f}");
            if (el >= 0) parts.Add($"electricity {el}");
            if (c >= 0) parts.Add($"coolant {c}");
            return parts.Count > 0 ? string.Join(", ", parts) : "none tracked";
        }

        // What machine roles a part has: takes / gives / source of fuel, electricity, coolant
        static string Elements(EntityManager em, Entity e)
        {
            var r = new List<string>();
            if (em.HasComponent<MachinePartComponent>(e)) r.Add("machine part");
            if (em.HasComponent<MachineGlobalFuelReceiverComponent>(e) || em.HasComponent<MachineLocalFuelReceiverComponent>(e)) r.Add("takes fuel");
            if (em.HasComponent<MachineGlobalFuelProviderComponent>(e) || em.HasComponent<MachineLocalFuelProviderComponent>(e)) r.Add("carries fuel");
            if (em.HasComponent<MachineGlobalFuelSourceComponent>(e) || em.HasComponent<MachineLocalFuelSourceComponent>(e)) r.Add("fuel source");
            if (em.HasComponent<MachineGlobalElectricityReceiverComponent>(e) || em.HasComponent<MachineLocalElectricityReceiverComponent>(e)) r.Add("takes electricity");
            if (em.HasComponent<MachineGlobalCryoReceiverComponent>(e) || em.HasComponent<MachineLocalCryoReceiverComponent>(e)) r.Add("takes coolant");
            return r.Count > 0 ? string.Join(", ", r) : "no machine roles";
        }

        // The game object behind an entity: its structure part, or (generators, breakers: no part of their own) the
        // controller the game keeps on it.
        static GameObject? GameObjectOf(EntityManager em, Entity e)
        {
            if (em.HasComponent<StructurePart>(e) && em.GetComponentObject<StructurePart>(e) is StructurePart p && p != null) return p.gameObject;
            if (em.HasComponent<PowerGeneratorController>(e) && em.GetComponentObject<PowerGeneratorController>(e) is PowerGeneratorController g && g != null) return g.gameObject;
            if (em.HasComponent<BreakerController>(e) && em.GetComponentObject<BreakerController>(e) is BreakerController b && b != null) return b.gameObject;
            return null;
        }

        static string PartName(EntityManager em, Entity e)
        {
            var go = GameObjectOf(em, e);
            return go != null ? go.name : $"entity {e.Index}";
        }

        static bool OnShip(EntityManager em, Entity e, HashSet<Rigidbody> ship)
        {
            if (em.HasComponent<HierarchyMember>(e))
            {
                var body = em.GetComponentData<HierarchyMember>(e).ParentRigidbody;
                if (body != null) return ship.Contains(body);
            }
            var go = GameObjectOf(em, e);
            var parent = go != null ? go.GetComponentInParent<Rigidbody>() : null;
            return parent != null && ship.Contains(parent);
        }

        static string Describe(EntityManager em, Entity e, HashSet<Rigidbody> ship)
            => $"'{PartName(em, e)}' [{(OnShip(em, e, ship) ? "ship" : "off")}]";

        static string Gone(EntityManager em, Entity e)
            => em.HasComponent<DeathComponentData>(e) ? " (DEAD)" : em.HasComponent<PendingDestruction>(e) ? " (BEING DESTROYED)" : "";
    }
}
