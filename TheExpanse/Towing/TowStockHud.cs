using System.Collections.Generic;
using System.Reflection;
using BBI.Unity.Game;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace TheExpanse
{
    // The tow truck's reticles are the suit's own HUD, run by its own code.
    //   cutters: the suit cutter's HUD (CuttingUIController with its scalpel reticle, cut lines, edge dots, cool-down
    //            ring and range warnings) cloned twice, scripts and all, one per arm. Each clone's own update runs inside
    //            its arm's pass (TowCutter), where the stock cutter is in that arm's mode and state and the camera looks
    //            out of that arm's nozzle, so it shows, colors and previews exactly as the suit's does for that tool.
    //            Its whole HUD is then moved from the screen's middle to where that arm's beam points.
    //   grapple: the suit's own grapple crosshair (GrappleCrosshairController), left running as in stock: it snaps onto
    //            what the legs' grapple can hook (stock), otherwise it is moved from the screen's middle to the aim; its
    //            pictures [Towing] GrappleReticleScale larger.
    internal static class TowStockHud
    {
        static readonly MethodInfo? mCutterHudUpdate = AccessTools.Method(typeof(CuttingUIController), "Update");
        static readonly string[] CutterHudParts =
            { "m_CutWarningUI", "m_AimedCenterReticleIcon", "m_CuttingCooldownUI", "m_EdgeDetectionPointContainer", "m_ScalpelReticle" };
        static readonly FieldInfo? fGrappleState = AccessTools.Field(typeof(GrappleCrosshairController), "mCurrentGrappleState");

        static CuttingUIController? sScalpelHud, sSawHud;
        static Vector3 sScalpelBase, sSawBase;
        static readonly HashSet<CuttingUIController> sCopies = new HashSet<CuttingUIController>();
        static readonly HashSet<CuttingUIController> sStarted = new HashSet<CuttingUIController>();
        static bool sDriving, sDriveFailed;
        static float sNextTry;

        static GrappleCrosshairController? sGrapple;
        static Vector3 sGrappleBase;
        static bool sGrappleMoved;
        static readonly Dictionary<RectTransform, Vector3> sGrappleScales = new Dictionary<RectTransform, Vector3>();

        internal static bool CuttersReady => sScalpelHud != null && sSawHud != null;
        internal static bool GrappleReady => sGrapple != null;
        // the suit grapple crosshair's own state: Nothing, HookableInRange, HookableOutOfRange, NotHookable
        internal static string GrappleState => sGrapple != null ? fGrappleState?.GetValue(sGrapple)?.ToString() ?? "" : "";

        internal static void Reset()
        {
            foreach (var c in sCopies) if (c != null) Object.Destroy(c.gameObject);
            sCopies.Clear(); sStarted.Clear();
            sScalpelHud = sSawHud = null;
            sDriving = sDriveFailed = false; sNextTry = 0f;
            PutGrappleBack();
            sGrapple = null;
            InfoBack();
            sInfo = null;
            if (sInfoCopy != null) Object.Destroy(sInfoCopy.gameObject);
            sInfoCopy = null;
        }

        // ---- the cutters' HUD clones ----------------------------------------------------------------------------------------

        static void EnsureCutters()
        {
            if (CuttersReady || Time.unscaledTime < sNextTry) return;
            sNextTry = Time.unscaledTime + 2f;
            CuttingUIController? stock = null;
            foreach (var c in Resources.FindObjectsOfTypeAll<CuttingUIController>())
                if (c != null && c.gameObject.scene.IsValid() && !sCopies.Contains(c)) { stock = c; break; }
            if (stock == null || FlightHud.CanvasTransform == null) return;
            sScalpelHud ??= Clone(stock, "TheExpanse_ScalpelHud", out sScalpelBase);
            sSawHud ??= Clone(stock, "TheExpanse_SawHud", out sSawBase);
        }

        static CuttingUIController? Clone(CuttingUIController stock, string name, out Vector3 home)
        {
            var go = Object.Instantiate(stock.gameObject, stock.transform.parent, false);
            go.name = name;
            // laid out as the suit's, then moved onto the flight HUD's own canvas (same place and size on the screen): the
            // suit's HUD canvas is faded out in the truck's views, and the clones drew nothing under it
            if (FlightHud.CanvasTransform != null) go.transform.SetParent(FlightHud.CanvasTransform, true);
            home = go.transform.position;
            var copy = go.GetComponent<CuttingUIController>();
            if (copy == null) { Object.Destroy(go); return null; }
            sCopies.Add(copy);
            // the stock HUD's cut lines and edge dots made while playing: the clone makes its own (its Start)
            foreach (var l in go.GetComponentsInChildren<CutLineUIObject>(true)) Object.DestroyImmediate(l.gameObject);
            foreach (var p in go.GetComponentsInChildren<CutEdgeDetectionUIObject>(true)) Object.DestroyImmediate(p.gameObject);
            // its parts kept outside its own object in the suit's HUD: cloned into it, so the clone has its own
            var outside = new List<string>();
            var keep = new List<Transform>();
            foreach (var f in CutterHudParts)
            {
                var field = AccessTools.Field(typeof(CuttingUIController), f);
                var value = field?.GetValue(copy) as Object;
                var t = value is Component c ? c.transform : value is GameObject g ? g.transform : null;
                if (field == null || t == null) continue;
                if (!t.IsChildOf(go.transform))
                {
                    var dup = Object.Instantiate(t.gameObject, go.transform, true);
                    foreach (var p in dup.GetComponentsInChildren<CutEdgeDetectionUIObject>(true)) Object.DestroyImmediate(p.gameObject);
                    field.SetValue(copy, value is GameObject ? (object)dup : dup.GetComponent(value!.GetType()));
                    t = dup.transform;
                    outside.Add(f);
                }
                keep.Add(t);
            }
            // nothing else of the suit's HUD in the clone: other pictures and scripts under its object taken off
            int dropped = 0;
            for (int i = go.transform.childCount - 1; i >= 0; i--)
            {
                var child = go.transform.GetChild(i);
                if (keep.Exists(k => k == child || k.IsChildOf(child))) continue;
                Object.DestroyImmediate(child.gameObject); dropped++;
            }
            foreach (var b in go.GetComponents<Behaviour>())
                if (!(b is CuttingUIController) && !(b is Graphic) && !(b is Canvas) && !(b is CanvasGroup) && !(b is CanvasScaler)) { Object.DestroyImmediate(b); dropped++; }
            SeeThrough(go);
            go.SetActive(false);
            Plugin.Log.LogInfo($"[Towing] {name}: the suit cutter's HUD cloned from '{stock.name}' (under '{(stock.transform.parent != null ? stock.transform.parent.name : "-")}'); " +
                               $"parts brought in from outside it: {(outside.Count == 0 ? "none" : string.Join(", ", outside))}; {dropped} unrelated piece(s) left out.");
            return copy;
        }

        // Shown through the suit HUD's fade (the flight views fade the suit's HUD out; the weapon wheel shows the same way).
        static void SeeThrough(GameObject go)
        {
            var group = go.GetComponent<CanvasGroup>();
            if (group == null) group = go.AddComponent<CanvasGroup>();
            group.ignoreParentGroups = true;
            group.alpha = 1f;
        }

        // the suit's grapple crosshair shown through the fade while in use, as it was after
        static CanvasGroup? sGrappleGroup;
        static bool sGrappleGroupAdded, sGrappleGroupIgnored;
        static float sGrappleGroupAlpha;

        // Inside an arm's pass (TowCutter): that arm's clone runs its own update.
        internal static void Drive(bool scalpel)
        {
            var copy = scalpel ? sScalpelHud : sSawHud;
            if (copy == null || mCutterHudUpdate == null || !copy.gameObject.activeInHierarchy || !sStarted.Contains(copy)) return;
            copy.transform.position = scalpel ? sScalpelBase : sSawBase;      // laid out on the screen's middle, as stock
            sDriving = true;
            try { mCutterHudUpdate.Invoke(copy, null); }
            catch (System.Exception e)
            {
                if (!sDriveFailed) { sDriveFailed = true; Plugin.Log.LogWarning($"[Towing] {copy.name}: its update failed: {e.InnerException?.Message ?? e.Message}"); }
            }
            finally { sDriving = false; }
        }

        // Every frame (LateUpdate, after the beams are known): each clone moved to its beam; the grapple crosshair to the aim.
        internal static void Frame()
        {
            bool cutters = TowCutter.Active;
            if (cutters) EnsureCutters();
            Place(sScalpelHud, sScalpelBase, cutters && TowCutter.ScalpelInUse, TowCutter.Scalpel);
            Place(sSawHud, sSawBase, cutters && !TowCutter.ScalpelInUse, TowCutter.Saw);
            Grapple();
            InfoCopy();
        }

        static readonly FieldInfo? fCenter = AccessTools.Field(typeof(CuttingUIController), "m_AimedCenterReticleIcon");

        // the cutter in use's clone: where its beam meets what it will cut (the scalpel's snapped target, the saw's hit),
        // as the suit's reticle snaps onto it; with nothing there, at the aim cursor
        static void Place(CuttingUIController? copy, Vector3 home, bool on, TowCutter.Beam beam)
        {
            if (copy == null) return;
            if (copy.gameObject.activeSelf != on) copy.gameObject.SetActive(on);
            if (!on) return;
            // shown through the suit HUD's fade, all of it (its inner groups may have been faded with the suit's HUD)
            foreach (var g in copy.GetComponentsInChildren<CanvasGroup>(true))
            {
                if (g.transform == copy.transform) g.ignoreParentGroups = true;
                if (g.alpha < 1f) g.alpha = 1f;
            }
            Vector3 p;
            if (!(beam.Hit && Project(beam.End, out p)) && !Project(Pdc.AimPoint, out p)) return;
            Vector2 center = LynxCameraController.ScreenCenter;
            copy.transform.position = home + new Vector3(p.x - center.x, p.y - center.y, 0f);
        }

        // ---- the grapple's crosshair (the suit's own) -----------------------------------------------------------------------

        static void Grapple()
        {
            bool on = TowGrapple.InMode && !WeaponWheel.Open;
            if (sGrapple == null)
            {
                if (!on) return;
                sGrapple = Object.FindObjectOfType<GrappleCrosshairController>();
                if (sGrapple == null) return;
            }
            if (!on) { PutGrappleBack(); return; }
            var t = sGrapple.transform;
            if (!sGrappleMoved)
            {
                sGrappleBase = t.position; sGrappleMoved = true;
                sGrappleGroup = sGrapple.GetComponent<CanvasGroup>();
                sGrappleGroupAdded = sGrappleGroup == null;
                if (sGrappleGroup == null) sGrappleGroup = sGrapple.gameObject.AddComponent<CanvasGroup>();
                sGrappleGroupIgnored = sGrappleGroup.ignoreParentGroups; sGrappleGroupAlpha = sGrappleGroup.alpha;
                sGrappleGroup.ignoreParentGroups = true; sGrappleGroup.alpha = 1f;
                float scale = Mathf.Max(0.1f, Plugin.TowingGrappleReticleScale.Value);
                foreach (var image in new[] { sGrapple.CrosshairIcon, sGrapple.CrosshairGrips, sGrapple.ReticuleDeniedImage, sGrapple.ReticuleCenterDot })
                    if (image != null) { sGrappleScales[image.rectTransform] = image.rectTransform.localScale; image.rectTransform.localScale *= scale; }
            }
            // snapped onto something it can hook: where stock put it; otherwise from the screen's middle to the aim
            bool snapped = fGrappleState?.GetValue(sGrapple)?.ToString() == "HookableInRange";
            Vector2 center = LynxCameraController.ScreenCenter;
            t.position = snapped || !Project(Pdc.AimPoint, out var p) ? sGrappleBase : sGrappleBase + new Vector3(p.x - center.x, p.y - center.y, 0f);
        }

        static void PutGrappleBack()
        {
            if (!sGrappleMoved) return;
            sGrappleMoved = false;
            if (sGrapple != null) sGrapple.transform.position = sGrappleBase;
            foreach (var kv in sGrappleScales) if (kv.Key != null) kv.Key.localScale = kv.Value;
            sGrappleScales.Clear();
            if (sGrappleGroup != null)
            {
                if (sGrappleGroupAdded) Object.Destroy(sGrappleGroup);
                else { sGrappleGroup.ignoreParentGroups = sGrappleGroupIgnored; sGrappleGroup.alpha = sGrappleGroupAlpha; }
            }
            sGrappleGroup = null;
        }

        // ---- the part's info (the suit's own panel: name, mass, value, cut level) ---------------------------------------------

        // In CUTTER and GRAPPLE modes the suit HUD's part info panel (ObjectInfoUIController, run by its own code) is shown
        // through the suit HUD's fade. GRAPPLE: stock fills it from what the grapple aims at (from the legs). CUTTER: stock
        // fills it from the grapple's aim too, which is not out; there it is what is under the aim cursor instead.
        static readonly MethodInfo? mSetPart = AccessTools.Method(typeof(ObjectInfoUIController), "SetCurrentPart");
        static readonly MethodInfo? mResetPart = AccessTools.Method(typeof(ObjectInfoUIController), "ResetCurrentPart");
        static ObjectInfoUIController? sInfo;
        static CanvasGroup? sInfoGroup;
        static bool sInfoShown, sInfoGroupAdded, sInfoGroupIgnored, sInfoLogged;
        static float sInfoGroupAlpha;

        internal static bool InfoOn => (TowCutter.Active || (TowGrapple.InMode && !WeaponWheel.Open)) && !FlightScanner.On;

        // Shown through the fade, the suit's own panel drew nothing (as the cutter HUDs before): so a clone of it, scripts and
        // all, on the flight HUD's canvas, at the same place on the screen. Its own code fills it; the suit's grapple, scanner
        // and interaction it reads are handed to it (stock hands them over as they start, before the clone was made).
        static ObjectInfoUIController? sInfoCopy;
        static float sInfoNextTry;
        static readonly string[] InfoRefs = { "mGrapplingHook", "mScanner", "mInteractController", "mCurrentEquipment" };

        static void InfoCopy()
        {
            bool on = InfoOn;
            if (sInfoCopy == null)
            {
                if (!on || Time.unscaledTime < sInfoNextTry) return;
                sInfoNextTry = Time.unscaledTime + 2f;
                ObjectInfoUIController? stock = null;
                foreach (var c in Resources.FindObjectsOfTypeAll<ObjectInfoUIController>())
                    if (c != null && c.gameObject.scene.IsValid() && !c.name.StartsWith("TheExpanse_")) { stock = c; break; }
                if (stock == null || FlightHud.CanvasTransform == null) return;
                var go = Object.Instantiate(stock.gameObject, stock.transform.parent, false);
                go.name = "TheExpanse_PartInfo";
                // the suit's helmet HUD is drawn by its own camera (its units are not the screen's: kept as they were, the
                // clone came out scale 0, off the screen): put where and as large as the suit's panel shows on the screen
                ScreenPlace(stock.transform as RectTransform, go.transform as RectTransform);
                var copy = go.GetComponent<ObjectInfoUIController>();
                if (copy == null) { Object.Destroy(go); return; }
                var handed = new List<string>();
                foreach (var f in InfoRefs)
                {
                    var field = AccessTools.Field(typeof(ObjectInfoUIController), f);
                    if (field == null) continue;
                    field.SetValue(copy, field.GetValue(stock));
                    handed.Add($"{f} {(field.GetValue(copy) == null ? "none" : "set")}");
                }
                // its parts kept outside its own object in the suit's HUD: cloned into it (as the cutter HUD's)
                var outside = new List<string>();
                foreach (var f in InfoParts)
                {
                    var field = AccessTools.Field(typeof(ObjectInfoUIController), f);
                    var value = field?.GetValue(copy) as Object;
                    var t = value is Component c ? c.transform : value is GameObject g ? g.transform : null;
                    if (field == null || t == null || t.IsChildOf(go.transform)) continue;
                    var dup = Object.Instantiate(t.gameObject, go.transform, true);
                    field.SetValue(copy, value is GameObject ? (object)dup : dup.GetComponent(value!.GetType()));
                    outside.Add(f);
                }
                Plugin.Log.LogInfo($"[Towing] part info: parts brought in from outside the panel: {(outside.Count == 0 ? "none" : string.Join(", ", outside))}.");
                SeeThrough(go);
                sInfoCopy = copy;
                Plugin.Log.LogInfo($"[Towing] part info: the suit's panel cloned onto the flight HUD (stock '{stock.name}', active {stock.gameObject.activeInHierarchy}); handed over: {string.Join(", ", handed)}.");
            }
            if (sInfoCopy.gameObject.activeSelf != on) sInfoCopy.gameObject.SetActive(on);
            if (!on) return;
            // shown through the suit HUD's fade, all of it (its inner groups may have been faded with the suit's HUD)
            foreach (var g in sInfoCopy.GetComponentsInChildren<CanvasGroup>(true))
            {
                if (g.transform == sInfoCopy.transform) g.ignoreParentGroups = true;
                if (g.alpha < 1f) g.alpha = 1f;
            }
        }

        // A copy of a piece of the suit's HUD onto the flight HUD (screen overlay): at the screen point and the size the
        // suit's piece is shown at (through its own canvas's camera); half way up the left of the middle if that fails.
        static void ScreenPlace(RectTransform? stock, RectTransform? copy)
        {
            if (copy == null) return;
            var canvas = FlightHud.CanvasTransform;
            copy.SetParent(canvas, false);
            var flight = canvas != null ? canvas.GetComponentInParent<Canvas>() : null;
            float factor = flight != null && flight.scaleFactor > 0f ? flight.scaleFactor : 1f;
            var theirs = stock != null ? stock.GetComponentInParent<Canvas>()?.rootCanvas : null;
            Camera? cam = theirs == null || theirs.renderMode == RenderMode.ScreenSpaceOverlay ? null : (theirs.worldCamera != null ? theirs.worldCamera : Camera.main);
            bool placed = false;
            if (stock != null && stock.rect.height > 0f)
            {
                var corners = new Vector3[4];
                stock.GetWorldCorners(corners);
                Vector2 low = RectTransformUtility.WorldToScreenPoint(cam, corners[0]), high = RectTransformUtility.WorldToScreenPoint(cam, corners[1]);
                Vector2 pivot = RectTransformUtility.WorldToScreenPoint(cam, stock.position);
                float pixels = Mathf.Abs(high.y - low.y);
                if (pixels > 1f && pivot.x > -Screen.width && pivot.x < 2f * Screen.width && pivot.y > -Screen.height && pivot.y < 2f * Screen.height)
                {
                    copy.localScale = Vector3.one * (pixels / (stock.rect.height * factor));
                    copy.position = new Vector3(pivot.x, pivot.y, 0f);
                    placed = true;
                }
                Plugin.Log.LogInfo($"[Towing] part info: the suit's panel is on its canvas '{theirs?.name}' ({theirs?.renderMode}, camera '{(cam != null ? cam.name : "-")}') " +
                                   $"at screen {pivot}, {pixels:0} px high ({stock.rect.height:0} units); the copy {(placed ? $"put there, scale {copy.localScale.x:0.###}" : "put at the fallback place")}.");
            }
            if (!placed)
            {
                copy.localScale = Vector3.one;
                copy.position = new Vector3(Screen.width * 0.3f, Screen.height * 0.55f, 0f);
            }
        }
        static readonly string[] InfoParts = { "m_NameLabel", "m_MassLabel", "m_MassIcon", "m_ValueLabel", "m_CutLevelUIController", "m_BoarderContainer", "m_HealthBar" };

        static void Info()
        {
            if (!InfoOn || !FlightCamera.HudHidden) { InfoBack(); return; }
            if (sInfo == null) sInfo = Object.FindObjectOfType<ObjectInfoUIController>();
            if (sInfo == null || sInfoShown) return;
            sInfoGroup = sInfo.GetComponent<CanvasGroup>();
            sInfoGroupAdded = sInfoGroup == null;
            if (sInfoGroup == null) sInfoGroup = sInfo.gameObject.AddComponent<CanvasGroup>();
            sInfoGroupIgnored = sInfoGroup.ignoreParentGroups; sInfoGroupAlpha = sInfoGroup.alpha;
            sInfoGroup.ignoreParentGroups = true; sInfoGroup.alpha = 1f;
            sInfoShown = true;
            if (!sInfoLogged)
            {
                sInfoLogged = true;
                var path = sInfo.transform.name;
                for (var p = sInfo.transform.parent; p != null; p = p.parent) path = p.name + "/" + path;
                Plugin.Log.LogInfo($"[Towing] the suit's part info panel '{path}' shown through the suit HUD's fade.");
            }
        }

        static void InfoBack()
        {
            if (!sInfoShown) return;
            sInfoShown = false;
            if (sInfoGroup != null)
            {
                if (sInfoGroupAdded) Object.Destroy(sInfoGroup);
                else { sInfoGroup.ignoreParentGroups = sInfoGroupIgnored; sInfoGroup.alpha = sInfoGroupAlpha; }
            }
            sInfoGroup = null;
        }

        // CUTTER mode: the part under the aim cursor, in place of stock's grapple aim
        [HarmonyPatch(typeof(ObjectInfoUIController), "HandleGrapplingHookInfo")]
        static class InfoFromCursor
        {
            static bool Prefix(ObjectInfoUIController __instance)
            {
                if (!TowCutter.Active) return true;
                var part = Pdc.AimHit && Pdc.AimCollider != null ? Pdc.AimCollider.GetComponentInParent<StructurePart>() : null;
                if (part != null && !part.StructurePartAsset.Data.DisplaysInfo) part = null;
                var current = __instance.GetCurrentStructurePart();
                try
                {
                    if (part != null && part != current) mSetPart?.Invoke(__instance, new object[] { part });
                    else if (part == null && current != null) mResetPart?.Invoke(__instance, null);
                }
                catch (System.Exception e) { Plugin.Log.LogWarning($"[Towing] part info: {e.InnerException?.Message ?? e.Message}"); }
                return false;
            }
        }

        // ---- stock hooks ----------------------------------------------------------------------------------------------------

        // a clone's update runs only inside its arm's pass
        [HarmonyPatch(typeof(CuttingUIController), "Update")]
        static class ClonesDriven { static bool Prefix(CuttingUIController __instance) => sDriving || !sCopies.Contains(__instance); }

        [HarmonyPatch(typeof(CuttingUIController), "Start")]
        static class CloneStarted
        {
            // Start makes a fresh cut line, drawn. Stock turns its cut lines off only when the center icon goes from on to
            // off (ToggleAllCutLines returns early otherwise); the clone's icon was copied already off, so the scalpel's
            // clone never turned that line off: the saw's guide bars were drawn beside the scalpel's crosshair. With the
            // icon marked on, stock's own first update turns them off in the scalpel's clone (and leaves them on in the saw's).
            static void Postfix(CuttingUIController __instance)
            {
                if (!sCopies.Contains(__instance)) return;
                sStarted.Add(__instance);
                if (fCenter?.GetValue(__instance) is Image icon) icon.enabled = true;
            }
        }

        // the crosshair laid out from the screen's middle, as stock, before it is moved to the aim
        // and its snap onto a target put where that target is in the view you see: stock projects it with the suit's own
        // camera, which in the truck's seat is still the suit's head (facing the truck's nose while the grapplers' view
        // faces its tail: the crosshair moved against the aim)
        [HarmonyPatch(typeof(GrappleCrosshairController), nameof(GrappleCrosshairController.Update))]
        static class GrappleFromMiddle
        {
            static void Prefix(GrappleCrosshairController __instance)
            {
                if (sGrappleMoved && __instance == sGrapple) __instance.transform.position = sGrappleBase;
            }

            static void Postfix(GrappleCrosshairController __instance)
            {
                if (!sGrappleMoved || __instance != sGrapple) return;
                if (fGrappleState?.GetValue(__instance)?.ToString() != "HookableInRange") return;
                Vector3 at;
                if (TowGrapple.HookPoint is Vector3 hook && Project(hook, out var p)) at = p;
                else if (Project(Pdc.AimPoint, out var a)) at = a;
                else return;
                at.z = 0f;
                if (__instance.CrosshairIcon != null) __instance.CrosshairIcon.rectTransform.position = at;
                if (__instance.ReticuleDeniedImage != null) __instance.ReticuleDeniedImage.rectTransform.position = at;
            }
        }

        // A world point on the screen you see (pixels; z its depth), from the flight view's own pose and field of view
        // (the main camera's transform during the frame is not where the view is drawn from). False: behind the view.
        internal static bool Project(Vector3 world, out Vector3 screen)
        {
            screen = Vector3.zero;
            var camera = Camera.main;
            if (camera == null || !Pdc.View(out var eye, out var rotation)) return false;
            var local = Quaternion.Inverse(rotation) * (world - eye);
            screen.z = local.z;
            if (local.z <= 0.01f) return false;
            float tanV = Mathf.Tan(FlightCamera.ViewFov(camera) * 0.5f * Mathf.Deg2Rad);
            float half = Screen.height * 0.5f;
            Vector2 center = LynxCameraController.ScreenCenter;
            screen = new Vector3(center.x + local.x / local.z / tanV * half, center.y + local.y / local.z / tanV * half, local.z);
            return true;
        }
    }
}
