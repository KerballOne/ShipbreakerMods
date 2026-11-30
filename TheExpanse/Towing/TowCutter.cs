using System.Reflection;
using BBI.Unity.Game;
using HarmonyLib;
using UnityEngine;

namespace TheExpanse
{
    // The tow truck's cutters are the suit's own cutter (CuttingToolController with its ScalpelController and its split saw,
    // CuttingController, and their effects), run as in stock, both at once: the scalpel on the right arm, the saw on the
    // left. In CUTTER mode at the truck's controls, each frame the suit cutter's own update runs twice, once per arm:
    //   scalpel pass:  the cutter in scalpel mode with the scalpel's own state; aimed from the right arm's nozzle along
    //                  the arm; its fire input (CutterFire) is Fire (RT / left mouse);
    //   saw pass:      the cutter in saw mode with the saw's own state; aimed from the left arm's nozzle; its fire input
    //                  is Fire Left (LT / right mouse), its Rotate Angle (CutterAltFire) Rotate Saw Cut (D-pad right / G).
    // Aimed means the main camera is put at the nozzle, looking along the arm, for the length of the pass (the stock code
    // aims from the camera), and put back after. The stock beams, sparks, melting, splits, heat and sounds follow; their
    // beams start at the arms' nozzles (the effects' cut origins). Nothing else is changed; the towed ship cuts at level 1
    // while you sit in the truck (TowCutLevels). The arms point at the aim cursor (TowArms).
    internal static class TowCutter
    {
        internal sealed class Beam
        {
            internal string Name = "";
            internal Vector3 From, End;
            internal bool Hit, Firing;
        }

        internal static readonly Beam Scalpel = new Beam { Name = "scalpel" };
        internal static readonly Beam Saw = new Beam { Name = "saw" };

        static readonly FieldInfo? fCutting = AccessTools.Field(typeof(CuttingToolController), "m_CuttingController");
        static readonly FieldInfo? fScalpel = AccessTools.Field(typeof(CuttingToolController), "m_ScalpelController");
        static readonly FieldInfo? fMode = AccessTools.Field(typeof(CuttingToolController), "mCurrentMode");
        static readonly FieldInfo? fState = AccessTools.Field(typeof(CuttingToolController), "mState");
        static readonly MethodInfo? mCooldown = AccessTools.Method(typeof(CuttingToolController), "HandleCooldown");
        static readonly FieldInfo? fScalpelOrigin = AccessTools.Field(typeof(ScalpelFXController), "m_CutOriginTransform");
        static readonly FieldInfo? fScalpelOffset = AccessTools.Field(typeof(ScalpelFXController), "m_CutOriginOffset");
        static readonly MethodInfo? mScalpelHitFX = AccessTools.Method(typeof(ScalpelFXController), "UpdateHitFX");
        static readonly MethodInfo? mScalpelLine = AccessTools.Method(typeof(ScalpelFXController), "UpdateLine");
        static readonly FieldInfo? fSawOrigin = AccessTools.Field(typeof(CuttingFXController), "m_CutOriginTransform");
        static readonly FieldInfo? fSawOffset = AccessTools.Field(typeof(CuttingFXController), "m_CutOriginOffset");

        static CuttingState sScalpelState = CuttingState.Ready, sSawState = CuttingState.Ready;
        static ScalpelFXController? sScalpelFX;
        static CuttingFXController? sSawFX;
        static Transform? sScalpelFXOrigin, sSawFXOrigin;           // the suit's own, put back out of the truck
        static Vector3 sScalpelFXOffset, sSawFXOffset;
        static bool sOrigins;

        // which pass is running: its inputs and "equipped"
        enum Pass { None, Scalpel, Saw }
        static Pass sPass;

        internal static bool Active => TowTruck.Piloting && Weapons.Allowed && Weapons.Mode == WeaponMode.Cutter && TowArms.Ready && !WeaponWheel.Open;

        internal static void Reset()
        {
            PutOriginsBack();
            TowStockHud.Reset();
            sScalpelState = sSawState = CuttingState.Ready;
            sScalpelFX = null; sSawFX = null;
            sRail = null; sCutting = null;
            sPass = Pass.None;
        }

        // ---- the beams' starts at the arms (while seated in the truck) ------------------------------------------------------

        // Every frame (LateUpdate): the effects' origins on the arms while in the truck; the reticles' ends.
        internal static void Frame()
        {
            if (TowTruck.Piloting && TowTools.Scalpel != null && TowTools.Saw != null) MoveOrigins();
            else PutOriginsBack();
            Beams();
            TurnSaw();
            TowStockHud.Frame();
        }

        // The split saw's cutting guide (the flat rail at the saw's tip) turned about the barrel with the saw's cut (its
        // Rotate Angle): level for a level cut, upright for an upright one. The tool itself stays as it is.
        static Transform? sRail;
        static Vector3 sRailPos;
        static Quaternion sRailRot;
        static float sSawRoll;
        static CuttingController? sCutting;

        static void TurnSaw()
        {
            var muzzle = TowTools.Saw;
            var tool = muzzle != null ? muzzle.parent : null;
            var rail = tool != null ? tool.Find("Rail") : null;
            if (rail == null || muzzle == null) return;
            if (sRail != rail) { sRail = rail; sRailPos = rail.localPosition; sRailRot = rail.localRotation; sSawRoll = 0f; }
            if (sCutting == null) sCutting = Object.FindObjectOfType<CuttingController>();
            var r = sCutting != null ? sCutting.CutRotation : Vector2.right;
            float want = r.sqrMagnitude > 1e-6f ? Mathf.Atan2(r.y, r.x) * Mathf.Rad2Deg : 0f;
            sSawRoll = Mathf.MoveTowardsAngle(sSawRoll, want, 540f * Time.deltaTime);
            // about the barrel's line (through the nozzle, along the tool's length)
            var turn = Quaternion.AngleAxis(sSawRoll, Vector3.forward);
            var axis = new Vector3(muzzle.localPosition.x, muzzle.localPosition.y, sRailPos.z);
            rail.localPosition = axis + turn * (sRailPos - axis);
            rail.localRotation = turn * sRailRot;
        }

        static void MoveOrigins()
        {
            if (sOrigins) return;
            sScalpelFX ??= Object.FindObjectOfType<ScalpelFXController>();
            sSawFX ??= Object.FindObjectOfType<CuttingFXController>();
            if (sScalpelFX == null || sSawFX == null) return;
            sScalpelFXOrigin = fScalpelOrigin?.GetValue(sScalpelFX) as Transform;
            sSawFXOrigin = fSawOrigin?.GetValue(sSawFX) as Transform;
            sScalpelFXOffset = fScalpelOffset?.GetValue(sScalpelFX) is Vector3 a ? a : Vector3.zero;
            sSawFXOffset = fSawOffset?.GetValue(sSawFX) is Vector3 b ? b : Vector3.zero;
            fScalpelOrigin?.SetValue(sScalpelFX, TowTools.Scalpel);
            fScalpelOffset?.SetValue(sScalpelFX, Vector3.zero);
            fSawOrigin?.SetValue(sSawFX, TowTools.Saw);
            fSawOffset?.SetValue(sSawFX, Vector3.zero);
            sOrigins = true;
            Plugin.Log.LogInfo("[Towing] cutters: the suit cutter's scalpel beam starts at the right arm, its saw beam at the left.");
        }

        static void PutOriginsBack()
        {
            if (!sOrigins) return;
            if (sScalpelFX != null) { fScalpelOrigin?.SetValue(sScalpelFX, sScalpelFXOrigin); fScalpelOffset?.SetValue(sScalpelFX, sScalpelFXOffset); }
            if (sSawFX != null) { fSawOrigin?.SetValue(sSawFX, sSawFXOrigin); fSawOffset?.SetValue(sSawFX, sSawFXOffset); }
            sOrigins = false;
            // leaving with a beam on: both states back to ready, as stock does on unequip
            sScalpelState = sSawState = CuttingState.Ready;
        }

        // the HUD's reticles: where each beam meets something (the scalpel's own target; the saw's line along its arm)
        static void Beams()
        {
            bool on = Active;
            var scalpel = on ? Object.FindObjectOfType<ScalpelController>() : null;
            Scalpel.Hit = false; Saw.Hit = false;
            if (on && TowTools.Scalpel != null && scalpel != null)
            {
                Scalpel.From = TowTools.Scalpel.position;
                Scalpel.End = scalpel.Target.Part != null ? scalpel.Target.Position : Scalpel.From + TowTools.Scalpel.forward * scalpel.Data.Range;
                Scalpel.Hit = scalpel.Target.Part != null;
            }
            else Scalpel.From = Scalpel.End = Vector3.zero;
            Scalpel.Firing = on && sScalpelState == CuttingState.Cutting;
            if (on && TowTools.Saw != null)
            {
                Saw.From = TowTools.Saw.position;
                float range = 50f;
                Saw.End = Saw.From + TowTools.Saw.forward * range;
                if (Physics.Raycast(Saw.From, TowTools.Saw.forward, out var hit, range, ~0, QueryTriggerInteraction.Ignore) && !TowTruck.IsTruck(hit.collider))
                { Saw.End = hit.point; Saw.Hit = true; }
            }
            else Saw.From = Saw.End = Vector3.zero;
            Saw.Firing = on && sSawState == CuttingState.Cutting;
        }

        // ---- the two passes -------------------------------------------------------------------------------------------------

        static bool Run(CuttingToolController tool, Pass pass, CuttingToolController.CutterMode mode, ref CuttingState state, Transform? muzzle, System.Action body)
        {
            var camera = LynxCameraController.MainCamera;
            if (muzzle == null || camera == null || fMode == null || fState == null) return false;
            var t = camera.transform;
            var position = t.position; var rotation = t.rotation;
            var savedMode = fMode.GetValue(tool); var savedState = fState.GetValue(tool);
            fMode.SetValue(tool, mode);
            fState.SetValue(tool, state);
            t.SetPositionAndRotation(muzzle.position, Quaternion.LookRotation(muzzle.forward, TowTruck.Transform != null ? TowTruck.Transform.up : Vector3.up));
            sPass = pass;
            try { body(); }
            finally
            {
                sPass = Pass.None;
                state = (CuttingState)fState.GetValue(tool);
                t.SetPositionAndRotation(position, rotation);
                // the cutter left as the scalpel's, so the scalpel's own effect sees its state
                fMode.SetValue(tool, CuttingToolController.CutterMode.Scalpel);
                fState.SetValue(tool, sScalpelState);
            }
            return true;
        }

        [HarmonyPatch(typeof(CuttingToolController), "Update")]
        static class BothArmsUpdate
        {
            static bool Prefix(CuttingToolController __instance)
            {
                if (!Active) return true;
                if (GameSession.CurrentGameState != GameSession.GameState.Gameplay) return false;
                var cutting = fCutting?.GetValue(__instance) as CuttingController;
                var scalpel = fScalpel?.GetValue(__instance) as ScalpelController;
                if (cutting == null || scalpel == null) return true;
                try { mCooldown?.Invoke(__instance, null); } catch { }
                // each pass ends with that arm's clone of the suit cutter's HUD running its own update (TowStockHud)
                Run(__instance, Pass.Scalpel, CuttingToolController.CutterMode.Scalpel, ref sScalpelState, TowTools.Scalpel,
                    () => { scalpel.UpdateScalpel(); TowStockHud.Drive(scalpel: true); });
                // the saw's own "cut done" (its cut speed and cool-down) inside its pass: it only lets the saw ready again
                // while the cutter is in saw mode, and outside the pass it is the scalpel's (the saw stuck after one cut)
                Run(__instance, Pass.Saw, CuttingToolController.CutterMode.Cutter, ref sSawState, TowTools.Saw,
                    () => { cutting.UpdateCutterPassive(); cutting.UpdateCutter(); TowStockHud.Drive(scalpel: false); });
                return false;
            }
        }

        [HarmonyPatch(typeof(CuttingToolController), "FixedUpdate")]
        static class BothArmsFixedUpdate
        {
            static bool Prefix(CuttingToolController __instance)
            {
                if (!Active) return true;
                var cutting = fCutting?.GetValue(__instance) as CuttingController;
                if (cutting == null) return true;
                cutting.FixedUpdateCutterPassive();
                // the saw's cut is made here (its effect's line is laid out from its own position as the cut is made)
                var fx = sSawFX;
                var fxPosition = fx != null ? fx.transform.position : Vector3.zero;
                if (fx != null && TowTools.Saw != null) fx.transform.position = TowTools.Saw.position;
                try { Run(__instance, Pass.Saw, CuttingToolController.CutterMode.Cutter, ref sSawState, TowTools.Saw, cutting.FixedUpdateCutter); }
                finally { if (fx != null) fx.transform.position = fxPosition; }
                return false;
            }
        }

        // the scalpel's beam and hit effect, from its own state (the suit's cutter is not out while seated)
        [HarmonyPatch(typeof(ScalpelFXController), "Update")]
        static class ScalpelBeam
        {
            static bool Prefix(ScalpelFXController __instance)
            {
                if (!Active) return true;
                if (sScalpelState == CuttingState.Cutting)
                {
                    try { mScalpelHitFX?.Invoke(__instance, null); mScalpelLine?.Invoke(__instance, null); } catch { }
                }
                return false;
            }
        }

        // "equipped" during a pass
        [HarmonyPatch(typeof(ScalpelController), nameof(ScalpelController.IsCurrentEquipment), MethodType.Getter)]
        static class ScalpelOut { static void Postfix(ref bool __result) { if (sPass == Pass.Scalpel) __result = true; } }

        [HarmonyPatch(typeof(CuttingController), nameof(CuttingController.IsCurrentEquipment), MethodType.Getter)]
        static class SawOut { static void Postfix(ref bool __result) { if (sPass == Pass.Saw) __result = true; } }

        // the pass's inputs: CutterFire from its trigger, CutterAltFire (the saw's Rotate Angle) from Rotate Saw Cut
        static readonly LynxControls.ActionSetAndId CutterFire = LynxControls.ActionSetAndId.FromEnum(GameplayActions.GameplayActionSet.CutterFire);
        static readonly LynxControls.ActionSetAndId CutterAltFire = LynxControls.ActionSetAndId.FromEnum(GameplayActions.GameplayActionSet.CutterAltFire);

        // a pass does not take the suit's cutter out (its hands and the equipment change stay as they are: the grapple may
        // be out, holding)
        [HarmonyPatch(typeof(CuttingToolController), nameof(CuttingToolController.EquipCutter))]
        static class NotInHand { static bool Prefix() => sPass == Pass.None; }

        static bool Override(LynxControls.ActionSetAndId id, out FlightAction action)
        {
            action = FlightAction.Fire;
            if (sPass == Pass.None) return false;
            if (id.Equals(CutterFire)) { action = sPass == Pass.Scalpel ? FlightAction.Fire : FlightAction.FireLeft; return true; }
            if (sPass == Pass.Saw && id.Equals(CutterAltFire)) { action = FlightAction.SawTurn; return true; }
            return false;
        }

        [HarmonyPatch(typeof(LynxControlExtensions), nameof(LynxControlExtensions.GetInputWasPressed))]
        static class Pressed
        {
            static bool Prefix(LynxControls.ActionSetAndId actionSetAndId, ref bool __result)
            {
                if (!Override(actionSetAndId, out var a)) return true;
                if (Weapons.Looking) { __result = false; return false; }     // holding View: the triggers zoom, the cutters stay off
                __result = FlightControls.WasPressed(a);
                return false;
            }
        }

        [HarmonyPatch(typeof(LynxControlExtensions), nameof(LynxControlExtensions.GetInputIsPressed))]
        static class Held
        {
            static bool Prefix(LynxControls.ActionSetAndId actionSetAndId, ref bool __result)
            {
                if (!Override(actionSetAndId, out var a)) return true;
                if (Weapons.Looking) { __result = false; return false; }     // holding View: the triggers zoom, the cutters stay off
                __result = FlightControls.Held(a);
                return false;
            }
        }

        [HarmonyPatch(typeof(LynxControlExtensions), nameof(LynxControlExtensions.GetInputWasReleased))]
        static class Released
        {
            static bool Prefix(LynxControls.ActionSetAndId actionSetAndId, ref bool __result)
            {
                if (!Override(actionSetAndId, out var a)) return true;
                if (Weapons.Looking) { __result = false; return false; }     // holding View: the triggers zoom, the cutters stay off
                var action = FlightControls.Get(a);
                __result = action.WasHeld && !action.Held;
                return false;
            }
        }

        // A soft glow strip in a color (the truck's lamps use it).
        internal static Material Glow(Color color)
        {
            const int W = 4, H = 32;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "TheExpanse_TowBeam" };
            for (int y = 0; y < H; y++)
            {
                float v = Mathf.Abs((y + 0.5f) / H * 2f - 1f);
                float a = Mathf.Pow(1f - v, 2f);
                var c = Color.Lerp(color, Color.white, Mathf.Pow(1f - v, 6f)) * a;
                c.a = a;
                for (int x = 0; x < W; x++) t.SetPixel(x, y, c);
            }
            t.Apply();
            var m = DrivePlume.AdditiveMaterial(t);
            DrivePlume.SetBrightness(m, 4f);
            return m;
        }
    }
}
