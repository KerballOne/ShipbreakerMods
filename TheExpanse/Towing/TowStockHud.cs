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
        static bool sGrappleMoved, sGrappleKeptOnAim;
        static readonly Dictionary<RectTransform, Vector3> sGrappleScales = new Dictionary<RectTransform, Vector3>();

        internal static bool CuttersReady => sScalpelHud != null && sSawHud != null;
        internal static bool GrappleReady => sGrapple != null;

        internal static void Reset()
        {
            foreach (var c in sCopies) if (c != null) Object.Destroy(c.gameObject);
            sCopies.Clear(); sStarted.Clear(); sDeepLogged.Clear();
            sScalpelHud = sSawHud = null;
            sDriving = sDriveFailed = false; sNextTry = 0f;
            PutGrappleBack();
            sGrapple = null;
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
            if (Plugin.TowingLog.Value && Time.unscaledTime >= (scalpel ? sNextScalpelState : sNextSawState)) LogPassState(scalpel);
            try { mCutterHudUpdate.Invoke(copy, null); }
            catch (System.Exception e)
            {
                if (!sDriveFailed) { sDriveFailed = true; Plugin.Log.LogWarning($"[Towing] {copy.name}: its update failed: {e.InnerException?.Message ?? e.Message}"); }
            }
            finally { sDriving = false; }
        }

        // what the stock HUD code sees inside each pass, every 3 s (until confirmed in game)
        static float sNextScalpelState, sNextSawState;

        static void LogPassState(bool scalpel)
        {
            if (scalpel) sNextScalpelState = Time.unscaledTime + 3f; else sNextSawState = Time.unscaledTime + 3f;
            var tool = Object.FindObjectOfType<CuttingToolController>();
            string common = tool != null ? $"tool state {tool.State}, fire blocked {tool.IsCutterFireActionBlocked}, overheated {tool.IsOverheated}" : "no tool";
            if (scalpel)
            {
                var s = Object.FindObjectOfType<ScalpelController>();
                Plugin.Log.LogInfo($"[Towing] scalpel pass: {common}; equipped {s?.IsCurrentEquipment}, target valid {s?.Target.IsValid}, target '{(s?.Target.GameObject != null ? s.Target.GameObject.name : "-")}'.");
            }
            else
            {
                var c = Object.FindObjectOfType<CuttingController>();
                var lines = c?.ActiveCutData?.BuffableCutLines;
                Plugin.Log.LogInfo($"[Towing] saw pass: {common}; equipped {c?.IsCurrentEquipment}, valid targets {c?.AnyValidTargetables}, anything in range {c?.AnythingInRange}, " +
                                   $"cooling {c?.IsCoolingDown}, cut lines {lines?.Count}, range {c?.ActiveCutData?.Range}, rotation {c?.CutRotation}, " +
                                   $"clone's lines {(sSawHud != null ? sSawHud.GetComponentsInChildren<CutLineUIObject>(false).Length : -1)} shown.");
            }
        }

        // Every frame (LateUpdate, after the beams are known): each clone moved to its beam; the grapple crosshair to the aim.
        internal static void Frame()
        {
            bool cutters = TowCutter.Active;
            if (cutters) EnsureCutters();
            Place(sScalpelHud, sScalpelBase, cutters, TowCutter.Scalpel);
            Place(sSawHud, sSawBase, cutters, TowCutter.Saw);
            Grapple();
            Diagnose(cutters);
        }

        // every 3 s while a tool is in use: what each reticle is doing (until confirmed in game)
        static float sNextDiagnose;
        static readonly FieldInfo? fCenter = AccessTools.Field(typeof(CuttingUIController), "m_AimedCenterReticleIcon");
        static readonly FieldInfo? fScalpelImage = AccessTools.Field(typeof(CuttingUIController), "m_ScalpelReticle");

        static void Diagnose(bool cutters)
        {
            if (!Plugin.TowingLog.Value || Time.unscaledTime < sNextDiagnose || !(cutters || TowGrapple.InMode)) return;
            sNextDiagnose = Time.unscaledTime + 3f;
            var view = LynxCameraController.MainCamera;
            string context = $"view {FlightCamera.ViewName}, screen {Screen.width}x{Screen.height}, aim on screen {Shown(Pdc.AimPoint)} (the suit camera would put it at {(view != null ? Screen3(view.WorldToScreenPoint(Pdc.AimPoint)) : "-")})";
            if (cutters)
            {
                Plugin.Log.LogInfo($"[Towing] cutter HUDs ({context}):\n  scalpel's: {Seen(sScalpelHud, TowCutter.Scalpel)}\n  saw's: {Seen(sSawHud, TowCutter.Saw)}");
            }
            else if (sGrapple != null)
            {
                var icon = sGrapple.CrosshairIcon;
                string hook = TowGrapple.HookPoint is Vector3 hp ? Shown(hp) : "none";
                Plugin.Log.LogInfo($"[Towing] grapple crosshair ({context}): state {fGrappleState?.GetValue(sGrapple)}, holding {TowGrapple.Holding}, " +
                                   $"snap point on screen {hook}{(sGrappleKeptOnAim ? " (no snap point in view: kept on the aim)" : "")}, root at {Screen3(sGrapple.transform.position)}; " +
                                   $"shown: {Pictures(sGrapple.gameObject)}.");
            }
        }

        static string Screen3(Vector3 p) => $"({p.x:0}, {p.y:0}{(p.z < 0f ? ", BEHIND" : "")})";

        // a clone: whether it runs, where its beam points on screen, and every picture in it that can be seen
        static string Seen(CuttingUIController? c, TowCutter.Beam beam)
        {
            if (c == null) return "not made";
            var view = LynxCameraController.MainCamera;
            string beamAt = (beam.End - beam.From).sqrMagnitude > 0.01f ? Shown(beam.End) : "-";
            var group = c.GetComponent<CanvasGroup>();
            return $"active {c.gameObject.activeInHierarchy}, started {sStarted.Contains(c)}, beam end on screen {beamAt}, root at {Screen3(c.transform.position)}, " +
                   $"own group {(group != null ? $"alpha {group.alpha:0.##} ignores parents {group.ignoreParentGroups}" : "none")}, sibling {c.transform.GetSiblingIndex()} of {(c.transform.parent != null ? c.transform.parent.childCount : 0)}; " +
                   $"shown: {Pictures(c.gameObject)}";
        }

        // Every picture under an object that would be drawn (on, not faded, not culled, on the screen), and how many are
        // left out for which reason.
        static string Pictures(GameObject root)
        {
            int off = 0, faded = 0, culled = 0, offScreen = 0;
            var shown = new List<string>();
            foreach (var g in root.GetComponentsInChildren<Graphic>(true))
            {
                if (!g.isActiveAndEnabled) { off++; continue; }
                float alpha = g.color.a * g.canvasRenderer.GetInheritedAlpha() * g.canvasRenderer.GetAlpha();
                if (alpha < 0.05f) { faded++; continue; }
                if (g.canvasRenderer.cull) { culled++; continue; }
                var p = g.rectTransform.position;
                if (p.x < 0f || p.y < 0f || p.x > Screen.width || p.y > Screen.height) { offScreen++; continue; }
                var size = Vector2.Scale(g.rectTransform.rect.size, (Vector2)g.rectTransform.lossyScale);
                if (shown.Count < 12) shown.Add($"'{g.name}' at {Screen3(p)} {size.x:0}x{size.y:0} px alpha {alpha:0.##}");
            }
            return (shown.Count == 0 ? "NOTHING" : string.Join(", ", shown)) + $" [left out: {off} off, {faded} faded, {culled} culled, {offScreen} off screen]";
        }

        // The suit's own cutter HUD, laid out the same way once while you use the cutter on foot: what it shows in stock.
        static bool sStockLogged;

        [HarmonyPatch(typeof(CuttingUIController), "Update")]
        static class StockBaseline
        {
            static readonly FieldInfo? fSaw = AccessTools.Field(typeof(CuttingUIController), "m_CuttingController");

            static void Postfix(CuttingUIController __instance)
            {
                if (sStockLogged || !Plugin.TowingLog.Value || sCopies.Contains(__instance) || TowTruck.Piloting) return;
                if (!(fSaw?.GetValue(__instance) is CuttingController saw) || !saw.IsCurrentEquipment) return;
                sStockLogged = true;
                Plugin.Log.LogInfo($"[Towing] the suit's own cutter HUD on foot, for comparison: root at {Screen3(__instance.transform.position)}; shown: {Pictures(__instance.gameObject)}.");
                DeepLog(__instance);
            }
        }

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
            if (Plugin.TowingLog.Value && sStarted.Contains(copy) && sDeepLogged.Add(copy)) DeepLog(copy);
            if ((beam.End - beam.From).sqrMagnitude < 0.01f || !Project(beam.End, out var p)) return;
            Vector2 center = LynxCameraController.ScreenCenter;
            copy.transform.position = home + new Vector3(p.x - center.x, p.y - center.y, 0f);
        }

        // once per clone: every group and picture in it, and the canvases and groups above it (until shown in game)
        static readonly HashSet<CuttingUIController> sDeepLogged = new HashSet<CuttingUIController>();

        static void DeepLog(CuttingUIController copy)
        {
            var lines = new List<string>();
            foreach (var g in copy.GetComponentsInParent<CanvasGroup>(true))
                lines.Add($"group '{g.name}' alpha {g.alpha:0.##}{(g.ignoreParentGroups ? " own" : "")}");
            foreach (var c in copy.GetComponentsInParent<Canvas>(true))
                lines.Add($"canvas '{c.name}' {c.renderMode} enabled {c.enabled} order {c.sortingOrder}");
            foreach (var g in copy.GetComponentsInChildren<CanvasGroup>(true))
                lines.Add($"inner group '{g.name}' alpha {g.alpha:0.##}");
            foreach (var m in copy.GetComponentsInChildren<Graphic>(true))
                lines.Add($"picture '{m.name}' ({m.GetType().Name}) on {m.isActiveAndEnabled} color {m.color} at {m.rectTransform.position} size {m.rectTransform.rect.size} " +
                          $"scale {m.rectTransform.lossyScale.x:0.###} cull {m.canvasRenderer.cull} alpha {m.canvasRenderer.GetInheritedAlpha():0.##}");
            foreach (var m in copy.GetComponentsInChildren<Component>(true))
                if (m is Mask || m is RectMask2D) lines.Add($"mask on '{m.name}'");
            Plugin.Log.LogInfo($"[Towing] {copy.name} in detail:\n  " + string.Join("\n  ", lines));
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
        // and its snap onto a target projected with the camera you are looking through (stock projects with the suit's
        // HUD camera, which stays at the suit's head in the truck's seat: the crosshair moved against the aim)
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
                sGrappleKeptOnAim = false;
                if (fGrappleState?.GetValue(__instance)?.ToString() != "HookableInRange") return;
                Vector3 at;
                if (TowGrapple.HookPoint is Vector3 hook && Project(hook, out var p)) at = p;
                else if (Project(Pdc.AimPoint, out var a)) { at = a; sGrappleKeptOnAim = true; }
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

        static string Shown(Vector3 world) => Project(world, out var p) ? Screen3(p) : "BEHIND";
    }
}
