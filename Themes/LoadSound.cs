using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using BBI.Unity.Game;
using NAudio.Wave;
using UnityEngine;

namespace Themes
{
    // Replaces the sound the game plays when a shift starts loading with one of the user's own.
    //
    // That sound is a Wwise event on the game's sound-effects channel (not its music), posted through
    // AkSoundEngine.PostEvent like every game sound. The events named in [LoadSound] Events are kept from the sound engine
    // and a file from the Audio\Loading folder (one picked at random each time) is played in their place, through NAudio
    // like the shift music, at the game's Master x Sound Effects volume. It plays to its end and fades out when the shift
    // begins. With no file in the folder the game's own sound is left alone.
    internal static class LoadSound
    {
        static WaveOutEvent? sDevice;
        static Fader? sFader;
        static AudioFileReader? sFile;
        static bool sPatched, sPlaying;
        static readonly HashSet<uint> sIds = new HashSet<uint>();
        static string sIdsFrom = "\0";
        static readonly System.Random sRandom = new System.Random();

        static string Folder => Path.Combine(Path.GetDirectoryName(Plugin.Instance.Info.Location)!, Plugin.LoadSoundFolder.Value);

        internal static void Install()
        {
            if (sPatched) return;
            sPatched = true;
            try
            {
                var original = typeof(AkSoundEngine).GetMethod("PostEvent", new[] { typeof(uint), typeof(GameObject), typeof(uint), typeof(AkCallbackManager.EventCallback), typeof(object) });
                if (original == null) { Plugin.Log.LogWarning("[LoadSound] the sound engine's PostEvent was not found: the loading sound is left as it is."); return; }
                new HarmonyLib.Harmony(PluginInfo.PLUGIN_GUID + ".loadsound").Patch(original, prefix: new HarmonyLib.HarmonyMethod(typeof(LoadSound), nameof(PostEventPrefix)));
            }
            catch (Exception ex) { Plugin.Log.LogWarning("[LoadSound] could not hook the sound engine: the loading sound is left as it is (" + ex.Message + ")."); }
        }

        static bool PostEventPrefix(uint in_eventID, ref uint __result)
        {
            try
            {
                Watch(in_eventID);
                if (!Plugin.LoadSoundEnabled.Value) return true;
                if (Plugin.LoadSoundEvents.Value != sIdsFrom)
                {
                    sIdsFrom = Plugin.LoadSoundEvents.Value;
                    sIds.Clear();
                    foreach (var name in sIdsFrom.Split(','))
                        if (name.Trim().Length > 0) sIds.Add(AkSoundEngine.GetIDFromString(name.Trim()));
                }
                if (!sIds.Contains(in_eventID)) return true;
                if (!Play()) return true;       // no file of the user's: the game's own sound plays
                __result = 0;
                return false;
            }
            catch { return true; }
        }

        static bool Play()
        {
            var files = new List<string>();
            if (Directory.Exists(Folder))
                foreach (var f in Directory.GetFiles(Folder))
                {
                    var ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".mp3" || ext == ".wav") files.Add(f);
                }
            if (files.Count == 0) return false;
            files.Sort(StringComparer.OrdinalIgnoreCase);
            string file = files[sRandom.Next(files.Count)];
            try
            {
                Stop();
                sFile = new AudioFileReader(file);
                sFader = new Fader(sFile) { Gain = Volume(), Target = Volume() };
                sDevice = new WaveOutEvent { DesiredLatency = 150 };
                sDevice.Init(sFader, true);
                sDevice.Play();
                sPlaying = true;
                Plugin.Log.LogInfo($"[LoadSound] playing '{Path.GetFileName(file)}' ({sFile.TotalTime.TotalSeconds:0.0} s) in place of the game's loading sound.");
                return true;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[LoadSound] could not play '{Path.GetFileName(file)}': {ex.Message}");
                Stop();
                return false;
            }
        }

        static float Volume()
        {
            try { return Mathf.Clamp01(LynxAudioUserOptions.SFXVolume * LynxAudioUserOptions.MasterVolume * Plugin.LoadSoundVolume.Value); }
            catch { return Mathf.Clamp01(Plugin.LoadSoundVolume.Value); }
        }

        // Called every frame.
        internal static void Tick()
        {
            if (!sPlaying || sFader == null) return;
            bool shift = false;
            try { shift = GameSession.CurrentGameState == GameSession.GameState.Gameplay; } catch { }
            sFader.FadeSeconds = Mathf.Max(0.05f, Plugin.LoadSoundFadeSeconds.Value);
            sFader.Target = shift ? 0f : Volume();
            if (sFader.Ended || (shift && sFader.Silent)) Stop();
        }

        internal static void Stop()
        {
            sPlaying = false;
            try { sDevice?.Stop(); } catch { }
            try { sDevice?.Dispose(); } catch { }
            try { sFile?.Dispose(); } catch { }
            sDevice = null; sFile = null; sFader = null;
        }

        // ---- TEMPORARY: which events the game posts around the start of a load -------------------------------------
        // Kept until the loading sound is confirmed replaced in game. Every event posted in the few seconds before the
        // loading screen shows and for the first seconds it is up is logged once, by name.
        static readonly Queue<(float at, uint id)> sRecent = new Queue<(float, uint)>();
        static float sShownAt = -100f;
        static readonly HashSet<uint> sLogged = new HashSet<uint>();
        static Dictionary<uint, string>? sNames;
        const float Before = 8f, After = 6f;

        static void Watch(uint id)
        {
            float now = Time.unscaledTime;
            if (now - sShownAt < After) { Log(id, now - sShownAt); return; }
            sRecent.Enqueue((now, id));
            while (sRecent.Count > 0 && now - sRecent.Peek().at > Before) sRecent.Dequeue();
        }

        internal static void LoadingShown()
        {
            sShownAt = Time.unscaledTime;
            sLogged.Clear();
            Plugin.Log.LogInfo("[LoadSound] loading screen shown; game sound events around it follow.");
            foreach (var (at, id) in sRecent) Log(id, at - sShownAt);
            sRecent.Clear();
        }

        static void Log(uint id, float when)
        {
            if (!sLogged.Add(id)) return;
            if (sNames == null)
            {
                sNames = new Dictionary<uint, string>();
                try
                {
                    var xml = File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Audio", "GeneratedSoundBanks", "Windows", "SoundbanksInfo.xml"));
                    foreach (Match m in Regex.Matches(xml, "<Event Id=\"(\\d+)\" Name=\"([^\"]+)\""))
                        if (uint.TryParse(m.Groups[1].Value, out uint key)) sNames[key] = m.Groups[2].Value;
                }
                catch { }
            }
            Plugin.Log.LogInfo($"[LoadSound] {when:+0.00;-0.00} s from the loading screen: '{(sNames.TryGetValue(id, out var name) ? name : id.ToString())}'{(sIds.Contains(id) ? " (replaced)" : "")}.");
        }

        // The file's samples at a gain that moves toward Target over FadeSeconds; Ended once the file has run out.
        sealed class Fader : ISampleProvider
        {
            readonly ISampleProvider mSource;
            public WaveFormat WaveFormat => mSource.WaveFormat;
            public volatile float Target, FadeSeconds = 2f;
            public volatile float Gain;
            public volatile bool Ended;
            public bool Silent => Gain <= 0.0001f;

            public Fader(ISampleProvider source) { mSource = source; }

            public int Read(float[] buffer, int offset, int count)
            {
                int read = mSource.Read(buffer, offset, count);
                if (read == 0) { Ended = true; return 0; }
                int channels = WaveFormat.Channels;
                float step = 1f / Math.Max(1f, FadeSeconds * WaveFormat.SampleRate);
                float gain = Gain, target = Target;
                for (int i = 0; i < read; i += channels)
                {
                    if (gain < target) gain = Math.Min(target, gain + step);
                    else if (gain > target) gain = Math.Max(target, gain - step);
                    for (int c = 0; c < channels && i + c < read; c++) buffer[offset + i + c] *= gain;
                }
                Gain = gain;
                return read;
            }
        }
    }
}
