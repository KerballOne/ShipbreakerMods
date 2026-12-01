using System.Collections.Generic;
using System.IO;
using BepInEx;

namespace TheExpanse
{
    // The Career ships taken for towing (by their names), kept in BepInEx/config/TheExpanse.CareerTows.txt: a ship that
    // was taken with the job board's Towing checkbox spawned far out, so its truck must come back with it every shift it
    // is loaded from the save, whatever the checkbox says by then.
    internal static class CareerTows
    {
        static readonly string FilePath = Path.Combine(Paths.ConfigPath, "TheExpanse.CareerTows.txt");
        static HashSet<string>? sNames;

        static HashSet<string> Names
        {
            get
            {
                if (sNames != null) return sNames;
                sNames = new HashSet<string>();
                try
                {
                    if (File.Exists(FilePath))
                        foreach (var line in File.ReadAllLines(FilePath))
                            if (line.Trim().Length > 0) sNames.Add(line.Trim());
                }
                catch (System.Exception ex) { Plugin.Log.LogWarning("[Towing] could not read the Career towing ships: " + ex.Message); }
                return sNames;
            }
        }

        internal static bool Has(string name) => name.Length > 0 && Names.Contains(name);

        internal static void Add(string name)
        {
            if (name.Length == 0 || !Names.Add(name)) return;
            try
            {
                File.WriteAllLines(FilePath, Names);
                Plugin.Log.LogInfo($"[Towing] Career: '{name}' noted as a towing ship (its truck comes back with it every shift).");
            }
            catch (System.Exception ex) { Plugin.Log.LogWarning("[Towing] could not save the Career towing ships: " + ex.Message); }
        }
    }
}
