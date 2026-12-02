using UnityEngine;

namespace CinematicCam
{
    // On screen: letterbox bars (whenever on, shots included); in free camera only, the status text, the slot's
    // keyframes (white) and its path (gray). Nothing but the bars is ever drawn during a shot, so takes stay clean.
    internal static class DirectorOverlay
    {
        static GUIStyle? sStyle, sWarnStyle;

        // a warning: big, red, centered, on a dark band (never during a shot)
        static void DrawWarning()
        {
            if (Time.unscaledTime >= Director.WarningUntil || Director.Warning.Length == 0) return;
            sWarnStyle ??= new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(18, Screen.height / 30), alignment = TextAnchor.MiddleCenter, wordWrap = true, fontStyle = FontStyle.Bold };
            var band = new Rect(0, Screen.height * 0.38f, Screen.width, Screen.height * 0.24f);
            GUI.color = new Color(0, 0, 0, 0.75f);
            GUI.DrawTexture(band, Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.25f, 0.2f, 1f);
            GUI.Label(new Rect(band.x + 40, band.y, band.width - 80, band.height), "WARNING\n" + Director.Warning, sWarnStyle);
            GUI.color = Color.white;
        }

        internal static void Draw()
        {
            if (!Director.Live || Event.current.type != EventType.Repaint) return;
            if (Director.Mode != Director.State.Shot) DrawWarning();
            if (Director.Mode == Director.State.Armed)
            {
                // seen through your own eyes while you get ready: just the reminder, never in a shot
                sStyle ??= new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(12, Screen.height / 60), richText = true };
                GUI.Label(new Rect(16, 16, Screen.width - 32, 60), $"<b>SHOT ARMED</b> ({Director.Type})  ·  Back + Y rolls it  ·  Back + RS click cancels", sStyle);
                return;
            }
            if (Look.Letterbox) Bars();
            if (Director.Mode != Director.State.Free || !Look.OverlayOn) return;

            GUI.color = new Color(0.6f, 0.6f, 0.6f, 0.8f);
            foreach (var p in Shots.Preview(120)) Dot(p, 3f);
            GUI.color = Color.white;
            foreach (var k in Slots.Keys) Dot(k.Position, 8f);

            sStyle ??= new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(12, Screen.height / 60), richText = true };
            string text =
                $"<b>DIRECTOR</b>  {Director.Type}  ·  slot {Slots.Current}: {Slots.Keys.Count} keys, {Slots.Seconds:0} s  ·  FOV {Director.Fov:0}  ·  " +
                $"EV {Look.ExposureOffset:+0.0;-0.0;0}{(Look.SlowMotion ? "  ·  SLOW" : "")}{(Look.RenderSlow ? $"  ·  RENDER SLOW 1/{Look.RenderSlowFactor:0.#}" : "")}\n" +
                "A key  B undo (hold: clear)  X shot type  Y play  ·  Back+: D-pad slot/length, A bars, B slow, LS render slow, X overlay, RB suit, LB next shot, RS leave" +
                "\nShot list: type its number + Enter" + (Presets.Typed.Length > 0 ? $"  ·  <b>shot {Presets.Typed}_</b>" : "");
            if (Presets.Active) text += "\n" + Presets.Status;
            if (Script.Active) text += "\n" + Script.Status;
            if (Time.unscaledTime < Director.MessageUntil) text += "\n" + Director.Message;
            var area = new Rect(16, 16, Screen.width - 32, Screen.height / 4f);
            GUI.color = new Color(0, 0, 0, 0.8f);
            GUI.Label(new Rect(area.x + 1, area.y + 1, area.width, area.height), StripTags(text), sStyle);
            GUI.color = Color.white;
            GUI.Label(area, text, sStyle);
        }

        static string StripTags(string s) => s.Replace("<b>", "").Replace("</b>", "");

        static void Bars()
        {
            float aspect = Mathf.Max(Plugin.LetterboxAspect.Value, 0.5f);
            float picture = Screen.width / aspect;
            float bar = (Screen.height - picture) * 0.5f;
            if (bar <= 0f) return;
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, bar), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(0, Screen.height - bar, Screen.width, bar), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        // A world point on screen, from the director's pose (the main camera is back at the player's head by now).
        static void Dot(Vector3 world, float size)
        {
            var v = Quaternion.Inverse(Director.Rotation) * (world - Director.Position);
            if (v.z <= 0.1f) return;
            float f = 1f / Mathf.Tan(Director.Fov * 0.5f * Mathf.Deg2Rad);
            float aspect = Screen.width / (float)Screen.height;
            float x = (v.x / v.z * f / aspect * 0.5f + 0.5f) * Screen.width;
            float y = (0.5f - v.y / v.z * f * 0.5f) * Screen.height;
            if (x < -size || y < -size || x > Screen.width + size || y > Screen.height + size) return;
            GUI.DrawTexture(new Rect(x - size * 0.5f, y - size * 0.5f, size, size), Texture2D.whiteTexture);
        }
    }
}
