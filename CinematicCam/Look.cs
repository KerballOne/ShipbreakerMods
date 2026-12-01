using System.Collections.Generic;
using BBI.Unity.Game;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace CinematicCam
{
    // The picture is the game's own, from the director's camera:
    //   - HUD and helmet: the game's own Glass Mode (GlassModeChangedEvent, as its Glass Mode input posts it), with the
    //     helmet affected; on leaving, Glass Mode goes back to what the player has it set to.
    //   - the tool in the right hand (grapple, cutter) and its screen: switched off, nothing else of the player.
    //   - exposure / bloom: only once you change them, through a global post-processing volume of the mod's own (no
    //     game volume or profile is touched); until then the game's own exposure is used untouched.
    //   - letterbox bars and slow motion on request.
    // All of it is put back on leaving.
    internal static class Look
    {
        static readonly string[] ToolRoots =
        {
            "Player/EquipmentController/GrabController/Right Hand Targets",
            "Player/EquipmentController/CuttingToolController",
        };
        static readonly List<Renderer> sHidden = new List<Renderer>();
        static readonly List<Canvas> sHiddenCanvases = new List<Canvas>();
        static float sNextHide;

        static GameObject? sVolumeObject;
        static Exposure? sExposure;
        static Bloom? sBloom;
        static float sGameEv;
        internal static float ExposureOffset { get; private set; }

        internal static bool Letterbox, SlowMotion, RenderSlow, OverlayOn = true;
        static bool sSlowApplied;
        static float sSavedFixedDelta;

        internal static void Enter()
        {
            OverlayOn = Plugin.Overlay.Value;
            Main.EventSystem.Post(GlassModeChangedEvent.GetEvent(true, true));
            Plugin.Log.LogInfo($"[Director] Glass Mode on (HUD and helmet off); the player's own setting is {(LynxGameUserOptions.EnableGlassMode ? "on" : "off")}, " +
                               $"affects helmet {LynxGameUserOptions.GlassModeAffectHelmet}.");
            sNextHide = 0f;
            Keep();
            ExposureOffset = 0f;
            if (Plugin.BloomOff.Value) MakeVolume();
        }

        internal static void Leave()
        {
            Main.EventSystem.Post(GlassModeChangedEvent.GetEvent(LynxGameUserOptions.EnableGlassMode, LynxGameUserOptions.GlassModeAffectHelmet));
            foreach (var r in sHidden) if (r != null) r.enabled = true;
            sHidden.Clear();
            foreach (var c in sHiddenCanvases) if (c != null) c.enabled = true;
            sHiddenCanvases.Clear();
            if (sVolumeObject != null) sVolumeObject.SetActive(false);
            SlowMotion = false;
            RenderSlow = false;
            KeepSlowMotion();
            Letterbox = false;
        }

        // Every frame while on.
        internal static void Keep()
        {
            KeepSlowMotion();
            if (!Plugin.HidePlayer.Value || Time.unscaledTime < sNextHide) return;
            sNextHide = Time.unscaledTime + 1f;     // again once a second: switching tools switches new pieces on
            int before = sHidden.Count + sHiddenCanvases.Count;
            foreach (var path in ToolRoots)
            {
                var go = GameObject.Find(path);
                if (go == null) continue;
                foreach (var r in go.GetComponentsInChildren<Renderer>(false))
                    if (r.enabled) { r.enabled = false; sHidden.Add(r); }
                foreach (var c in go.GetComponentsInChildren<Canvas>(false))
                    if (c.enabled) { c.enabled = false; sHiddenCanvases.Add(c); }
            }
            if (sHidden.Count + sHiddenCanvases.Count > before)
                Plugin.Log.LogInfo($"[Director] tool hidden: {sHidden.Count} renderer(s), {sHiddenCanvases.Count} canvas(es) under the right hand and the cutter.");
        }

        static void MakeVolume()
        {
            // Start from the game's own exposure compensation (its highest-priority global volume that sets one).
            float best = float.NegativeInfinity; int layer = 0; sGameEv = 0f;
            foreach (var v in Resources.FindObjectsOfTypeAll<Volume>())
            {
                if (v == null || !v.gameObject.scene.IsValid() || !v.isActiveAndEnabled || !v.isGlobal || v.sharedProfile == null) continue;
                if (sVolumeObject != null && v.gameObject == sVolumeObject) continue;
                if (v.sharedProfile.TryGet<Exposure>(out var e) && e.active && v.priority > best)
                {
                    best = v.priority; layer = v.gameObject.layer;
                    sGameEv = e.compensation.overrideState ? e.compensation.value : 0f;
                }
            }
            if (sVolumeObject == null)
            {
                sVolumeObject = new GameObject("CinematicCam Volume");
                Object.DontDestroyOnLoad(sVolumeObject);
                var vol = sVolumeObject.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.priority = 100000f;
                var profile = ScriptableObject.CreateInstance<VolumeProfile>();
                sBloom = profile.Add<Bloom>(false);
                sExposure = profile.Add<Exposure>(false);
                vol.sharedProfile = profile;
            }
            sVolumeObject.layer = layer;
            ExposureOffset = 0f;
            sExposure!.compensation.Override(sGameEv);
            if (Plugin.BloomOff.Value) sBloom!.intensity.Override(0f); else sBloom!.intensity.overrideState = false;
            sVolumeObject.SetActive(true);
        }

        internal static void AddExposure(float dt)
        {
            if (sVolumeObject == null || !sVolumeObject.activeSelf) MakeVolume();     // first exposure change of this session
            if (sExposure == null) return;
            ExposureOffset = Mathf.Clamp(ExposureOffset + dt * 1f, -8f, 8f);
            sExposure.compensation.Override(sGameEv + ExposureOffset);
        }

        internal static void ToggleLetterbox()
        {
            Letterbox = !Letterbox;
            Director.Say($"letterbox {(Letterbox ? $"on ({Plugin.LetterboxAspect.Value:0.##}:1)" : "off")}.");
        }

        internal static void ToggleSlowMotion()
        {
            SlowMotion = !SlowMotion;
            KeepSlowMotion();
            Director.Say($"slow motion {(SlowMotion ? $"on (x{Plugin.SlowMotionScale.Value:0.##})" : "off")}.");
        }

        // Render slow: the game AND the camera run at 1/RenderSlowFactor, so a game that draws few frames a second still
        // gets a frame every few milliseconds of game time; the take is sped back up by the same factor in the editor.
        internal static float RenderSlowFactor => Mathf.Clamp(Plugin.RenderSlowFactor.Value, 1f, 16f);
        internal static float CameraTimeScale => RenderSlow ? 1f / RenderSlowFactor : 1f;

        internal static void ToggleRenderSlow()
        {
            RenderSlow = !RenderSlow;
            KeepSlowMotion();
            Director.Say(RenderSlow
                ? $"RENDER SLOW on: everything at 1/{RenderSlowFactor:0.#} speed. Speed the take up {RenderSlowFactor * 100f:0}% in Shotcut; its sound is unusable."
                : "render slow off.");
        }

        // The game's speed, and its physics step with it so slowed movement stays smooth. A pause (time scale 0) is left
        // alone; after it the slow speed is put back.
        internal static void KeepSlowMotion()
        {
            float scale = (SlowMotion ? Mathf.Clamp(Plugin.SlowMotionScale.Value, 0.02f, 1f) : 1f) * CameraTimeScale;
            if (scale < 0.999f && Director.Drawing)
            {
                if (!sSlowApplied) { sSavedFixedDelta = Time.fixedDeltaTime; sSlowApplied = true; }
                if (Time.timeScale > 0f && GameSession.CurrentGameState == GameSession.GameState.Gameplay && !Mathf.Approximately(Time.timeScale, scale))
                {
                    Time.timeScale = scale;
                    Time.fixedDeltaTime = sSavedFixedDelta * scale;
                }
            }
            else if (sSlowApplied)
            {
                if (Time.timeScale > 0f) Time.timeScale = 1f;
                Time.fixedDeltaTime = sSavedFixedDelta;
                sSlowApplied = false;
            }
        }
    }
}
