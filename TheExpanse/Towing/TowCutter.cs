using System.Collections.Generic;
using BBI.Unity.Game;
using Unity.Entities;
using UnityEngine;

namespace TheExpanse
{
    // The tow truck's laser cutters, in CUTTER mode: the arms point at the aim point (TowArms), and each cutter's beam
    // runs from its nozzle straight along its arm, up to [Towing] CutterRange, to the first thing it meets (not the truck).
    //   Fire (left mouse / RT):       the right arm's scalpel. Held on one part for ScalpelSeconds, it cuts that part free:
    //                                 all its joints break, the game's way (RemoveHierarchyJointsEvent, as a cut does),
    //                                 whatever their cut level, so no demo charges are needed.
    //   Fire Left (right mouse / LT): the left arm's saw. Held on one spot for SawSeconds, it cuts free every part of the
    //                                 ship within SawRadius of it.
    // Each beam's end is where its reticle is drawn (FlightHud).
    internal static class TowCutter
    {
        internal sealed class Beam
        {
            internal string Name = "";
            internal bool Saw;
            internal Vector3 From, End;
            internal bool Hit, Firing;
            internal StructurePart? Part;
            internal float Held;                    // s on the same part / spot
            internal Vector3 HeldAt;
            internal LineRenderer? Line;
        }

        internal static readonly Beam Scalpel = new Beam { Name = "scalpel" };
        internal static readonly Beam Saw = new Beam { Name = "saw", Saw = true };
        static readonly RaycastHit[] sHits = new RaycastHit[64];
        static Material? sScalpelMaterial, sSawMaterial;

        internal static bool Active => TowTruck.Present && Weapons.Allowed && Weapons.Mode == WeaponMode.Cutter;

        internal static void Reset()
        {
            foreach (var b in new[] { Scalpel, Saw })
            {
                if (b.Line != null) Object.Destroy(b.Line.gameObject);
                b.Line = null; b.Hit = b.Firing = false; b.Part = null; b.Held = 0f;
            }
        }

        // Every frame (LateUpdate, after the arms have moved).
        internal static void Frame()
        {
            bool on = Active && !WeaponWheel.Open;
            Step(Scalpel, TowTools.Scalpel, on && FlightControls.Value(FlightAction.Fire) > 0.5f, on);
            Step(Saw, TowTools.Saw, on && FlightControls.Value(FlightAction.FireLeft) > 0.5f, on);
        }

        static void Step(Beam b, Transform? muzzle, bool firing, bool on)
        {
            b.Firing = false;
            if (!on || muzzle == null) { b.Hit = false; Show(b, false); b.Held = 0f; return; }
            b.From = muzzle.position;
            var dir = muzzle.forward;
            float range = Mathf.Max(5f, Plugin.TowingCutterRange.Value);
            b.End = b.From + dir * range;
            b.Hit = false; b.Part = null;
            int n = Physics.RaycastNonAlloc(b.From, dir, sHits, range, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var hit = sHits[i];
                if (hit.collider == null || hit.distance >= best || TowTruck.IsTruck(hit.collider)) continue;
                if (FlightSeat.PlayerCollider != null && hit.collider == FlightSeat.PlayerCollider) continue;
                best = hit.distance;
                b.End = hit.point; b.Hit = true;
                b.Part = hit.collider.GetComponentInParent<StructurePart>();
            }
            b.Firing = firing;
            Show(b, firing);
            if (!firing || !b.Hit || b.Part == null) { b.Held = 0f; return; }
            // held on the same part (scalpel) or near the same spot (saw)
            bool same = b.Saw ? (b.End - b.HeldAt).sqrMagnitude < 1f : b.Held > 0f && b.HeldAt == b.Part.transform.position;
            if (!same) { b.Held = 0f; b.HeldAt = b.Saw ? b.End : b.Part.transform.position; }
            b.Held += Time.deltaTime;
            float need = Mathf.Max(0.05f, b.Saw ? Plugin.TowingSawSeconds.Value : Plugin.TowingScalpelSeconds.Value);
            if (b.Held < need) return;
            b.Held = 0f;
            if (b.Saw) SawCut(b.End);
            else Cut(b.Part, "scalpel");
        }

        // Every part of the ship around the spot cut free.
        static void SawCut(Vector3 at)
        {
            float radius = Mathf.Max(0.5f, Plugin.TowingSawRadius.Value);
            var parts = new HashSet<StructurePart>();
            foreach (var c in Physics.OverlapSphere(at, radius, ~0, QueryTriggerInteraction.Ignore))
            {
                if (c == null || TowTruck.IsTruck(c)) continue;
                var part = c.GetComponentInParent<StructurePart>();
                if (part != null && FlightModel.IsShipPart(part)) parts.Add(part);
            }
            int cut = 0;
            foreach (var p in parts) if (Cut(p, null)) cut++;
            Plugin.Log.LogInfo($"[Towing] saw: {cut} part(s) cut free within {radius:0.0} m of {at}.");
        }

        // A part cut free: every joint it has broken, as the game's own cut does (the ship's structure splits).
        static bool Cut(StructurePart? part, string? how)
        {
            if (part == null) return false;
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return false;
            var em = world.EntityManager;
            if (part.Entity == Entity.Null || !em.Exists(part.Entity) || em.HasComponent<PendingDestruction>(part.Entity)) return false;
            try
            {
                using (var commands = new EntityCommandBuffer(Unity.Collections.Allocator.TempJob))
                {
                    Main.EventSystem.Post(RemoveHierarchyJointsEvent.GetEvent(part, commands));
                    commands.Playback(em);
                }
                if (how != null) Plugin.Log.LogInfo($"[Towing] {how}: '{part.name}' cut free.");
                return true;
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogWarning($"[Towing] cutting '{part.name}' failed: {ex.Message}");
                return false;
            }
        }

        // ---- the beams ---------------------------------------------------------------------------------------------------

        static void Show(Beam b, bool on)
        {
            if (!on) { if (b.Line != null && b.Line.enabled) b.Line.enabled = false; return; }
            if (b.Line == null) b.Line = MakeLine(b.Saw);
            b.Line.enabled = true;
            b.Line.SetPosition(0, b.From);
            b.Line.SetPosition(1, b.End);
            float flicker = 0.8f + 0.2f * Mathf.PerlinNoise(Time.time * 40f, b.Saw ? 3f : 7f);
            float w = (b.Saw ? 0.5f : 0.18f) * flicker;
            b.Line.startWidth = w * 0.6f;
            b.Line.endWidth = w;
        }

        static LineRenderer MakeLine(bool saw)
        {
            if (sScalpelMaterial == null) sScalpelMaterial = Glow(new Color(0.55f, 0.8f, 1f));
            if (sSawMaterial == null) sSawMaterial = Glow(new Color(1f, 0.55f, 0.2f));
            var go = new GameObject(saw ? "TheExpanse_SawBeam" : "TheExpanse_ScalpelBeam");
            var line = go.AddComponent<LineRenderer>();
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.sharedMaterial = saw ? sSawMaterial : sScalpelMaterial;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.textureMode = LineTextureMode.Stretch;
            return line;
        }

        // A beam's glow: a soft-edged strip across, bright in the middle, in the beam's color.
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
