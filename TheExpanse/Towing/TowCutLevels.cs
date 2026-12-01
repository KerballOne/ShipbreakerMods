using System.Collections.Generic;
using System.Reflection;
using BBI.Unity.Game;
using BBI.Unity.Game.Data;
using BBI.Unity.Core.Utility;
using HarmonyLib;
using UnityEngine;

namespace TheExpanse
{
    // Towing: while you sit at the truck's controls, every part of the towed ship cuts at level 1, and parts only demo
    // charges could cut take the cutters too, so the truck's cutters (the suit's own) go through anything on it. Out of
    // the seat the ship's own levels are back, for the suit.
    //
    // A part's cut level is its CuttingTargetable's PowerRating, read from a CuttingTargetableAsset shared by every part
    // of its type, in every ship. So the asset is not changed: each one the towed ship uses is copied once, the copy set
    // to level 1 (and, where demo charges were the only way, cuttable by the cutters too), and the ship's parts are
    // switched between the copy and their own asset as you sit down and stand up. Parts made later (pieces cut off) join
    // as they are made. Other ships are untouched.
    internal static class TowCutLevels
    {
        static readonly FieldInfo? fAsset = AccessTools.Field(typeof(CuttingTargetable), "mTargetableAsset");
        static readonly FieldInfo? fPower = AccessTools.Field(typeof(CuttingTargetableAsset.CuttingTargetableData), "m_PowerRating");
        static readonly FieldInfo? fBy = AccessTools.Field(typeof(CuttingTargetableAsset.CuttingTargetableData), "m_CuttableBy");
        static readonly FieldInfo? fMelt = AccessTools.Field(typeof(CuttingTargetableAsset.CuttingTargetableData), "m_MeltingTimeRange");
        const float MaxMelt = 5f;       // seconds: the longest a scalpel cut takes on the towed ship from the truck
        static readonly Dictionary<CuttingTargetableAsset, CuttingTargetableAsset> sCopies = new Dictionary<CuttingTargetableAsset, CuttingTargetableAsset>();
        static readonly HashSet<CuttingTargetableAsset> sMine = new HashSet<CuttingTargetableAsset>();
        // every targetable of the ship, with its own asset
        static readonly List<(CuttingTargetable targetable, CuttingTargetableAsset own)> sParts = new List<(CuttingTargetable, CuttingTargetableAsset)>();
        static readonly HashSet<CuttingTargetable> sKnown = new HashSet<CuttingTargetable>();
        static bool sLowered;
        static int sRaised, sOpened;

        const CuttingTargetable.CuttableBy Cutters = CuttingTargetable.CuttableBy.QuickCut | CuttingTargetable.CuttableBy.AimCut | CuttingTargetable.CuttableBy.Scalpel;

        static bool On => Plugin.Enabled.Value && TowSpawn.Active;

        internal static void Reset()
        {
            foreach (var copy in sMine) if (copy != null) Object.Destroy(copy);
            sCopies.Clear();
            sMine.Clear();
            sParts.Clear();
            sKnown.Clear();
            sLowered = false;
            sRaised = sOpened = 0;
        }

        // When the ship has spawned: every part of it.
        internal static void OnShipSpawned()
        {
            if (!On) return;
            int parts = 0;
            foreach (var part in Object.FindObjectsOfType<StructurePart>())
            {
                if (!FlightModel.IsShipPart(part)) continue;
                parts++;
                Add(part.CuttingTargetable);
            }
            Plugin.Log.LogInfo($"[Towing] cut levels: {sParts.Count} cuttable part(s) of the ship's {parts} known ({sCopies.Count} kind(s); " +
                               $"{sRaised} kind(s) above level 1, {sOpened} only demo charges could cut); level 1 while you sit in the truck.");
        }

        // Every frame (Update): level 1 while seated in the truck, the ship's own otherwise.
        internal static void Tick()
        {
            bool want = On && TowTruck.Piloting;
            if (want == sLowered) return;
            sLowered = want;
            int n = 0;
            foreach (var (targetable, own) in sParts)
                if (targetable != null && Set(targetable, want ? sCopies[own] : own)) n++;
            Plugin.Log.LogInfo($"[Towing] cut levels: {n} part(s) {(want ? "at level 1 (in the truck)" : "back to their own levels (out of the truck)")}.");
        }

        static bool Set(CuttingTargetable targetable, CuttingTargetableAsset asset)
        {
            if (fAsset == null || asset == null) return false;
            fAsset.SetValue(targetable, asset);
            return true;
        }

        // A targetable of the ship noted with its own asset, the asset's level 1 copy made, and the copy put on now if
        // the truck is in use.
        static void Add(CuttingTargetable? targetable)
        {
            if (targetable == null || fPower == null || fBy == null || !sKnown.Add(targetable)) return;
            var own = targetable.TargetableAsset;
            if (own == null || sMine.Contains(own) || !own.Data.IsCuttable) return;
            if (!sCopies.TryGetValue(own, out var copy))
            {
                copy = Object.Instantiate(own);
                copy.name = own.name + " (TheExpanse level 1)";
                object data = copy.Data;                 // boxed, so the private fields can be set
                int power = (int)fPower.GetValue(data);
                var by = (CuttingTargetable.CuttableBy)fBy.GetValue(data);
                if (power > 1) sRaised++;
                if ((by & Cutters) == 0) sOpened++;
                fPower.SetValue(data, 1);
                fBy.SetValue(data, by | Cutters);
                // the scalpel melts a part through over its melting time; a heavy cut point's (grade 3: 20 s) outlasts the
                // cutter's heat (it overheats at about 10 s), so the truck's scalpel never got through: at most MaxMelt
                string melt = "";
                if (fMelt?.GetValue(data) is RangeDefinition range && range.Max > MaxMelt)
                {
                    float k = MaxMelt / range.Max;
                    fMelt.SetValue(data, new RangeDefinition(range.Min * k, MaxMelt));
                    melt = $", melting {range.Min:0.#}-{range.Max:0.#} s -> {range.Min * k:0.#}-{MaxMelt:0.#} s";
                }
                copy.Data = (CuttingTargetableAsset.CuttingTargetableData)data;
                sCopies[own] = copy;
                sMine.Add(copy);
                if (Plugin.TowingLog.Value)
                    Plugin.Log.LogInfo($"[Towing] cut level: '{own.name}' level {power} ({by}) -> level 1 ({by | Cutters}) in the truck{melt}.");
            }
            sParts.Add((targetable, own));
            if (sLowered) Set(targetable, copy);
        }

        // Parts made later (the pieces of a cut): as each gets its targetable. Everything made after the towed ship began
        // to spawn is the ship or a piece of it (the bay's parts were made with the level), and its ship tag may not be
        // set yet at this point, so it is not asked for.
        [HarmonyPatch(typeof(StructureHelpers), nameof(StructureHelpers.TryAddCuttingTargetable))]
        static class NewParts
        {
            static void Postfix(StructurePart part, CuttingTargetable cuttingTargetable)
            {
                if (!On || cuttingTargetable == null || part == null) return;
                try { Add(cuttingTargetable); }
                catch (System.Exception ex) { Plugin.Log.LogWarning("[Towing] cut level for a new part failed: " + ex.Message); }
            }
        }
    }
}
