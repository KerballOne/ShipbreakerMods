using System.Collections.Generic;
using BBI.Unity.Game;
using InControl;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TheExpanse
{
    // Flight Control's on-screen parts, kept small and around the edges of the screen, in the game's own HUD look (its
    // clean Rajdhani face, as on its ship-name and hazard banners, and its amber), with a soft drop shadow so they read
    // over a bright hull or planet.
    //   left edge:     the main drive's gauge (amber), its name above and the throttle below;
    //   right edge:    the thrusters' gauge (cyan, bold), name above, use below, attitude hold beside;
    //   top middle:    all bold: the speed (largest), right of it the prograde / retrograde bubble (where the ship is
    //                  going, seen out of the nose) and the turn rate; under the speed the acceleration (drive and
    //                  thrusters both give it);
    //   bottom middle: the flip and burn's progress, while it runs and briefly after.
    //   sit prompt:    near a command chair, the Interact button's own picture for the input last used (keyboard,
    //                  Xbox or PlayStation), as in the game's own prompts, and SIT AT THE CONTROLS.
    internal static class FlightHud
    {
        static readonly Color Amber = new Color(1f, 0.8f, 0.35f, 0.95f);
        static readonly Color DriveColor = new Color(1f, 0.6f, 0.2f, 0.9f);
        static readonly Color RcsColor = new Color(0.4f, 0.85f, 1f, 0.9f);
        static readonly Color FrameColor = new Color(0f, 0f, 0f, 0.3f);
        const float GaugeHeight = 280f, GaugeWidth = 14f, Edge = 36f;

        static GameObject? sCanvas;
        // the flight HUD's own canvas (over the suit's HUD, not faded with it): the tow truck's cutter HUDs go on it
        internal static Transform? CanvasTransform => sCanvas != null ? sCanvas.transform : null;
        static RectTransform? sReadout, sDriveFill, sRcsFill, sPrompt;
        static TextMeshProUGUI? sSetupText;
        static TextMeshProUGUI? sClock;
        static BBI.Unity.Game.UI.GameTimerUIController? sTimer;
        static TextMeshProUGUI? sTimerText;
        static float sNextTimerLook;
        static bool sClockLogged;
        static readonly System.Reflection.FieldInfo? sTimerTextField = HarmonyLib.AccessTools.Field(typeof(BBI.Unity.Game.UI.GameTimerUIController), "m_TimerText");
        static TextMeshProUGUI? sDriveText, sDrivePercent, sRcsText, sRcsPercent, sSpeedText, sTurnText, sAccelText, sAutoText, sPromptText, sPromptKey;
        static TextMeshProUGUI? sModeText, sAimText, sSystemsText, sDamageText;
        static RawImage? sAimDot, sTorpDot, sRailDot;
        static RectTransform? sAim, sPdcBar, sRail, sRailBar, sTorp, sTorpBar, sLootLayer;
        static TextMeshProUGUI? sToast;
        static readonly List<(RectTransform marker, TextMeshProUGUI text, TextMeshProUGUI count)> sLootMarkers = new List<(RectTransform, TextMeshProUGUI, TextMeshProUGUI)>();
        static readonly Color LootColor = new Color(0.45f, 1f, 0.55f, 0.95f);
        const int MaxLootMarkers = 12;
        const float LootMarkerRange = 3000f, ClusterSize = 50f;

        // A small diamond with its distance on each pickup within 3 km (nearest first), from the view the player sees.
        // A red hexagon with its distance on each live enemy turret (EnemyTurrets) in view, nearest first, while seated.
        static RectTransform? sEnemyLayer;
        static readonly List<(RectTransform marker, TextMeshProUGUI text)> sEnemyMarkers = new List<(RectTransform, TextMeshProUGUI)>();
        static readonly List<EnemyTurrets.Marker> sEnemyPositions = new List<EnemyTurrets.Marker>();
        static readonly Color EnemyCloseText = new Color(1f, 0.88f, 0.8f, 1f);
        static readonly Color SafeColor = new Color(0.35f, 1f, 0.45f, 0.95f);
        static TextMeshProUGUI? sThreatText;

        // The enemy line, over the damage list: "ENEMY TURRETS: 3 TRACKED  |  1 FIRING" while any has its gun on you or is
        // firing, "ENEMY TURRETS: SAFE ZONE" (green) in the safe bubble round the bay; else hidden.
        static void ShowThreat()
        {
            if (sThreatText == null) return;
            string line = "";
            Color color = EnemyColor;
            if (Plugin.EnemiesEnabled.Value)
            {
                if (EnemyTurrets.SafeNow) { line = "ENEMY TURRETS: SAFE ZONE"; color = SafeColor; }
                else if (EnemyTurrets.Tracked > 0 || EnemyTurrets.Firing > 0)
                {
                    // White line; a non-zero count and its word in yellow (tracked) or red (firing).
                    string tracked = $"{EnemyTurrets.Tracked} TRACKED", firing = $"{EnemyTurrets.Firing} FIRING";
                    if (EnemyTurrets.Tracked > 0) tracked = $"<color=#FFD633>{tracked}</color>";
                    if (EnemyTurrets.Firing > 0) firing = $"<color=#FF3830>{firing}</color>";
                    line = $"ENEMY TURRETS: {tracked}  |  {firing}";
                    color = ThreatBase;
                }
            }
            sThreatText.gameObject.SetActive(line.Length > 0);
            if (line.Length == 0) return;
            if (sThreatText.text != line) sThreatText.text = line;
            sThreatText.color = color;
        }
        static readonly Color EnemyColor = new Color(1f, 0.22f, 0.18f, 0.95f);
        static readonly Color ThreatBase = new Color(0.92f, 0.92f, 0.92f, 0.95f);
        const int MaxEnemyMarkers = 24;

        static void ShowEnemyMarkers()
        {
            if (sEnemyLayer == null) return;
            EnemyTurrets.Live(sEnemyPositions);
            bool any = FlightSeat.Seated && sEnemyPositions.Count > 0;
            sEnemyLayer.gameObject.SetActive(any);
            if (!any) return;
            var camera = Camera.main;
            if (camera == null || !Pdc.View(out var eye, out var view)) return;
            var size = ((RectTransform)sCanvas!.transform).rect.size;
            float half = size.y * 0.5f, halfW = size.x * 0.5f;
            float tanV = Mathf.Tan(FlightCamera.ViewFov(camera) * 0.5f * Mathf.Deg2Rad);
            sEnemyPositions.Sort((a, b) => (a.At - eye).sqrMagnitude.CompareTo((b.At - eye).sqrMagnitude));
            int shown = 0;
            bool blinkOn = Mathf.Repeat(Time.unscaledTime * 6f, 1f) < 0.5f;
            foreach (var m0 in sEnemyPositions)
            {
                var at = m0.At;
                if (shown >= MaxEnemyMarkers) break;
                var local = Quaternion.Inverse(view) * (at - eye);
                if (local.z <= 0.1f) continue;
                var place = new Vector2(local.x / local.z, local.y / local.z) / tanV * half;
                if (Mathf.Abs(place.x) > halfW || Mathf.Abs(place.y) > half) continue;
                while (sEnemyMarkers.Count <= shown)
                {
                    var m = Marker(sEnemyLayer, "hex", 18f, EnemyColor, Vector2.zero);
                    var t = Text("EnemyDistance", m, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -2f),
                                 new Vector2(120f, 20f), 13f, TextAlignmentOptions.Top, EnemyColor);
                    sEnemyMarkers.Add((m, t));
                }
                var (marker, text) = sEnemyMarkers[shown];
                marker.gameObject.SetActive(true);
                marker.anchoredPosition = place;
                float d = local.magnitude;
                text.text = d < 1000f ? $"{d:0} M" : $"{d / 1000f:0.0} KM";
                // its state: dim while idle, solid while its gun is on you, blinking fast while it fires; its distance
                // bright inside its close range of you
                var c = EnemyColor;
                c.a = m0.Firing ? (blinkOn ? 1f : 0.15f) : m0.Tracking ? 1f : 0.4f;
                var image = marker.GetComponent<RawImage>();
                if (image != null) image.color = c;
                text.color = m0.Close ? EnemyCloseText : new Color(EnemyColor.r, EnemyColor.g, EnemyColor.b, m0.Tracking || m0.Firing ? 1f : 0.5f);
                shown++;
            }
            for (int i = shown; i < sEnemyMarkers.Count; i++) sEnemyMarkers[i].marker.gameObject.SetActive(false);
        }

        static void ShowLootMarkers(bool any)
        {
            if (sLootLayer == null) return;
            // from the seat, or on foot with the scanner on in Objects mode
            any = any && (FlightSeat.Seated || LootGlow.ObjectScan);
            sLootLayer.gameObject.SetActive(any);
            if (!any) return;
            var camera = Camera.main;
            if (camera == null || !Pdc.View(out var eye, out var view)) return;
            var size = ((RectTransform)sCanvas!.transform).rect.size;
            float half = size.y * 0.5f, halfW = size.x * 0.5f;
            float tanV = Mathf.Tan(FlightCamera.ViewFov(camera) * 0.5f * Mathf.Deg2Rad);
            // clusters: everything within ClusterSize of a cluster's first member goes with it; one marker each, with
            // how many are left in it
            var clusters = new List<(Vector3 first, Vector3 sum, int count)>();
            foreach (var it in StationLoot.Items)
            {
                var p = it.Position;
                int found = -1;
                for (int c = 0; c < clusters.Count; c++)
                    if ((clusters[c].first - p).sqrMagnitude <= ClusterSize * ClusterSize) { found = c; break; }
                if (found < 0) clusters.Add((p, p, 1));
                else { var c = clusters[found]; clusters[found] = (c.first, c.sum + p, c.count + 1); }
            }
            var near = new List<(float d, Vector3 at, int count)>();
            foreach (var (_, sum, count) in clusters)
            {
                var at = sum / count;
                float d = Vector3.Distance(eye, at);
                if (d <= LootMarkerRange) near.Add((d, at, count));
            }
            near.Sort((a, b) => a.d.CompareTo(b.d));
            int shown = 0;
            foreach (var (d, at, count) in near)
            {
                if (shown >= MaxLootMarkers) break;
                var local = Quaternion.Inverse(view) * (at - eye);
                if (local.z <= 0.1f) continue;
                var place = new Vector2(local.x / local.z, local.y / local.z) / tanV * half;
                if (Mathf.Abs(place.x) > halfW || Mathf.Abs(place.y) > half) continue;
                while (sLootMarkers.Count <= shown)
                {
                    var m = Marker(sLootLayer, "hex", 20f, LootColor, Vector2.zero);
                    var t = Text("LootDistance", m, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -2f),
                                 new Vector2(120f, 20f), 14f, TextAlignmentOptions.Top, LootColor);
                    // how many are in the cluster, small inside the hexagon (none shown for one)
                    var n = Text("LootCount", m, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                                 new Vector2(20f, 20f), 11f, TextAlignmentOptions.Center, LootColor);
                    sLootMarkers.Add((m, t, n));
                }
                var (marker, text, countText) = sLootMarkers[shown];
                marker.gameObject.SetActive(true);
                marker.anchoredPosition = place;
                countText.text = count > 1 ? count.ToString() : "";
                text.text = (d < 1000f ? $"{d:0} M" : $"{d / 1000f:0.0} KM");
                shown++;
            }
            for (int i = shown; i < sLootMarkers.Count; i++) sLootMarkers[i].marker.gameObject.SetActive(false);
        }
        static TextMeshProUGUI? sTorpText;
        static readonly List<List<Image>> sTorpRows = new List<List<Image>>();
        static TextMeshProUGUI? sRailText, sRailCount, sPdcAmmo;
        static readonly List<Image> sRailSegments = new List<Image>();
        static readonly List<Image> sPdcSegments = new List<Image>();
        static RectTransform? sBubble, sPrograde, sRetrograde, sHoldIcon;
        static RectTransform? sHome, sHomeArrow;
        static TextMeshProUGUI? sHomeText;
        static readonly Color HomeColor = new Color(1f, 0.8f, 0.35f, 0.55f);
        static readonly Dictionary<string, Texture2D> sMarkers = new Dictionary<string, Texture2D>();
        const float BubbleSize = 46f, MarkerSize = 18f;
        static Image? sPromptIcon;
        static TMP_FontAsset? sFont;
        static Material? sShadowed;
        static bool sFontLogged;

        internal static void Reset()
        {
            FlightHints.Reset();
            FlightScanner.Reset();
            if (sCanvas != null) Object.Destroy(sCanvas);
            if (sShadowed != null) Object.Destroy(sShadowed);
            foreach (var m in sGlows.Values) if (m != null) Object.Destroy(m);
            sGlows.Clear();
            sCanvas = null;
            sShadowed = null;
            sReadout = sDriveFill = sRcsFill = sPrompt = null;
            sDriveText = sDrivePercent = sRcsText = sRcsPercent = sSpeedText = sTurnText = sAccelText = sAutoText = sPromptText = sPromptKey = null;
            sModeText = sAimText = sSystemsText = sDamageText = null;
            sAimDot = sTorpDot = sRailDot = null;
            sAim = sPdcBar = sRail = sRailBar = sTorp = sTorpBar = sLootLayer = null;
            sScalpelMark = sSawMark = null;
            sToast = null;
            sLootMarkers.Clear();
            sEnemyMarkers.Clear();
            sEnemyLayer = null;
            sThreatText = null;
            sGrappleText = null;
            sTorpText = null;
            sTorpRows.Clear();
            sRailText = sRailCount = sPdcAmmo = null;
            sRailSegments.Clear();
            sPdcSegments.Clear();
            sPdcCrosses.Clear();
            sBubble = sPrograde = sRetrograde = sHoldIcon = null;
            sHome = sHomeArrow = null;
            sTows.Clear();
            sSignal = null;
            sHomeText = null;
            sPromptIcon = null;
            sClock = null;
            sTimer = null; sTimerText = null;
            sNextTimerLook = 0f;
            sClockLogged = false;
        }

        // Every frame (LateUpdate).
        internal static void Frame()
        {
            bool readout = FlightModel.Flying;
            bool chair = !FlightSeat.Seated && FlightSeat.NearChair;
            string loot = StationLoot.NearText;
            bool prompt = chair || loot.Length > 0;
            bool beacon = Time.unscaledTime < EnemyTurrets.ToastUntil;
            bool toast = beacon || Time.unscaledTime < StationLoot.ToastUntil;
            bool markers = StationLoot.Any;
            string setup = ShipSetup.Status;
            // paused (the pause menu) or in a cutscene: nothing of it shown (the reticles and wheel copies are on it too)
            var state = GameSession.CurrentGameState;
            bool paused = state == GameSession.GameState.Paused || state == GameSession.GameState.NIS || GlassMode.On;   // Glass Mode: the game's HUD-off view
            if (paused || (!readout && !prompt && setup.Length == 0 && !toast && !markers))
            {
                if (sCanvas != null && sCanvas.activeSelf) sCanvas.SetActive(false);
                return;
            }
            if (sCanvas == null) Build();
            if (sCanvas == null) return;
            if (!sCanvas.activeSelf) sCanvas.SetActive(true);
            sReadout!.gameObject.SetActive(readout);
            sPrompt!.gameObject.SetActive(prompt);
            sSetupText!.gameObject.SetActive(setup.Length > 0);
            if (setup.Length > 0) sSetupText.text = setup;
            if (readout) ShowReadout();
            if (prompt) { ShowPrompt(); sPromptText!.text = chair ? "SIT AT THE CONTROLS" : loot; }
            sToast!.gameObject.SetActive(toast);
            if (toast) sToast.text = beacon ? EnemyTurrets.Toast : StationLoot.Toast;
            ShowLootMarkers(markers);
            ShowEnemyMarkers();
            ShowThreat();
            ShowClock(readout && FlightCamera.HudHidden);
            FlightHints.Frame(readout && FlightSeat.Seated);
        }

        // The shift clock, as on the suit HUD: copied from the game's timer text while the suit HUD is faded out (outside
        // and nose views), at the same place on the screen when that can be worked out, else top center.
        static void ShowClock(bool want)
        {
            if (sClock == null) return;
            if (want && sTimerText == null && Time.unscaledTime >= sNextTimerLook)
            {
                sNextTimerLook = Time.unscaledTime + 2f;
                sTimer = Object.FindObjectOfType<BBI.Unity.Game.UI.GameTimerUIController>();
                sTimerText = sTimer != null ? sTimerTextField?.GetValue(sTimer) as TextMeshProUGUI : null;
                if (sTimerText != null) sClock.fontSize = Mathf.Max(ClockSize, sTimerText.fontSize * 1.6f);
            }
            bool show = want && sTimerText != null && sTimerText.enabled && !string.IsNullOrEmpty(sTimerText.text);
            sClock.gameObject.SetActive(show);
            if (!show) return;
            sClock.text = sTimerText!.text;
            var color = sTimerText.color; color.a = 1f;
            sClock.color = color;
            PlaceClock();
        }

        static void PlaceClock()
        {
            var rect = (RectTransform)sClock!.transform;
            var gameCanvas = sTimerText!.canvas;
            var ourCanvas = sCanvas!.GetComponent<Canvas>();
            Vector2 local = default;
            bool placed = false;
            if (gameCanvas != null && ourCanvas != null)
            {
                var root = gameCanvas.rootCanvas;
                var camera = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
                var world = sTimerText.rectTransform.TransformPoint(sTimerText.rectTransform.rect.center);
                var screen = RectTransformUtility.WorldToScreenPoint(camera, world);
                placed = screen.x > 0f && screen.y > 0f && screen.x < Screen.width && screen.y < Screen.height
                         && RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)ourCanvas.transform, screen,
                                ourCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : ourCanvas.worldCamera, out local);
                if (!sClockLogged)
                {
                    sClockLogged = true;
                    Plugin.Log.LogInfo($"[Flight] shift clock copied from '{sTimerText.name}' on '{root.name}' ({root.renderMode}), " +
                                       $"{sTimerText.fontSize:0} pt, at screen {screen} of {Screen.width}x{Screen.height}: " +
                                       (placed ? "same place" : "off screen, top center instead") + ".");
                }
            }
            // the first row of the top: over the speed
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -ClockTop);
        }

        // ---- the readout -------------------------------------------------------------------------------------------

        static void ShowReadout()
        {
            SetFill(sDriveFill!, FlightModel.Throttle);
            SetFill(sRcsFill!, FlightModel.RcsLevel);
            sDrivePercent!.text = $"{FlightModel.Throttle * 100f:0}%";
            sRcsPercent!.text = $"{FlightModel.RcsLevel * 100f:0}%";
            sRcsText!.text = "";
            // attitude hold: a lock beside the turn rate
            sHoldIcon!.gameObject.SetActive(FlightModel.Holding);
            // speed and acceleration together (the drive and the thrusters both accelerate the ship)
            // top: turn rate, speed, acceleration (drive and thrusters both give it)
            sTurnText!.text = $"{FlightModel.TurnRate:0.0}°/s";
            sSpeedText!.text = $"{FlightModel.Speed:0.0} m/s";
            sAccelText!.text = $"{FlightModel.FeltAcceleration:0.00} m/s²  {FlightModel.FeltG:0.00} g";
            PlaceRowTwo();
            ShowBubble();
            ShowHome();
            ShowTow();
            string problem = ShipSystems.Problem;
            sSystemsText!.gameObject.SetActive(problem.Length > 0);
            // the ship's damage list, left of the middle
            string damage = ShipDamage.Text;
            sDamageText!.gameObject.SetActive(damage.Length > 0);
            if (damage.Length > 0 && sDamageText.text != damage) sDamageText.text = damage;
            if (problem.Length > 0) sSystemsText.text = problem;
            string auto = FlightModel.AutoStatus;
            sAutoText!.gameObject.SetActive(auto.Length > 0);
            if (auto.Length > 0)
            {
                sAutoText.text = auto.ToUpperInvariant();
                sAutoText.color = FlightModel.AutoActive ? RcsColor : Amber;
                sAutoText.fontStyle = FlightModel.AutoActive ? FontStyles.Bold : FontStyles.Normal;
            }
            // the weapon mode, over the flip and burn line (none at the helm)
            bool notice = Weapons.Allowed && Weapons.ShowingNotice;
            bool weapon = Weapons.Allowed && (Weapons.Mode != WeaponMode.Helm || notice);
            sModeText!.gameObject.SetActive(weapon);
            if (weapon) sModeText.text = notice ? Weapons.Notice
                : TowCutter.Active ? $"{Weapons.ModeName}  |  {(TowCutter.ScalpelInUse ? "SCALPEL" : "SAW")}"
                : Weapons.ModeName;
            ShowAmmo(weapon, notice);
            ShowAim();
            if (sGrappleText != null && sGrappleShownFrame != Time.frameCount && sGrappleText.gameObject.activeSelf) sGrappleText.gameObject.SetActive(false);
            ShowRailSight();
        }

        // The text's material: the dark drop shadow (underlay) and a bloom in the text's own color (glow), one per color.
        static readonly Dictionary<Color, Material> sGlows = new Dictionary<Color, Material>();

        static Material? Glowing(Color color)
        {
            if (sShadowed == null) return null;
            if (sGlows.TryGetValue(color, out var cached) && cached != null) return cached;
            var m = new Material(sShadowed) { name = "TheExpanse_HudGlow" };
            if (m.HasProperty("_GlowColor"))
            {
                m.EnableKeyword("GLOW_ON");
                m.SetColor("_GlowColor", new Color(color.r, color.g, color.b, 0.55f));
                m.SetFloat("_GlowOffset", 0.1f);
                m.SetFloat("_GlowInner", 0.1f);
                m.SetFloat("_GlowOuter", 0.75f);
                m.SetFloat("_GlowPower", 0.6f);
            }
            sGlows[color] = m;
            return m;
        }

        static readonly Color WeaponColor = new Color(1f, 0.6f, 0.15f, 0.95f);        // the PDCs' reticle: orange
        static readonly Color TargetRed = new Color(1f, 0.12f, 0.1f, 1f);           // a sight's dot with a target in it

        // The aim cursor where the aim point is on the screen, with the turrets' state.
        static void ShowAim()
        {
            Vector3 position = Vector3.zero; Quaternion rotation = Quaternion.identity;
            bool show = Weapons.Aiming && Camera.main != null && Pdc.View(out position, out rotation);
            bool torp = show && Weapons.Mode == WeaponMode.Torpedo && !Weapons.ArmsMode;     // the truck's arms: the plain reticle
            sAim!.gameObject.SetActive(show && !torp);
            sTorp!.gameObject.SetActive(torp);
            bool tow = show && TowTruck.Present && (Weapons.Mode == WeaponMode.Cutter || Weapons.Mode == WeaponMode.Grapple);
            if (!tow)
            {
                sScalpelMark?.gameObject.SetActive(false); sSawMark?.gameObject.SetActive(false); sAim.localScale = Vector3.one;
                var cursor = sAim.GetComponent<RawImage>(); if (cursor != null && cursor.color.a < 0.5f) { var cc = cursor.color; cc.a = WeaponColor.a; cursor.color = cc; }
            }
            if (!show) return;
            var size = ((RectTransform)sCanvas!.transform).rect.size;
            float half = size.y * 0.5f;
            float tanV = Mathf.Tan(FlightCamera.ViewFov(Camera.main!) * 0.5f * Mathf.Deg2Rad);
            var local = Quaternion.Inverse(rotation) * Pdc.CursorDirection(rotation);
            var place = local.z > 0.01f ? new Vector2(local.x / local.z, local.y / local.z) / tanV * half : Vector2.zero;
            // the reticle's half width, as the aim's tangent (the torpedo box's edge, the PDC ring): what the aim
            // samples for a target (torpedoes) and what the aim assist takes in (PDCs)
            Pdc.BoxTan = (torp ? 50f * 0.88f : 44f * 0.8f) * 0.5f / half * tanV;
            float d = Vector3.Distance(position, Pdc.AimPoint);
            string range = Pdc.AimHit ? (d < 1000f ? $"{d:0} M" : $"{d / 1000f:0.0} KM") : "";
            if (torp)
            {
                sTorp.anchoredPosition = place;
                ShowTorpBar();
                sTorpDot!.color = Pdc.AimHit ? TargetRed : TorpColor;
                sTorpText!.text = range;
                return;
            }
            sAim.anchoredPosition = place;
            if (tow) { ShowTowAim(position, rotation, half, tanV, range); return; }
            bool pdc = Weapons.Mode == WeaponMode.Pdc;
            sPdcBar!.gameObject.SetActive(pdc);
            sAimDot!.color = Pdc.AimHit ? TargetRed : WeaponColor;
            if (pdc)
            {
                ShowPdcBar();
                sAimText!.text = Pdc.Turrets.Count == 0 ? "NO PDCS" : range;
            }
            else sAimText!.text = "";
        }

        // The tow truck's tools. CUTTER: the cursor small (where the arms point), the scalpel's reticle (a ring, blue) and
        // the saw's (a bar, orange) each where its beam ends, bright while it cuts. GRAPPLE: the cursor larger, with the
        // distance, or what is held and how taut the line is.
        static RectTransform? sScalpelMark, sSawMark;
        static readonly Color ScalpelColor = new Color(0.55f, 0.85f, 1f, 0.95f), SawColor = new Color(1f, 0.6f, 0.2f, 0.95f);

        static void ShowTowAim(Vector3 eye, Quaternion view, float half, float tanV, string range)
        {
            sPdcBar!.gameObject.SetActive(false);
            bool cutter = Weapons.Mode == WeaponMode.Cutter;
            // the suit's own reticles, run by its own HUD code (TowStockHud); the HUD's own marks only where those are missing
            sAim!.localScale = Vector3.one * (cutter ? 0.4f : 1.6f);
            sAimDot!.color = Pdc.AimHit ? TargetRed : cutter ? Amber : TowColor;
            { var cursorImage = sAim.GetComponent<RawImage>(); if (cursorImage != null) { var cc = cursorImage.color; cc.a = WeaponColor.a; cursorImage.color = cc; } }
            bool stockCutters = TowStockHud.CuttersReady;
            PlaceMark(sScalpelMark, cutter && !stockCutters, TowCutter.Scalpel, eye, view, half, tanV, ScalpelColor);
            PlaceMark(sSawMark, cutter && !stockCutters, TowCutter.Saw, eye, view, half, tanV, SawColor);
            // the suit's own reticles in their place: the HUD's own cursor not drawn (its range text, a child, stays):
            // the cutters' HUDs at their beams, the grapple's crosshair at the aim
            if (cutter ? stockCutters : TowStockHud.GrappleReady)
            {
                sAim.localScale = Vector3.one;
                var cursor = sAim.GetComponent<RawImage>(); if (cursor != null) { var cc = cursor.color; cc.a = 0f; cursor.color = cc; }
                { var dc = sAimDot.color; dc.a = 0f; sAimDot.color = dc; }
            }
            sAimText!.text = "";
            if (cutter) return;
            // the grapple's state: under the mode's name, green when good, red when not
            bool good;
            string text;
            if (Time.unscaledTime < TowGrapple.StatusUntil) { text = TowGrapple.Status; good = true; }
            // over the limit, or something that can never be moved (fixed: the Master Jack, the bay, a hull the beam can't free)
            else if (TowGrapple.Holding && (TowGrapple.LoadTonnes > Mathf.Max(1f, Plugin.TowingGrappleLimit.Value) || TowGrapple.HeldFixed))
            { text = "MASS EXCEEDS TOWING CAPACITY"; good = false; }
            else if (TowGrapple.Holding) { text = $"HOLDING {TowGrapple.LoadTonnes:N0} T  |  {TowGrapple.State}"; good = true; }
            else
            {
                switch (TowStockHud.GrappleState)
                {
                    case "HookableInRange": text = range.Length > 0 ? $"IN RANGE  {range}" : "IN RANGE"; good = true; break;
                    case "HookableOutOfRange": text = range.Length > 0 ? $"OUT OF RANGE  {range}" : "OUT OF RANGE"; good = false; break;
                    case "NotHookable": text = "CAN'T GRAPPLE"; good = false; break;
                    default: text = range.Length > 0 ? range : "NO TARGET"; good = false; break;
                }
            }
            ShowGrappleText(text, good);
        }

        static TextMeshProUGUI? sGrappleText;
        static readonly Color GrappleBad = new Color(1f, 0.3f, 0.25f, 1f);

        static void ShowGrappleText(string text, bool good)
        {
            if (sGrappleText == null) return;
            if (!sGrappleText.gameObject.activeSelf) sGrappleText.gameObject.SetActive(true);
            if (sGrappleText.text != text) sGrappleText.text = text;
            sGrappleText.color = good ? TowColor : GrappleBad;
            sGrappleShownFrame = Time.frameCount;
        }
        static int sGrappleShownFrame = -1;

        static void PlaceMark(RectTransform? mark, bool on, TowCutter.Beam beam, Vector3 eye, Quaternion view, float half, float tanV, Color color)
        {
            if (mark == null) return;
            var local = Quaternion.Inverse(view) * (beam.End - eye);
            bool show = on && local.z > 0.1f && (beam.From - beam.End).sqrMagnitude > 0.01f;
            mark.gameObject.SetActive(show);
            if (!show) return;
            mark.anchoredPosition = new Vector2(local.x / local.z, local.y / local.z) / tanV * half;
            float alpha = beam.Firing ? 1f : beam.Hit ? 0.75f : 0.35f;
            var image = mark.GetComponent<RawImage>();
            if (image != null) { var c = color; c.a = alpha; image.color = c; }
            mark.localScale = Vector3.one * (beam.Firing ? 1.15f : 1f);
        }

        // The ammunition left for the weapon selected, under its name: just the number, green from half full, orange
        // from a fifth, red below. PDC, torpedoes and rail gun; hidden at the helm (and while a notice replaces the name).
        static void ShowAmmo(bool weaponShown, bool notice)
        {
            bool pdc = weaponShown && !notice && Weapons.Mode == WeaponMode.Pdc;
            bool torp = weaponShown && !notice && Weapons.Mode == WeaponMode.Torpedo && !Weapons.ArmsMode;
            bool rail = weaponShown && !notice && Weapons.Mode == WeaponMode.RailGun;
            // one line for the PDC and torpedo counts (only one is ever selected)
            sPdcAmmo!.gameObject.SetActive(pdc || torp);
            sRailCount!.gameObject.SetActive(rail);
            if (pdc) SetAmmo(sPdcAmmo, Ammo.PdcTotal, Ammo.PdcCapacity);
            if (torp)
            {
                int capacity = 0;
                foreach (var row in Torpedo.Rows) capacity += row.capacity;
                SetAmmo(sPdcAmmo, Torpedo.Left, capacity);
            }
            if (rail) SetAmmo(sRailCount, Ammo.Rail, Ammo.RailCapacity);
        }

        static readonly Color AmmoOrange = new Color(1f, 0.6f, 0.15f, 1f);     // green and red: the PDC squares' own (below)

        static void SetAmmo(TextMeshProUGUI text, int left, float capacity)
        {
            text.text = left.ToString("N0");
            float share = capacity > 0f ? left / capacity : 1f;
            text.color = share >= 0.5f ? AmmoGreen : share >= 0.2f ? AmmoOrange : AmmoRed;
        }

        static readonly Color TorpColor = new Color(0.78f, 0.45f, 1f, 0.95f);
        static readonly Color AmmoGreen = new Color(0.35f, 1f, 0.45f, 1f), AmmoYellow = new Color(1f, 0.85f, 0.2f, 1f),
            AmmoRed = new Color(1f, 0.2f, 0.15f, 1f), AmmoGray = new Color(0.55f, 0.55f, 0.55f, 1f);

        // Two rows (top tube, bottom tube), one segment per torpedo it held: bright while still there.
        static void ShowTorpBar()
        {
            var rows = Torpedo.Rows;
            for (int r = 0; r < rows.Count; r++)
            {
                if (sTorpRows.Count <= r) sTorpRows.Add(new List<Image>());
                var segments = sTorpRows[r];
                int capacity = rows[r].capacity, left = rows[r].left;
                while (segments.Count < capacity)
                {
                    var go = new GameObject("Torpedo", typeof(RectTransform));
                    go.transform.SetParent(sTorpBar, false);
                    var image = go.AddComponent<Image>();
                    image.raycastTarget = false;
                    AddShadow(go);
                    var rect = image.rectTransform;
                    rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
                    rect.pivot = new Vector2(0f, 1f);
                    rect.sizeDelta = new Vector2(TorpSegment, SegmentHeight);
                    segments.Add(image);
                }
                float width = capacity * TorpSegment + Mathf.Max(0, capacity - 1) * SegmentGap;
                for (int i = 0; i < segments.Count; i++)
                {
                    var image = segments[i];
                    image.gameObject.SetActive(i < capacity);
                    if (i >= capacity) continue;
                    image.rectTransform.anchoredPosition = new Vector2(-width / 2f + i * (TorpSegment + SegmentGap), -r * (SegmentHeight + SegmentGap));
                    var c = TorpColor;
                    c.a = i < left ? 1f : 0.12f;
                    image.color = c;
                }
            }
        }

        const float TorpSegment = 12f;

        static readonly Color RailColor = new Color(0.45f, 0.75f, 1f, 0.95f);
        const int RailSegments = 10;
        static readonly Color RailGreen = new Color(0.35f, 1f, 0.45f, 1f), RailRed = new Color(1f, 0.2f, 0.15f, 1f), RailYellow = new Color(1f, 0.85f, 0.2f, 1f);

        // The rail gun's sight where the ship's nose points (5 km out), its charge as segments, and its state.
        static void ShowRailSight()
        {
            Vector3 eye = Vector3.zero; Quaternion view = Quaternion.identity;
            bool show = Weapons.Allowed && Weapons.Mode == WeaponMode.RailGun && Camera.main != null && Pdc.View(out eye, out view);
            sRail!.gameObject.SetActive(show);
            if (!show) return;
            // on what the slug would strike (close or far), else 5 km out along the nose
            var size = ((RectTransform)sCanvas!.transform).rect.size;
            float half = size.y * 0.5f;
            float tanV = Mathf.Tan(FlightCamera.ViewFov(Camera.main!) * 0.5f * Mathf.Deg2Rad);
            var local = Quaternion.Inverse(view) * (RailGun.SightPoint() - eye);
            sRailDot!.color = RailGun.SightHit ? TargetRed : RailColor;
            bool ahead = local.z > 0.01f;
            sRail.gameObject.SetActive(ahead);
            if (!ahead) return;
            sRail.anchoredPosition = new Vector2(local.x / local.z, local.y / local.z) / tanV * half;
            while (sRailSegments.Count < RailSegments)
            {
                var go = new GameObject("Segment", typeof(RectTransform));
                go.transform.SetParent(sRailBar, false);
                var image = go.AddComponent<Image>();
                image.raycastTarget = false;
                AddShadow(go);
                var rect = image.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
                rect.pivot = new Vector2(0f, 1f);
                rect.sizeDelta = new Vector2(SegmentWidth, SegmentHeight);
                float width = RailSegments * SegmentWidth + (RailSegments - 1) * SegmentGap;
                rect.anchoredPosition = new Vector2(-width / 2f + sRailSegments.Count * (SegmentWidth + SegmentGap), 0f);
                sRailSegments.Add(image);
            }
            float reload = RailGun.ReloadLeft, total = Mathf.Max(0.2f, Plugin.WeaponsRailGunCooldown.Value);
            float fill = RailGun.Ready ? RailGun.Charge : 1f - reload / total;
            for (int i = 0; i < sRailSegments.Count; i++)
            {
                var c = RailColor;
                c.a = (i + 0.5f) / RailSegments <= fill ? (RailGun.Ready ? 1f : 0.45f) : 0.12f;
                sRailSegments[i].color = c;
            }
            // READY green; CHARGING yellow; fully charged and held: FIRE flashing red (let go to fire); just fired:
            // FIRING red a moment; then RELOADING and its time yellow
            bool flash = (Time.unscaledTime * 8f) % 2f < 1f;
            if (!RailGun.Ready && Time.time - RailGun.FiredAt < 0.8f) { sRailText!.text = "FIRING"; sRailText.color = RailRed; }
            else if (!RailGun.Ready) { sRailText!.text = $"RELOADING {reload:0.0} S"; sRailText.color = RailYellow; }
            else if (RailGun.Held && RailGun.Charge >= 1f) { sRailText!.text = "FIRE"; sRailText.color = flash ? RailRed : new Color(RailRed.r, RailRed.g, RailRed.b, 0.15f); }
            else if (RailGun.Charge > 0f) { sRailText!.text = "CHARGING"; sRailText.color = RailYellow; }
            else if (!Ammo.RailReady) { sRailText!.text = "OFFLINE"; sRailText.color = RailRed; }
            else if (Ammo.Rail <= 0) { sRailText!.text = "NO SLUGS"; sRailText.color = RailRed; }
            else { sRailText!.text = "READY"; sRailText.color = RailGreen; }
        }

        // One segment per turret: bright on target, dim while turning to it, faint when it can't see the aim point.
        const float SegmentWidth = 9f, SegmentHeight = 6f, SegmentGap = 3f, PdcSegment = 11f, PdcRing = 34f;

        // A PDC's square placed round the reticle where the gun sits on the ship: dorsal above, ventral below, port to
        // the left, starboard to the right; several on one side spread along it, the fore one first (upper or left).
        static Vector2 AroundReticle(IReadOnlyList<string> names, int index)
        {
            string Side(string n) => n.Contains("Dorsal") ? "top" : n.Contains("Ventral") ? "bottom" : n.Contains("Port") ? "left" : n.Contains("Stbd") || n.Contains("Starboard") ? "right" : "bottom";
            int Order(string n) => n.Contains("Fore") ? 0 : n.Contains("Mid") ? 1 : 2;
            string side = Side(names[index]);
            var same = new List<string>();
            foreach (var n in names) if (Side(n) == side) same.Add(n);
            same.Sort((a, b) => Order(a).CompareTo(Order(b)));
            int k = same.IndexOf(names[index]);
            float spread = (k - (same.Count - 1) / 2f) * (PdcSegment + SegmentGap + 2f);
            return side switch
            {
                "top" => new Vector2(spread, PdcRing),
                "bottom" => new Vector2(spread, -PdcRing),
                "left" => new Vector2(-PdcRing, -spread),
                _ => new Vector2(PdcRing, -spread),
            };
        }
        static readonly List<TextMeshProUGUI> sPdcCrosses = new List<TextMeshProUGUI>();

        static void ShowPdcBar()
        {
            // one segment for every PDC the ship had: a damaged or disconnected one (cut off, or its feed broken) stays,
            // gray with a red X over it
            var names = Pdc.Known;
            while (sPdcSegments.Count < names.Count)
            {
                var go = new GameObject("Segment", typeof(RectTransform));
                go.transform.SetParent(sAim, false);
                var image = go.AddComponent<Image>();
                image.raycastTarget = false;
                AddShadow(go);
                var x = Text("Broken", go.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                             new Vector2(PdcSegment * 1.6f, PdcSegment * 1.6f), PdcSegment * 1.5f, TextAlignmentOptions.Center, AmmoRed);
                x.fontStyle = FontStyles.Bold;
                x.text = "X";
                sPdcSegments.Add(image);
                sPdcCrosses.Add(x);
            }
            for (int i = 0; i < sPdcSegments.Count; i++)
            {
                var image = sPdcSegments[i];
                bool used = i < names.Count;
                image.gameObject.SetActive(used);
                if (!used) continue;
                var rect = image.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(PdcSegment, PdcSegment);
                rect.anchoredPosition = AroundReticle(names, i);
                string name = names[i];
                var turret = Pdc.Find(name);
                bool broken = turret == null || !Ammo.PdcReady(name);
                sPdcCrosses[i].gameObject.SetActive(broken);
                if (broken) { image.color = AmmoGray; continue; }
                // its color: rounds left (green over 50 %, yellow 20-50 %, red under 20 %, gray when empty); its
                // brightness: on target (full), turning to it, can't see it (faint)
                float left = Ammo.PdcFraction(name);
                var c = left <= 0f ? AmmoGray : left > 0.5f ? AmmoGreen : left >= 0.2f ? AmmoYellow : AmmoRed;
                c.a = turret!.State == TurretState.OnTarget ? 1f : turret.State == TurretState.Tracking ? 0.6f : 0.3f;
                // heat: flashing when hot (4 a second), fast when overheated (10 a second); dim while cooling down
                int heat = PdcFire.HeatFlash(name);
                if (heat > 0)
                {
                    float rate = heat == 2 ? 10f : 4f;
                    if (Mathf.Repeat(Time.unscaledTime * rate, 1f) >= 0.5f) c.a = 0.08f;
                    else c.a = 1f;
                }
                else if (PdcFire.IsCooling(name)) c.a *= 0.5f;
                image.color = c;
            }
        }

        // The top of the screen, in rows: the shift clock (outside views), then the speed, the heading bubble and the
        // turn rate centered together, then the acceleration in both units centered.
        const float ClockTop = 10f, ClockSize = 30f, RowTwoTop = 50f, RowThreeTop = 98f, SpeedSize = 30f, RowSize = 22f, RowGap = 16f;

        static void PlaceRowTwo()
        {
            float speed = sSpeedText!.preferredWidth, turn = sTurnText!.preferredWidth;
            float total = speed + RowGap + BubbleSize + RowGap + turn;
            float x = -total / 2f;
            sSpeedText.rectTransform.anchoredPosition = new Vector2(x, -RowTwoTop);
            x += speed + RowGap;
            sBubble!.anchoredPosition = new Vector2(x + BubbleSize / 2f, -RowTwoTop + 4f);
            x += BubbleSize + RowGap;
            sTurnText.rectTransform.anchoredPosition = new Vector2(x, -RowTwoTop - 6f);
            // the attitude-hold lock just right of the turn rate (left out of the centering, so the row stays put)
            x += turn + RowGap / 2f;
            sHoldIcon!.anchoredPosition = new Vector2(x + HoldIconSize / 2f, -RowTwoTop - 6f - RowSize * 0.62f);
        }

        const float HoldIconSize = 22f;

        static void SetFill(RectTransform fill, float level)
        {
            fill.sizeDelta = new Vector2(GaugeWidth - 2f, Mathf.Clamp01(level) * (GaugeHeight - 2f));
        }

        // ---- the sit prompt ----------------------------------------------------------------------------------------

        static void ShowPrompt()
        {
            var sprite = InteractSprite(out string fallback);
            sPromptIcon!.gameObject.SetActive(sprite != null);
            if (sprite != null) sPromptIcon.sprite = sprite;
            sPromptKey!.gameObject.SetActive(sprite == null);
            sPromptKey.text = $"[{fallback}]";
        }

        // The Interact button's picture for the input in use, from the game's own control-sprite lists (the same
        // lookup its button prompts make).
        static Sprite? InteractSprite(out string fallback)
        {
            bool pad = LynxControls.Instance != null && LynxControls.Instance.LastInputType == BindingSourceType.DeviceBindingSource;
            fallback = pad ? "X" : "F";
            try
            {
                if (!LynxConfigurableControlOptions.LoadableMappings.TryGetValue(GameplayActions.GameplayActionSet.Interact, out var mappings)) return null;
                var context = pad ? LynxConfigurableControlOptions.MappingContextFlags.Consoles : LynxConfigurableControlOptions.MappingContextFlags.PC;
                var key = pad ? LynxConfigurableControlOptions.ConfigKey.NoneGamepad : LynxConfigurableControlOptions.ConfigKey.None;
                foreach (var m in mappings)
                    if (m.IsPrimary && m.MainContext == context) { key = m.ConfigEnumVar.Value; break; }
                fallback = key.ToString();
                var lists = Main.Instance?.MainSettings?.ControlSpriteListAsset;
                if (lists == null) return null;
                Dictionary<LynxConfigurableControlOptions.ConfigKey, ControlSpriteAsset> sprites;
                if (!pad) sprites = lists.MKB_ControlSprites;
                else
                {
                    var device = InputManager.ActiveDevice;
                    bool playStation = device != null && device.DeviceStyle.ToString().StartsWith("PlayStation");
                    sprites = playStation ? lists.PS4_ControlSprites : lists.XboxOne_ControlSprites;
                }
                return sprites.TryGetValue(key, out var asset) && asset != null ? asset.Data.Sprite : null;
            }
            catch (System.Exception) { return null; }
        }

        // ---- building --------------------------------------------------------------------------------------------

        static void Build()
        {
            FindFont();
            sCanvas = new GameObject("TheExpanse_FlightHud");
            var canvas = sCanvas.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 400;
            var scaler = sCanvas.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            var readout = new GameObject("Readout", typeof(RectTransform));
            readout.transform.SetParent(sCanvas.transform, false);
            sReadout = (RectTransform)readout.transform;
            sReadout.anchorMin = Vector2.zero;
            sReadout.anchorMax = Vector2.one;
            sReadout.offsetMin = sReadout.offsetMax = Vector2.zero;

            // left edge: the drive, its name above, its percentage below
            sDriveFill = Gauge("Drive", sReadout, new Vector2(0f, 0.5f), new Vector2(Edge, 0f), DriveColor);
            sDriveText = Text("DriveName", sReadout, new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(Edge - 4f, GaugeHeight / 2f + 6f),
                              new Vector2(120f, 20f), 13f, TextAlignmentOptions.BottomLeft, DriveColor);
            sDriveText.text = "DRIVE";
            sDrivePercent = Text("DrivePercent", sReadout, new Vector2(0f, 0.5f), new Vector2(0f, 1f), new Vector2(Edge - 4f, -GaugeHeight / 2f - 6f),
                                 new Vector2(120f, 26f), 18f, TextAlignmentOptions.TopLeft, DriveColor);
            // right edge: the thrusters, name above, percentage below, turn rate and attitude hold beside
            sRcsFill = Gauge("Rcs", sReadout, new Vector2(1f, 0.5f), new Vector2(-Edge - GaugeWidth, 0f), RcsColor);
            var rcsName = Text("RcsName", sReadout, new Vector2(1f, 0.5f), new Vector2(1f, 0f), new Vector2(-Edge + 4f, GaugeHeight / 2f + 6f),
                               new Vector2(120f, 20f), 13f, TextAlignmentOptions.BottomRight, RcsColor);
            rcsName.text = "RCS";
            sRcsPercent = Text("RcsPercent", sReadout, new Vector2(1f, 0.5f), new Vector2(1f, 1f), new Vector2(-Edge + 4f, -GaugeHeight / 2f - 6f),
                               new Vector2(120f, 26f), 18f, TextAlignmentOptions.TopRight, RcsColor);
            sRcsText = Text("RcsText", sReadout, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-Edge - GaugeWidth - 12f, -GaugeHeight / 2f + 14f),
                            new Vector2(220f, 28f), 18f, TextAlignmentOptions.BottomRight, RcsColor);
            foreach (var cyan in new[] { rcsName, sRcsPercent, sRcsText }) cyan.fontStyle = FontStyles.Bold;
            // top middle: speed
            // top middle: speed in the middle; the heading marker and the turn rate to its right; the acceleration under
            // it; all bold
            sSpeedText = Text("Speed", sReadout, new Vector2(0.5f, 1f), new Vector2(0f, 1f), new Vector2(0f, -RowTwoTop),
                              new Vector2(260f, 40f), SpeedSize, TextAlignmentOptions.TopLeft, Amber);
            sTurnText = Text("Turn", sReadout, new Vector2(0.5f, 1f), new Vector2(0f, 1f), new Vector2(0f, -RowTwoTop - 6f),
                             new Vector2(200f, 30f), RowSize, TextAlignmentOptions.TopLeft, Amber);
            sAccelText = Text("Accel", sReadout, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -RowThreeTop),
                              new Vector2(520f, 30f), RowSize, TextAlignmentOptions.Top, Amber);
            foreach (var top in new[] { sSpeedText, sTurnText, sAccelText }) top.fontStyle = FontStyles.Bold;
            sBubble = Bubble(sReadout, new Vector2(0f, -RowTwoTop + 4f));
            sHoldIcon = Marker(sReadout, "lock", HoldIconSize, Amber, Vector2.zero);
            sHoldIcon.anchorMin = sHoldIcon.anchorMax = new Vector2(0.5f, 1f);
            sHoldIcon.gameObject.SetActive(false);
            // the bay marker (outside and nose views): a thin hexagon outline with the distance, over the bay or on the
            // screen's edge
            var home = new GameObject("Home", typeof(RectTransform));
            home.transform.SetParent(sReadout, false);
            sHome = (RectTransform)home.transform;
            sHome.anchorMin = sHome.anchorMax = sHome.pivot = new Vector2(0.5f, 0.5f);
            sHome.sizeDelta = new Vector2(34f, 34f);
            Marker(sHome, "hex", 34f, HomeColor, Vector2.zero);
            sHomeArrow = Marker(sHome, "arrow", 16f, HomeColor, Vector2.zero);
            sHomeText = Text("HomeDistance", sHome, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -2f),
                             new Vector2(160f, 22f), 16f, TextAlignmentOptions.Top, HomeColor);
            sHomeText.fontStyle = FontStyles.Bold;
            // towing: the ship to tow (one marker per loose section, made as needed in ShowTow)
            sTows.Clear();
            sSignal = null;
            // bottom middle: flip and burn
            sAutoText = Text("Auto", sReadout, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, Edge),
                             new Vector2(900f, 30f), 18f, TextAlignmentOptions.Bottom, Amber);
            // over everything there: what is out on the ship (ShipSystems), red
            // the ship's damage list: top left, a line a part (names colored by state; the header white)
            sDamageText = Text("ShipDamage", sReadout, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Edge, -40f),
                               new Vector2(560f, 260f), 16f, TextAlignmentOptions.TopLeft, Color.white);
            sDamageText.fontStyle = FontStyles.Bold;
            sThreatText = Text("EnemyThreat", sReadout, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Edge, -14f),
                               new Vector2(560f, 24f), 16f, TextAlignmentOptions.TopLeft, EnemyColor);
            sThreatText.fontStyle = FontStyles.Bold;
            sSystemsText = Text("ShipSystems", sReadout, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, Edge + 104f),
                                new Vector2(700f, 34f), 24f, TextAlignmentOptions.Bottom, new Color(1f, 0.25f, 0.2f, 1f));
            sSystemsText.fontStyle = FontStyles.Bold;
            // over it: the weapon's ammunition left (PDC, rail gun), and over that the weapon mode
            sModeText = Text("WeaponMode", sReadout, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, Edge + 58f),
                             new Vector2(500f, 40f), 28.8f, TextAlignmentOptions.Bottom, new Color(1f, 0.35f, 0.25f, 1f));
            sModeText.fontStyle = FontStyles.Bold;
            // under it in GRAPPLE mode: the grapple's state (where the PDC ammunition and rail gun count go in their modes)
            sGrappleText = Text("GrappleState", sReadout, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, Edge + 30f),
                                new Vector2(500f, 28f), 21.6f, TextAlignmentOptions.Bottom, TowColor);
            sGrappleText.fontStyle = FontStyles.Bold;
            sGrappleText.gameObject.SetActive(false);
            // the rail gun's sight: where the ship's nose points, with its charge under it
            sRail = Marker(sReadout, "railsight", 56f, RailColor, Vector2.zero);
            sRailDot = Marker(sRail, "dot", 56f, RailColor, Vector2.zero).GetComponent<RawImage>();
            var railBar = new GameObject("RailBar", typeof(RectTransform));
            railBar.transform.SetParent(sRail, false);
            sRailBar = (RectTransform)railBar.transform;
            sRailBar.anchorMin = sRailBar.anchorMax = new Vector2(0.5f, 0f);
            sRailBar.pivot = new Vector2(0.5f, 1f);
            sRailBar.anchoredPosition = new Vector2(0f, -6f);
            sRailText = Text("RailState", sRail, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -18f),
                             new Vector2(300f, 26f), 18f, TextAlignmentOptions.Top, RailColor);
            sRailText.fontStyle = FontStyles.Bold;
            sRailCount = Text("RailCount", sReadout, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, Edge + 30f),
                              new Vector2(300f, 28f), 21.6f, TextAlignmentOptions.Bottom, RailColor);   // 75% of the weapon name
            sRailCount.fontStyle = FontStyles.Bold;
            // the torpedoes' cursor: a purple box with bright corners and a dot; under it a bar per tube, then the range
            sTorp = Marker(sReadout, "torpsight", 50f, TorpColor, Vector2.zero);
            sTorpDot = Marker(sTorp, "dot", 50f, TorpColor, Vector2.zero).GetComponent<RawImage>();
            var torpBar = new GameObject("TorpBar", typeof(RectTransform));
            torpBar.transform.SetParent(sTorp, false);
            sTorpBar = (RectTransform)torpBar.transform;
            sTorpBar.anchorMin = sTorpBar.anchorMax = new Vector2(0.5f, 0f);
            sTorpBar.pivot = new Vector2(0.5f, 1f);
            sTorpBar.anchoredPosition = new Vector2(0f, -6f);
            sTorpText = Text("TorpRange", sTorp, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -27f),
                             new Vector2(300f, 26f), 18f, TextAlignmentOptions.Top, TorpColor);
            sTorpText.fontStyle = FontStyles.Bold;
            // the aim cursor (PDC and torpedo modes) and the turrets' state under it
            sAim = Marker(sReadout, "reticle", 44f, WeaponColor, Vector2.zero);
            // the tow truck's cutters' reticles (ShowTowAim)
            sScalpelMark = Marker(sReadout, "reticle", 30f, ScalpelColor, Vector2.zero);
            sSawMark = Marker(sReadout, "sawline", 70f, SawColor, Vector2.zero);
            sScalpelMark.gameObject.SetActive(false);
            sSawMark.gameObject.SetActive(false);
            sAimDot = Marker(sAim, "dot", 44f, WeaponColor, Vector2.zero).GetComponent<RawImage>();
            sAimText = Text("AimRange", sAim, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -26f),
                            new Vector2(300f, 26f), 18f, TextAlignmentOptions.Top, WeaponColor);
            sPdcAmmo = Text("PdcAmmo", sReadout, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, Edge + 30f),
                            new Vector2(300f, 28f), 21.6f, TextAlignmentOptions.Bottom, WeaponColor);   // 75% of the weapon name
            sPdcAmmo.fontStyle = FontStyles.Bold;
            var bar = new GameObject("PdcBar", typeof(RectTransform));
            bar.transform.SetParent(sAim, false);
            sPdcBar = (RectTransform)bar.transform;
            sPdcBar.anchorMin = sPdcBar.anchorMax = new Vector2(0.5f, 0f);
            sPdcBar.pivot = new Vector2(0.5f, 1f);
            sPdcBar.anchoredPosition = new Vector2(0f, -4f);
            sAimText.fontStyle = FontStyles.Bold;

            // sit prompt: under the middle of the screen, like the game's own interaction prompts
            var prompt = new GameObject("SitPrompt", typeof(RectTransform));
            prompt.transform.SetParent(sCanvas.transform, false);
            sPrompt = (RectTransform)prompt.transform;
            sPrompt.anchorMin = sPrompt.anchorMax = new Vector2(0.5f, 0.5f);
            sPrompt.pivot = new Vector2(0.5f, 0.5f);
            sPrompt.anchoredPosition = new Vector2(0f, -120f);
            sPrompt.sizeDelta = new Vector2(260f, 32f);
            var iconObject = new GameObject("Icon", typeof(RectTransform));
            iconObject.transform.SetParent(sPrompt, false);
            var iconRect = (RectTransform)iconObject.transform;
            iconRect.anchorMin = iconRect.anchorMax = iconRect.pivot = new Vector2(0f, 0.5f);
            iconRect.anchoredPosition = Vector2.zero;
            iconRect.sizeDelta = new Vector2(28f, 28f);
            sPromptIcon = iconObject.AddComponent<Image>();
            sPromptIcon.preserveAspect = true;
            iconObject.AddComponent<Shadow>().effectDistance = new Vector2(1f, -1f);
            sPromptKey = Text("Key", sPrompt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(40f, 28f), 16f,
                              TextAlignmentOptions.Left, Amber);
            sPromptText = Text("Label", sPrompt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(36f, 0f), new Vector2(220f, 28f), 16f,
                               TextAlignmentOptions.Left, Amber);
            sPromptText.text = "SIT AT THE CONTROLS";
            sPromptText.rectTransform.sizeDelta = new Vector2(420f, 28f);
            // what was just taken from a wreck, under the prompt
            sToast = Text("Toast", sCanvas.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -165f),
                          new Vector2(600f, 34f), 24f, TextAlignmentOptions.Center, LootColor);
            sToast.fontStyle = FontStyles.Bold;
            sToast.gameObject.SetActive(false);
            // the enemy turrets' red hexagons (full strength), under the loot layer
            var enemyLayer = new GameObject("EnemyMarkers", typeof(RectTransform));
            enemyLayer.transform.SetParent(sCanvas.transform, false);
            sEnemyLayer = (RectTransform)enemyLayer.transform;
            sEnemyLayer.anchorMin = Vector2.zero; sEnemyLayer.anchorMax = Vector2.one;
            sEnemyLayer.offsetMin = sEnemyLayer.offsetMax = Vector2.zero;
            var lootLayer = new GameObject("LootMarkers", typeof(RectTransform));
            lootLayer.transform.SetParent(sCanvas.transform, false);
            sLootLayer = (RectTransform)lootLayer.transform;
            // half see-through: the hexagons, their numbers and shadows together
            var lootGroup = lootLayer.AddComponent<CanvasGroup>();
            lootGroup.alpha = 0.5f;
            lootGroup.interactable = lootGroup.blocksRaycasts = false;
            sLootLayer.anchorMin = Vector2.zero; sLootLayer.anchorMax = Vector2.one;
            sLootLayer.offsetMin = sLootLayer.offsetMax = Vector2.zero;
            // setup mode: what is placed and the keys, one per line in the top left corner, under the HAB / SHIP / G
            // readout
            sSetupText = Text("Setup", sCanvas.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -170f),
                              new Vector2(500f, 220f), 16f, TextAlignmentOptions.TopLeft, Amber);
            sSetupText.fontStyle = FontStyles.Bold;
            sClock = Text("Clock", sCanvas.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -ClockTop),
                          new Vector2(300f, 40f), ClockSize, TextAlignmentOptions.Top, Amber);
            sClock.gameObject.SetActive(false);
            sCanvas.SetActive(false);
        }

        // The prograde / retrograde bubble, as seen looking out of the nose: the middle is dead ahead, the ring is 90
        // degrees off, up is the ship's up and right its starboard. The prograde marker (a circle with three ticks)
        // sits where the ship is going while that is ahead of it; past 90 degrees the retrograde marker (a circle with
        // an X) shows instead, where the ship is coming from. Neither shows while the ship is nearly still.
        static void ShowBubble()
        {
            var local = FlightModel.LocalVelocity;
            bool moving = FlightModel.Speed > 0.05f;
            bool ahead = local.z >= 0f;
            sPrograde!.gameObject.SetActive(moving && ahead);
            sRetrograde!.gameObject.SetActive(moving && !ahead);
            if (!moving) return;
            var dir = ahead ? local.normalized : -local.normalized;      // the marker's direction, in front of the nose
            float off = Mathf.Acos(Mathf.Clamp(dir.z, -1f, 1f)) * Mathf.Rad2Deg;   // 0..90 degrees from the nose
            var across = new Vector2(dir.x, dir.y);
            var place = across.sqrMagnitude > 1e-8f ? across.normalized * (off / 90f) * (BubbleSize * 0.5f - 2f) : Vector2.zero;
            (ahead ? sPrograde : sRetrograde)!.anchoredPosition = place;
        }

        // The work bay, seen from the outside (or nose) camera: a thin, semi-transparent hexagon outline with the distance
        // from the ship, over the bay when it is in view; otherwise on the screen's edge in its direction, with an arrow
        // pointing out. (The Hab can be pushed far from the bay; the bay stays put.)
        static Transform? sBay;
        static float sNextBayLook;

        static Transform? FindBay()
        {
            if (sBay != null) return sBay;
            if (Time.unscaledTime < sNextBayLook) return null;
            sNextBayLook = Time.unscaledTime + 5f;
            sBay = SceneLookup.Root(BackgroundConstants.BayRootObjectName);
            return sBay;
        }
        const float HomeMargin = 70f;

        static void ShowHome()
        {
            var hab = FlightCamera.OffSeat ? FindBay() : null;
            var camera = Camera.main;
            sHome!.gameObject.SetActive(hab != null && camera != null);
            if (hab == null || camera == null) return;
            var size = ((RectTransform)sCanvas!.transform).rect.size;
            float half = size.y * 0.5f;
            var local = Quaternion.Inverse(FlightCamera.CameraRotation) * (hab.position - FlightCamera.CameraPosition);
            float tanV = Mathf.Tan(FlightCamera.ViewFov(camera) * 0.5f * Mathf.Deg2Rad);
            float hw = size.x * 0.5f - HomeMargin, hh = half - HomeMargin;
            Vector2 place;
            bool onScreen = false;
            Vector2 direction;
            if (local.z > 0.01f)
            {
                place = new Vector2(local.x / local.z, local.y / local.z) / tanV * half;
                onScreen = Mathf.Abs(place.x) <= hw && Mathf.Abs(place.y) <= hh;
                direction = place;
            }
            else
            {
                place = Vector2.zero;
                direction = new Vector2(local.x, local.y);
                if (direction.sqrMagnitude < 1e-6f) direction = Vector2.down;
            }
            if (!onScreen)
            {
                var d = direction.normalized;
                float t = Mathf.Min(Mathf.Abs(d.x) > 1e-4f ? hw / Mathf.Abs(d.x) : float.MaxValue, Mathf.Abs(d.y) > 1e-4f ? hh / Mathf.Abs(d.y) : float.MaxValue);
                place = d * t;
                sHomeArrow!.anchoredPosition = d * 30f;
                sHomeArrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f);
            }
            sHomeArrow!.gameObject.SetActive(!onScreen);
            sHome.anchoredPosition = place;
            float distance = Vector3.Distance(FlightModel.ShipPosition, hab.position);
            sHomeText!.text = distance < 1000f ? $"{distance:0} m" : $"{distance / 1000f:0.0} km";
        }

        // Towing: the ship to tow, from the truck's seat (every view): a green box over each loose section's middle
        // (TowTruck.Sections: the heaviest by the ship's name, every other big enough piece the name with " (n)") with the
        // distance from the truck to the nearest side of its box; on the screen's edge with an arrow when out of view. The
        // section on the grapple beam is marked brighter and larger.
        sealed class TowMark { internal RectTransform Rect = null!, Arrow = null!; internal TextMeshProUGUI Text = null!; }
        static readonly List<TowMark> sTows = new List<TowMark>();
        static readonly Color TowColor = new Color(0.35f, 1f, 0.45f, 0.95f);
        static readonly Color TowHeldColor = new Color(0.8f, 1f, 0.85f, 1f);
        const float TowMarkerAlpha = 0.5f;

        static TowMark NewTowMark()
        {
            var tow = new GameObject("Tow", typeof(RectTransform));
            tow.transform.SetParent(sReadout, false);
            var rect = (RectTransform)tow.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(40f, 40f);
            Marker(rect, "railsight", 40f, TowColor, Vector2.zero);     // four corner brackets and a dot
            var mark = new TowMark { Rect = rect, Arrow = Marker(rect, "arrow", 18f, TowColor, Vector2.zero) };
            mark.Text = Text("TowDistance", rect, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -2f),
                             new Vector2(420f, 46f), 17f, TextAlignmentOptions.Top, TowColor);
            mark.Text.fontStyle = FontStyles.Bold;
            return mark;
        }

        // After the flight camera has moved this frame (the last LateUpdate step): the ship's markers placed again from
        // where the view is now (placed before it, they were a frame behind and shook while flying).
        internal static void AfterCamera()
        {
            if (sReadout == null || !sReadout.gameObject.activeInHierarchy) return;
            ShowTow();
        }

        // The hunt (SalvageAmbush, before the distress beacon): the ship's faint signal, only a rough way to it. A wide
        // amber ring where the signal seems to come from (off the ship by up to SignalErrorDegrees, wandering) with the
        // distance to the nearest km; on the screen's edge with an arrow when out of view.
        static TowMark? sSignal;
        static readonly Color SignalColor = new Color(1f, 0.8f, 0.35f, 0.6f);

        static void ShowSignal(Camera? camera)
        {
            Vector3 at = Vector3.zero;
            float km = 0f;
            bool show = camera != null && TowTruck.Piloting && Pdc.View(out _, out _) && EnemyTurrets.Signal(out at, out km);
            if (!show)
            {
                if (sSignal != null && sSignal.Rect.gameObject.activeSelf) sSignal.Rect.gameObject.SetActive(false);
                return;
            }
            if (sSignal == null)
            {
                var go = new GameObject("Signal", typeof(RectTransform));
                go.transform.SetParent(sReadout, false);
                var rect = (RectTransform)go.transform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(90f, 90f);
                Marker(rect, "ring", 90f, SignalColor, Vector2.zero);
                sSignal = new TowMark { Rect = rect, Arrow = Marker(rect, "arrow", 18f, SignalColor, Vector2.zero) };
                sSignal.Text = Text("SignalText", rect, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -2f),
                                    new Vector2(420f, 46f), 16f, TextAlignmentOptions.Top, SignalColor);
                sSignal.Text.fontStyle = FontStyles.Bold;
            }
            if (!sSignal.Rect.gameObject.activeSelf) sSignal.Rect.gameObject.SetActive(true);
            Pdc.View(out var eye, out var view);
            var size = ((RectTransform)sCanvas!.transform).rect.size;
            float half = size.y * 0.5f;
            float tanV = Mathf.Tan(FlightCamera.ViewFov(camera!) * 0.5f * Mathf.Deg2Rad);
            float hw = size.x * 0.5f - HomeMargin, hh = half - HomeMargin;
            var local = Quaternion.Inverse(view) * (at - eye);
            Vector2 place = Vector2.zero, direction;
            bool onScreen = false;
            if (local.z > 0.01f)
            {
                place = new Vector2(local.x / local.z, local.y / local.z) / tanV * half;
                onScreen = Mathf.Abs(place.x) <= hw && Mathf.Abs(place.y) <= hh;
                direction = place;
            }
            else
            {
                direction = new Vector2(local.x, local.y);
                if (direction.sqrMagnitude < 1e-6f) direction = Vector2.down;
            }
            if (!onScreen)
            {
                var d = direction.normalized;
                float t = Mathf.Min(Mathf.Abs(d.x) > 1e-4f ? hw / Mathf.Abs(d.x) : float.MaxValue, Mathf.Abs(d.y) > 1e-4f ? hh / Mathf.Abs(d.y) : float.MaxValue);
                place = d * t;
                sSignal.Arrow.anchoredPosition = d * 52f;
                sSignal.Arrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f);
            }
            sSignal.Arrow.gameObject.SetActive(!onScreen);
            sSignal.Rect.anchoredPosition = place;
            sSignal.Text.text = km >= 1f ? $"FAINT SIGNAL\n~{km:0} km" : "FAINT SIGNAL\n< 1 km";
        }

        static void ShowTow()
        {
            if (sReadout == null) return;
            var camera = Camera.main;
            ShowSignal(camera);
            // with SalvageAmbush: not until its distress beacon (its first hit)
            bool show = TowTruck.Piloting && TowTruck.TryTarget(out _) && EnemyTurrets.ShipMarked;
            show &= camera != null && Pdc.View(out _, out _);
            int count = show ? TowTruck.Sections.Count : 0;
            while (sTows.Count < count) sTows.Add(NewTowMark());
            for (int i = 0; i < sTows.Count; i++)
                if (sTows[i].Rect != null && sTows[i].Rect.gameObject.activeSelf != (i < count)) sTows[i].Rect.gameObject.SetActive(i < count);
            if (count == 0) return;
            Pdc.View(out var eye, out var view);
            var size = ((RectTransform)sCanvas!.transform).rect.size;
            float half = size.y * 0.5f;
            float tanV = Mathf.Tan(FlightCamera.ViewFov(camera!) * 0.5f * Mathf.Deg2Rad);
            float hw = size.x * 0.5f - HomeMargin, hh = half - HomeMargin;
            string name = TowSpawn.ShipName.Length > 0 ? TowSpawn.ShipName.ToUpperInvariant() : "TOW";
            var held = TowGrapple.HeldBody;
            for (int i = 0; i < count; i++)
            {
                var section = TowTruck.Sections[i];
                var mark = sTows[i];
                var box = section.Live;      // where it is this frame (measured 4 times a second, moved with its body)
                var local = Quaternion.Inverse(view) * (box.center - eye);
                Vector2 place, direction;
                bool onScreen = false;
                if (local.z > 0.01f)
                {
                    place = new Vector2(local.x / local.z, local.y / local.z) / tanV * half;
                    onScreen = Mathf.Abs(place.x) <= hw && Mathf.Abs(place.y) <= hh;
                    direction = place;
                }
                else
                {
                    place = Vector2.zero;
                    direction = new Vector2(local.x, local.y);
                    if (direction.sqrMagnitude < 1e-6f) direction = Vector2.down;
                }
                if (!onScreen)
                {
                    var d = direction.normalized;
                    float t = Mathf.Min(Mathf.Abs(d.x) > 1e-4f ? hw / Mathf.Abs(d.x) : float.MaxValue, Mathf.Abs(d.y) > 1e-4f ? hh / Mathf.Abs(d.y) : float.MaxValue);
                    place = d * t;
                    mark.Arrow.anchoredPosition = d * 32f;
                    mark.Arrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f);
                }
                mark.Arrow.gameObject.SetActive(!onScreen);
                mark.Rect.anchoredPosition = place;
                bool isHeld = held != null && section.Body == held;
                mark.Rect.localScale = Vector3.one * (isHeld ? 1.25f : 1f);
                var color = isHeld ? TowHeldColor : TowColor;
                color.a *= TowMarkerAlpha;          // see-through: the ship behind it shows
                foreach (var g in mark.Rect.GetComponentsInChildren<Graphic>(true)) if (g.color != color) g.color = color;
                float distance = Mathf.Sqrt(box.SqrDistance(FlightModel.ShipPosition));
                // and how fast that distance changes: + opening, - closing (its speed against the truck along the line to it)
                var truckAt = FlightModel.ShipPosition;
                var away = box.center - truckAt;
                var its = section.Body != null && !section.Body.isKinematic ? section.Body.GetPointVelocity(box.center) : Vector3.zero;
                float rate = away.sqrMagnitude > 1e-4f ? Vector3.Dot(its - FlightModel.PointVelocity(truckAt), away.normalized) : 0f;
                string rateText = Mathf.Abs(rate) < 0.05f ? "0.0 m/s" : $"{rate:+0.0;-0.0} m/s";
                // the ship's own name (as the ship selector shows it), " (n)" for a piece cut off it; its distance and that
                // speed under it
                mark.Text.text = (count > 1 ? $"{name} ({section.Number})" : name) + "\n" +
                                 (distance < 1000f ? $"{distance:0} m" : $"{distance / 1000f:0.0} km") + "  " + rateText;
            }
        }

        static RectTransform Bubble(RectTransform parent, Vector2 position)
        {
            var go = new GameObject("Bubble", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(BubbleSize, BubbleSize);
            Marker(rect, "ring", BubbleSize, new Color(0f, 0f, 0f, 0.35f), Vector2.zero, "ringfill");
            Marker(rect, "ring", BubbleSize, new Color(Amber.r, Amber.g, Amber.b, 0.6f), Vector2.zero);
            Marker(rect, "nose", 12f, new Color(Amber.r, Amber.g, Amber.b, 0.7f), Vector2.zero);
            sPrograde = Marker(rect, "prograde", MarkerSize, Amber, Vector2.zero);
            sRetrograde = Marker(rect, "retrograde", MarkerSize, DriveColor, Vector2.zero);
            return rect;
        }

        static RectTransform Marker(RectTransform parent, string shape, float size, Color color, Vector2 position, string? textureKey = null)
        {
            var go = new GameObject(shape, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(size, size);
            var image = go.AddComponent<RawImage>();
            image.texture = MarkerTexture(textureKey ?? shape);
            image.color = color;
            image.raycastTarget = false;
            AddShadow(go);
            return rect;
        }

        // 64 x 64 white shapes with soft edges, drawn once: the bubble's ring (and its dark fill), the nose cross, and the
        // prograde (circle with three ticks: up, left, right) and retrograde (circle with an X) markers.
        static Texture2D MarkerTexture(string shape)
        {
            if (sMarkers.TryGetValue(shape, out var have) && have != null) return have;
            const int N = 64;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "TheExpanse_Marker_" + shape };
            var px = new Color[N * N];
            float Line(float d, float width) => Mathf.Clamp01(1f - Mathf.Abs(d) / width);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v), a = 0f;
                    switch (shape)
                    {
                        case "ring": a = Line(r - 0.93f, 0.06f); break;
                        case "torpsight":   // a faint box, its corners bright, a dot in the middle
                        {
                            float au = Abs(u), av = Abs(v);
                            float edge = Mathf.Max(au, av);
                            a = Line(edge - 0.88f, 0.04f) * 0.35f;
                            bool nearCorner = au > 0.55f && av > 0.55f;
                            if (nearCorner) a = Mathf.Max(a, Line(edge - 0.88f, 0.07f));

                            break;
                        }
                        case "railsight":   // four corner brackets and a dot: the nose's line
                        {
                            float au = Abs(u), av = Abs(v);
                            bool corner = au > 0.55f && av > 0.55f && au < 0.95f && av < 0.95f;
                            if (corner) a = Mathf.Max(Line(au - 0.9f, 0.05f) * (av > 0.6f ? 1f : 0f), Line(av - 0.9f, 0.05f) * (au > 0.6f ? 1f : 0f));

                            break;
                        }
                        case "reticle":     // a ring with four ticks pointing in, and a dot
                            a = Line(r - 0.8f, 0.05f);
                            if (Abs(u) < 0.05f && Abs(v) > 0.45f && Abs(v) < 0.8f) a = Mathf.Max(a, Line(u, 0.05f));
                            if (Abs(v) < 0.05f && Abs(u) > 0.45f && Abs(u) < 0.8f) a = Mathf.Max(a, Line(v, 0.05f));

                            break;
                        case "ringfill": a = r < 0.93f ? 1f : 0f; break;
                        case "sawline":     // the saw's: a bar across, ticks at its ends, a dot in the middle
                            a = Abs(u) < 0.85f ? Line(v, 0.04f) : 0f;
                            if (Abs(Abs(u) - 0.85f) < 0.04f && Abs(v) < 0.25f) a = Mathf.Max(a, Line(Abs(u) - 0.85f, 0.04f));
                            a = Mathf.Max(a, Line(Mathf.Max(0f, r - 0.06f), 0.04f));
                            break;
                        case "dot": a = Line(Mathf.Max(0f, r - 0.05f), 0.03f); break;     // the sights' middle dot (its own image, to turn red)
                        case "nose":        // a small plus
                            a = Mathf.Max(Abs(u) < 0.9f ? Line(v, 0.12f) : 0f, Abs(v) < 0.9f ? Line(u, 0.12f) : 0f); break;
                        case "prograde":
                            a = Line(r - 0.5f, 0.1f);
                            if (Abs(u) < 0.08f && v > 0.5f) a = Mathf.Max(a, Line(u, 0.08f));          // tick up
                            if (Abs(v) < 0.08f && Abs(u) > 0.5f) a = Mathf.Max(a, Line(v, 0.08f));     // ticks left and right
                            break;
                        case "hex":         // a thin hollow hexagon (flat top)
                        {
                            float qx = Abs(u), qy = Abs(v);
                            float d = Mathf.Max(qx * 0.866f + qy * 0.5f, qy) - 0.8f;
                            a = Line(d, 0.06f);
                            break;
                        }
                        case "home":        // a house: a roof over a square body, a door cut out
                        {
                            bool body = Abs(u) < 0.55f && v > -0.8f && v < 0.15f && !(Abs(u) < 0.15f && v < -0.35f);
                            bool roof = v >= 0.05f && v < 0.85f && Abs(u) < (0.85f - v) * 1.15f;
                            a = body || roof ? 1f : 0f;
                            break;
                        }
                        case "lock":        // a padlock: a shackle arch over a solid body with a keyhole cut out
                        {
                            bool body = Abs(u) < 0.62f && v > -0.88f && v < 0.12f;
                            bool keyhole = (u * u + (v + 0.3f) * (v + 0.3f) < 0.02f) || (Abs(u) < 0.06f && v < -0.3f && v > -0.62f);
                            float sr = Mathf.Sqrt(u * u + (v - 0.12f) * (v - 0.12f));
                            float shackle = v >= 0.12f ? Line(sr - 0.38f, 0.11f) : (Abs(Abs(u) - 0.38f) < 0.11f && v > 0f ? Line(Abs(u) - 0.38f, 0.11f) : 0f);
                            a = Mathf.Max(body && !keyhole ? 1f : 0f, shackle);
                            break;
                        }
                        case "arrow":       // a triangle pointing up
                            a = v > -0.6f && v < 0.8f && Abs(u) < (0.8f - v) * 0.55f ? 1f : 0f;
                            break;
                        case "retrograde":
                            a = Line(r - 0.5f, 0.1f);
                            if (r < 0.95f) a = Mathf.Max(a, Mathf.Max(Line((u - v) * 0.7071f, 0.07f), Line((u + v) * 0.7071f, 0.07f)));
                            break;
                    }
                    px[y * N + x] = new Color(1f, 1f, 1f, a);
                }
            t.SetPixels(px);
            t.Apply(false, true);
            sMarkers[shape] = t;
            return t;
        }

        static float Abs(float f) => Mathf.Abs(f);

        // A thin vertical gauge centered on its edge: a faint frame, quarter ticks, the fill growing from the bottom.
        static RectTransform Gauge(string name, RectTransform parent, Vector2 anchor, Vector2 position, Color color)
        {
            // drop shadow: a soft dark copy of the gauge's outline just below and to the right, drawn first
            for (int k = 0; k < 2; k++)
                Box(name + "Shadow", parent, anchor, new Vector2(0f, 0.5f), position + new Vector2(2f + k, -2f - k),
                    new Vector2(GaugeWidth + 2f, GaugeHeight + 2f), new Color(0f, 0f, 0f, 0.28f));
            var frame = Box(name, parent, anchor, new Vector2(0f, 0.5f), position, new Vector2(GaugeWidth, GaugeHeight), FrameColor);
            frame.gameObject.AddComponent<Outline>().effectColor = new Color(color.r, color.g, color.b, 0.35f);
            for (int i = 1; i < 4; i++)
            {
                var tick = Box("Tick", frame, new Vector2(0f, 0f), new Vector2(0f, 0.5f), new Vector2(-3f, GaugeHeight * i / 4f), new Vector2(GaugeWidth + 6f, 1f),
                               new Color(color.r, color.g, color.b, 0.5f));
                var tickShadow = tick.gameObject.AddComponent<Shadow>();
                tickShadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
                tickShadow.effectDistance = new Vector2(1.5f, -1.5f);
                tickShadow.useGraphicAlpha = false;
            }
            var fill = Box("Fill", frame, Vector2.zero, Vector2.zero, new Vector2(1f, 1f), new Vector2(GaugeWidth - 2f, 0f), color);
            var fillShadow = fill.gameObject.AddComponent<Shadow>();
            fillShadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
            fillShadow.effectDistance = new Vector2(2f, -2f);
            fillShadow.useGraphicAlpha = false;
            return fill;
        }

        static RectTransform Box(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return rect;
        }

        // A drop shadow under a picture (the same offset and darkness as the texts').
        static void AddShadow(GameObject go)
        {
            var shadow = go.AddComponent<Shadow>();
            shadow.effectColor = ShadowColor;
            shadow.effectDistance = ShadowOffset;
            shadow.useGraphicAlpha = true;
        }

        static TextMeshProUGUI Text(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size, float fontSize,
                                    TextAlignmentOptions alignment, Color color, bool glow = true, bool shadow = true)
        {
            // the drop shadow: a dark copy, made first so it is drawn under the text, kept in step with it each frame
            TextMeshProUGUI? copy = null;
            if (shadow)
            {
                copy = Text(name + "Shadow", parent, anchor, pivot, position + ShadowOffset, size, fontSize, alignment, ShadowColor, glow: false, shadow: false);
                if (sPlain != null) copy.fontSharedMaterial = sPlain;
            }
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var text = go.AddComponent<TextMeshProUGUI>();
            if (sFont != null) text.font = sFont;
            var material = glow ? Glowing(color) : sShadowed;
            if (material != null) text.fontSharedMaterial = material;
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = color;
            text.enableWordWrapping = false;
            text.richText = true;
            text.raycastTarget = false;
            if (copy != null) go.AddComponent<DropShadow>().Copy = copy;
            return text;
        }

        static readonly Vector2 ShadowOffset = new Vector2(3f, -3f);
        static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.9f);
        static Material? sPlain;                // the font's own material, for the shadow copies (no glow)

        // Keeps a text's dark copy under it: same words, size, style and place (offset down-right), shown with it.
        sealed class DropShadow : MonoBehaviour
        {
            internal TextMeshProUGUI? Copy;
            TextMeshProUGUI? mText;
            RectTransform? mRect;
            string? mLast;

            void OnDisable() { if (Copy != null) Copy.gameObject.SetActive(false); }

            void LateUpdate()
            {
                if (Copy == null) return;
                mText ??= GetComponent<TextMeshProUGUI>();
                mRect ??= (RectTransform)transform;
                if (mText == null) return;
                bool show = mText.isActiveAndEnabled && mText.color.a > 0.01f;
                if (Copy.gameObject.activeSelf != show) Copy.gameObject.SetActive(show);
                if (!show) return;
                // the shadow: the same words without their colors (a color tag would tint the shadow too)
                if (mLast != mText.text) { mLast = mText.text; Copy.text = System.Text.RegularExpressions.Regex.Replace(mLast, "</?color[^>]*>", ""); }
                Copy.fontSize = mText.fontSize;
                Copy.fontStyle = mText.fontStyle;
                Copy.alignment = mText.alignment;
                var c = ShadowColor; c.a *= mText.color.a;
                Copy.color = c;
                var r = Copy.rectTransform;
                r.anchorMin = mRect.anchorMin; r.anchorMax = mRect.anchorMax; r.pivot = mRect.pivot;
                r.sizeDelta = mRect.sizeDelta;
                r.anchoredPosition = mRect.anchoredPosition + ShadowOffset;
            }
        }

        // The suit HUD's own face and look: its speed readout's font and material (as on the suit's velocity and
        // acceleration). Failing that Rajdhani (the game's ship-name and hazard banners), then whatever most of its
        // on-screen text uses. Its material gets a soft dark underlay (the drop shadow) and a glow (the bloom).
        static readonly System.Reflection.FieldInfo? sVelocityField = HarmonyLib.AccessTools.Field(typeof(VelocityUIController), "m_VelocityTextField");
        static string sFontFrom = "a search";
        static TMP_FontAsset? sSuitFont;
        static Material? sSuitMaterial;

        static void FindFont()
        {
            sFont = null;
            Material? baseMaterial = null;
            // the suit HUD's speed readout (VelocityUIController): its font and its material. Looked for inactive too
            // (the suit HUD is hidden while seated, so a HUD built in the seat found none and fell back to Rajdhani),
            // and kept once found: the same font for every HUD built after
            if (sSuitFont == null)
                foreach (var velocity in Resources.FindObjectsOfTypeAll<VelocityUIController>())
                    if (velocity != null && sVelocityField?.GetValue(velocity) is TMP_Text speed && speed.font != null)
                    {
                        sSuitFont = speed.font;
                        sSuitMaterial = speed.fontSharedMaterial;
                        sFontFrom = $"the suit's speed readout '{speed.name}'";
                        break;
                    }
            if (sSuitFont != null)
            {
                sFont = sSuitFont;
                baseMaterial = sSuitMaterial;
            }
            else { sFontLogged = false; sFontFrom = "a fallback (the suit HUD's readout is not loaded)"; }    // say so each time
            string[] wanted = { "Rajdhani-SemiBold", "Rajdhani-Medium", "Rajdhani-Regular" };
            var fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();    // only font assets: a handful
            foreach (var name in wanted)
            {
                if (sFont != null) break;
                foreach (var f in fonts) if (f != null && f.name.StartsWith(name)) { sFont = f; break; }
                if (sFont != null) break;
            }
            if (sFont == null)
            {
                var counts = new Dictionary<TMP_FontAsset, int>();
                foreach (var t in Object.FindObjectsOfType<TextMeshProUGUI>())
                    if (t != null && t.font != null && t.isActiveAndEnabled)
                        counts[t.font] = counts.TryGetValue(t.font, out int n) ? n + 1 : 1;
                int best = 0;
                foreach (var pair in counts) if (pair.Value > best) { best = pair.Value; sFont = pair.Key; }
            }
            if (sFont == null) sFont = TMP_Settings.defaultFontAsset;
            if (baseMaterial == null && sFont != null) { baseMaterial = sFont.material; sFontFrom = "its font asset"; }
            if (baseMaterial != null)
            {
                sPlain = baseMaterial;
                sShadowed = new Material(baseMaterial) { name = "TheExpanse_HudShadowed" };
                sShadowed.EnableKeyword("UNDERLAY_ON");
                sShadowed.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.9f));
                sShadowed.SetFloat("_UnderlayOffsetX", 0.7f);
                sShadowed.SetFloat("_UnderlayOffsetY", -0.7f);
                sShadowed.SetFloat("_UnderlayDilate", 0.2f);
                sShadowed.SetFloat("_UnderlaySoftness", 0.5f);
            }
            if (!sFontLogged)
            {
                sFontLogged = true;
                var shader = baseMaterial != null ? baseMaterial.shader : null;
                Plugin.Log.LogInfo($"[Flight] readout font: '{(sFont != null ? sFont.name : "none")}' from {sFontFrom}, material '{(baseMaterial != null ? baseMaterial.name : "none")}', shader '{(shader != null ? shader.name : "none")}' " +
                                   $"(glow {(sShadowed != null && sShadowed.HasProperty("_GlowColor") ? "yes" : "NO")}, shadow {(sShadowed != null && sShadowed.HasProperty("_UnderlayColor") ? "yes" : "NO")}).");
            }
        }
    }
}
