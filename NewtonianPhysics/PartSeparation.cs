using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NewtonianPhysics
{
    // Heavy parts come free gently instead of being thrown. Copied from TheExpanse (mods share no code), which does
    // this on custom ships only; here it covers every ship.
    //
    // Every part collides as the convex shape around its mesh, so neighboring parts can overlap. While they are one body
    // that does not matter. The moment one is cut or yanked free, the physics engine pushes the overlapping bodies apart,
    // at up to 10 m/s (the game's Physics.defaultMaxDepenetrationVelocity). That push speed is a limit each body
    // carries, so it is set here from the body's mass. Forces are not touched: the grapple, tethers, explosions and
    // decompression move parts exactly as before.
    //
    // A piece that comes free is a new body, and the push starts in its first physics step. So new bodies start with the
    // gentle limit, and a pass a few times a second raises it for the light ones and follows any change of mass.
    //
    // Alongside TheExpanse: the limits are global, so only one mod may set them at a time, and TheExpanse goes first.
    //   - While its own gentle separation runs, this one hands over without restoring anything (the values are
    //     TheExpanse's by then). When it stops, it restores the game's values, and this one takes up again.
    //   - TheExpanse notes the game's own limit in its first frame. This only changes it in gameplay, long after.
    //   - Parts TheExpanse is letting go of gently as it parks a ship are left alone.
    //   - A TheExpanse whose state can't be read: this stays off.
    internal static class PartSeparation
    {
        private const string ExpanseGuid = "me.kerballone.TheExpanse";
        private const float SweepSeconds = 0.25f;

        private static float HeavyLimit => Mathf.Max(0.01f, Plugin.ConfigSeparationHeavySpeed.Value);
        private static float LightMass => Mathf.Max(0.01f, Plugin.ConfigSeparationLightMass.Value);
        private static float HeavyMass => Mathf.Max(LightMass * 1.01f, Plugin.ConfigSeparationHeavyMass.Value);

        private static bool sInstalled;
        private static float sStockLimit;
        private static bool sApplied;
        private static float sNextSweep;

        private static bool sExpanseChecked;
        private static bool sExpanseUnreadable;
        private static FieldInfo? sExpanseApplied;
        private static FieldInfo? sExpanseGentle;

        // From Awake, before anything has changed the limit.
        internal static void Install()
        {
            sStockLimit = Physics.defaultMaxDepenetrationVelocity;
            sInstalled = true;
        }

        // Every frame during gameplay.
        internal static void Tick()
        {
            if (!sInstalled)
                return;

            if (ExpanseInCharge())
            {
                if (sApplied)
                {
                    sApplied = false;
                    Plugin.Log.LogInfo("NewtonianPhysics: gentle separation handed over to TheExpanse.");
                }
                return;
            }

            if (!Plugin.ConfigGentleSeparation.Value)
            {
                if (sApplied)
                    Restore();
                return;
            }

            if (!sApplied)
            {
                sApplied = true;
                sNextSweep = 0f;
                Plugin.Log.LogInfo("NewtonianPhysics: gentle separation on.");
            }

            if (Time.unscaledTime < sNextSweep)
                return;
            sNextSweep = Time.unscaledTime + SweepSeconds;

            Physics.defaultMaxDepenetrationVelocity = HeavyLimit;
            var expanseGentle = sExpanseGentle?.GetValue(null) as Dictionary<Rigidbody, float>;
            foreach (var body in Object.FindObjectsOfType<Rigidbody>())
            {
                if (expanseGentle != null && expanseGentle.ContainsKey(body))
                    continue;
                // The suit keeps the game's own limit, also when it was created while the gentle one was the default.
                bool isPlayer = body.GetComponent<BBI.Unity.Game.Player>() != null;
                float want = isPlayer ? sStockLimit : LimitFor(body.mass);
                if (Mathf.Abs(body.maxDepenetrationVelocity - want) > 0.01f * want)
                    body.maxDepenetrationVelocity = want;
            }
        }

        // Slides on a log scale in both mass and speed: each doubling of mass lowers the limit by the same factor.
        private static float LimitFor(float mass)
        {
            float light = Mathf.Max(HeavyLimit, sStockLimit);
            float t = Mathf.Clamp01(Mathf.Log(Mathf.Max(mass, 0.01f) / LightMass) / Mathf.Log(HeavyMass / LightMass));
            return light * Mathf.Pow(HeavyLimit / light, t);
        }

        private static void Restore()
        {
            sApplied = false;
            Physics.defaultMaxDepenetrationVelocity = sStockLimit;
            foreach (var body in Object.FindObjectsOfType<Rigidbody>())
                body.maxDepenetrationVelocity = sStockLimit;
            Plugin.Log.LogInfo("NewtonianPhysics: gentle separation off; the game's own limit is back on every part.");
        }

        // No compile-time reference to TheExpanse: found by GUID once every plugin has loaded, then read by reflection.
        private static bool ExpanseInCharge()
        {
            if (!sExpanseChecked)
            {
                sExpanseChecked = true;
                if (Chainloader.PluginInfos.TryGetValue(ExpanseGuid, out var info) && info.Instance != null)
                {
                    try
                    {
                        var assembly = info.Instance.GetType().Assembly;
                        sExpanseApplied = StaticField(assembly, "TheExpanse.PartSeparation", "sApplied", typeof(bool));
                        sExpanseGentle = StaticField(assembly, "TheExpanse.FlightModel", "sGentle", typeof(Dictionary<Rigidbody, float>));
                    }
                    catch (Exception ex) { Plugin.Log.LogWarning("NewtonianPhysics: could not look into TheExpanse: " + ex.Message); }

                    sExpanseUnreadable = sExpanseApplied == null || sExpanseGentle == null;
                    if (sExpanseUnreadable)
                        Plugin.Log.LogWarning("NewtonianPhysics: this version of TheExpanse can't be read, so gentle separation is left to it.");
                }
            }

            return sExpanseUnreadable || (sExpanseApplied != null && (bool)sExpanseApplied.GetValue(null));
        }

        private static FieldInfo? StaticField(Assembly assembly, string type, string name, Type fieldType)
        {
            var field = assembly.GetType(type)?.GetField(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            return field != null && field.FieldType == fieldType ? field : null;
        }
    }
}
