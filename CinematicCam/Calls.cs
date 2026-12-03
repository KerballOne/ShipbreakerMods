using UnityEngine;

namespace CinematicCam
{
    // Calling a script shot (Script.cs) by number in the free camera: type it and press Enter. (The list on screen: Menu.cs)
    internal static class Calls
    {
        internal static string Typed = "";
        internal static int Last;                   // the last shot called

        // Keyboard: digits (top row or number pad), Enter calls the shot, Backspace / Delete clears the number.
        internal static void Keyboard()
        {
            for (int d = 0; d <= 9; d++)
                if ((Input.GetKeyDown(KeyCode.Alpha0 + d) || Input.GetKeyDown(KeyCode.Keypad0 + d)) && Typed.Length < 2) Typed += d.ToString();
            if (Input.GetKeyDown(KeyCode.Backspace) || Input.GetKeyDown(KeyCode.Delete)) Typed = "";
            if ((Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) && Typed.Length > 0)
            {
                if (int.TryParse(Typed, out int n))
                {
                    if (Script.Has(n)) Script.Apply(n);
                    else Director.Say($"there is no shot {n} in {Script.FileName}.", bad: true);
                }
                Typed = "";
            }
        }
    }
}
