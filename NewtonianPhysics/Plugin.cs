using System;
using System.Collections.Generic;
using System.IO;
using BBI.Unity.Game;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using InControl;
using UnityEngine;

namespace NewtonianPhysics
{
    [BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
    public class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log = null!;
        internal static Plugin Instance = null!;

        internal static ConfigEntry<bool> ConfigEnabled = null!;
        internal static ConfigEntry<bool> ConfigDebugPrint = null!;

        internal static ConfigEntry<bool> ConfigNoBrakes = null!;
        internal static ConfigEntry<bool> ConfigPlayerLinearDrag = null!;
        internal static ConfigEntry<bool> ConfigPlayerRotationDrag = null!;
        internal static ConfigEntry<bool> ConfigObjectDrag = null!;
        internal static ConfigEntry<float> ConfigMaxVelocityMps = null!;

        internal static ConfigEntry<bool> ConfigRecoilEnabled = null!;
        internal static ConfigEntry<float> ConfigBrakeBreak = null!;
        internal static ConfigEntry<float> ConfigSawCutterRecoil = null!;
        internal static ConfigEntry<float> ConfigScalpelCutterRecoil = null!;
        internal static ConfigEntry<float> ConfigCutterRecoilDistance = null!;
        internal static ConfigEntry<float> ConfigCutterSpin = null!;
        internal static ConfigEntry<float> ConfigGrappleThrowRecoilMultiplier = null!;
        internal static ConfigEntry<float> ConfigGrappleReflectionRecoil = null!;
        internal static ConfigEntry<float> ConfigGrappleReflectionDistance = null!;
        internal static ConfigEntry<float> ConfigAssumedPlayerMassKg = null!;

        internal static ConfigEntry<bool> ConfigGentleSeparation = null!;
        internal static ConfigEntry<float> ConfigSeparationHeavySpeed = null!;
        internal static ConfigEntry<float> ConfigSeparationHeavyMass = null!;
        internal static ConfigEntry<float> ConfigSeparationLightMass = null!;

        internal static ConfigEntry<KeyboardShortcut> ConfigFireGateBeamKey = null!;
        internal static ConfigEntry<InputControlType> ConfigFireGateBeamBtn = null!;

        private void Awake()
        {
            Log = Logger;
            Instance = this;

            ConfigEnabled = Config.Bind("General", "Enabled", true,
                "Turns the mod on or off (requires a restart).");

            ConfigDebugPrint = Config.Bind("General", "DebugPrint", false,
                "Prints extra troubleshooting info to the log. Leave off unless asked to turn it on.");

            ConfigFireGateBeamKey = Config.Bind("General", "FireGateBeam_Key", new KeyboardShortcut(KeyCode.F7),
                "Forces the rail gate to fire immediately instead of waiting for its normal random chance.");

            ConfigFireGateBeamBtn = Config.Bind("General", "FireGateBeam_Btn", InputControlType.None,
                "Same as FireGateBeam_Key, but for a controller button - only used while a controller is your active input device. Set to None to leave it keyboard-only.");

            ConfigNoBrakes = Config.Bind("Newtonian", "NoBrakes", true,
                "Disables your air brake entirely. Braking on demand is a bit overpowered for a zero-g game - turning it off makes movement more realistically Newtonian: you keep drifting unless something (like recoil, the Grapple Gun pulling you, grabbing something by hand, or MagBoots) actually stops you.");

            ConfigPlayerLinearDrag = Config.Bind("Newtonian", "PlayerLinearDrag", false,
                "Stock quietly slows you back down to a crawl over time whenever you're drifting and not actively thrusting, grabbing, or grappled - even with NoBrakes on. Leave this off to remove that ambient drag entirely, so you keep drifting at a constant velocity like real Newtonian motion until something actually stops you. Turn it on to restore stock's automatic slowdown.");

            ConfigPlayerRotationDrag = Config.Bind("Newtonian", "PlayerRotationDrag", false,
                "Stock damps out any tumble/spin you pick up whenever you're not actively steering. Leave this off to let spin persist indefinitely, just like linear drift. Turn it on to restore stock's automatic tumble damping.");

            ConfigObjectDrag = Config.Bind("Newtonian", "ObjectDrag", false,
                "Stock applies drag to loose parts and debris so they settle down over time instead of drifting/spinning forever. Leave this off to remove that drag so objects behave the same as the player - once moving, they keep moving. Turn it on to restore stock's object drag.");

            ConfigMaxVelocityMps = Config.Bind("Newtonian", "MaxVelocityMps", 200f,
                "Caps how fast you can drift, in meters per second - also raises how fast your thrusters alone can accelerate you (stock's thrust speed is a separate, much lower limit from your overall speed cap, but this setting drives both). Stock's overall cap is 20. Set to 0 for no cap at all - though ~200 m/s is a hard engine limit either way.");

            ConfigRecoilEnabled = Config.Bind("Recoil", "Enabled", true,
                "Turns on extra kickback for the Cutter and Grapple Gun.");

            ConfigBrakeBreak = Config.Bind("Recoil", "BrakeBreak", 1f,
                "Whenever recoil kicks you back, your air brake is disabled for this many seconds afterward, so the kick actually moves you instead of being cancelled out instantly. Set to 0 to disable. Has no extra effect if NoBrakes is already on.");

            ConfigSawCutterRecoil = Config.Bind("Recoil", "SawCutterRecoil", 0.25f,
                "How hard the saw Cutter kicks you back when you fire it. 0 turns it off.");

            ConfigScalpelCutterRecoil = Config.Bind("Recoil", "ScalpelCutterRecoil", 0.3f,
                "How hard the Scalpel/single-laser pushes you back while it's firing (acceleration, in m/s per second). 0 turns it off.");

            ConfigCutterRecoilDistance = Config.Bind("Recoil", "CutterRecoilDistance", 5f,
                "The saw and the Scalpel only push you straight back when the surface you're aiming at is close, as if the vaporized metal is what pushes you: full strength up to 1 m away, fading to nothing at this many meters. Set to 0 to always get the full push, whatever you aim at.");

            ConfigCutterSpin = Config.Bind("Recoil", "CutterSpin", 3f,
                "The cutter is fired from your right hand, so it also turns you slowly to the right, at any distance: up to this many degrees per second. The Scalpel builds up to it over a second, a saw shot gets there at once. With PlayerRotationDrag off the turn continues until you stop it. 0 turns it off.");

            ConfigGrappleThrowRecoilMultiplier = Config.Bind("Recoil", "GrappleThrowRecoilMultiplier", 1f,
                "How hard you get pushed back when trying to throw a grappled object that's too heavy to move. 1 is normal, 0 turns it off.");

            ConfigGrappleReflectionRecoil = Config.Bind("Recoil", "GrappleReflectionRecoil", 0.25f,
                "How hard pushing or throwing something with the Grapple Gun kicks you back - stronger the closer and heavier the object is. 0 turns it off.");

            ConfigGrappleReflectionDistance = Config.Bind("Recoil", "GrappleReflectionDistance", 12f,
                "How far away (in meters) an object can be and still kick you back when pushed or thrown.");

            ConfigAssumedPlayerMassKg = Config.Bind("Recoil", "AssumedPlayerMassKg", 175f,
                "Your assumed weight (in kg), used to figure out how much of a push's force you feel versus the object.");

            ConfigGentleSeparation = Config.Bind("Separation", "GentleSeparation", true,
                "Stops heavy parts being thrown when they're cut or yanked free. Neighboring parts can overlap, and stock pushes overlapping parts apart at up to 10 m/s the moment they separate. This limits that push by mass. The grapple, tethers, explosions and decompression aren't changed. If TheExpanse is installed, its own GentleSeparation takes over on custom ships.");

            ConfigSeparationHeavySpeed = Config.Bind("Separation", "SeparationHeavySpeed", 0.3f,
                "The fastest (in m/s) that heavy parts are pushed apart. Lower is gentler.");

            ConfigSeparationHeavyMass = Config.Bind("Separation", "SeparationHeavyMass", 5000f,
                "Parts of this mass (in kg) or more count as heavy.");

            ConfigSeparationLightMass = Config.Bind("Separation", "SeparationLightMass", 100f,
                "Parts of this mass (in kg) or less keep stock's push speed, so small pieces still pop free. Parts between this and SeparationHeavyMass slide smoothly from one speed to the other.");

            if (!ConfigEnabled.Value)
            {
                Log.LogInfo("NewtonianPhysics is disabled via config.");
                return;
            }

            Main.EventSystem.AddHandler<GameStateChangedEvent>(OnGameStateChanged);

            // Per class rather than PatchAll(), so a patch whose target moved in a game update is
            // logged and skipped instead of aborting every patch after it.
            var harmony = new Harmony(PluginInfo.PLUGIN_GUID);
            foreach (var type in AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly))
            {
                if (!type.IsDefined(typeof(HarmonyPatch), inherit: false)) continue;
                try { harmony.CreateClassProcessor(type).Patch(); }
                catch (Exception ex) { Log.LogError($"Patch {type.Name} failed; that feature is disabled: {ex.GetBaseException().Message}"); }
            }
            PartSeparation.Install();
            SetUpConfigFileWatcher();
            Log.LogInfo("NewtonianPhysics loaded.");
        }

        private FileSystemWatcher? _configFileWatcher;
        // Plain bool, not a Unity Time-based timestamp - the watcher's Changed event fires on a
        // background thread, and Unity's Time API can only be touched from the main thread. Update()
        // (main thread) polls this flag and does its own short real-world delay via a frame counter
        // instead, both to marshal safely and to debounce multiple rapid Changed events from one save.
        private volatile bool _configReloadPending;
        private int _configReloadDebounceFramesLeft;
        // Write time of the .cfg right after the PHYSICS tab saved it, so the watcher can tell that
        // write apart from a hand edit and skip reloading values that are already live.
        private static DateTime sOwnWriteTimeUtc;

        // BepInEx's ConfigFile never reloads itself when the .cfg is hand-edited on disk - without
        // this, every tuning change required a full game restart to take effect. FileSystemWatcher is
        // OS-level file notification (no polling, no per-tick cost), so this is free at runtime except
        // for the rare moment an edit is actually saved. Kept alongside the PHYSICS options tab because
        // editing the file is quicker than the menu when trying many values in a row.
        private void SetUpConfigFileWatcher()
        {
            string directory = Path.GetDirectoryName(Config.ConfigFilePath)!;
            string fileName = Path.GetFileName(Config.ConfigFilePath);

            _configFileWatcher = new FileSystemWatcher(directory, fileName)
            {
                NotifyFilter = NotifyFilters.LastWrite,
                EnableRaisingEvents = true,
            };
            _configFileWatcher.Changed += OnConfigFileChangedOnDisk;
        }

        // Runs on a background thread (FileSystemWatcher's own thread) - must not touch any Unity API
        // (Time, GameObject, etc.) here, only plain .NET fields. Most editors trigger multiple Changed
        // events per save (e.g. one for the write, one for a metadata update); Update() below debounces
        // those into a single Reload() by restarting its own short frame-count delay every time this fires.
        private void OnConfigFileChangedOnDisk(object sender, FileSystemEventArgs e)
        {
            _configReloadPending = true;
        }

        // Called by the PHYSICS tab right after it saves the .cfg.
        internal static void NoteOwnConfigWrite()
        {
            try { sOwnWriteTimeUtc = File.GetLastWriteTimeUtc(Instance.Config.ConfigFilePath); }
            catch (Exception) { sOwnWriteTimeUtc = default; }
        }

        private void ReloadConfigFromDisk()
        {
            DateTime writeTime;
            try { writeTime = File.GetLastWriteTimeUtc(Config.ConfigFilePath); }
            catch (Exception) { writeTime = default; }
            if (writeTime != default && writeTime == sOwnWriteTimeUtc) return; // the tab's own save

            Config.Reload();
            Log.LogInfo("NewtonianPhysics: config file changed on disk, reloaded live.");
        }

        private void OnDestroy()
        {
            Main.EventSystem.RemoveHandler<GameStateChangedEvent>(OnGameStateChanged);
            _configFileWatcher?.Dispose();
        }

        private void OnGameStateChanged(GameStateChangedEvent ev)
        {
            // Deferred until here (not part of PatchAll() in Awake()) - see the comment on
            // DragTuning.HierarchyParent_ApplyChildData_Suppress for why patching this method
            // too early crashes HierarchyParent's static cctor.
            if (ev.GameState == GameSession.GameState.Gameplay)
                DragTuning.ApplyManually();
        }

        // Same short frame-count delay (not time-based) MagBoots uses, restarted every time
        // OnConfigFileChangedOnDisk fires - debounces the multiple near-simultaneous Changed events
        // most editors trigger per save into a single Config.Reload() once the file has actually settled.
        private const int ConfigReloadDebounceFrames = 15;

        private void Update()
        {
            if (_configReloadPending)
            {
                _configReloadPending = false;
                _configReloadDebounceFramesLeft = ConfigReloadDebounceFrames;
            }

            if (_configReloadDebounceFramesLeft > 0)
            {
                // Held while the Options menu has unsaved PHYSICS edits open, so a reload can't
                // overwrite them mid-edit; it runs once the menu closes.
                if (_configReloadDebounceFramesLeft > 1 || !EditSession.IsOpen)
                    _configReloadDebounceFramesLeft--;
                if (_configReloadDebounceFramesLeft == 0)
                    ReloadConfigFromDisk();
            }

            GateFXDebugTrigger.Tick();

            if (GameSession.CurrentGameState == GameSession.GameState.Gameplay)
                PartSeparation.Tick();
        }

        private void FixedUpdate()
        {
            if (GameSession.CurrentGameState != GameSession.GameState.Gameplay)
                return;

            RecoilTuning.ScalpelFixedUpdate();
        }
    }
}
