using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using InControl;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CinematicCam
{
    [BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
    public class Plugin : BaseUnityPlugin
    {
        internal static Plugin Instance = null!;
        internal static ManualLogSource Log = null!;

        internal static ConfigEntry<KeyboardShortcut> ToggleKey = null!;
        internal static ConfigEntry<InputControlType> ToggleButton = null!;

        internal static ConfigEntry<float> MoveSpeed = null!, LookSpeed = null!, Smoothing = null!;
        internal static ConfigEntry<bool> InvertLookY = null!;

        internal static ConfigEntry<float> PathSeconds = null!, OrbitSpeed = null!, ChaseLag = null!, TripodLag = null!;
        internal static ConfigEntry<bool> EaseInOut = null!, LoopPath = null!, PadToGameDuringShots = null!;

        internal static ConfigEntry<bool> BloomOff = null!, HidePlayer = null!, Overlay = null!;
        internal static ConfigEntry<float> LetterboxAspect = null!, SlowMotionScale = null!, RenderSlowFactor = null!;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            ToggleKey = Config.Bind("Controls", "ToggleKey", new KeyboardShortcut(KeyCode.F11),
                "Keyboard key that turns the director camera on and off. Pressed alone: Ctrl + F11 is left to Steam Game Recording.");
            ToggleButton = Config.Bind("Controls", "ToggleButton", InputControlType.RightStickButton,
                "Controller button that, pressed while Back is held, turns the director camera on and off.");

            MoveSpeed = Config.Bind("Free Camera", "MoveSpeed", 4f,
                "Meters per second at speed step 2 of 4 (clicking the left stick cycles x0.25, x1, x4, x16).");
            LookSpeed = Config.Bind("Free Camera", "LookSpeed", 45f,
                "Degrees per second at full right-stick deflection, at a 60 degree field of view (slower when zoomed in).");
            Smoothing = Config.Bind("Free Camera", "Smoothing", 0.35f,
                "Seconds the free camera takes to ease into and out of a move or turn. 0 = instant, higher = heavier, steadier camera.");
            InvertLookY = Config.Bind("Free Camera", "InvertLookY", false, "Flip the right stick's up and down from how the suit has it. Off: the director camera follows the game's own Invert Y (Options > Controls), like the suit.");

            PathSeconds = Config.Bind("Shots", "PathSeconds", 12f,
                "Length in seconds of a new slot's path shot (change it in game with Back + D-pad up/down).");
            EaseInOut = Config.Bind("Shots", "EaseInOut", true, "Path shots start and end gently instead of at full speed.");
            LoopPath = Config.Bind("Shots", "LoopPath", false, "Path shots start over at the end instead of holding the last keyframe.");
            OrbitSpeed = Config.Bind("Shots", "OrbitSpeed", 6f, "Degrees per second an orbit shot circles its target (negative = the other way).");
            ChaseLag = Config.Bind("Shots", "ChaseLag", 0.12f,
                "Seconds a chase shot trails its target's moves and turns. 0 = bolted on rigidly.");
            TripodLag = Config.Bind("Shots", "TripodLag", 0.4f, "Seconds a tripod shot takes to swing after its target. 0 = locked on.");
            PadToGameDuringShots = Config.Bind("Shots", "PadToGameDuringShots", true,
                "While a shot plays, the controller goes back to the game (fly the ship, cut, grapple) and Back + Y stops the shot. " +
                "Off: the controller stays with the camera (Y stops; zoom and orbit adjustments work during the shot).");

            BloomOff = Config.Bind("Look", "BloomOff", false, "Switch bloom off while the director camera is on (keeps bright station panels from blowing out).");
            HidePlayer = Config.Bind("Look", "HidePlayer", true, "Hide the tool in your right hand (grapple, cutter) while the director camera is on. The HUD and helmet go with the game's own Glass Mode.");
            Overlay = Config.Bind("Look", "Overlay", true,
                "Show the director's status text and keyframe dots in free camera (never during a shot). Also toggled with Back + X.");
            LetterboxAspect = Config.Bind("Look", "LetterboxAspect", 2.39f,
                "Aspect ratio of the letterbox bars (Back + A toggles them). They are drawn into the picture, so recordings include them.");
            SlowMotionScale = Config.Bind("Look", "SlowMotionScale", 0.25f,
                "Game speed in slow motion (Back + B). The camera itself keeps moving at real speed.");

            RenderSlowFactor = Config.Bind("Look", "RenderSlowFactor", 4f,
                "Render slow (Back + LS click) runs the game and the camera at 1/this speed; speed the take up by the same factor " +
                "in the editor (4 = 400%). Pick it from your frame rate: about 60 / fps (15 fps -> 4).");

            SceneManager.activeSceneChanged += (_, __) => Director.Exit("level changed");
            CameraOverride.Hook();
            new HarmonyLib.Harmony(PluginInfo.PLUGIN_GUID).PatchAll();
            Log.LogInfo($"{PluginInfo.PLUGIN_NAME} {PluginInfo.PLUGIN_VERSION} loaded. {ToggleKey.Value} or Back + {ToggleButton.Value} toggles the director camera.");
        }

        private void Update() => Director.Tick();

        private void LateUpdate() => CameraOverride.KeepLast();

        private void OnGUI() => DirectorOverlay.Draw();

        private void OnDestroy() => Director.Exit("plugin unloaded");
    }
}
