using System;
using System.IO;
using BBI.Unity.Game;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace TheExpanse
{
    // Changes to ships, for large custom ships:
    //   RoomPressure    makes each room's own pressurization / decompression time count, so big rooms take longer
    //   PartSeparation  on custom ships, heavy parts that overlap their neighbors come free gently instead of being thrown
    //   ShipRoll        on custom ghost ships, a haunting action of its own: the ship rolls slowly about its long axis
    //   NodeRadiation   on custom ghost ships, being near a node hurts, as radiation
    // (Centering ships in the bay and moving the jacks, which started here, now live in the BiggerBays mod; the Mars
    // planet, loading screen and menu pictures live in the Themes mod.)
    [BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
    public class Plugin : BaseUnityPlugin
    {
        internal static Plugin Instance = null!;
        internal static ManualLogSource Log = null!;

        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<bool> RoomPressureTimes = null!;
        internal static ConfigEntry<bool> ExtendPressureEffects = null!;
        internal static ConfigEntry<float> PressureEffectSeconds = null!;
        internal static ConfigEntry<bool> GentleSeparation = null!;
        internal static ConfigEntry<float> SeparationHeavyMass = null!, SeparationHeavySpeed = null!, SeparationLightMass = null!,
                                           SeparationLightSpeed = null!, SeparationSweepSeconds = null!;
        internal static ConfigEntry<bool> RollShip = null!;
        internal static ConfigEntry<float> RollDegreesPerSecond = null!;
        internal static ConfigEntry<float> RollSeconds = null!;
        internal static ConfigEntry<float> RollMinInterval = null!;
        internal static ConfigEntry<float> RollMaxInterval = null!;
        internal static ConfigEntry<float> RollStartShare = null!;
        internal static ConfigEntry<float> RollFrequencyRamp = null!;
        internal static ConfigEntry<float> RollSpeedRamp = null!;
        internal static ConfigEntry<bool> HauntStockShips = null!;
        internal static ConfigEntry<bool> LightFlicker = null!;
        internal static ConfigEntry<bool> LightBlackout = null!;
        internal static ConfigEntry<float> LightMinInterval = null!;
        internal static ConfigEntry<float> LightMaxInterval = null!;
        internal static ConfigEntry<float> LightFrequencyRamp = null!;
        internal static ConfigEntry<float> LightRoomRadius = null!;
        internal static ConfigEntry<float> FlickerSeconds = null!;
        internal static ConfigEntry<float> BlackoutMinSeconds = null!;
        internal static ConfigEntry<float> BlackoutMaxSeconds = null!;
        internal static ConfigEntry<bool> HelmetFlicker = null!;
        internal static ConfigEntry<float> HelmetFlickerRadius = null!;
        internal static ConfigEntry<bool> RemoveGrowthAfterLastNode = null!;
        internal static ConfigEntry<bool> NodeRadiation = null!;
        internal static ConfigEntry<bool> TestTools = null!;
        internal static ConfigEntry<bool> QuickSit = null!;
        internal static ConfigEntry<KeyboardShortcut> QuickSitKey = null!;
        internal static ConfigEntry<KeyboardShortcut> KillHalfNodesKey = null!;
        internal static ConfigEntry<KeyboardShortcut> PhysicsCostTestKey = null!;
        internal static ConfigEntry<float> NodeRadiationDamage = null!;
        internal static ConfigEntry<float> NodeRadiationRadius = null!;
        internal static ConfigEntry<float> NodeRadiationFalloff = null!;
        internal static ConfigEntry<bool> ReactorControl = null!;
        internal static ConfigEntry<float> ReactorBallSize = null!;
        internal static ConfigEntry<float> ReactorBallDepth = null!;
        internal static ConfigEntry<float> ReactorPulseSeconds = null!;
        internal static ConfigEntry<float> ReactorBrightness = null!;
        internal static ConfigEntry<float> ReactorLightLumens = null!;
        internal static ConfigEntry<float> ReactorRadiationRadius = null!;
        internal static ConfigEntry<float> ReactorRadiationDamage = null!;
        internal static ConfigEntry<float> ReactorHeatRadius = null!;
        internal static ConfigEntry<float> ReactorUnstableAt = null!;
        internal static ConfigEntry<float> ReactorPartDamage = null!;
        internal static ConfigEntry<float> ReactorShipDamage = null!;
        internal static ConfigEntry<bool> ReactorPlayerDamage = null!;
        internal static ConfigEntry<bool> ReactorHandleTiming = null!;
        internal static ConfigEntry<bool> ReactorHaptics = null!;
        internal static ConfigEntry<bool> ReactorModeBalance = null!;
        internal static ConfigEntry<bool> ReactorModeMemorize = null!;
        internal static ConfigEntry<bool> ReactorModeResonance = null!;
        internal static ConfigEntry<float> ReactorResonanceOffset = null!;
        internal static ConfigEntry<float> ReactorResonanceSpread = null!;
        internal static ConfigEntry<string> ReactorTerminals = null!;
        internal static ConfigEntry<string> ReactorScreenDorsal = null!;
        internal static ConfigEntry<float> ReactorScreenBrightness = null!;
        internal static ConfigEntry<bool> ReactorResonanceHint = null!;
        internal static ConfigEntry<string> ReactorScreenPosition = null!;
        internal static ConfigEntry<string> ReactorScreenRotation = null!;
        internal static ConfigEntry<string> ReactorScreenSize = null!;
        internal static ConfigEntry<float> ReactorMeltdownAt = null!;
        internal static ConfigEntry<bool> ReactorEscalation = null!;
        internal static ConfigEntry<float> ReactorEscalateSeconds = null!;
        internal static ConfigEntry<bool> ReactorSounds = null!;
        internal static ConfigEntry<string> ReactorHumSound = null!;
        internal static ConfigEntry<string> ReactorWarningSound = null!;
        internal static ConfigEntry<float> ReactorSoundNear = null!;
        internal static ConfigEntry<float> ReactorSoundFar = null!;
        internal static ConfigEntry<float> ReactorMeltdownSeconds = null!;
        internal static ConfigEntry<bool> ReactorMeltdown = null!;
        internal static ConfigEntry<KeyboardShortcut> ReactorRightKey = null!;
        internal static ConfigEntry<KeyboardShortcut> ReactorWrongKey = null!;
        internal static ConfigEntry<bool> TowingKeepInBay = null!;
        internal static ConfigEntry<bool> DrivePlume = null!;
        internal static ConfigEntry<string> PlumeAt = null!;
        internal static ConfigEntry<float> PlumeLength = null!;
        internal static ConfigEntry<float> PlumeMouthDiameter = null!;
        internal static ConfigEntry<float> PlumeSpread = null!;
        internal static ConfigEntry<float> PlumeBrightness = null!;
        internal static ConfigEntry<UnityEngine.Color> PlumeColor = null!;
        internal static ConfigEntry<float> PlumeTurbulence = null!;
        internal static ConfigEntry<float> PlumeFlowSpeed = null!;
        internal static ConfigEntry<float> PlumeSheath = null!;
        internal static ConfigEntry<float> PlumeCore = null!;
        internal static ConfigEntry<float> PlumeCoreDiameter = null!;
        internal static ConfigEntry<int> PlumeShockDiamonds = null!;
        internal static ConfigEntry<float> PlumeStreak = null!;
        internal static ConfigEntry<float> PlumeLightLumens = null!;
        internal static ConfigEntry<float> PlumeTestThrottle = null!;
        internal static ConfigEntry<bool> FlightControl = null!;
        internal static ConfigEntry<bool> FlightHints = null!;
        internal static ConfigEntry<float> FlightSitDistance = null!;
        internal static ConfigEntry<UnityEngine.Vector3> FlightSeatOffset = null!;
        internal static ConfigEntry<float> FlightSeatYaw = null!;
        internal static ConfigEntry<float> FlightCameraDistance = null!;
        internal static ConfigEntry<float> FlightDriveAcceleration = null!;
        internal static ConfigEntry<bool> FlightRequireWorkingShip = null!;
        internal static ConfigEntry<float> FlightThrusterAcceleration = null!;
        internal static ConfigEntry<float> FlightTurnAcceleration = null!;
        internal static ConfigEntry<float> FlightMaxTurnRate = null!;
        internal static ConfigEntry<float> FlightMouseSensitivity = null!;
        internal static ConfigEntry<bool> FlightFreeJacks = null!;
        internal static ConfigEntry<float> FlightAboardPull = null!;
        internal static ConfigEntry<float> FlightStandHeight = null!;
        internal static ConfigEntry<bool> FlightOutsideFog = null!;
        internal static ConfigEntry<bool> FlightSetupMode = null!;
        internal static ConfigEntry<KeyboardShortcut> SetupRcsKey = null!, SetupDriveKey = null!, SetupSeatKey = null!, SetupRemoveKey = null!, SetupPdcKey = null!;
        internal static ConfigEntry<float> FlightParkingSphere = null!;
        internal static ConfigEntry<float> FlightMasterJackMass = null!;
        internal static ConfigEntry<float> FlightLightJackMass = null!;
        internal static ConfigEntry<bool> WeaponsEnabled = null!, WeaponsPdcAimAssist = null!;
        internal static ConfigEntry<MineRepulsionMode> DemoChargeRepulsion = null!;
        internal static ConfigEntry<float> WeaponsAimSpeed = null!, WeaponsPdcSlewRate = null!, WeaponsPdcRange = null!;
        internal static ConfigEntry<float> WeaponsPdcRate = null!, WeaponsPdcMuzzleSpeed = null!, WeaponsPdcHeatPerRound = null!;
        internal static ConfigEntry<float> WeaponsPdcOverheatSeconds = null!, WeaponsPdcWarnSeconds = null!, WeaponsPdcCooldown = null!, WeaponsPdcOverheatCooldown = null!;
        internal static ConfigEntry<float> WeaponsRailGunCharge = null!, WeaponsRailGunCooldown = null!, WeaponsRailGunRange = null!, WeaponsRailGunHeat = null!,
            WeaponsRailGunPush = null!, WeaponsRailGunGlowSize = null!, WeaponsRailGunBeamSeconds = null!, WeaponsRailGunBlastSize = null!, WeaponsRailGunBeamDelay = null!, WeaponsRailGunBlastSpeed = null!, WeaponsRailGunRecoil = null!;
        internal static ConfigEntry<string> WeaponsRailGunBlastAxis = null!;
        internal static ConfigEntry<int> WeaponsRailGunPierce = null!, WeaponsRailGunSlugs = null!;
        internal static ConfigEntry<float> WeaponsTorpedoRange = null!, WeaponsTorpedoAcceleration = null!, WeaponsTorpedoSpeed = null!,
            WeaponsTorpedoLife = null!, WeaponsTorpedoBlast = null!, WeaponsTorpedoHeat = null!, WeaponsTorpedoHatchAngle = null!;
        internal static ConfigEntry<bool> WeaponsTorpedoShowHinges = null!;
        internal static ConfigEntry<bool> StationDamageEnabled = null!;
        internal static ConfigEntry<float> StationHealth = null!, StationPdcDamage = null!, StationTorpedoDamage = null!,
            StationTorpedoRadius = null!, StationDriftSpeed = null!;
        internal static ConfigEntry<int> StationShatterCuts = null!, StationLootMax = null!;
        internal static ConfigEntry<bool> StationLoot = null!;
        internal static ConfigEntry<float> StationLootChance = null!, StationCarveSize = null!;
        internal static ConfigEntry<bool> StationLootCopies = null!, StationScannerMarkers = null!;
        internal static ConfigEntry<string> StationExtraTargets = null!;
        internal static ConfigEntry<bool> EnemiesEnabled = null!;
        internal static ConfigEntry<float> EnemyRange = null!, EnemyCloseRange = null!, EnemySuitCloseRange = null!, EnemyStationStandoff = null!, EnemyStationSpacing = null!, EnemyThreatSeconds = null!, EnemyBurstSeconds = null!, EnemyHoldSeconds = null!, EnemySize = null!, EnemyTurnRate = null!, EnemyScatter = null!, EnemyScatterMax = null!, EnemyScatterSpeed = null!, EnemyPlayerDamage = null!, EnemyFireRate = null!, EnemyPartDamage = null!, EnemyHullHits = null!, EnemySafeRadius = null!, EnemyArmDistance = null!, EnemyAmbushDistance = null!;
        internal static ConfigEntry<bool> EnemySafeZone = null!, EnemyPlayerDamageOn = null!, EnemyFireOnPlayer = null!, EnemySalvageAmbush = null!, EnemySignalHint = null!;
        internal static ConfigEntry<float> EnemySignalError = null!;
        internal static ConfigEntry<int> EnemyAmbushTurrets = null!, EnemyAmbushStart = null!;
        internal static ConfigEntry<float> EnemyAmbushEscalate = null!;
        internal static ConfigEntry<int> EnemyStationTurrets = null!, EnemyPolarisTurrets = null!, EnemyShipTurrets = null!;
        internal static ConfigEntry<float> EnemyMinShipSize = null!, EnemyTorpedoDelay = null!, EnemyShipLag = null!, EnemyTorpedoLag = null!;
        internal static ConfigEntry<string> WeaponsTorpedoHatchPin = null!;
        internal static ConfigEntry<bool> SpaceLimits = null!;
        internal static ConfigEntry<float> SpaceWorkAreaMultiplier = null!;
        internal static ConfigEntry<bool> SpaceFlatEarthMode = null!;
        internal static ConfigEntry<bool> SpaceFixedPlanets = null!;
        internal static ConfigEntry<bool> SpaceAnglePinning = null!;
        internal static ConfigEntry<float> SpaceTriggerDistance = null!;
        internal static ConfigEntry<bool> SpaceDebugPrint = null!;
        internal static ConfigEntry<bool> SpaceDust = null!;
        internal static ConfigEntry<bool> Towing = null!, TowingLog = null!, CareerTowing = null!;
        internal static ConfigEntry<KeyboardShortcut> TowingKey = null!;
        internal static ConfigEntry<InControl.InputControlType> TowingPadButton = null!, CareerTowingPadButton = null!;
        internal static ConfigEntry<float> TowingShipDistance = null!, TowingTruckGap = null!, TowingTruckAbove = null!, TowingTruckScale = null!, TowingTruckYaw = null!,
            TowingUiOffsetY = null!, TowingSitDistance = null!;
        internal static ConfigEntry<UnityEngine.Vector3> TowingTruckOffset = null!, TowingSeatPoint = null!;
        internal static ConfigEntry<UnityEngine.Vector3> TowingWorkView = null!;
        internal static ConfigEntry<float> TowingWorkPitch = null!;
        internal static ConfigEntry<UnityEngine.Vector3> TowingGrappleView = null!;
        internal static ConfigEntry<float> TowingGrapplePitch = null!, TowingLegSpread = null!, TowingLegAft = null!, TowingLegMaxAngle = null!, TowingLegDown = null!, TowingGrapplerSplay = null!, TowingToolInset = null!, TowingGrappleReticleScale = null!, TowingGrappleDamping = null!;
        internal static ConfigEntry<bool> TowingLights = null!;
        internal static ConfigEntry<float> TowingHeadlightLumens = null!, TowingFloodLumens = null!, TowingArmSpeed = null!, TowingArmMaxAngle = null!, TowingToolScale = null!, TowingToolFit = null!, TowingLampScale = null!,
            TowingCutterRange = null!,
            TowingGrappleRange = null!, TowingGrappleLimit = null!, TowingSectionMin = null!, TowingTruckMass = null!;

        const float HauntingSeconds = 0.5f;
        static float sHauntingDue;

        private FileSystemWatcher? _watcher;
        static volatile bool sSettingsFileChanged;
        internal static DateTime OwnWriteTimeUtc;          // when the EXPANSE options page last saved the file
        static float sSettingsFileChangedAt;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            Enabled = Config.Bind("General", "Enabled", true, "Enable or disable TheExpanse.");

            RoomPressureTimes = Config.Bind("Rooms", "UsePressureTimes", true,
                "Make each room's own Pressurization Time and Decompression Time count. The game ignores them and changes every room's " +
                "pressure in the same few seconds; with this on, a room whose time is set longer than the game's takes that long. Connected " +
                "rooms change together and take the longest time among them. Rooms at or below the game's own time, and hull breaches, " +
                "behave as stock.");
            ExtendPressureEffects = Config.Bind("Rooms", "ExtendPressureEffects", true,
                "With UsePressureTimes on: keep an atmosphere regulator's hiss and vent effect going for as long as a slowed pressure " +
                "change lasts. They are a fixed few seconds long, so they are started again at even intervals until the change ends. " +
                "The spoken line is not repeated. Off: they play once and stop early, as they do without this setting.");
            PressureEffectSeconds = Config.Bind("Rooms", "PressureEffectSeconds", 2f,
                "With ExtendPressureEffects on: how many seconds one play of the regulator's hiss and vent effect covers. They are started " +
                "again no further apart than this. Lower it if you notice pauses between repeats; raise it if they pile up on each other.");

            GentleSeparation = Config.Bind("Parts", "GentleSeparation", true,
                "On custom ships, stop heavy parts being thrown when they are cut or yanked free. Parts collide as the convex shape " +
                "around their mesh, so on many custom ships neighboring parts overlap, and the game pushes overlapping parts apart at " +
                "up to 10 m/s the moment they separate. With this on, that push is limited by mass: parts of 5 tonnes or more are " +
                "eased apart at 0.3 m/s, parts up to 100 kg keep the game's speed, and parts in between fall on a smooth slide. The " +
                "grapple, tethers, explosions and decompression are not changed. The game's own ships are left alone.");
            SeparationHeavyMass = Config.Bind("Parts", "SeparationHeavyMass", 5000f, new ConfigDescription(
                "With GentleSeparation on: parts of this mass (kg) or more are pushed apart at SeparationHeavySpeed.",
                new AcceptableValueRange<float>(1f, 1000000f)));
            SeparationHeavySpeed = Config.Bind("Parts", "SeparationHeavySpeed", 0.3f, new ConfigDescription(
                "With GentleSeparation on: the most speed (m/s) at which heavy parts are pushed apart. Also what every newly freed " +
                "part starts with, until the next pass (a few times a second) sets it from its mass. Lower is gentler.",
                new AcceptableValueRange<float>(0.01f, 10f)));
            SeparationLightMass = Config.Bind("Parts", "SeparationLightMass", 100f, new ConfigDescription(
                "With GentleSeparation on: parts of this mass (kg) or less are pushed apart at SeparationLightSpeed. Parts between " +
                "this and SeparationHeavyMass fall on a smooth slide (log scale) between the two speeds.",
                new AcceptableValueRange<float>(0.01f, 1000000f)));
            SeparationLightSpeed = Config.Bind("Parts", "SeparationLightSpeed", 0f, new ConfigDescription(
                "With GentleSeparation on: the most speed (m/s) at which light parts are pushed apart. 0 means the game's own (10 m/s).",
                new AcceptableValueRange<float>(0f, 100f)));
            SeparationSweepSeconds = Config.Bind("Parts", "SeparationSweepSeconds", 0.25f, new ConfigDescription(
                "With GentleSeparation on: how often (seconds) every part's limit is set again from its mass. Lower follows newly " +
                "freed parts sooner but costs more.",
                new AcceptableValueRange<float>(0.02f, 5f)));

            HauntStockShips = Config.Bind("Haunting", "HauntStockShips", false,
                "Also add this mod's haunting (ship roll, haunted lights, helmet flicker, node radiation, growth removal) to the " +
                "game's own ghost ships. Off: only custom ghost ships get it. The game's own haunting is not changed either way.");
            RollShip = Config.Bind("Haunting", "RollShip", true,
                "On custom ghost ships, add a haunting action to the game's own three (doors, room pressure, electricity): now and " +
                "then the ship rolls slowly about its long axis, pushing loose parts and you with it. It stops for good when the last " +
                "node is destroyed. The game's own haunting is not changed.");
            RollDegreesPerSecond = Config.Bind("Haunting", "RollDegreesPerSecond", 2f,
                "How fast the ship turns during a roll, in degrees per second. The speed eases in and out over 3 seconds.");
            RollSeconds = Config.Bind("Haunting", "RollSeconds", 20f,
                "How long one roll lasts, in seconds. Speed times this is roughly how far the ship turns each time.");
            RollMinInterval = Config.Bind("Haunting", "RollMinInterval", 180f,
                "The shortest wait between rolls, in seconds. Each wait is a random time between this and RollMaxInterval.");
            RollMaxInterval = Config.Bind("Haunting", "RollMaxInterval", 480f,
                "The longest wait between rolls, in seconds.");
            RollStartShare = Config.Bind("Haunting", "RollStartShare", 1f,
                new ConfigDescription("Rolls happen while the share of nodes left is at or below this. 1: from the start of the shift. " +
                "0.5: only once half the nodes are destroyed, like the game's own haunting, which grows as nodes are lost.",
                new AcceptableValueRange<float>(0f, 1f)));

            RollFrequencyRamp = Config.Bind("Haunting", "RollFrequencyRamp", 3f,
                "Rolls come more often as nodes are destroyed: with the last node left, the waits are this many times shorter than " +
                "RollMinInterval and RollMaxInterval, and in between they shorten evenly with the share of nodes destroyed. 1: no change.");
            RollSpeedRamp = Config.Bind("Haunting", "RollSpeedRamp", 5f,
                "Rolls get faster as nodes are destroyed: with the last node left, the ship turns this many times faster than " +
                "RollDegreesPerSecond, so each roll turns further. In between the speed rises evenly. 1: no change.");

            LightFlicker = Config.Bind("Haunting", "LightFlicker", true,
                "On custom ghost ships, another haunting action: now and then the lights around one spot of the ship flicker for a " +
                "few seconds. Shares its timer with LightBlackout; with both on, each time is one or the other at random.");
            LightBlackout = Config.Bind("Haunting", "LightBlackout", true,
                "On custom ghost ships, another haunting action: now and then the lights around one spot of the ship go dark for a " +
                "while, stuttering as they go and as they come back.");
            LightMinInterval = Config.Bind("Haunting", "LightMinInterval", 60f,
                "The shortest wait between light hauntings, in seconds. Each wait is a random time between this and LightMaxInterval.");
            LightMaxInterval = Config.Bind("Haunting", "LightMaxInterval", 180f,
                "The longest wait between light hauntings, in seconds.");
            LightFrequencyRamp = Config.Bind("Haunting", "LightFrequencyRamp", 3f,
                "Light hauntings come more often as nodes are destroyed: with the last node left, the waits are this many times " +
                "shorter. 1: no change.");
            LightRoomRadius = Config.Bind("Haunting", "LightRoomRadius", 12f,
                "How far around the chosen spot lights are affected, in meters. About one room at the default.");
            FlickerSeconds = Config.Bind("Haunting", "FlickerSeconds", 4f,
                "How long a flicker lasts, in seconds.");
            BlackoutMinSeconds = Config.Bind("Haunting", "BlackoutMinSeconds", 10f,
                "The shortest blackout, in seconds. Each lasts a random time between this and BlackoutMaxSeconds.");
            BlackoutMaxSeconds = Config.Bind("Haunting", "BlackoutMaxSeconds", 30f,
                "The longest blackout, in seconds.");
            HelmetFlicker = Config.Bind("Haunting", "HelmetFlicker", true,
                "On custom ghost ships, the helmet light stutters near a node, more often and for longer the closer you get. Only " +
                "while it is switched on.");
            HelmetFlickerRadius = Config.Bind("Haunting", "HelmetFlickerRadius", 10f,
                "How close to a node the helmet light starts to stutter, in meters.");

            RemoveGrowthAfterLastNode = Config.Bind("Haunting", "RemoveGrowthAfterLastNode", true,
                "On custom ghost ships, the growth painted across the hull, walls and floors disappears when the last node is " +
                "destroyed, and stays gone if the ship is loaded from a save with no nodes left.");

            NodeRadiation = Config.Bind("Haunting", "NodeRadiation", true,
                "On custom ghost ships, being near a node damages your health as radiation. Radiation resistance counts. A node that is " +
                "destroyed stops radiating.");
            NodeRadiationDamage = Config.Bind("Haunting", "NodeRadiationDamage", 3f,
                "Health lost per second right at a node, as a percentage of full health. The doses of several nodes add up.");
            NodeRadiationRadius = Config.Bind("Haunting", "NodeRadiationRadius", 6f,
                "How far from a node its radiation reaches, in meters.");
            NodeRadiationFalloff = Config.Bind("Haunting", "NodeRadiationFalloff", 1f,
                "How the dose drops with distance inside the radius. 0: the same dose everywhere inside, which is how the game's own " +
                "radiation works. 1: falls evenly to nothing at the edge. 2 or more: strong close to the node, weak further out.");

            ReactorControl = Config.Bind("Reactor", "ReactorControl", true,
                "The MCRN Corvette is driven by a Solomon Epstein torch drive. Its core, a ball of fusion plasma, burns in the reactor " +
                "chamber, held in a magnetic bottle by the eight plasma injectors around it. Each injector pushes on the core; " +
                "disconnecting one leaves a gap, and the core drifts " +
                "toward it and pulses faster and larger. Disconnect them in balanced order, like the nuts on a car wheel (opposite " +
                "sides, then the pair in between): one gap at a time is safe, but two gaps side by side make the plasma unstable, " +
                "and it burns what it touches. With all eight disconnected it fades out. Off: the reactor is cold, with no core, no " +
                "light and nothing to shut down (\"Live Reactor\" in the options page).");
            ReactorBallSize = Config.Bind("Reactor", "BallSize", 2f,
                "Diameter of the core when it is in balance, in meters. It grows as the balance goes off.");
            ReactorBallDepth = Config.Bind("Reactor", "BallDepth", 3f,
                "Only used if the ship's reactor fire marker is not found: how far below the ring of injectors the ball sits, in meters.");
            ReactorPulseSeconds = Config.Bind("Reactor", "PulseSeconds", 1.5f,
                "How long one pulse (beat) of the core takes, in seconds; steady whatever the balance. The core swells to twice its " +
                "size and back, and is smaller as fewer injectors feed it. The handle lights step on these beats.");
            if (UnityEngine.Mathf.Approximately(ReactorPulseSeconds.Value, 4f)) ReactorPulseSeconds.Value = (float)ReactorPulseSeconds.DefaultValue;   // the old default
            ReactorBrightness = Config.Bind("Reactor", "Brightness", 10f,
                "How bright the plain stand-in ball glows, drawn only if the game's fire effect cannot be loaded.");
            ReactorLightLumens = Config.Bind("Reactor", "LightLumens", 30000f,
                "How much light the plasma casts on the chamber, in lumens.");
            ReactorRadiationRadius = Config.Bind("Reactor", "RadiationRadius", 4f,
                "How far the plasma's radiation reaches from the ball's surface, in meters. The dose falls evenly to nothing at the edge. " +
                "Radiation resistance counts.");
            ReactorRadiationDamage = Config.Bind("Reactor", "RadiationDamage", 4f,
                "Health lost per second at the ball's surface, as a percentage of full health.");
            ReactorHeatRadius = Config.Bind("Reactor", "HeatRadius", 0.5f,
                "Coming this close to the ball's surface, in meters, sets you on fire.");
            ReactorUnstableAt = Config.Bind("Reactor", "UnstableAt", 1.05f,
                "Imbalance (in injectors' worth) above which the plasma is unstable (level 2): a fire cloud wraps it (harmless). " +
                "1.05 lets any single gap, and any slightly off opposite pair (0.77), through safely.");
            ReactorPlayerDamage = Config.Bind("Reactor", "PlayerDamage", true,
                "The core hurts you: its radiation, its fire if you touch it, a flashback from a badly timed injector release, the " +
                "level 3 donut flare (heat) and its detonation. Off: it never hurts you, though a detonation still throws you.");
            ReactorHandleTiming = Config.Bind("Reactor", "PlasmaInjectorReleaseTiming", true,
                "Like the game's breakers: three lights on each injector's handle console light red one by one on the core's beats " +
                "and go dark again; the dark moment narrows as the core gets more unstable. Pull the handle while they are dark and it lets go safely; pull it at any " +
                "other moment and the plasma flashes back along it and sets you on fire (with PlayerDamage on). Cutting the " +
                "purple pipe instead is not timed. Off: no lights, and a handle can be pulled at any time.");
            ReactorShipDamage = Config.Bind("Reactor", "ShipDamage", 100f,
                new ConfigDescription("How hard the core hits the ship, in percent: the level 3 donut flare destroys the eight " +
                "injectors, and when the reactor above the core explodes or is pulled while the plasma burns, the core detonates " +
                "with twice the reactor's own reach (200: four times). 0: the donut destroys nothing, the reactor never melts down " +
                "and the core goes out without a blast. What it does to you is PlayerDamage.", new AcceptableValueRange<float>(0f, 200f)));
            ReactorPartDamage = Config.Bind("Reactor", "PartDamage", 4f,
                "Only if the reactor has no explosion settings of its own (the fallback blast): integrity an injector loses from it, at ShipDamage 100.");
            ReactorMeltdown = Config.Bind("Reactor", "Meltdown", true,
                "After the level 3 donut flare, start the game's own meltdown of the reactor above the core (losing the injectors " +
                "does not start it by itself); when that reactor explodes, the core detonates with it. Off, or ShipDamage 0: no " +
                "meltdown. The donut flare itself comes either way.");
            ReactorMeltdownAt = Config.Bind("Reactor", "MeltdownAt", 2.4f,
                "Imbalance (in injectors' worth) that counts toward a meltdown. Three gaps side by side are 2.41.");
            ReactorMeltdownSeconds = Config.Bind("Reactor", "MeltdownSeconds", 5f,
                "How long the plasma can stay at level 3 (MeltdownAt or more) before the donut flare, in seconds; the warning beep " +
                "races in the last 5.");
            if (UnityEngine.Mathf.Approximately(ReactorMeltdownSeconds.Value, 10f)) ReactorMeltdownSeconds.Value = 5f;   // the old default

            ReactorEscalation = Config.Bind("Reactor", "Escalation", true,
                "Plasma left off balance gets worse by itself: every EscalateSeconds it goes up a level (level 3 starts the donut " +
                "flare countdown). A disconnect that evens the balance out restarts the wait and takes a level off; a wrong one " +
                "leaves the clock running. Back in balance it is all gone. Off: only the injectors (and mistakes) decide the level.");
            ReactorEscalateSeconds = Config.Bind("Reactor", "EscalateSeconds", 45f,
                "With Escalation on: how long a problem can be left before the core goes up a level, in seconds.");
            if (UnityEngine.Mathf.Approximately(ReactorEscalateSeconds.Value, 30f)) ReactorEscalateSeconds.Value = 45f;   // the old default

            ReactorModeBalance = Config.Bind("Reactor", "ModeBalance", true,
                "Shutdown mode Balance: no set order; keep the plasma balanced. Each ship picks one of the modes switched on, at random.");
            ReactorModeMemorize = Config.Bind("Reactor", "ModeMemorize", true,
                "Shutdown mode Memorize: two engineering deck terminals flash the order to disconnect the injectors in.");
            ReactorModeResonance = Config.Bind("Reactor", "ModeResonance", true,
                "Shutdown mode Resonance: the handle lights of the injector to release next tick exactly on the core's beat; the others tick off it.");
            ReactorResonanceOffset = Config.Bind("Reactor", "ResonanceOffset", 0.5f,
                "Resonance: how far off the beat the other injectors' lights tick, in beats (0.5: half way between beats, the easiest " +
                "to tell; smaller is harder).");
            ReactorResonanceSpread = Config.Bind("Reactor", "ResonanceSpread", 0.12f,
                "Resonance: how much the other injectors' offsets differ from one another, in beats, either side of ResonanceOffset " +
                "(none ticks closer than 0.2 beat to the beat itself).");
            ReactorTerminals = Config.Bind("Reactor", "Terminals", "",
                "Which nav terminals show the shutdown screen: their numbers from the log line '[Reactor] nav terminals near the " +
                "core', comma separated (e.g. 0,2). Empty: any two of the four nearest, at random per ship.");
            if (ReactorTerminals.Value.Contains("PRF_")) ReactorTerminals.Value = "";
            ReactorScreenDorsal = Config.Bind("Reactor", "ScreenDorsal", "+Z",
                "Which of the ship's own axes is dorsal (up) on the shutdown screen's diagram: +X, -X, +Y, -Y, +Z or -Z. Change it if " +
                "DRSL / VNTR / PORT / STBD do not match the ship.");
            ReactorScreenBrightness = Config.Bind("Reactor", "ScreenBrightness", 1.5f,
                "How bright the shutdown screen is.");
            if (UnityEngine.Mathf.Approximately(ReactorScreenBrightness.Value, 4f)) ReactorScreenBrightness.Value = 1.5f;
            ReactorScreenPosition = Config.Bind("Reactor", "ScreenPosition", "",
                "Debug: where the shutdown screen sits on its terminal, in the terminal's own space, meters, as x,y,z. Empty: on " +
                "the terminal's front face, measured from its mesh. Re-read live from the settings file.");
            ReactorScreenRotation = Config.Bind("Reactor", "ScreenRotation", "",
                "Debug: the shutdown screen's turn on its terminal, degrees, as x,y,z. Empty: flush on the measured face.");
            if (ReactorScreenRotation.Value.Replace(" ", "") == "0,0,0" || ReactorScreenRotation.Value.Replace(" ", "") == "0,-90,0") ReactorScreenRotation.Value = "";
            ReactorScreenSize = Config.Bind("Reactor", "ScreenSize", "",
                "Debug: the shutdown screen's width and height, meters, as w,h. Empty: the measured face's.");
            if (ReactorScreenSize.Value.Replace(" ", "") == "0.45,0.7" || ReactorScreenSize.Value.Replace(" ", "") == "0.42,0.68") ReactorScreenSize.Value = "";
            ReactorResonanceHint = Config.Bind("Reactor", "ResonanceRingHint", false,
                "Resonance: the screen also rings the injector to release next. Off: find it by its pulse alone.");
            ReactorHaptics = Config.Bind("Reactor", "Haptics", true,
                "A controller rumbles with each pulse of the core while you are near it (stronger off balance, and while you hold " +
                "the reactor), following the game's own vibration setting.");
            ReactorSounds = Config.Bind("Reactor", "Sounds", true,
                "The reactor makes sounds, from the core: a hum, and a warning beep while unstable.");
            ReactorHumSound = Config.Bind("Reactor", "HumSound", "sfx_env_powerGenerator",
                "The game sound (Wwise event name) the reactor hums with. It loops.");
            ReactorWarningSound = Config.Bind("Reactor", "WarningSound", "sfx_hud_alert_shift_countdown",
                "The game sound played once a second while the plasma is unstable, and faster and faster in the last 5 seconds " +
                "before it goes up a level by itself or melts down. A helmet (sfx_hud_...) sound is heard clearly in vacuum too; " +
                "a sound from the ship itself is muffled there, as the game muffles all of them.");
            // The first choice, a beep from the ship's own breakers, was barely heard in the vacuum of the reactor room.
            if (ReactorWarningSound.Value == "sfx_powerGenerator_breaker_beep_unsafe") ReactorWarningSound.Value = (string)ReactorWarningSound.DefaultValue;
            ReactorSoundNear = Config.Bind("Reactor", "SoundNear", 8f,
                "Within this many meters of the ball the reactor is heard at full volume.");
            ReactorSoundFar = Config.Bind("Reactor", "SoundFar", 18f,
                "At this many meters from the ball the reactor can no longer be heard.");

            DrivePlume = Config.Bind("Drive", "DrivePlume", false,
                "A test burn: the drive plume burns all the time at TestThrottle, without flying. In flight the plume follows the " +
                "throttle whatever this is set to.");
            PlumeAt = Config.Bind("Drive", "PlumeAt", "Bell",
                new ConfigDescription("Where the plume burns. Bell: out of the mouth of the ship's engine bell (its EngineNozzle parts if the " +
                    "bell is gone). MasterJack: a test spot 15 m above the bay's Master Jack, pointing up.",
                    new AcceptableValueList<string>("Bell", "MasterJack")));
            PlumeLength = Config.Bind("Drive", "Length", 75f,
                "How far the plume reaches from the engine bell at full throttle, in meters. Lower throttle shortens it in proportion.");
            PlumeTestThrottle = Config.Bind("Drive", "TestThrottle", 0.25f,
                "With DrivePlume on and the ship not flying: the throttle the test burn shows, 0.01 to 1.");
            PlumeMouthDiameter = Config.Bind("Drive", "MouthDiameter", 0f,
                "How wide the base plume is where it leaves the engine bell, in meters. 0: as wide as the bell's mouth, measured on the ship " +
                "(also at the test spot; 5 m there until the bell is found).");
            PlumeSpread = Config.Bind("Drive", "Spread", 1.4f,
                "How much wider the plume gets downstream: its widest, as a multiple of MouthDiameter. 1 keeps it a straight beam.");
            PlumeBrightness = Config.Bind("Drive", "Brightness", 1f,
                "How bright the whole plume glows. Core and Sheath set the two parts against each other.");
            PlumeColor = Config.Bind("Drive", "Color", new UnityEngine.Color(0.12f, 0.35f, 1f, 1f),
                "The color of the base plume; the core burns toward white. Keep red and green low or it washes out to white. The mouth glow takes a new color on the next level load.");
            PlumeTurbulence = Config.Bind("Drive", "Turbulence", 0.6f,
                "How much the sheath billows, 0 to 1. 0: smooth.");
            PlumeSheath = Config.Bind("Drive", "Sheath", 0.6f,
                "How bright the base plume is: the blue glow filling the bell's mouth around the core. Above about 1 it washes out to " +
                "white. 0: core only.");
            PlumeCore = Config.Bind("Drive", "Core", 4f,
                "How bright the white-hot core down the middle of the plume is, and its shock diamonds and the glow at the nozzle.");
            PlumeCoreDiameter = Config.Bind("Drive", "CoreDiameter", 3f,
                "How wide the white-hot core is at the bell, in meters.");
            PlumeFlowSpeed = Config.Bind("Drive", "FlowSpeed", 300f,
                "How fast the billows run down the plume at full throttle, in meters per second. Lower throttle slows them in proportion.");
            PlumeShockDiamonds = Config.Bind("Drive", "ShockDiamonds", 4,
                "How many bright shock diamonds sit in the core near the nozzle, 0 to 12.");
            PlumeStreak = Config.Bind("Drive", "Streak", 1f,
                "How bright the thin horizontal flare streak through the nozzle glow is. 0: none.");
            PlumeLightLumens = Config.Bind("Drive", "LightLumens", 150000f,
                "How much light the plume casts on the nozzle and the hull, in lumens.");

            FlightControl = Config.Bind("Flight", "FlightControl", true,
                "Fly the ship: near any command chair, press Interact to sit at the controls, and Interact again to get up. " +
                "V (RB) switches between the outside, nose and seat views; hold the right mouse button or the Back button " +
                "to look around and zoom. The controls are in the README.");
            FlightHints = Config.Bind("Flight", "KeyHints", true,
                "While flying, show which key or button does what for the current mode, in the suit HUD's own prompt style, bottom left.");
            FlightSitDistance = Config.Bind("Flight", "SitDistance", 2.5f,
                "How close to a command chair you have to be to sit in it, in meters.");
            FlightSeatOffset = Config.Bind("Flight", "SeatOffset", new UnityEngine.Vector3(0f, 0.9f, 0f),
                "Where you sit, from the chair's origin, in the chair's own axes (x right, y up, z forward), in meters.");
            FlightSeatYaw = Config.Bind("Flight", "SeatYaw", 0f,
                "Which way you face in the chair: degrees turned about the chair's up from its forward.");
            FlightCameraDistance = Config.Bind("Flight", "CameraDistance", 0f,
                "How far the outside view starts from the ship's middle, in meters. 0: 1.3 times the ship's length.");
            FlightDriveAcceleration = Config.Bind("Flight", "DriveAcceleration", 12f,
                "How hard the main drive pushes at full throttle, in meters per second per second (9.8 is 1 g).");
            if (UnityEngine.Mathf.Approximately(FlightDriveAcceleration.Value, 5f) || UnityEngine.Mathf.Approximately(FlightDriveAcceleration.Value, 9.8f))
                FlightDriveAcceleration.Value = 12f;   // the old defaults
            FlightRequireWorkingShip = Config.Bind("Flight", "RequireWorkingShip", true,
                "The ship flies only with what it had when it spawned. No power (its generators, or the reactor's electricity): nothing works. " +
                "Reactor out (cut off, melting down or shut down): no main drive, the RCS still works. Each thruster, drive mount or RCS block " +
                "lost (or cut from its fuel) takes its share. False: every ship flies whatever its state.");
            FlightThrusterAcceleration = Config.Bind("Flight", "ThrusterAcceleration", 1f,
                "How hard the side thrusters push the ship, in meters per second per second. The brake uses them too.");
            FlightTurnAcceleration = Config.Bind("Flight", "TurnAcceleration", 10f,
                "How quickly the ship starts and stops turning, in degrees per second per second.");
            FlightMaxTurnRate = Config.Bind("Flight", "MaxTurnRate", 20f,
                "The fastest the ship turns, in degrees per second.");
            FlightMouseSensitivity = Config.Bind("Flight", "MouseSensitivity", 1f,
                "How much turning the mouse gives: degrees per second of turn added per unit of mouse movement.");
            FlightAboardPull = Config.Bind("Flight", "AboardPull", 1f,
                "Out of the seat, aboard a ship under way: how strongly the drive's push pulls you toward the stern, as a share of " +
                "the ship's acceleration: artificial gravity toward the stern. 1 is the full push, 0 floats you with the ship as if it were coasting.");
            FlightStandHeight = Config.Bind("Flight", "StandHeight", 1.6f,
                "Out of the seat while the drive pulls you toward the stern: how high above the deck you are held, in meters, like " +
                "standing in magnetic boots (your helmet's height).");
            FlightParkingSphere = Config.Bind("Flight", "ParkingSphere", 30f,
                "Out of the seat the ship parks where it is, but no farther than this many km from the middle of the game's " +
                "world (by the bay): beyond about 32 km positions are only kept to 4 mm and things near your eye (the grapple " +
                "gun) shake. Farther out it parks on this sphere in the direction it has flown, where nothing looks different. " +
                "0 = always where it is.");
            FlightOutsideFog = Config.Bind("Flight", "OutsideViewFog", false,
                "The outside and nose views draw the game's fog (its atmospheric haze, set for the view inside the bay). Off by " +
                "default: through the bay it darkened the whole view.");
            FlightSetupMode = Config.Bind("Flight", "SetupMode", false,
                "Fit a ship for flight by hand (also in the options page): place demo charges (unlimited, they do not go off) and " +
                "press SetupRcsKey to turn them into RCS thruster blocks, or SetupDriveKey on the drive's face for the plume; " +
                "SetupSeatKey makes a flight seat where you stand. Saved per ship model in ships.json next to the mod.");
            SetupRcsKey = Config.Bind("Flight", "SetupRcsKey", new KeyboardShortcut(UnityEngine.KeyCode.Alpha1, UnityEngine.KeyCode.LeftAlt),
                "Setup mode: every placed demo charge becomes an RCS block.");
            SetupDriveKey = Config.Bind("Flight", "SetupDriveKey", new KeyboardShortcut(UnityEngine.KeyCode.Alpha2, UnityEngine.KeyCode.LeftAlt),
                "Setup mode: the placed demo charge marks the drive's face (where the plume leaves, and how wide).");
            SetupSeatKey = Config.Bind("Flight", "SetupSeatKey", new KeyboardShortcut(UnityEngine.KeyCode.Alpha3, UnityEngine.KeyCode.LeftAlt),
                "Setup mode: a flight seat where you stand. It always faces straight ahead along the ship, whichever way you look.");
            SetupPdcKey = Config.Bind("Flight", "SetupPdcKey", new KeyboardShortcut(UnityEngine.KeyCode.Alpha4, UnityEngine.KeyCode.LeftAlt),
                "Setup mode: every placed demo charge becomes a PDC turret (ships without PDCs of their own; 10,000 rounds shared, power needed).");
            SetupRemoveKey = Config.Bind("Flight", "SetupRemoveKey", new KeyboardShortcut(UnityEngine.KeyCode.Backspace, UnityEngine.KeyCode.LeftAlt),
                "Setup mode: removes the RCS block, PDC turret or seat you aim at.");
            FlightFreeJacks = Config.Bind("Flight", "FreeJacks", true,
                "When the ship first moves under its own power, let go of the bay's light jacks: they get a weight and are shoved out of " +
                "the way by the hull instead of being passed through. They stay where they drift until the next level load. " +
                "The Master Jack (the Hab) always stays put.");
            FlightMasterJackMass = Config.Bind("Flight", "MasterJackMass", 200f,
                "Not used: the Master Jack (the Hab) always stays put.");
            FlightControls.Bind(Config);
            WeaponsEnabled = Config.Bind("Weapons", "Enabled", true,
                "Weapon control from the pilot's seat: hold R (Y on a pad) for the weapon wheel, as the suit's tool wheel, or press " +
                "1-4: Helm (flying), PDC, Torpedo, Rail gun.");
            WeaponsAimSpeed = Config.Bind("Weapons", "AimSpeed", 40f,
                "PDC and torpedo modes: how fast the right stick moves the aim cursor, in degrees per second.");
            WeaponsPdcSlewRate = Config.Bind("Weapons", "PdcSlewRate", 120f,
                "How fast the PDC turrets turn and raise their barrels, in degrees per second.");
            WeaponsPdcOverheatSeconds = Config.Bind("Weapons", "PdcOverheatSeconds", 6f,
                "A PDC firing without a break this many seconds overheats: its square flashes fast and it is out for PdcOverheatCooldown. 0 = never overheats.");
            WeaponsPdcWarnSeconds = Config.Bind("Weapons", "PdcWarnSeconds", 4f,
                "After this many seconds of firing without a break, the PDC's square flashes as a warning.");
            WeaponsPdcCooldown = Config.Bind("Weapons", "PdcCooldown", 2f,
                "A PDC that stops firing while its square flashes (past PdcWarnSeconds, trigger let go or off target) cools down this many seconds before it fires again. Stopped sooner, it waits for nothing: its heat drains as fast as it built up.");
            WeaponsPdcOverheatCooldown = Config.Bind("Weapons", "PdcOverheatCooldown", 6f,
                "An overheated PDC cools down this many seconds before it fires again.");
            WeaponsPdcRate = Config.Bind("Weapons", "PdcRate", 20f,
                "Rounds a second from each PDC on target while RT (left mouse button) is held. Every third is a tracer.");
            WeaponsPdcMuzzleSpeed = Config.Bind("Weapons", "PdcMuzzleSpeed", 1000f,
                "How fast PDC rounds leave the barrel, in meters per second (added to the ship's own speed).");
            WeaponsPdcHeatPerRound = Config.Bind("Weapons", "PdcHeatPerRound", 2f,
                "Heat damage each PDC round does to a part it hits (not the own ship), the game's way, as the reactor's fire.");
            WeaponsRailGunCharge = Config.Bind("Weapons", "RailGunCharge", 1f,
                "Rail gun: how long RT (left mouse button) is held before it fires, in seconds.");
            WeaponsRailGunSlugs = Config.Bind("Weapons", "RailGunSlugs", 20,
                "Rail gun: slugs on board for each ship (until the next level load).");
            WeaponsRailGunCooldown = Config.Bind("Weapons", "RailGunCooldown", 5f,
                "Rail gun: seconds to reload after a shot.");
            WeaponsRailGunRange = Config.Bind("Weapons", "RailGunRange", 20000f,
                "Rail gun: how far the slug reaches, in meters.");
            WeaponsRailGunPierce = Config.Bind("Weapons", "RailGunPierce", 4,
                "Rail gun: how many parts the slug goes through (the bay and stations stop it).");
            WeaponsRailGunHeat = Config.Bind("Weapons", "RailGunHeat", 60f,
                "Rail gun: heat damage to each part the slug goes through, the game's way.");
            WeaponsRailGunPush = Config.Bind("Weapons", "RailGunPush", 20000f,
                "Rail gun: the shove each loose part the slug goes through gets, as an impulse (kg m/s).");
            WeaponsRailGunGlowSize = Config.Bind("Weapons", "RailGunGlowSize", 0.001f,
                "Rail gun: the size of the glow around the beam (the rail gate's own, which at its full size 1 covers the whole view); the beam itself keeps its size.");
            WeaponsRailGunBeamSeconds = Config.Bind("Weapons", "RailGunBeamSeconds", 3f,
                "Rail gun: how long the beam's copy is kept after the gate's sequence has played, in seconds.");
            WeaponsRailGunBeamDelay = Config.Bind("Weapons", "RailGunBeamDelay", 0.25f,
                "Rail gun: seconds from the muzzle blast to the beam and the slug.");
            WeaponsRailGunRecoil = Config.Bind("Weapons", "RailGunRecoil", 0.1f,
                "Rail gun: how much each shot slows the ship along its nose (pushes it back), in meters per second.");
            WeaponsRailGunBlastSpeed = Config.Bind("Weapons", "RailGunBlastSpeed", 50f,
                "Rail gun: how much faster than the gate's own the blast plays, its shock bubble included (1 = the gate's speed).");
            WeaponsRailGunBlastAxis = Config.Bind("Weapons", "RailGunBlastAxis", "x",
                "Rail gun: which of the blast's own axes (x, y or z; -x etc. to flip) is turned onto the nose, so its ring stands square to the shot.");
            WeaponsRailGunBlastSize = Config.Bind("Weapons", "RailGunBlastSize", 0.005f,
                "Rail gun: the size of the blast at the muzzle (the rail gate's own flash, which goes off first), as a share of the gate's.");
            EnemiesEnabled = Config.Bind("Weapons - Enemy", "Turrets", true,
                "Small enemy PDC turrets float around the salvage stations and the Polaris. One hit destroys one (it may spill loot). They fire at the ship to tow and at your torpedoes in flight (and at you, with FireOnPlayer). Each is marked on the HUD once it has opened fire.");
            EnemyRange = Config.Bind("Weapons - Enemy", "TrackingRange", 1800f,
                "How far the enemy turrets see, in meters: within it they turn to follow your ship (or a torpedo), but fire only on a threat (CloseRange, ThreatSeconds).");
            EnemyCloseRange = Config.Bind("Weapons - Enemy", "CloseRange", 800f,
                "Threat detection: your ship (or a torpedo) tracked this close, in meters, is a threat and fired on, however slowly it comes.");
            EnemySuitCloseRange = Config.Bind("Weapons - Enemy", "SuitCloseRange", 300f,
                "Threat detection: you in your suit this close, in meters, are a threat and fired on, however slowly you come.");
            EnemyThreatSeconds = Config.Bind("Weapons - Enemy", "ThreatSeconds", 10f,
                "Threat detection: farther out, a target is fired on when it would reach the turret within this many seconds at the speed it closes on it (a ship coming at 50 m/s from 500 m; a torpedo as soon as it is seen). 0 = CloseRange only.");
            EnemyBurstSeconds = Config.Bind("Weapons - Enemy", "BurstSeconds", 4f, "Overheat protection: an enemy turret fires bursts this many seconds long...");
            EnemyHoldSeconds = Config.Bind("Weapons - Enemy", "HoldSeconds", 8f, "...then holds its fire this many seconds to cool down (each turret its own, half again either way).");
            if (UnityEngine.Mathf.Approximately(EnemyHoldSeconds.Value, 3f)) EnemyHoldSeconds.Value = 8f;   // the old default
            EnemyStationTurrets = Config.Bind("Weapons - Enemy", "StationTurrets", 4, "Turrets at each salvage station: a ring (a diamond for 4) floating off its face toward the work bay, facing it.");
            EnemyStationStandoff = Config.Bind("Weapons - Enemy", "StationStandoff", 40f, "How far a station's ring of turrets floats off its face toward the bay, in meters.");
            EnemyStationSpacing = Config.Bind("Weapons - Enemy", "StationSpacing", 25f, "The radius of a station's ring of turrets, in meters (a tight diamond for 4).");
            EnemyPolarisTurrets = Config.Bind("Weapons - Enemy", "PolarisTurrets", 8, "Turrets on the Polaris's hull (they fly with it), like a battleship's: one on top and one under in the middle, the rest in rows along both sides (3 a side for 8).");
            EnemyShipTurrets = Config.Bind("Weapons - Enemy", "ShipTurrets", 1, "Turrets with each of the village's big background ships (BGShip_*; not the small ones flying paths).");
            EnemyMinShipSize = Config.Bind("Weapons - Enemy", "MinShipSize", 40f, "A village ship gets turrets only if it is at least this long, in meters (its drawn box's longest side).");
            EnemyTorpedoDelay = Config.Bind("Weapons - Enemy", "TorpedoDelay", 5f, "Seconds after launch before the enemy turrets pick up a torpedo (it is clear of your ship before they can shoot it down).");
            EnemyShipLag = Config.Bind("Weapons - Enemy", "ShipTrackingLag", 0.7f, "How far behind your ship an enemy turret's aim lags, in seconds (poor tracking: it aims where you were). 0 = no lag.");
            EnemyTorpedoLag = Config.Bind("Weapons - Enemy", "TorpedoTrackingLag", 0f, "How far behind a torpedo an enemy turret's aim lags, in seconds (they lead torpedoes too).");
            EnemySize = Config.Bind("Weapons - Enemy", "Size", 3f, "An enemy turret's width, in meters.");
            EnemyTurnRate = Config.Bind("Weapons - Enemy", "TurnRate", 25f, "How fast an enemy turret turns and raises its gun, in degrees per second (poor tracking).");
            EnemyScatter = Config.Bind("Weapons - Enemy", "ScatterMin", 1f, "How far off each enemy round may fly, in degrees, at a target holding its bearing (coming straight in, or still): a tight group, tighter in meters the closer it is.");
            EnemyScatterMax = Config.Bind("Weapons - Enemy", "ScatterMax", 10f, "...widening to this many degrees on a target crossing the line of fire at ScatterSpeed or faster.");
            EnemyScatterSpeed = Config.Bind("Weapons - Enemy", "ScatterSpeed", 40f, "The speed across the turret's line of fire, in m/s, at which the spread reaches ScatterMax.");
            EnemyPlayerDamageOn = Config.Bind("Weapons - Enemy", "PlayerDamage", true, "Enemy turrets also fire at you in your suit (out of the seat; not in the safe zone). Their rounds hurt you through the game's own health, so you can die.");
            EnemyPlayerDamage = Config.Bind("Weapons - Enemy", "PlayerDamagePerRound", 4f, "With PlayerDamage on: how much of your full health each enemy round in you takes, in percent.");
            EnemyFireRate = Config.Bind("Weapons - Enemy", "FireRate", 10f, "Rounds a second from each enemy turret. Every round is a red tracer.");
            EnemyPartDamage = Config.Bind("Weapons - Enemy", "PartDamagePercent", 10f,
                "An enemy round in a part with integrity of its own (systems, thrusters, tanks, panels: the parts that can break) takes this percent of its full integrity, as heat: it lasts 100 / this rounds. Hits the ship to tow, or the ship you fly. 0 = none.");
            EnemyHullHits = Config.Bind("Weapons - Enemy", "HullHits", 10f,
                "Rounds a piece of plain hull or structure (no integrity of its own) takes before it is blown off and lost as scrap: this many for a piece about 4 m across, half for small ones, up to 4 times for big ones. 0 = hull can't be damaged.");
            if (UnityEngine.Mathf.Approximately(EnemyHullHits.Value, 40f)) EnemyHullHits.Value = 10f;   // a short-lived default
            EnemySafeZone = Config.Bind("Weapons - Enemy", "SafeZone", true, "Within SafeRadius of the work bay the enemy turrets hold their fire.");
            EnemySafeRadius = Config.Bind("Weapons - Enemy", "SafeRadius", 250f, "The safe bubble around the work bay, in meters (with SafeZone on).");
            EnemyFireOnPlayer = Config.Bind("Weapons - Enemy", "FireOnPlayer", false,
                "Enemy turrets also fire on you: the ship you fly, and you in your suit (with PlayerDamage on). Off: they fire only at the ship to tow (in a towing game) and at your torpedoes in flight; a stray round can still hit you.");
            EnemyArmDistance = Config.Bind("Weapons - Enemy", "ArmDistanceKm", 5f,
                "Towing: the enemy turrets open fire on the ship to tow only once you have come this close to it, in km; then they keep at it. 0 = from the start.");
            EnemySalvageAmbush = Config.Bind("Weapons - Enemy", "SalvageAmbush", true,
                "Towing (the ship out in space): a few enemy turrets lie in wait around the ship to tow, and the ship is not marked on the HUD until it is first hit (its distress beacon).");
            EnemySignalHint = Config.Bind("Weapons - Enemy", "SignalHint", true,
                "With SalvageAmbush: until its distress beacon, the HUD shows the ship's faint signal: a wide ring roughly where it is (off by up to SignalErrorDegrees) and its distance to the nearest km.");
            EnemySignalError = Config.Bind("Weapons - Enemy", "SignalErrorDegrees", 15f,
                "How far off the faint signal may point, in degrees as seen from you (it wanders every 15 s). 0 = straight at the ship.");
            EnemyAmbushTurrets = Config.Bind("Weapons - Enemy", "AmbushTurrets", 4, "With SalvageAmbush: the most turrets round the ship to tow (it escalates up to this).");
            EnemyAmbushStart = Config.Bind("Weapons - Enemy", "AmbushStartTurrets", 1, "With SalvageAmbush: how many turrets lie in wait round the ship to tow at first.");
            EnemyAmbushEscalate = Config.Bind("Weapons - Enemy", "AmbushEscalateSeconds", 120f,
                "With SalvageAmbush: once they are armed, one more turret joins the ambush every this many seconds, up to AmbushTurrets (none while the ship is near the bay).");
            EnemyAmbushDistance = Config.Bind("Weapons - Enemy", "AmbushDistance", 900f,
                "With SalvageAmbush: how far the waiting turrets float off the ship to tow, in meters (from its outside; kept within TrackingRange).");
            StationDamageEnabled = Config.Bind("Stations", "Destructible", true,
                "The nearby salvage stations (the small 3D bays around the work bay) can be shot apart: pieces break off and drift. Back at the next level load.");
            StationHealth = Config.Bind("Stations", "Health", 200f,
                "How much damage a 50 m station piece takes before it breaks off (bigger pieces take more, smaller less).");
            StationPdcDamage = Config.Bind("Stations", "PdcDamage", 2f,
                "Damage of each PDC round that hits a station piece.");
            StationTorpedoDamage = Config.Bind("Stations", "TorpedoDamage", 300f,
                "Damage of a torpedo to every station piece within TorpedoRadius of where it goes off.");
            StationTorpedoRadius = Config.Bind("Stations", "TorpedoRadius", 40f,
                "How far a torpedo's blast reaches station pieces, in meters.");
            StationLoot = Config.Bind("Stations", "Loot", true,
                "Wrecked crates, the bay's frame and the stripped ship can spill pickups (credit drives most often); the barge and the jacks spill nothing.");
            StationLootChance = Config.Bind("Stations", "LootChance", 0.5f,
                "The chance (0-1) that a wrecked crate, frame or ship piece spills anything.");
            StationLootMax = Config.Bind("Stations", "LootMax", 3,
                "At most this many pickups from one wreck (1 to this many).");
            StationLootCopies = Config.Bind("Stations", "LootCopies", true,
                "Loot is copied from the collectibles the ship has (no limit). Off: the ship's own loose collectibles are moved out instead (each once).");
            StationScannerMarkers = Config.Bind("Stations", "ScannerMarkers", true,
                "With the suit's scanner on in Objects mode, spilled loot is marked on the HUD (a green hexagon with how many and how far).");
            StationExtraTargets = Config.Bind("Stations", "ExtraTargets", "PRF_Polaris_Event, PRF_Village/PRF_Village_02/PRF_VillageSpaceShips",
                "More scene objects that can be shot apart like the salvage stations, comma-separated scene paths (\"Root\" or \"Root/Child/...\"). The log's scene survey lists the candidates.");
            StationCarveSize = Config.Bind("Stations", "CarveSize", 40f,
                "The bay's frame stays put when it breaks: a box this many meters across around the hit is broken out of it (and flies apart); the rest stays standing.");
            StationShatterCuts = Config.Bind("Stations", "ShatterCuts", 3,
                "How many cuts a destroyed station piece is shattered with, by the game's own cutter (cut faces filled): up to 2 to the power of this many chunks (1-4).");
            StationDriftSpeed = Config.Bind("Stations", "DriftSpeed", 20f,
                "How fast a broken-off station piece drifts away, in meters per second.");
            WeaponsTorpedoShowHinges = Config.Bind("Weapons", "TorpedoShowHinges", false,
                "Torpedoes, for setting up: in torpedo mode, draw each tube door's hinge (green, along the pin) and an arm from it to the door's middle (yellow).");
            WeaponsTorpedoHatchPin = Config.Bind("Weapons", "TorpedoHatchPin", "x",
                "Torpedoes: which of a tube door's own axes its hinge pins run along (x, y or z; x in the Corvette's model). Applies from the next level load.");
            WeaponsTorpedoHatchAngle = Config.Bind("Weapons", "TorpedoHatchAngle", 180f,
                "Torpedoes: how far a tube's door swings open about its hinge, in degrees.");
            WeaponsTorpedoRange = Config.Bind("Weapons", "TorpedoRange", 10000f,
                "Torpedoes: how far the aim reaches for a lock, in meters (with nothing under the cursor, the lock is a point this far out).");
            WeaponsTorpedoAcceleration = Config.Bind("Weapons", "TorpedoAcceleration", 80f,
                "Torpedoes: how hard the drive pushes once lit, in meters per second per second.");
            WeaponsTorpedoSpeed = Config.Bind("Weapons", "TorpedoSpeed", 800f,
                "Torpedoes: the fastest they fly, in meters per second.");
            WeaponsTorpedoLife = Config.Bind("Weapons", "TorpedoLife", 60f,
                "Torpedoes: seconds of flight before one detonates on its own.");
            WeaponsTorpedoBlast = Config.Bind("Weapons", "TorpedoBlast", 1f,
                "Torpedoes: the size of the explosion, as a share of the torpedo's own explosive settings (or of the reactor core's effect if it has none).");
            WeaponsTorpedoHeat = Config.Bind("Weapons", "TorpedoHeat", 80f,
                "Torpedoes without explosive settings of their own: heat damage to each part within the blast.");
            WeaponsPdcRange = Config.Bind("Weapons", "PdcRange", 2000f,
                "How far the PDCs reach, in meters: the aim point is the first thing the cursor's line meets within it, else a point this far out.");
            WeaponsPdcAimAssist = Config.Bind("Weapons", "PdcAimAssist", true,
                "PDC aim assist: an enemy turret inside the PDC reticle (and in range, not behind anything) is targeted, so the reticle's dot turns red sooner and the PDCs fire at it.");
            DemoChargeRepulsion = Config.Bind("DemoCharges", "MagneticMineRepulsion", MineRepulsionMode.Powered,
                "Where demo charges will not stay: aimed where neighbouring parts overlap the spot the charge shows red and is refused, and " +
                "on curved or oddly shaped panels it comes loose and bounces off. On: as the game has it. Off: charges are never refused, " +
                "and one the game cannot attach is held on its part (it moves with it). Powered: as the game has it while the " +
                "ship has main power (a power generator running, or on a ship without generators its reactor's electricity), off once " +
                "it is lost. Parts the game makes uncuttable by charges stay uncuttable.");
            FlightLightJackMass = Config.Bind("Flight", "LightJackMass", 20f,
                "With FreeJacks on: each light jack's weight, in tonnes.");

            SpaceLimits = Config.Bind("Space", "ExtendedLimits", true,
                "Room to fly. The ship and loose pieces are not destroyed for straying from the work area (see WorkAreaRadiusMultiplier; " +
                "never while the ship is under way), the seated pilot has no speed cap, the player's work-area warning is lifted the " +
                "same way, and the planets and background are kept right far from the bay.");
            SpaceWorkAreaMultiplier = Config.Bind("Space", "WorkAreaRadiusMultiplier", 0f,
                "How far from the game's work areas things may go before the game warns, hurts or destroys: 1 is stock, 2 twice " +
                "as far, 0 no limit at all.");
            SpaceFixedPlanets = Config.Bind("Space", "FixedPlanets", true,
                "Past TriggerDistance from the bay the planet, Moon and Sun keep their distance and direction from you whichever " +
                "way you go, like bodies far away (they are cards a km or so off: flying away from them they shrank fast). Off: " +
                "they keep their distance only while you head toward them and fall behind as you go away.");
            SpaceFlatEarthMode = Config.Bind("Space", "FlatEarthMode", false,
                "The celestial bodies stay at a fixed offset from you once you are TriggerDistance from " +
                "the bay, instead of drifting past as stock. On restores the stock behavior.");
            SpaceAnglePinning = Config.Bind("Space", "AnglePinning", false,
                "Off keeps the flat background cards at a constant distance from you; on locks each " +
                "card's angle where it was when pinning started. Takes effect on the next shift.");
            SpaceTriggerDistance = Config.Bind("Space", "TriggerDistance", 250f,
                "How far from the work bay, in meters, the background pinning starts.");
            SpaceDebugPrint = Config.Bind("Space", "DebugPrint", false,
                "Extra lines in the log: the background pinning, and while flying the frame rate every few seconds and the suit's speed aboard twice a second.");
            SpaceDust = Config.Bind("Space", "SpaceDust", false,
                "Show the game's space dust: the drifting specks and speed streaks around you. Off by default.");

            Towing = Config.Bind("Towing", "Towing", false,
                "FreePlay only (also the Towing checkbox on the FreePlay ship selection screen): the ship spawns just outside the " +
                "bay, and the Space Tow Truck (Beulah) waits behind the Master Jack for you to fly out to it.");
            CareerTowing = Config.Bind("Towing", "CareerTowing", false,
                "Career, in Open Shift only, once Lou's Space Tow Truck is fully repaired (also the Towing checkbox on the job board): " +
                "a new ship you take from the job board spawns far out, as in FreePlay towing, and the truck waits by the bay. " +
                "A ship taken this way keeps its truck through every shift until it is done.");
            CareerTowingPadButton = Config.Bind("Towing", "CareerToggleControllerButton", InControl.InputControlType.Action3,
                "Controller button that flips the Towing checkbox on the job board (X: the board's own buttons are A, B and up / down).");
            TowingKey = Config.Bind("Towing", "ToggleKey", new KeyboardShortcut(UnityEngine.KeyCode.T),
                "Flips the Towing checkbox while the FreePlay ship selection screen is open.");
            TowingPadButton = Config.Bind("Towing", "ToggleControllerButton", InControl.InputControlType.DPadUp,
                "Controller button that flips the Towing checkbox while the FreePlay ship selection screen is open.");
            TowingUiOffsetY = Config.Bind("Towing", "CheckboxOffsetY", 95f,
                "Height of the Towing checkbox above the bottom center of the FreePlay ship selection screen, in UI units " +
                "(only without FreePlayPlus: with it, the checkbox sits to the right of its Ghost Ship checkbox).");
            TowingShipDistance = Config.Bind("Towing", "ShipDistanceKm", 0f,
                "How far out from the bay the ship to tow spawns, in km, in a random direction (any point on that sphere round the bay). 0 = worked out: past the " +
                "village (its stations, ships and the Polaris) by the enemy turrets' tracking range and a margin, so nothing fires at it, " +
                "and at least 3 km. You fly the truck out through the village and tow it back.");
            TowingKeepInBay = Config.Bind("Towing", "KeepShipInBay", false,
                "With Towing on, the ship spawns in the bay as without it, and the truck still waits above the Master Jack. For testing and filming " +
                "the truck without flying out to the ship. Read as the ship spawns; ShipDistanceKm is not used then. A ship from a save stays where it was saved.");
            TowingTruckGap = Config.Bind("Towing", "TruckGapMeters", 6f,
                "Room between the Master Jack and the truck's tail, in meters.");
            TowingTruckAbove = Config.Bind("Towing", "TruckAboveJackMeters", 15f,
                "How far above the Master Jack's top the truck (and the ship spawned in front of it) sits, in meters, so the jack " +
                "can move under it when BiggerBays sizes the bay for the ship.");
            TowingTruckScale = Config.Bind("Towing", "TruckScale", 2f,
                "The truck's size: 2 is the truck docked on the claw outside the bay (about 56 m long).");
            TowingTruckYaw = Config.Bind("Towing", "TruckYaw", 0f,
                "Extra turn of the truck about the up axis, in degrees (0: nose toward the bay's open end).");
            TowingTruckOffset = Config.Bind("Towing", "TruckOffset", UnityEngine.Vector3.zero,
                "Extra shift of the truck from its place behind the Master Jack, in meters (x across the bay, y up, z toward the open end).");
            TowingSeatPoint = Config.Bind("Towing", "SeatPoint4", new UnityEngine.Vector3(-6.4f, 0.9f, 3f),
                "Where the pilot sits when the truck has no seat set up in ships.json: inside the cab, behind its window on the " +
                "right side. A point in the truck model's own units (x along the truck, nose at -14 and drive at +14; y up; z " +
                "across, the window's opening at about +4 to +6).");
            TowingLights = Config.Bind("Towing", "Lights", true,
                "The truck's headlights (two, on its nose) and floodlights (an array covering its whole underside).");
            TowingHeadlightLumens = Config.Bind("Towing", "HeadlightLumens", 60000f, "Each headlight's brightness, in lumens.");
            TowingFloodLumens = Config.Bind("Towing", "FloodlightLumens", 12000f, "Each floodlight's brightness, in lumens (18 of them).");
            TowingArmSpeed = Config.Bind("Towing", "ArmSpeed", 45f,
                "How fast the truck's arms swing, in degrees a second (ARMS mode: they point at the aim point; out of it they fold back).");
            TowingArmMaxAngle = Config.Bind("Towing", "ArmMaxAngle", 80f,
                "How far off the truck's nose the arms can point, in degrees.");
            TowingToolFit = Config.Bind("Towing", "ToolFit", 1f,
                "Size of the tools on the truck's limbs: the back of each tool (the part sunk into its forearm or leg) is made this " +
                "many times as thick as the limb's end, so limb and tool read as one. Applies when the truck is built.");
            TowingToolScale = Config.Bind("Towing", "ToolScale", 2.5f,
                "Only when a limb's thickness cannot be measured: size of the laser cutters against the suit's own (1.5 m long at 1); " +
                "the grapplers are twice this. Applies when the truck is built.");
            TowingLampScale = Config.Bind("Towing", "LampScale", 1f,
                "Size of the truck's lamp housings (1: the bay's own floodlight, 2.3 m wide). Applies when the truck is built.");
            TowingWorkView = Config.Bind("Towing", "ArmsViewPoint2", new UnityEngine.Vector3(-11.6f, -2.9f, 0.8f),
                "The truck's cutter view (the third view; CUTTER mode picks it): where the camera is, in the truck model's own units " +
                "(x along the truck, nose at -14; y up; z across): low on the nose, between the cutter arms' shoulders.");
            TowingWorkPitch = Config.Bind("Towing", "ArmsViewPitch2", 12f,
                "How far down the truck's arms view looks, in degrees below straight ahead.");
            TowingCutterRange = Config.Bind("Towing", "CutterRange", 80f, "How far the truck's laser cutters reach, in meters.");
            TowingGrappleRange = Config.Bind("Towing", "GrappleRange", 150f, "How far the truck's grapplers reach, in meters.");
            TowingGrappleLimit = Config.Bind("Towing", "GrappleLimitTonnes", 200f,
                "The most the truck's grapplers can tow, in tonnes (the truck's own weight by default). Anything heavier stays fixed: the beam pulls the truck to it.");
            if (UnityEngine.Mathf.Approximately(TowingGrappleLimit.Value, 2000f)) TowingGrappleLimit.Value = 200f;   // the old default
            TowingSectionMin = Config.Bind("Towing", "SectionMinTonnes", 5f,
                "A piece cut off the towed ship gets its own HUD marker (the ship's name with \" (n)\") when it weighs at least this, in tonnes. " +
                "The heaviest piece is always marked, by the ship's name alone.");
            TowingTruckMass = Config.Bind("Towing", "TruckTonnes", 200f,
                "The truck's weight against what it tows, in tonnes: with a load its drive and thrusters push truck / (truck + load) " +
                "as hard (never under 10%); a load heavier than the truck drags it about more than it is dragged.");
            if (UnityEngine.Mathf.Approximately(TowingTruckMass.Value, 400f)) TowingTruckMass.Value = 200f;   // the old default
            TowingGrappleView = Config.Bind("Towing", "GrapplerViewPoint3", new UnityEngine.Vector3(-10f, -5.4f, 0.2f),
                "The truck's grappler view (the fourth view; GRAPPLE mode picks it): where the camera is, in the truck model's own " +
                "units: under the nose, just ahead of and between the legs (which point back, to the tail), so both grapplers show.");
            TowingGrapplePitch = Config.Bind("Towing", "GrapplerViewPitch2", 10f,
                "How far down the truck's grappler view looks, in degrees below straight back.");
            TowingLegSpread = Config.Bind("Towing", "LegSpread", 2f,
                "How much wider apart the truck's legs are set than modelled, each, in the truck model's units (1 = 2 m). Applies when the truck is built.");
            TowingLegAft = Config.Bind("Towing", "LegAft", 2.5f,
                "How much further aft (toward the tail) the truck's legs are set than modelled, in the truck model's units. Applies when the truck is built.");
            TowingGrappleDamping = Config.Bind("Towing", "GrappleDamping", 1.5f,
                "How fast a load on the truck's grapple beam stops bouncing and swinging against the truck, per second " +
                "(0: the stock beam's spring alone; higher: stiffer, less springy).");
            TowingGrappleReticleScale = Config.Bind("Towing", "GrappleReticleScale", 1.3f,
                "How much larger the suit's grapple crosshair is drawn while working the truck's grapplers (1: as the suit's).");
            TowingToolInset = Config.Bind("Towing", "ToolInset", 0.25f,
                "How far the laser cutters are sunk into the ends of the truck's forearms, as a share of their length (0 to 1), " +
                "so the arms run into the tools. Applies when the truck is built.");
            TowingGrapplerSplay = Config.Bind("Towing", "GrapplerSplay", 12f,
                "How far the grapplers on the truck's legs are turned outward, in degrees, so they stay clear of each other. Applies when the truck is built.");
            TowingLegDown = Config.Bind("Towing", "LegDownAngle", 20f,
                "How far down from level the truck's legs point back when holding nothing, in degrees; they are never pulled higher.");
            TowingLegMaxAngle = Config.Bind("Towing", "LegMaxAngle", 35f,
                "How far the truck's legs may swing toward what they hold, in degrees from pointing straight back; never up into the hull.");
            TowingSitDistance = Config.Bind("Towing", "SitDistance2", 8f,
                "How close to the truck's seat you have to be for SIT AT THE CONTROLS, in meters (the truck is big; ships use [Flight] SitDistance).");
            if (UnityEngine.Mathf.Approximately(TowingSitDistance.Value, 16f)) TowingSitDistance.Value = 8f;   // a short-lived default
            TowingLog = Config.Bind("Towing", "Log", true,
                "Extra lines in the log about towing: where the ship and truck were put, the seat, the bay's open end.");

            TestTools = Config.Bind("Debug", "TestTools", false,
                "For testing the ghost ship additions and reactor control: show how many nodes are left and the reactor's state on " +
                "screen, destroy half of the nodes with KillHalfNodesKey, and pretend to disconnect injectors with ReactorRightKey " +
                "and ReactorWrongKey.");
            PhysicsCostTestKey = Config.Bind("Debug", "PhysicsCostTestKey", KeyboardShortcut.Empty,
                "For measuring: samples 5 s of where the physics time goes (in the bay, flying, parked) and logs it. Empty: off " +
                "(Ctrl+F10 was used while measuring).");
            KillHalfNodesKey = Config.Bind("Debug", "KillHalfNodesKey", new KeyboardShortcut(UnityEngine.KeyCode.F8),
                "With TestTools on: destroys half of the nodes left (rounded up, so the last one goes too).");
            ReactorRightKey = Config.Bind("Debug", "ReactorRightKey", new KeyboardShortcut(UnityEngine.KeyCode.F11),
                "With TestTools on: treats the injector that keeps the plasma best balanced as disconnected, without touching the ship.");
            ReactorWrongKey = Config.Bind("Debug", "ReactorWrongKey", new KeyboardShortcut(UnityEngine.KeyCode.F11, UnityEngine.KeyCode.LeftShift),
                "With TestTools on: treats the injector that unbalances the plasma most as disconnected, without touching the ship.");

            QuickSit = Config.Bind("Debug", "QuickSit", false,
                "For testing: QuickSitKey, on foot, puts you straight into the ship's nearest seat, wherever you are.");
            QuickSitKey = Config.Bind("Debug", "QuickSitKey", new KeyboardShortcut(UnityEngine.KeyCode.F4),
                "With QuickSit on: the key that jumps you into the nearest seat.");

            RemoveRetiredSettings();

            var harmony = new Harmony(PluginInfo.PLUGIN_GUID);
            CustomShips.Install(harmony);
            RoomPressure.Install(harmony);
            // The EXPANSE options page. Per class, so a patch whose target moved in a game update is logged and skipped.
            foreach (var type in AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly))
            {
                if (!type.IsDefined(typeof(HarmonyPatch), inherit: false)) continue;
                // SpaceLimits patches its own classes in Start, some only without an old NewtonianPhysics; patched twice,
                // each took the ship's speed off the suit twice and put it back twice (the doubled speed aboard)
                if (type.DeclaringType == typeof(TheExpanse.SpaceLimits)) continue;
                try { harmony.CreateClassProcessor(type).Patch(); }
                catch (Exception ex) { Log.LogError($"Patch {type.Name} failed; the EXPANSE options page may not work: {ex.GetBaseException().Message}"); }
            }

            Main.EventSystem.AddHandler<LevelLoadEvent>(OnLevelLoad);
            Main.EventSystem.AddHandler<ScannerStateChangedEvent>(ev => LootGlow.OnScanner(ev));
            Main.EventSystem.AddHandler<ShipAllSpawnWrapperEvent>(ev =>
            {
                // A ship loaded from a save (a FreePlayPlus resume, a continued shift): make sure it is known as custom or not.
                if (ev.Type == ShipAllSpawnWrapperEvent.SpawnType.SpawnFromSave) CustomShips.FromSave(ev.ShipPreview);
                if (ev.State == ShipAllSpawnWrapperEvent.SpawnState.Start)
                {
                    try { FlightJacks.RecordBaked(); }
                    catch (Exception ex) { Log.LogError("[Flight] " + ex); }
                }
                if (ev.State != ShipAllSpawnWrapperEvent.SpawnState.Complete) return;
                FlightSeat.ShipSpawnedAt = UnityEngine.Time.unscaledTime;
                try { if (Enabled.Value && WeaponsEnabled.Value) TheExpanse.Ammo.Capture(); }
                catch (Exception ex) { Log.LogError("[Weapons] " + ex); }
                try { ShipSetup.OnShipSpawned(ev.ShipPreview); }
                catch (Exception ex) { Log.LogError("[Setup] " + ex); }
                GrowthCleanup.OnShipSpawned();
                try { TowCutLevels.OnShipSpawned(); }
                catch (Exception ex) { Log.LogError("[Towing] " + ex); }
                TheExpanse.ReactorControl.OnShipSpawned();
            });
            // The moment a joint goes, for timing an injector's handle.
            Main.EventSystem.AddHandler<RemoveHierarchyJointsEvent>(ev => TheExpanse.ReactorControl.OnJointEvent(ev.RemoveJointsFor));
            Main.EventSystem.AddHandler<GrabEvent>(TheExpanse.ReactorControl.OnGrab);
            Main.EventSystem.AddHandler<DemoChargeDeployedEvent>(ShipSetup.OnChargeDeployed);
            Main.EventSystem.AddHandler<DemoChargeInstantiatedEvent>(ShipSetup.OnChargeMade);
            Main.EventSystem.AddHandler<DemoChargeFreeFloatingEvent>(ShipSetup.OnChargeFreeFloating);
            Main.EventSystem.AddHandler<DemoChargeDeployedEvent>(SetupLog.Deployed);
            Main.EventSystem.AddHandler<DemoChargeInstantiatedEvent>(SetupLog.Instantiated);
            Main.EventSystem.AddHandler<DemoChargeInstantiatedEvent>(TheExpanse.MineRepulsion.OnChargeMade);
            Main.EventSystem.AddHandler<DemoChargeFreeFloatingEvent>(TheExpanse.MineRepulsion.OnChargeFreeFloating);
            Main.EventSystem.AddHandler<DemoChargeDeployedEvent>(TheExpanse.MineRepulsion.OnChargeDeployed);
            Main.EventSystem.AddHandler<DemoChargeFreeFloatingEvent>(SetupLog.FreeFloating);
            Main.EventSystem.AddHandler<InteractionEvent>(TheExpanse.ReactorControl.OnInteraction);
            Main.EventSystem.AddHandler<BreakableJointEvent>(ev =>
            {
                if (ev.State == BreakableJointEvent.BreakableJointState.Break && ev.BreakableJoint != null)
                    TheExpanse.ReactorControl.OnJointEvent(ev.BreakableJoint.StructurePart);
            });
            WatchSettingsFile();
            Log.LogInfo($"{PluginInfo.PLUGIN_NAME} {PluginInfo.PLUGIN_VERSION} loaded.");
        }

        // ---- settings file ------------------------------------------------------------------------------------------
        // Saving the settings file while the game runs re-reads it within a second, for tuning during a shift.
        private void WatchSettingsFile()
        {
            try
            {
                string path = Config.ConfigFilePath;
                _watcher = new FileSystemWatcher(Path.GetDirectoryName(path)!, Path.GetFileName(path))
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName | NotifyFilters.CreationTime,
                };
                FileSystemEventHandler changed = (_, __) => sSettingsFileChanged = true;     // the watcher's own thread: no Unity calls
                _watcher.Changed += changed;
                _watcher.Created += changed;
                _watcher.Renamed += (_, __) => sSettingsFileChanged = true;
                _watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex) { Log.LogWarning("Could not watch the settings file; changes apply when a ship loads: " + ex.Message); }
        }

        private void OnDestroy() => _watcher?.Dispose();

        // Settings that are no longer used are dropped from the settings file (BepInEx keeps unknown lines otherwise).
        static readonly string[] sRetired = { "Towing/GrapplerViewPoint2", "Towing/GrapplerViewPoint", "Towing/GrapplerViewPitch", "Towing/ShipGapMeters", "Towing/Side", "Towing/ArmsViewPoint", "Towing/ArmsViewPitch", "Towing/ScalpelSeconds", "Towing/SawSeconds", "Towing/SawRadius", "Towing/SeatPoint","Towing/SeatPoint2", "Towing/SeatPoint3","Towing/SeatOutMeters", "Towing/SitDistance", "Reactor/PulseSound", "Reactor/HapticDelay", "Reactor/HapticSeconds", "Reactor/BurnsParts", "Reactor/Damage",
                                              "Reactor/SafeWindow", "Reactor/MinSafeSeconds", "Reactor/HandleTiming", "Reactor/PulsesPerLight", "Reactor/BurnInterval", "Reactor/EscalateMaxSeconds", "Reactor/EscalateMinSeconds", "Reactor/ResonanceHint", "Debug/FxGalleryKey", "Debug/FxGalleryBackKey", "Weapons/RailGunBeamScale", "Weapons/RailGunBlastScale", "Weapons/RailGunMuzzleBlast", "Weapons/RailGunBeamSize", "Weapons/TorpedoHatchHinge", "Stations/RailDamage", "Stations/LootValues", "Stations/ScannerGlow", "Stations/ScannerGlowRange", "Enemies/HeatPerRound", "Enemies/Turrets", "Enemies/Range", "Enemies/StationTurrets", "Enemies/PolarisTurrets", "Enemies/ShipTurrets", "Enemies/MinShipSize", "Enemies/TorpedoDelay", "Enemies/Size", "Enemies/TurnRate", "Enemies/Scatter", "Enemies/FireRate", "Enemies/DamagePerRound", "Enemies/SafeZone", "Enemies/SafeRadius", "Enemies/BurstAfterHit", "Weapons - Enemy/Range", "Weapons - Enemy/FireRange", "Weapons - Enemy/Scatter", "Weapons - Enemy/ScatterMeters", "Weapons - Enemy/BurstAfterHit", "Weapons - Enemy/DamagePerRound" };
        private void RemoveRetiredSettings()
        {
            try
            {
                var orphans = typeof(ConfigFile).GetProperty("OrphanedEntries", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)
                    ?.GetValue(Config) as System.Collections.Generic.Dictionary<ConfigDefinition, string>;
                if (orphans == null) return;
                int removed = 0;
                foreach (var key in new System.Collections.Generic.List<ConfigDefinition>(orphans.Keys))
                    if (System.Array.IndexOf(sRetired, key.Section + "/" + key.Key) >= 0) { orphans.Remove(key); removed++; }
                if (removed > 0) { Config.Save(); Log.LogInfo($"Removed {removed} retired setting(s) from the settings file."); }
            }
            catch (Exception ex) { Log.LogWarning("Could not tidy retired settings from the settings file: " + ex.Message); }
        }

        // After the settings change, from the file or the EXPANSE options page.
        internal static void OnSettingsChanged()
        {
            ShipRoll.OnSettingsChanged();
            TowLights.Apply();
            HauntedLights.OnSettingsChanged();
            PartSeparation.OnSettingsChanged();
        }

        private void OnGUI()
        {
            try { NodeTestTools.Draw(); TheExpanse.ReactorControl.DrawTest(); }
            catch (Exception ex) { Log.LogError("[Test] " + ex); }
        }

        // After every plugin's Awake: whether NewtonianPhysics is there is known by now.
        private void Start()
        {
            try
            {
                TheExpanse.SpaceLimits.Install(new Harmony(PluginInfo.PLUGIN_GUID + ".space"));
                Main.EventSystem.AddHandler<GameStateChangedEvent>(TheExpanse.SpaceLimits.OnGameStateChanged);
                Main.EventSystem.AddHandler<GameStateChangedEvent>(TheExpanse.NoDragAboard.OnGameStateChanged);
                Main.EventSystem.AddHandler<GlassModeChangedEvent>(TheExpanse.GlassMode.OnChanged);
            }
            catch (Exception ex) { Log.LogError("[Space] " + ex); }
        }

        private void Update()
        {
            try { FlightControls.Frame(); }
            catch (Exception ex) { Log.LogError("[Controls] " + ex); }
            try { ShipSetup.Tick(); SetupLog.Tick(); }
            catch (Exception ex) { Log.LogError("[Setup] " + ex); }
            try { TheExpanse.MineRepulsion.Tick(); }
            catch (Exception ex) { Log.LogError("[Mines] " + ex); }
            try { PhysicsCostTest.Tick(); }
            catch (Exception ex) { Log.LogError("[Physics test] " + ex); }
            try { NodeTestTools.Tick(); TheExpanse.ReactorControl.TestKeys(); }
            catch (Exception ex) { Log.LogError("[Test] " + ex); }
            try { TheExpanse.SpaceLimits.Tick(); }
            catch (Exception ex) { Log.LogError("[Space] " + ex); }
            try { FlightModel.AimCamera(); }
            catch (Exception ex) { Log.LogError("[Flight] " + ex); }
            try { FlightModel.SampleFrame(); }
            catch (Exception ex) { Log.LogError("[Flight] " + ex); }
            try { MagBootsGuard.Tick(); }
            catch (Exception ex) { Log.LogError($"MagBootsGuard.Tick failed: {ex}"); }
            try { DeckBoots.Tick(); }
            catch (Exception ex) { Log.LogError($"DeckBoots.Tick failed: {ex}"); }
            try { FlightSeat.Tick(); FlightScanner.Tick(); }
            catch (Exception ex) { Log.LogError("[Flight] " + ex); }
            try { TowingToggleUI.Tick(); CareerTowingUI.Tick(); TowTruck.Tick(); TowTools.Tick(); TowGrapple.Tick(); TowCutLevels.Tick(); TowSafety.Tick(); }
            catch (Exception ex) { Log.LogError("[Towing] " + ex); }
            // Wait for the editor to finish writing before reading the file.
            if (sSettingsFileChanged)
            {
                sSettingsFileChanged = false;
                sSettingsFileChangedAt = UnityEngine.Time.unscaledTime;
            }
            // Not while the EXPANSE options page is open (its unsaved changes would be lost), nor for the page's own save.
            else if (sSettingsFileChangedAt > 0f && UnityEngine.Time.unscaledTime - sSettingsFileChangedAt > 0.5f && !EditSession.IsOpen)
            {
                sSettingsFileChangedAt = 0f;
                try
                {
                    if (File.GetLastWriteTimeUtc(Config.ConfigFilePath) == OwnWriteTimeUtc) return;
                    Config.Reload();
                    OnSettingsChanged();
                    Log.LogInfo("Settings file re-read; the new values apply now.");
                }
                catch (Exception ex) { Log.LogWarning("Could not re-read the settings file; keeping the current settings: " + ex.Message); }
            }
        }

        private void LateUpdate()
        {
            try { RoomPressure.Tick(); }
            catch (Exception ex) { Log.LogError("[RoomPressure] " + ex); }
            try { PartSeparation.Tick(); }
            catch (Exception ex) { Log.LogError("[Parts] " + ex); }
            try { HauntingTick(); HauntedLights.Frame(); }
            catch (Exception ex) { Log.LogError("[Haunting] " + ex); }
            try { TheExpanse.ReactorControl.Frame(); }
            catch (Exception ex) { Log.LogError("[Reactor] " + ex); }
            try { TheExpanse.DrivePlume.Frame(); }
            catch (Exception ex) { Log.LogError("[Drive] " + ex); }
            try { TheExpanse.Weapons.LateFrame(); }
            catch (Exception ex) { Log.LogError("[Weapons] " + ex); }
            try { FlightHud.Frame(); SuitAccelReadout.Frame(); RcsBlocks.Frame(); }
            catch (Exception ex) { Log.LogError("[Flight] " + ex); }
            try { FlightJacks.Frame(); }
            catch (Exception ex) { Log.LogError("[Flight] " + ex); }
            try { FlightModel.LateFrame(); }
            catch (Exception ex) { Log.LogError("[Flight] " + ex); }
            try { TheExpanse.StationLoot.Frame(); }
            catch (Exception ex) { Log.LogError("[Stations] " + ex); }
            try { StationDamage.Frame(); }
            catch (Exception ex) { Log.LogError("[Stations] " + ex); }
            try { EnemyTurrets.Frame(); ShipDamage.Frame(); }
            catch (Exception ex) { Log.LogError("[Enemies] " + ex); }
            try { TheExpanse.Weapons.ShipFrame(); }
            catch (Exception ex) { Log.LogError("[Weapons] " + ex); }
            try { TowArms.Frame(); TowCutter.Frame(); TowGrapple.Frame(); }
            catch (Exception ex) { Log.LogError("[Towing] " + ex); }
            // after the ship's frame is smoothed for this frame: the background is placed from it
            try { TheExpanse.SpaceLimits.LateTick(); }
            catch (Exception ex) { Log.LogError("[Space] " + ex); }
            try { FlightCamera.Frame(); FlightScanner.Frame(); FlightHud.AfterCamera(); }
            catch (Exception ex) { Log.LogError("[Flight] " + ex); }
        }

        // The haunting additions run on custom ships, and on the game's own ships too with HauntStockShips on.
        internal static bool HauntThisShip => PartSeparation.CustomShip || HauntStockShips.Value;

        // The ghost ship additions, a couple of times a second of game time (so not while paused).
        private static void HauntingTick()
        {
            if (UnityEngine.Time.time < sHauntingDue) return;
            sHauntingDue = UnityEngine.Time.time + HauntingSeconds;
            if (!Enabled.Value || !HauntThisShip)
            {
                GhostNodes.Reset();
                ShipRoll.Schedule();            // with no nodes counted, this eases any roll under way to a stop
                HauntedLights.Schedule();       // and this puts any haunted lights back
                return;
            }
            GhostNodes.Refresh();
            TheExpanse.NodeRadiation.Apply(HauntingSeconds);
            ShipRoll.Schedule();
            HauntedLights.Schedule();
            GrowthCleanup.Tick();
        }

        private void FixedUpdate()
        {
            PhysicsCostTest.StepStart();
            FlightModel.MarkStep();
            try { ShipRoll.FixedStep(); }
            catch (Exception ex) { Log.LogError("[Haunting] " + ex); }
            PhysicsCostTest.FlightStart();
            try { FlightSeat.FixedTick(); }
            catch (Exception ex) { Log.LogError("[Flight] " + ex); }
            try { TowGrapple.FixedStep(); }
            catch (Exception ex) { Log.LogError("[Towing] " + ex); }
            PhysicsCostTest.FlightEnd();
        }

        // Start is posted before the scenes load.
        private static void OnLevelLoad(LevelLoadEvent ev)
        {
            if (ev.State != LevelLoadEvent.LoadState.Start) return;
            PartSeparation.CustomShip = false;
            GhostNodes.Reset();
            ShipRoll.Reset();
            HauntedLights.Reset();
            GrowthCleanup.Reset();
            TheExpanse.NodeRadiation.Reset();
            TheExpanse.ReactorControl.Reset();
            TheExpanse.DrivePlume.Reset();
            FlightSeat.Reset();
            TowTruck.Reset();
            TheExpanse.Weapons.Reset();
            StationDamage.Reset();
            EnemyTurrets.Reset();
            ShipDamage.Reset();
            TheExpanse.StationLoot.Reset();
            LootGlow.Reset();
            ShipSetup.Reset();
            DeckBoots.Reset();
            MagBootsGuard.Resume();
            FlightJacks.Reset();
            ShipWalls.Reset();
            ShipSystems.Reset();
            FlightHud.Reset();
            SuitAccelReadout.Reset();
            sHauntingDue = 0f;
            // Pick up edits made to the settings file while the game was running, before the next ship loads.
            if (!EditSession.IsOpen) try { Instance.Config.Reload(); }
            catch (Exception ex) { Log.LogWarning("Could not re-read the settings file; keeping the current settings: " + ex.Message); }
            RoomPressure.OnLevelLoadStart();
        }
    }
}
