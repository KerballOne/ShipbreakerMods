using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TheExpanse
{
    // The weapon wheel as you see it while seated: a copy of the suit's own tool wheel (and its dark backdrop) on the
    // flight HUD's canvas. The suit's wheel draws on a canvas through its own UI camera, which is off in the flight
    // views: there it was drawn into the world, 16 m out, behind the truck's hull. So the suit's wheel keeps working
    // underneath (its highlighting, sounds and the labels WeaponWheel swaps), only not drawn, and every frame its copy is
    // made to match it: each piece's place, size, on/off, picture, fill, color and text. Nothing is drawn anew.
    internal static class WheelCopy
    {
        sealed class Copy
        {
            internal GameObject Source = null!, Root = null!;
            internal readonly List<(Transform from, Transform to)> Pieces = new List<(Transform, Transform)>();
            internal readonly List<(Graphic from, Graphic to)> Pictures = new List<(Graphic, Graphic)>();
            internal readonly List<(CanvasGroup from, CanvasGroup to)> Groups = new List<(CanvasGroup, CanvasGroup)>();
            internal CanvasGroup? Hidden;           // on the suit's own, alpha 0 while the copy shows
            internal bool HiddenAdded;
            internal float HiddenAlpha;
        }

        static Copy? sWheel, sBackdrop;
        static bool sLogged;

        internal static void Reset()
        {
            Hide();
            foreach (var c in new[] { sWheel, sBackdrop }) if (c?.Root != null) Object.Destroy(c.Root);
            sWheel = sBackdrop = null;
        }

        // On opening: the copies made (once) and shown, the suit's own not drawn. False: no flight HUD to draw on.
        internal static bool Show(GameObject wheel, GameObject? backdrop)
        {
            var canvas = FlightHud.CanvasTransform as RectTransform;
            if (canvas == null) return false;
            if (sWheel == null || sWheel.Root == null || sWheel.Source != wheel) sWheel = Make(wheel, canvas, false);
            if (backdrop != null && (sBackdrop == null || sBackdrop.Root == null || sBackdrop.Source != backdrop)) sBackdrop = Make(backdrop, canvas, true);
            if (sWheel == null) return false;
            foreach (var c in new[] { sBackdrop, sWheel })
            {
                if (c == null) continue;
                c.Root.SetActive(true);
                c.Root.transform.SetAsLastSibling();
                c.Hidden = c.Source.GetComponent<CanvasGroup>();
                c.HiddenAdded = c.Hidden == null;
                if (c.Hidden == null) c.Hidden = c.Source.AddComponent<CanvasGroup>();
                c.HiddenAlpha = c.Hidden.alpha;
                c.Hidden.alpha = 0f;
            }
            Mirror();
            if (Plugin.TowingLog.Value)
            {
                int drawn = 0, total = 0;
                foreach (var g in sWheel.Root.GetComponentsInChildren<Graphic>(true)) { total++; if (g.enabled && g.isActiveAndEnabled && g.color.a > 0.01f) drawn++; }
                var leftCanvas = sWheel.Root.GetComponentInChildren<Canvas>(true);
                Plugin.Log.LogInfo($"[Weapons] wheel copy shown: root active {sWheel.Root.activeInHierarchy}, {drawn} of {total} pictures drawn, " +
                                   $"canvas left in it: {(leftCanvas != null ? leftCanvas.name : "none")}, group alphas [{string.Join(",", System.Linq.Enumerable.Select(sWheel.Root.GetComponentsInChildren<CanvasGroup>(true), x => x.alpha.ToString("0.##")))}].");
            }
            return true;
        }

        internal static void Hide()
        {
            foreach (var c in new[] { sWheel, sBackdrop })
            {
                if (c == null) continue;
                if (c.Root != null) c.Root.SetActive(false);
                if (c.Hidden != null)
                {
                    if (c.HiddenAdded) Object.Destroy(c.Hidden);
                    else c.Hidden.alpha = c.HiddenAlpha;
                }
                c.Hidden = null;
            }
        }

        // Every frame while open (after WeaponWheel's own changes): each copy made to match the suit's wheel.
        internal static void Mirror()
        {
            foreach (var c in new[] { sWheel, sBackdrop })
            {
                if (c == null || c.Root == null || !c.Root.activeSelf) continue;
                foreach (var (from, to) in c.Pieces)
                {
                    if (from == null || to == null) continue;
                    if (to.gameObject.activeSelf != from.gameObject.activeSelf) to.gameObject.SetActive(from.gameObject.activeSelf);
                    to.localPosition = from.localPosition;
                    to.localRotation = from.localRotation;
                    to.localScale = from.localScale;
                    if (from is RectTransform fr && to is RectTransform tr)
                    {
                        tr.anchorMin = fr.anchorMin; tr.anchorMax = fr.anchorMax; tr.pivot = fr.pivot;
                        tr.sizeDelta = fr.sizeDelta; tr.anchoredPosition = fr.anchoredPosition;
                    }
                }
                foreach (var (from, to) in c.Pictures)
                {
                    if (from == null || to == null) continue;
                    if (to.enabled != from.enabled) to.enabled = from.enabled;
                    if (to.color != from.color) to.color = from.color;
                    if (from is Image fi && to is Image ti)
                    {
                        if (ti.sprite != fi.sprite) ti.sprite = fi.sprite;
                        if (ti.fillAmount != fi.fillAmount) ti.fillAmount = fi.fillAmount;
                    }
                    else if (from is TMP_Text ft && to is TMP_Text tt)
                    {
                        if (tt.text != ft.text) tt.text = ft.text;
                        if (tt.fontSize != ft.fontSize) tt.fontSize = ft.fontSize;
                    }
                }
                foreach (var (from, to) in c.Groups)
                    if (from != null && to != null && to.alpha != from.alpha) to.alpha = from.alpha;
            }
        }

        // A copy of a piece of the suit's HUD on the flight HUD's canvas: only its pictures, masks and groups kept (no
        // scripts), placed and sized on the screen as the suit's own is in the suit (its canvas's units to the flight
        // HUD's). The backdrop covers the whole screen.
        static Copy? Make(GameObject source, RectTransform canvas, bool fullScreen)
        {
            // made under a switched-off holder, so none of its scripts wake (the first copy's UIView woke and hid it), then
            // stripped in the order Unity allows: scripts first, then the raycaster, then the nested Canvas they need
            var holder = new GameObject("TheExpanse_CopyHolder");
            holder.SetActive(false);
            var go = Object.Instantiate(source, holder.transform, false);
            go.name = "TheExpanse_Copy_" + source.name;
            go.SetActive(false);
            for (int pass = 0; pass < 3; pass++)
                foreach (var b in go.GetComponentsInChildren<Component>(true))
                {
                    if (b == null || b is Transform || b is CanvasRenderer || b is Graphic || b is Mask || b is RectMask2D || b is CanvasGroup) continue;
                    bool last = b is Canvas, middle = b is GraphicRaycaster;
                    if ((pass == 0 && (last || middle)) || (pass == 1 && last)) continue;
                    Object.DestroyImmediate(b);
                }
            go.transform.SetParent(canvas, false);
            Object.Destroy(holder);
            var copy = new Copy { Source = source, Root = go };
            var from = source.GetComponentsInChildren<Transform>(true);
            var to = go.GetComponentsInChildren<Transform>(true);
            for (int i = 1; i < from.Length && i < to.Length; i++) copy.Pieces.Add((from[i], to[i]));
            var fromG = source.GetComponentsInChildren<Graphic>(true);
            var toG = go.GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < fromG.Length && i < toG.Length; i++) copy.Pictures.Add((fromG[i], toG[i]));
            var fromC = source.GetComponentsInChildren<CanvasGroup>(true);
            var toC = go.GetComponentsInChildren<CanvasGroup>(true);
            for (int i = 0; i < fromC.Length && i < toC.Length; i++)
                if (fromC[i].transform != source.transform) copy.Groups.Add((fromC[i], toC[i]));
            foreach (var g in go.GetComponents<CanvasGroup>()) { g.alpha = 1f; g.ignoreParentGroups = false; }

            var rect = (RectTransform)go.transform;
            var ours = canvas.GetComponent<Canvas>();
            var theirs = source.GetComponentInParent<Canvas>()?.rootCanvas;
            float ourScale = ours != null ? ours.scaleFactor : 1f, theirScale = theirs != null ? theirs.scaleFactor : 1f;
            if (fullScreen)
            {
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = Vector2.zero; rect.sizeDelta = Vector2.zero;
                rect.localScale = Vector3.one; rect.localRotation = Quaternion.identity;
            }
            else if (theirs != null)
            {
                // where it sits in its own canvas (canvas units from the middle) and its size there, in our units
                var theirRoot = theirs.transform;
                Vector3 local = theirRoot.InverseTransformPoint(source.transform.position);
                float k = theirScale / Mathf.Max(1e-4f, ourScale);
                float size = source.transform.lossyScale.x / Mathf.Max(1e-6f, theirRoot.lossyScale.x);
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = ((RectTransform)source.transform).pivot;
                rect.sizeDelta = ((RectTransform)source.transform).rect.size;
                rect.anchoredPosition = new Vector2(local.x, local.y) * k;
                rect.localScale = Vector3.one * size * k;
                rect.localRotation = Quaternion.identity;
            }
            if (!sLogged)
            {
                sLogged = true;
                Plugin.Log.LogInfo($"[Weapons] wheel copy: '{source.name}' copied onto the flight HUD ({copy.Pieces.Count} pieces, {copy.Pictures.Count} pictures); " +
                                   $"its canvas '{(theirs != null ? theirs.name : "-")}' ({(theirs != null ? theirs.renderMode.ToString() : "-")}, scale {theirScale:0.###}) to ours (scale {ourScale:0.###}); " +
                                   $"at {rect.anchoredPosition}, size {rect.sizeDelta}, scale {rect.localScale.x:0.###}.");
            }
            return copy;
        }
    }
}
