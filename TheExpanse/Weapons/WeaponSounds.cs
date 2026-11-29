using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace TheExpanse
{
    // What the weapons sound like, from the game's own recordings, chosen by ear in SoundGallery/gallery.html.
    //
    // A [Sounds] setting is a list of sounds, separated by commas, all played together. One sound is either
    //   name:number           one recording, by its sound object number in the game's sound banks (the name is only a
    //                         label for the reader); played through a Wwise dynamic sequence, since the game's events
    //                         pick their recordings at random;
    //   name:number:seconds   the same, cut off after that many seconds; in a setting that runs for as long as
    //                         something lasts (the burst, the motor, the charge), played again every that many seconds;
    //   name                  a whole game sound event, by name.
    // An empty setting is silence.
    //
    // All of it comes from a sound source at the ear, with the game's touch transfer on it: the pilot is strapped to the
    // ship, so the guns are heard through the hull, in vacuum too.
    //
    // This file reads what the weapons are doing (PdcFire, RailGun, Ammo) and is told of one thing (a torpedo leaving
    // its tube); the weapons know nothing of it.
    internal static class WeaponSounds
    {
        static ConfigEntry<bool>? sEnabled;
        static ConfigEntry<float>? sVolume;
        static ConfigEntry<string>? sPdcShot, sPdcBurst, sPdcMotor, sPdcEmpty, sTorpedoEject,
                                    sRailCharge, sRailFire, sRailReload, sRailLoad, sRailReady, sRailNoSlugs, sParameters;

        static void Bind()
        {
            if (sEnabled != null) return;
            var config = Plugin.Instance.Config;
            const string how = " A list of 'name:number' (one recording), 'name:number:seconds' or a game sound event name, separated by commas; empty = silent.";
            sEnabled = config.Bind("Sounds", "WeaponSounds", true, "Sounds for the weapons, from the game's own recordings.");
            sVolume = config.Bind("Sounds", "WeaponVolume", 1f, new ConfigDescription("How loud the weapon sounds are.", new AcceptableValueRange<float>(0f, 1f)));
            sPdcShot = config.Bind("Sounds", "PdcShot", "sfx_mech_tether_launch_01:546453060:0.6",
                "PDC: each round (at the cannons' rate of fire, however many cannons fire)." + how);
            sPdcBurst = config.Bind("Sounds", "PdcBurst", "sfx_mech_bonesaw_cut_mechanical_D100_start_01:896862990:0.8",
                "PDC: runs while rounds leave the cannons (the brrrt)." + how);
            sPdcMotor = config.Bind("Sounds", "PdcMotor", "sfx_env_hoist:442042297",
                "PDC: runs while the trigger is held (the cannons' motors)." + how);
            sPdcEmpty = config.Bind("Sounds", "PdcEmpty", "sfx_hud_grapple_unavailable:696992473:0.5",
                "PDC: the trigger pulled with no rounds left." + how);
            sTorpedoEject = config.Bind("Sounds", "TorpedoEject", "sfx_airlockDoor_Seq:9798045:3",
                "Torpedo: leaving its tube." + how);
            sRailCharge = config.Bind("Sounds", "RailGunCharge", "sfx_railgate_fire_warmup_10s_01:25896335",
                "Rail gun: runs while it charges and is held charged." + how);
            sRailFire = config.Bind("Sounds", "RailGunFire", "sfx_hazard_gen_explo_08:657129110:2.2, sfx_hazard_elec_arc_04:967825931:1.8",
                "Rail gun: the shot." + how);
            sRailReload = config.Bind("Sounds", "RailGunReload", "sfx_mech_scalpel_amb_stop:924863519:4.3",
                "Rail gun: half a second after the shot, as it reloads." + how);
            sRailLoad = config.Bind("Sounds", "RailGunLoad", "sfx_mech_grapple_push_mech_04:599207653:1.2, sfx_mech_grapple_push_mech_04:952392514:1.2",
                "Rail gun: the next slug going in, 0.9 s before it is reloaded." + how);
            sParameters = config.Bind("Sounds", "Parameters", "Touch_Transfer_Active_Grab=100, Touch_Transfer_Active_Prox=100, AirlockSoundsVolume=100",
                "Game sound parameters set on the weapons' sound source (name=value, separated by commas). Some recordings are " +
                "silent unless the game parameter that drives their volume is up: the airlock's follow AirlockSoundsVolume, and " +
                "sounds heard by touch in vacuum the Touch_Transfer ones.");
            sRailReady = config.Bind("Sounds", "RailGunReady", "sfx_hud_crushing_warning_alert:1040328242:0.5",
                "Rail gun: reloaded." + how);
            sRailNoSlugs = config.Bind("Sounds", "RailGunNoSlugs", "sfx_suit_beep_negative_06:340099344:0.9",
                "Rail gun: the trigger pulled with no slugs left." + how);
            BindQuiet(config);
        }

        // ---- quiet after a torpedo's blast ------------------------------------------------------------------------
        // The torpedo's warhead goes off as a real explosion of the game's, which brings the game's own sounds with it:
        // the blast, what it breaks, and whatever the game announces. Out there, in vacuum, none of it would be heard. So
        // for QuietSeconds after a detonation, every sound the game posts from within QuietRadius of the blast is
        // dropped, and so is every event named in TorpedoQuietEvents wherever it comes from (for the game's announcement,
        // which is not at the blast). Done at the one call all of the game's sounds go through to the sound engine
        // (AkSoundEngine.PostEvent, the overload its audio service uses); the mod's own sounds use other calls.
        // Each event met in that time is logged once, by number, with what was done with it.
        static ConfigEntry<bool>? sQuiet;
        static ConfigEntry<float>? sQuietSeconds, sQuietRadius;
        static ConfigEntry<string>? sQuietEvents;
        static readonly List<(Vector3 at, float until)> sBlasts = new List<(Vector3, float)>();
        static readonly HashSet<uint> sQuietIds = new HashSet<uint>();
        static readonly HashSet<uint> sSeenInQuiet = new HashSet<uint>();
        static string sQuietParsed = "\0";
        static bool sPatched;

        static void BindQuiet(ConfigFile config)
        {
            sQuiet = config.Bind("Sounds", "TorpedoQuiet", true,
                "No game sounds from a torpedo's blast (the explosion and what it breaks): it is far off, in vacuum.");
            sQuietSeconds = config.Bind("Sounds", "TorpedoQuietSeconds", 4f, "With TorpedoQuiet: for how long after the blast.");
            sQuietRadius = config.Bind("Sounds", "TorpedoQuietRadius", 150f, "With TorpedoQuiet: how far around the blast, in meters.");
            sQuietEvents = config.Bind("Sounds", "TorpedoQuietEvents",
                "sfx_player_suit_interference_reactorBoom, sfx_powerGenerator_breaker_beep_unsafe, sfx_powerGenerator_breaker_beep_safe, speFX_control_startTalking",
                "With TorpedoQuiet: game sound events dropped in that time wherever they come from (names, separated by commas), " +
                "for alerts the game plays at the ear.");
            if (sPatched) return;
            sPatched = true;
            try
            {
                var original = typeof(AkSoundEngine).GetMethod("PostEvent", new[] { typeof(uint), typeof(GameObject), typeof(uint), typeof(AkCallbackManager.EventCallback), typeof(object) });
                if (original == null) { Plugin.Log.LogWarning("[Sounds] the sound engine's PostEvent was not found: torpedo blasts are not quieted."); return; }
                new HarmonyLib.Harmony(PluginInfo.PLUGIN_GUID + ".sounds").Patch(original, prefix: new HarmonyLib.HarmonyMethod(typeof(WeaponSounds), nameof(QuietPrefix)));
            }
            catch (System.Exception ex) { Plugin.Log.LogWarning("[Sounds] could not hook the sound engine: torpedo blasts are not quieted (" + ex.Message + ")."); }
            // Control's "explosion detected" line and its text: the game's speech controller answers every explosion
            // effect's GenericExplosionEvent with it (LynxSpeechEventController.OnGenericExplosionEvent).
            try
            {
                var speech = HarmonyLib.AccessTools.Method(typeof(BBI.Unity.Game.LynxSpeechEventController), "OnGenericExplosionEvent");
                if (speech == null) { Plugin.Log.LogWarning("[Sounds] the speech controller's explosion handler was not found: Control still announces torpedo blasts."); return; }
                new HarmonyLib.Harmony(PluginInfo.PLUGIN_GUID + ".sounds").Patch(speech, prefix: new HarmonyLib.HarmonyMethod(typeof(WeaponSounds), nameof(SpeechPrefix)));
            }
            catch (System.Exception ex) { Plugin.Log.LogWarning("[Sounds] could not hook the speech controller: Control still announces torpedo blasts (" + ex.Message + ")."); }
        }

        static bool sSpeechLogged;

        // false = Control says nothing about this explosion: it is a torpedo's, a moment ago, near where it went off.
        static bool SpeechPrefix(BBI.Unity.Game.GenericExplosionEvent ev)
        {
            try
            {
                if (ev == null || sBlasts.Count == 0 || sQuiet == null || !sQuiet.Value) return true;
                float now = Time.unscaledTime;
                foreach (var blast in sBlasts)
                {
                    if (now >= blast.until || Vector3.Distance(ev.Position, blast.at) > sQuietRadius!.Value) continue;
                    if (!sSpeechLogged) { sSpeechLogged = true; Plugin.Log.LogInfo("[Sounds] Control's explosion announcement held back for a torpedo blast."); }
                    return false;
                }
            }
            catch { }
            return true;
        }

        // A torpedo went off there (from Torpedo).
        internal static void TorpedoBlast(Vector3 at)
        {
            Bind();
            if (!sQuiet!.Value) return;
            sBlasts.Add((at, Time.unscaledTime + Mathf.Max(0f, sQuietSeconds!.Value)));
        }

        static bool QuietPrefix(uint in_eventID, GameObject in_gameObjectID, ref uint __result)
        {
            if (sBlasts.Count == 0) return true;
            try
            {
                float now = Time.unscaledTime;
                for (int i = sBlasts.Count - 1; i >= 0; i--) if (now >= sBlasts[i].until) sBlasts.RemoveAt(i);
                if (sBlasts.Count == 0 || in_gameObjectID == sEmitter) return true;
                if (sQuietEvents!.Value != sQuietParsed)
                {
                    sQuietParsed = sQuietEvents.Value;
                    sQuietIds.Clear();
                    foreach (var name in sQuietParsed.Split(','))
                        if (name.Trim().Length > 0) sQuietIds.Add(AkSoundEngine.GetIDFromString(name.Trim()));
                }
                float nearest = float.MaxValue;
                if (in_gameObjectID != null)
                    foreach (var blast in sBlasts) nearest = Mathf.Min(nearest, Vector3.Distance(in_gameObjectID.transform.position, blast.at));
                bool drop = nearest <= sQuietRadius!.Value || sQuietIds.Contains(in_eventID);
                if (sSeenInQuiet.Add(in_eventID))
                    Plugin.Log.LogInfo($"[Sounds] after a torpedo blast: game sound event {in_eventID} from '{(in_gameObjectID != null ? in_gameObjectID.name : "-")}', " +
                                       $"{(nearest < float.MaxValue ? nearest.ToString("0") + " m from the blast" : "no place")}: {(drop ? "dropped" : "let through")}.");
                if (!drop) return true;
                __result = 0;
                return false;
            }
            catch { return true; }
        }

        // ---- one sound of a setting ----------------------------------------------------------------------------
        struct Sound { internal string Name; internal uint Node; internal float Seconds; }

        static readonly Dictionary<string, List<Sound>> sParsed = new Dictionary<string, List<Sound>>();

        static List<Sound> Parse(string? setting)
        {
            setting ??= "";
            if (sParsed.TryGetValue(setting, out var list)) return list;
            list = new List<Sound>();
            foreach (var piece in setting.Split(','))
            {
                var parts = piece.Trim().Split(':');
                if (parts[0].Trim().Length == 0) continue;
                var s = new Sound { Name = parts[0].Trim() };
                if (parts.Length > 1 && !uint.TryParse(parts[1].Trim(), out s.Node))
                    Plugin.Log.LogWarning($"[Sounds] '{piece.Trim()}': '{parts[1]}' is not a sound object number; played as the event '{s.Name}'.");
                if (parts.Length > 2) float.TryParse(parts[2].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out s.Seconds);
                list.Add(s);
            }
            sParsed[setting] = list;
            return list;
        }

        // ---- what is playing -----------------------------------------------------------------------------------
        sealed class Voice
        {
            internal uint Id;
            internal bool Sequence;         // a dynamic sequence (one recording), not an event
            internal float Until;           // Time.unscaledTime it is cut off; 0 = left alone
        }

        static readonly List<Voice> sVoices = new List<Voice>();
        static readonly HashSet<string> sLogged = new HashSet<string>();
        const float DefaultCut = 6f;        // a one-off recording with no length given is cut off after this (some loop)
        const float EventCut = 30f;         // and a one-off event after this

        static Voice? Start(Sound s, float cutAfter) => Start(sEmitter, s, cutAfter);

        static Voice? Start(GameObject? emitter, Sound s, float cutAfter)
        {
            if (emitter == null) return null;
            var v = new Voice { Until = cutAfter > 0f ? Time.unscaledTime + cutAfter : 0f };
            string result;
            try
            {
                if (s.Node != 0)
                {
                    v.Sequence = true;
                    v.Id = AkSoundEngine.DynamicSequenceOpen(emitter);
                    if (v.Id == 0) result = "the sound engine opened no sequence";
                    else
                    {
                        var playlist = AkSoundEngine.DynamicSequenceLockPlaylist(v.Id);
                        var queued = playlist != null ? playlist.Enqueue(s.Node) : AKRESULT.AK_Fail;
                        AkSoundEngine.DynamicSequenceUnlockPlaylist(v.Id);
                        var played = AkSoundEngine.DynamicSequencePlay(v.Id);
                        result = $"queued {queued}, play {played}";
                    }
                }
                else
                {
                    v.Id = AkSoundEngine.PostEvent(s.Name, emitter);
                    result = v.Id != 0 ? "event posted" : "the event did not play (unknown, or its sound bank is not loaded)";
                }
            }
            catch (System.Exception ex) { result = "failed: " + ex.Message; v.Id = 0; }
            if (sLogged.Add(s.Name + ":" + s.Node))
                Plugin.Log.LogInfo($"[Sounds] first '{s.Name}'{(s.Node != 0 ? $" (sound object {s.Node})" : " (event)")}: {result}.");
            if (v.Id == 0) return null;
            sVoices.Add(v);
            return v;
        }

        static void Stop(Voice v, int fadeMs)
        {
            if (v.Id == 0) return;
            try
            {
                if (v.Sequence) { AkSoundEngine.DynamicSequenceStop(v.Id, fadeMs); AkSoundEngine.DynamicSequenceClose(v.Id); }
                else AkSoundEngine.StopPlayingID(v.Id, fadeMs);
            }
            catch { }
            v.Id = 0;
        }

        // A setting played once.
        static void Play(ConfigEntry<string>? setting)
        {
            if (setting == null) return;
            foreach (var s in Parse(setting.Value)) Start(s, s.Seconds > 0f ? s.Seconds : (s.Node != 0 ? DefaultCut : EventCut));
        }

        // A list of sounds as in a [Sounds] setting, played once from another sound source (the reactor's). Their time
        // is kept here with the rest (CutOff runs every frame, flying or not).
        internal static void PlayOn(GameObject? emitter, string? list)
        {
            if (emitter == null) return;
            foreach (var s in Parse(list)) Start(emitter, s, s.Seconds > 0f ? s.Seconds : (s.Node != 0 ? DefaultCut : EventCut));
        }

        // Game sound parameters ("name=value, ...") set on a sound source; the names it took, for the log.
        internal static string SetParameters(GameObject emitter, string? list)
        {
            var set = new List<string>();
            foreach (var piece in (list ?? "").Split(','))
            {
                var pair = piece.Split('=');
                if (pair.Length != 2 || pair[0].Trim().Length == 0 ||
                    !float.TryParse(pair[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float value)) continue;
                AKRESULT result = AKRESULT.AK_Fail;
                try { result = AkSoundEngine.SetRTPCValue(pair[0].Trim(), value, emitter); } catch { }
                set.Add($"{pair[0].Trim()} = {value:0.##} ({result})");
            }
            return set.Count > 0 ? string.Join(", ", set) : "none";
        }

        // A setting that runs while something lasts.
        sealed class Running
        {
            readonly List<(Voice voice, Sound sound, float next)> mLive = new List<(Voice, Sound, float)>();
            bool mOn;

            internal void Set(bool on, ConfigEntry<string>? setting, int fadeMs)
            {
                float now = Time.unscaledTime;
                if (on && !mOn && setting != null)
                    foreach (var s in Parse(setting.Value))
                    {
                        var v = Start(s, 0f);
                        if (v != null) mLive.Add((v, s, s.Seconds > 0f ? now + s.Seconds : float.MaxValue));
                    }
                else if (on)
                    // a recording with a length: again, each time that long has passed (the last one's tail rings out)
                    for (int i = 0; i < mLive.Count; i++)
                    {
                        var (voice, sound, next) = mLive[i];
                        if (now < next) continue;
                        voice.Until = now + sound.Seconds + 0.5f;
                        var v = Start(sound, 0f);
                        if (v != null) mLive[i] = (v, sound, now + sound.Seconds);
                        else mLive[i] = (voice, sound, float.MaxValue);
                    }
                else if (mOn)
                {
                    foreach (var live in mLive) { Stop(live.voice, fadeMs); sVoices.Remove(live.voice); }
                    mLive.Clear();
                }
                mOn = on;
            }

            internal void Forget() { mLive.Clear(); mOn = false; }
        }

        static readonly Running sBurst = new Running(), sMotor = new Running(), sCharge = new Running();

        // ---- the sound source ------------------------------------------------------------------------------------
        static GameObject? sEmitter, sListener;
        static Transform? sEar;
        static float sNextListenerLook;
        static string sParametersSet = "\0";

        // The game's ear (as ReactorSound finds it): the audio service's listener object, and where it sits.
        static void FindListener()
        {
            if (Time.unscaledTime < sNextListenerLook) return;
            sNextListenerLook = Time.unscaledTime + 1f;
            try
            {
                var type = System.Type.GetType("Carbon.Audio.Unity.GlobalAudioListener, Carbon.Audio.Unity");
                if (type == null) return;
                var global = Object.FindObjectOfType(type) as Component;
                if (global == null) return;
                const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                var service = type.GetField("mAudioService", all)?.GetValue(global);
                var listener = service?.GetType().GetProperty("Listener", all)?.GetValue(service);
                var proxy = listener?.GetType().GetProperty("ProxyObject", all)?.GetValue(listener) as GameObject;
                if (proxy == null) return;
                sEar = global.transform;
                sListener = proxy;
            }
            catch (System.Exception ex)
            {
                sNextListenerLook = float.MaxValue;
                Plugin.Log.LogWarning("[Sounds] could not find the game's audio listener: " + ex.Message);
            }
        }

        static void PlaceEmitter()
        {
            if (sEmitter == null)
            {
                sEmitter = new GameObject("TheExpanse_WeaponSounds");
                try { AkSoundEngine.RegisterGameObj(sEmitter, "TheExpanse_WeaponSounds"); } catch { }
                sParametersSet = "\0";
            }
            if (sParameters!.Value != sParametersSet)
            {
                sParametersSet = sParameters.Value;
                var set = new List<string>();
                foreach (var piece in sParametersSet.Split(','))
                {
                    var pair = piece.Split('=');
                    if (pair.Length != 2 || pair[0].Trim().Length == 0 ||
                        !float.TryParse(pair[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float value)) continue;
                    AKRESULT result = AKRESULT.AK_Fail;
                    try { result = AkSoundEngine.SetRTPCValue(pair[0].Trim(), value, sEmitter); } catch { }
                    set.Add($"{pair[0].Trim()} = {value:0.##} ({result})");
                }
                Plugin.Log.LogInfo("[Sounds] game sound parameters on the weapons' sound source: " + (set.Count > 0 ? string.Join(", ", set) : "none") + ".");
            }
            if (sListener == null) FindListener();
            var at = sEar != null ? sEar.position : (Camera.main != null ? Camera.main.transform.position : FlightModel.ShipPosition);
            sEmitter.transform.position = at;
            try
            {
                AkSoundEngine.SetObjectPosition(sEmitter, at, Vector3.forward, Vector3.up);
                if (sListener != null) AkSoundEngine.SetGameObjectOutputBusVolume(sEmitter, sListener, Mathf.Clamp01(sVolume!.Value));
            }
            catch { }
        }

        // ---- every frame -----------------------------------------------------------------------------------------
        static int sLastShots;
        static float sLastShotAt = -10f, sShotDue, sLastFired = -10f, sReloadDue = -1f;
        static bool sWasPdcHeld, sWasRailHeld, sAwaitReady, sAwaitLoad, sWasEmpty;

        internal static void Reset()
        {
            foreach (var v in sVoices) Stop(v, 0);
            sVoices.Clear();
            sBurst.Forget(); sMotor.Forget(); sCharge.Forget();
            if (sEmitter != null)
            {
                try { AkSoundEngine.StopAll(sEmitter); AkSoundEngine.UnregisterGameObj(sEmitter); } catch { }
                Object.Destroy(sEmitter);
            }
            sEmitter = null; sListener = null; sEar = null; sNextListenerLook = 0f;
            sLastShots = 0; sLastShotAt = -10f; sShotDue = 0f; sLastFired = RailGun.FiredAt; sReloadDue = -1f;
            sWasPdcHeld = sWasRailHeld = sAwaitReady = sAwaitLoad = sWasEmpty = false;
            sBlasts.Clear();
        }

        // A torpedo starts out of its tube (from Torpedo).
        internal static void TorpedoEject()
        {
            Bind();
            if (sEnabled!.Value && sEmitter != null) Play(sTorpedoEject);
        }

        // After the weapons' own frame (from Weapons.ShipFrame).
        internal static void Frame()
        {
            Bind();
            bool on = sEnabled!.Value && Weapons.Allowed && Time.timeScale > 0f;
            if (!on)
            {
                if (sEmitter != null) { sBurst.Set(false, null, 100); sMotor.Set(false, null, 100); sCharge.Set(false, null, 100); }
                sWasPdcHeld = sWasRailHeld = false;
                sLastFired = RailGun.FiredAt;
                CutOff();
                return;
            }
            PlaceEmitter();
            float now = Time.time;

            // PDC: rounds leaving (PdcFire counts them), the trigger, the crates
            int shots = PdcFire.Shots;
            if (shots != sLastShots) { if (shots > sLastShots) sLastShotAt = now; sLastShots = shots; }
            bool held = PdcFire.Firing;
            bool shooting = held && now - sLastShotAt < 0.15f;
            sBurst.Set(shooting, sPdcBurst, 120);
            sMotor.Set(held, sPdcMotor, 250);
            if (shooting)
            {
                float interval = 1f / Mathf.Clamp(Plugin.WeaponsPdcRate.Value, 1f, 20f);
                sShotDue += Time.deltaTime;
                int n = 0;
                while (sShotDue >= interval) { sShotDue -= interval; if (n++ < 2) Play(sPdcShot); }
            }
            else sShotDue = 0f;
            bool empty = held && PdcEmpty();
            if (empty && (!sWasPdcHeld || !sWasEmpty)) Play(sPdcEmpty);
            sWasEmpty = empty;
            sWasPdcHeld = held;

            // rail gun
            bool railHeld = RailGun.Held;
            if (RailGun.FiredAt != sLastFired)
            {
                sLastFired = RailGun.FiredAt;
                sCharge.Set(false, null, 60);
                Play(sRailFire);
                sReloadDue = now + 0.5f;
                sAwaitReady = sAwaitLoad = true;
            }
            else sCharge.Set(railHeld && RailGun.Charge > 0f && RailGun.Ready, sRailCharge, 150);
            if (sReloadDue >= 0f && now >= sReloadDue) { sReloadDue = -1f; Play(sRailReload); }
            if (sAwaitLoad && RailGun.ReloadLeft <= 0.9f) { sAwaitLoad = false; if (Ammo.Rail > 0) Play(sRailLoad); }
            if (sAwaitReady && RailGun.Ready) { sAwaitReady = false; if (Ammo.Rail > 0) Play(sRailReady); }
            if (railHeld && !sWasRailHeld && Ammo.Rail <= 0) Play(sRailNoSlugs);
            sWasRailHeld = railHeld;

            CutOff();
        }

        // Every cannon found has crates and none has a round left.
        static bool PdcEmpty()
        {
            if (Pdc.Turrets.Count == 0) return false;
            foreach (var t in Pdc.Turrets) if (Ammo.PdcFraction(t.Name) > 0f) return false;
            return true;
        }

        // Recordings whose time is up: stopped (a short fade) and their sequence closed.
        static void CutOff()
        {
            float now = Time.unscaledTime;
            for (int i = sVoices.Count - 1; i >= 0; i--)
            {
                var v = sVoices[i];
                if (v.Id != 0 && (v.Until <= 0f || now < v.Until)) continue;
                Stop(v, 80);
                sVoices.RemoveAt(i);
            }
        }
    }
}
