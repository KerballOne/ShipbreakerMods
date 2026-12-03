# CinematicCam

A director's camera for Hardspace: Shipbreaker. Fly a free camera anywhere, record smooth camera moves through keyframes, or lock the camera onto a ship to orbit it, chase it or follow it from a fixed spot, all with a clean picture: no helmet, HUD, held tool or markers. Made for screenshots, showcase videos and trailers. Works with an Xbox controller or mouse and keyboard.

The game's own camera draws the view, so every graphics setting comes along, and it is put back at your head after each frame, so the game and other mods behave as normal.

## Getting started

| Step | Controller | Mouse and keyboard |
| --- | --- | --- |
| 1. In a shift, turn the director camera on | Hold **Back**, click the **right stick** | **F11** |
| 2. Fly to a view you like | Sticks, **LT / RT** down / up | Mouse, **W A S D**, **Space / Left Ctrl** up / down |
| 3. Add a keyframe, fly on, add another | **A** | **Left click** |
| 4. Play the move between them | **Y** | **F10** |
| 5. Stop it | **Back + Y** | **F10** |
| 6. Back to your suit | Hold **Back**, click the **right stick** | **F11** |

Your suit stays where it is the whole time.

You don't have to remember any of this: the panel at the top left always says what to do next, with the buttons of whichever you used last, the controller or the keyboard. **Back + X** (or **O**) shows all controls, and again hides the panel. Nothing is on screen while a shot plays.

Your keyframes are numbered on screen (the first is green) with the path between them in blue. For the shots that follow something, the crosshair is green on a target, with its distance, and orange when there is nothing to follow.

## Shot list

Not sure what to film? Press **Back + LB** (or **J**), pick a shot and press **A** (**Enter**). The camera goes to its place and the panel says what to do. There are shots of a parked ship (wide reveal, along the hull, around the ship, scanner sweep, pull-back), shots of a flying one (engines lighting up, leaving the bay, flyby, snap zoom, under drive, flip and burn) and your own view, plus some for TheExpanse's torpedoes and tow truck. Most size themselves to your ship. The shots of a flying ship arm themselves, so you can take the controls first: they start when the ship moves.

## Shot types

Choose one with **X** (or **T**), then play it. The tracking shots (Orbit, Chase, Tripod) need no keyframes: put the target in the center of the screen and play. They lock onto it within 5 km and follow it if it moves.

- **Path:** a smooth curve through your keyframes, with the aim and zoom changing along with it. It eases in and out, and holds on the last keyframe at the end (or loops, with `LoopPath`). Needs at least 2 keyframes.
- **Orbit:** circles the target, keeping it centered.
- **Chase:** rides along with the target, moving and turning with it, with a little lag (`ChaseLag`) for a handheld feel.
- **Tripod:** stays near its spot and turns to keep the target centered.

While a shot plays, the controls go back to the game, so you can fly, cut or grapple while the camera films it. Stopping the shot gives you the free camera back where the shot left it. With `PadToGameDuringShots` off, the controller stays on the camera instead: **Y** alone stops the shot, the D-pad zooms, and in an orbit the left stick moves in and out and the right stick changes the speed.

**Arming a shot:** hold **Y** (or **F10**) instead of tapping it. The shot is set up where the camera is, and you are back in your suit to get ready. It starts by itself as soon as the ship (or what it tracks) moves, or when you press **Back + Y** (**F10**).

## Controls

**Free camera**

| Does | Controller | Mouse and keyboard |
| --- | --- | --- |
| Move | Left stick | W A S D |
| Down / up | LT / RT | Left Ctrl / Space |
| Look | Right stick | Mouse |
| Roll | LB / RB | Q / E |
| Zoom | D-pad up / down | Mouse wheel |
| Exposure darker / brighter | D-pad left / right | , / . |
| Speed step (x0.25, x1, x4, x16) | Left stick click | Left Shift |
| Level the horizon, reset the zoom | Right stick click | R |
| Add a keyframe | A | Left click |
| Remove the last keyframe (hold: clear the slot) | B | Right click |
| Next shot type | X | T |
| Play the shot (hold: arm it) | Y | F10 |
| Previous / next slot | Back + D-pad left / right | Page Down / Page Up |
| Path length -1 / +1 second | Back + D-pad down / up | - / + |
| Letterbox bars | Back + A | L |
| Slow motion | Back + B | M |
| Render slow | Back + left stick click | N |
| Panel: simple, all controls, hidden | Back + X | O |
| Show / hide your own suit | Back + RB | H |
| Handheld shake | Back + LT | K |
| Snap zoom | Back + RT | B |
| Shot list | Back + LB | J |
| Leave the director camera | Back + right stick click | F11 |

**While a shot plays or is armed**

| Does | Controller | Keyboard |
| --- | --- | --- |
| Stop the shot / start an armed one | Back + Y | F10 |
| See your own view (hold; trim it out) | - | Tab |

Bars, slow motion, render slow, suit, shake and snap zoom also work during a shot: the same Back combinations on the controller, **Ctrl** + the same letter on the keyboard (Ctrl + L, M, N, H, K, B). The game still sees those keys too.

## Slots

A path's keyframes and its length are kept in one of 30 slots, saved as you change them to `BepInEx\plugins\CinematicCam\Shots\slot1.txt` and so on. Keyframes are in world space and the bay never moves, so a path set up around the bay replays the same way on any ship, in any session.

## Slow motion and render slow

- **Slow motion:** the game runs at `SlowMotionScale` (a quarter speed by default) while the camera keeps moving at real speed.
- **Render slow:** for recording when the game's frame rate is low. The game *and* the camera run at 1/`RenderSlowFactor` speed. Record the take, then speed it up by the same factor in your video editor (400% for the default 4) for smooth motion. Pick the factor as about 60 ÷ your frame rate in that shot. A render-slow take's sound is unusable, and your own flying is slowed too.

Some timers in other mods count real seconds, so in render slow they run faster than the world.

## Recording tips

- Record with Steam Game Recording or any other recorder, at 60 fps and your game's own resolution. Record on the PC itself, not through Steam Link, which can change the game's resolution.
- Turn the game's music off and add your own in the editor; keep the effects.
- Letterbox bars are drawn into the picture. Leave them off and add them in the editor to keep the framing adjustable.
- The panel, crosshair and keyframes show only in the free camera, never during a shot. On-screen text of other mods may not be hidden; turn it off in that mod.

## Settings

In `BepInEx\config\me.kerballone.CinematicCam.cfg`:

| Setting | Default | What it does |
| --- | --- | --- |
| `ToggleKey` | F11 | Keyboard key that turns the director camera on and off (pressed alone, so Ctrl + F11 stays with Steam Game Recording) |
| `ToggleButton` | RightStickButton | Controller button that, with Back held, does the same |
| `PlayKey` | F10 | Keyboard key that plays (hold: arms), starts and stops a shot |
| `PeekKey` | Tab | Hold to see your own view while a shot keeps running (trim those frames out) |
| `MoveSpeed` | 4 | Meters per second at speed step 2 |
| `LookSpeed` | 45 | Degrees per second at full right stick (slower when zoomed in) |
| `MouseSpeed` | 1.5 | How far the mouse turns the camera (slower when zoomed in) |
| `Smoothing` | 0.35 | Seconds the free camera takes to ease into and out of a move; 0 = instant |
| `InvertLookY` | false | Flip up and down from the suit's. Off: follows the game's own Invert Y, like the suit |
| `PathSeconds` | 12 | Length of a new slot's path |
| `EaseInOut` | true | Paths start and end gently |
| `LoopPath` | false | Paths start over at the end |
| `OrbitSpeed` | 6 | Degrees per second around the target (negative = the other way) |
| `ChaseLag` | 0.12 | Seconds a chase trails its target; 0 = rigid |
| `TripodLag` | 0.4 | Seconds a tripod takes to swing after its target; 0 = locked on |
| `TripodDrift` | 0.012 | Tripod shots slide slowly sideways and a little in while they track: this fraction of the distance per second; 0 = fixed |
| `RollOnMotion` | true | An armed shot starts by itself as soon as the ship (or what it tracks) moves |
| `PadToGameDuringShots` | true | The controls go back to the game while a shot plays |
| `ScriptFile` | shots.txt | The shot script in the `Shots` folder (below) |
| `BloomOff` | false | Bloom off while the director camera is on |
| `HidePlayer` | true | Hide the tool in your right hand (grapple, cutter); the HUD and helmet go with the game's own Glass Mode |
| `HideBody` | true | Hide your own suit (it stays where you left it while you fly the camera) |
| `Overlay` | true | The panel, crosshair and keyframes in the free camera |
| `LetterboxAspect` | 2.39 | Aspect ratio of the letterbox bars |
| `SlowMotionScale` | 0.25 | Game speed in slow motion |
| `RenderSlowFactor` | 4 | Render slow runs everything at 1/this speed |
| `ScanRange` | 600 | While the director camera is on, the suit scanner's highlights reach this far (meters), so a whole ship lights up; 0 = the stock range |
| `ShadowDistance` | 1500 | While the director camera is on, shadows are drawn this far out (meters; the game's own is about 750); 0 = the game's |
| `TraceParticles` | false | Diagnostic: log the particle effects near the camera every 2 seconds during a shot (costs frame rate) |

## Notes

- Your suit's controls are switched off while you fly the free camera (Pause still works) and come back exactly as they were. Other mods that read the keyboard or controller themselves still see your presses.
- With TheExpanse, place keyframes standing up rather than seated: it reads the controller, keyboard and mouse directly, so in a command chair they also fly the ship. Tracking shots while flying work as normal.
- The director camera turns off by itself when the level changes.

## Installation

1. Download the latest 64-bit (x64) version of BepInEx 5 (not 6 or above) from [github.com/BepInEx/BepInEx/releases](https://github.com/BepInEx/BepInEx/releases)
2. Extract into the same folder as Shipbreaker.exe
3. Run the game, load the main menu and quit
4. Extract the mod into `BepInEx\plugins\`, so you end up with `BepInEx\plugins\CinematicCam\me.kerballone.CinematicCam.dll`

## Advanced: the shot script

Everything above works without this. A script is for shots you want written out exactly, to repeat or to share, and for a few things the free camera can't do: keyframes that move along with a ship, shots from your own view, timed scanner modes and formula-driven moves.

Shots are written in `BepInEx\plugins\CinematicCam\Shots\shots.txt`: the shots of the shot list. Pick one there, or type its number and press **Enter**. The file is read again every time the director camera turns on, so changes need no restart. A script shot uses the slot with its own number; a path's old keyframes are kept in `slotN.bak.txt`.

A shot is a block of lines:

```
shot 2 | Around the ship
type orbit          path | orbit | chase | tripod | firstperson | rig
frame ship          world, ship (meters from the ship's center: x right, y up, z toward the nose), stern,
                    or part <name> (the ship's axes, from a part with that name)
target ship         tracking shots follow the ship, not what the camera is aimed at
render 4            render slow for this shot (1 = off)
arm auto            armed as soon as it is called
cue Full throttle   what to do, shown in the overlay
key 90 25 60 | 0 0 0 | 45     camera | point looked at | field of view (one line per keyframe)
```

Other words: `seconds` (a path's length), `slow on`, `zoom follow`, `drift`, `pivot`, `orbitaxis nose`, `orbitspeed`, `shake`, `snap` (a snap zoom), `scan` (suit scanner modes at set times), `camup nose` (the camera's up is the ship's nose), `hide cards` (the flat background pictures are not drawn). `aimorbit` and `arm hit` need TheExpanse. The full list is at the top of [Script.cs](https://github.com/KerballOne/ShipbreakerMods/blob/kb1/CinematicCam/Script.cs).

For world positions, **Back + Y** in the free camera writes a map of the level (the ship and every landmark) to `Shots\survey.txt`.

**The rig** (`type rig`) writes a whole camera move as numbers that change over the shot's time. Each value is a single number, a set of points (`0 132 | 9 95 | 22 20`: seconds and value, eased through), or a formula after `=`:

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

When a script shot is called, CinematicCam checks the view: a tracking shot that would start inside something or with its view blocked is moved to the nearest clear spot. Anything that changes the take (a moved camera, no ship found, a line the script could not read) shows as a large red warning in the middle of the screen, never during a shot.

## Support

Questions, bugs, or feedback? Join the Shipbreaker Discord: [discord.gg/shipbreakergame](https://discord.gg/shipbreakergame)
