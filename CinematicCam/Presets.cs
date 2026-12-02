using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CinematicCam
{
    // The trailer's shot list, set up for you. Type a shot number on the keyboard and press Enter (or Back + LB for
    // the next shot): the shot type, its slot (= the shot number), its length, slow motion and the zoom are set, and
    // the camera jumps to the shot's first planned position. Nudge it if you like and press A: that keeps it as a
    // keyframe and jumps to the next planned position, until the shot is ready (Y plays it, hold Y arms it).
    //
    // Positions are planned around the ship ("the target"): what the camera is aimed at when you type the number (any
    // moving part: the ship's parts within 100 m of it), otherwise the ship in the bay. Sizes are in ship lengths
    // (L), so they fit any ship. Directions are the bay's: +Z points out of the bay mouth, toward space; the ship is
    // assumed to lie along the bay. Shots of something only you can aim at (the reactor core, a turret, a station)
    // start from where the camera is now and say what to aim at.
    internal static class Presets
    {
        // where a planned position is, around the target
        struct Guide
        {
            internal Vector3 At;        // in ship lengths from the target's center (+X right, +Y up, +Z out of the bay)
            internal Vector3 Look;      // the point looked at, in ship lengths from the center
            internal float Fov;
            internal bool Here;         // stay where the camera is (aim at what the note says)
            internal bool World;        // At / Look are world positions in meters
        }

        sealed class Shot
        {
            internal int Number;
            internal string Title = "";
            internal Director.ShotType Type;
            internal float Seconds = 12f;
            internal bool Slow;
            internal string Note = "";
            internal Guide[] Guides = new Guide[0];
        }

        static Guide G(float x, float y, float z, float fov, float lx = 0f, float ly = 0f, float lz = 0f) =>
            new Guide { At = new Vector3(x, y, z), Look = new Vector3(lx, ly, lz), Fov = fov };
        static Guide Here(float fov) => new Guide { Here = true, Fov = fov };
        static Guide W(Vector3 at, Vector3 look, float fov) => new Guide { World = true, At = at, Look = look, Fov = fov };

        // 'Off' shots (7, 13, 20) are filmed with the game's own view and have no entry.
        static readonly Shot[] All =
        {
            new Shot { Number = 1, Title = "Wide reveal", Type = Director.ShotType.Path, Seconds = 15, Note = "far out, then near the bay mouth",
                       Guides = new[] { W(new Vector3(-37.4f, 530f, 778.3f), new Vector3(-20f, 0f, 0f), 30f), W(new Vector3(-4.4f, 36.8f, 195.9f), new Vector3(-5f, 0f, 0f), 60f) } },
            new Shot { Number = 2, Title = "Hull close-up, lights flicker", Type = Director.ShotType.Tripod, Note = "Y when the camera is on a lit hull section",
                       Guides = new[] { G(0.35f, 0.1f, 0.45f, 40f, 0.1f, 0f, 0.3f) } },
            new Shot { Number = 3, Title = "Corridor dolly", Type = Director.ShotType.Path, Seconds = 10, Note = "stand in the corridor first; A at each step",
                       Guides = new[] { Here(60f), Here(60f), Here(60f) } },
            new Shot { Number = 4, Title = "Reactor core orbit", Type = Director.ShotType.Orbit, Note = "aim at the core, then Y",
                       Guides = new[] { Here(55f) } },
            new Shot { Number = 5, Title = "Handle flashback", Type = Director.ShotType.Tripod, Slow = true, Note = "aim at the handle's console, then Y",
                       Guides = new[] { Here(50f) } },
            new Shot { Number = 6, Title = "Core escalates, donut flare", Type = Director.ShotType.Tripod, Slow = true, Note = "wide on the chamber, aim at the core, then Y",
                       Guides = new[] { Here(70f) } },
            new Shot { Number = 8, Title = "Drive plume lights", Type = Director.ShotType.Chase, Note = "beside the engine bell; Y, then throttle up",
                       Guides = new[] { G(0.3f, 0.05f, -0.6f, 35f, 0f, 0f, -0.5f) } },
            new Shot { Number = 9, Title = "Leaving the bay past the Hab", Type = Director.ShotType.Tripod, Note = "Y, then fly out",
                       Guides = new[] { W(new Vector3(-6f, 30f, 112f), new Vector3(-5f, 0f, 0f), 50f) } },
            new Shot { Number = 10, Title = "Close flyby", Type = Director.ShotType.Tripod, Note = "just off the flight line; Y, then fly past",
                       Guides = new[] { G(0.3f, 0.1f, 2.5f, 35f) } },
            new Shot { Number = 11, Title = "Circling the ship under way", Type = Director.ShotType.Orbit, Note = "Y, then burn straight",
                       Guides = new[] { G(0f, 0.4f, 1.5f, 50f) } },
            new Shot { Number = 12, Title = "Flip and burn", Type = Director.ShotType.Chase, Note = "off the beam; Y, then flip and burn",
                       Guides = new[] { G(1.2f, 0.3f, 0f, 55f) } },
            new Shot { Number = 14, Title = "PDC turret swings", Type = Director.ShotType.Chase, Note = "on the hull beside a dorsal turret, aim along it, then Y",
                       Guides = new[] { G(0.05f, 0.25f, 0.1f, 45f, 0f, 0.2f, 0.6f) } },
            new Shot { Number = 15, Title = "Tracers over the shoulder", Type = Director.ShotType.Tripod, Note = "aim past the ship at the stations, then Y",
                       Guides = new[] { G(0.15f, 0.35f, -0.9f, 40f, 0f, 0f, 3f) } },
            new Shot { Number = 16, Title = "Torpedo leaves the tube", Type = Director.ShotType.Chase, Slow = true, Note = "by a tube door, then Y",
                       Guides = new[] { G(0.35f, 0f, 0.2f, 40f, 0f, 0f, 0.3f) } },
            new Shot { Number = 17, Title = "Torpedo hits a station", Type = Director.ShotType.Tripod, Note = "side-on to the station, aim at it, then Y",
                       Guides = new[] { Here(20f) } },
            new Shot { Number = 18, Title = "Rail gun fires", Type = Director.ShotType.Chase, Slow = true, Note = "ahead of and beside the muzzle; Y, then fire",
                       Guides = new[] { G(0.2f, 0.1f, 0.7f, 45f, 0f, 0f, 2f) } },
            new Shot { Number = 19, Title = "Polaris turrets", Type = Director.ShotType.Orbit, Note = "aim at the Polaris, then Y",
                       Guides = new[] { Here(50f) } },
            new Shot { Number = 21, Title = "Beulah hauls a piece", Type = Director.ShotType.Chase, Note = "aim at the truck first; Y, then tow",
                       Guides = new[] { G(0f, 0.6f, -1.6f, 55f) } },
            new Shot { Number = 22, Title = "Final pull-back", Type = Director.ShotType.Path, Seconds = 15, Note = "both ships parked side by side",
                       Guides = new[] { G(0.3f, 0.2f, 0.8f, 50f), G(0.5f, 0.6f, 2.5f, 40f), G(1f, 2f, 8f, 30f) } },
        };

        static Shot? sActive;
        static int sNext;                   // the next guide to jump to after A
        static Vector3 sCenter;
        static float sLength = 50f;
        internal static string Typed = "";

        internal static bool Active => sActive != null;
        internal static bool Pending => sActive != null && sNext < sActive.Guides.Length;
        internal static string Status => sActive == null ? "" :
            $"SHOT {sActive.Number}: {sActive.Title} ({sActive.Type}{(sActive.Type == Director.ShotType.Path ? $", {sActive.Guides.Length} keys, {sActive.Seconds:0} s" : "")})  ·  " +
            (sNext < sActive.Guides.Length ? $"A keeps position {sNext + 1}/{sActive.Guides.Length}" : "ready: Y plays, hold Y arms") +
            $"  ·  {sActive.Note}";

        // Keyboard: digits, Enter applies, Backspace / Escape clears. Free camera only.
        internal static bool KeyboardSaid;
        internal static void Keyboard()
        {
            if (!KeyboardSaid) { KeyboardSaid = true; Plugin.Log.LogInfo("[Director] keyboard shot entry is listening (type a number, then Enter)."); }
            if ((Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) && Typed.Length == 0) Plugin.Log.LogInfo("[Director] Enter pressed with no shot number typed.");
            for (int d = 0; d <= 9; d++)
                if (Input.GetKeyDown(KeyCode.Alpha0 + d) || Input.GetKeyDown(KeyCode.Keypad0 + d))
                    if (Typed.Length < 2) { Typed += d.ToString(); Plugin.Log.LogInfo($"[Director] typed {d}: shot {Typed}_"); }
            if (Input.GetKeyDown(KeyCode.Backspace) || Input.GetKeyDown(KeyCode.Delete)) Typed = "";
            if ((Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) && Typed.Length > 0)
            {
                Plugin.Log.LogInfo($"[Director] Enter: calling shot {Typed} ({(int.TryParse(Typed, out int m) && Script.Has(m) ? "in the trailer script" : "a preset")}).");
                if (int.TryParse(Typed, out int n)) { if (Script.Has(n)) Script.Apply(n); else Apply(n); }
                Typed = "";
            }
        }

        // Back + LB: the next shot in the list.
        // (the script's shots and the presets together, in number order)
        internal static int LastCalled;
        internal static void Next()
        {
            var numbers = All.Select(s => s.Number).Concat(Script.Numbers).Distinct().OrderBy(n => n).ToList();
            int n = numbers.FirstOrDefault(x => x > LastCalled);
            if (n == 0) n = numbers[0];
            if (Script.Has(n)) Script.Apply(n); else Apply(n);
        }

        internal static void Apply(int number)
        {
            var shot = All.FirstOrDefault(s => s.Number == number);
            if (shot == null) { Director.Say($"shot {number}: not one CinematicCam sets up (7, 13 and 20 are the game's own view)."); return; }
            FindTarget();
            Script.Clear();
            LastCalled = number;
            sActive = shot;
            sNext = 0;
            Director.SetType(shot.Type);
            Slots.Use(shot.Number);
            if (shot.Type == Director.ShotType.Path)
            {
                if (Slots.Keys.Count > 0) Slots.Backup();
                Slots.ClearQuiet();
            }
            Slots.SetSeconds(shot.Seconds);
            if (Look.SlowMotion != shot.Slow) Look.ToggleSlowMotion();
            Jump();
            Director.Say($"shot {shot.Number}: {shot.Title}. {shot.Note}. Target {sLength:0} m across at {sCenter}.");
        }

        // A pressed in the free camera with a shot set up: keep this position, go to the next.
        internal static void Accept()
        {
            if (sActive == null) return;
            if (sActive.Type == Director.ShotType.Path) Slots.Add(new Key(Director.Position, Director.Rotation, Director.Fov));
            sNext++;
            if (sNext < sActive.Guides.Length) Jump();
            else Director.Say(sActive.Type == Director.ShotType.Path ? $"shot {sActive.Number} ready: Y plays it, hold Y arms it." :
                                                                        $"shot {sActive.Number} ready: Y starts it, hold Y arms it.");
        }

        internal static void Clear() { sActive = null; }

        static void Jump()
        {
            var g = sActive!.Guides[sNext];
            if (g.Here) { Director.SetPose(Director.Position, Director.Rotation, g.Fov); return; }
            Vector3 at, look;
            if (g.World) { at = g.At; look = g.Look; }
            else { at = sCenter + g.At * sLength; look = sCenter + g.Look * sLength; }
            var dir = look - at;
            var rot = dir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(dir, Vector3.up) : Director.Rotation;
            Director.SetPose(at, rot, g.Fov);
        }

        // ---- the target --------------------------------------------------------------------------------------------

        // The moving parts (rigidbodies) around what the camera is aimed at, or else the ship in the bay: their middle
        // and size, from the 10th to 90th percentile of their positions (so a stray piece doesn't stretch it).
        static void FindTarget()
        {
            var bodies = Object.FindObjectsOfType<Rigidbody>().Where(b => b != null && Usable(b.transform)).ToList();
            Vector3? around = null;
            if (Physics.Raycast(Director.Position, Director.Rotation * Vector3.forward, out var hit, 5000f, ~0, QueryTriggerInteraction.Ignore) &&
                hit.rigidbody != null && Usable(hit.rigidbody.transform))
                around = hit.point;
            var bay = new Vector3(-6f, 0f, 0f);
            var pick = bodies.Where(b => Vector3.Distance(b.position, around ?? bay) < (around.HasValue ? 100f : 250f)).Select(b => b.position).ToList();
            if (pick.Count < 3)
            {
                sCenter = around ?? bay;
                sLength = 60f;
                Plugin.Log.LogInfo($"[Director] presets: no ship found {(around.HasValue ? "around what the camera is aimed at" : "in the bay")}; planning around {sCenter}, 60 m.");
                return;
            }
            float P(IEnumerable<float> v, float q) { var s = v.OrderBy(x => x).ToList(); return s[Mathf.Clamp(Mathf.RoundToInt(q * (s.Count - 1)), 0, s.Count - 1)]; }
            var lo = new Vector3(P(pick.Select(p => p.x), 0.1f), P(pick.Select(p => p.y), 0.1f), P(pick.Select(p => p.z), 0.1f));
            var hi = new Vector3(P(pick.Select(p => p.x), 0.9f), P(pick.Select(p => p.y), 0.9f), P(pick.Select(p => p.z), 0.9f));
            sCenter = (lo + hi) * 0.5f;
            var size = (hi - lo) * 1.25f;
            sLength = Mathf.Max(Mathf.Max(size.x, size.y, size.z), 10f);
            Plugin.Log.LogInfo($"[Director] presets: target from {pick.Count} part(s) {(around.HasValue ? "around what the camera is aimed at" : "in the bay")}: " +
                               $"center {sCenter}, size {size} -> {sLength:0} m.");
        }

        static bool Usable(Transform t)
        {
            var root = t; while (root.parent != null) root = root.parent;
            return root.name != "Player" && !root.name.StartsWith("PRF_MasterJack") && !root.name.StartsWith("GameCameras");
        }
    }
}
