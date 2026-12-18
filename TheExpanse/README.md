# TheExpanse

A companion mod for the MCRN Corvette ships in Hardspace: Shipbreaker (the Tachi, the Rocinante and the Beratnas Gas Hauler). It handles things that come from how those ships are designed and built, and makes their ghost-ship version properly haunted. All of it also applies to any other custom ship.

- **Heavy parts come free gently.** The ships' hull panels and large objects are built from a 3D model, so neighboring parts overlap, and the game threw them off at speed when cut or yanked free. They are eased apart instead.
- **Big rooms take longer to pressurize.** The game fills and empties every room in the same few seconds. With this mod, a room takes as long as the ship sets for it, and the regulator's hiss and vent effect last as long as the change does.
- **Ghost ships are more haunted.** On top of the game's own haunting, the ship rolls, lights flicker and black out, the nodes radiate, and the growth disappears with the last node.
- **The reactor has to be shut down.** The ship's Solomon Epstein torch drive burns a core of fusion plasma in the reactor chamber, held by eight plasma injectors. Take them off in the wrong order and it lashes out with fire.
- **The ship flies.** Sit in a command chair and fly it out of the bay under the torch drive, then get up and walk its decks while it burns.

## Room pressure times

Every room in a ship has a pressurization time and a decompression time set by its author, but the game ignores them and changes every room's pressure in about 5 seconds. This mod makes those times count, so a large room can take as long as its size deserves.

- Only rooms set to longer than the game's own time are affected. Everything else, including every ship that leaves them at the default, behaves as before.
- Rooms connected by open doors change pressure together and take the longest time among them.
- A hull breach still vents at the game's normal speed.
- An atmosphere regulator's hiss and vent effect are only about two seconds long. During a slowed change they are started again at even intervals, so they last until the pressure has finished changing. The spoken line plays once.

## Gentle separation

Every part collides as the convex shape around its mesh. On custom ships built from large, hollow or curved hull pieces, that shape reaches into neighboring parts. While the parts are joined this does not matter. The moment one is cut or yanked free, the game pushes the overlapping parts apart at up to 10 meters per second, which throws a part of several tonnes faster than a tether can hold.

With this on, that push is limited by the part's mass:

- parts of 5 tonnes or more are eased apart at 0.3 meters per second;
- parts up to 100 kg keep the game's own speed, so small pieces still pop free;
- parts in between fall on a smooth slide (about 2.4 m/s at 500 kg, 1.3 m/s at 1 tonne).

Only the push between overlapping parts changes. The grapple, tethers, explosions and decompression move parts as before. It applies while a custom ship is in the bay; the game's own ships are left alone.

## Ghost ships

The game's own haunting is kept as it is: doors, room pressure and electricity. On a custom ghost ship this mod adds to it. Like the game's haunting, it gets worse as you destroy nodes and stops with the last one.

- **The ship rolls.** Every few minutes the ship turns slowly about its long axis for about 20 seconds, pushing loose parts and you with it. Rolls come up to 3 times as often and turn up to 5 times as fast as nodes are destroyed.
- **Lights flicker and black out.** Every minute or few, the lights around one spot of the ship either flicker for a few seconds or go dark for 10 to 30 seconds. More often as nodes are destroyed.
- **The nodes are radioactive.** Close to a node you lose health as radiation, falling off with distance. Radiation resistance counts. Larger nodes reach further.
- **The helmet light stutters** near a node, more the closer you get.
- **The growth goes with the last node.** When the last node is destroyed, the growth painted across the hull, walls and floors disappears. It stays gone on a ship loaded from a save with no nodes left.

## Reactor control

The MCRN Corvette is driven by a Solomon Epstein torch drive. Its core, a ball of fusion plasma, burns in the reactor chamber, held in a magnetic bottle by the eight plasma injectors around it. Each injector feeds the core through a beam from its nozzle, and a larger beam comes down from the nozzle above.

Each injector pushes on the core from its side. With all eight connected the pushes cancel. The core pulses on a steady beat; it shrinks as injectors are removed, and a short, harmless flare bursts from each gap on every beat. A disconnected injector's beam goes out, so you can see which ones are already off.

- **Levels.** The core's light shows how unbalanced it is: blue in balance, then orange (level 1), red (level 2, unstable: a fire cloud wraps the core) and purple (level 3), brighter at each level. A warning beep in your helmet sounds while it is unstable.
- **Balance.** Opposite gaps cancel each other out. One gap at a time is level 1, and so is a pair that is not quite opposite. Two gaps side by side are level 2, three are level 3. So take the injectors off like the nuts on a car wheel: opposite sides, then the pair in between.
- **Escalation.** Left off balance, the core gets worse by itself: every 45 seconds it goes up a level. A disconnect that evens the balance out takes a step back and restarts the wait; a wrong one leaves the clock running. In the last 5 seconds before each step, the warning beep speeds up to four a second.
- **Level 3: the donut flare.** Held at level 3 for 5 seconds, the core throws out a ring of plasma in the plane of the injectors and destroys all eight. It cannot be undone. Then the game's own meltdown of the reactor above the core starts: get out. When that reactor explodes, the core detonates with it.
- **Timing the handle.** Like the game's breakers: three lights on each handle's console light red one by one on the core's beats and go dark again. Use the handle while they are dark; the dark moment narrows as the core gets more unstable. At any other moment the plasma flashes back along the handle and sets you on fire as it finishes turning. Cutting the purple pipe is not timed. A caution sign on each console stays, unlit, once its injector is out.
- **Shutdown modes.** Each ship picks one of the modes switched on in the options page, at random:
  - *Balance*: no set order; keep it balanced.
  - *Memorize*: two nav terminals on the engineering deck (two of the four, picked at random per ship) flash the order, one injector a second, on a diagram of the ring marked DRSL, VNTR, PORT and STBD, seen looking aft; a map pin marks the terminal's own side. Disconnect them in that order.
  - *Resonance*: the lights of the injector to release next tick exactly on the core's beat; the others tick between beats. The terminals show the core's beat as a wave.

  In Memorize and Resonance the order (any order) is the only rule; the balance does not count. A wrong injector is a mistake: the core flashes red and goes up a level (no fire), the one you owed stays next, and a clock starts: every 45 seconds until a correct one, it goes up a level too. A correct one brings the core back to level 0 and stops the clock; with no mistakes there is no clock.
- **Disconnecting an injector.** Pull its handle, or cut the purple pipe that runs from it up to the reactor's lid (freeze the pipe first, as with any pipe). Either one switches it off. With all eight disconnected, the plasma fades out.
- **Pulling the reactor** while the plasma still burns detonates the core: the reactor's own explosion, at twice its reach.
- **Hazards.** The plasma is radioactive within a few meters, and touching it sets you on fire. Holding the reactor, an injector or its pipe, you hear the core through your suit; a controller rumbles with each beat.
- **Sounds.** Near the core you hear it hum, thump at the peak of every beat (when it is brightest and the handle lights step), and spin down like a generator when the last injector is off.

## Flight control

Sit in any command chair on the ship (near it, press Interact) and you are at the controls; Interact again gets you up. The view goes outside the ship.

**Controls** (keyboard and mouse / controller; the defaults, all of them can be changed in **Options > Controls > FLIGHT**):

- **Side thrusters:** W A S D, Space up, C or Shift down / left stick, A up, B down.
- **Turn:** move the mouse / right stick. **Roll:** Q and E / the stick clicks (L3, R3), as on the suit.
- **Main drive:** mouse wheel / right and left triggers, 12 m/s² (about 1.2 g) at full throttle. **Z** full throttle, **X** (D-pad down) cut.
- **Brake** (thrusters against the drift): Left Ctrl, or Q and E together / both stick clicks together, as on the suit.
- **Hold attitude** (thrusters stop any spin you did not ask for): G / D-pad left, at the HELM, on by default.
- **Flip and burn:** B / LB. The ship turns tail-first, burns down to a crawl and stops on its thrusters. Press again, or touch the throttle, to cancel.
- **Scanner:** the suit's own, as on foot: T / D-pad up turns it on, its mode buttons (LB / RB, the mouse wheel and buttons) cycle its modes, and while it is on those buttons do only the scanner. It looks out of the view you see.
- **Weapon wheel:** hold R / Y, point at a slice, let go (as the suit's tool wheel), or press 1-4: HELM, PDC, TORP, RAIL. The wheel is the suit's own, drawn over the flight views: RAIL at the top, TORP right, HELM at the bottom, PDC left.
- **Views:** V / RB: outside, nose, seat. Outside, hold the right mouse button / Back button to orbit and zoom. The nose view opens zoomed in 2x; hold the right mouse button + wheel / Back + triggers to zoom it (up to 8x).

**Key hints.** While you fly, the inputs show in the suit HUD's own prompt style, with the game's key and button pictures for the keyboard or the controller (whichever you used last), and follow your bindings: flying bottom left (throttle, cut throttle, brake, roll, RCS thrust, and at the HELM pitch / yaw and hold attitude, flip and burn), the seat, view, zoom, scanner and weapon wheel bottom right, with the selected weapon's own inputs on top. A small down triangle under a button means hold it. Turn them off with **Control Hints** in **Options > Controls**.

**Invert.** **Options > Controls** has **Invert Flight** (pitching the ship) and **Invert Aim** (the PDC reticle) under the game's Invert Y; each follows Invert Y until you set it.

The flight HUD hides while the game is paused, and no flight input works in the pause menu (a button still held as it closes does nothing until let go).

**Changing the controls.** Every flight input has a row in **Options > Controls > FLIGHT**, next to the game's own categories, laid out like them: a key, a second key and a controller button, with the game's key and button pictures. Select a slot and hold the new key or button for a second; a short press of Esc (B) cancels, Backspace or Delete clears the slot. As on the suit, the brake has a second row (Simultaneous Button Only): with something in it, that input and the brake's own in the same column brake only when held together. Changes are kept with the screen's Save, dropped with Discard, and Reset to Defaults puts the flight inputs back too.

**Weapons** (pick them on the weapon wheel; they fire with the left mouse button / RT; holding the right mouse button / Back to look around never fires):

- **PDC** (point defense cannons): the mouse / right stick moves an orange reticle and the ship holds its attitude; its dot turns red when there is a target under it. With **PDC Aim Assist** (on by default) an enemy turret inside the ring is the target. Each of the six turrets turns its truss, body and barrel onto the point under the reticle, but only while it can see it. A square per turret sits around the reticle where the turret is on the ship (dorsal above, ventral below, port left, starboard right): bright when on target, dimmer while turning, faint when it can't see the point. Hold to fire tracers: rounds carry the ship's speed, spark where they hit, and heat what they hit. A cannon heats up as it fires: after 4 seconds without a break its square flashes, and at 6 seconds it overheats (fast flashing) and is out for 6 seconds. Let go while it flashes and it needs 2 seconds to cool; shorter bursts cost nothing.
- **TORP** (torpedoes): both tube doors open when selected. A purple box cursor, with two rows of segments for the torpedoes left in the top and bottom tubes; its dot turns red and the distance shows when anything is inside the box. Each press launches one, locked on what is in the box, from the tube on the target's side: it eases out of the tube, strafes on its thrusters away from the hull and toward the target while it turns, lights its bright blue drive and heads for the point it was fired at; after 5 seconds its own guidance takes over and leads a moving target (round the ship when the target is behind it), then it explodes the way the game's own explosives do. The torpedo last in that tube's tray disappears; when the tray is empty, the one in the tube goes.
- **RAIL** (rail gun): the flight controls stay; a blue sight marks what the nose points at, its dot red when the shot's line meets something. Hold to charge (CHARGING), and when FIRE flashes, let go: the rail gate's flash at the muzzle, then its beam along the nose. The slug goes through up to four parts; each shot pushes the ship back a little. It reloads in five seconds (RELOADING), then shows READY.

**Ammunition.** Every weapon fires only while the ship still has what feeds it:

- **PDC:** each cannon has its own three ammo crates of 2,400 rounds (six minutes of fire); the crates empty in turn. It fires only while every belt, feed and receiver piece of its mount is on board. The squares are colored by rounds left: green over 50 %, yellow 20-50 %, red under 20 %, gray when empty; a gray square with a red X is a cannon that is cut off or missing its feed. The wheel's PDC slice shows the total.
- **Rail gun:** 20 slugs, all in its loader crate, which feeds the breech directly. It fires only while the crate and every rail gun piece (barrels, breech, housing, muzzle, base plate) are on board; otherwise it shows OFFLINE, and NO SLUGS when empty.
- **Torpedoes:** the ones still in the tubes and their trays.

The selected weapon's count sits under its name on the HUD: green over half, orange from a fifth, red below.

"On board" means still part of the ship's main structure: a piece cut loose or salvaged no longer counts. Ammunition is full again at the next level load.

**Sounds.** The weapons are heard through the hull, in vacuum too, from the game's own recordings:

- **PDC:** the cannons' motors while the trigger is held, a burst and a thump per round while rounds leave, and a dry click when every crate is empty.
- **Torpedo:** the tube cycling as it leaves. Its blast is silent: it is far off, in vacuum, so the game's explosion sound, its warning beeps and Control's announcement are held back for a few seconds after each detonation.
- **Rail gun:** the rail gate's warm-up while it charges, a blast and an arc at the shot, the capacitors winding down, the next slug going in, a tick when it is ready, and a beep when you pull the trigger with no slugs.

Every sound is a setting in **[Sounds]**, so you can swap any of them for another of the game's sounds.

All of it is tunable in **[Weapons]** of the settings file (rates, ranges, damage, slugs, sizes and speeds of the effects).

**Shooting up the salvage stations.** The small 3D salvage bays around the work bay can be shot apart with all three weapons:

- Crates, the barge, the jacks and the stripped ship break off, shattered by the game's own cutter (metal cut faces), and drift away.
- The bay's frame stays put: a piece is broken out of it around each hit, and the rest stays standing.
- A wrecked crate, a piece of the frame or the stripped ship may spill collectibles: credit drives (most often), data drives, the bunny, truck parts, repair kits, oxygen and thruster fuel, copies of the ones on your ship. They drift out slowly and are picked up the game's way.
- From the pilot's seat, and on foot with the scanner on its Objects screen, a green hexagon marks the spilled loot with its distance; a number inside counts how many are close together.

The Polaris and the ships at the village can be shot apart too. On the Polaris only the area you hit is carved out and the rest flies on; its debris and loot leave at its speed. A village ship stops dead when first hit; pieces that cannot be cut drift off and can be shot apart again. All of them spill loot.

The stations are back at the next level load. Tunable in **[Stations]**.

**Enemy turrets.** Small PDC turrets (dark, with a red slot) defend the targets: four in a tight diamond floating off each salvage station's face toward the bay, eight on the Polaris's hull like a battleship's (three along each side, one on top, one under, flying with it), and one on each big village ship. In a towing game one more lies in wait about 900 m from the ship to tow, and once they open fire another joins every 2 minutes, up to four. One hit of anything destroys one, and it may spill loot.

- They fire on the ship to tow and on your torpedoes within 1.8 km, not on you (**Fire on Player** in Options turns that on). They open up on the ship to tow only once you have come within 5 km of it, and from then on they keep at it.
- With **Fire on Player** they also track your ship within 1.8 km and fire on a threat: anything within 800 m (300 m for you in your suit), or something closing fast enough to reach them within 10 seconds. A torpedo is fair game 5 seconds after launch; they lead it.
- Their aim is poor: they lag behind your ship, and their rounds scatter 1 degree on a target coming straight in, up to 10 degrees on one crossing fast, most near the middle. They fire in bursts of about 4 seconds with holds of about 8 to cool, each turret on its own rhythm (bursts, holds and fire rate vary, and each takes a moment to react to a new target). Ammunition is unlimited.
- On the ship to tow (or your own): a part with integrity of its own (systems, thrusters, tanks, panels) loses 10 % of its integrity a round, so it lasts 10 rounds whatever it is; plain hull and structure take 10 rounds for a piece about 4 m across (5 for small pieces, up to 40 for big ones), then it is blown off and lost as scrap. A destroyed part is torn off and drifts away. In your suit (Player Damage, on by default) each round takes 4 % of your health, with a red flash, sparks, a body impact and a grunt.
- Within 250 m of the work bay you are safe.
- On the HUD: a red hexagon on each once it has opened fire, dim while idle, solid while its gun is on you, blinking while it fires, its distance bright once you are inside its close range; a line over the damage list, `ENEMY TURRETS: 3 TRACKED | 1 FIRING`, or a green `SAFE ZONE`.
- **The hunt** (towing, **Salvage Ambush** on by default): the ship to tow is not marked on the HUD, only its faint signal: a wide amber ring roughly where it is (up to 15 degrees off, wandering) with its distance to the nearest km. Follow it; once you are within 5 km the ambush opens fire on it, its distress beacon goes out (`DISTRESS BEACON: <SHIP> UNDER FIRE`) and from then on it is marked, along with every turret firing on it. Get it out of their reach before it is cooked.

**Damage list.** Top left on the HUD: your ship's parts that are damaged or lost, newest first, one line per part name with their average integrity and how many are lost. In a towing game it is the ship to tow's, titled with its model (`MACKEREL DAMAGE`): every part of it, hull blown off by the turrets included; parts you salvage in the bay are not counted as lost.

Enemy Turrets, Fire on Player, Player Damage, Salvage Ambush, Part Damage % per Round and Hull Hits to Break are in the mod's tab in Options; the rest is in **[Weapons - Enemy]**.

**A working ship.** The ship flies only with what it had when it spawned (`[Flight] RequireWorkingShip`, on by default):

- **No power** (its generators, or the reactor's electricity on ships without them): nothing works.
- **Reactor out** (missing, melting down, shut down, or cut from its coolant or fuel): no main drive; the RCS still works.
- **Lost thrusters, drive mounts or RCS blocks** each take their share of thrust with them.

A red line on the HUD says what is out. So fly first and salvage after: shutting the reactor down ends the main drive.

**The HUD** shows the drive and thruster gauges, the speed, a prograde / retrograde bubble, the turn rate (with a lock beside it while attitude hold is on), the acceleration in m/s² and g, and the flip and burn's progress. In the outside views a thin hexagon marks the work bay, with its distance; off screen it sits on the edge with an arrow.

**The drive plume** burns out of the engine bell with the throttle: a white-hot core with shock diamonds inside a blue sheath that fans out and tapers to a point at full throttle.

**On foot while under way.** Get up and the ship stops where it is, for real, while you walk around: the flight goes on (its speed, a burn, a flip and burn) and the ship catches up when you sit down again. So everything aboard behaves as in the bay: the grapple, the cutter, grabbing, the decks.

- **Artificial gravity.** With the drive burning, you and the loose things aboard are pulled toward the stern. Things fall to the decks and land softly.
- **Deck boots.** Under the pull your boots lock onto the decks by themselves: walk with the move keys, run with Shift (L3) to toggle, crouch with thrust down. Space (A) jumps: the boots let go for a moment, holding it lifts you a little, and they lock on again as you come down. Your suit's thrusters stay off meanwhile.
- **Your suit's HUD** shows, top left, the distance to the Hab, the ship's speed and its acceleration.
- **Far out** (past 30 km from the bay) the ship parks 30 km out, in the direction it has flown, where positions are still precise; nothing looks different and it catches up when you sit down.
- **Pieces you pull off and push away** stay behind: when you sit down, loose things that drifted clear of the hull no longer jump with the ship.
- If the MagBoots mod is installed, it is paused while the drive pulls aboard and while you are seated (its HUD hidden).

**Setup mode: fly other ships.** Turn on **Setup Mode** (FLIGHT rows of the EXPANSE options tab), then place demo charges as markers (they don't go off, and stick anywhere on the ship):

- **Alt+1**: an RCS thruster block at each charge (jets fire with the side thrusters and turning).
- **Alt+2**: a drive plume at each charge, sized to the face it sits on (replaces the drives set before).
- **Alt+3**: a seat where you stand. Only the position counts: a seat always faces straight ahead along the ship, whichever way you look. With no seat set, the command chairs are used.
- **Alt+4**: a PDC turret at each charge, for ships without PDCs of their own: the octagonal stock-style base turns, the six-barrel gun raises out of its slot, 10,000 rounds shared, power needed. Size `pdcSize` in `ships.json`.
- **Alt+Backspace**: remove the block, drive, PDC turret or seat you aim at (in front of you, within 3 m of where you aim). In setup mode every seat shows as an orange marker, and the one Alt+Backspace would take now is lit brighter.

The setup keys work in the bay or with the ship stopped wherever it is (not while it still drifts), and while Alt is held the suit's own 1-4 tool keys are off, so Alt+3 doesn't pick the demo charges. The fittings are saved per ship class in `ships.json` next to the mod's DLL (hand-editable: `rcsSize`, `noBlocks` / `noBlock` for jets straight out of the hull) and come back on every ship of that class, resumed saves included. A ship with no drive set keeps its own (the MCRN Corvette's plume). Turn Setup Mode off to fly.

**Space.** The work area's limits are lifted for the flight, the planet, Moon and Sun stay put in the sky however far you go, and the game's space dust is off (see **[Space]**). The bay's light jacks are let go when the ship first moves, so the hull pushes them aside; the Master Jack (the Hab) stays put and stops the ship like a wall.

## Combat Recovery (towing)

A derelict is adrift far beyond the village, and someone else wants it. Fly the Space Tow Truck (its own name: Beulah) out, hunt it down by its faint signal (see **The hunt** under Enemy turrets), cut it into pieces you can move, and tow them back into the bay before the turrets shoot it to scrap. Only the truck can be flown in this mode.

- **FreePlay:** tick **Combat Recovery** on the ship selection screen (T / D-pad up).
- **Career:** in **Open Shift**, once Lou's Space Tow Truck is fully repaired, tick **Combat Recovery** on the job board (T / X) before taking a new ship. That ship keeps its truck every shift until it is done; with the ship in progress selected, the box shows its own state, locked.

The ship spawns at a random point on a sphere round the bay: past the farthest of the village, the enemy turrets' tracking range and a margin, plus up to 3.2 km more (about 12.5 to 16 km with the defaults; `[Towing] ShipDistanceKm` sets it instead). The truck waits 15 m above the Master Jack, and BiggerBays sizes the bay and sets the jacks for the ship as if it were already in it.

- **The truck.** Sit in its cab (Interact, within 8 m) and fly it with the flight controls above. Its weapon wheel is the suit's: CUTR at the top, GRPL right, HELM at the bottom, PDC left. Headlights and belly floodlights light the work. At its controls your suit takes no harm.
- **Cutters (CUTR).** As on the suit: one cutter in use, the scalpel (right arm) or the saw (left arm), swapped with G / D-pad right; it cuts with the left mouse button / RT, and the saw's cut turns with the right mouse button / LT. Both cut along your line of sight, exactly where the suit's own reticle (which snaps onto what it will cut) shows; the arm not in use swings out of the way. On the towed ship everything cuts at level 1 from the truck, and no scalpel cut takes longer than 5 s. The cutters view opens zoomed in 1.5x.
- **Grapplers (GRPL).** The truck's legs carry the suit's own grapple, aimed from the grapplers view looking back: fire it, pull with it (LT / right mouse) and let go with B / LB. It tows up to the truck's own weight (200 t, **Grapple Limit** in the mod's options tab); anything heavier, or fixed like the Master Jack, shows MASS EXCEEDS TOWING CAPACITY in red and pulls the truck to it instead. Only the piece you hook is freed to move: the rest of the ship doesn't budge when you bump it, and a piece let go is fixed again once it has settled.
- **Towing.** The load swings and settles on the beam, speeds up with the truck, and slows the truck down: its drive and thrusters push truck / (truck + load) as hard (half with a 200 t load). In a flip and burn the beam is a tow line while the truck turns, so the load isn't dragged round with it. Stand up while towing and the load rides with the truck as it parks, its beams still drawn; sit down and the grapple takes it up again.
- **Collisions out there.** The game only collides things near the bay; the collision area goes with the truck while you fly it, so the pieces and the truck collide kilometers out too.
- **Markers.** Every piece of the ship over 5 t gets a see-through marker with its distance and how fast that distance changes: the ship's name, numbered ("NAME (1)", "NAME (2)") once it is in pieces; the one held is brighter. Under the weapon name the grapple's state shows: green while it can hook or holds, red otherwise.
- **The suit's part info and scanner** work at the truck's controls, as on foot.

Tunable in **[Towing]** (ranges, distances, the grapple's damping, lights, the truck's weight, size and views).

## Settings file

Generated on first run at:

```
Hardspace Shipbreaker\BepInEx\config\me.kerballone.TheExpanse.cfg
```

Saving the file while the game is running applies the change within a second.

**[General]**
- **Enabled** (default true): turns the whole mod on or off.

**[Rooms]**
- **UsePressureTimes** (default true): make each room's own pressurization and decompression time count.
- **ExtendPressureEffects** (default true): keep an atmosphere regulator's hiss and vent effect going for as long as a slowed pressure change lasts, by starting them again at even intervals. The spoken line is not repeated.
- **PressureEffectSeconds** (default 2): how many seconds one play of the hiss and vent effect covers. Lower it if you notice pauses between repeats.

**[Parts]**
- **GentleSeparation** (default true): on custom ships, limit how fast overlapping parts are pushed apart when they separate, by mass.
- **SeparationHeavyMass** (default 5000): parts of this mass (kg) or more are pushed apart at SeparationHeavySpeed.
- **SeparationHeavySpeed** (default 0.3): the most speed (m/s) heavy parts are pushed apart at; newly freed parts start with it too. Lower is gentler.
- **SeparationLightMass** (default 100): parts of this mass (kg) or less are pushed apart at SeparationLightSpeed; parts in between slide smoothly between the two.
- **SeparationLightSpeed** (default 0): the most speed (m/s) light parts are pushed apart at; 0 means the game's own 10 m/s.
- **SeparationSweepSeconds** (default 0.25): how often every part's limit is set again from its mass.

All five take effect as soon as the settings file is saved.

**[Haunting]** (custom ghost ships only)
- **RollShip** (default true): the ship rolls now and then.
- **RollDegreesPerSecond** (2), **RollSeconds** (20): speed and length of a roll.
- **RollMinInterval** (180), **RollMaxInterval** (480): wait between rolls, in seconds.
- **RollStartShare** (1): rolls happen while the share of nodes left is at or below this. 0.5 = only once half are destroyed.
- **RollFrequencyRamp** (3), **RollSpeedRamp** (5): with the last node left, rolls are this many times as frequent and as fast. 1 = no change.
- **LightFlicker** (true), **LightBlackout** (true): the two light hauntings.
- **LightMinInterval** (60), **LightMaxInterval** (180), **LightFrequencyRamp** (3): their timing, as for rolls.
- **LightRoomRadius** (12): how far around the chosen spot lights are affected, in meters.
- **FlickerSeconds** (4), **BlackoutMinSeconds** (10), **BlackoutMaxSeconds** (30): how long they last.
- **HelmetFlicker** (true), **HelmetFlickerRadius** (10): the helmet light stutters within this many meters of a node.
- **NodeRadiation** (true): nodes damage your health as radiation.
- **NodeRadiationDamage** (3): health lost per second right at a node, as a percentage of full health. Doses of several nodes add up.
- **NodeRadiationRadius** (6): how far a node's radiation reaches, in meters.
- **NodeRadiationFalloff** (1): 0 = the same dose everywhere inside, as the game's own radiation; 1 = falls evenly to nothing at the edge; 2 or more = strong only close to the node.
- **RemoveGrowthAfterLastNode** (true): the growth disappears with the last node.

**[Reactor]** (MCRN Corvette)
- **ReactorControl** (default true): the live reactor, "Live Reactor" in the options page. Off: the reactor is cold, with no core, no light and nothing to shut down.
- **BallSize** (2): diameter of the core in balance, in meters. It swells to twice this in each pulse.
- **PulseSeconds** (1.5): how long one beat of the core takes; steady whatever the balance.
- **RadiationRadius** (4), **RadiationDamage** (4): how far the radiation reaches from the core's surface, in meters, and the health lost per second right at the surface, as a percentage of full health.
- **HeatRadius** (0.5): coming this close to the core sets you on fire.
- **UnstableAt** (1.05): imbalance above which the plasma is unstable (level 2). One gap is 1; two side by side are 1.85.
- **PlayerDamage** (true): the core's radiation, its fire, a flashback, the donut flare and the detonation hurt you. Off: it never hurts you, though a detonation still throws you.
- **PlasmaInjectorReleaseTiming** (true): the handle lights, signs and timed pulls.
- **ModeBalance**, **ModeMemorize**, **ModeResonance** (all true): the shutdown modes a ship may pick from. **ResonanceOffset** (0.5): how far off the beat the other injectors' lights tick, in beats; smaller is harder. **ResonanceSpread** (0.12): how much the others' offsets differ. **ResonanceRingHint** (false): the screen rings the injector to release next.
- **Terminals** (empty), **ScreenDorsal** (+Z), **ScreenBrightness** (4), **ScreenPosition**, **ScreenRotation**, **ScreenSize** (for placing the screen): which nav terminals show the shutdown screen (their numbers from the log; empty: any two of the four on the engineering deck, at random per ship), which of the ship's axes is dorsal on the diagram, and how bright the screen is.
- **Haptics** (true): a controller rumbles with each pulse while you are near the core.
- **Sounds** (true): the core's hum, warning beep, pulse and shutdown sounds. **PulseSound**, **ShutdownSound**: the recordings played at each pulse's peak and when the last injector is off (same form as **[Sounds]**; empty = silent). **PulseSoundLead** (0.4): seconds the pulse sound starts before the core's peak; raise it if the sound trails the light. **SoundParameters** (`Velocity=100`): game sound parameters set on the reactor's sound source.
- **ShipDamage** (100): how hard the core hits the ship, in percent. At 100 the donut flare destroys the injectors, and the core detonates with twice the reactor's reach (200: four times). 0: the donut destroys nothing, nothing melts down and the core goes out without a blast.
- **Escalation** (true), **EscalateSeconds** (45): plasma left off balance goes up a level by itself every EscalateSeconds.
- **Meltdown** (true), **MeltdownAt** (2.4), **MeltdownSeconds** (5): level 3 starts at MeltdownAt; held that long, the donut flare comes, and with Meltdown on the game's meltdown follows.
- **Brightness** (10), **LightLumens** (30000), **BallDepth** (3): the stand-in core's glow (used only if the game's fire cannot load), the light the plasma casts, and where the core sits if the ship's reactor marker is missing.

**[Flight]**
- **FlightControl** (default true): sit in a command chair to fly the ship. Also in the options menu.
- **KeyHints** (true): the key hints while flying. Also **Control Hints** in Options > Controls.
- **SitDistance** (2.5), **SeatOffset**, **SeatYaw**: how close to a chair you sit down, and where and which way you sit.
- **DriveAcceleration** (12), **ThrusterAcceleration** (1), **TurnAcceleration** (10), **MaxTurnRate** (20), **MouseSensitivity** (1): how the ship flies.
- **CameraDistance** (0): how far the outside view starts; 0 = 1.3 times the ship's length.
- **AboardPull** (1): out of the seat, how strongly the drive's push pulls you toward the stern; 0 = no artificial gravity.
- **StandHeight** (1.6): how high above the deck the deck boots hold you, in meters.
- **ParkingSphere** (30): out of the seat, the ship parks no farther than this many km from the bay; 0 = always where it is.
- **OutsideViewFog** (false): the game's fog in the outside and nose views; through the bay it darkens the whole view.
- **FreeJacks** (true), **LightJackMass** (20): the bay's light jacks are let go, with this weight in tonnes, when the ship first moves. The Master Jack (the Hab) always stays put.
- **RequireWorkingShip** (true): the ship flies only with what it had when it spawned: no power, nothing works; reactor out, no main drive; each lost thruster, drive mount or RCS block takes its share. Off: every ship flies whatever its state.

**[Flight Controls]**
- One line per flight input, set in **Options > Controls > FLIGHT**: `key, second key, controller`, with the game's input names (`LeftControl`, `Q`, `LeftStickButton`, `DPadLeft`, `GenericBack`, `None`...). By hand, `|` between inputs makes alternatives and `+` makes inputs held together.
- **InvertFlight**, **InvertAim** (Game): On, Off, or Game (as the game's Invert Y). Also in Options > Controls.

**[Towing]** (the main ones; the rest are explained in the settings file)
- **Towing** (false): the FreePlay Combat Recovery checkbox. **ToggleKey** (T), **ToggleControllerButton** (DPadUp) flip it on the ship selection screen.
- **CareerTowing** (false): the job board's Combat Recovery checkbox (Open Shift, truck repaired). **CareerToggleControllerButton** (Action3, X) flips it; ToggleKey too.
- **ShipDistanceKm** (0): how far out the ship spawns; 0 works it out (past the village and the turrets' reach, plus up to 3.2 km at random).
- **KeepShipInBay** (false): the ship spawns in the bay instead, and the truck still waits above the Master Jack (for testing the truck).
- **TruckAboveJackMeters** (15): how high above the Master Jack the truck waits.
- **CutterRange** (80), **GrappleRange** (150), **GrappleLimitTonnes** (200), **TruckTonnes** (200), **GrappleDamping** (1.5): the truck's tools, weight and how fast a towed load settles.
- **SectionMinTonnes** (5): the smallest piece of the ship that gets its own marker.
- **Lights** (true), **HeadlightLumens**, **FloodlightLumens**: the truck's lights.

**[Weapons]** (the main ones; the rest are explained in the settings file)
- **PdcWarnSeconds** (4), **PdcOverheatSeconds** (6), **PdcOverheatCooldown** (6), **PdcCooldown** (2): a PDC's square flashes after this long firing without a break, it overheats at this long (0 = never) and is out this long; stopped while flashing, it cools this long.

- **PdcAimAssist** (true): an enemy turret inside the PDC reticle is the target.

**[DemoCharges]**
- **MagneticMineRepulsion** (Powered): "Magnetic Mine Repulsion" in the options page, where demo charges will not stay: aimed where neighbouring parts overlap the spot the charge shows red and is refused, and on curved or oddly shaped panels it comes loose and bounces off (as on the hand-built hulls of custom ships). **On**: as the game has it. **Off**: charges are never refused, and one the game cannot attach is held on its part and moves with it. **Powered**: as the game has it while the ship has main power (a power generator running, or on a ship without generators its reactor's electricity), off once it is lost. Parts the game makes uncuttable by charges stay uncuttable. Setup mode is not affected.

**[Weapons - Enemy]** (the main ones; the rest are explained in the settings file)
- **Turrets** (true), **FireOnPlayer** (false), **PlayerDamage** (true), **PlayerDamagePerRound** (4), **PartDamagePercent** (10), **HullHits** (10): the enemy turrets, whether they fire on you (your ship, and you in your suit with PlayerDamage), how much of your health a round takes, the share of a part's integrity a round takes, and how many rounds blow off a piece of hull.
- **ArmDistanceKm** (5), **SalvageAmbush** (true), **AmbushStartTurrets** (1), **AmbushTurrets** (4), **AmbushEscalateSeconds** (120), **AmbushDistance** (900): towing: how close you come to the ship to tow before they fire on it, and the hunt (the ship unmarked until its distress beacon, turrets waiting round it, more joining over time).
- **SignalHint** (true), **SignalErrorDegrees** (15): the faint signal shown during the hunt, and how far off it may point.
- **StationTurrets** (4), **StationStandoff** (40), **StationSpacing** (25), **PolarisTurrets** (8), **ShipTurrets** (1), **MinShipSize** (40): how many where, and how a station's diamond sits.
- **TrackingRange** (1800), **CloseRange** (800), **SuitCloseRange** (300), **ThreatSeconds** (10), **TorpedoDelay** (5): when they follow and when they fire.
- **ScatterMin** (1), **ScatterMax** (10), **ScatterSpeed** (40), **ShipTrackingLag** (0.7), **TorpedoTrackingLag** (0), **TurnRate** (25): how poorly they aim.
- **BurstSeconds** (4), **HoldSeconds** (8), **SafeZone** (true), **SafeRadius** (250): bursts, and the safe bubble round the bay.

**[Sounds]**
- **PlayerHit**, **PlayerGrunt**: the sounds when a round hits you in your suit.
- **WeaponSounds** (true), **WeaponVolume** (1): the weapon sounds, and how loud.
- **PdcShot**, **PdcBurst**, **PdcMotor**, **PdcEmpty**, **TorpedoEject**, **RailGunCharge**, **RailGunFire**, **RailGunReload**, **RailGunLoad**, **RailGunReady**, **RailGunNoSlugs**: the sound for each moment. Each is a list, separated by commas, of game sound event names, or of single recordings written `name:number` (add `:seconds` to cut one off, or to repeat it in the settings that run for as long as something lasts). Empty = silent.
- **Parameters**: game sound parameters set on the weapons' sound source (`name=value`). Some recordings are silent unless the parameter that drives their volume is up.
- **TorpedoQuiet** (true), **TorpedoQuietSeconds** (4), **TorpedoQuietRadius** (150), **TorpedoQuietEvents**: after a torpedo's blast, drop the game's sounds from around it for this long, the named game sound events wherever they play, and Control's announcement.

**[Space]**
- **ExtendedLimits** (true): room to fly: nothing is destroyed for straying from the work area while the ship is under way, the pilot has no speed cap, and the player's work-area warning is lifted and the background is kept right far from the bay.
- **WorkAreaRadiusMultiplier** (0): how far from the work areas things may go before the game warns, hurts or destroys; 1 = stock, 0 = no limit.
- **FixedPlanets** (true): far from the bay the planet, Moon and Sun keep their distance whichever way you fly.
- **FlatEarthMode** (false), **AnglePinning** (false), **TriggerDistance** (250): how the background cards are kept far from the bay.
- **SpaceDust** (false): the game's drifting specks and speed streaks.
- **DebugPrint** (false): extra lines in the log.

**[Drive]**
- **DrivePlume** (default false): a test burn of the plume without flying, at **TestThrottle** (0.25). In flight the plume follows the throttle.
- **Length** (75), **MouthDiameter** (0 = the bell's), **Spread** (1.4), **Brightness** (1), **Color**, **Turbulence** (0.6), **Sheath** (0.6), **Core** (4), **CoreDiameter** (3), **FlowSpeed** (300), **ShockDiamonds** (4), **Streak** (1), **LightLumens** (150000): the plume's look, each explained in the settings file.

**[Stations]**
- **Destructible** (default true): the small salvage stations around the work bay can be shot apart.
- **ExtraTargets** (the Polaris and the village ships): more scene objects that can be shot apart the same way, as scene paths separated by commas.
- **Health** (200), **PdcDamage** (2), **TorpedoDamage** (300), **TorpedoRadius** (40): how much a 50 m piece takes, and what each weapon does to it.
- **Loot** (true), **LootChance** (0.5), **LootMax** (3): wrecks spill collectibles, how often, and at most how many.
- **LootCopies** (true): spilled loot is copied from the collectibles on your ship (no limit). Off: your ship's own loose collectibles are moved out instead, each once.
- **ScannerMarkers** (true): spilled loot is marked on the HUD while the scanner is on its Objects screen.
- **CarveSize** (40), **ShatterCuts** (3), **DriftSpeed** (20): how much of the bay's frame breaks out per hit, how many cuts shatter a piece, and how fast pieces drift away.

**[Debug]**
- **QuickSit** (default false), **QuickSitKey** (F4): F4 puts you straight into the ship's nearest seat, every time, after the ship has loaded.
- **TestTools** (default false): for testing only. Shows how many nodes are left and the reactor's balance on screen. **KillHalfNodesKey** (F8) destroys half of the nodes; **ReactorRightKey** (F11) and **ReactorWrongKey** (Shift+F11) treat the best or the worst injector as disconnected.
- **PhysicsCostTestKey** (empty = off): for measuring, logs where the physics time goes over 5 seconds.

## For ship authors

To make a room slow to pressurize or decompress, set **Pressurization Time** and **Decompression Time** on its room container, in seconds. Values of about 5 or less make no difference, since the mod never makes a room faster than the game does.

## Notes

- Settings left in the settings file by earlier versions, other than the ones listed above, are no longer used and can be deleted.
- For Mars in the sky, your own menu and loading pictures, and music during a shift, see the Themes mod.

## Installation

1. Download the latest 64-bit (x64) version of BepInEx 5 (not 6 or above) from [github.com/BepInEx/BepInEx/releases](https://github.com/BepInEx/BepInEx/releases)
2. Extract into the same folder as Shipbreaker.exe
3. Run the game, load the main menu and quit
4. Extract the mod into `BepInEx\plugins\`, so you end up with `BepInEx\plugins\TheExpanse\me.kerballone.TheExpanse.dll`

## Support

Questions, bugs, or feedback? Join the Shipbreaker Discord: [discord.gg/shipbreakergame](https://discord.gg/shipbreakergame)
