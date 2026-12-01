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

        // ---- the cutter in use: the scalpel (right arm) or the saw (left arm) ----------------------------------------------

        // As the suit's cutter: one in use at a time, swapped with Mode Swap (D-pad right / G); Fire cuts with it, and the
        // saw's Rotate Angle (LT / right mouse) turns its cut. The other arm swings out of the way (TowArms).
        internal static bool ScalpelInUse { get; private set; } = true;
        static void Swap()
        {
            if (!Active || !FlightControls.WasPressed(FlightAction.SawTurn)) return;
            ScalpelInUse = !ScalpelInUse;
            // the one put away stops cutting, as stock's mode swap ends a cut
            if (ScalpelInUse) sSawState = CuttingState.Ready; else sScalpelState = CuttingState.Ready;
            Plugin.Log.LogInfo($"[Towing] cutter: {(ScalpelInUse ? "scalpel (right arm)" : "saw (left arm)")} in use.");
        }

        // ---- the beams' starts at the arms (while seated in the truck) ------------------------------------------------------

        // Every frame (LateUpdate): the effects' origins on the arms while in the truck; the reticles' ends.
        internal static void Frame()
        {
            if (TowTruck.Piloting && TowTools.Scalpel != null && TowTools.Saw != null) MoveOrigins();
            else PutOriginsBack();
            Swap();
            Beams();
            TurnSaw();
            TowStockHud.Frame();
        }

        // The split saw's cutting guide (the flat rail at the saw's tip) turned about the barrel with the saw's cut (its
        // Rotate Angle): level for a level cut, upright for an upright one. The tool itself stays as it is.
        static Transform? sRail;
        static Vector3 sRailPos;
        static Quaternion sRailRot;
        static float sSawRoll, sRailBase;
        static CuttingController? sCutting;

        // The angle (about the tool's barrel, from its sideways) its rail's longest side lies at as placed: of the mesh's
        // two longer sides, the one most across the barrel.
        static float RailAngle(Transform rail, Quaternion rotation)
        {
            var mesh = rail.GetComponent<MeshFilter>()?.sharedMesh;
            if (mesh == null) return 0f;
            var size = Vector3.Scale(mesh.bounds.size, rail.localScale);
            Vector3 best = Vector3.right; float length = -1f;
            foreach (var axis in new[] { Vector3.right, Vector3.up, Vector3.forward })
            {
                var inTool = rotation * axis;
                float across = new Vector2(inTool.x, inTool.y).magnitude;
                float l = Vector3.Scale(size, axis).magnitude * across;
                if (l > length) { length = l; best = inTool; }
            }
            return Mathf.Atan2(best.y, best.x) * Mathf.Rad2Deg;
        }

        static void TurnSaw()
        {
            var muzzle = TowTools.Saw;
            var tool = muzzle != null ? muzzle.parent : null;
            var rail = tool != null ? tool.Find("Rail") : null;
            if (rail == null || muzzle == null) return;
            if (sRail != rail)
            {
                sRail = rail; sRailPos = rail.localPosition; sRailRot = rail.localRotation; sSawRoll = 0f;
                sRailBase = RailAngle(rail, sRailRot);
                Plugin.Log.LogInfo($"[Towing] saw: its rail's length lies at {sRailBase:0} degrees about the barrel (0: the tool's sideways).");
            }
            if (sCutting == null) sCutting = Object.FindObjectOfType<CuttingController>();
            var r = sCutting != null ? sCutting.CutRotation : Vector2.right;
            if (r.sqrMagnitude < 1e-6f) r = Vector2.right;
            // the cut's line, as the saw's pass makes it (its camera's screen axes, turned by the cut's rotation), in the
            // tool's own frame: the rail's length laid along it
            var pass = PassRotation(muzzle);
            var cut = pass * new Vector3(r.x, r.y, 0f);
            var local = tool!.InverseTransformDirection(cut);
            float want = Mathf.Atan2(local.y, local.x) * Mathf.Rad2Deg - sRailBase;
            // a line: either way round; the nearer
            if (Mathf.Abs(Mathf.DeltaAngle(sSawRoll, want + 180f)) < Mathf.Abs(Mathf.DeltaAngle(sSawRoll, want))) want += 180f;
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
                // along the saw pass's line (your line of sight, PassPose)
                PassPose(TowTools.Saw, out var from, out var turn);
                var along = turn * Vector3.forward;
                Saw.From = from;
                float range = 50f;
                Saw.End = Saw.From + along * range;
                if (Physics.Raycast(Saw.From, along, out var hit, range, ~0, QueryTriggerInteraction.Ignore) && !TowTruck.IsTruck(hit.collider))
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
            PassPose(muzzle, out var passAt, out var passTurn);
            t.SetPositionAndRotation(passAt, passTurn);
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

        // A pass's camera: on your line of sight through the aim cursor, as the suit's cutter cuts from the helmet's camera:
        // looking along that line, rolled as the view you see, placed on it level with the arm (so the cutter's range counts
        // from about the truck, not from an outside view behind it). The saw's cut is then the plane through your line of
        // sight along its dotted line, exactly what the reticle shows (from the arm it cut anything nearer, on the arm's
        // side, and leaned 10-15 degrees); the scalpel hits what is under the cursor. The arms and their beams follow the aim.
        static void PassPose(Transform muzzle, out Vector3 position, out Quaternion rotation)
        {
            if (Pdc.View(out var eye, out var view))
            {
                var dir = Pdc.CursorDirection(view);
                position = eye + dir * Mathf.Max(0f, Vector3.Dot(muzzle.position - eye, dir));
                rotation = Quaternion.LookRotation(dir, view * Vector3.up);
                return;
            }
            position = muzzle.position;
            rotation = Quaternion.LookRotation(muzzle.forward, TowTruck.Transform != null ? TowTruck.Transform.up : Vector3.up);
        }

        static Quaternion PassRotation(Transform muzzle) { PassPose(muzzle, out _, out var r); return r; }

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
                // the pass of the cutter in use, ending with its clone of the suit cutter's HUD running its own update (TowStockHud)
                if (ScalpelInUse)
                    Run(__instance, Pass.Scalpel, CuttingToolController.CutterMode.Scalpel, ref sScalpelState, TowTools.Scalpel,
                        () => { scalpel.UpdateScalpel(); TowStockHud.Drive(scalpel: true); });
                // the saw's own "cut done" (its cut speed and cool-down) inside its pass: it only lets the saw ready again
                // while the cutter is in saw mode, and outside the pass it is the scalpel's (the saw stuck after one cut)
                else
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
                if (ScalpelInUse) return false;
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
            if (id.Equals(CutterFire)) { action = FlightAction.Fire; return true; }
            if (sPass == Pass.Saw && id.Equals(CutterAltFire)) { action = FlightAction.FireLeft; return true; }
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
