using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace CinematicCam
{
    // The shot script (Shotsshots.txt, or the file named in [Shots] ScriptFile): shots written out exactly, called by number
    // (keyboard number + Enter, or Back + LB for the next). Read again every time the director camera turns on, so a
    // changed script needs no restart.
    //
    //   shot 10 | Close flyby
    //   type tripod                  path | orbit | chase | tripod | rig (a move written as curves: follow, around,
    //                                height, distance, aim, fov, roll, momentum; see Rig.cs)
    //   frame ship                   world: meters in the world; ship: meters from the ship's center along its own
    //                                axes; stern: the same axes, from the ship's stern (the drive bell) instead
    //                                axes (x right, y up, z toward the nose), found when the shot is called
    //   seconds 6                    a path's length
    //   slow on                      slow motion for the shot
    //   cue Fly past within 20 m     what to do in the game, shown in the overlay
    //   target ship                  tracking shots follow the ship (not what the camera's center line hits)
    //   drift 0.5 0 0                a tripod's own slow slide, m/s in the frame's axes (default: a slide scaled to the distance)
    //   zoom follow                  a tripod zooms in as its target gets farther, keeping its size on screen
    //   camup nose                   the camera's up is the ship's nose (inside: level to the decks, which stand under thrust)
    //   hide cards                   the village's flat background pictures are not drawn during the shot (Cards.cs)
    //   aimorbit 220 | 12 | -45 60 | 6 | 45                  around the point the pilot aimed the torpedo at (AimOrbit.cs)
    //   pickup TheExpanse_Torpedo | 3 2 -10 | 12 | 2 | 60    goes with an object that appears during the shot (Pickup.cs)
    //   target part                  tracking shots follow the 'frame part' part
    //   frame part PRF_x | PRF_ythe ship's axes, from the part with that name (e.g. the reactor core) instead of its center
    //   turn off                     a chase rides alongside without turning with the ship (aimed at it; a flip reads)
    //   crane 2                      with turn off: the camera climbs this many degrees a second around the ship (- sinks)
    //   momentum 0.35                with turn off: the camera keeps its speed when the ship brakes or burns, running on
    //                                past it, then springs back (the number: how stiffly, 1/s; lag = acceleration / it²)
    //   render 4                     render slow for this shot: 4 = quarter speed (speed the take up 400%), 2 = half, 1 = off
    //   arm auto                     armed as soon as it is called (call it from the pilot's seat: F11, number, Enter)
    //   arm hit                      the same, but it rolls when an enemy round lands on your ship (TheExpanse), not when it moves
    //   scan 0 structure | 5 object  the scanner's mode at these seconds into the shot (turn the scanner on first: D-pad up)
    //   pivot 0 0 -65                the point a tracking shot circles or follows, in the frame (default: the ship's center)
    //   orbitaxis nose               an orbit circles the ship's long axis (rolling with it), not world up
    //   orbitspeed 12                an orbit's degrees per second (default: OrbitSpeed in the config)
    //   key 30 5 120 | 0 0 0 | 35    camera position | point looked at | field of view   (one per keyframe; tracking
    //                                shots use the first as their start)
    //
    // Calling a shot sets its type, slot (the shot number), length and slow motion, writes a path's keyframes into its
    // slot (the old ones kept in slotN.bak.txt) and puts the camera at the first key. Y rolls it, hold Y arms it.
    internal static class Script
    {
        sealed class Shot
        {
            internal int Number;
            internal string Title = "", Cue = "";
            internal Director.ShotType Type = Director.ShotType.Path;
            internal bool Ship, Slow, TargetShip;
            internal bool FromStern;      // frame stern: the ship's axes, from its stern (the drive bell) instead of its center
            internal string? Model;       // frame model: the ship builder's own coordinates (fitted from the anchors), its up the camera's
            internal bool CamUpNose;      // camup nose: the camera's up is the ship's nose (inside, under thrust, that is the decks' up)
            internal string? Part;        // frame part <name>: the ship's axes, from that part of the ship (found by name) instead of its center
            internal readonly List<(string name, Vector3 at)> Anchors = new List<(string, Vector3)>();   // anchor <prop name> | x y z (builder coordinates)
            internal Vector3? Drift;
            internal bool ZoomFollow;
            internal bool NoTurn;         // turn off: a chase follows the ship's position, not its turning
            internal float? Crane, Momentum;
            internal readonly List<(string word, string rest)> RigLines = new List<(string, string)>();   // type rig: its curves
            internal bool HideCards;      // hide cards: the village's flat pictures not drawn during the shot (Cards.cs)
            internal float[]? AimOrbit;   // aimorbit: around the torpedo's aim point (AimOrbit.cs)
            internal string? Pickup;      // pickup: goes with an object that appears during the shot (Pickup.cs)
            internal Vector3 PickupOffset;
            internal float PickupAfter, PickupBlend, PickupFov;
            internal bool TargetPart;    // target part: tracking shots follow the 'frame part' part (e.g. the moving Polaris)
            internal readonly List<string> Problems =new List<string>();   // script lines that could not be read (warned when called)
            internal float Shake;
            internal float Render = 1f;
            internal bool AutoArm, ArmOnHit, OrbitNose;
            internal Vector3? Pivot;
            internal float? OrbitSpeed;
            internal readonly List<(float at, float fov, float over)> Snaps = new List<(float, float, float)>();
            internal readonly List<(float at, BBI.Unity.Game.ScanModeAsset.ScannerMode mode)> Scans = new List<(float, BBI.Unity.Game.ScanModeAsset.ScannerMode)>();
            internal float Seconds = 12f;
            internal readonly List<(Vector3 at, Vector3 look, float fov)> Keys = new List<(Vector3, Vector3, float)>();
        }

        static readonly List<Shot> sShots = new List<Shot>();
        static Shot? sActive;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // the script's name, in the Shots folder beside the DLL ([Shots] ScriptFile)
        internal static string FileName => Path.GetFileName(Plugin.ScriptFile.Value.Trim()) is { Length: > 0 } n ? n : "shots.txt";
        static string FilePath => Path.Combine(Path.GetDirectoryName(Plugin.Instance.Info.Location)!, "Shots", FileName);

        internal static bool Has(int n) => sShots.Any(s => s.Number == n);
        internal static bool Active => sActive != null;
        internal static string Title => sActive?.Title ?? "";
        internal static string Cue => sActive?.Cue ?? "";
        // for the list on screen, in number order
        internal static List<(int number, string title, string cue)> List => sShots.OrderBy(s => s.Number).Select(s => (s.Number, s.Title, s.Cue)).ToList();
        internal static IEnumerable<int> Numbers => sShots.Select(s => s.Number);
        internal static string Status => sActive == null ? "" :
            $"SCRIPT shot {sActive.Number}: {sActive.Title} ({sActive.Type}{(sActive.Type == Director.ShotType.Path ? $", {sActive.Keys.Count} keys, {sActive.Seconds:0} s" : "")}" +
            $"{(sActive.Slow ? ", slow" : "")})  ·  Y rolls, hold Y arms  ·  {sActive.Cue}";

        internal static void Clear() { sActive = null; Shots.ClearForced(); Handheld.ClearScript(); Scan.ClearScript(); Pickup.Clear(); AimOrbit.Clear(); Cards.SetScript(false); }

        // The ship's nose in its root's own axes, as last found.
        internal static Vector3 ShipNoseLocal => Survey.ShipRoot != null ? sNoseLocal : Vector3.forward;
        static Vector3 sNoseLocal = Vector3.forward;

        internal static void Load()
        {
            sShots.Clear();
            if (!File.Exists(FilePath)) { Plugin.Log.LogInfo($"[Director] no shot script ({FileName} in the Shots folder)."); return; }
            Shot? cur = null;
            int line = 0;
            foreach (var raw in File.ReadAllLines(FilePath))
            {
                line++;
                var t = raw.Trim();
                if (t.Length == 0 || t.StartsWith("#")) continue;
                int sp = t.IndexOf(' ');
                string word = (sp < 0 ? t : t.Substring(0, sp)).ToLowerInvariant(), rest = sp < 0 ? "" : t.Substring(sp + 1).Trim();
                try
                {
                    switch (word)
                    {
                        case "shot":
                            var parts = rest.Split(new[] { '|' }, 2);
                            cur = new Shot { Number = int.Parse(parts[0].Trim(), Inv), Title = parts.Length > 1 ? parts[1].Trim() : "" };
                            sShots.Add(cur);
                            break;
                        case "frame":
                            if (rest.StartsWith("model", StringComparison.OrdinalIgnoreCase)) { cur!.Ship = true; cur!.Model = rest.Substring(5).Trim(); break; }
                            if (rest.StartsWith("part", StringComparison.OrdinalIgnoreCase)) { cur!.Ship = true; cur!.Part = rest.Substring(4).Trim(); break; }
                            cur!.Ship = rest.Equals("ship", StringComparison.OrdinalIgnoreCase) || rest.Equals("stern", StringComparison.OrdinalIgnoreCase); cur!.FromStern = rest.Equals("stern", StringComparison.OrdinalIgnoreCase); break;
                        case "type": cur!.Type = (Director.ShotType)Enum.Parse(typeof(Director.ShotType), rest, true); break;
                        case "camup": cur!.CamUpNose = rest.Equals("nose", StringComparison.OrdinalIgnoreCase); break;
                        case "hide": cur!.HideCards = rest.Equals("cards", StringComparison.OrdinalIgnoreCase); break;
                        case "aimorbit":
                        {
                            var o = rest.Split(new[] { ' ', '\t', '|' }, StringSplitOptions.RemoveEmptyEntries).Select(x => float.Parse(x, Inv)).ToArray();
                            if (o.Length != 6) throw new FormatException("aimorbit is: distance | height | from to | speed | fov");
                            cur!.AimOrbit = o;
                            break;
                        }
                        case "pickup":
                        {
                            var p = rest.Split('|');
                            cur!.PickupOffset = V(p[1]); cur!.PickupAfter = float.Parse(p[2].Trim(), Inv);
                            cur!.PickupBlend = float.Parse(p[3].Trim(), Inv); cur!.PickupFov = float.Parse(p[4].Trim(), Inv);
                            cur!.Pickup = p[0].Trim();
                            break;
                        }
                        case "anchor":{ var a = rest.Split('|'); cur!.Anchors.Add((a[0].Trim(), V(a[1]))); break; }
                        case "seconds": cur!.Seconds = float.Parse(rest, Inv); break;
                        case "slow": cur!.Slow = rest.Equals("on", StringComparison.OrdinalIgnoreCase) || rest == "1" || rest.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                        case "cue": cur!.Cue = rest; break;
                        case "target": cur!.TargetShip = rest.Equals("ship", StringComparison.OrdinalIgnoreCase); cur!.TargetPart = rest.Equals("part", StringComparison.OrdinalIgnoreCase); break;
                        case "drift": cur!.Drift = V(rest); break;
                        case "zoom": cur!.ZoomFollow = rest.Equals("follow", StringComparison.OrdinalIgnoreCase); break;
                        case "turn": cur!.NoTurn = rest.Equals("off", StringComparison.OrdinalIgnoreCase); break;
                        case "crane": cur!.Crane = float.Parse(rest, Inv); break;
                        case "momentum": cur!.Momentum = float.Parse(rest, Inv); break;
                        case "shake": cur!.Shake = float.Parse(rest, Inv); break;
                        case "render": cur!.Render = Mathf.Clamp(float.Parse(rest, Inv), 1f, 16f); break;
                        case "arm": cur!.ArmOnHit = rest.Equals("hit", StringComparison.OrdinalIgnoreCase); cur!.AutoArm = cur!.ArmOnHit || rest.Equals("auto", StringComparison.OrdinalIgnoreCase); break;
                        case "scan": cur!.Scans.AddRange(Scan.Parse(rest)); break;
                        case "pivot": cur!.Pivot = V(rest); break;
                        case "orbitaxis": cur!.OrbitNose = rest.Equals("nose", StringComparison.OrdinalIgnoreCase); break;
                        case "orbitspeed": cur!.OrbitSpeed = float.Parse(rest, Inv); break;
                        case "snap": { var s = rest.Split(new[] { ' ', '	' }, StringSplitOptions.RemoveEmptyEntries); cur!.Snaps.Add((float.Parse(s[0], Inv), float.Parse(s[1], Inv), s.Length > 2 ? float.Parse(s[2], Inv) : 0.25f)); break; }
                        case "key":
                            var k = rest.Split('|');
                            cur!.Keys.Add((V(k[0]), V(k[1]), float.Parse(k[2].Trim(), Inv)));
                            break;
                        default:
                            if (Rig.IsRigWord(word)) { cur!.RigLines.Add((word, rest)); break; }
                            Plugin.Log.LogWarning($"[Director] {FileName} line {line}: '{word}' is not a script word."); cur?.Problems.Add($"line {line}: '{word}' is not a script word"); break;
                    }
                }
                catch (Exception e) { Plugin.Log.LogWarning($"[Director] {FileName} line {line} skipped: {e.Message}"); cur?.Problems.Add($"line {line} skipped: {e.Message}"); }
            }
            sShots.RemoveAll(s => s.Keys.Count == 0 && s.Type != Director.ShotType.FirstPerson && s.Type != Director.ShotType.Rig);   // (first-person and rig shots need no key)
            Plugin.Log.LogInfo($"[Director] shot script {FileName}: {sShots.Count} shot(s): {string.Join(", ", sShots.Select(s => s.Number))}.");
        }

        static Vector3 V(string s)
        {
            var p = s.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
            return new Vector3(float.Parse(p[0], Inv), float.Parse(p[1], Inv), float.Parse(p[2], Inv));
        }

        internal static void Apply(int number)
        {
            var shot = sShots.FirstOrDefault(s => s.Number == number);
            if (shot == null) return;
            Calls.Last = number;
            sActive = shot;

            // the ship's frame, if the shot uses it: around what the camera is aimed at, else the ship in the bay
            Vector3 origin = Vector3.zero, right = Vector3.right, up = Vector3.up, fwd = Vector3.forward;
            Transform? part = null;      // frame part: the part found
            if (shot.Type == Director.ShotType.Rig) { shot.Ship = true; shot.TargetShip = true; }   // a rig is always around the ship
            if (shot.Ship)
            {
                Vector3? around = null;
                if (Physics.Raycast(Director.Position, Director.Rotation * Vector3.forward, out var hit, 5000f, ~0, QueryTriggerInteraction.Ignore) && hit.rigidbody != null)
                    around = hit.point;
                if (!Survey.FindShip(around, out var how) && around.HasValue) Survey.FindShip(null, out how);
                if (!Survey.HaveShip) { Director.Warn($"script shot {number}: no ship found to place it around."); sActive = null; return; }
                origin = shot.FromStern ? Survey.ShipStern : Survey.ShipCenter; fwd = Survey.ShipForward; up = Survey.ShipUp; right = Vector3.Cross(up, fwd).normalized;
                Plugin.Log.LogInfo($"[Director] script shot {number} placed around the ship: {how}; center {Survey.ShipCenter}, nose {fwd}, {Survey.ShipLength:0} m.");
                // frame part <name>: from that part instead (the ship's axes kept), e.g. the reactor core
                if (!string.IsNullOrEmpty(shot.Part))
                {
                    // (names apart by '|': the first one found, as a part's name differs between ship variants)
                    var inShip = Survey.ShipRoot != null ? Survey.ShipRoot.GetComponentsInChildren<Transform>(true) : new Transform[0];
                    foreach (var name in shot.Part!.Split('|').Select(n => n.Trim()))
                    {
                        part = inShip.FirstOrDefault(t => t.name == name);
                        if (part == null) { var go = GameObject.Find(name); if (go != null) part = go.transform; }
                        if (part != null) break;
                    }
                    if (part == null) { Director.Warn($"script shot {number}: no part named '{shot.Part}' found."); sActive = null; return; }
                    origin = part.position;
                    var off = origin - Survey.ShipCenter;
                    Plugin.Log.LogInfo($"[Director] script shot {number}: frame part '{part.name}' at {origin}, " +
                                       $"{Vector3.Dot(off, right):0.0} right, {Vector3.Dot(off, up):0.0} up, {Vector3.Dot(off, fwd):0.0} toward the nose from the ship's center.");
                }
            }
            // frame model <name>: keys in that part's own coordinates (as the ship builder lists them), the camera's up
            // its up (inside the ship: toward the nose, the way the decks stand under thrust)
            // (the spawned ship is flattened, so the builder's frame is fitted from the script's anchor props: ModelFrame)
            ModelFrame.Fit? model = null;
            if (shot.Model != null && Survey.ShipRoot != null)
            {
                if (!ModelFrame.Solve(Survey.ShipRoot, shot.Anchors, out var fit, out var report))
                {
                    Plugin.Log.LogWarning($"[Director] script shot {number}: frame model: {report}.");
                    Director.Warn($"script shot {number}: can't find the ship builder's frame ({report}).");
                    sActive = null;
                    return;
                }
                model = fit;
                right = fit.R * Vector3.right; up = fit.R * Vector3.up; fwd = fit.R * Vector3.forward;
                Plugin.Log.LogInfo($"[Director] script shot {number}: frame model: {report}; its up {up} ({Vector3.Angle(up, Survey.ShipForward):0} deg from the nose), " +
                                   $"its origin at {fit.T}.");
                if (fit.Worst > 0.5f) Director.Warn($"script shot {number}: the ship builder's frame fits only to {fit.Worst:0.0} m (the log has the anchors).");
            }
            Vector3 W(Vector3 v) => model.HasValue ? ModelFrame.Apply(model.Value, v) : shot.Ship ? origin + right * v.x + up * v.y + fwd * v.z : v;

            var keys = shot.Keys.Select(k =>
            {
                var at = W(k.at); var look = W(k.look);
                var dir = look - at;
                var rot = dir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(dir, shot.CamUpNose ? fwd : up) : Quaternion.identity;
                return new Key(at, rot, k.fov);
            }).ToList();

            Director.SetType(shot.Type);
            Slots.Use(shot.Number);
            if (shot.Type == Director.ShotType.Path)
            {
                if (Slots.Keys.Count > 0) Slots.Backup();
                Slots.ClearQuiet();
                foreach (var k in keys) Slots.Keys.Add(k);
            }
            Slots.SetSeconds(shot.Seconds);        // also saves the slot
            if (Look.SlowMotion != shot.Slow) Look.ToggleSlowMotion();
            Look.SetRender(shot.Render);       // render slow at this shot's own speed (1 = off)
            if (keys.Count > 0) Director.SetPose(keys[0].Position, keys[0].Rotation, keys[0].Fov);

            // tracking target and drift for when Y starts it
            Shots.ClearForced();
            Shots.ForcedZoomFollow = shot.ZoomFollow;
            Shots.ForcedNoTurn = shot.NoTurn;
            Shots.ForcedCrane = shot.Crane;
            Shots.ForcedMomentum = shot.Momentum;
            Handheld.SetScript(shot.Shake, shot.Snaps);
            Scan.SetScript(shot.Scans);
            if (Survey.HaveShip && Survey.ShipRoot != null) sNoseLocal = Survey.ShipRoot.InverseTransformDirection(Survey.ShipForward);
            Cards.SetScript(shot.HideCards);
            if (shot.AimOrbit is float[] o) AimOrbit.SetScript(o[0], o[1], o[2], o[3], o[4], o[5]); else AimOrbit.Clear();
            if (shot.Pickup != null) Pickup.SetScript(shot.Pickup, shot.PickupOffset, shot.PickupAfter, shot.PickupBlend, shot.PickupFov); else Pickup.Clear();

            // line of sight: a tracking shot's start moved to the nearest clear spot if it is blocked; a path's
            // blocked keys reported (not moved: a path is drawn where it is written)
            // (the ship a 'target ship' shot follows is its target here already, so its own parts don't count as blocking)
            if (shot.TargetShip && !shot.Ship) Survey.FindShip(null, out _);
            var sightTarget = shot.TargetPart && part != null ? part : shot.TargetShip &&Survey.HaveShip && Survey.ShipRoot != null ? Survey.ShipRoot : Shots.ForcedTarget;
            if (shot.Type == Director.ShotType.Rig)
            {
                // the rig's move, read now, and the camera put where it starts
                string error = "";
                if (Survey.ShipRoot == null || !Rig.Setup(shot.RigLines, shot.Momentum, shot.CamUpNose, Survey.ShipRoot, Survey.ShipCenter, fwd, up, out error))
                {
                    var why = Survey.ShipRoot == null ? "no ship to rig the camera around" : error;
                    Plugin.Log.LogWarning($"[Director] script shot {number}: {why}.");
                    Director.Warn($"script shot {number}: {why}.");
                    sActive = null;
                    return;
                }
                Rig.Pose(0f, 0f, out var p0, out var r0, out var f0);
                Director.SetPose(p0, r0, f0);
                Plugin.Log.LogInfo($"[Director] script shot {number}: rig with {shot.RigLines.Count} line(s), {Rig.End:0.#} s move; starts at {p0}.");
            }
            else if (shot.Type == Director.ShotType.FirstPerson) { }   // your own view: nothing to check
            else if (shot.Type != Director.ShotType.Path)
            {
                // what it will track: the script's pivot, else the ship's center (ForcedPivot is only set further down,
                // so here it still holds the last shot's point, which once sent a check 2 km off toward the bay)
                var look = shot.Pivot.HasValue ? W(shot.Pivot.Value)
                         : shot.TargetShip && Survey.HaveShip ? Survey.ShipCenter
                         : W(shot.Keys[0].look);
                var clear = Sight.FindClear(keys[0].Position, look, sightTarget, out var note);
                if (clear.HasValue && clear.Value != keys[0].Position)
                {
                    var rot = Quaternion.LookRotation(look - clear.Value, up);
                    Director.SetPose(clear.Value, rot, keys[0].Fov);
                    Plugin.Log.LogInfo($"[Director] sight: script shot {number} start {note}.");
                    Director.Warn($"script shot {number}: start moved for a clear view ({note}).");
                }
                else if (!clear.HasValue) { Plugin.Log.LogWarning($"[Director] sight: script shot {number}: {note}."); Director.Warn($"script shot {number}: the view is blocked ({note})."); }
                else Plugin.Log.LogInfo($"[Director] sight: script shot {number} start has a clear view.");
            }
            else
            {
                int blocked = 0;
                for (int i = 0; i < keys.Count; i++)
                {
                    var look = W(shot.Keys[i].look);
                    bool inside = Sight.Inside(keys[i].Position, sightTarget, out var what);
                    bool clear = Sight.Clear(keys[i].Position, look, sightTarget, out var blocker, out var at);
                    if (inside || !clear)
                    {
                        blocked++;
                        Plugin.Log.LogWarning($"[Director] sight: script shot {number} key {i + 1} at {keys[i].Position}: " +
                                              (inside ? $"inside {what}" : $"view blocked by {blocker} {at:0} m out"));
                    }
                }
                Plugin.Log.LogInfo($"[Director] sight: script shot {number}: {keys.Count - blocked} of {keys.Count} keys have a clear view.");
            }
            if (shot.TargetShip)
            {
                if (!shot.Ship) Survey.FindShip(null, out _);
                if (Survey.HaveShip && Survey.ShipRoot != null)
                {
                    Shots.ForcedTarget = Survey.ShipRoot;
                    Shots.ForcedPivot = Survey.ShipCenter;
                }
                else Director.Warn($"script shot {number}: 'target ship' but no ship found; Y will track what the camera is aimed at.");
            }
            if (shot.TargetPart && part != null) { Shots.ForcedTarget = part; Shots.ForcedPivot = part.position; }
            // the point a tracking shot circles or follows (script pivot), its orbit axis and speed
            if (shot.Pivot.HasValue) Shots.ForcedPivot = W(shot.Pivot.Value);
            if (shot.OrbitNose) Shots.ForcedOrbitAxis = fwd;
            if (shot.OrbitSpeed.HasValue) Shots.ForcedOrbitSpeed = shot.OrbitSpeed.Value;
            if (shot.Drift.HasValue)
            {
                var d = shot.Drift.Value;
                Shots.ForcedDrift = shot.Ship ? right * d.x + up * d.y + fwd * d.z : d;
            }
            Director.Say($"script shot {shot.Number}: {shot.Title}. {shot.Cue}");
            if (shot.Problems.Count > 0) Director.Warn($"script shot {shot.Number}: " + string.Join("; ", shot.Problems) + " (" + FileName + ")");
            if (shot.AutoArm) Director.ArmNow(shot.ArmOnHit);      // arm auto: armed at once (rolls when the ship moves; arm hit: when it is hit)
        }
    }
}
