using System.Collections.Generic;
using BBI.Unity.Game;
using HarmonyLib;
using Unity.Entities;

namespace TheExpanse
{
    // At the tow truck's controls the suit takes no harm: the game's health and suit damage to the player (its burns,
    // impacts and blasts while you cut and tow from the seat) is not applied. Healing and oxygen are as stock.
    internal static class TowSafety
    {
        static readonly HashSet<string> sLogged = new HashSet<string>();

        // and the game's own invulnerability tags on the player while at the truck's controls (its damage systems skip a
        // player with them, whichever way the damage comes); taken off again after, if they were put on here
        static Entity sTagged = Entity.Null;
        static bool sAddedHealth, sAddedSuit;

        internal static void Tick()
        {
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return;
            var em = world.EntityManager;
            bool want = TowTruck.Piloting;
            if (want && sTagged == Entity.Null)
            {
                using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<PlayerTag>()))
                using (var players = q.ToEntityArray(Unity.Collections.Allocator.Temp))
                {
                    if (players.Length == 0) return;
                    sTagged = players[0];
                }
                sAddedHealth = !em.HasComponent<InvulnerableHealth>(sTagged);
                sAddedSuit = !em.HasComponent<InvulnerableSuit>(sTagged);
                if (sAddedHealth) em.AddComponent<InvulnerableHealth>(sTagged);
                if (sAddedSuit) em.AddComponent<InvulnerableSuit>(sTagged);
                Plugin.Log.LogInfo("[Towing] the suit is invulnerable while at the truck's controls (health and suit).");
            }
            else if (!want && sTagged != Entity.Null)
            {
                if (em.Exists(sTagged))
                {
                    if (sAddedHealth && em.HasComponent<InvulnerableHealth>(sTagged)) em.RemoveComponent<InvulnerableHealth>(sTagged);
                    if (sAddedSuit && em.HasComponent<InvulnerableSuit>(sTagged)) em.RemoveComponent<InvulnerableSuit>(sTagged);
                }
                sTagged = Entity.Null;
                Plugin.Log.LogInfo("[Towing] out of the truck: the suit can be hurt again.");
            }
        }

        static bool IsPlayer(Entity entity)
        {
            var world = World.DefaultGameObjectInjectionWorld;
            return world != null && world.EntityManager.Exists(entity) && world.EntityManager.HasComponent<PlayerTag>(entity);
        }

        static bool Blocked(Entity entity, float amount, string what, object damageType)
        {
            if (!TowTruck.Piloting || amount >= 0f || !IsPlayer(entity)) return false;
            string key = what + " " + damageType;
            if (sLogged.Add(key)) Plugin.Log.LogInfo($"[Towing] the suit is safe in the truck: {what} damage ({damageType}, {amount:0.##}) not applied (logged once per kind).");
            return true;
        }

        [HarmonyPatch(typeof(VitalitySystem), nameof(VitalitySystem.TryModifyHealth))]
        static class NoHealthDamage
        {
            static bool Prefix(Entity entity, ModifyHealth mod, ref bool __result)
            {
                if (!Blocked(entity, mod.Amount, "health", mod.DamageType)) return true;
                __result = false;
                return false;
            }
        }

        [HarmonyPatch(typeof(VitalitySystem), nameof(VitalitySystem.TryModifySuit))]
        static class NoSuitDamage
        {
            static bool Prefix(Entity entity, ModifySuit mod, ref bool __result)
            {
                if (!Blocked(entity, mod.Amount, "suit", mod.DamageType)) return true;
                __result = false;
                return false;
            }
        }
    }
}
