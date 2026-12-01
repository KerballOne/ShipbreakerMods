using BBI.Unity.Game;
using HarmonyLib;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace CinematicCam
{
    // The director's camera IS the game's camera for the whole frame.
    //
    // The game places its main camera once a frame, in ActiveCameraTransformSystem (ECS, TransformSystemGroup): it
    // copies the player's head pose onto the Main Camera's transform and its entity's LocalToWorld. Everything after
    // that in the frame (the rest of the game's systems, LateUpdate scripts, canvases, things kept placed or turned
    // relative to the camera, culling, the audio listener, drawing) works from that pose. So the director's pose is
    // put in right there, straight after the game's, and left in place: the game puts its own back the next frame.
    //
    // Nothing else about the camera is changed but its field of view while you zoom (put back on leaving).
    //
    // onBeforeRender sets the pose once more, last, for another mod that moves the same camera just before drawing
    // (TheExpanse's outside views): that hook is moved to the end of the list every frame, so it runs after theirs.
    internal static class CameraOverride
    {
        static bool sFovChanged, sLoggedFirst;
        static float sGameFov;
        static EntityQuery? sActiveCamera;

        internal static void Hook() => Application.onBeforeRender += BeforeRender;

        internal static void KeepLast()
        {
            if (!Director.Drawing) { PutFovBack(); return; }
            Application.onBeforeRender -= BeforeRender;
            Application.onBeforeRender += BeforeRender;
        }

        [HarmonyPatch(typeof(ActiveCameraTransformSystem), "OnUpdate")]
        static class AfterTheGamePlacesItsCamera
        {
            static void Postfix(ActiveCameraTransformSystem __instance)
            {
                if (!Director.Drawing) return;
                try
                {
                    Director.Evaluate();            // a shot's pose for this frame, with its target where it is now
                    if (!Director.Drawing) return;
                    Apply();
                    // the camera entity's own LocalToWorld too, for ECS systems that read the camera from there
                    var em = __instance.EntityManager;
                    sActiveCamera ??= em.CreateEntityQuery(ComponentType.ReadOnly<SingletonActiveCamera>());
                    if (sActiveCamera.Value.CalculateEntityCount() == 1)
                    {
                        var entity = sActiveCamera.Value.GetSingleton<SingletonActiveCamera>().Value;
                        if (em.Exists(entity) && em.HasComponent<LocalToWorld>(entity))
                            em.SetComponentData(entity, new LocalToWorld { Value = float4x4.TRS(Director.Position, Director.Rotation, new float3(1f)) });
                    }
                }
                catch (System.Exception e) { Plugin.Log.LogError("[Director] placing the camera: " + e); }
            }
        }

        static void BeforeRender()
        {
            if (Director.Drawing) Apply();
        }

        static void Apply()
        {
            var camera = LynxCameraController.MainCamera;
            if (camera == null) return;
            if (!sFovChanged) { sGameFov = camera.fieldOfView; sFovChanged = true; }
            if (!sLoggedFirst)
            {
                sLoggedFirst = true;
                Plugin.Log.LogInfo($"[Director] the game's camera is at the director's pose {Director.Position} for the whole frame (the game had it at {camera.transform.position}).");
            }
            camera.transform.SetPositionAndRotation(Director.Position, Director.Rotation);
            camera.fieldOfView = Director.Fov;
        }

        static void PutFovBack()
        {
            if (!sFovChanged) return;
            sFovChanged = false;
            var camera = LynxCameraController.MainCamera;
            if (camera != null) camera.fieldOfView = sGameFov;
        }
    }
}
