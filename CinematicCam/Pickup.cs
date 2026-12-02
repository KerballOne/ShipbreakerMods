using UnityEngine;
using UnityEngine.SceneManagement;

namespace CinematicCam
{
    // A shot that starts on the ship and goes with something that appears while it runs (a launched torpedo):
    //
    //   pickup TheExpanse_Torpedo | 3 2 -10 | 12 | 2 | 60
    //          the object's name (a scene root) | where the camera rides: right, up, ahead (- behind) of its heading, m |
    //          how far it must get from where it appeared, as seen from the ship, before the camera goes, m |
    //          seconds the camera takes to get there | its field of view
    //
    // Until it has gone that far the shot is whatever it is (a chase on the ship). The heading is the ship's nose until
    // the object is fast (its drive is lit), then eases onto its course: so while it turns on its thrusters it turns in
    // the picture. When it is gone (detonated) the camera backs off and stays on the spot; the shot runs on.
    internal static class Pickup
    {
        const float DriveSpeed = 50f;       // m/s beside the ship: over this it is under its own drive
        const float BackOff = 90f;          // m the camera backs off after the object is gone
        const float BackOffTime = 1.5f;

        static string sName = "";
        static Vector3 sOffset;
        static float sAfter, sBlend = 2f, sFovTo = 60f;

        static Transform? sObject, sShip;
        static bool sSeen, sGone, sGoing;
        static Vector3 sFirstLocal, sLast, sShipLast, sHeading, sUp;
        static float sNextLook, sU, sGoneFor;
        static Vector3 sBasePosition; static Quaternion sBaseRotation; static float sBaseFov; static bool sHaveBase;
        static float sWeight;               // how much of the object's movement the camera takes this frame

        internal static void SetScript(string name, Vector3 offset, float after, float blend, float fov)
        {
            sName = name; sOffset = offset; sAfter = after; sBlend = Mathf.Max(blend, 0.05f); sFovTo = fov;
            Restart();
        }
        internal static void Clear() { sName = ""; Restart(); }

        internal static void Restart()
        {
            sObject = null; sSeen = sGone = sGoing = sHaveBase = false;
            sNextLook = 0f; sU = sGoneFor = sWeight = 0f;
        }

        // Before the shot's own pose is worked out: its own last pose back (a chase eases from it).
        internal static void Before()
        {
            if (sName.Length == 0 || !sHaveBase) return;
            Director.Position = sBasePosition; Director.Rotation = sBaseRotation; Director.Fov = sBaseFov;
        }

        // After it: the camera on its way to, or riding with, the object.
        internal static void After(Transform ship, float dt)
        {
            if (sName.Length == 0) return;
            sBasePosition = Director.Position; sBaseRotation = Director.Rotation; sBaseFov = Director.Fov; sHaveBase = true;
            sWeight = 0f;
            sShip = ship;
            if (!sSeen) { Look(); if (!sSeen) return; }

            if (!sGone && sObject == null)
            {
                sGone = true;
                Plugin.Log.LogInfo($"[Director] pickup: '{sName}' is gone at {sLast}; the camera {(sGoing ? "backs off and stays" : "never left the ship")}.");
            }
            if (!sGone)
            {
                var at = sObject!.position;
                float game = Time.deltaTime;
                if (game > 1e-5f)
                {
                    var own = (at - sLast) / game - (ship.position - sShipLast) / game;      // its speed beside the ship
                    if (own.magnitude > DriveSpeed)
                        sHeading = Vector3.Slerp(sHeading, own.normalized, 1f - Mathf.Exp(-dt / 0.5f)).normalized;
                }
                sLast = at; sShipLast = ship.position;
                if (!sGoing && Vector3.Distance(ship.InverseTransformPoint(at), sFirstLocal) >= sAfter)
                {
                    sGoing = true;
                    Plugin.Log.LogInfo($"[Director] pickup: '{sName}' is {sAfter:0} m out; the camera goes with it over {sBlend:0.0} s.");
                }
            }
            if (!sGoing) return;

            sU = Mathf.Min(1f, sU + dt / sBlend);
            float w = sU * sU * (3f - 2f * sU);
            var frame = Quaternion.LookRotation(sHeading, Mathf.Abs(Vector3.Dot(sHeading, sUp)) > 0.98f ? ship.forward : sUp);
            var place = sLast + frame * sOffset;
            if (sGone)
            {
                sGoneFor += dt;
                float b = Mathf.Clamp01(sGoneFor / BackOffTime);
                place -= sHeading * (BackOff * (1f - (1f - b) * (1f - b)));
            }
            var to = sLast - place;
            var aim = to.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(to, frame * Vector3.up) : frame;
            Director.Position = Vector3.Lerp(sBasePosition, place, w);
            Director.Rotation = Quaternion.Slerp(sBaseRotation, aim, w);
            Director.Fov = Mathf.Lerp(sBaseFov, sFovTo, w);
            sWeight = sGone ? 0f : w;
        }

        // Just before drawing: the object moves after the camera is placed (LateUpdate), at up to 800 m/s; the camera is
        // carried along by what it moved, or it would shake by meters.
        internal static void BeforeRender()
        {
            if (sWeight <= 0f || sObject == null) return;
            var moved = sObject.position - sLast;
            Director.Position += moved * sWeight;
            sWeight = 0f;                    // once a frame
        }

        // The newest scene root with the name (roots only: no search of the whole scene), ten times a second.
        static void Look()
        {
            if (Time.unscaledTime < sNextLook) return;
            sNextLook = Time.unscaledTime + 0.1f;
            foreach (var go in SceneManager.GetActiveScene().GetRootGameObjects())
                if (go != null && go.activeInHierarchy && go.name == sName) sObject = go.transform;
            if (sObject == null) return;
            sSeen = true;
            sLast = sObject.position; sShipLast = sShip!.position;
            sFirstLocal = sShip.InverseTransformPoint(sLast);
            sHeading = Survey.HaveShip ? sShip.TransformDirection(Script.ShipNoseLocal).normalized : sShip.forward;
            sUp = sShip.up;
            Plugin.Log.LogInfo($"[Director] pickup: '{sName}' found at {sLast}, heading {sHeading}.");
        }
    }
}
