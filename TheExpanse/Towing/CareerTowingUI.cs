using BBI.Unity.Game;
using HarmonyLib;
using InControl;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TheExpanse
{
    // The Towing checkbox on the Career job board ([Towing] CareerTowing). Shown only when Career towing is there (Open
    // Shift, Lou's Space Tow Truck fully repaired). Built at run time under the board's JobBoardScreenController, so it
    // shows and hides with the board; bottom center, CheckboxOffsetY up. Flipped by a click, ToggleKey (T) or
    // CareerToggleControllerButton (X: the board itself takes A, B and up / down). Navigation is None, so it never takes
    // the selection off the ship list.
    internal static class CareerTowingUI
    {
        static readonly Color BoxColor = new Color(0.08f, 0.08f, 0.08f, 0.85f);
        static readonly Color AccentColor = new Color(0.35f, 1f, 0.45f, 1f);
        const float BoxSize = 30f, CheckSize = 18f, LabelGap = 14f, Height = 44f;

        static Toggle? sToggle;
        static JobBoardScreenController? sBoard;
        static readonly System.Reflection.FieldInfo? fSelected = AccessTools.Field(typeof(JobBoardScreenController), "mCurrentlySelectedShip");
        static TextMeshProUGUI? sLabel;
        static string? sKeyLabel;
        static bool sHooked;

        [HarmonyPatch(typeof(JobBoardScreenController), nameof(JobBoardScreenController.ShowJobBoard))]
        static class OnJobBoard
        {
            static void Postfix(JobBoardScreenController __instance)
            {
                try { Attach(__instance); }
                catch (System.Exception ex) { Plugin.Log.LogError("[Towing] could not add the Towing checkbox to the job board: " + ex); }
            }
        }

        static void Attach(JobBoardScreenController board)
        {
            if (sToggle != null && sBoard == board) return;
            if (sToggle != null) Object.Destroy(sToggle.gameObject);
            sKeyLabel = null;
            if (!sHooked)
            {
                sHooked = true;
                Plugin.CareerTowing.SettingChanged += (_, __) =>
                {
                    if (sToggle != null) sToggle.SetIsOnWithoutNotify(Plugin.CareerTowing.Value);
                    Plugin.Log.LogInfo($"[Towing] Career towing {(Plugin.CareerTowing.Value ? "on" : "off")} (the next ship taken from the job board).");
                };
            }

            var root = new GameObject("TheExpanse_CareerTowingToggle", typeof(RectTransform));
            var rootRect = (RectTransform)root.transform;
            // the board's own panel: its object, or the first parent the size of a screen (its object may be a bare holder)
            Transform host = board.transform;
            for (var t = board.transform as RectTransform; t != null; t = t.parent as RectTransform)
                if (t.rect.height >= 300f) { host = t; break; }
            rootRect.SetParent(host, false);
            sBoard = board;
            rootRect.SetAsLastSibling();
            rootRect.anchorMin = rootRect.anchorMax = new Vector2(0.5f, 0.5f);
            rootRect.pivot = new Vector2(0.5f, 0f);
            rootRect.sizeDelta = new Vector2(360f, Height);

            var box = TowingToggleUI.Child("Box", rootRect, new Vector2(0f, 0.5f), new Vector2(BoxSize / 2f, 0f), new Vector2(BoxSize, BoxSize));
            var boxImage = box.gameObject.AddComponent<Image>();
            boxImage.color = BoxColor;
            var outline = box.gameObject.AddComponent<Outline>();
            outline.effectColor = AccentColor;
            outline.effectDistance = new Vector2(2f, 2f);

            var check = TowingToggleUI.Child("Checkmark", box, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(CheckSize, CheckSize));
            var checkImage = check.gameObject.AddComponent<Image>();
            checkImage.color = AccentColor;
            checkImage.raycastTarget = false;

            var labelRect = TowingToggleUI.Child("Label", rootRect, new Vector2(0f, 0.5f), new Vector2(BoxSize + LabelGap, 0f), new Vector2(320f, Height));
            labelRect.pivot = new Vector2(0f, 0.5f);
            var label = labelRect.gameObject.AddComponent<TextMeshProUGUI>();
            var gameText = Traverse.Create(board).Field("m_ShipNameField").GetValue<TextMeshProUGUI>();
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
            toggle.isOn = Plugin.CareerTowing.Value;
            toggle.onValueChanged.AddListener(on => { if (Plugin.CareerTowing.Value != on) Plugin.CareerTowing.Value = on; });

            sToggle = toggle;
            sLabel = label;
            Plugin.Log.LogInfo($"[Towing] Towing checkbox added to the job board ({(Plugin.CareerTowing.Value ? "on" : "off")}; " +
                               $"Career towing {(TowSpawn.CareerAvailable ? "available" : "not available: it needs Open Shift and the Space Tow Truck fully repaired")}).");
        }

        // Every frame (Update): shown only while Career towing is there; the key hint, the place on screen, the key / button.
        internal static void Tick()
        {
            if (sToggle == null || sLabel == null || sToggle.transform.parent == null) return;
            // with the job board only (its panel may be a parent holding other screens too)
            bool available = TowSpawn.CareerAvailable && sBoard != null && sBoard.gameObject.activeInHierarchy;
            if (sToggle.gameObject.activeSelf != available) sToggle.gameObject.SetActive(available);
            if (!available || !sToggle.gameObject.activeInHierarchy) return;
            bool pad = LynxControls.Instance != null && LynxControls.Instance.LastInputType == BindingSourceType.DeviceBindingSource;
            // the ship in progress selected: its own towing, as taken, shown and locked (it can't change now)
            var card = fSelected?.GetValue(sBoard) as ShipCardController;
            bool locked = card != null && card.CardType == ShipCardController.ShipCardType.CurrentShip && card.ShipPreview != null;
            bool shown = locked ? CareerTows.Has(card!.ShipPreview.ShipName ?? "") : Plugin.CareerTowing.Value;
            if (sToggle.isOn != shown) sToggle.SetIsOnWithoutNotify(shown);
            if (sToggle.interactable == locked) sToggle.interactable = !locked;
            string key = locked ? "\u0001locked" : pad ? TowingToggleUI.PadName(Plugin.CareerTowingPadButton.Value) : Plugin.TowingKey.Value.ToString();
            var rootRect = (RectTransform)sToggle.transform;
            if (key != sKeyLabel)
            {
                sKeyLabel = key;
                sLabel.text = locked ? "<color=#999999>Combat Recovery  <size=70%>(this ship, as taken)</size></color>"
                                     : $"Combat Recovery  <size=70%><color=#999999>[{key}]</color></size>";
                float width = sLabel.GetPreferredValues(sLabel.text).x;
                ((RectTransform)sLabel.transform).sizeDelta = new Vector2(width, Height);
                rootRect.sizeDelta = new Vector2(BoxSize + LabelGap + width, Height);
            }
            // on the job board itself, bottom middle (the Hab's canvas holds all its screens side by side: its own bottom
            // middle was off the board)
            rootRect.anchorMin = rootRect.anchorMax = new Vector2(0.5f, 0f);
            rootRect.pivot = new Vector2(0.5f, 0f);
            rootRect.anchoredPosition = new Vector2(0f, Plugin.TowingUiOffsetY.Value);
            if (locked) return;
            bool pressed = pad ? InputManager.ActiveDevice?[Plugin.CareerTowingPadButton.Value].WasPressed ?? false : Plugin.TowingKey.Value.IsDown();
            if (pressed) Plugin.CareerTowing.Value = !Plugin.CareerTowing.Value;
        }
    }
}
