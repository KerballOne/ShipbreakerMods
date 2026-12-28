using System;
using System.Reflection;
using BBI;
using BBI.Unity.Game;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace NewtonianPhysics
{
    // The cutter is fired from the right hand, off the suit's center of mass, so its recoil also turns the player: the
    // right side is pushed back, the view drifts right. This is the beam's own recoil, so unlike the straight push
    // (vapor off the surface, see RecoilTuning) it doesn't depend on distance.
    //
    // The player's rigidbody has its rotation frozen; OrientationController turns it by its own mAxisVelocityX (yaw), in
    // degrees per frame. The spin is added there, so steering against it cancels it, and it persists or fades by the
    // same rules as any other turn (PlayerRotationDrag).
    internal static class CutterSpin
    {
        private const float ScalpelRampSeconds = 1f;

        private static int sScalpelFrame = -10;
        private static int sSawFrame = -10;

        internal static void ScalpelFiring() => sScalpelFrame = Time.frameCount;
        internal static void SawFired() => sSawFrame = Time.frameCount;

        [HarmonyPatch(typeof(OrientationController), "HandleAxisRotation")]
        private static class OrientationController_HandleAxisRotation_CutterSpin
        {
            private static readonly FieldInfo sYaw = AccessTools.Field(typeof(OrientationController), "mAxisVelocityX");
            private static readonly FieldInfo sDrag = AccessTools.Field(typeof(OrientationController), "mCurrentAxisDrag");
            private static readonly MethodInfo sClampedTime = AccessTools.Method(typeof(OrientationController), "GetClampedTime");

            // __runOriginal is false while MagBoots or TheExpanse's deck boots hold the player to a surface and do the
            // turning themselves: no spin then, nor one stored up for when the boots let go.
            private static void Postfix(OrientationController __instance, bool __runOriginal)
            {
                // The cutter and this run in the same frame or one apart, depending on script order.
                bool scalpel = Time.frameCount - sScalpelFrame <= 1;
                bool saw = Time.frameCount - sSawFrame <= 1;
                if (!scalpel && !saw)
                    return;
                sSawFrame = -10;    // one shot, one kick

                float rate = Plugin.ConfigCutterSpin.Value;
                if (!__runOriginal || !Plugin.ConfigRecoilEnabled.Value || rate <= 0f ||
                    DragTuning.IsRotationAnchored(__instance) || ExpanseSeated())
                    return;

                var velocity = (Vector3)sYaw.GetValue(__instance);
                float target = rate * Time.deltaTime;
                float yaw = velocity.y;
                if (yaw >= target)
                    return;

                if (saw)
                    yaw = Mathf.Min(yaw + target, target);
                if (scalpel)
                {
                    // Make up for the drag just taken off the spin, or stock's damping would hold it near zero.
                    float dragTime = Mathf.Clamp(Time.deltaTime, 0f, (float)sClampedTime.Invoke(__instance, null));
                    float lost = Mathf.Max(yaw, 0f) * ((Vector3)sDrag.GetValue(__instance)).x * dragTime;
                    yaw = Mathf.Min(yaw + lost + target * Time.deltaTime / ScalpelRampSeconds, target);
                }

                velocity.y = yaw;
                sYaw.SetValue(__instance, velocity);
            }
        }

        private static bool sExpanseChecked;
        private static Func<bool>? sExpanseSeated;

        // In TheExpanse's seats (its tow truck fires the suit's cutter from there) the suit isn't what recoils.
        private static bool ExpanseSeated()
        {
            if (!sExpanseChecked)
            {
                sExpanseChecked = true;
                try
                {
                    if (Chainloader.PluginInfos.TryGetValue("me.kerballone.TheExpanse", out var info) && info.Instance != null)
                    {
                        var getter = info.Instance.GetType().Assembly.GetType("TheExpanse.FlightSeat")?
                            .GetProperty("Seated", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)?.GetGetMethod(true);
                        if (getter != null)
                            sExpanseSeated = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), getter);
                        else
                            Plugin.Log.LogWarning("NewtonianPhysics: can't tell when you're in one of TheExpanse's seats; its truck's cutter may turn you.");
                    }
                }
                catch (Exception ex) { Plugin.Log.LogWarning("NewtonianPhysics: could not look into TheExpanse: " + ex.Message); }
            }
            return sExpanseSeated != null && sExpanseSeated();
        }
    }
}
