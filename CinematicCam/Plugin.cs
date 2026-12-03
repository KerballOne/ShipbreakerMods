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

        internal static ConfigEntry<KeyboardShortcut> ToggleKey = null!, PeekKey = null!;
        internal static ConfigEntry<bool> RollOnMotion = null!;
        internal static ConfigEntry<KeyCode> PlayKey = null!;
        internal static ConfigEntry<float> MouseSpeed = null!;
        internal static ConfigEntry<string> ScriptFile = null!;
        internal static ConfigEntry<InputControlType> ToggleButton = null!;

        internal static ConfigEntry<float> MoveSpeed = null!, LookSpeed = null!, Smoothing = null!;
        internal static ConfigEntry<bool> InvertLookY = null!;

        internal static ConfigEntry<float> PathSeconds = null!, OrbitSpeed = null!, ChaseLag = null!, TripodLag = null!, TripodDrift = null!;
        internal static ConfigEntry<bool> EaseInOut = null!, LoopPath = null!, PadToGameDuringShots = null!;

        internal static ConfigEntry<bool> BloomOff = null!, HidePlayer = null!, HideBody = null!, Overlay = null!;
        internal static ConfigEntry<float> LetterboxAspect = null!, SlowMotionScale = null!, RenderSlowFactor = null!, ScanRange = null!;
        internal static ConfigEntry<bool> TraceParticles = null!;
        internal static ConfigEntry<float> ShadowDistance = null!;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            ToggleKey = Config.Bind("Controls", "ToggleKey", new KeyboardShortcut(KeyCode.F11),
                "Keyboard key that turns the director camera on and off. Pressed alone: Ctrl + F11 is left to Steam Game Recording.");
            ToggleButton = Config.Bind("Controls", "ToggleButton", InputControlType.RightStickButton,
                "Controller button that, pressed while Back is held, turns the director camera on and off.");
            PeekKey = Config.Bind("Controls", "PeekKey", new KeyboardShortcut(KeyCode.Tab),
                "Hold to see your own view while a shot keeps running (to check where you are flying). Those frames are in the recording: trim them out.");
            PlayKey = Config.Bind("Controls", "PlayKey", KeyCode.F10,
                "Keyboard key that plays a shot in the free camera (hold it to arm the shot instead), starts an armed shot and stops a playing one.");
            MouseSpeed = Config.Bind("Free Camera", "MouseSpeed", 1.5f, "How far the mouse turns the free camera (slower when zoomed in).");
            ScriptFile = Config.Bind("Shots", "ScriptFile", "shots.txt",
                "The shot script read from the Shots folder beside the mod's DLL, each time the director camera turns on.");
            RollOnMotion = Config.Bind("Shots", "RollOnMotion", true,
                "An armed shot starts by itself as soon as the ship (or what the shot tracks) moves off its spot: arm it, sit down, line up in your own view, and throttle up. Back + Y still rolls it by hand.");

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
            TripodDrift = Config.Bind("Shots", "TripodDrift", 0.012f, "Tripod shots slide slowly sideways (and a little in) while they track, so a parked target is never a still frame: this fraction of the distance per second (0.012 = 0.36 m/s at 30 m). 0 = a fixed tripod. A script shot can set its own with 'drift'.");
            PadToGameDuringShots = Config.Bind("Shots", "PadToGameDuringShots", true,
                "While a shot plays, the controller goes back to the game (fly the ship, cut, grapple) and Back + Y stops the shot. " +
                "Off: the controller stays with the camera (Y stops; zoom and orbit adjustments work during the shot).");

            BloomOff = Config.Bind("Look", "BloomOff", false, "Switch bloom off while the director camera is on (keeps bright station panels from blowing out).");
            HidePlayer = Config.Bind("Look", "HidePlayer", true, "Hide the tool in your right hand (grapple, cutter) while the director camera is on. The HUD and helmet go with the game's own Glass Mode.");
            HideBody = Config.Bind("Look", "HideBody", true,
                "Hide your own suit in the director's view (it stays where you left it while the pad flies the camera). Back + RB shows or hides it while filming.");
            Overlay = Config.Bind("Look", "Overlay", true,
                "Show the panel, crosshair and keyframes in the free camera (never during a shot). Back + X or O switches it in game.");
            LetterboxAspect = Config.Bind("Look", "LetterboxAspect", 2.39f,
                "Aspect ratio of the letterbox bars (Back + A toggles them). They are drawn into the picture, so recordings include them.");
            SlowMotionScale = Config.Bind("Look", "SlowMotionScale", 0.25f,
                "Game speed in slow motion (Back + B). The camera itself keeps moving at real speed.");

            RenderSlowFactor = Config.Bind("Look", "RenderSlowFactor", 4f,
                "Render slow (Back + LS click) runs the game and the camera at 1/this speed; speed the take up by the same factor " +
                "in the editor (4 = 400%). Pick it from your frame rate: about 60 / fps (15 fps -> 4).");
            ScanRange = Config.Bind("Look", "ScanRange", 600f,
                "While the director camera is on, the suit scanner's highlights reach this far (meters) instead of the stock 50, so a whole ship lights up from a camera out beside it. 0 = the stock range.");
            ShadowDistance = Config.Bind("Look", "ShadowDistance", 1500f,
                "While the director camera is on, shadows are drawn out to this many meters (the game's own distance is short, so far hulls in wide shots lose their shadows). 0 = the game's distance.");
            TraceParticles = Config.Bind("Debug", "TraceParticles", false,
                "During a shot, log every particle effect playing within 400 m of the camera, every 2 seconds (a diagnostic; it searches the whole scene each time, which costs frame rate).");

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
