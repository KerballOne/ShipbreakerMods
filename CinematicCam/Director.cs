using System.Collections.Generic;
using BBI.Unity.Game;
using InControl;
using UnityEngine;

namespace CinematicCam
{
    // The director camera. Off, Free (you fly the camera, the suit is parked) or Shot (a recorded or tracking move plays).
    //
    // Free camera, Xbox controller:
    //   left stick      move          LT / RT       down / up         LB / RB     roll
    //   right stick     look          LS click      speed step        RS click    level the horizon, reset zoom
    //   D-pad up/down   zoom in/out   D-pad l/r     exposure -/+
    //   A               add a keyframe here          B               remove the last keyframe (hold: clear all)
    //   X               next shot type               Y               play the shot (hold: arm it, see below)
    //
    // Arming (hold Y): the shot is set up where the camera is, aimed at what it is aimed at, and you are put back in
    // your suit to get ready (walk to the chair, sit, take off). Back + Y then rolls it; stopping it (Back + Y) puts
    // you back in your suit, not the free camera, so the sticks never fly the camera and the ship at once.
    //   Back + D-pad l/r   slot -/+       Back + D-pad up/down   path length -/+ 1 s
    //   Back + A  letterbox    Back + B  slow motion    Back + X  overlay    Back + Y  stop a shot
    //   Back + LS click   render slow (game and camera at 1/RenderSlowFactor, for smooth takes on a slow frame rate)
    //   Back + RS click (or F11)   leave
    //
    // Shot types:
    //   Path    a smooth spline through the slot's keyframes (position, aim and zoom), over the slot's length
    //   Orbit   circles what is at the center of the screen, keeping it centered, following it if it moves
    //   Chase   bolted to what is at the center of the screen, moving and turning with it
    //   Tripod  stays where it is, turning to keep what is at the center of the screen centered
    internal static class Director
    {
        internal enum State { Off, Free, Armed, Shot }
        internal enum ShotType { Path, Orbit, Chase, Tripod, FirstPerson, Rig }     // FirstPerson, Rig: script only (X cycles the first four)

        internal static State Mode { get; private set; }
        internal static ShotType Type { get; private set; }
        internal static bool Live => Mode != State.Off;
        // The director's view is on screen (not while a shot is armed: then you see through your own eyes).
        internal static bool Drawing => Mode == State.Free || Mode == State.Shot;
        // a first-person shot: your own view, nothing hidden or moved; only render slow (and slow motion) apply
        internal static bool FirstPersonShot => Mode == State.Shot && Type == ShotType.FirstPerson;
        // the director's camera is what you see (not in a first-person shot)
        internal static bool OverridesCamera => Drawing && !FirstPersonShot;
        static bool sFromArm;                           // the shot playing was armed: stopping it goes back to the suit
        static float sYHeldSince = -1f;
        static (bool letterbox, bool slow, bool renderSlow) sArmedLook;
        const float ArmHold = 0.6f;                     // hold Y this long to arm instead of play

        // The pose drawn this frame.
        internal static Vector3 Position;
        internal static Quaternion Rotation = Quaternion.identity;
        internal static float Fov = 60f;

        static float sYaw, sPitch, sRoll;               // free camera, degrees from the world's axes
        static Vector3 sVelocity;
        internal static Vector3 Velocity => sVelocity;
        static Vector3 sTurnRate;                       // pitch, yaw, roll in degrees per second (smoothed)
        static float sGameFov = 60f;
        static int sSpeedStep = 1;
        static readonly float[] SpeedSteps = { 0.25f, 1f, 4f, 16f };
        static float sBHeldSince = -1f;
        static bool sBCleared;
        static float sBackHeldSince = -1f; static bool sBackHeldSaid;
        static float sInputAfter;                       // no input before this (a menu was just closed)

        internal static bool PadWithGame => Mode == State.Shot && (Plugin.PadToGameDuringShots.Value || Type == ShotType.FirstPerson);
        internal static string Message = "";
        internal static float MessageUntil;

        internal static void Say(string text)
        {
            Message = text; MessageUntil = Time.unscaledTime + 2.5f;
            Plugin.Log.LogInfo("[Director] " + text);
        }

        // Something went wrong that changes the take: big and red in the middle of the screen for 8 s (outside shots
        // only, so takes stay clean), and in the log as a warning.
        internal static string Warning = "";
        internal static float WarningUntil;
        internal static void Warn(string text)
        {
            Warning = Warning.Length > 0 && Time.unscaledTime < WarningUntil ? Warning + "\n" + text : text;
            WarningUntil = Time.unscaledTime + 8f;
            Message = text; MessageUntil = Time.unscaledTime + 8f;
            Plugin.Log.LogWarning("[Director] " + text);
        }

        static bool InGameplay => GameSession.CurrentGameState == GameSession.GameState.Gameplay;

        internal static void Tick()
        {
            if (!InGameplay) { sInputAfter = Time.unscaledTime + 0.3f; if (Live) Look.KeepSlowMotion(); return; }

            bool toggle = Plugin.ToggleKey.Value.IsDown() || (Pad.ViewHeld && Pad.Pressed(Plugin.ToggleButton.Value));
            if (toggle && Time.unscaledTime >= sInputAfter)
            {
                if (Live) Exit("toggled off"); else Enter();
                return;
            }
            if (!Live) return;
            if (LynxCameraController.MainCamera == null) { Exit("camera gone"); return; }
            Scan.Keep();          // the scanner's highlights reach the whole ship while the director camera is on

            // Armed: you are back in your suit (walk to the chair, sit down); Back + Y rolls the shot.
            if (Mode == State.Armed)
            {
                if (Pad.ViewHeld && Pad.Pressed(InputControlType.Action4) && Time.unscaledTime >= sInputAfter) { Roll(); return; }
                if (sHitsAtArm >= 0)
                {
                    int hits = ShipHits();
                    if (hits > sHitsAtArm) { Plugin.Log.LogInfo($"[Director] your ship was hit ({hits - sHitsAtArm} round(s)): rolling."); Roll(); }
                    return;
                }
                // roll on motion: the shot starts by itself once the ship (or what it tracks) moves off its spot
                if (Plugin.RollOnMotion.Value && sArmWatch != null && Time.unscaledTime >= sInputAfter)
                {
                    float moved = Vector3.Distance(sArmWatch.position, sArmWatchAt);
                    if (moved > 0.5f)
                    {
                        Plugin.Log.LogInfo($"[Director] '{sArmWatch.name}' moved {moved:0.0} m since the shot was armed: rolling.");
                        Roll();
                    }
                }
                return;
            }

            if (PadWithGame) SuitActions.Restore(); else SuitActions.KeepOff();
            if (FirstPersonShot) Look.KeepSlowMotion(); else Look.Keep();
            if (Time.unscaledTime < sInputAfter) return;

            float dt = CameraDeltaTime;
            // the shot number (keyboard) is read whatever the controller is doing, so a held Back can't block it
            if (Mode == State.Free) Presets.Keyboard();
            if (Pad.ViewHeld)
            {
                if (sBackHeldSince < 0f) sBackHeldSince = Time.unscaledTime;
                else if (!sBackHeldSaid && Time.unscaledTime - sBackHeldSince > 2f) { sBackHeldSaid = true; Plugin.Log.LogInfo("[Director] Back (View) has been held for 2 s: only the Back + button combos are read."); }
                Combos(); return;
            }
            sBackHeldSince = -1f; sBackHeldSaid = false;

            if (Mode == State.Free) FreeInput(dt);
            else if (!PadWithGame) ShotInput(dt);
        }

        static void Enter()
        {
            var camera = LynxCameraController.MainCamera;
            if (camera == null) { Plugin.Log.LogWarning("[Director] no main camera yet."); return; }
            Position = camera.transform.position;
            Rotation = camera.transform.rotation;
            sGameFov = Fov = camera.fieldOfView;
            FromRotation(Rotation);
            sVelocity = Vector3.zero; sTurnRate = Vector3.zero;
            Mode = State.Free;
            Slots.Load();
            Presets.KeyboardSaid = false;
            Script.Load();
            Survey.OnEnter();
            Look.Enter();
            SuitActions.KeepOff();
            Say($"director camera ON - {Type}, slot {Slots.Current} ({Slots.Keys.Count} keyframes, {Slots.Seconds:0} s); look Y {(GameInvertY() != Plugin.InvertLookY.Value ? "inverted" : "normal")} (game Invert Y {GameInvertY()}, InvertLookY {Plugin.InvertLookY.Value}).");
        }

        internal static void Exit(string why)
        {
            if (!Live) return;
            bool drawing = Drawing;
            Mode = State.Off;
            sFromArm = false;
            Shots.Stop();
            Scan.Leave();
            SuitActions.Restore();
            if (drawing) Look.Leave();          // armed: already left
            Plugin.Log.LogInfo($"[Director] director camera OFF ({why}).");
        }

        internal static void SetType(ShotType type) => Type = type;

        // Jump the free camera to a pose (a shot preset's planned position), at rest.
        internal static void SetPose(Vector3 position, Quaternion rotation, float fov)
        {
            Position = position;
            Rotation = rotation;
            Fov = Mathf.Clamp(fov, 4f, 100f);
            FromRotation(rotation);
            sRoll = 0f;
            Rotation = Quaternion.Euler(sPitch, sYaw, sRoll);
            sVelocity = Vector3.zero; sTurnRate = Vector3.zero;
        }

        static void FromRotation(Quaternion q)
        {
            var e = q.eulerAngles;
            sPitch = Mathf.Clamp(Mathf.DeltaAngle(0f, e.x), -89f, 89f);
            sYaw = e.y;
            sRoll = Mathf.DeltaAngle(0f, e.z);
        }

        static float Ease(float dt) => Plugin.Smoothing.Value <= 0f ? 1f : 1f - Mathf.Exp(-dt / (Plugin.Smoothing.Value * 0.33f));

        static void FreeInput(float dt)
        {
            // move, in the camera's own axes
            float speed = Plugin.MoveSpeed.Value * SpeedSteps[sSpeedStep];
            var wish = new Vector3(Pad.Stick(InputControlType.LeftStickX),
                                   Pad.Value(InputControlType.RightTrigger) - Pad.Value(InputControlType.LeftTrigger),
                                   Pad.Stick(InputControlType.LeftStickY));
            // keyboard as well: WASD, Space up, Left Ctrl down (the suit's actions are off, so nothing else takes them)
            wish += new Vector3((Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f),
                                (Input.GetKey(KeyCode.Space) ? 1f : 0f) - (Input.GetKey(KeyCode.LeftControl) ? 1f : 0f),
                                (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f));
            wish = Vector3.ClampMagnitude(wish, 1f);
            sVelocity = Vector3.Lerp(sVelocity, Rotation * wish * speed, Ease(dt));
            Position += sVelocity * dt;

            // look: slower when zoomed in, so the framing stays controllable
            float look = Plugin.LookSpeed.Value * Mathf.Clamp(Fov / 60f, 0.1f, 2f);
            // as the suit: the game's own Invert Y (Options > Controls), flipped once more by InvertLookY
            float invert = (GameInvertY() != Plugin.InvertLookY.Value) ? -1f : 1f;
            var wishTurn = new Vector3(-Pad.Stick(InputControlType.RightStickY) * invert * look,
                                       Pad.Stick(InputControlType.RightStickX) * look,
                                       ((Pad.Held(InputControlType.LeftBumper) ? 1f : 0f) - (Pad.Held(InputControlType.RightBumper) ? 1f : 0f)) * 25f);
            sTurnRate = Vector3.Lerp(sTurnRate, wishTurn, Ease(dt));
            sPitch = Mathf.Clamp(sPitch + sTurnRate.x * dt, -89f, 89f);
            sYaw += sTurnRate.y * dt;
            sRoll += sTurnRate.z * dt;
            Rotation = Quaternion.Euler(sPitch, sYaw, sRoll);

            Zoom(dt);
            if (Pad.Held(InputControlType.DPadRight)) Look.AddExposure(dt);
            if (Pad.Held(InputControlType.DPadLeft)) Look.AddExposure(-dt);

            if (Pad.Pressed(InputControlType.LeftStickButton))
            {
                sSpeedStep = (sSpeedStep + 1) % SpeedSteps.Length;
                Say($"speed {sSpeedStep + 1}/4: {Plugin.MoveSpeed.Value * SpeedSteps[sSpeedStep]:0.#} m/s.");
            }
            if (Pad.Pressed(InputControlType.RightStickButton)) { sRoll = 0f; Fov = sGameFov; sTurnRate.z = 0f; Say("horizon level, zoom reset."); }

            if (Pad.Pressed(InputControlType.Action1))
            {
                if (Presets.Pending) Presets.Accept();      // a shot from the list: keep this position, jump to the next
                else Slots.Add(new Key(Position, Rotation, Fov));
            }
            if (Pad.Pressed(InputControlType.Action2)) { sBHeldSince = Time.unscaledTime; sBCleared = false; }
            if (Pad.Held(InputControlType.Action2) && sBHeldSince >= 0f && !sBCleared && Time.unscaledTime - sBHeldSince > 0.8f)
            {
                Slots.Clear(); sBCleared = true;
            }
            if (Pad.Released(InputControlType.Action2))
            {
                if (!sBCleared && sBHeldSince >= 0f) Slots.RemoveLast();
                sBHeldSince = -1f;
            }

            if (Pad.Pressed(InputControlType.Action3))
            {
                Type = (ShotType)(((int)Type + 1) % 4);
                Say($"shot type: {Type}.");
            }
            // Y: tap = play now; hold = arm (the shot is set up here, and you go back to your suit to start it later).
            if (Pad.Pressed(InputControlType.Action4)) sYHeldSince = Time.unscaledTime;
            if (sYHeldSince >= 0f && Pad.Held(InputControlType.Action4) && Time.unscaledTime - sYHeldSince >= ArmHold)
            {
                sYHeldSince = -1f;
                Arm();
            }
            else if (sYHeldSince >= 0f && Pad.Released(InputControlType.Action4))
            {
                sYHeldSince = -1f;
                if (Shots.Start(Type))
                {
                    Mode = State.Shot; sFromArm = false;
                    if (Type == ShotType.FirstPerson)
                    {
                        // your own view: the director's clean picture off, its render slow and slow motion kept
                        var keep = (Look.Letterbox, Look.SlowMotion, Look.RenderSlow);
                        Look.Leave();
                        (Look.Letterbox, Look.SlowMotion, Look.RenderSlow) = keep;
                        Look.KeepSlowMotion();
                    }
                }
            }
        }

        // A script shot with "arm auto": armed as soon as it is called (for calling a shot from the pilot's seat, where
        // holding Y would open TheExpanse's weapon wheel).
        // onHit ("arm hit"): it rolls when an enemy round lands on your ship (TheExpanse's count), not when the ship moves.
        internal static void ArmNow(bool onHit = false)
        {
            if (Mode != State.Free) return;
            Arm();
            if (!onHit || Mode != State.Armed) return;
            sHitsAtArm = ShipHits();
            if (sHitsAtArm < 0) Warn("arm hit: TheExpanse's hit count was not found; the shot rolls when the ship moves, or on Back + Y.");
            else Say("the shot rolls when your ship is hit (or Back + Y). Back + RS click cancels.");
        }

        static int sHitsAtArm = -1;         // -1: not waiting for a hit
        static System.Reflection.PropertyInfo? sHits;
        static int ShipHits()
        {
            sHits ??= HarmonyLib.AccessTools.Property(HarmonyLib.AccessTools.TypeByName("TheExpanse.EnemyTurrets"), "ShipHits");
            return sHits?.GetValue(null) is int n ? n : -1;
        }

        static void Arm()
        {
            sHitsAtArm = -1;
            if (!Shots.Start(Type)) return;
            Mode = State.Armed;
            sFromArm = true;
            SuitActions.Restore();
            sArmedLook = (Look.Letterbox, Look.SlowMotion, Look.RenderSlow);
            Look.Leave();
            // what to watch for roll on motion: the shot's target, else (a path) the ship
            // (a first-person shot: you; it rolls when you start walking)
            sArmWatch = Type == ShotType.FirstPerson ? GameObject.Find("Player")?.transform : Shots.Target ?? (Survey.HaveShip ? Survey.ShipRoot : null);
            if (sArmWatch == null && Survey.FindShip(null, out _)) sArmWatch = Survey.ShipRoot;
            sArmWatchAt = sArmWatch != null ? sArmWatch.position : Vector3.zero;
            bool auto = Plugin.RollOnMotion.Value && sArmWatch != null;
            Say($"{Type} shot ARMED. You are back in your suit: get set (sit down, line up in your own view), then " +
                (auto ? $"it rolls by itself as soon as '{sArmWatch!.name}' moves (or Back + Y)." : "Back + Y rolls it.") + " Back + RS click cancels.");
        }

        static Transform? sArmWatch;
        static Vector3 sArmWatchAt;

        static void Roll()
        {
            Mode = State.Shot;
            Shots.Restart();
            if (Type != ShotType.FirstPerson) Look.Enter();
            (Look.Letterbox, Look.SlowMotion, Look.RenderSlow) = sArmedLook;     // as they were when the shot was armed
            Look.KeepSlowMotion();
            Say($"rolling the armed {Type} shot. Back + Y stops it.");
        }

        // The game's own Invert Y (Options > Controls), as the suit's look uses it.
        internal static bool GameInvertY()
        {
            try { return LynxControlsUserOptions.InvertYAxis; } catch { return false; }
        }

        static void Zoom(float dt)
        {
            float z = (Pad.Held(InputControlType.DPadDown) ? 1f : 0f) - (Pad.Held(InputControlType.DPadUp) ? 1f : 0f);
            if (z != 0f) Fov = Mathf.Clamp(Fov * Mathf.Exp(z * dt * 0.6f), 4f, 100f);
        }

        // Pad kept by the camera during a shot: Y stops, the D-pad zooms, the sticks adjust an orbit.
        static void ShotInput(float dt)
        {
            if (Pad.Pressed(InputControlType.Action4)) { StopShot(); return; }
            Zoom(dt);
            Shots.Adjust(Pad.Stick(InputControlType.LeftStickY), Pad.Stick(InputControlType.RightStickX), dt);
        }

        static void Combos()
        {
            if (Pad.Pressed(InputControlType.Action4) && Mode == State.Shot) { StopShot(); return; }
            if (Pad.Pressed(InputControlType.Action4) && Mode == State.Free) { Survey.Write(); return; }
            if (Pad.Pressed(InputControlType.Action1)) Look.ToggleLetterbox();
            if (Pad.Pressed(InputControlType.Action2)) Look.ToggleSlowMotion();
            if (Pad.Pressed(InputControlType.Action3)) { Look.OverlayOn = !Look.OverlayOn; Say($"overlay {(Look.OverlayOn ? "on" : "off")}."); }
            if (Pad.Pressed(InputControlType.LeftStickButton)) Look.ToggleRenderSlow();
            if (Pad.Pressed(InputControlType.RightBumper)) Look.ToggleBody();
            if (Pad.Pressed(InputControlType.LeftBumper) && Mode == State.Free) Presets.Next();
            if (Pad.Pressed(InputControlType.LeftTrigger)) Handheld.ToggleShake();
            if (Pad.Pressed(InputControlType.RightTrigger)) Handheld.SnapIn();
            if (Mode != State.Free) return;
            if (Pad.Pressed(InputControlType.DPadLeft)) Slots.Select(-1);
            if (Pad.Pressed(InputControlType.DPadRight)) Slots.Select(1);
            if (Pad.Pressed(InputControlType.DPadUp)) Slots.SetSeconds(Slots.Seconds + 1f);
            if (Pad.Pressed(InputControlType.DPadDown)) Slots.SetSeconds(Slots.Seconds - 1f);
        }

        // Back to the free camera where the shot left it.
        internal static void StopShot(string? why = null)
        {
            Shots.Stop();
            if (Mode != State.Shot) return;
            if (sFromArm) { sFromArm = false; Say(why ?? "shot stopped."); Exit("armed shot finished"); return; }
            bool wasFirstPerson = Type == ShotType.FirstPerson;
            Mode = State.Free;
            if (wasFirstPerson) Look.Enter();      // back to the director's clean picture
            FromRotation(Rotation);
            sVelocity = Vector3.zero; sTurnRate = Vector3.zero;
            Say(why ?? "shot stopped.");
        }

        // Called just before the frame is drawn: where the camera is this frame.
        internal static void Evaluate()
        {
            if (Mode == State.Shot) Shots.Evaluate(CameraDeltaTime);
        }

        // The camera runs on real time (slow motion slows only the world), except in render slow, where it slows too.
        static float CameraDeltaTime => Time.unscaledDeltaTime * Look.CameraTimeScale;
    }

    internal struct Key
    {
        internal Vector3 Position;
        internal Quaternion Rotation;
        internal float Fov;
        internal Key(Vector3 p, Quaternion r, float f) { Position = p; Rotation = r; Fov = f; }
    }
}
