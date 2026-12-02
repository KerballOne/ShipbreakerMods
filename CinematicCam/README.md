# CinematicCam

A director's camera for Hardspace: Shipbreaker. Fly a free camera anywhere, record smooth camera moves through keyframes, or lock the camera onto a ship to orbit it, chase it or follow it from a fixed spot, all with a clean picture: no helmet, HUD, held tool or markers. Made for trailers and showcase videos, played with an Xbox controller.

The game's own camera draws the view, so every graphics setting comes along, and it is put back at your head after each frame, so the game and other mods behave as normal.

## Getting started

1. In a shift, hold **Back** and click the **right stick** (or press **F11**). The helmet and HUD disappear and the director's status shows at the top left. Your suit stays where it is.
2. Fly the camera with the sticks and find a shot.
3. Press **A** to drop a keyframe, move, and press **A** again. Press **Y** to play the move between them.
4. Hold **Back** and click the **right stick** again to go back to your suit.

## Controls (Xbox controller)

**Free camera**

| Input | Does |
| --- | --- |
| Left stick | Move |
| Right stick | Look |
| LT / RT | Down / up |
| LB / RB | Roll |
| Left stick click | Speed step (4 steps: x0.25, x1, x4, x16) |
| Right stick click | Level the horizon and reset the zoom |
| D-pad up / down | Zoom in / out |
| D-pad left / right | Exposure darker / brighter |
| A | Add a keyframe here |
| B | Remove the last keyframe (hold: clear the slot) |
| X | Next shot type |
| Y | Play the shot |

**With Back held**

| Input | Does |
| --- | --- |
| Back + D-pad left / right | Previous / next slot (1–9) |
| Back + D-pad up / down | Path length +1 / -1 second |
| Back + A | Letterbox bars on / off |
| Back + B | Slow motion on / off |
| Back + left stick click | Render slow on / off |
| Back + X | Overlay on / off |
| Back + RB | Show / hide your own suit |
| Back + Y | Stop a shot |
| Back + right stick click, or F11 | Leave the director camera |

## Shot types

Press **X** to choose one and **Y** to start it. The tracking shots lock onto whatever is at the center of the screen when you press Y, within 5 km, and follow it if it moves.

- **Path:** a smooth curve through the slot's keyframes, with the aim and zoom changing along with it. It eases in and out, and holds on the last keyframe at the end (or loops, with `LoopPath`). Needs at least 2 keyframes.
- **Orbit:** circles the target, keeping it centered. With the controller still on the camera, the left stick moves in and out and the right stick changes the orbit's speed.
- **Chase:** rides along with the target, moving and turning with it, with a little lag (`ChaseLag`) for a handheld feel.
- **Tripod:** stays where it is and turns to keep the target centered.

While a shot plays, the controller goes back to the game, so you can fly a ship, cut or grapple while the camera films it. **Back + Y** stops the shot and gives you the free camera back where the shot left it. Set `PadToGameDuringShots` off to keep the controller on the camera instead (then **Y** alone stops, and zoom works during the shot).

## Shot list

The trailer's shot list is built in. In the free camera, type a shot number on the keyboard and press **Enter** (or **Back + LB** for the next shot): the shot type, its slot (the shot number), its length, slow motion and the zoom are set, and the camera jumps to the shot's first planned position. Nudge it if you like and press **A**: that keeps the position (as a keyframe for a Path shot) and jumps to the next one, until the overlay says the shot is ready. Then **Y** plays it, or hold **Y** to arm it. Positions are planned around what the camera is aimed at when you type the number, otherwise the ship in the bay. A slot's old keyframes are kept in `slotN.bak.txt` before a Path shot starts it over. Shots 7, 13 and 20 use the game's own view.

## Trailer script

Shots can also be written out exactly in `BepInEx\plugins\CinematicCam\Shots\trailer.txt` and called the same way (number + **Enter**). A script shot takes priority over the built-in one with the same number. The file is read again every time the director camera turns on, so changes need no restart. A shot is a block of lines:

```
shot 8 | Drive plume lights
type orbit          path | orbit | chase | tripod | firstperson | rig
frame ship          world, ship (meters from the ship's center: x right, y up, z toward the nose), stern,
                    or part <name> (the ship's axes, from a named part, such as the reactor core)
render 4            render slow for this shot (1 = off)
arm auto            armed as soon as it is called (call it from the pilot's seat)
cue Full throttle   what to do, shown in the overlay
key 70 -45 -55 | 0 0 -65 | 40     camera | point looked at | field of view (one line per keyframe)
```

Other words: `seconds` (a path's length), `slow on`, `target ship`, `zoom follow`, `drift`, `pivot`, `orbitaxis nose`, `orbitspeed`, `shake`, `snap` (a snap zoom), `scan` (suit scanner modes at set times), `camup nose` (the camera's up is the ship's nose: level with the decks inside a ship under thrust). The full list is at the top of `Script.cs`.

**The rig** (`type rig`) writes a whole camera move as numbers that change over the shot's time, so a new move is a script edit, not new code. Each value is a single number, a set of points (`0 132 | 9 95 | 22 20`: seconds and value, eased through), or a formula after `=`:

| Word | What it sets |
| --- | --- |
| `follow` | `ship` (rides with it, turning with it), `position` (rides with it, the ship turns in the frame) or `world` (stays put) |
| `around`, `height`, `distance` | where the camera sits on a sphere around the ship: degrees around (0 the nose, 90 starboard), degrees up, meters out |
| `at` | instead of the sphere: a point in the ship's frame (`seconds x y z` points, or `= x; y; z`) |
| `aim` | the point looked at, from the ship's center |
| `heading`, `pitch` | instead of `aim`: the way it looks, as angles around its up |
| `fov`, `roll` | the lens and a tilted (dutch) angle |
| `momentum` | the camera keeps its speed a while when the ship speeds up or brakes, then springs back |

Formulas can use `t` (seconds into the shot), `speed`, `accel` and `length` (the ship's), and `sin`, `cos`, `abs`, `sqrt`, `pow`, `min`, `max`, `clamp`, `lerp`, `smooth`, `step`, `ramp(t0, t1)` and `if`. For example `heading = t * 18` turns 18 degrees a second, and `distance = 150 + speed * 0.5` pulls back as the ship speeds up.

When a script shot is called, CinematicCam checks the view: a camera start inside something or with its view blocked is moved to the nearest clear spot. Anything that changes the take (a moved camera, no ship found, a line the script could not read) shows as a large red warning in the middle of the screen, outside shots only.

## Slots

A path's keyframes and its length are kept in one of 30 slots, saved as you change them to `BepInEx\plugins\CinematicCam\Shots\slot1.txt` and so on. Keyframes are in world space and the bay never moves, so a path set up around the bay replays the same way on any ship, in any session.

## Slow motion and render slow

- **Slow motion (Back + B):** the game runs at `SlowMotionScale` (a quarter speed by default) while the camera keeps moving at real speed.
- **Render slow (Back + left stick click):** for recording when the game's frame rate is low. The game *and* the camera run at 1/`RenderSlowFactor` speed. Record the take, then speed it up by the same factor in your video editor (400% for the default 4) for smooth motion. Pick the factor as about 60 ÷ your frame rate in that shot. A render-slow take's sound is unusable, and your own flying is slowed too.

Some timers in other mods count real seconds, so in render slow they run faster than the world. In TheExpanse, for example, PDC cannons overheat sooner.

## Recording tips

- Record with Steam Game Recording (Steam > Settings > Game Recording) or any other recorder, at 60 fps and your game's own resolution. Record on the PC itself, not through Steam Link, which can change the game's resolution.
- Turn the game's music off and add your own in the editor; keep the effects.
- Letterbox bars are drawn into the picture. Leave them off and add them in the editor to keep the framing adjustable.
- The overlay and keyframe dots show only in the free camera, never during a shot. Other mods' on-screen text (such as TheExpanse's control hints) is not hidden; turn it off in that mod.

## Settings

In `BepInEx\config\me.kerballone.CinematicCam.cfg`:

| Setting | Default | What it does |
| --- | --- | --- |
| `ToggleKey` | F11 | Keyboard key that turns the director camera on and off (pressed alone, so Ctrl + F11 stays with Steam Game Recording) |
| `ToggleButton` | RightStickButton | Controller button that, with Back held, does the same |
| `MoveSpeed` | 4 | Meters per second at speed step 2 |
| `LookSpeed` | 45 | Degrees per second at full right stick (slower when zoomed in) |
| `Smoothing` | 0.35 | Seconds the free camera takes to ease into and out of a move; 0 = instant |
| `InvertLookY` | false | Flip the right stick's up and down from the suit's. Off: follows the game's own Invert Y, like the suit |
| `PathSeconds` | 12 | Length of a new slot's path |
| `EaseInOut` | true | Paths start and end gently |
| `LoopPath` | false | Paths start over at the end |
| `OrbitSpeed` | 6 | Degrees per second around the target (negative = the other way) |
| `ChaseLag` | 0.12 | Seconds a chase trails its target; 0 = rigid |
| `TripodLag` | 0.4 | Seconds a tripod takes to swing after its target; 0 = locked on |
| `TripodDrift` | 0.012 | Tripod shots slide slowly sideways and a little in while they track: this fraction of the distance per second; 0 = fixed |
| `RollOnMotion` | true | An armed shot starts by itself as soon as the ship (or what it tracks) moves |
| `PeekKey` | Tab | Hold to see your own view while a shot keeps running (trim those frames out) |
| `PadToGameDuringShots` | true | The controller goes back to the game while a shot plays |
| `BloomOff` | false | Bloom off while the director camera is on |
| `HidePlayer` | true | Hide the tool in your right hand (grapple, cutter); the HUD and helmet go with the game's own Glass Mode |
| `HideBody` | true | Hide your own suit (it stays where you left it while the pad flies the camera); Back + RB switches it while filming |
| `Overlay` | true | Status text and keyframe dots in the free camera |
| `LetterboxAspect` | 2.39 | Aspect ratio of the letterbox bars |
| `SlowMotionScale` | 0.25 | Game speed in slow motion |
| `RenderSlowFactor` | 4 | Render slow runs everything at 1/this speed |
| `ScanRange` | 600 | While the director camera is on, the suit scanner's highlights reach this far (meters), so a whole ship lights up; 0 = the stock range |
| `ShadowDistance` | 1500 | While the director camera is on, shadows are drawn this far out (meters; the game's own is about 750); 0 = the game's |
| `TraceParticles` | false | Diagnostic: log the particle effects near the camera every 2 seconds during a shot (costs frame rate) |

## Notes

- Your suit's controls are switched off while the free camera has the controller (Pause still works) and come back exactly as they were.
- With TheExpanse, place keyframes standing up rather than seated: TheExpanse reads the controller directly, so while you sit in a command chair the free camera's sticks also fly the ship. Tracking shots while flying work as normal.
- The director camera turns off by itself when the level changes.

## Installation

1. Download the latest 64-bit (x64) version of BepInEx 5 (not 6 or above) from [github.com/BepInEx/BepInEx/releases](https://github.com/BepInEx/BepInEx/releases)
2. Extract into the same folder as Shipbreaker.exe
3. Run the game, load the main menu and quit
4. Extract the mod into `BepInEx\plugins\`, so you end up with `BepInEx\plugins\CinematicCam\me.kerballone.CinematicCam.dll`

## Support

Questions, bugs, or feedback? Join the Shipbreaker Discord: [discord.gg/shipbreakergame](https://discord.gg/shipbreakergame)
