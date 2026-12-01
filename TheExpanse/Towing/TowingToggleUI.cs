using BBI.Unity.Game;
using HarmonyLib;
using InControl;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TheExpanse
{
    // The Towing checkbox on the FreePlay ship selection screen ([Towing] Towing). Built at run time under the
    // screen's LevelSelectController, so it shows and hides with that screen. Beside FreePlayPlus's Ghost Ship checkbox,
    // to its right, when that is there; else against the root canvas, bottom center, CheckboxOffsetY up. Flipped by a click, ToggleKey (T) or
    // ToggleControllerButton (D-pad up). Navigation is None, so a click does not take the selection off the ship list.
    internal static class TowingToggleUI
    {
        static readonly Color BoxColor = new Color(0.08f, 0.08f, 0.08f, 0.85f);
        static readonly Color AccentColor = new Color(0.35f, 1f, 0.45f, 1f);
        const float BoxSize = 30f, CheckSize = 18f, LabelGap = 14f, Height = 44f;
        const float GhostGap = 40f;         // UI units between the Ghost Ship checkbox's label and this box

        static Toggle? sToggle;
        static TextMeshProUGUI? sLabel;
        static string? sKeyLabel;
        static bool sHooked;

        static bool Visible => sToggle != null && sToggle.gameObject.activeInHierarchy;

        [HarmonyPatch(typeof(LevelSelectController), nameof(LevelSelectController.SetupButtons))]
        static class OnShipList
        {
            static void Postfix(LevelSelectController __instance)
            {
                try { Attach(__instance); }
                catch (System.Exception ex) { Plugin.Log.LogError("[Towing] could not add the Towing checkbox: " + ex); }
            }
        }

        static void Attach(LevelSelectController controller)
        {
            if (sToggle != null && sToggle.transform.parent == controller.transform) return;
            if (sToggle != null) Object.Destroy(sToggle.gameObject);
            sKeyLabel = null;
            if (!sHooked)
            {
                sHooked = true;
                Plugin.Towing.SettingChanged += (_, __) =>
                {
                    if (sToggle != null) sToggle.SetIsOnWithoutNotify(Plugin.Towing.Value);
                    Plugin.Log.LogInfo($"[Towing] towing {(Plugin.Towing.Value ? "on" : "off")} for FreePlay.");
                };
            }

            var root = new GameObject("TheExpanse_TowingToggle", typeof(RectTransform));
            var rootRect = (RectTransform)root.transform;
            rootRect.SetParent(controller.transform, false);
            rootRect.SetAsLastSibling();
            rootRect.anchorMin = rootRect.anchorMax = new Vector2(0.5f, 0.5f);
            rootRect.pivot = new Vector2(0.5f, 0f);
            rootRect.sizeDelta = new Vector2(360f, Height);

            var box = Child("Box", rootRect, new Vector2(0f, 0.5f), new Vector2(BoxSize / 2f, 0f), new Vector2(BoxSize, BoxSize));
            var boxImage = box.gameObject.AddComponent<Image>();
            boxImage.color = BoxColor;
            var outline = box.gameObject.AddComponent<Outline>();
            outline.effectColor = AccentColor;
            outline.effectDistance = new Vector2(2f, 2f);

            var check = Child("Checkmark", box, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(CheckSize, CheckSize));
            var checkImage = check.gameObject.AddComponent<Image>();
            checkImage.color = AccentColor;
            checkImage.raycastTarget = false;

            var labelRect = Child("Label", rootRect, new Vector2(0f, 0.5f), new Vector2(BoxSize + LabelGap, 0f), new Vector2(320f, Height));
            labelRect.pivot = new Vector2(0f, 0.5f);
            var label = labelRect.gameObject.AddComponent<TextMeshProUGUI>();
            var gameText = Traverse.Create(controller).Field("m_LocMissionNameField").GetValue<LocalizedTextMeshProUGUI>()?.TMProText;
            if (gameText != null)
            {
                label.font = gameText.font;
                label.fontSharedMaterial = gameText.fontSharedMaterial;
            }
            label.fontSize = 24f;
            label.color = Color.white;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.enableWordWrapping = false;

            var toggle = root.AddComponent<Toggle>();
            toggle.targetGraphic = boxImage;
            toggle.graphic = checkImage;
            toggle.navigation = new Navigation { mode = Navigation.Mode.None };
            toggle.isOn = Plugin.Towing.Value;
            toggle.onValueChanged.AddListener(on => { if (Plugin.Towing.Value != on) Plugin.Towing.Value = on; });

            sToggle = toggle;
            sLabel = label;
            Plugin.Log.LogInfo($"[Towing] Towing checkbox added to the FreePlay ship selection screen ({(Plugin.Towing.Value ? "on" : "off")}).");
        }

        // Every frame (Update): the key hint for the input last used, the place on screen, the key / button.
        internal static void Tick()
        {
            if (!Visible || sLabel == null) return;
            bool pad = LynxControls.Instance != null && LynxControls.Instance.LastInputType == BindingSourceType.DeviceBindingSource;
            string key = pad ? PadName(Plugin.TowingPadButton.Value) : Plugin.TowingKey.Value.ToString();
            var rootRect = (RectTransform)sToggle!.transform;
            if (key != sKeyLabel)
            {
                sKeyLabel = key;
                sLabel.text = $"Towing  <size=70%><color=#999999>[{key}]</color></size>";
                float width = sLabel.GetPreferredValues(sLabel.text).x;
                ((RectTransform)sLabel.transform).sizeDelta = new Vector2(width, Height);
                rootRect.sizeDelta = new Vector2(BoxSize + LabelGap + width, Height);
            }
            var canvas = sToggle.GetComponentInParent<Canvas>()?.rootCanvas;
            // on the same row as FreePlayPlus's Ghost Ship checkbox, to its right (its object read only, never changed)
            var ghost = sToggle.transform.parent != null ? sToggle.transform.parent.Find("GhostShipToggle") as RectTransform : null;
            if (canvas != null && ghost != null && ghost.gameObject.activeInHierarchy)
            {
                var corners = new Vector3[4];
                ghost.GetWorldCorners(corners);            // 0 bottom-left, 3 bottom-right
                rootRect.pivot = new Vector2(0f, 0f);
                rootRect.position = corners[3] + canvas.transform.rotation * new Vector3(GhostGap, 0f, 0f) * canvas.transform.lossyScale.x;
            }
            else if (canvas != null)
            {
                rootRect.pivot = new Vector2(0.5f, 0f);
                var corners = new Vector3[4];
                ((RectTransform)canvas.transform).GetWorldCorners(corners);
                var bottomCenter = (corners[0] + corners[3]) * 0.5f;
                rootRect.position = bottomCenter + canvas.transform.rotation * new Vector3(0f, Plugin.TowingUiOffsetY.Value, 0f) * canvas.transform.lossyScale.x;
            }
            bool pressed = pad ? InputManager.ActiveDevice?[Plugin.TowingPadButton.Value].WasPressed ?? false : Plugin.TowingKey.Value.IsDown();
            // not while FreePlayPlus's save list (or its preparing panel) is open over the screen: that window has the
            // input then (its objects looked up by name only, on a press; nothing of it changed)
            if (pressed && (GameObject.Find("FreePlayPlusSaveList") != null || GameObject.Find("FreePlayPlusPreparing") != null)) return;
            if (pressed) Plugin.Towing.Value = !Plugin.Towing.Value;
        }

        internal static string PadName(InputControlType button)
        {
            var style = InputManager.ActiveDevice?.DeviceStyle;
            bool ps = style == InputDeviceStyle.PlayStation3 || style == InputDeviceStyle.PlayStation4 || style == InputDeviceStyle.PlayStation5;
            switch (button)
            {
                case InputControlType.Action1: return ps ? "Cross" : "A";
                case InputControlType.Action2: return ps ? "Circle" : "B";
                case InputControlType.Action3: return ps ? "Square" : "X";
                case InputControlType.Action4: return ps ? "Triangle" : "Y";
                case InputControlType.DPadUp: return "DPad Up";
                case InputControlType.DPadDown: return "DPad Down";
                case InputControlType.DPadLeft: return "DPad Left";
                case InputControlType.DPadRight: return "DPad Right";
                default: return button.ToString();
            }
        }

        internal static RectTransform Child(string name, RectTransform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }
    }
}
