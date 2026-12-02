using BBI.Unity.Game;

namespace TheExpanse
{
    // The game's own Glass Mode (its HUD-off view, also what CinematicCam turns on for its shots): while it is on,
    // TheExpanse's own HUD goes too (the flight HUD canvas with its hints, markers and wheel copy, and the suit's
    // ship panel). Followed from the game's GlassModeChangedEvent, which both its Glass Mode input and other code post.
    internal static class GlassMode
    {
        // Off until the first event. Never read LynxGameUserOptions here: this runs from the first frame, before the
        // game's options store exists, and touching that class then breaks its static setup for the whole session
        // (the game would not start: TypeInitializationException, 2026-12-01).
        static bool? sOn;
        internal static bool On => sOn ?? false;

        // The game's "off" sets every HUD group to full and puts the helmet on, whatever faded them before (it is also
        // posted when options are applied): the flight views hide the suit's HUD and helmet again after it.
        static bool sHudReset;
        internal static bool TakeHudReset() { bool was = sHudReset; sHudReset = false; return was; }

        internal static void OnChanged(GlassModeChangedEvent ev)
        {
            sHudReset = !ev.ActivateGlassMode;
            if (sOn == ev.ActivateGlassMode) return;
            sOn = ev.ActivateGlassMode;
            Plugin.Log.LogInfo($"[Flight] Glass Mode {(On ? "on: TheExpanse's HUD hidden" : "off: TheExpanse's HUD back")}.");
        }
    }
}
