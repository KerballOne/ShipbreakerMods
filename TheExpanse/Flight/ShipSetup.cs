using System;
using System.Collections.Generic;
using System.IO;
using BBI.Unity.Game;
using HarmonyLib;
using UnityEngine;

namespace TheExpanse
{
    // Setup mode ([Flight] SetupMode, also in the options page): fitting a ship for flight by hand, saved in ships.json
    // next to the mod's DLL, one entry per ship model (players can add ships, or edit, add and remove by hand).
    //   RCS thrusters: place demo charges where the blocks go (unlimited charges, no detonation in setup mode), then
    //       SetupRcsKey (Alt+1): every placed charge becomes an RCS block, flat on the surface it is stuck to.
    //   Drive: place a demo charge on the face the exhaust leaves from, SetupDriveKey (Alt+2): the plume burns from
    //       there, along the face's outward normal, as wide as the face.
    //   Seat: stand where the pilot sits, SetupSeatKey (Alt+3): a flight seat there. Only the position is taken: a seat
    //       always faces straight ahead along the ship (ShipAxes), whichever way you look.
    //   SetupRemoveKey (Alt+Backspace): removes the RCS block or seat nearest to where you aim (within 3 m).
    // The charges used are removed.
    //
    // Positions are kept in the frame of one reference part of the ship's main structure (a part whose name is unique on
    // the ship, near its middle, picked at the first save and named in the file), so they fit the ship wherever it is:
    // freshly spawned, or resumed from a save (career or FreePlayPlus), moved, or flown and parked far out. The fittings
    // ride on that part. An entry is found by its model (the ship's spawned root object's name), or, when that object is
    // missing (some resumed saves), by its reference part being on the ship.
    //
    // A ship with no drive set keeps its own (the MCRN Corvette's engine bell, found by its parts); with no seats set,
    // the command chairs found by name. "noBlocks" (the ship) or "noBlock" (one thruster): no block is drawn, and the jets
    // come straight out of the hull panel that is there.
    internal static class ShipSetup
    {
        // ---- the file ------------------------------------------------------------------------------------------------
        [Serializable] internal class ShipsFile { public List<ShipEntry> ships = new List<ShipEntry>(); }

        [Serializable]
        internal class ShipEntry
        {
            public string model = "";
            public string reference = "";           // the part whose frame the positions are in
            public float rcsSize;                   // m, the RCS blocks' base; 0 = 1% of the ship's length
            public bool noBlocks;                   // no blocks drawn: the jets come out of the hull
            public List<DriveEntry> drives = new List<DriveEntry>();   // one plume each
            // the single drive of older files: read into drives, not written again
            [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
            public DriveEntry? drive;
            public List<SeatEntry> seats = new List<SeatEntry>();
            public List<RcsEntry> rcs = new List<RcsEntry>();
            public float pdcSize;                   // m, the placed PDC turrets' width; 0 = the MCRN Corvette's PDC
            public List<PdcEntry> pdcs = new List<PdcEntry>();
        }

        [Serializable] internal class PdcEntry { public V3 position; public V3 up; public V3 forward; }

        // the placed PDC turrets' width when ships.json gives none: the MCRN Corvette's own PDC (its barrel 5.82 m long,
        // its mount 6.6 x 7.9 m: a 5.3 m turret's barrels are 5.8 m)
        internal const float DefaultPdcSize = 5.3f;

        [Serializable] internal class DriveEntry { public bool set; public V3 position; public V3 direction; public float diameter; }
        [Serializable] internal class SeatEntry { public V3 position; public V3 forward; public V3 up; }
        [Serializable] internal class RcsEntry { public V3 position; public V3 up; public V3 forward; public bool noBlock; }

        // a point or direction in the file: just x, y, z (rounded to the millimeter)
        [Serializable]
        internal struct V3
        {
            public float x, y, z;
            public static implicit operator Vector3(V3 v) => new Vector3(v.x, v.y, v.z);
            public static implicit operator V3(Vector3 v) => new V3 { x = Round(v.x), y = Round(v.y), z = Round(v.z) };
            static float Round(float f) => Mathf.Round(f * 1000f) / 1000f;
        }

        static string FilePath => Path.Combine(Path.GetDirectoryName(typeof(ShipSetup).Assembly.Location) ?? ".", "ships.json");
        static ShipsFile? sFile;

        static ShipsFile File
        {
            get
            {
                if (sFile != null) return sFile;
                try
                {
                    sFile = System.IO.File.Exists(FilePath) ? Newtonsoft.Json.JsonConvert.DeserializeObject<ShipsFile>(System.IO.File.ReadAllText(FilePath)) : null;
                }
                catch (Exception ex) { Plugin.Log.LogError($"[Setup] {FilePath} could not be read ({ex.Message}); starting an empty one in memory."); }
                sFile ??= new ShipsFile();
                foreach (var e in sFile.ships)
                {
                    e.drives ??= new List<DriveEntry>();
                    e.pdcs ??= new List<PdcEntry>();
                    if (e.drive != null && e.drive.set && e.drives.Count == 0) e.drives.Add(e.drive);
                    e.drive = null;
                }
                return sFile;
            }
        }

        static void Save()
        {
            try
            {
                System.IO.File.WriteAllText(FilePath, Newtonsoft.Json.JsonConvert.SerializeObject(File, Newtonsoft.Json.Formatting.Indented));
                SetupLog.Saved(FilePath, File.ships.Count, sEntry == null ? "no entry" :
                    $"'{sEntry.model}' ref '{sEntry.reference}', {sEntry.rcs.Count} RCS, {DrivesText(sEntry)}, {sEntry.seats.Count} seat(s)");
            }
            catch (Exception ex) { Plugin.Log.LogError($"[Setup] could not save {FilePath}: {ex.Message}"); }
        }

        // ---- the ship's frame: a reference part -----------------------------------------------------------------------
        static string sModel = "";
        static ShipEntry? sEntry;                   // this ship's entry, once matched (or made in setup)
        static Transform? sRef;                     // the reference part
        static Transform? sMarkers;                 // under the reference part: the seat and drive markers and the RCS blocks
        static readonly List<Transform> sSeats = new List<Transform>();
        static readonly List<(Transform mount, float diameter)> sDrives = new List<(Transform, float)>();

        static string DrivesText(ShipEntry e) => e.drives.Count == 0 ? "stock drive" :
            $"{e.drives.Count} drive(s) of {string.Join(", ", e.drives.ConvertAll(d => $"{d.diameter:0.0} m"))}";
        static Dictionary<string, List<StructurePart>>? sPartsByName;
        internal static string Model => sModel;

        static bool sSpawnSeen;
        static float sLevelLoadedAt;

        // The ship being spawned (set as it starts to spawn, and from the spawn event).
        internal static ShipPreview? Preview;

        // The model: the name of the ship's root module (its prefab), or its asset id if that is not loaded.
        static string ModelOf(ShipPreview? preview)
        {
            // the ship's class ("Mackerel", ...): its archetype, localized as the ship selector and the job board show it
            var archetype = preview?.Archetype ?? "";
            if (archetype.Length > 0)
            {
                try
                {
                    if (Main.Instance.LocalizationService.TryLocalize(archetype, out var localized) && !string.IsNullOrWhiteSpace(localized))
                        return localized.Trim();
                }
                catch { }
                return archetype;
            }
            var root = preview?.ModuleGroup?.RootModule;
            if (root == null) return "";
            var name = root.ModuleDefinition != null ? root.ModuleDefinition.name : "";
            if (name.EndsWith("(Clone)", StringComparison.Ordinal)) name = name.Substring(0, name.Length - "(Clone)".Length);
            if (name.Trim().Length > 0) return name.Trim();
            var guid = root.ModulePrefabRef?.AssetGUID ?? "";
            if (guid.Length == 0) return "";
            // the prefab's address in the game's (or the mod's) asset catalog: ".../Tachi_Rocinante.prefab" -> "Tachi_Rocinante"
            foreach (var locator in UnityEngine.AddressableAssets.Addressables.ResourceLocators)
            {
                if (!(locator is UnityEngine.AddressableAssets.ResourceLocators.ResourceLocationMap)) continue;
                if (!locator.Locate(guid, null, out var locations) || locations == null) continue;
                foreach (var location in locations)
                {
                    var key = location?.PrimaryKey ?? "";
                    if (key.Length == 0 || key == guid) continue;
                    var file = Path.GetFileNameWithoutExtension(key.Replace("\\", "/"));
                    if (file.Length > 0) return file;
                }
            }
            return guid;
        }

        internal static void OnShipSpawned(ShipPreview? preview = null)
        {
            if (preview != null) Preview = preview;
            sSpawnSeen = true;
            Clear();
            sFile = null;                           // read again: it may have been edited by hand
            sShipLength = 0f;
            sPartsByName = null;
            sEntry = null; sRef = null;
            sModel = sTruck != null ? TowTruck.Model : ModelOf(Preview);
            Match();
            SetupLog.Identity(Preview, sModel, sMatchHow);
            Plugin.Log.LogInfo($"[Setup] ship model '{(sModel.Length > 0 ? sModel : "(unknown)")}': " +
                               (sEntry == null ? "not in ships.json." : sRef == null ? $"in ships.json, but its reference part '{sEntry.reference}' is not on the ship." :
                                $"fitted from ships.json (entry '{sEntry.model}', reference part '{sRef.name}')."));
            Apply();
        }

        // The ship's parts by name (built once per ship).
        static Dictionary<string, List<StructurePart>> PartsByName()
        {
            if (sPartsByName != null) return sPartsByName;
            sPartsByName = new Dictionary<string, List<StructurePart>>();
            foreach (var part in UnityEngine.Object.FindObjectsOfType<StructurePart>())
            {
                if (!FlightModel.IsShipPart(part)) continue;
                if (!sPartsByName.TryGetValue(part.name, out var list)) sPartsByName[part.name] = list = new List<StructurePart>();
                list.Add(part);
            }
            return sPartsByName;
        }

        static Transform? UniquePart(string name)
        {
            if (string.IsNullOrEmpty(name) || !PartsByName().TryGetValue(name, out var list)) return null;
            list.RemoveAll(p => p == null);
            if (list.Count == 1) return list[0].transform;
            foreach (var p in list) if (FlightModel.IsMainShipPart(p)) return p.transform;    // several: the one in the main structure
            return list.Count > 0 ? list[0].transform : null;
        }

        // This ship's entry: by model, else by its reference part being on the ship.
        static string sMatchHow = "";

        // ---- towing: the truck is the ship ------------------------------------------------------------------------------
        // In towing the truck (TowTruck) takes the ship's place here: its entry is found by model only, its frame is the
        // truck's own, and fittings are placed by aiming at it (demo charges do not stick to it: it has no parts).
        static Transform? sTruck;

        internal static void UseTruck(Transform truck)
        {
            sTruck = truck;
            sSpawnSeen = true;
            Clear();
            sFile = null;
            sShipLength = 0f;
            sModel = TowTruck.Model;
            Match();
            Plugin.Log.LogInfo($"[Setup] the truck is the ship to fly: {(sEntry != null ? "fitted from ships.json" : "nothing in ships.json yet: a seat at the cab window, the drive at its bell")}.");
            Apply();
        }

        // A point on the truck aimed at (camera ray, within reach), as if a charge were placed there.
        static Placed? AimedAtTruck()
        {
            var camera = Camera.main;
            if (sTruck == null || camera == null) return null;
            var ray = new Ray(camera.transform.position, camera.transform.forward);
            foreach (var c in sTruck.GetComponentsInChildren<Collider>())
                if (c != null && TowTruck.IsTruck(c) && c.Raycast(ray, out var hit, 40f))
                    return new Placed { HasHit = true, Point = hit.point, Normal = hit.normal, Collider = c };
            Plugin.Log.LogInfo("[Setup] aim at the truck (within 40 m) to place it.");
            return null;
        }

        // The charges placed, or on the truck the point aimed at (charges cannot stick to it: any thrown are taken away).
        static Placed[] Marks()
        {
            if (sTruck == null) return sCharges.ToArray();
            foreach (var c in sCharges) if (c.Go != null) RemoveCharge(c.Go);
            sCharges.Clear();
            var aimed = AimedAtTruck();
            return aimed != null ? new[] { aimed } : new Placed[0];
        }

        // RCS blocks' width with none in ships.json: 1% of the ship's length; on the truck 1 m.
        static float RcsDefaultSize() => sTruck != null ? 1f : 0.01f * ShipLength();

        static void Match()
        {
            sEntry = null; sRef = null;
            if (sTruck != null)
            {
                sMatchHow = "towing: the truck; ";
                foreach (var e in File.ships)
                    if (string.Equals(e.model, TowTruck.Model, StringComparison.OrdinalIgnoreCase)) { sEntry = e; sMatchHow += "in ships.json."; break; }
                sRef = sTruck;
                return;
            }
            sMatchHow = $"ships.json has {File.ships.Count} ship(s) [{string.Join(", ", File.ships.ConvertAll(e => $"'{e.model}' ref '{e.reference}'"))}]; ";
            if (sModel.Length > 0)
                foreach (var e in File.ships)
                    if (string.Equals(e.model, sModel, StringComparison.OrdinalIgnoreCase)) { sEntry = e; sMatchHow += $"matched '{e.model}' by model; "; break; }
            // by the reference part only when the model is not known (some resumed saves): stock classes share parts, and a
            // Javelin took the Mackerel's entry over this way, renamed it and saved its own drives over the Mackerel's
            if (sEntry == null && sModel.Length == 0)
                foreach (var e in File.ships)
                    if (!string.IsNullOrEmpty(e.reference) && PartsByName().TryGetValue(e.reference, out var l) && l.Count == 1)
                    {
                        sEntry = e;
                        sMatchHow += $"matched '{e.model}' by its reference part; ";
                        break;
                    }
            if (sEntry == null) { sMatchHow += "no entry for this ship."; return; }
            int named = PartsByName().TryGetValue(sEntry.reference, out var parts) ? parts.Count : 0;
            sRef = UniquePart(sEntry.reference);
            sMatchHow += $"reference part '{sEntry.reference}': {named} on the ship{(sRef != null ? $", using the one at {sRef.position}" : ", NONE found: fittings not placed")}.";
        }

        // A part to be the reference: one whose name is unique on the ship, in its main structure, nearest the middle.
        static Transform? PickReference()
        {
            if (sTruck != null) return sTruck;
            var parts = PartsByName();
            var center = Vector3.zero; int n = 0;
            foreach (var list in parts.Values) foreach (var p in list) if (p != null) { center += p.transform.position; n++; }
            if (n == 0) return null;
            center /= n;
            Transform? best = null; float bestDistance = float.MaxValue;
            foreach (var pair in parts)
            {
                if (pair.Value.Count != 1 || pair.Value[0] == null || !FlightModel.IsMainShipPart(pair.Value[0])) continue;
                float d = (pair.Value[0].transform.position - center).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = pair.Value[0].transform; }
            }
            return best;
        }

        // reference frame <-> world (position and rotation only)
        static bool Ready => sRef != null;
        static Vector3 ToWorld(Vector3 p) => sRef!.position + sRef.rotation * p;
        static Vector3 ToWorldDir(Vector3 d) => sRef!.rotation * d;
        static Vector3 ToShip(Vector3 w) => Quaternion.Inverse(sRef!.rotation) * (w - sRef.position);
        static Vector3 ToShipDir(Vector3 w) => Quaternion.Inverse(sRef!.rotation) * w;

        // the entry to write to in setup mode (made, with a reference part, if the ship has none)
        static ShipEntry? Entry(bool create)
        {
            if (!create) return sEntry;
            if (sEntry != null)
            {
                if (Ready) return sEntry;
                // another variant of the class, without the part the saved positions are measured from
                Plugin.Log.LogWarning($"[Setup] '{sEntry.model}' is in ships.json, but its reference part '{sEntry.reference}' is not on this ship (another variant of the class?): nothing can be fitted here.");
                return null;
            }
            var reference = PickReference();
            if (reference == null) { Plugin.Log.LogWarning("[Setup] no part with a unique name in the ship's main structure: cannot save fittings for it."); return null; }
            sEntry = new ShipEntry { model = sModel.Length > 0 ? sModel : reference.name, reference = reference.name };
            sRef = reference;
            File.ships.Add(sEntry);
            Plugin.Log.LogInfo($"[Setup] new entry '{sEntry.model}' in ships.json, positions in the frame of part '{reference.name}'.");
            return sEntry;
        }

        // ---- what the rest of the mod reads ------------------------------------------------------------------------------
        // The flight seats from the file (empty: the command chairs are found by name).
        internal static IReadOnlyList<Transform> Seats => sSeats;

        // The drive's mouth from the file: where, which way the exhaust goes, how wide.
        internal static bool TryDrive(out Transform mount, out float diameter)
        {
            mount = sDrives.Count > 0 ? sDrives[0].mount : null!; diameter = sDrives.Count > 0 ? sDrives[0].diameter : 0f;
            return mount != null;
        }

        // every drive from the file (the first is the one TryDrive gives); a plume burns from each
        internal static IReadOnlyList<(Transform mount, float diameter)> Drives => sDrives;

        // ---- building the markers and blocks from the file ------------------------------------------------------------------
        static void Clear()
        {
            if (sMarkers != null) UnityEngine.Object.Destroy(sMarkers.gameObject);
            sMarkers = null;
            sSeats.Clear();
            sSeatMarks.Clear();
            sDrives.Clear();
            RcsBlocks.Clear();
            PdcTurrets.Clear();
        }

        internal static void Reset()
        {
            Clear();
            sModel = "";
            sSpawnSeen = false;
            sLevelLoadedAt = Time.unscaledTime;
            sEntry = null; sRef = null;
            sTruck = null;
            sPartsByName = null;
            sCharges.Clear();
            SetupLog.Reset();
            LeaveSetup();
        }

        static void Apply()
        {
            Clear();
            // the truck with nothing set up yet: a seat at its cab window and the drive at its bell (not saved)
            var entry = Entry(false) ?? (sTruck != null ? new ShipEntry { model = TowTruck.Model, reference = sTruck.name } : null);
            if (entry == null || !Ready) return;
            sMarkers = new GameObject("TheExpanse_ShipFittings").transform;
            sMarkers.SetParent(sRef!, false);
            if (sTruck != null && entry.seats.Count == 0 && TowTruck.DefaultSeat(out var seatAt, out var seatForward, out var seatUp))
            {
                var t = new GameObject("TheExpanse_Seat").transform;
                t.SetParent(sMarkers, false);
                t.SetPositionAndRotation(seatAt, Quaternion.LookRotation(seatForward, seatUp));
                sSeats.Add(t);
            }
            if (sTruck != null && entry.drives.Count == 0 && TowTruck.DefaultDrive(out var bell, out var exhaust, out var bellWidth))
            {
                var mount = new GameObject("TheExpanse_DriveMount").transform;
                mount.SetParent(sMarkers, false);
                mount.SetPositionAndRotation(bell, Quaternion.LookRotation(exhaust, sTruck.up));
                sDrives.Add((mount, bellWidth));
            }
            // the drives first: the seats face the way the drives push
            foreach (var drive in entry.drives)
            {
                var mount = new GameObject("TheExpanse_DriveMount").transform;
                mount.SetParent(sMarkers, false);
                var dir = ToWorldDir(drive.direction).normalized;
                mount.SetPositionAndRotation(ToWorld(drive.position), Quaternion.LookRotation(dir, Mathf.Abs(Vector3.Dot(dir, Vector3.up)) > 0.9f ? Vector3.forward : Vector3.up));
                sDrives.Add((mount, drive.diameter));
            }
            // a seat is a position only: it always faces straight ahead along the ship, level with it (the directions in
            // the file are not read: a seat made while looking down used to tilt the whole flight)
            if (entry.seats.Count > 0)
            {
                ShipAxes(out var ahead, out var top, out var how);
                foreach (var seat in entry.seats)
                {
                    var t = new GameObject("TheExpanse_Seat").transform;
                    t.SetParent(sMarkers, false);
                    t.SetPositionAndRotation(ToWorld(seat.position), Quaternion.LookRotation(ahead, top));
                    sSeats.Add(t);
                    sSeatMarks.Add(SeatMark(t));
                }
                Plugin.Log.LogInfo($"[Setup] seats face ahead {ahead}, up {top} (from {how}).");
            }
            float size = entry.rcsSize > 0f ? entry.rcsSize : RcsDefaultSize();
            foreach (var rcs in entry.rcs)
                RcsBlocks.Add(sMarkers, ToWorld(rcs.position), ToWorldDir(rcs.up).normalized, ToWorldDir(rcs.forward).normalized, size,
                              withBlock: !(entry.noBlocks || rcs.noBlock));
            float pdcSize = entry.pdcSize > 0f ? entry.pdcSize : DefaultPdcSize;
            foreach (var pdc in entry.pdcs)
                PdcTurrets.Add(sMarkers, ToWorld(pdc.position), ToWorldDir(pdc.up).normalized, ToWorldDir(pdc.forward).normalized, pdcSize);
            Plugin.Log.LogInfo($"[Setup] '{sModel}': {entry.seats.Count} seat(s), {(entry.drives.Count > 0 ? DrivesText(entry) : "drive found by its parts")}, " +
                               $"{entry.rcs.Count} RCS block(s) of {size:0.00} m, {entry.pdcs.Count} PDC turret(s) of {pdcSize:0.00} m.");
        }

        // The ship's own ahead and up, for its seats: against the exhaust (the drives set up, else the ship's own engine
        // bell or nozzle); with no drive, the flight's frame if it is being flown, else the way ships lie in the bay (nose
        // to the Hab, +z). Up is the flight's while it is being flown, else the bay's. Call with the drives built.
        static void ShipAxes(out Vector3 ahead, out Vector3 top, out string how)
        {
            var frame = FlightModel.UnderWay ? FlightModel.Frame : null;
            if (sTruck != null) { ahead = TowTruck.Forward; top = sTruck.up; how = "the truck"; }
            else
            {
                top = frame != null ? frame.up : Vector3.up;
                if (DrivePlume.TryDriveAxis(out var exhaust)) { ahead = -exhaust; how = sDrives.Count > 0 ? "the drives set up" : "the ship's own drive"; }
                else if (frame != null) { ahead = frame.forward; how = "the flight's frame, no drive found"; }
                else { ahead = Vector3.forward; how = "the bay, no drive found"; }
            }
            ahead = ahead.normalized;
            top = Vector3.ProjectOnPlane(top, ahead);
            if (top.sqrMagnitude < 1e-4f) top = Vector3.ProjectOnPlane(Mathf.Abs(ahead.y) < 0.9f ? Vector3.up : Vector3.forward, ahead);
            top = top.normalized;
        }

        static float sShipLength;

        static float ShipLength()
        {
            if (sShipLength > 0f) return sShipLength;
            if (sTruck != null) return sShipLength = TowTruck.Length;
            var bounds = new Bounds(); bool any = false;
            foreach (var part in UnityEngine.Object.FindObjectsOfType<StructurePart>())
            {
                if (!FlightModel.IsShipPart(part)) continue;
                if (!any) { bounds = new Bounds(part.transform.position, Vector3.zero); any = true; } else bounds.Encapsulate(part.transform.position);
            }
            sShipLength = any ? Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)) : 100f;
            return sShipLength;
        }

        // ---- setup mode ----------------------------------------------------------------------------------------------------
        // A placed charge: the surface it was aimed at as it went down (the game's own aim), and the charge itself, held
        // still where it was put (a charge the game cannot joint to a part, as on thruster nozzles, drifted off).
        sealed class Placed { internal GameObject Go = null!; internal bool HasHit; internal Vector3 Point, Normal; internal Collider? Collider; }
        static readonly List<Placed> sCharges = new List<Placed>();
        static readonly System.Reflection.FieldInfo? sAimField = AccessTools.Field(typeof(DemoChargeController), "mPlacementHitInfo");
        static DemoChargeController? sController;
        static bool sInSetup, sUnlimitedSet;
        internal static bool InSetup => sInSetup;

        // The aim when the place button was pressed (the game's own: the part and surface it targets). The charge made
        // right after takes it. On parts the game cannot joint a charge to (thruster nozzles) the charge is made free-
        // floating and no "deployed" event comes, so the charge is recorded when it is made, not when it is deployed.
        static bool sAimPending;
        static RaycastHit sAim;
        static float sAimAt;

        internal static void NoteAim(RaycastHit aim)
        {
            if (!sInSetup || aim.collider == null) { sAimPending = false; return; }
            sAim = aim; sAimAt = Time.unscaledTime; sAimPending = true;
        }

        internal static void OnChargeMade(DemoChargeInstantiatedEvent ev)
        {
            if (!sInSetup || ev.DemoCharge == null) return;
            var placed = new Placed { Go = ev.DemoCharge };
            if (sAimPending && Time.unscaledTime - sAimAt < 2f)
            {
                placed.HasHit = true; placed.Point = sAim.point; placed.Normal = sAim.normal; placed.Collider = sAim.collider;
            }
            sAimPending = false;
            sCharges.Add(placed);
        }

        // deployed (jointed) or free-floating: held still where it went down, if it is a body of its own
        internal static void OnChargeDeployed(DemoChargeDeployedEvent ev) => Hold(ev.DemoCharge);
        internal static void OnChargeFreeFloating(DemoChargeFreeFloatingEvent ev) => Hold(ev.DemoCharge);

        static void Hold(GameObject? charge)
        {
            if (!sInSetup || charge == null) return;
            if (!sCharges.Exists(c => c.Go == charge)) sCharges.Add(new Placed { Go = charge });   // made unseen
            var body = charge.GetComponentInParent<Rigidbody>();
            if (body == null || body.GetComponentsInChildren<StructurePart>().Length > 1) return;    // jointed into a ship body: leave it
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
        }

        static void EnterSetup()
        {
            sInSetup = true;
            sFile = null;
            Match();
            Apply();
            sCharges.Clear();
            sShipHasPdcs = ShipHasPdcs();
            Main.EventSystem.Post(EnableUnlimitedDemoChargesEvent.GetEvent(true));
            sUnlimitedSet = true;
            Plugin.Log.LogInfo($"[Setup] setup mode on for '{sModel}': place demo charges, then {Key(Plugin.SetupRcsKey)} for RCS blocks, " +
                               $"{Key(Plugin.SetupDriveKey)} for the drive; {Key(Plugin.SetupSeatKey)} makes a seat where you stand; " +
                               $"{Key(Plugin.SetupRemoveKey)} removes the block or seat you aim at.");
        }

        static void LeaveSetup()
        {
            if (!sInSetup) return;
            sInSetup = false;
            ShowSeatMarks(false);
            HoldSuitKeys(false);
            if (sUnlimitedSet && !IsFreePlay()) Main.EventSystem.Post(EnableUnlimitedDemoChargesEvent.GetEvent(false));
            sUnlimitedSet = false;
            Plugin.Log.LogInfo("[Setup] setup mode off.");
        }

        static bool IsFreePlay()
        {
            try { return SceneLoader.Instance.CurrentLevelData.SessionType == GameSession.SessionType.FreeMode; }
            catch { return false; }
        }

        // every frame (Update)
        internal static void Tick()
        {
            // a ship that came without the game's spawn event (some resumed saves): fitted a few seconds into the level
            if (!sSpawnSeen && Preview != null && Time.unscaledTime > sLevelLoadedAt + 8f) OnShipSpawned();
            bool want = Plugin.Enabled.Value && Plugin.FlightSetupMode.Value && sSpawnSeen && !FlightSeat.Seated;
            if (want && !sInSetup) EnterSetup();
            else if (!want && sInSetup) LeaveSetup();
            if (!sInSetup) return;
            ShowSeatMarks(true);
            HoldSuitKeys(Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt));
            sCharges.RemoveAll(c => c.Go == null);
            // fitting with the ship at rest: in the bay, or flown and parked at a stop (positions are in the reference
            // part's frame, so anywhere); not while it still drifts
            bool anyKey = Plugin.SetupRcsKey.Value.IsDown() || Plugin.SetupDriveKey.Value.IsDown() || Plugin.SetupSeatKey.Value.IsDown() ||
                          Plugin.SetupPdcKey.Value.IsDown() || Plugin.SetupRemoveKey.Value.IsDown();
            if (FlightModel.UnderWay && !(FlightModel.Parked && FlightModel.Speed < 0.1f))
            {
                if (anyKey) Plugin.Log.LogInfo($"[Setup] the ship is still moving ({FlightModel.Speed:0.0} m/s): bring it to a stop first.");
                return;
            }
            if (Plugin.SetupRcsKey.Value.IsDown()) MakeRcs();
            if (Plugin.SetupDriveKey.Value.IsDown()) MakeDrive();
            if (Plugin.SetupSeatKey.Value.IsDown()) MakeSeat();
            if (Plugin.SetupPdcKey.Value.IsDown()) MakePdc();
            if (Plugin.SetupRemoveKey.Value.IsDown()) RemoveAimed();
        }

        const string Gap = "\n";          // one item per line
        internal static string Status => !sInSetup ? "" :
            $"SETUP: {sModel}{Gap}" + (sTruck != null ? $"NO CHARGES: AIM AT THE TRUCK, PRESS:{Gap}" : $"CHARGES PLACED = {sCharges.Count}{Gap}") +
            $"RCS: ({Key(Plugin.SetupRcsKey)}) = {sEntry?.rcs.Count ?? 0}{Gap}" +
            $"DRIVE: ({Key(Plugin.SetupDriveKey)}) = {(sEntry != null && sEntry.drives.Count > 0 ? sEntry.drives.Count.ToString() : "STOCK")}{Gap}" +
            $"SEAT: ({Key(Plugin.SetupSeatKey)}) = {(sEntry != null && sEntry.seats.Count > 0 ? $"{sEntry.seats.Count} SET" : sTruck != null ? "CAB WINDOW" : "COMMAND CHAIRS")}{Gap}" +
            $"PDC: ({Key(Plugin.SetupPdcKey)}) = {(sShipHasPdcs ? "SHIP HAS PDCS" : (sEntry?.pdcs.Count ?? 0).ToString())}{Gap}" +
            $"REMOVE: ({Key(Plugin.SetupRemoveKey)})";

        // "Alt+1" for LeftAlt + Alpha1: modifiers first, short names
        static string Key(BepInEx.Configuration.ConfigEntry<BepInEx.Configuration.KeyboardShortcut> entry)
        {
            var shortcut = entry.Value;
            if (shortcut.MainKey == KeyCode.None) return "(none)";
            var parts = new List<string>();
            foreach (var m in shortcut.Modifiers) parts.Add(KeyName(m));
            parts.Add(KeyName(shortcut.MainKey));
            return string.Join("+", parts);
        }

        static string KeyName(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.LeftAlt: case KeyCode.RightAlt: return "Alt";
                case KeyCode.LeftControl: case KeyCode.RightControl: return "Ctrl";
                case KeyCode.LeftShift: case KeyCode.RightShift: return "Shift";
            }
            var name = key.ToString();
            if (name.StartsWith("Alpha", StringComparison.Ordinal) && name.Length == 6) return name.Substring(5);
            if (name.StartsWith("Keypad", StringComparison.Ordinal)) return "Num" + name.Substring(6);
            return name;
        }

        // The surface a charge is stuck to: a short cast back from the charge along each of its axes; the nearest hit on
        // something that is not the charge itself.
        static bool ChargeSurface(Placed placed, out Vector3 point, out Vector3 normal, out Collider? collider)
        {
            point = placed.Point; normal = placed.Normal; collider = placed.Collider;
            if (placed.HasHit) return true;
            if (placed.Go == null || !ChargeSurface(placed.Go, out var hit)) return false;
            point = hit.point; normal = hit.normal; collider = hit.collider;
            return true;
        }

        static bool ChargeSurface(GameObject charge, out RaycastHit surface)
        {
            surface = default;
            var own = new HashSet<Collider>(charge.GetComponentsInChildren<Collider>(true));
            var t = charge.transform;
            bool found = false;
            foreach (var axis in new[] { t.forward, -t.forward, t.up, -t.up, t.right, -t.right })
            {
                var hits = Physics.RaycastAll(t.position + axis * 0.4f, -axis, 1.2f, ~0, QueryTriggerInteraction.Ignore);
                foreach (var hit in hits)
                {
                    if (hit.collider == null || own.Contains(hit.collider)) continue;
                    if (!found || hit.distance < surface.distance) { surface = hit; found = true; }
                }
            }
            return found;
        }

        static void RemoveCharge(GameObject charge)
        {
            var ebc = charge.GetComponentInParent<EntityBlueprintComponent>();
            // destroyed only (its own OnDestroy shuts its entity down): shut down first, the game's info panel still showing
            // it read the dead entity and threw
            UnityEngine.Object.Destroy(ebc != null ? ebc.gameObject : charge);
        }

        static void MakeRcs()
        {
            var entry = Entry(true);
            if (entry == null) return;
            if (entry.rcsSize <= 0f) entry.rcsSize = Mathf.Round(RcsDefaultSize() * 100f) / 100f;
            int made = 0;
            var shipForward = FlightCamera.TryShipFrame(out _, out var fwd, out _) ? fwd : (DrivePlume.TryDriveAxis(out var aft) ? -aft : Vector3.forward);
            int index = 0;
            foreach (var placed in Marks())
            {
                if (!ChargeSurface(placed, out var point, out var normal, out var hitCollider))
                {
                    Plugin.Log.LogInfo($"[Setup] RCS: charge {index + 1}: no surface found (neither the aim nor a cast back); skipped.");
                    index++;
                    continue;
                }
                SetupLog.Used("RCS", index++, placed.HasHit, point, normal, hitCollider);
                var up = normal.normalized;
                var forward = Vector3.ProjectOnPlane(shipForward, up);
                if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(Vector3.up, up);
                entry.rcs.Add(new RcsEntry { position = ToShip(point), up = ToShipDir(up), forward = ToShipDir(forward.normalized) });
                if (placed.Go != null) RemoveCharge(placed.Go);
                made++;
            }
            sCharges.Clear();
            if (made == 0) { Plugin.Log.LogInfo("[Setup] no placed charges to make RCS blocks from."); return; }
            Save();
            Apply();
            Plugin.Log.LogInfo($"[Setup] {made} RCS block(s) added ({entry.rcs.Count} in all).");
        }

        // One drive per placed charge, each sized to the face it is on; they replace the drives set before.
        static void MakeDrive()
        {
            var drives = new List<DriveEntry>();
            int index = 0;
            var marks = Marks();
            if (marks.Length == 0) { Plugin.Log.LogInfo("[Setup] place a demo charge on each drive's face first."); return; }
            // the entry first: the positions are in the frame of its reference part (on a ship with nothing saved yet there
            // was none, and Alt+2 before Alt+3 only gave errors)
            var entry = Entry(true);
            if (entry == null) return;
            foreach (var placed in marks)
            {
                if (!ChargeSurface(placed, out var point, out var hitNormal, out var collider) || collider == null)
                {
                    Plugin.Log.LogInfo($"[Setup] DRIVE: charge {index + 1}: no surface found; skipped.");
                    index++;
                    continue;
                }
                SetupLog.Used("DRIVE", index++, placed.HasHit, point, hitNormal, collider);
                var normal = hitNormal.normalized;
                // on the truck (one mesh) the part's box is the whole truck: the bell's width instead
                float diameter = sTruck != null && TowTruck.DefaultDrive(out _, out _, out var bellWidth) ? bellWidth : FaceWidth(collider, normal);
                drives.Add(new DriveEntry { set = true, position = ToShip(point), direction = ToShipDir(normal), diameter = diameter });
                Plugin.Log.LogInfo($"[Setup] drive {drives.Count} set on '{collider.name}': {diameter:0.0} m across, exhaust along {normal}.");
            }
            if (drives.Count == 0) { Plugin.Log.LogInfo("[Setup] no drive made: none of the charges is on a surface."); return; }
            entry.drives = drives;
            foreach (var c in sCharges.ToArray()) if (c.Go != null) RemoveCharge(c.Go);
            sCharges.Clear();
            Save();
            Apply();
            DrivePlume.Reset();
        }

        // How wide the part's face is across the normal: its mesh's box, the narrower of the two spans across the normal.
        static float FaceWidth(Collider collider, Vector3 normal)
        {
            var filter = collider.GetComponentInParent<MeshFilter>();
            Bounds local; Transform t;
            if (filter != null && filter.sharedMesh != null) { local = filter.sharedMesh.bounds; t = filter.transform; }
            else if (collider is MeshCollider mc && mc.sharedMesh != null) { local = mc.sharedMesh.bounds; t = collider.transform; }
            else return Mathf.Max(0.5f, Mathf.Min(collider.bounds.size.x, collider.bounds.size.z));
            var a = Vector3.Cross(normal, Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            var b = Vector3.Cross(normal, a);
            float minA = float.MaxValue, maxA = float.MinValue, minB = float.MaxValue, maxB = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                var corner = t.TransformPoint(local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                float pa = Vector3.Dot(corner, a), pb = Vector3.Dot(corner, b);
                minA = Mathf.Min(minA, pa); maxA = Mathf.Max(maxA, pa); minB = Mathf.Min(minB, pb); maxB = Mathf.Max(maxB, pb);
            }
            return Mathf.Max(0.5f, Mathf.Min(maxA - minA, maxB - minB));
        }

        // A ship with PDCs of its own (the Corvette's PDC_<name>_ pieces): no placed turrets on it.
        static bool sShipHasPdcs;

        static bool ShipHasPdcs()
        {
            if (sTruck != null) return false;
            foreach (var name in PartsByName().Keys)
                if (name.StartsWith("PDC_", StringComparison.OrdinalIgnoreCase) && name.EndsWith("_Body_01", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // Every placed charge becomes a PDC turret, standing on its surface, its rest pointing to the ship's nose.
        static void MakePdc()
        {
            sShipHasPdcs = ShipHasPdcs();
            if (sShipHasPdcs) { Plugin.Log.LogInfo("[Setup] this ship has PDCs of its own: no turrets placed."); return; }
            var entry = Entry(true);
            if (entry == null) return;
            int made = 0, index = 0;
            var shipForward = FlightCamera.TryShipFrame(out _, out var fwd, out _) ? fwd : (DrivePlume.TryDriveAxis(out var aft) ? -aft : Vector3.forward);
            foreach (var placed in Marks())
            {
                if (!ChargeSurface(placed, out var point, out var normal, out var hitCollider))
                {
                    Plugin.Log.LogInfo($"[Setup] PDC: charge {index + 1}: no surface found; skipped.");
                    index++;
                    continue;
                }
                SetupLog.Used("PDC", index++, placed.HasHit, point, normal, hitCollider);
                var up = normal.normalized;
                var forward = Vector3.ProjectOnPlane(shipForward, up);
                if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(Vector3.up, up);
                entry.pdcs.Add(new PdcEntry { position = ToShip(point), up = ToShipDir(up), forward = ToShipDir(forward.normalized) });
                if (placed.Go != null) RemoveCharge(placed.Go);
                made++;
            }
            sCharges.Clear();
            if (made == 0) { Plugin.Log.LogInfo("[Setup] no placed charges to make PDC turrets from."); return; }
            Save();
            Apply();
            Plugin.Log.LogInfo($"[Setup] {made} PDC turret(s) added ({entry.pdcs.Count} in all).");
        }

        static void MakeSeat()
        {
            var body = FlightSeat.PlayerBody;
            if (body == null) return;
            var entry = Entry(true);
            if (entry == null) return;
            // where you stand only, never the way you look (the directions are written for the file's readers)
            ShipAxes(out var ahead, out var top, out _);
            entry.seats.Add(new SeatEntry { position = ToShip(body.position), forward = ToShipDir(ahead), up = ToShipDir(top) });
            Save();
            Apply();
            Plugin.Log.LogInfo($"[Setup] seat added where you are, facing straight ahead ({entry.seats.Count} in all).");
        }

        // ---- setup keys: the suit's tool keys off while Alt is held --------------------------------------------------------
        // Alt+1..4 are setup's keys; the suit's own 1-4 (cutter, grapple, demo charges, scanner) would also take them and
        // switch tools. While Alt is held in setup mode those actions are off; let go, they are as they were.
        static readonly string[] SuitToolActions =
        {
            GameplayActions.GameplayActionSet.SelectCutter.ToString(), GameplayActions.GameplayActionSet.SelectGrapple.ToString(),
            GameplayActions.GameplayActionSet.SelectDemoCharge.ToString(), GameplayActions.GameplayActionSet.ActivateScanner.ToString(),
            GameplayActions.GameplayActionSet.EquipmentSelectionExtra01.ToString(),
        };
        static readonly Dictionary<InControl.PlayerAction, bool> sHeldOff = new Dictionary<InControl.PlayerAction, bool>();

        static void HoldSuitKeys(bool off)
        {
            if (!off)
            {
                foreach (var pair in sHeldOff) if (pair.Key != null) { pair.Key.ClearInputState(); pair.Key.Enabled = pair.Value; }
                sHeldOff.Clear();
                return;
            }
            var set = LynxControls.Instance?.TryGetLoadedActionSet(LynxControls.PlayerActionSetTypes.GameplayActions);
            if (set == null) return;
            foreach (var action in set.Actions)
            {
                if (action == null) continue;
                // the named tool actions, and any other suit action bound to the 1-4 keys
                if (Array.IndexOf(SuitToolActions, action.Name) < 0 && DigitBinding(action).Length == 0) continue;
                if (!sHeldOff.ContainsKey(action)) { sHeldOff[action] = action.Enabled; action.ClearInputState(); }
                if (action.Enabled) action.Enabled = false;
            }
        }

        // the 1-4 keys among an action's bindings ("" when none)
        static string DigitBinding(InControl.PlayerAction action)
        {
            var found = new List<string>();
            try
            {
                foreach (var b in action.Bindings)
                    if (b is InControl.KeyBindingSource k)
                        for (int i = 0; i < k.Control.IncludeCount; i++)
                        {
                            var key = k.Control.GetInclude(i);
                            if (key == InControl.Key.Key1 || key == InControl.Key.Key2 || key == InControl.Key.Key3 || key == InControl.Key.Key4)
                                found.Add(key.ToString());
                        }
            }
            catch { }
            return string.Join("/", found);
        }

        // ---- seat markers (setup mode only) ----------------------------------------------------------------------------
        // Each seat from the file shown in setup mode as a seated body's shape (a capsule, its nose the way the pilot
        // faces), so it can be aimed at; the one the remove key would take now lit brighter.
        static readonly List<GameObject> sSeatMarks = new List<GameObject>();
        static Material? sSeatDim, sSeatLit;

        static GameObject SeatMark(Transform seat)
        {
            sSeatDim ??= FxShape.GlowMaterial(new Color(1f, 0.6f, 0.1f, 1f), 1f);
            sSeatLit ??= FxShape.GlowMaterial(new Color(1f, 0.9f, 0.3f, 1f), 4f);
            var mark = new GameObject("SetupSeatMark");
            mark.transform.SetParent(seat, false);
            foreach (var (type, at, size) in new[]
            {
                (PrimitiveType.Capsule, Vector3.zero, new Vector3(0.45f, 0.6f, 0.45f)),            // the body, 1.2 m tall
                (PrimitiveType.Cube, new Vector3(0f, 0.45f, 0.3f), new Vector3(0.1f, 0.1f, 0.35f)), // its nose: the way it faces
            })
            {
                var piece = GameObject.CreatePrimitive(type);
                UnityEngine.Object.Destroy(piece.GetComponent<Collider>());
                piece.transform.SetParent(mark.transform, false);
                piece.transform.localPosition = at;
                piece.transform.localScale = size;
                piece.GetComponent<Renderer>().sharedMaterial = sSeatDim;
            }
            mark.SetActive(sInSetup);
            return mark;
        }

        // every frame in setup mode: the markers shown, the aimed one lit
        static void ShowSeatMarks(bool on)
        {
            sSeatMarks.RemoveAll(m => m == null);
            int aimed = on ? AimedSeat() : -1;
            for (int i = 0; i < sSeatMarks.Count; i++)
            {
                var m = sSeatMarks[i];
                if (m.activeSelf != on) m.SetActive(on);
                if (!on) continue;
                var material = i == aimed ? sSeatLit : sSeatDim;
                foreach (var r in m.GetComponentsInChildren<Renderer>()) if (r.sharedMaterial != material) r.sharedMaterial = material;
            }
        }

        // How far a fitting is from the line you aim along (m); only those in front of you count (one behind you, near
        // the line's backward half, was taken instead of the one aimed at).
        static float AimOff(Ray ray, Vector3 point)
        {
            var to = point - ray.origin;
            if (Vector3.Dot(to, ray.direction) <= 0f) return float.MaxValue;
            return Vector3.Cross(ray.direction, to).magnitude;
        }

        // the seat (index in the file) the remove key would take now, or -1: the same test RemoveAimed makes
        static int AimedSeat()
        {
            var entry = Entry(false);
            var camera = Camera.main;
            if (entry == null || camera == null || !Ready) return -1;
            var ray = new Ray(camera.transform.position, camera.transform.forward);
            float best = 3f; int seat = -1;
            foreach (var p in entry.pdcs) best = Mathf.Min(best, AimOff(ray, ToWorld(p.position)));
            foreach (var r in entry.rcs) best = Mathf.Min(best, AimOff(ray, ToWorld(r.position)));
            for (int i = 0; i < entry.seats.Count; i++)
            {
                float d = AimOff(ray, ToWorld(entry.seats[i].position));
                if (d < best) { best = d; seat = i; }
            }
            foreach (var d in entry.drives) if (AimOff(ray, ToWorld(d.position)) < best) return -1;
            return seat;
        }

        static void RemoveAimed()
        {
            var entry = Entry(false);
            var camera = Camera.main;
            if (entry == null || camera == null || !Ready) return;
            var ray = new Ray(camera.transform.position, camera.transform.forward);
            float best = 3f; int bestRcs = -1, bestSeat = -1, bestDrive = -1, bestPdc = -1;
            for (int i = 0; i < entry.pdcs.Count; i++)
            {
                float d = AimOff(ray, ToWorld(entry.pdcs[i].position));
                if (d < best) { best = d; bestPdc = i; }
            }
            for (int i = 0; i < entry.rcs.Count; i++)
            {
                float d = AimOff(ray, ToWorld(entry.rcs[i].position));
                if (d < best) { best = d; bestRcs = i; bestSeat = -1; bestPdc = -1; }
            }
            for (int i = 0; i < entry.seats.Count; i++)
            {
                float d = AimOff(ray, ToWorld(entry.seats[i].position));
                if (d < best) { best = d; bestSeat = i; bestRcs = -1; bestPdc = -1; }
            }
            for (int i = 0; i < entry.drives.Count; i++)
            {
                float d = AimOff(ray, ToWorld(entry.drives[i].position));
                if (d < best) { best = d; bestDrive = i; bestSeat = -1; bestRcs = -1; bestPdc = -1; }
            }
            if (bestPdc >= 0) { entry.pdcs.RemoveAt(bestPdc); Plugin.Log.LogInfo("[Setup] PDC turret removed."); }
            else if (bestRcs >= 0) { entry.rcs.RemoveAt(bestRcs); Plugin.Log.LogInfo("[Setup] RCS block removed."); }
            else if (bestSeat >= 0) { entry.seats.RemoveAt(bestSeat); Plugin.Log.LogInfo("[Setup] seat removed."); }
            else if (bestDrive >= 0) { entry.drives.RemoveAt(bestDrive); DrivePlume.Reset(); Plugin.Log.LogInfo("[Setup] drive removed."); }
            else { Plugin.Log.LogInfo("[Setup] nothing to remove where you aim (within 3 m of the line)."); return; }
            Save();
            Apply();
        }

        // In setup mode a charge goes anywhere on the ship: on parts the game keeps charges off (thruster nozzles and the
        // like: the spot "blocked" by overlapping parts, a collider with no part of its own, or a layer the charge's aim
        // skips), since the charges are only markers here.
        [HarmonyPatch(typeof(DemoChargePreview), "SetState")]
        static class NeverBlockedInSetup
        {
            static void Prefix(ref DemoChargePreviewState newState)
            {
                if (sInSetup && newState == DemoChargePreviewState.InRangeBlocked) newState = DemoChargePreviewState.InRangeUnblocked;
            }
        }

        [HarmonyPatch(typeof(DemoChargeController), nameof(DemoChargeController.TryGetNewTarget))]
        static class AnyPartInSetup
        {
            static void Postfix(ref bool __result, ref StructurePart target, ref RaycastHit hitInfo)
            {
                if (!sInSetup || __result) return;
                var camera = Camera.main;
                if (camera == null) return;
                if (!Physics.Raycast(camera.transform.position, camera.transform.forward, out var hit, 30f, ~0, QueryTriggerInteraction.Ignore)) return;
                var part = hit.collider != null ? hit.collider.GetComponentInParent<StructurePart>() : null;
                if (part == null) return;
                target = part;
                hitInfo = hit;
                __result = true;
            }
        }

        // No detonation in setup mode: the charges are markers.
        [HarmonyPatch(typeof(DemoChargeController), "UpdateDetonationState")]
        static class NoDetonationInSetup
        {
            static bool Prefix() => !sInSetup;
        }

        // The settings file reloaded (by hand edits): read ships.json again too.
        internal static void Reload()
        {
            sFile = null;
            Match();
            Apply();
        }
    }
}
