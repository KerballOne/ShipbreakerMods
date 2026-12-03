using System.Collections.Generic;
using BBI.Unity.Game;
using InControl;

namespace CinematicCam
{
    // While the director camera has the controller, every suit action but Pause is switched off, so flying the camera
    // does not also fly the suit. Each one goes back exactly as it was. Checked every frame because the game turns
    // actions on and off itself.
    internal static class SuitActions
    {
        static readonly Dictionary<PlayerAction, bool> sWas = new Dictionary<PlayerAction, bool>();

        internal static void KeepOff()
        {
            var set = LynxControls.Instance?.TryGetLoadedActionSet(LynxControls.PlayerActionSetTypes.GameplayActions);
            if (set == null) return;
            string pause = GameplayActions.GameplayActionSet.Pause.ToString();
            foreach (var action in set.Actions)
            {
                if (action == null || action.Name == pause) continue;
                if (!sWas.ContainsKey(action)) { sWas[action] = action.Enabled; action.ClearInputState(); }
                // on again since: the game or another mod (a flight mod as you stand up) gave it back, so it goes back on
                if (action.Enabled) { sWas[action] = true; action.Enabled = false; }
            }
        }

        internal static void Restore()
        {
            if (sWas.Count == 0) return;
            foreach (var pair in sWas) if (pair.Key != null) pair.Key.Enabled = pair.Value;
            sWas.Clear();
        }
    }
}
