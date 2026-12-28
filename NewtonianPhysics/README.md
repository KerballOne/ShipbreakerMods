# NewtonianPhysics

Makes movement in Hardspace: Shipbreaker harder and more realistic: no more instant, on-demand braking. Once you're drifting, you stay drifting - you have to actively counter your own momentum instead of just holding a button to stop.

That means leaning on the tools you actually have for controlling your movement:

- **Reverse-thrusting** - point yourself the other way and burn off your velocity the hard way, like real thrusters.
- **The Grapple Gun** - pull yourself toward (or push off) parts to redirect your drift.
- **Hand-grabbing** - grab something solid to stop dead or change direction.
- **[MagBoots](https://www.nexusmods.com/hardspaceshipbreaker/mods/31)** - magnetically walk the hull instead of fighting momentum in the open. (Separate mod - link goes to its own page.)

On top of that, this mod adds real recoil to the Cutter and Grapple Gun, so firing them has a consequence: cutting kicks you back, and pushing or throwing something shoves you the other way based on how heavy it is - just like it would in zero-g.

## Newtonian movement

**NoBrakes** is on by default: it disables your air brake completely. Stock lets you cancel all your momentum instantly on demand, which trivializes movement in a way that doesn't feel like actual zero-g. With it off, you have to plan your stops.

Stock also has a few quieter ways of slowing you back down over time, even with NoBrakes on - these are off by default too, so drifting and tumbling both behave like real Newtonian motion: constant until something actually stops you.

- **PlayerLinearDrag** - stock quietly brakes you back down to a crawl over time whenever you're drifting and not actively thrusting, grabbing, or grappled. Off by default, so you keep drifting at a constant velocity instead.
- **PlayerRotationDrag** - stock damps out any tumble/spin you pick up whenever you're not actively steering. Off by default, so spin persists indefinitely too - this automatically pauses while you're hand-grabbing something or locked in place with MagBoots, and picks back up right where stock would once you let go. **This is off by default along with the others, but it's by far the hardest of the three to get used to - persistent tumble means an accidental spin never stops on its own, so expect to lean on hand-grabs, MagBoots, or your Grapple Gun a lot more to correct your orientation. Turn it back on in the config if you just want linear drift without dealing with tumble too.**
- **ObjectDrag** - stock applies drag to loose parts and debris so they settle down over time. Off by default, so objects drift and spin forever once set in motion, same as the player.
- **MaxVelocityMps** - caps how fast you can drift, in meters per second - also raises how fast your thrusters alone can accelerate you (stock's thrust speed is a separate, much lower limit from your overall speed cap, but this setting drives both). Stock's overall cap is 20; this mod raises it to 200 by default. Set to 0 for no cap at all - though ~200 m/s is a hard engine limit either way. The HUD speed readout only turns red within 1 m/s of whichever cap actually applies, instead of stock's fixed (and much lower) threshold.

## Recoil

On by default. Adds real kickback to tools that had none, so firing them has a consequence instead of being free:

- The saw Cutter kicks you back the instant you fire, instead of waiting for the cut to finish.
- The Scalpel/single-laser gives a steady push for as long as the beam is firing.
- Both only push you back when the surface you're aiming at is close, as if the vaporized metal is what hits you: full strength up to 1 m away, fading to nothing at 5 m. **CutterRecoilDistance** changes where it ends; 0 gives the full push whatever you aim at.
- Both are fired from your right hand, so they also turn you slowly to the right, at any distance (**CutterSpin**, up to 3 degrees per second by default).
- Pushing or throwing anything with the Grapple Gun kicks you back based on how close and how heavy it is - a light object barely reacts, a massive or immovable one kicks like pushing off a wall. Only within a limited range; anything farther away gives no kickback.
- If you've grappled something too heavy to actually throw, the normal kickback you get from trying can also be scaled up or down.
- **BrakeBreak** (1 second by default) briefly disables your air brake after any recoil hit, so the kick actually moves you instead of being cancelled out the instant it happens. This has no extra effect if NoBrakes is already on.
- **AssumedPlayerMassKg** (175 by default) - your assumed weight, used to figure out how much of a push's force you feel versus the object you're pushing.

## Gentle separation

On by default. Neighboring parts of a ship can overlap slightly. Stock pushes overlapping parts apart at up to 10 m/s the moment one is cut or yanked free, which can throw a part weighing several tonnes. **GentleSeparation** limits that push by mass:

- Parts of 5 tonnes or more ease apart at 0.3 m/s (**SeparationHeavyMass**, **SeparationHeavySpeed**).
- Parts up to 100 kg keep stock's speed, so small pieces still pop free (**SeparationLightMass**).
- Parts in between slide smoothly from one to the other.

The grapple, tethers, explosions and decompression move parts as before. It works alongside [TheExpanse](https://www.nexusmods.com/hardspaceshipbreaker/mods/42), which has the same feature for custom ships: while TheExpanse's is running, this one steps aside.

## Fire the rail gate

Press **F7** to make the rail gate fire its beam right away, instead of waiting for its normal random chance. The gate is in view from the work bay, so you can watch it any time you like. A controller button can be bound too (**FireGateBeam_Btn**, unbound by default).

## Flying beyond the bay

This mod keeps the game's work-area limits. To fly away from the bay (and have the celestial bodies and the distant stations look right out there), use [TheExpanse](https://www.nexusmods.com/hardspaceshipbreaker/mods/42), which lifts the limits and fixes the sky. The two work together.

## Settings

Almost every setting can be changed in game on the **PHYSICS** tab of the Options menu, from the title screen or the pause menu. Changes take effect as soon as you make them, so you can tune recoil or drag mid-shift and feel the difference straight away. **Save** keeps your changes; leaving Options without saving puts the old values back. **Enabled** needs a restart. The tab works alongside other mods that add their own Options tabs, such as ShipbreakerTweaks.

The FireGateBeam key and controller button can only be changed in the config file, which is generated on first run at:

```
Hardspace Shipbreaker\BepInEx\config\me.kerballone.NewtonianPhysics.cfg
```

Every setting has a plain-language description in the file itself - open it in any text editor to see what each one does and tweak it to taste.

The config file also reloads live - edit and save it while the game is running and your changes apply immediately, no restart needed. That's the quickest way to try lots of values in a row. While the Options menu is open, a file edit waits until you close it, and saving from the PHYSICS tab rewrites the file with the tab's values.

## Installation

1. Download the latest 64-bit (x64) version of BepInEx 5 (not 6 or above) from [github.com/BepInEx/BepInEx/releases](https://github.com/BepInEx/BepInEx/releases)
2. Extract into the same folder as Shipbreaker.exe
3. Run the game, load the main menu and quit
4. Extract the mod into `BepInEx\plugins\`, so you end up with `BepInEx\plugins\NewtonianPhysics\me.kerballone.NewtonianPhysics.dll`
5. The config file appears at `BepInEx\config\me.kerballone.NewtonianPhysics.cfg` the first time you run the game with the plugin installed

## Compatibility

Works entirely on your own client, via forces on your own player and tools. It doesn't touch save data or ship data, so it's safe to add or remove mid-save. Fully standalone - MagBoots is not required, though the two are designed to complement each other.

## Support

Questions, bugs, or feedback? Join the Shipbreaker Discord: [discord.gg/shipbreakergame](https://discord.gg/shipbreakergame)
