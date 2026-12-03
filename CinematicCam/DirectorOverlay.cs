using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CinematicCam
{
    // On screen. Letterbox bars whenever they are on, shots included. In the free camera only:
    //   a panel at the top left: the shot type, the next step, the camera's settings and the controls of whichever was
    //   used last, the controller or the mouse and keyboard (Back + X or O: all controls, then no panel);
    //   the slot's path (blue) with numbered keyframes, the first green;
    //   for Orbit, Chase and Tripod a crosshair: green on something it can follow, orange on nothing;
    //   short messages at the bottom, and warnings big and red in the middle.
    // Nothing but the bars is ever drawn during a shot, so takes stay clean.
    internal static class DirectorOverlay
    {
        const string Gold = "#FFD34D", Blue = "#5CC8FF", Green = "#7CE38B", Orange = "#FFA04D", Gray = "#9AA4AE", White = "#FFFFFF";
        static readonly Color GoldC = new Color(1f, 0.83f, 0.3f), BlueC = new Color(0.36f, 0.78f, 1f), GreenC = new Color(0.49f, 0.89f, 0.55f),
                              OrangeC = new Color(1f, 0.63f, 0.3f);

        static GUIStyle? sText, sStep, sTitle, sSmall, sNumber, sToast, sWarn;
        static int sStylesFor;

        static void Styles()
        {
            if (sText != null && sStylesFor == Screen.height) return;
            sStylesFor = Screen.height;
            GUIStyle Make(float part, TextAnchor anchor = TextAnchor.UpperLeft, FontStyle font = FontStyle.Normal) =>
                new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(11, Mathf.RoundToInt(Screen.height * part)), richText = true, wordWrap = true, alignment = anchor, fontStyle = font };
            sTitle = Make(0.020f, font: FontStyle.Bold);
            sStep = Make(0.021f);
            sText = Make(0.0165f);
            sSmall = Make(0.0150f);
            sNumber = Make(0.0165f, TextAnchor.MiddleCenter, FontStyle.Bold);
            sToast = Make(0.021f, TextAnchor.MiddleCenter);
            sWarn = Make(0.033f, TextAnchor.MiddleCenter, FontStyle.Bold);
            sNumber.wordWrap = false;
        }

        static string C(string color, string text) => $"<color={color}>{text}</color>";
        static string Key(string name) => $"<color={Gold}><b>{name}</b></color>";      // a button or key
        static bool UsePad => Director.PadInUse;
        static string K(string pad, string keyboard) => Key(UsePad ? pad : keyboard);   // the one for what is in use
        static string PlayName => Plugin.PlayKey.Value.ToString();

        static void Box(Rect r, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        internal static void Draw()
        {
            if (!Director.Live || Event.current.type != EventType.Repaint) return;
            Styles();
            if (Director.Mode != Director.State.Shot) DrawWarning();
            if (Director.Mode == Director.State.Armed)
            {
                // seen through your own eyes while you get ready: just the reminder, never in a shot
                Panel(new List<(string, GUIStyle)>
                {
                    ($"{C(Orange, "SHOT ARMED")}  {C(Blue, Script.Active ? Script.Title : Director.Type.ToString())}", sTitle!),
                    (Script.Active && Script.Cue.Length > 0 ? Script.Cue : "Get ready.", sStep!),
                    ($"{K("Back + Y", PlayName)} starts it{(Plugin.RollOnMotion.Value ? C(Gray, "  (or it starts by itself when the ship moves)") : "")}", sText!),
                    ($"{K("Back + right stick click", Plugin.ToggleKey.Value.ToString())} cancels", sText!),
                }, OrangeC);
                return;
            }
            if (Look.Letterbox) Bars();
            if (Director.Mode != Director.State.Free) return;
            Toast();
            if (!Look.OverlayOn) return;

            GUI.color = new Color(BlueC.r, BlueC.g, BlueC.b, 0.85f);
            foreach (var p in Shots.Preview(120)) if (Project(p, out var at)) GUI.DrawTexture(new Rect(at.x - 2f, at.y - 2f, 4f, 4f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            for (int i = 0; i < Slots.Keys.Count; i++) Keyframe(Slots.Keys[i].Position, i);

            if (Menu.Open) { ShotList(); return; }
            bool tracks = Director.Type == Director.ShotType.Orbit || Director.Type == Director.ShotType.Chase || Director.Type == Director.ShotType.Tripod;
            bool onTarget = false;
            float away = 0f;
            if (tracks && !Script.Active)
            {
                onTarget = Shots.Aim(out var point, out _);
                if (onTarget) away = Vector3.Distance(Director.Position, point);
                Crosshair(onTarget, away);
            }

            var lines = new List<(string, GUIStyle)>
            {
                ("DIRECTOR CAMERA   " + Types(), sTitle!),
                (Next(tracks, onTarget, away), sStep!),
                (State(), sText!),
            };
            if (Calls.Typed.Length > 0) lines.Add(($"{C(Blue, $"Shot {Calls.Typed}_")}  {Key("Enter")} calls it", sStep!));
            if (Look.AllControls) lines.Add((AllControls(), sSmall!));
            else lines.Add(($"{K("Back + LB", "J")} {C(Gray, "shot list")}    {K("Back + X", "O")} {C(Gray, "all controls")}    {K("Back + right stick click", Plugin.ToggleKey.Value.ToString())} {C(Gray, "back to your suit")}", sSmall!));
            Panel(lines, GoldC);
        }

        // the shots of the script by name, around the chosen one, and what to do for it
        static void ShotList()
        {
            var shots = Menu.Shots;
            if (shots.Count == 0) return;
            int at = Mathf.Clamp(Menu.Index, 0, shots.Count - 1), rows = Mathf.Min(shots.Count, 14), first = Mathf.Clamp(at - rows / 2, 0, shots.Count - rows);
            var lines = new List<(string, GUIStyle)> { ($"SHOT LIST   {C(Gray, $"{at + 1} of {shots.Count}")}", sTitle!) };
            for (int i = first; i < first + rows; i++)
                lines.Add((i == at ? $"<b>{C(Blue, $"> {shots[i].title}")}</b>" : C(Gray, $"   {shots[i].title}"), sText!));
            lines.Add((shots[at].cue.Length > 0 ? shots[at].cue : " ", sStep!));
            lines.Add(($"{K("D-pad", "Up / Down")} {C(Gray, "choose")}    {K("A", "Enter")} {C(Gray, "set it up")}    {K("B", "Right click")} {C(Gray, "close")}", sSmall!));
            Panel(lines, BlueC);
        }

        // the four shot types, the chosen one lit
        static string Types()
        {
            var names = new[] { Director.ShotType.Path, Director.ShotType.Orbit, Director.ShotType.Chase, Director.ShotType.Tripod };
            var s = string.Join("   ", names.Select(t => t == Director.Type ? C(Blue, $"[ {t} ]") : C(Gray, t.ToString())));
            return names.Contains(Director.Type) ? s : s + "   " + C(Blue, $"[ {Director.Type} ]");
        }

        // what to do now
        static string Next(bool tracks, bool onTarget, float away)
        {
            string play = K("Y", PlayName), add = K("A", "Left click"), undo = K("B", "Right click"), type = K("X", "T"), stop = K("Back + Y", PlayName);
            string ends = $"\n{C(Gray, "Stop it with")} {stop}{C(Gray, ". Hold")} {play} {C(Gray, "to arm it and start it from your suit.")}";
            if (Script.Active) return $"{C(Blue, Script.Title)}  {Script.Cue}\n{C(Green, "Ready:")} {play} plays the shot." + ends;
            if (tracks)
            {
                string does = Director.Type == Director.ShotType.Orbit ? "circles it" : Director.Type == Director.ShotType.Chase ? "rides along with it" : "stays here and keeps it in view";
                return onTarget ? $"{C(Green, $"Target {away:0} m away.")} {play} plays the shot: the camera {does}." + ends
                                : $"{C(Orange, "Aim the crosshair at something")} to follow, or press {type} for another kind of shot.";
            }
            int n = Slots.Keys.Count;
            if (n == 0) return $"{C(Orange, "Step 1:")} fly to where the move starts and press {add}.\n{type} {C(Gray, "for the kinds of shot that need no keyframes.")}";
            if (n == 1) return $"{C(Orange, "Step 2:")} fly to where the move ends and press {add} again.\n{undo} {C(Gray, "takes the last one back.")}";
            return $"{C(Green, "Ready:")} {play} plays the move. {add} {C(Gray, "adds more,")} {undo} {C(Gray, "takes the last one back (hold: all).")}" + ends;
        }

        static string State()
        {
            var parts = new List<string>();
            void Value(string name, string value, bool changed = false) => parts.Add($"{C(Gray, name)} {C(changed ? Gold : White, value)}");
            if (Director.Type == Director.ShotType.Path)
            {
                Value("Slot", Slots.Current.ToString());
                Value("Keyframes", Slots.Keys.Count.ToString());
                Value("Length", $"{Slots.Seconds:0} s");
            }
            Value("Lens", $"{Director.Fov:0}°");
            Value("Speed", $"{Director.Speed:0.#} m/s");
            if (Mathf.Abs(Look.ExposureOffset) > 0.05f) Value("Exposure", $"{Look.ExposureOffset:+0.0;-0.0}", true);
            if (Look.SlowMotion) parts.Add(C(Orange, "<b>SLOW MOTION</b>"));
            if (Look.RenderSlow) parts.Add(C(Orange, $"<b>RENDER SLOW 1/{Look.RenderSlowFactor:0.#}</b>"));
            if (Look.Letterbox) parts.Add(C(Orange, "<b>BARS</b>"));
            return string.Join("    ", parts);
        }

        static string AllControls()
        {
            var rows = UsePad
                ? new[]
                {
                    ("Left stick", "move"), ("LT / RT", "down / up"), ("Right stick", "look"), ("LB / RB", "roll"), ("D-pad up / down", "zoom"),
                    ("D-pad left / right", "darker / brighter"), ("Left stick click", "speed"), ("Right stick click", "level, reset zoom"),
                    ("Back + D-pad left / right", "slot"), ("Back + D-pad up / down", "path length"), ("Back + A", "bars"), ("Back + B", "slow motion"),
                    ("Back + left stick click", "render slow"), ("Back + RB", "your suit"), ("Back + LT", "shake"), ("Back + RT", "snap zoom"),
                }
                : new[]
                {
                    ("W A S D", "move"), ("Ctrl / Space", "down / up"), ("Mouse", "look"), ("Q / E", "roll"), ("Wheel", "zoom"), (", / .", "darker / brighter"),
                    ("Shift", "speed"), ("R", "level, reset zoom"), ("Page Up / Down", "slot"), ("+ / -", "path length"), ("L", "bars"), ("M", "slow motion"),
                    ("N", "render slow"), ("H", "your suit"), ("K", "shake"), ("B", "snap zoom"),
                };
            var text = string.Join("    ", rows.Select(r => $"{Key(r.Item1)} {r.Item2}"));
            if (Script.Numbers.Any()) text += $"\n{K("Back + LB", "J")} shot list    {Key("Number + Enter")} calls a shot";
            return text + $"\n{K("Back + X", "O")} {C(Gray, "hides this panel")}    {K("Back + right stick click", Plugin.ToggleKey.Value.ToString())} {C(Gray, "back to your suit")}";
        }

        // ---- drawing ------------------------------------------------------------------------------------------------

        static float BarHeight => Look.Letterbox && Director.Mode != Director.State.Armed ?
            Mathf.Max(0f, (Screen.height - Screen.width / Mathf.Max(Plugin.LetterboxAspect.Value, 0.5f)) * 0.5f) : 0f;

        static void Panel(List<(string text, GUIStyle style)> lines, Color accent)
        {
            float pad = Screen.height * 0.012f, gap = Screen.height * 0.005f, left = Screen.height * 0.018f;
            float width = Mathf.Min(Screen.width - left * 2f, Screen.height * 0.82f), inner = width - pad * 2f;
            float height = pad * 2f - gap + lines.Sum(l => l.style.CalcHeight(new GUIContent(l.text), inner) + gap);
            var r = new Rect(left, left + BarHeight, width, height);
            Box(r, new Color(0.03f, 0.05f, 0.07f, 0.78f));
            Box(new Rect(r.x, r.y, Mathf.Max(3f, Screen.height * 0.003f), r.height), accent);
            float y = r.y + pad;
            foreach (var (text, style) in lines)
            {
                float h = style.CalcHeight(new GUIContent(text), inner);
                GUI.Label(new Rect(r.x + pad, y, inner, h), text, style);
                y += h + gap;
            }
        }

        // a short message at the bottom: what just happened (green edge), or why it could not (orange edge)
        static void Toast()
        {
            float leftFor = Director.MessageUntil - Time.unscaledTime;
            if (leftFor <= 0f || Director.Message.Length == 0 || Time.unscaledTime < Director.WarningUntil) return;
            float width = Mathf.Min(Screen.width * 0.6f, sToast!.CalcSize(new GUIContent(Director.Message)).x + Screen.height * 0.06f);
            float height = sToast.CalcHeight(new GUIContent(Director.Message), width) + Screen.height * 0.02f;
            var r = new Rect((Screen.width - width) * 0.5f, Screen.height * 0.88f - height - BarHeight, width, height);
            float fade = Mathf.Clamp01(leftFor / 0.4f);
            var accent = Director.MessageBad ? OrangeC : GreenC;
            Box(r, new Color(0.03f, 0.05f, 0.07f, 0.78f * fade));
            Box(new Rect(r.x, r.yMax - Mathf.Max(3f, Screen.height * 0.003f), r.width, Mathf.Max(3f, Screen.height * 0.003f)), new Color(accent.r, accent.g, accent.b, fade));
            GUI.color = new Color(1f, 1f, 1f, fade);
            GUI.Label(r, Director.Message, sToast);
            GUI.color = Color.white;
        }

        // a warning: big, red, centered, on a dark band (never during a shot)
        static void DrawWarning()
        {
            if (Time.unscaledTime >= Director.WarningUntil || Director.Warning.Length == 0) return;
            var band = new Rect(0, Screen.height * 0.38f, Screen.width, Screen.height * 0.24f);
            Box(band, new Color(0, 0, 0, 0.75f));
            GUI.color = new Color(1f, 0.25f, 0.2f, 1f);
            GUI.Label(new Rect(band.x + 40, band.y, band.width - 80, band.height), "WARNING\n" + Director.Warning, sWarn);
            GUI.color = Color.white;
        }

        static void Crosshair(bool on, float away)
        {
            float cx = Screen.width * 0.5f, cy = Screen.height * 0.5f, gap = Screen.height * 0.008f, arm = Screen.height * 0.014f, w = Mathf.Max(2f, Screen.height * 0.002f);
            var color = on ? GreenC : OrangeC;
            Box(new Rect(cx - gap - arm, cy - w * 0.5f, arm, w), color);
            Box(new Rect(cx + gap, cy - w * 0.5f, arm, w), color);
            Box(new Rect(cx - w * 0.5f, cy - gap - arm, w, arm), color);
            Box(new Rect(cx - w * 0.5f, cy + gap, w, arm), color);
            if (on) GUI.Label(new Rect(cx - 200f, cy + gap + arm, 400f, Screen.height * 0.03f), C(Green, $"{away:0} m"), sNumber);
        }

        static void Keyframe(Vector3 world, int i)
        {
            if (!Project(world, out var at)) return;
            float s = Screen.height * 0.022f;
            var color = i == 0 ? GreenC : GoldC;
            Box(new Rect(at.x - s * 0.5f, at.y - s * 0.5f, s, s), color);
            GUI.Label(new Rect(at.x - s, at.y - s, s * 2f, s * 2f), $"<color=#101418>{i + 1}</color>", sNumber);
        }

        static void Bars()
        {
            float bar = BarHeight;
            if (bar <= 0f) return;
            Box(new Rect(0, 0, Screen.width, bar), Color.black);
            Box(new Rect(0, Screen.height - bar, Screen.width, bar), Color.black);
        }

        // A world point on screen, from the director's pose (the main camera is back at the player's head by now).
        static bool Project(Vector3 world, out Vector2 at)
        {
            at = Vector2.zero;
            var v = Quaternion.Inverse(Director.Rotation) * (world - Director.Position);
            if (v.z <= 0.1f) return false;
            float f = 1f / Mathf.Tan(Director.Fov * 0.5f * Mathf.Deg2Rad);
            float aspect = Screen.width / (float)Screen.height;
            at = new Vector2((v.x / v.z * f / aspect * 0.5f + 0.5f) * Screen.width, (0.5f - v.y / v.z * f * 0.5f) * Screen.height);
            return at.x > -20f && at.y > -20f && at.x < Screen.width + 20f && at.y < Screen.height + 20f;
        }
    }
}
