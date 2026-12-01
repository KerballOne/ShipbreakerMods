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
            internal readonly List<Image> Extra = new List<Image>();   // further inputs' pictures, right of the first
            internal readonly List<TMP_Text> Words = new List<TMP_Text>();  // words between the pictures ("+", "or")
            internal readonly List<Image> Rings = new List<Image>();       // hold rings around pictures
        }

        // one piece of a row's line: a picture (maybe held: ringed) or a word (maybe the low dash of "1 - 4")
        sealed class Token
        {
            internal Sprite? Sprite;
            internal string? Word;
            internal float Gap;
            internal bool Hold, Low;
        }

        // items in a row: the picture before it is held; the mouse (moved, no button)
        const string Hold = "\u0001hold", Mouse = "\u0001mouse";
        const float LowDash = 0.3f;                         // the dash's drop, x a picture's height
        const float MarkSize = 0.28f, MarkGap = 0.08f;      // the held mark: x a picture's height, its gap below it
        // the game's own pictures (ui-base): a solid triangle (turned to point down: the held mark, as its D-Pad Down
        // picture has one under the pad), and the mouse outline with no button lit (the sibling of the left and right
        // button pictures the hints show)
        const string HoldSprite = "TriangleFull@64px", MouseSprite = "Mouse Outline";

        // One row: its label, then in order the inputs it names (each a chord: inputs held together) and words between
        // them. Shown when it names at least one input (or is marked to show without: the mouse's look).
        sealed class Hint
        {
            internal string Label = "";
            internal readonly List<(ConfigKey[]? chord, string? word)> Items = new List<(ConfigKey[]?, string?)>();
            internal bool HasInput, Always;
        }

        const float Margin = 28f, Gap = 10f, ChordGap = 2f, GroupGap = 8f;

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
        static readonly List<Row> sLeftRows = new List<Row>(), sRightRows = new List<Row>();
        static RectTransform? sLayer, sLeft, sRight;

        internal static void Reset()
        {
            if (sLayer != null) Object.Destroy(sLayer.gameObject);
            sLayer = sLeft = sRight = null;
            sLeftRows.Clear(); sRightRows.Clear();
            sPrompt = null; sLabel = null; sGameSprites.Clear(); sMissedAt.Clear(); sMisses.Clear();
            sNextLook = 0f;
        }

        internal static void Frame(bool flying)
        {
            var canvas = FlightHud.CanvasTransform as RectTransform;
            if (!flying || canvas == null || !Plugin.FlightHints.Value) { if (sLayer != null) sLayer.gameObject.SetActive(false); return; }
            if (!FindTemplate(canvas)) return;
            if (sLayer == null)
            {
                sLayer = Layer("TheExpanse_FlightHints", canvas, Vector2.zero);
                sLayer.anchorMin = Vector2.zero; sLayer.anchorMax = Vector2.one;
                sLayer.sizeDelta = Vector2.zero;
                sLeft = Layer("Left", sLayer, Vector2.zero);
                sRight = Layer("Right", sLayer, new Vector2(1f, 0f));
            }
            if (!sLayer.gameObject.activeSelf) sLayer.gameObject.SetActive(true);

            bool pad = LynxControls.Instance != null && LynxControls.Instance.LastInputType == BindingSourceType.DeviceBindingSource;
            Stack(sLeft!, sLeftRows, FlightHints_Left(pad), pad, right: false);
            Stack(sRight!, sRightRows, FlightHints_Right(pad), pad, right: true);
        }

        static RectTransform Layer(string name, Transform parent, Vector2 corner)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var r = (RectTransform)go.transform;
            r.anchorMin = r.anchorMax = r.pivot = corner;
            r.sizeDelta = Vector2.zero;
            r.anchoredPosition = Vector2.zero;
            return r;
        }

        // The rows of one corner, stacked up from the bottom; on the right, each row ends at the margin.
        static void Stack(RectTransform layer, List<Row> rows, List<Hint> hints, bool pad, bool right)
        {
            int shown = 0;
            float y = Margin;
            foreach (var hint in hints)
            {
                if (!hint.HasInput && !hint.Always) continue;
                var row = RowAt(layer, rows, shown);
                if (row == null) break;
                var (width, height) = Fill(row, hint, pad);
                row.Root.anchoredPosition = new Vector2(right ? -Margin - width : Margin, y + height / 2f);
                y += height * 1.25f;
                shown++;
            }
            for (int i = shown; i < rows.Count; i++) if (rows[i].Root.gameObject.activeSelf) rows[i].Root.gameObject.SetActive(false);
        }

        // A row: its label, then each item in order: a flight action (its first input or chord; one already in the row
        // left out), a ConfigKey[] (inputs as they are) or a word.
        static Hint H(string label, bool pad, params object?[] items)
        {
            var h = new Hint { Label = label };
            foreach (var item in items)
            {
                ConfigKey[]? chord = item is FlightAction a ? FlightControls.FirstChord(a, pad) : item as ConfigKey[];
                if (item is string word) { h.Items.Add((null, word)); continue; }
                if (chord == null || chord.Length == 0) continue;
                // an input the scanner has while seated does nothing else: left out of other rows
                if (!label.StartsWith("SCAN") && System.Array.Exists(chord, FlightScanner.Takes)) continue;
                if (h.Items.Exists(i => i.chord != null && System.Linq.Enumerable.SequenceEqual(i.chord, chord))) continue;
                h.Items.Add((chord, null));
                h.HasInput = true;
            }
            return h;
        }

        // A suit action's own input (its primary binding for the pad or the keys), as the game's prompts look it up.
        static ConfigKey[]? Stock(GameplayActions.GameplayActionSet action, bool pad)
        {
            try
            {
                if (!LynxConfigurableControlOptions.LoadableMappings.TryGetValue(action, out var mappings)) return null;
                var context = pad ? LynxConfigurableControlOptions.MappingContextFlags.Consoles : LynxConfigurableControlOptions.MappingContextFlags.PC;
                foreach (var m in mappings)
                    if (m.IsPrimary && m.MainContext == context && !FlightControls.IsNone(m.ConfigEnumVar.Value)) return new[] { m.ConfigEnumVar.Value };
            }
            catch (System.Exception) { }
            return null;
        }

        // Bottom left: flying the ship, top to bottom THROTTLE ... FLIP AND BURN (listed here from the corner up).
        static List<Hint> FlightHints_Left(bool pad)
        {
            bool tool = Weapons.Mode == WeaponMode.Cutter || Weapons.Mode == WeaponMode.Grapple;
            // the helm: out of it the right stick (the mouse) aims, and Hold Attitude's inputs turn the truck's saw
            bool helm = !Weapons.Allowed || Weapons.Mode == WeaponMode.Helm;
            var list = new List<Hint>();
            if (!tool) list.Add(H("FLIP AND BURN", pad, FlightAction.FlipAndBurn));
            if (helm) list.Add(H("HOLD ATTITUDE", pad, FlightAction.HoldAttitude));
            list.Add(H("RCS THRUST", pad, FlightAction.ThrustUp, FlightAction.ThrustDown,
                       FlightAction.ThrustForward, FlightAction.ThrustLeft, FlightAction.ThrustBack, FlightAction.ThrustRight));
            // pitch and yaw: the right stick on the pad, the mouse on the keys
            if (helm)
            {
                var look = H("PITCH / YAW", pad, FlightAction.PitchUp, FlightAction.YawLeft, FlightAction.PitchDown, FlightAction.YawRight);
                if (!look.HasInput && !pad) { look.Items.Add((null, Mouse)); look.Always = true; }
                list.Add(look);
            }
            list.Add(H("ROLL", pad, FlightAction.RollLeft, FlightAction.RollRight));
            // the brake: on the pad both stick clicks together (its pair row), on the keys its own key
            list.Add(pad ? H("BRAKE", pad, FlightAction.Brake, "+", FlightAction.BrakeTogether) : H("BRAKE", pad, FlightAction.Brake));
            list.Add(H("CUT THROTTLE", pad, FlightAction.CutThrottle));
            list.Add(H("THROTTLE", pad, FlightAction.ThrottleDown, FlightAction.ThrottleUp));
            return list;
        }

        // Bottom right: top to bottom the mode's own rows, LOOK, WEAPONS, CHANGE VIEW, STAND UP (listed from the corner up).
        static List<Hint> FlightHints_Right(bool pad)
        {
            var list = new List<Hint>
            {
                H("STAND UP", pad, FlightAction.StandUp),
                H("CHANGE VIEW", pad, FlightAction.ChangeView),
            };
            // the wheel; on the keys also 1-4 (the modes' own keys, the first to the last)
            var first = FlightControls.FirstChord(FlightAction.Helm, pad);
            var last = FlightControls.FirstChord(FlightAction.RailGun, pad);
            list.Add(first != null && last != null
                ? H("WEAPONS", pad, FlightAction.WeaponWheel, Hold, "or", first, "-", last)
                : H("WEAPONS", pad, FlightAction.WeaponWheel, Hold));
            // looking around: the look button held, and the right stick (pad) or the mouse
            var stick = pad ? FlightControls.FirstChord(FlightAction.PitchUp, true) : null;
            // (on the keys the look button is the mouse's: held is enough)
            list.Add(pad && stick != null ? H("LOOK", pad, FlightAction.Look, Hold, "+", stick) : H("LOOK", pad, FlightAction.Look, Hold));
            // zooming: the look button held, and the triggers (pad) or the mouse wheel (FlightCamera)
            list.Add(pad
                ? H("ZOOM", pad, FlightAction.Look, Hold, "+", new[] { ConfigKey.LeftTrigger }, new[] { ConfigKey.RightTrigger })
                : H("ZOOM", pad, FlightAction.Look, Hold, "+", new[] { ConfigKey.PositiveScrollWheel }));
            // the suit's scanner (its own buttons), and while it is on its mode buttons: those do only the scanner then
            list.Add(H("SCANNER", pad, Stock(GameplayActions.GameplayActionSet.ActivateScanner, pad)));
            if (FlightScanner.On)
                list.Add(H("SCAN MODE", pad, Stock(GameplayActions.GameplayActionSet.ScanCycleLeft, pad), Stock(GameplayActions.GameplayActionSet.ScanCycleRight, pad)));
            switch (Weapons.Mode)
            {
                case WeaponMode.Cutter:
                    // as the suit's cutter: one in use, swapped; the saw's cut turned
                    list.Add(H("MODE SWAP", pad, FlightAction.SawTurn));
                    if (!TowCutter.ScalpelInUse) list.Add(H("ROTATE ANGLE", pad, FlightAction.FireLeft));
                    list.Add(H(TowCutter.ScalpelInUse ? "SCALPEL" : "SAW", pad, FlightAction.Fire));
                    break;
                case WeaponMode.Grapple:
                    // the suit grapple's own inputs, live in this mode
                    list.Add(H("RELEASE", pad, FlightAction.GrappleRelease));
                    list.Add(H("PULL", pad, Stock(GameplayActions.GameplayActionSet.RetractionModifier, pad)));
                    var fire = Stock(GameplayActions.GameplayActionSet.GrappleFire, pad);
                    list.Add(fire != null ? H("GRAPPLE", pad, fire) : H("GRAPPLE", pad, FlightAction.Fire));
                    break;
                case WeaponMode.Helm:
                    break;
                default:
                    list.Add(H("FIRE", pad, FlightAction.Fire));
                    break;
            }
            return list;
        }

        // The row's label, then its pictures and words in a line, centered on the row's middle: its width and height.
        // An input with no picture is named in words. The pictures and words sit beside the copied button picture (its
        // parent's units); the same picture twice in a row (a stick's directions) is shown once.
        static (float, float) Fill(Row row, Hint hint, bool pad)
        {
            if (!row.Root.gameObject.activeSelf) row.Root.gameObject.SetActive(true);
            var tokens = new List<Token>();
            Sprite? last = null;
            foreach (var (chord, word) in hint.Items)
            {
                if (word == Hold)
                {
                    // the picture before it held: marked below (no mark picture: the word)
                    var held = tokens.FindLast(t => t.Sprite != null);
                    if (held != null && GameSprite(HoldSprite) != null) held.Hold = true;
                    else tokens.Add(new Token { Word = "(HOLD)", Gap = GroupGap });
                    continue;
                }
                if (word == Mouse)
                {
                    var mouse = GameSprite(MouseSprite);
                    tokens.Add(mouse != null ? new Token { Sprite = mouse, Gap = GroupGap } : new Token { Word = "MOUSE", Gap = GroupGap });
                    last = null;
                    continue;
                }
                if (word != null) { tokens.Add(new Token { Word = word, Gap = GroupGap, Low = word == "-" }); last = null; continue; }
                for (int i = 0; i < chord!.Length; i++)
                {
                    float gap = i == 0 ? GroupGap : ChordGap;
                    var s = SpriteOf(chord[i], pad);
                    if (s == null) { tokens.Add(new Token { Word = FlightControls.InputName(chord[i]).ToUpperInvariant(), Gap = gap }); last = null; continue; }
                    if (s == last) continue;
                    tokens.Add(new Token { Sprite = s, Gap = gap });
                    last = s;
                }
            }

            float labelWidth = 0f, height = 0f;
            if (row.Label != null)
            {
                if (row.Label.text != hint.Label) row.Label.text = hint.Label;
                var r = row.Label.rectTransform;
                r.localPosition = Vector3.zero;
                float s = r.localScale.x;
                labelWidth = row.Label.preferredWidth * s;
                height = row.Label.preferredHeight * s;
            }
            if (row.Glyph == null || tokens.Count == 0)
            {
                if (row.Glyph != null) row.Glyph.enabled = false;
                return (labelWidth, height > 0f ? height : 24f);
            }

            var parent = row.Glyph.transform.parent;
            var glyph = row.Glyph.rectTransform;
            var start = parent.InverseTransformPoint(row.Root.TransformPoint(new Vector3(labelWidth + Gap, 0f, 0f)));
            float glyphW = glyph.rect.width * glyph.localScale.x, glyphH = glyph.rect.height * glyph.localScale.y;
            float wordScale = row.Label != null ? row.Label.transform.lossyScale.x / Mathf.Max(1e-6f, parent.lossyScale.x) : 1f;
            float cursor = start.x;
            int images = 0, words = 0, rings = 0;
            float markSize = glyphH * MarkSize;
            for (int k = 0; k < tokens.Count; k++)
            {
                var t = tokens[k];
                // gaps are in the row's units (the canvas's); in the parent's units here
                float gap = k == 0 ? 0f : t.Gap * row.Root.lossyScale.x / Mathf.Max(1e-6f, parent.lossyScale.x);
                if (t.Sprite != null)
                {
                    var img = images == 0 ? row.Glyph : ExtraImage(row, images - 1);
                    images++;
                    img.enabled = true;
                    img.sprite = t.Sprite;
                    img.preserveAspect = true;          // the mouse is taller than wide
                    var rt = img.rectTransform;
                    float room = glyphW;
                    float middle = cursor + gap + room / 2f;
                    rt.localPosition = new Vector3(middle + (rt.pivot.x - 0.5f) * glyphW, start.y + (rt.pivot.y - 0.5f) * glyphH, 0f);
                    // held: a small down triangle just under it
                    if (t.Hold)
                    {
                        var mark = Ring(row, rings++, parent);
                        if (mark != null)
                        {
                            var mr = mark.rectTransform;
                            mr.sizeDelta = new Vector2(markSize, markSize);
                            mr.localPosition = new Vector3(middle, start.y - glyphH / 2f - glyphH * MarkGap - markSize / 2f, 0f);
                            if (row.Label != null) mark.color = row.Label.color;
                        }
                    }
                    cursor += gap + room;
                }
                else
                {
                    var text = Word(row, words++, parent, wordScale);
                    if (text == null) continue;
                    if (text.text != t.Word) text.text = t.Word;
                    var rt = text.rectTransform;
                    rt.localPosition = new Vector3(cursor + gap, start.y - (t.Low ? glyphH * LowDash : 0f), 0f);
                    cursor += gap + text.preferredWidth * rt.localScale.x;
                }
            }
            if (images == 0) row.Glyph.enabled = false;
            for (int i = Mathf.Max(0, images - 1); i < row.Extra.Count; i++) if (row.Extra[i].gameObject.activeSelf) row.Extra[i].gameObject.SetActive(false);
            for (int i = words; i < row.Words.Count; i++) if (row.Words[i].gameObject.activeSelf) row.Words[i].gameObject.SetActive(false);
            for (int i = rings; i < row.Rings.Count; i++) if (row.Rings[i].gameObject.activeSelf) row.Rings[i].gameObject.SetActive(false);

            var end = row.Root.InverseTransformPoint(parent.TransformPoint(new Vector3(cursor, start.y, 0f)));
            float rowGlyphH = glyphH * parent.lossyScale.y / Mathf.Max(1e-6f, row.Root.lossyScale.y);
            return (end.x, Mathf.Max(height, rowGlyphH, 24f));
        }

        // the row's (n+1)th picture: a copy of its first, beside it
        static Image ExtraImage(Row row, int n)
        {
            while (row.Extra.Count <= n)
                row.Extra.Add(Object.Instantiate(row.Glyph!.gameObject, row.Glyph.transform.parent, false).GetComponent<Image>());
            var img = row.Extra[n];
            if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
            return img;
        }

        // ---- the game's own ring and mouse pictures ----------------------------------------------------------------------

        // A picture of the game's, by its name (the largest of its @1x/@2x/@4x sizes): among those loaded, else loaded
        // from the game's UI bundle that is open (pictures nothing has shown yet are not loaded); looked for once a level.
        static readonly Dictionary<string, Sprite?> sGameSprites = new Dictionary<string, Sprite?>();

        static readonly Dictionary<string, float> sMissedAt = new Dictionary<string, float>();
        static readonly Dictionary<string, int> sMisses = new Dictionary<string, int>();

        static Sprite? GameSprite(string name)
        {
            // found: kept; not found: looked for again every 5 s (its bundle may open later), logged the first 3 times
            if (sGameSprites.TryGetValue(name, out var found) && (found != null || Time.unscaledTime < sMissedAt[name] + 5f)) return found;
            Sprite? best = null;
            foreach (var s in Resources.FindObjectsOfTypeAll<Sprite>())
            {
                if (s == null || !(s.name == name || s.name.StartsWith(name + "@", System.StringComparison.Ordinal))) continue;
                if (best == null || s.rect.width > best.rect.width) best = s;
            }
            // not loaded yet: from whichever open bundle holds it (its runtime name is a hash, not "ui-base"), by its
            // asset path (Assets/Content/Textures/UI/Shapes/TriangleFull@64px.png in ui-base)
            if (best == null)
                foreach (var bundle in AssetBundle.GetAllLoadedAssetBundles())
                {
                    if (bundle == null || bundle.isStreamedSceneAssetBundle) continue;
                    try
                    {
                        foreach (var path in bundle.GetAllAssetNames())
                        {
                            var file = System.IO.Path.GetFileNameWithoutExtension(path);
                            if (!string.Equals(file, name, System.StringComparison.OrdinalIgnoreCase) &&
                                !file.StartsWith(name.ToLowerInvariant() + "@", System.StringComparison.OrdinalIgnoreCase)) continue;
                            var s = bundle.LoadAsset<Sprite>(path);
                            if (s != null && (best == null || s.rect.width > best.rect.width)) best = s;
                        }
                    }
                    catch (System.Exception) { }
                    if (best != null) break;
                }
            sGameSprites[name] = best;
            sMissedAt[name] = Time.unscaledTime;
            int misses = sMisses.TryGetValue(name, out var m) ? m : 0;
            if (best == null && (sMisses[name] = misses + 1) == 1)
                Plugin.Log.LogWarning($"[Flight] key hints: the game's '{name}' picture not found yet; words instead until it is.");
            return best;
        }

        // The held mark under a picture: the game's solid triangle, turned to point down.
        static Image? Ring(Row row, int n, Transform parent)
        {
            var sprite = GameSprite(HoldSprite);
            if (sprite == null || row.Glyph == null) return null;
            while (row.Rings.Count <= n)
            {
                var go = new GameObject("TheExpanse_HeldMark", typeof(RectTransform));
                go.transform.SetParent(parent, false);
                var mark = go.AddComponent<Image>();
                mark.sprite = sprite;
                mark.raycastTarget = false;
                mark.preserveAspect = true;
                mark.material = row.Glyph.material;
                var rt = mark.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.localScale = Vector3.one;
                rt.localRotation = Quaternion.Euler(0f, 0f, 180f);
                row.Rings.Add(mark);
            }
            var r = row.Rings[n];
            if (!r.gameObject.activeSelf) r.gameObject.SetActive(true);
            return r;
        }

        // the row's nth word: a copy of its label, beside the pictures, read from its left edge
        static TMP_Text? Word(Row row, int n, Transform parent, float scale)
        {
            if (row.Label == null) return null;
            while (row.Words.Count <= n)
            {
                var w = Object.Instantiate(row.Label.gameObject, parent, false).GetComponent<TMP_Text>();
                var rt = w.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.localScale = Vector3.one * scale;
                rt.localRotation = Quaternion.identity;
                row.Words.Add(w);
            }
            var word = row.Words[n];
            if (!word.gameObject.activeSelf) word.gameObject.SetActive(true);
            return word;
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
                bool playStation = false;
                if (!FlightControls.IsPad(key)) sprites = lists.MKB_ControlSprites;
                else
                {
                    var device = InputManager.ActiveDevice;
                    playStation = device != null && device.DeviceStyle.ToString().StartsWith("PlayStation");
                    sprites = playStation ? lists.PS4_ControlSprites : lists.XboxOne_ControlSprites;
                }
                if (sprites.TryGetValue(key, out var asset) && asset != null && asset.Data.Sprite != null) return asset.Data.Sprite;
                // the pad's small menu button (InControl's "Command"): the list's own picture for it on this pad
                // (the game's own name for it, GenericBack, first; else Xbox View / Back, PlayStation Share)
                if (key == ConfigKey.CommandGamepad || key == ConfigKey.GenericBack)
                    foreach (var alt in playStation ? new[] { ConfigKey.GenericBack, ConfigKey.Share, ConfigKey.Select, ConfigKey.Back } : new[] { ConfigKey.GenericBack, ConfigKey.View, ConfigKey.Back, ConfigKey.Select })
                        if (sprites.TryGetValue(alt, out var a) && a != null && a.Data.Sprite != null) return a.Data.Sprite;
                return null;
            }
            catch (System.Exception) { return null; }
        }

        static Row? RowAt(RectTransform layer, List<Row> rows, int i)
        {
            while (rows.Count <= i)
            {
                var row = MakeRow(layer);
                if (row == null) return null;
                rows.Add(row);
            }
            return rows[i];
        }

        static Row? MakeRow(RectTransform layer)
        {
            if (sPrompt == null) return null;
            var go = new GameObject("TheExpanse_Hint", typeof(RectTransform));
            go.transform.SetParent(layer, false);
            var root = (RectTransform)go.transform;
            root.anchorMin = root.anchorMax = layer.pivot;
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
