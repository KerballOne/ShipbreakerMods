using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace CinematicCam
{
    // Nine path slots, each a list of keyframes and a length in seconds, saved as text beside the DLL
    // (Shots\slot1.txt ...) whenever they change, so a shot can be replayed in a later session.
    // Keyframes are in world space: the bay does not move, so a path set up around it plays the same every time.
    internal static class Slots
    {
        internal const int Count = 30;      // one per shot in the trailer's shot list (Presets), and spares
        internal static int Current { get; private set; } = 1;
        internal static readonly List<Key> Keys = new List<Key>();
        internal static float Seconds { get; private set; } = 12f;

        static string Folder => Path.Combine(Path.GetDirectoryName(Plugin.Instance.Info.Location)!, "Shots");
        static string FileFor(int slot) => Path.Combine(Folder, $"slot{slot}.txt");
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // A shot preset's own slot.
        internal static void Use(int slot)
        {
            Current = Mathf.Clamp(slot, 1, Count);
            Load();
        }

        // Before a preset starts its slot over: the old keyframes go to slotN.bak.txt.
        internal static void Backup()
        {
            try
            {
                if (File.Exists(FileFor(Current))) File.Copy(FileFor(Current), Path.Combine(Folder, $"slot{Current}.bak.txt"), true);
                Plugin.Log.LogInfo($"[Director] slot {Current}'s {Keys.Count} keyframe(s) kept in slot{Current}.bak.txt.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Director] could not back up slot {Current}: {e.Message}"); }
        }

        internal static void ClearQuiet()
        {
            Keys.Clear();
            Save();
        }

        internal static void Select(int step)
        {
            Current = (Current - 1 + step + Count) % Count + 1;
            Load();
            Director.Say($"slot {Current}: {Keys.Count} keyframes, {Seconds:0} s.");
        }

        internal static void Add(Key key)
        {
            Keys.Add(key);
            Save();
            Director.Say($"keyframe {Keys.Count} added to slot {Current}.");
        }

        internal static void RemoveLast()
        {
            if (Keys.Count == 0) { Director.Say($"slot {Current} has no keyframes."); return; }
            Keys.RemoveAt(Keys.Count - 1);
            Save();
            Director.Say($"last keyframe removed, slot {Current} has {Keys.Count}.");
        }

        internal static void Clear()
        {
            Keys.Clear();
            Save();
            Director.Say($"slot {Current} cleared.");
        }

        internal static void SetSeconds(float s)
        {
            Seconds = Mathf.Clamp(s, 1f, 600f);
            Save();
            Director.Say($"slot {Current} path length {Seconds:0} s.");
        }

        internal static void Load()
        {
            Keys.Clear();
            Seconds = Plugin.PathSeconds.Value;
            var file = FileFor(Current);
            if (!File.Exists(file)) return;
            try
            {
                foreach (var raw in File.ReadAllLines(file))
                {
                    var p = raw.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length == 2 && p[0] == "seconds") Seconds = F(p[1]);
                    else if (p.Length == 9 && p[0] == "key")
                        Keys.Add(new Key(new Vector3(F(p[1]), F(p[2]), F(p[3])),
                                         new Quaternion(F(p[4]), F(p[5]), F(p[6]), F(p[7])).normalized, F(p[8])));
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Director] could not read {file}: {e.Message}"); }
        }

        static float F(string s) => float.Parse(s, Inv);

        static void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                var lines = new List<string> { "# CinematicCam path: seconds, then key px py pz qx qy qz qw fov", $"seconds {Seconds.ToString("0.###", Inv)}" };
                foreach (var k in Keys)
                    lines.Add(string.Format(Inv, "key {0:R} {1:R} {2:R} {3:R} {4:R} {5:R} {6:R} {7:R}",
                        k.Position.x, k.Position.y, k.Position.z, k.Rotation.x, k.Rotation.y, k.Rotation.z, k.Rotation.w, k.Fov));
                File.WriteAllLines(FileFor(Current), lines);
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Director] could not save slot {Current}: {e.Message}"); }
        }
    }
}
