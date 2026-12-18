using System.Collections.Generic;
using System.Text;
using BBI.Unity.Game;
using Unity.Entities;
using UnityEngine;

namespace TheExpanse
{
    // The ship's damage list on the flight HUD: the parts of the ship's main structure that are damaged (their integrity
    // below what they had when first seen) or destroyed (gone, or destroyed by the game), newest first, by the game's own
    // names for them (as the scanner shows). Checked a few hundred parts a frame while seated (the whole ship in well
    // under a second); a part cut loose but whole is not listed.
    internal static class ShipDamage
    {
        sealed class Entry
        {
            internal StructurePart Part = null!;
            internal Entity Entity;
            internal float Max;
            internal string Name = "";
            internal float Share = 1f;          // integrity left, 0..1
            internal bool Destroyed;
            internal float ChangedAt;
            internal Vector3 LastAt;            // where it was last seen (a part gone in the bay was salvaged, not lost)
        }

        const int PerFrame = 300, Lines = 8;
        const float DamagedBelow = 0.97f;
        static readonly List<Entry> sEntries = new List<Entry>();
        static readonly HashSet<StructurePart> sKnown = new HashSet<StructurePart>();
        static int sNext;
        static readonly StringBuilder sText = new StringBuilder();
        static string sShown = "";

        internal static void Reset()
        {
            sEntries.Clear();
            sKnown.Clear();
            sNext = 0;
            sShown = "";
            sTorn.Clear();
            sBay = null;
            sTracked = 0;
        }

        // From WeaponMounts' scan of the ship (the first sit, and after a rescan): its main-structure parts; in a towing
        // game (the game's ship is the ship to tow) every part of it, wherever it hangs.
        internal static void Note(List<StructurePart> shipParts)
        {
            foreach (var part in shipParts)
            {
                if (part == null || !sKnown.Add(part) || (!TowSpawn.Active && !FlightModel.IsMainShipPart(part))) continue;
                sEntries.Add(new Entry { Part = part, Entity = part.Entity, Max = -1f, LastAt = part.transform.position });
            }
        }

        // A part of the game's ship an enemy round is about to hit: listed from now on if the ship's scan missed it (the
        // scan on the first sit does not find every part of a ship kilometers away), its integrity before the hit as
        // its whole.
        internal static void Track(StructurePart part, float before)
        {
            if (part == null || !sKnown.Add(part)) return;
            var e = new Entry { Part = part, Entity = part.Entity, Max = before > 0f ? before : -1f, LastAt = part.transform.position };
            if (e.Max > 0f) NameOf(e);
            sEntries.Add(e);
            sTracked++;
            if (sTracked <= 5 || sTracked % 50 == 0) Plugin.Log.LogInfo($"[Damage] '{part.name}' listed when first hit (the scan missed it; {sTracked} so far).");
        }

        static int sTracked;

        // A part blown off by the enemy turrets (plain hull: no integrity for the list to watch): listed as lost.
        internal static void Lost(StructurePart part)
        {
            if (part == null) return;
            var e = sEntries.Find(x => x.Part == part);
            if (e == null)
            {
                sKnown.Add(part);
                sEntries.Add(e = new Entry { Part = part, Entity = part.Entity, Max = -1f });
            }
            if (e.Destroyed) return;
            e.Destroyed = true;
            e.Share = 0f;
            e.ChangedAt = Time.unscaledTime;
            NameOf(e);
            Build();
        }

        // The list's title: the ship to tow's model in a towing game ("MACKEREL DAMAGE"), else DAMAGE (your ship).
        static string Title => TowSpawn.Active && TowSpawn.ShipModel.Length > 0 ? $"{TowSpawn.ShipModel.ToUpperInvariant()} DAMAGE" : "DAMAGE";

        // The list for the HUD (rich text, colored): empty when nothing is damaged.
        internal static string Text => sShown;

        // Every frame (LateUpdate): a slice of the parts checked while seated.
        internal static void Frame()
        {
            if (sTorn.Count > 0) PushTorn();
            if (!FlightSeat.Seated || sEntries.Count == 0) return;
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return;
            var em = world.EntityManager;
            bool changed = false;
            for (int n = 0; n < PerFrame && sEntries.Count > 0; n++)
            {
                if (sNext >= sEntries.Count) sNext = 0;
                var e = sEntries[sNext++];
                if (e.Destroyed) continue;
                bool gone = e.Part == null || e.Entity == Entity.Null || !em.Exists(e.Entity) || em.HasComponent<PendingDestruction>(e.Entity);
                if (!gone) e.LastAt = e.Part!.transform.position;
                // towing: a part gone into the bay's furnace, processor or barge was salvaged, not lost (by the game's
                // own mark when it is still there to ask, else by where it was last seen)
                if (gone && TowSpawn.Active && (SalvagedMark(em, e.Entity) || InBay(e.LastAt))) { e.Destroyed = true; continue; }
                if (!gone && em.HasComponent<ObjectIntegrityComponent>(e.Entity))
                {
                    var integrity = em.GetComponentData<ObjectIntegrityComponent>(e.Entity);
                    // as first seen: its integrity then, and its name (while the part is there to ask: one blown up
                    // outright is gone before it could be named)
                    if (e.Max < 0f) { e.Max = Mathf.Max(integrity.Current, 1e-3f); NameOf(e); }
                    float share = Mathf.Clamp01(integrity.Current / e.Max);
                    if (integrity.Current <= integrity.Min + 1e-3f && integrity.Max > 0f) gone = true;
                    else if (Mathf.Abs(share - e.Share) > 0.01f)
                    {
                        e.Share = share;
                        if (share < DamagedBelow) { e.ChangedAt = Time.unscaledTime; NameOf(e); }
                        changed = true;
                    }
                }
                if (gone)
                {
                    // destroyed, not just cut off (a part cut loose keeps its entity)
                    if (e.Max >= 0f || e.Share < 1f)
                    {
                        e.Destroyed = true;
                        e.Share = 0f;
                        e.ChangedAt = Time.unscaledTime;
                        NameOf(e);
                        changed = true;
                        Plugin.Log.LogInfo($"[Damage] '{e.Name}' ({(e.Part != null ? e.Part.name : "gone")}) destroyed.");
                        // destroyed but still there (the game's scrap): torn off the ship, all its joints broken
                        if (e.Part != null && e.Entity != Entity.Null && em.Exists(e.Entity) && !em.HasComponent<PendingDestruction>(e.Entity)) TearOff(e.Part);
                        WeaponSounds.ShipPartDestroyed();
                    }
                    else e.Destroyed = true;            // gone before it was ever seen: not listed
                }
            }
            if (changed) Build();
        }

        // A destroyed part torn off: all its joints broken the game's way (RemoveHierarchyJointsEvent, as a cut or a
        // broken joint does: the game splits the ship's structure), then pushed away from the ship a few frames on, once
        // it has its own body (whatever hung on it alone goes with it).
        sealed class Torn { internal StructurePart Part = null!; internal int Frames; }
        static readonly List<Torn> sTorn = new List<Torn>();
        const float TearSpeed = 2.5f;

        static void TearOff(StructurePart part)
        {
            try
            {
                using (var commands = new EntityCommandBuffer(Unity.Collections.Allocator.TempJob))
                {
                    Main.EventSystem.Post(RemoveHierarchyJointsEvent.GetEvent(part, commands));
                    var world = World.DefaultGameObjectInjectionWorld;
                    if (world != null) commands.Playback(world.EntityManager);
                }
                sTorn.Add(new Torn { Part = part });
                Plugin.Log.LogInfo($"[Damage] '{part.name}' torn off the ship.");
            }
            catch (System.Exception ex) { Plugin.Log.LogWarning($"[Damage] tearing '{part.name}' off failed: {ex.Message}"); }
        }

        // the push: a few frames after the tear, away from the ship's middle, on top of the ship's own motion there
        static void PushTorn()
        {
            for (int i = sTorn.Count - 1; i >= 0; i--)
            {
                var t = sTorn[i];
                if (t.Part == null) { sTorn.RemoveAt(i); continue; }
                if (++t.Frames < 4) continue;
                sTorn.RemoveAt(i);
                var body = t.Part.GetComponentInParent<Rigidbody>();
                if (body == null || body.isKinematic) continue;
                // towing: the ship to tow is not the one you fly: away from its middle, on top of the piece's own motion
                var towBox = default(Bounds);
                bool tow = TowSpawn.Active && TowTruck.TryTarget(out towBox);
                var middle = tow ? towBox.center : FlightModel.Frame != null ? FlightModel.Frame.position : body.worldCenterOfMass;
                var away = body.worldCenterOfMass - middle;
                away = away.sqrMagnitude > 1e-4f ? away.normalized : Random.onUnitSphere;
                body.velocity = (tow ? body.velocity : FlightModel.PointVelocity(body.worldCenterOfMass)) + away * TearSpeed;
                body.angularVelocity = Random.insideUnitSphere * 0.6f;
            }
        }

        static bool SalvagedMark(EntityManager em, Entity e)
            => e != Entity.Null && em.Exists(e) && em.HasComponent<Salvaged>(e)
               && em.GetComponentData<Salvaged>(e).SalvagedBy != SalvagedBy.Other;     // Other: blown off by the turrets

        static Transform? sBay;

        static bool InBay(Vector3 at)
        {
            if (sBay == null) sBay = SceneLookup.Root(BackgroundConstants.BayRootObjectName);
            var bay = sBay != null ? sBay.position : Vector3.zero;
            float r = Mathf.Max(250f, Plugin.EnemySafeRadius.Value);
            return (at - bay).sqrMagnitude <= r * r;
        }

        static void NameOf(Entry e)
        {
            if (e.Name.Length > 0) return;
            string raw = e.Part != null ? e.Part.name : "PART";
            string name = raw;
            try
            {
                // the part's display name (ObjectInfo), on the part or on its part asset; a localization key is
                // looked up, a plain name (custom ships' "Display Name OI") used as it is
                var info = e.Part != null ? e.Part.ObjectInfoAsset : null;
                if (info == null && e.Part != null && e.Part.StructurePartAsset != null) info = e.Part.StructurePartAsset.Data.ObjectInfoAsset;
                var id = info != null ? info.Data.ObjectName : "";
                if (!string.IsNullOrWhiteSpace(id))
                    name = Main.Instance.LocalizationService.TryLocalize(id, out var localized) && !string.IsNullOrWhiteSpace(localized) ? localized.Trim() : id.Trim();
            }
            catch { }
            e.Name = name.ToUpperInvariant();
        }

        static readonly Color Yellow = new Color(1f, 0.85f, 0.2f), Orange = new Color(1f, 0.55f, 0.15f), Red = new Color(1f, 0.25f, 0.2f);

        static void Build()
        {
            var listed = sEntries.FindAll(e => e.Name.Length > 0 && (e.Destroyed || e.Share < DamagedBelow));
            if (listed.Count == 0) { sShown = ""; return; }
            listed.Sort((a, b) => b.ChangedAt.CompareTo(a.ChangedAt));
            int destroyed = 0;
            foreach (var e in listed) if (e.Destroyed) destroyed++;
            sText.Clear();
            sText.Append($"{Title}  {listed.Count - destroyed} HIT, {destroyed} LOST\n");
            // one line a part name, at the place of its newest change: how many, their integrity averaged (a destroyed
            // one counts as 0), and how many of them are lost ("FUEL TANK x6  40%  2 LOST"); all lost: DESTROYED
            var lines = new List<string>();
            var groups = new Dictionary<string, (int count, int lost, float sum)>();
            foreach (var e in listed)
            {
                groups.TryGetValue(e.Name, out var g);
                groups[e.Name] = (g.count + 1, g.lost + (e.Destroyed ? 1 : 0), g.sum + (e.Destroyed ? 0f : e.Share));
            }
            var done = new HashSet<string>();
            foreach (var e in listed)
            {
                if (!done.Add(e.Name)) continue;
                var (count, lost, sum) = groups[e.Name];
                float average = sum / count;
                bool allLost = lost == count;
                var color = allLost ? Red : average >= 0.5f ? Yellow : Orange;
                string name = count > 1 ? $"{e.Name} x{count}" : e.Name;
                string state = allLost ? "DESTROYED" : $"{average * 100f:0}%" + (lost > 0 ? $"  {lost} LOST" : "");
                lines.Add($"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{name}  {state}</color>");
            }
            for (int i = 0; i < lines.Count && i < Lines; i++) sText.Append(lines[i]).Append('\n');
            if (lines.Count > Lines) sText.Append($"+{lines.Count - Lines} MORE");
            sShown = sText.ToString().TrimEnd('\n');
        }
    }
}
