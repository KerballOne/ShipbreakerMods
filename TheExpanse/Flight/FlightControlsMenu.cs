using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BBI.Unity.Game;
using BBI.Unity.Game.UI.Config.Controllers;
using Doozy.Engine.UI;
using HarmonyLib;
using InControl;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ConfigKey = BBI.Unity.Game.LynxConfigurableControlOptions.ConfigKey;
using Object = UnityEngine.Object;

namespace TheExpanse
{
    // A FLIGHT category in the game's own Controls screen (Options > Controls), next to Movement, Grapple and the rest.
    // Its button and rows are clones of the stock ones (BindingCategoryEntry, RebindableActionEntry): the action's name,
    // the key, the second key and the pad input, with the game's own key and button pictures. The stock rebind logic is
    // tied to the game's own actions, so the cloned buttons get ours (FlightBindButton): select a slot, then hold the new
    // key or button for a second, as on the stock rows. A short press of Esc (B on a pad) cancels; Backspace or Delete
    // clears the slot.
    //
    // Changes wait for the screen's own Save, Discard and Reset to Defaults: Save writes them to the settings file
    // ([Flight Controls]); Discard drops them; Reset to Defaults puts the flight inputs back as well.
    internal static class FlightControlsMenu
    {
        const string kCategoryName = "FLIGHT";
        internal static readonly Dictionary<FlightAction, string[]> Pending = new Dictionary<FlightAction, string[]>();
        internal static FlightBindButton? ListeningButton;
        internal static bool Listening => ListeningButton != null;

        static readonly Type T = typeof(ControlRemappingScreenController);
        static T2? F<T2>(object o, string name) where T2 : class => AccessTools.Field(o.GetType(), name)?.GetValue(o) as T2;
        static object? FObj(object o, string name) => AccessTools.Field(o.GetType(), name)?.GetValue(o);
        static void Call(object o, string name, params object[] args) => AccessTools.Method(o.GetType(), name)?.Invoke(o, args);

        internal static string[] Current(FlightAction id)
        {
            if (Pending.TryGetValue(id, out var p)) return p;
            var a = FlightControls.Get(id);
            return FlightControls.SplitSlots(a.Entry != null ? a.Entry.Value : string.Join(", ", a.Defaults));
        }

        internal static void Set(FlightAction id, int slot, ConfigKey key)
        {
            var slots = (string[])Current(id).Clone();
            slots[slot] = key.ToString();
            Pending[id] = slots;
            Plugin.Log.LogInfo($"[Controls] {FlightControls.Get(id).Name}, {(slot == FlightControls.PadSlot ? "pad" : slot == 0 ? "key" : "second key")}: {key} (not saved yet).");
        }

        static bool Gamepad(ControlRemappingScreenController screen) =>
            FObj(screen, "mLatestSimulatedParadigm") is UIPlatformSimulationService.SimulatedUIParadigm p && p != UIPlatformSimulationService.SimulatedUIParadigm.MouseAndKeyboard;

        // ---- the category button -----------------------------------------------------------------------------------------

        internal static void AddCategory(ControlRemappingScreenController screen)
        {
            var container = F<RectTransform>(screen, "m_CategoryOptionsContainer");
            var prefab = F<GameObject>(screen, Gamepad(screen) ? "m_CategoryEntryConsolePrefab" : "m_CategoryEntryPrefab");
            var entries = F<List<BindingCategoryEntry>>(screen, "mCategoryEntries");
            if (container == null || prefab == null || entries == null) { Plugin.Log.LogWarning("[Controls] the Controls screen has an unexpected layout: no FLIGHT category."); return; }

            int stockCount = entries.Count;
            var entry = Object.Instantiate(prefab, container).GetComponent<BindingCategoryEntry>();
            if (entry == null) return;
            entry.name = "TheExpanse Flight Category";
            var loc = FObj(entry, "m_CategoryName") as Component;
            if (loc != null)
            {
                if (loc is Behaviour b) b.enabled = false;
                var tmp = loc.GetComponent<TextMeshProUGUI>();
                if (tmp != null) tmp.text = kCategoryName;
            }
            FitCategories(screen, container, (RectTransform)entry.transform, stockCount);
            AccessTools.Field(typeof(BindingCategoryEntry), "mIsInit")?.SetValue(entry, true);
            entry.RegisterEventToButtonSelect(() => ShowRows(screen));
            entry.RegisterEventToButtonSelect(() => Call(screen, "UpdateCategoryButtonState"));
            entry.RegisterEventToButtonClick(() =>
            {
                AccessTools.Field(T, "mLastSelectedCategory")?.SetValue(screen, entry.CategoryButton());
                (AccessTools.Field(T, "mFirstMappingButton")?.GetValue(screen) as Button)?.Select();
            });
            entries.Add(entry);
            Call(screen, "SetExplicitCategoryNav");
        }

        // The category list is spaced for the stock seven, and an eighth ran down over the Back button: the gaps are
        // narrowed so the eight take the same height the seven did. The stock spacing is kept from the first time the
        // screen is seen (the mouse layout never resets it, so narrowing it again each time would add up).
        static readonly Dictionary<int, float> sStockSpacing = new Dictionary<int, float>();

        static void FitCategories(ControlRemappingScreenController screen, RectTransform container, RectTransform entry, int stockCount)
        {
            var layout = container.GetComponent<VerticalLayoutGroup>();
            if (layout == null || stockCount < 1) return;
            float stock;
            if (Gamepad(screen) && FObj(screen, "m_CategoryConsoleSpacing") is float console) stock = console;
            else
            {
                int key = container.GetInstanceID();
                if (!sStockSpacing.TryGetValue(key, out stock)) sStockSpacing[key] = stock = layout.spacing;
            }
            float height = LayoutUtility.GetPreferredHeight(entry);
            if (height <= 0f) height = entry.rect.height;
            float span = stockCount * height + (stockCount - 1) * stock;
            float spacing = Mathf.Max(0f, (span - (stockCount + 1) * height) / stockCount);
            layout.spacing = spacing;
            Plugin.Log.LogInfo($"[Controls] FLIGHT category added: {stockCount} stock categories {height:F0} high, gap {stock:F0} narrowed to {spacing:F0}.");
        }

        // ---- the rows ----------------------------------------------------------------------------------------------------

        static void ShowRows(ControlRemappingScreenController screen)
        {
            try { BuildRows(screen); }
            catch (Exception ex) { Plugin.Log.LogError($"[Controls] could not show the FLIGHT rows: {ex}"); }
        }

        static void BuildRows(ControlRemappingScreenController screen)
        {
            Call(screen, "ClearMappingSection");
            bool gamepad = Gamepad(screen);
            var container = F<RectTransform>(screen, gamepad ? "m_MappingsContainerConsole" : "m_MappingsContainer");
            var prefab = F<GameObject>(screen, gamepad ? "m_RebindableMappingEntryConsolePrefab" : "m_RebindableMappingEntryPrefab");
            var scroll = F<ScrollRect>(screen, gamepad ? "m_ScrollRectConsole" : "m_ScrollRect");
            var target = FObj(screen, "mLatestSimulatedUITarget");
            if (container == null || prefab == null) return;

            // built under an inactive object, so the stock components can be swapped for ours before anything wakes
            var staging = new GameObject("TheExpanse Flight Rows Staging");
            staging.SetActive(false);
            Button? first = null;
            try
            {
                var actions = FlightControls.Actions;
                for (int i = 0; i < actions.Count; i++)
                {
                    var action = actions[i];
                    var rowObject = Object.Instantiate(prefab, staging.transform, false);
                    rowObject.name = "TheExpanse " + action.Id;
                    var stock = rowObject.GetComponent<RebindableActionEntry>();
                    if (stock == null) { Object.DestroyImmediate(rowObject); continue; }
                    var row = rowObject.AddComponent<FlightBindRow>();
                    row.Scroll = scroll;
                    row.First = i == 0;
                    row.Last = i == actions.Count - 1;
                    row.SelectedMods = F<DoozyThemePropertyMod[]>(stock, "m_ActionSelectedState") ?? new DoozyThemePropertyMod[0];
                    row.UnselectedMods = F<DoozyThemePropertyMod[]>(stock, "m_ActionUnSelectedState") ?? new DoozyThemePropertyMod[0];

                    var name = FObj(stock, "m_ActionName") as Component;
                    if (name != null)
                    {
                        if (name is Behaviour nb) nb.enabled = false;
                        var tmp = name.GetComponent<TextMeshProUGUI>();
                        if (tmp != null) tmp.text = action.Name.ToUpperInvariant();
                    }
                    // the brake's "both together" toggle is not ours
                    if (FObj(stock, "m_SimultaneousButton") is Component simultaneous) simultaneous.gameObject.SetActive(false);

                    var slots = new[] { "m_KBMDefaultBindingButton", "m_KBMAltBindingButton", "m_ControllerBindingButton" };
                    var conditional = FObj(stock, "m_ConditionalUIConfigurator");
                    for (int s = 0; s < slots.Length; s++)
                    {
                        if (!(FObj(stock, slots[s]) is RebindButton rebind) || rebind == null) continue;
                        var go = rebind.gameObject;
                        var mine = go.AddComponent<FlightBindButton>();
                        mine.Screen = screen;
                        mine.Row = row;
                        mine.Id = action.Id;
                        mine.Slot = s;
                        mine.ShownName = F<TextMeshProUGUI>(rebind, "m_ShownBindName");
                        mine.Sprite = F<Image>(rebind, "m_ControlSprite");
                        mine.Fill = F<Image>(rebind, "m_Fill");
                        mine.UiButton = F<UIButton>(rebind, "m_Button");
                        mine.ConsoleName = F<GameObject>(rebind, "m_ConsoleControlName");
                        mine.DefaultMods = F<DoozyThemePropertyMod[]>(rebind, "m_DefaultState") ?? new DoozyThemePropertyMod[0];
                        mine.ActiveMods = F<DoozyThemePropertyMod[]>(rebind, "m_ActiveRemappingState") ?? new DoozyThemePropertyMod[0];
                        mine.InCategory = FObj(rebind, "m_InCategorySender") as DoozyEventSender;
                        mine.ActiveMapping = FObj(rebind, "m_ActiveMappingSender") as DoozyEventSender;
                        row.Buttons.Add(mine);
                        Object.DestroyImmediate(rebind);
                    }
                    Object.DestroyImmediate(stock);
                    if (conditional != null && target != null)
                        try { Call(conditional, "UpdateObjectActiveness", target); } catch { }

                    rowObject.transform.SetParent(container, false);
                    foreach (var b in row.Buttons) b.Init();
                    if (first == null)
                    {
                        var shown = row.Buttons.FirstOrDefault(b => b.gameObject.activeInHierarchy && (gamepad ? b.Slot == FlightControls.PadSlot : b.Slot == 0));
                        first = shown?.UiButton?.Button;
                    }
                }
            }
            finally { Object.Destroy(staging); }
            AccessTools.Field(T, "mFirstMappingButton")?.SetValue(screen, first);
        }

        // ---- save, discard, defaults -------------------------------------------------------------------------------------

        internal static void Save()
        {
            if (Pending.Count == 0) return;
            var config = Plugin.Instance.Config;
            bool before = config.SaveOnConfigSet;
            config.SaveOnConfigSet = false;
            try
            {
                foreach (var pair in Pending)
                {
                    var entry = FlightControls.Get(pair.Key).Entry;
                    if (entry != null) entry.Value = FlightControls.JoinSlots(pair.Value);
                }
                config.Save();
                Plugin.OwnWriteTimeUtc = System.IO.File.GetLastWriteTimeUtc(config.ConfigFilePath);
                Plugin.Log.LogInfo($"[Controls] {Pending.Count} flight input(s) saved.");
            }
            catch (Exception ex) { Plugin.Log.LogError($"[Controls] could not save the flight inputs: {ex}"); }
            finally { config.SaveOnConfigSet = before; Pending.Clear(); }
        }

        internal static void Discard()
        {
            if (Pending.Count > 0) Plugin.Log.LogInfo($"[Controls] {Pending.Count} unsaved flight input change(s) dropped.");
            Pending.Clear();
            ListeningButton?.Cancel();
        }

        internal static void Defaults()
        {
            foreach (var a in FlightControls.Actions)
            {
                var now = Current(a.Id);
                if (!now.SequenceEqual(a.Defaults)) Pending[a.Id] = (string[])a.Defaults.Clone();
            }
        }
    }

    // A cloned stock row: lights up while one of its slots is selected and scrolls itself into view, as the stock rows do.
    internal sealed class FlightBindRow : MonoBehaviour
    {
        internal readonly List<FlightBindButton> Buttons = new List<FlightBindButton>();
        internal DoozyThemePropertyMod[] SelectedMods = new DoozyThemePropertyMod[0], UnselectedMods = new DoozyThemePropertyMod[0];
        internal ScrollRect? Scroll;
        internal bool First, Last;
        bool mSelected;

        // Told by the slot itself: while its deselect event runs, the slot still counts as selected, so asking the
        // buttons left every row lit (and a lit row never scrolled back into view on the way up).
        internal void SelectionChanged(bool selected)
        {
            bool any = selected;
            if (any && !mSelected)
            {
                mSelected = true;
                DoozyUtils.ApplyThemePropertyMods(SelectedMods);
                if (Scroll != null)
                {
                    Scroll.ScrollToLocalItem((RectTransform)transform);
                    if (First) Scroll.verticalNormalizedPosition = 1f;
                    if (Last) Scroll.verticalNormalizedPosition = 0f;
                }
            }
            else if (!any && mSelected)
            {
                mSelected = false;
                DoozyUtils.ApplyThemePropertyMods(UnselectedMods);
            }
        }
    }

    // One slot of a cloned row: shows the input (the game's picture for it where there is one) and, clicked, listens for
    // a new one.
    internal sealed class FlightBindButton : MonoBehaviour
    {
        internal ControlRemappingScreenController? Screen;
        internal FlightBindRow? Row;
        internal FlightAction Id;
        internal int Slot;
        internal TextMeshProUGUI? ShownName;
        internal Image? Sprite;
        internal Image? Fill;
        internal UIButton? UiButton;
        internal GameObject? ConsoleName;
        internal DoozyThemePropertyMod[] DefaultMods = new DoozyThemePropertyMod[0], ActiveMods = new DoozyThemePropertyMod[0];
        internal DoozyEventSender? InCategory, ActiveMapping;

        const float HoldSeconds = 1f;
        bool mListening, mWaitRelease;
        ConfigKey mCandidate = ConfigKey.None;
        float mHeld;

        bool PadSlot => Slot == FlightControls.PadSlot;

        internal void Init()
        {
            if (UiButton != null)
            {
                UiButton.OnClick.OnTrigger.Event.AddListener(StartListening);
                UiButton.OnSelected.OnTrigger.Event.AddListener(() => Row?.SelectionChanged(true));
                UiButton.OnDeselected.OnTrigger.Event.AddListener(() => Row?.SelectionChanged(false));
            }
            DoozyUtils.ApplyThemePropertyMods(DefaultMods);
            Show();
        }

        internal void Show()
        {
            if (Fill != null) Fill.fillAmount = 0f;
            var text = FlightControlsMenu.Current(Id)[Slot];
            var keys = text.Split('|').Select(alt => alt.Split('+').Select(n => Enum.TryParse(n.Trim(), true, out ConfigKey k) ? k : ConfigKey.None)
                                                          .Where(k => !FlightControls.IsNone(k)).ToArray())
                           .Where(c => c.Length > 0).ToArray();
            // one picture, or two side by side for two alternatives (LB / L3), when the game has a picture for each
            var pictures = keys.Length >= 1 && keys.Length <= 2 && keys.All(c => c.Length == 1) ? keys.Select(c => Picture(c[0])).ToArray() : new Sprite?[0];
            if (pictures.Any(p => p == null)) pictures = new Sprite?[0];
            ShowPictures(pictures);
            if (ShownName != null)
                ShownName.text = pictures.Length == 1 ? "" : pictures.Length == 2 ? "/" : keys.Length == 0 ? Localized("LocID:3015", "NONE")
                    : string.Join(" / ", keys.Select(c => string.Join("+", c.Select(FlightControls.InputName)))).ToUpperInvariant();
            if (ConsoleName != null) ConsoleName.SetActive(true);
        }

        Image? mSecond;
        Vector2 mSpritePlace;
        bool mPlaceKept;

        void ShowPictures(Sprite?[] pictures)
        {
            if (Sprite == null) return;
            var rect = Sprite.rectTransform;
            if (!mPlaceKept) { mPlaceKept = true; mSpritePlace = rect.anchoredPosition; }
            if (pictures.Length == 2 && mSecond == null)
            {
                mSecond = Instantiate(Sprite.gameObject, rect.parent, false).GetComponent<Image>();
                mSecond.name = Sprite.name + " (second)";
            }
            float shift = pictures.Length == 2 ? rect.rect.width * 0.75f + 6f : 0f;
            rect.anchoredPosition = mSpritePlace - new Vector2(shift, 0f);
            Sprite.enabled = pictures.Length > 0;
            if (pictures.Length > 0) Sprite.sprite = pictures[0];
            if (mSecond != null)
            {
                mSecond.gameObject.SetActive(pictures.Length == 2);
                mSecond.enabled = pictures.Length == 2;
                if (pictures.Length == 2)
                {
                    mSecond.sprite = pictures[1];
                    mSecond.rectTransform.anchoredPosition = mSpritePlace + new Vector2(shift, 0f);
                }
            }
        }

        static string Localized(string id, string fallback)
        {
            try { return Main.Instance.LocalizationService.TryLocalize(id, out var s) ? s : fallback; }
            catch { return fallback; }
        }

        static Sprite? Picture(ConfigKey key)
        {
            try
            {
                var list = Main.Instance.MainSettings.ControlSpriteListAsset;
                Dictionary<ConfigKey, ControlSpriteAsset> table;
                if (FlightControls.IsPad(key))
                {
                    int style = 0;
                    var device = InputManager.ActiveDevice;
                    if (device != null && device.DeviceClass == InputDeviceClass.Controller)
                    {
                        if (device.DeviceStyle == InputDeviceStyle.PlayStation3 || device.DeviceStyle == InputDeviceStyle.PlayStation4) style = 2;
                        else if (device.DeviceStyle == InputDeviceStyle.Xbox360) style = 1;
                    }
                    table = style == 2 ? list.PS4_ControlSprites : style == 1 ? list.X360_ControlSprites : list.XboxOne_ControlSprites;
                    if (LynxConfigurableControlOptions.GamepadEquivalents.TryGetValue(key, out var equivalents) && equivalents.Count > style) key = equivalents[style];
                }
                else table = list.MKB_ControlSprites;
                return table != null && table.TryGetValue(key, out var asset) && asset != null ? asset.Data.Sprite : null;
            }
            catch { return null; }
        }

        void StartListening()
        {
            if (mListening || FlightControlsMenu.Listening || Screen == null) return;
            if (ControlRemappingScreenController.CurrentState != ControlRemappingScreenController.MappingState.Default) return;
            mListening = true;
            mWaitRelease = true;
            mCandidate = ConfigKey.None;
            mHeld = 0f;
            FlightControlsMenu.ListeningButton = this;
            Screen.SetCurrentState(ControlRemappingScreenController.MappingState.ActiveMapping, null);
            ActiveMapping?.SendEvent();
            DoozyUtils.ApplyThemePropertyMods(ActiveMods);
            ShowPictures(new Sprite?[0]);
            if (ShownName != null) ShownName.text = Localized("LocID:9503", "HOLD A KEY");
            if (ConsoleName != null) ConsoleName.SetActive(false);
        }

        internal void Cancel() => Stop();

        void Stop()
        {
            if (!mListening) return;
            mListening = false;
            if (FlightControlsMenu.ListeningButton == this) FlightControlsMenu.ListeningButton = null;
            try { Screen?.SetCurrentState(ControlRemappingScreenController.MappingState.Default, null); } catch { }
            DoozyUtils.ApplyThemePropertyMods(DefaultMods);
            InCategory?.SendEvent();
            Show();
        }

        void Bind(ConfigKey key)
        {
            FlightControlsMenu.Set(Id, Slot, key);
            Stop();
        }

        static readonly ConfigKey[] sKeyCandidates = Enumerable.Range((int)ConfigKey.LeftShift, (int)ConfigKey.QuestionMark - (int)ConfigKey.LeftShift + 1)
            .Select(i => (ConfigKey)i)
            .Concat(new[] { ConfigKey.LeftButton, ConfigKey.RightButton, ConfigKey.MiddleButton, ConfigKey.Button4, ConfigKey.Button5,
                            ConfigKey.Button6, ConfigKey.Button7, ConfigKey.Button8, ConfigKey.Button9 })
            .Where(k => Enum.IsDefined(typeof(ConfigKey), k)).ToArray();
        static readonly ConfigKey[] sPadCandidates = Enumerable.Range((int)ConfigKey.LeftStickUp, (int)ConfigKey.Action12 - (int)ConfigKey.LeftStickUp + 1)
            .Concat(Enumerable.Range((int)ConfigKey.Back, (int)ConfigKey.MinusGamepad - (int)ConfigKey.Back + 1))
            .Select(i => (ConfigKey)i)
            .Prepend(ConfigKey.GenericBack)
            .Append(ConfigKey.CommandGamepad)
            .Where(k => Enum.IsDefined(typeof(ConfigKey), k)).ToArray();

        ConfigKey Pressed(InputDevice? pad)
        {
            foreach (var key in PadSlot ? sPadCandidates : sKeyCandidates)
                if (FlightControls.InputValue(key, pad) > 0.5f) return key;
            return ConfigKey.None;
        }

        void Update()
        {
            if (!mListening) return;
            var pad = InputManager.ActiveDevice;
            if (!PadSlot)
            {
                // B on a pad cancels a key slot too
                if (!mWaitRelease && pad != null && pad.Action2.WasPressed) { Stop(); return; }
                // the wheel has no hold: a turn binds it
                if (FlightControls.InputValue(ConfigKey.PositiveScrollWheel, pad) > 0.01f) { Bind(ConfigKey.PositiveScrollWheel); return; }
                if (FlightControls.InputValue(ConfigKey.NegativeScrollWheel, pad) > 0.01f) { Bind(ConfigKey.NegativeScrollWheel); return; }
            }
            var now = Pressed(pad);
            // the click or button that started listening is let go first
            bool anyHeld = now != ConfigKey.None || Input.anyKey || (pad != null && pad.AnyButtonIsPressed);
            if (mWaitRelease) { if (!anyHeld) mWaitRelease = false; return; }

            if (mCandidate != ConfigKey.None && now != mCandidate)
            {
                // let go before the second was up: Esc / B cancels, Backspace / Delete clears the slot
                var shortPress = mCandidate;
                mCandidate = ConfigKey.None;
                mHeld = 0f;
                if (Fill != null) Fill.fillAmount = 0f;
                if (shortPress == ConfigKey.Escape || (PadSlot && shortPress == ConfigKey.Action2)) { Stop(); return; }
                if (shortPress == ConfigKey.Backspace || shortPress == ConfigKey.Delete)
                {
                    Bind(PadSlot ? ConfigKey.NoneGamepad : ConfigKey.None);
                    return;
                }
            }
            if (now == ConfigKey.None) return;
            if (mCandidate == ConfigKey.None) { mCandidate = now; mHeld = 0f; }
            mHeld += Time.unscaledDeltaTime;
            if (Fill != null) Fill.fillAmount = Mathf.Min(1f, mHeld / HoldSeconds);
            if (mHeld >= HoldSeconds) Bind(mCandidate);
        }

        void OnDisable() { if (mListening) Stop(); }
    }

    // ---- the Controls screen's hooks -----------------------------------------------------------------------------------------

    [HarmonyPatch(typeof(ControlRemappingScreenController), nameof(ControlRemappingScreenController.ShowScreen))]
    internal static class ControlRemapping_ShowScreen_Patch
    {
        private static void Postfix(ControlRemappingScreenController __instance)
        {
            try { FlightControlsMenu.AddCategory(__instance); }
            catch (Exception ex) { Plugin.Log.LogError($"[Controls] could not add the FLIGHT category: {ex}"); }
        }
    }

    [HarmonyPatch(typeof(ControlRemappingScreenController), nameof(ControlRemappingScreenController.OptionsAreDirty), MethodType.Getter)]
    internal static class ControlRemapping_OptionsAreDirty_Patch
    {
        private static void Postfix(ref bool __result) { if (FlightControlsMenu.Pending.Count > 0) __result = true; }
    }

    [HarmonyPatch(typeof(ControlRemappingScreenController), nameof(ControlRemappingScreenController.SaveAndApplyOptions))]
    internal static class ControlRemapping_Save_Patch
    {
        private static void Postfix() => FlightControlsMenu.Save();
    }

    [HarmonyPatch(typeof(ControlRemappingScreenController), nameof(ControlRemappingScreenController.CancelAndReloadOptions))]
    internal static class ControlRemapping_Cancel_Patch
    {
        private static void Postfix() => FlightControlsMenu.Discard();
    }

    [HarmonyPatch(typeof(ControlRemappingScreenController), nameof(ControlRemappingScreenController.ResetOptionsToDefaults))]
    internal static class ControlRemapping_Defaults_Patch
    {
        // before the stock reset redraws the screen
        private static void Prefix() => FlightControlsMenu.Defaults();
    }

    [HarmonyPatch(typeof(UnifiedOptionsScreen), "OnDisable")]
    internal static class UnifiedOptionsScreen_OnDisable_FlightControls_Patch
    {
        private static void Postfix() => FlightControlsMenu.Discard();
    }
}
