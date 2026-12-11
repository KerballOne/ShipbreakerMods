using System.Collections.Generic;
using BBI.Unity.Game;
using HarmonyLib;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace TheExpanse
{
    internal enum MineRepulsionMode { Off, Powered, On }

    // Magnetic mine repulsion: the places a demo charge will not stay. The game keeps a charge off a spot three ways:
    //   blocked:   the preview's box just off the surface touches any collider but the one aimed at (on ships built
    //              from big overlapping panels a neighbour's convex shape often reaches in): red, the press refused;
    //   no joint:  the game joints a charge by finding a flat face on the part's mesh that meets the charge's base
    //              (JointHelper); on curved or odd meshes it finds none, the charge comes loose and is pushed out of
    //              the overlapping shapes: it "bounces off";
    //   the table: parts the game's jointability table keeps charges off (JointabilityAsset).
    // Setup mode got round the first two (never blocked, loose charges frozen): this does the same in play.
    //   On:      as the game has it.
    //   Off:     never blocked; let through the table for that one charge and that part; and a charge the game still
    //            did not joint is held on its part by a plain physics joint (it moves with the part; the game's own
    //            joint, where it works, is also saved with the ship).
    //   Powered: as the game has it while the ship has main power (a power generator running; on a ship without
    //            generators, the reactor's electricity connected), off once it is lost.
    // Going off is the game's own: the charge cuts what lies across its plane, joint or no joint; parts the game makes
    // uncuttable by charges stay so. Setup mode is left alone (it has its own way with charges).
    internal static class MineRepulsion
    {
        // ---- the setting -----------------------------------------------------------------------------------------------
        internal static bool Repels()
        {
            if (!Plugin.Enabled.Value || ShipSetup.InSetup) return true;
            switch (Plugin.DemoChargeRepulsion.Value)
            {
                case MineRepulsionMode.Off: return false;
                case MineRepulsionMode.Powered: return MainPower();
                default: return true;
            }
        }

        // ---- main power (read once a second at most) -------------------------------------------------------------------
        static bool sPowered = true, sPowerLogged;
        static float sPowerAt = -10f;

        static bool MainPower()
        {
            float now = Time.unscaledTime;
            if (now - sPowerAt < 1f) return sPowered;
            sPowerAt = now;
            bool was = sPowered;
            try { sPowered = ReadPower(); }
            catch (System.Exception ex)
            {
                sPowered = true;
                if (!sPowerLogged) { sPowerLogged = true; Plugin.Log.LogError("[Mines] could not read the ship's power (charges repelled as usual): " + ex.GetBaseException().Message); }
            }
            if (was != sPowered)
                Plugin.Log.LogInfo($"[Mines] main power {(sPowered ? "on: charges are repelled again" : "lost: charges now go on any part")}.");
            return sPowered;
        }

        static bool ReadPower()
        {
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return true;
            var em = world.EntityManager;
            bool generators = false;
            using (var query = em.CreateEntityQuery(ComponentType.ReadOnly<PowerGeneratorComponent>()))
            using (var entities = query.ToEntityArray(Allocator.TempJob))
                foreach (var e in entities)
                {
                    generators = true;
                    if (Dying(em, e)) continue;
                    var g = em.GetComponentData<PowerGeneratorComponent>(e);
                    if (!g.IsInert && g.InertReason == PowerGeneratorComponent.PowerDownType.None) return true;
                }
            if (generators) return false;
            // no generators (small ships): the reactor's electricity
            using (var query = em.CreateEntityQuery(ComponentType.ReadOnly<ReactorDisconnectDataComponent>()))
            using (var entities = query.ToEntityArray(Allocator.TempJob))
                foreach (var e in entities)
                {
                    if (Dying(em, e)) continue;
                    var d = em.GetComponentData<ReactorDisconnectDataComponent>(e);
                    if (d.ReceivesElectricity && !d.AwaitingElectricalConnection) return true;
                }
            return false;
        }

        static bool Dying(EntityManager em, Entity e)
            => !em.Exists(e) || em.HasComponent<DeathComponentData>(e) || em.HasComponent<PendingDestruction>(e);

        // ---- which objects are demo charges (DemoChargeInstantiatedEvent: made just before the game joints them) -------
        static readonly HashSet<GameObject> sCharges = new HashSet<GameObject>();

        internal static void OnChargeMade(DemoChargeInstantiatedEvent ev)
        {
            if (ev.DemoCharge == null) return;
            sCharges.RemoveWhere(g => g == null);
            sCharges.Add(ev.DemoCharge);
        }

        static JointSetupAsset? Jsa(StructurePart part) => part.StructurePartAsset?.Data?.JointSetupAsset;

        // ---- the aim: never shown red (overlapping neighbours or the table), as in setup mode ---------------------------
        [HarmonyPatch(typeof(DemoChargePreview), "SetState")]
        static class NeverBlocked
        {
            static void Prefix(ref DemoChargePreviewState newState)
            {
                if (newState == DemoChargePreviewState.InRangeBlocked && !Repels()) newState = DemoChargePreviewState.InRangeUnblocked;
            }
        }

        // ---- the joint: the game's own, let through the table for this charge and this part ---------------------------
        // Placed by hand (DemoChargeController.PlaceDemoCharge) and thrown with auto-deploy (the collision that would
        // stick it) both ask JointingService.JointStructureParts(charge, part); it runs to the end before it returns.
        sealed class Pending
        {
            internal GameObject Charge = null!;
            internal StructurePart Target = null!;
            internal Vector3 LocalPos;
            internal Quaternion LocalRot;
            internal float At;
        }
        static readonly List<Pending> sPending = new List<Pending>();
        static bool sForcing;
        static JointSetupAsset? sChargeJsa, sTargetJsa;

        [HarmonyPatch(typeof(JointingService), nameof(JointingService.JointStructureParts))]
        static class ForceJoint
        {
            static void Prefix(StructurePart[] parts)
            {
                sForcing = false;
                if (parts == null || parts.Length != 2) return;
                var charge = parts[0];
                var target = parts[1];
                if (charge == null || target == null || !sCharges.Contains(charge.gameObject)) return;
                if (Repels()) return;
                var chargeJsa = Jsa(charge);
                var targetJsa = Jsa(target);
                // the table: let through for this pair when it says no (no joint setup on the part: the plain joint only)
                if (chargeJsa != null && targetJsa != null && !JointingService.Instance.CanJoint(targetJsa, chargeJsa))
                {
                    sChargeJsa = chargeJsa;
                    sTargetJsa = targetJsa;
                    sForcing = true;
                    Plugin.Log.LogInfo($"[Mines] repulsion off: the game's table keeps charges off '{target.name}'; let through.");
                }
                // every charge: watched, and held on if the game's joint does not take (the mesh's shape)
                sPending.RemoveAll(p => p.Charge == charge.gameObject);
                sPending.Add(new Pending
                {
                    Charge = charge.gameObject,
                    Target = target,
                    LocalPos = target.transform.InverseTransformPoint(charge.transform.position),
                    LocalRot = Quaternion.Inverse(target.transform.rotation) * charge.transform.rotation,
                    At = Time.unscaledTime,
                });
            }

            static System.Exception? Finalizer(System.Exception? __exception)
            {
                sForcing = false;
                sChargeJsa = sTargetJsa = null;
                return __exception;
            }
        }

        static bool IsForcedPair(JointSetupAsset a, JointSetupAsset b)
            => sForcing && ((a == sChargeJsa && b == sTargetJsa) || (a == sTargetJsa && b == sChargeJsa));

        [HarmonyPatch(typeof(JointabilityAsset), nameof(JointabilityAsset.CanJoint))]
        static class TableAllows
        {
            static void Postfix(JointSetupAsset data1, JointSetupAsset data2, ref bool __result)
            {
                if (!__result && IsForcedPair(data1, data2)) __result = true;
            }
        }

        // a part whose joint setup the game skips entirely is not even looked at for joints: looked at, for this charge
        [HarmonyPatch(typeof(JointabilityAsset), nameof(JointabilityAsset.JointSkippable))]
        static class TableLooks
        {
            static void Postfix(JointSetupAsset data1, ref bool __result)
            {
                if (__result && sForcing && data1 != null && (data1 == sTargetJsa || data1 == sChargeJsa)) __result = false;
            }
        }

        // ---- a charge the game did not take in is held on by a plain joint --------------------------------------------
        // Placed by hand: the game says at once (next frame or so) whether it jointed (deployed) or not (free-floating).
        // Thrown with auto-deploy it was free-floating already, so it is looked at after CheckAfter, put back where it hit.
        const float CheckAfter = 0.3f;
        static readonly List<FixedJoint> sHeld = new List<FixedJoint>();

        internal static void OnChargeFreeFloating(DemoChargeFreeFloatingEvent ev) => Settle(ev.DemoCharge, hold: true);
        internal static void OnChargeDeployed(DemoChargeDeployedEvent ev) => Settle(ev.DemoCharge, hold: false);

        static void Settle(GameObject? charge, bool hold)
        {
            if (charge == null) return;
            int i = sPending.FindIndex(p => p.Charge == charge);
            if (i < 0) return;
            var p = sPending[i];
            sPending.RemoveAt(i);
            if (!hold) { Plugin.Log.LogInfo($"[Mines] the charge on '{(p.Target != null ? p.Target.name : "?")}' is jointed by the game."); return; }
            if (p.Target != null) Hold(p);
        }

        internal static void Tick()
        {
            if (sPending.Count == 0 && sHeld.Count == 0) return;
            float now = Time.unscaledTime;
            for (int i = sPending.Count - 1; i >= 0; i--)
            {
                var p = sPending[i];
                if (p.Charge == null || p.Target == null) { sPending.RemoveAt(i); continue; }
                if (now - p.At < CheckAfter) continue;
                sPending.RemoveAt(i);
                Hold(p);
            }
            // a part cut loose takes a new body: a joint left without its body would pin the charge in space
            for (int i = sHeld.Count - 1; i >= 0; i--)
            {
                var joint = sHeld[i];
                if (joint == null) { sHeld.RemoveAt(i); continue; }
                if (joint.connectedBody == null) { Object.Destroy(joint); sHeld.RemoveAt(i); Plugin.Log.LogInfo("[Mines] a held charge's part is gone: the charge floats free."); }
            }
        }

        static void Hold(Pending p)
        {
            var body = p.Charge.GetComponentInParent<Rigidbody>();
            var targetBody = p.Target.GetComponentInParent<Rigidbody>();
            if (body == null || targetBody == null) return;
            if (body == targetBody) { Plugin.Log.LogInfo($"[Mines] the charge on '{p.Target.name}' is jointed by the game."); return; }
            if (body.GetComponentsInChildren<StructurePart>().Length > 1) return;   // jointed to something else after all
            if (body.GetComponent<FixedJoint>() != null) return;                       // held already

            // back where it went down (a thrown one has bounced off by now), then held on
            Quaternion wantRot = p.Target.transform.rotation * p.LocalRot;
            Vector3 wantPos = p.Target.transform.TransformPoint(p.LocalPos);
            var charge = p.Charge.transform;
            Quaternion turn = wantRot * Quaternion.Inverse(charge.rotation);
            var bt = body.transform;
            Vector3 bodyPos = wantPos + turn * (bt.position - charge.position);
            Quaternion bodyRot = turn * bt.rotation;
            bt.SetPositionAndRotation(bodyPos, bodyRot);
            body.position = bodyPos;
            body.rotation = bodyRot;
            body.velocity = targetBody.GetPointVelocity(wantPos);
            body.angularVelocity = targetBody.angularVelocity;

            var joint = body.gameObject.AddComponent<FixedJoint>();
            joint.connectedBody = targetBody;
            joint.enableCollision = false;
            sHeld.Add(joint);
            Plugin.Log.LogInfo($"[Mines] the game could not joint the charge to '{p.Target.name}': held on by a plain joint.");
        }
    }
}
