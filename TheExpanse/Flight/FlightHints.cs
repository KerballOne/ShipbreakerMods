using System.Collections.Generic;
using System.Reflection;
using BBI.Unity.Game;
using HarmonyLib;
using InControl;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ConfigKey = BBI.Unity.Game.LynxConfigurableControlOptions.ConfigKey;

namespace TheExpanse
{
    // While flying: which key or button does what, as rows like the suit HUD's own "SCANNER [+]" and "HELMET LIGHT [+]",
    // in the screen's bottom left corner. Each row is a copy of the suit HUD's scanner prompt: its label and its button
    // picture (a ContextualButtonPrompt, 'ControlSprite'), each copied with its pictures and text kept and its scripts taken
    // off. The label's text is swapped for the flight action's name and the picture for the bound input's, from the game's
    // own control-sprite lists (the same lookup the stock prompt makes).
    internal static class FlightHints
    {
        sealed class Row
        {
            internal RectTransform Root = null!;
            internal TMP_Text? Label;
            internal Transform? Button;                                 // the copied prompt (the picture and what is around it)
            internal Image? Glyph;
            internal readonly List<Image> Extra = new List<Image>();   // a chord's further inputs, right of the first
        }

        const float Margin = 28f, Gap = 10f, ChordGap = 4f;

        static readonly System.Type? tPrompt = AccessTools.TypeByName("BBI.Unity.Game.ContextualButtonPrompt");
        static readonly FieldInfo? fAction = tPrompt != null ? AccessTools.Field(tPrompt, "m_GameplayAction") : null;
        static readonly FieldInfo? fLabel = tPrompt != null ? AccessTools.Field(tPrompt, "m_LocPromptLabel") : null;
        static readonly FieldInfo? fTarget = tPrompt != null ? AccessTools.Field(tPrompt, "m_SpriteTargetImage") : null;
        static readonly FieldInfo? fPromptImage = tPrompt != null ? AccessTools.Field(tPrompt, "m_PromptImage") : null;

        static Component? sPrompt;                   // the suit's scanner prompt (the button)
        static TMP_Text? sLabel;                     // its label
        static string sGlyphPath = "";
        static float sLabelScale = 1f, sButtonScale = 1f;   // their sizes, in our canvas's units
        static float sNextLook;
        static bool sMissingLogged;
        static readonly List<Row> sRows = new List<Row>();
        static RectTransform? sLayer;

        internal static void Reset()
        {
            if (sLayer != null) Object.Destroy(sLayer.gameObject);
            sLayer = null;
            sRows.Clear();
            sPrompt = null; sLabel = null;
            sNextLook = 0f;
        }

        internal static void Frame(bool flying)
        {
            var canvas = FlightHud.CanvasTransform as RectTransform;
            if (!flying || canvas == null || !Plugin.FlightHints.Value) { if (sLayer != null) sLayer.gameObject.SetActive(false); return; }
            if (!FindTemplate(canvas)) return;
            if (sLayer == null)
            {
                var go = new GameObject("TheExpanse_FlightHints", typeof(RectTransform));
                go.transform.SetParent(canvas, false);
                sLayer = (RectTransform)go.transform;
                sLayer.anchorMin = sLayer.anchorMax = sLayer.pivot = Vector2.zero;
                sLayer.sizeDelta = Vector2.zero;
                sLayer.anchoredPosition = Vector2.zero;
            }
            if (!sLayer.gameObject.activeSelf) sLayer.gameObject.SetActive(true);

            bool pad = LynxControls.Instance != null && LynxControls.Instance.LastInputType == BindingSourceType.DeviceBindingSource;
            int shown = 0;
            float y = Margin;
            foreach (var (label, action) in Wanted())
            {
                var chord = FlightControls.FirstChord(action, pad);
                if (chord == null || chord.Length == 0) continue;
                var row = RowAt(shown);
                if (row == null) break;
                float height = Fill(row, label, chord, pad);
                row.Root.anchoredPosition = new Vector2(Margin, y + height / 2f);
                y += height * 1.25f;
                shown++;
            }
            for (int i = shown; i < sRows.Count; i++) if (sRows[i].Root.gameObject.activeSelf) sRows[i].Root.gameObject.SetActive(false);
        }

        // what the current mode's inputs are, the mode's own at the bottom
        static List<(string, FlightAction)> Wanted()
        {
            var list = new List<(string, FlightAction)>();
            switch (Weapons.Mode)
            {
                case WeaponMode.Helm:
                    list.Add(("HOLD ATTITUDE", FlightAction.HoldAttitude));
                    list.Add(("FLIP AND BURN", FlightAction.FlipAndBurn));
                    list.Add(("CUT THROTTLE", FlightAction.CutThrottle));
                    break;
                case WeaponMode.Cutter:
                    list.Add(("SCALPEL", FlightAction.Fire));
                    list.Add(("SAW", FlightAction.FireLeft));
                    list.Add(("ROTATE SAW", FlightAction.SawTurn));
                    break;
                case WeaponMode.Grapple:
                    list.Add(("GRAPPLE", FlightAction.Fire));
                    list.Add(("RELEASE", FlightAction.GrappleRelease));
                    break;
                default:
                    list.Add(("FIRE", FlightAction.Fire));
                    break;
            }
            list.Add(("WEAPONS", FlightAction.WeaponWheel));
            list.Add(("CHANGE VIEW", FlightAction.ChangeView));
            list.Add(("STAND UP", FlightAction.StandUp));
            return list;
        }

        // The row's label and button picture(s) set and laid out left to right, centered on the row's middle; its height.
        static float Fill(Row row, string label, ConfigKey[] chord, bool pad)
        {
            if (!row.Root.gameObject.activeSelf) row.Root.gameObject.SetActive(true);
            var sprites = new Sprite?[chord.Length];
            bool all = true;
            for (int i = 0; i < chord.Length; i++) { sprites[i] = SpriteOf(chord[i], pad); all &= sprites[i] != null; }

            float x = 0f, height = 0f;
            if (row.Label != null)
            {
                string text = all ? label : $"{label} [{string.Join("+", System.Array.ConvertAll(chord, FlightControls.InputName)).ToUpperInvariant()}]";
                if (row.Label.text != text) row.Label.text = text;
                var r = row.Label.rectTransform;
                r.localPosition = Vector3.zero;
                float s = r.localScale.x;
                x = row.Label.preferredWidth * s + Gap;
                height = Mathf.Max(height, row.Label.preferredHeight * s);
            }
            if (row.Button == null || row.Glyph == null) return height > 0f ? height : 24f;
            row.Button.gameObject.SetActive(all);
            if (!all) return height > 0f ? height : 24f;
            row.Glyph.sprite = sprites[0];
            // a chord: the further inputs' pictures right of the first, each a copy of it
            while (row.Extra.Count < chord.Length - 1)
                row.Extra.Add(Object.Instantiate(row.Glyph.gameObject, row.Glyph.transform.parent, false).GetComponent<Image>());
            var first = row.Glyph.rectTransform;
            for (int i = 0; i < row.Extra.Count; i++)
            {
                var img = row.Extra[i];
                bool on = i + 1 < chord.Length;
                if (img.gameObject.activeSelf != on) img.gameObject.SetActive(on);
                if (!on) continue;
                img.sprite = sprites[i + 1];
                img.rectTransform.anchoredPosition = first.anchoredPosition + new Vector2((i + 1) * (first.rect.width + ChordGap), 0f);
            }
            // the button's pictures, wherever they sit in it, moved so they start right after the label, centered
            if (Bounds(row.Button, row.Root, out var min, out var max))
            {
                var shift = new Vector3(x - min.x, -(min.y + max.y) / 2f, 0f);
                row.Button.localPosition += shift;
                height = Mathf.Max(height, max.y - min.y);
            }
            return height > 0f ? height : 24f;
        }

        // The drawn pictures under an object, as a box in another object's units.
        static bool Bounds(Transform under, Transform frame, out Vector2 min, out Vector2 max)
        {
            min = new Vector2(float.MaxValue, float.MaxValue); max = new Vector2(float.MinValue, float.MinValue);
            var corners = new Vector3[4];
            bool any = false;
            foreach (var g in under.GetComponentsInChildren<Graphic>(false))
            {
                if (!g.enabled) continue;
                g.rectTransform.GetWorldCorners(corners);
                foreach (var c in corners)
                {
                    var p = frame.InverseTransformPoint(c);
                    min = Vector2.Min(min, p); max = Vector2.Max(max, p);
                }
                any = true;
            }
            return any;
        }

        // The input's picture for the device in use, from the game's control-sprite lists.
        static Sprite? SpriteOf(ConfigKey key, bool pad)
        {
            try
            {
                var lists = Main.Instance?.MainSettings?.ControlSpriteListAsset;
                if (lists == null) return null;
                Dictionary<ConfigKey, ControlSpriteAsset> sprites;
                if (!FlightControls.IsPad(key)) sprites = lists.MKB_ControlSprites;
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

        static Row? RowAt(int i)
        {
            while (sRows.Count <= i)
            {
                var row = MakeRow();
                if (row == null) return null;
                sRows.Add(row);
            }
            return sRows[i];
        }

        static Row? MakeRow()
        {
            if (sPrompt == null || sLayer == null) return null;
            var go = new GameObject("TheExpanse_Hint", typeof(RectTransform));
            go.transform.SetParent(sLayer, false);
            var root = (RectTransform)go.transform;
            root.anchorMin = root.anchorMax = Vector2.zero;
            root.pivot = new Vector2(0f, 0.5f);
            root.sizeDelta = Vector2.zero;
            var row = new Row { Root = root };
            if (sLabel != null)
            {
                var label = Copy(sLabel.gameObject, root, sLabelScale);
                row.Label = label.GetComponent<TMP_Text>();
                if (row.Label != null)
                {
                    var r = row.Label.rectTransform;
                    r.anchorMin = r.anchorMax = new Vector2(0f, 0.5f);
                    r.pivot = new Vector2(0f, 0.5f);
                    row.Label.alignment = TextAlignmentOptions.MidlineLeft;
                    row.Label.enableWordWrapping = false;
                    row.Label.overflowMode = TextOverflowModes.Overflow;
                }
            }
            var button = Copy(sPrompt.gameObject, root, sButtonScale);
            row.Button = button.transform;
            row.Glyph = (sGlyphPath.Length == 0 ? button.transform : button.transform.Find(sGlyphPath))?.GetComponent<Image>();
            return row;
        }

        // A copy of a piece of the suit's HUD, its scripts taken off (made under a switched-off holder so none of them
        // wake), its size on the screen kept.
        static GameObject Copy(GameObject source, Transform parent, float scale)
        {
            var holder = new GameObject("TheExpanse_HintHolder");
            holder.SetActive(false);
            var go = Object.Instantiate(source, holder.transform, false);
            go.name = "TheExpanse_Copy_" + source.name;
            for (int pass = 0; pass < 3; pass++)
                foreach (var b in go.GetComponentsInChildren<Component>(true))
                {
                    if (b == null || b is Transform || b is CanvasRenderer || b is Graphic || b is Mask || b is RectMask2D || b is CanvasGroup) continue;
                    bool last = b is Canvas, middle = b is GraphicRaycaster;
                    if ((pass == 0 && (last || middle)) || (pass == 1 && last)) continue;
                    Object.DestroyImmediate(b);
                }
            foreach (var g in go.GetComponentsInChildren<CanvasGroup>(true)) { g.alpha = 1f; g.ignoreParentGroups = false; }
            go.SetActive(true);
            go.transform.SetParent(parent, false);
            Object.Destroy(holder);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 0.5f);
            rect.localScale = Vector3.one * scale;
            rect.localRotation = Quaternion.identity;
            rect.localPosition = Vector3.zero;
            return go;
        }

        static string PathFrom(Transform root, Transform t)
        {
            var names = new List<string>();
            for (; t != null && t != root; t = t.parent) names.Add(t.name);
            if (t == null) return "";
            names.Reverse();
            return string.Join("/", names);
        }

        // The suit's scanner prompt, its label (the prompt's own, else the text nearby reading SCAN...), and their sizes.
        static bool FindTemplate(RectTransform canvas)
        {
            if (sPrompt != null) return true;
            if (tPrompt == null || fAction == null || Time.unscaledTime < sNextLook) return false;
            sNextLook = Time.unscaledTime + 2f;
            Component? scanner = null;
            var all = new List<Component>();
            foreach (var o in Resources.FindObjectsOfTypeAll(tPrompt))
            {
                if (!(o is Component c) || c == null || !c.gameObject.scene.IsValid()) continue;
                all.Add(c);
                if (fAction.GetValue(c)?.ToString() == "ActivateScanner") scanner = c;
            }
            if (scanner == null)
            {
                if (!sMissingLogged)
                {
                    sMissingLogged = true;
                    Plugin.Log.LogWarning($"[Flight] key hints: the suit HUD's scanner prompt was not found among {all.Count} button prompt(s): " +
                                          string.Join(", ", all.ConvertAll(c => $"'{c.name}' ({fAction.GetValue(c)})")) + ".");
                }
                return false;
            }
            var root = scanner.transform;
            var target = fTarget?.GetValue(scanner);
            var glyph = target != null ? Traverse.Create(target).Property("Image").GetValue() as Image : null;
            if (glyph == null || !glyph.transform.IsChildOf(root)) glyph = fPromptImage?.GetValue(scanner) as Image;
            if (glyph != null && !glyph.transform.IsChildOf(root)) glyph = null;
            if (glyph == null) glyph = root.GetComponentInChildren<Image>(true);
            sGlyphPath = glyph != null ? PathFrom(root, glyph.transform) : "";

            TMP_Text? label = (fLabel?.GetValue(scanner) as Component)?.GetComponent<TMP_Text>();
            for (var up = root.parent; label == null && up != null && up != root.root; up = up.parent)
                foreach (var t in up.GetComponentsInChildren<TMP_Text>(true))
                    if (t != null && t.text != null && t.text.ToUpperInvariant().Contains("SCAN")) { label = t; break; }

            var theirs = scanner.GetComponentInParent<Canvas>()?.rootCanvas;
            var ours = canvas.GetComponent<Canvas>();
            if (theirs == null || ours == null) return false;
            float k = theirs.scaleFactor / Mathf.Max(1e-4f, ours.scaleFactor);
            float unit = Mathf.Max(1e-6f, theirs.transform.lossyScale.x);
            sButtonScale = root.lossyScale.x / unit * k;
            sLabelScale = label != null ? label.transform.lossyScale.x / unit * k : 1f;
            sPrompt = scanner;
            sLabel = label;
            Plugin.Log.LogInfo($"[Flight] key hints copied from the suit HUD's scanner prompt '{PathFrom(root.root, root)}' (picture '{sGlyphPath}') " +
                               $"and its label '{(label != null ? PathFrom(label.transform.root, label.transform) + "' \"" + label.text + "\"" : "none found'")}.");
            return true;
        }
    }
}
