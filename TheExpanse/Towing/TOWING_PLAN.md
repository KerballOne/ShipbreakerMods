# Towing: plan

Written 2026-11-30. TheExpanse, FreePlay only.

## Goal
Break large ships into pieces and tow them back to the bay with the Space Tow Truck (Beulah).

## Built so far (rounds 1-6, 2026-11-29)
| Part | File | State |
|---|---|---|
| FreePlay "Towing" checkbox, right of FreePlayPlus's Ghost Ship box (T / D-pad up) | `TowingToggleUI.cs` | tested: works |
| Ship spawns beside the forks, inside the safe zone | `TowSpawn.cs` | tested: works |
| BiggerBays: a ship outside the bay sizes the bay as if centered, jacks stay | `BiggerBays/BayReshaper.cs`, `JackMover.cs` | tested: works |
| Truck behind the Master Jack, walkable mesh collider, kinematic body | `TowTruck.cs` | tested: works |
| Seat inside the cab, sit from 8 m, flies with the normal flight controls | `TowTruck.cs`, `ShipSetup.cs` | tested: works |
| Setup mode on the truck: aim at it, Alt+1 RCS, Alt+2 drive, Alt+4 PDC | `ShipSetup.cs` | partly tested |
| Views: outside, nose, arms view (helmet view dropped) | `FlightCamera.cs` | arms view untested |
| Arms and legs cut out of the mesh, pivot at shoulders and hips | `TowArms.cs` | arms tested: work |
| Tools on the limbs: cutter on each arm, grapple gun (2x) on each leg | `TowTools.cs` | untested |
| Headlights and 6 x 3 belly floodlights, bay lamp housings | `TowLights.cs` | untested |
| Green TOW locator with distance on the HUD | `FlightHud.cs` | tested: works |
| Weapon wheel on the truck: HELM, CUTR, GRPL, PDC | `Weapons.cs`, `WeaponWheel.cs` | first iteration tested |
| Custom cutter beams (scalpel / saw) | `TowCutter.cs` | first iteration: to be replaced |
| Rope-model grapple and towing | `TowGrapple.cs` | first iteration: to be replaced |

## New direction
The truck is a full wrapper around the normal suit. It does not have tools of its own.

1. **Grapple:** the game's own grapple behavior, fired from the legs' grapple guns. No rope model.
2. **Cutting:** the game's own cutter, with the same effects, fired from the arms' cutters. The right arm uses scalpel mode and the left arm uses saw mode.
3. **Cut level:** lower the cut points on the towed ship to level 1. The truck's cutter then seems more powerful, and no demo charges are needed.
4. **Keep:** the truck, limbs, tool models, lights, views, HUD locator, checkbox, ship placement.
5. **Replace:** `TowCutter.cs` and `TowGrapple.cs`.

## Next steps
1. Read the decompiled game code for the suit's cutter and grapple (the `EquipmentController` tools). Find out how to fire them from a point and direction other than the player's camera, such as the arm and leg tool muzzles.
2. Find where a joint's or cut point's cut level is stored, and how to set it to 1 on the towed ship's parts when it spawns.
3. Prototype firing the real grapple from one leg muzzle.
4. Prototype the real cutter from one arm muzzle, scalpel then saw.
5. Remove the custom cutter and grapple once the real ones work.

## Findings from the game code (step 1, 2026-11-30)
- **Cut level** is `CuttingTargetable.PowerRating`, read from a `CuttingTargetableAsset` that is shared by every part of the same type. A cut works when the cutter's power rating is at least the part's. To lower the towed ship only: clone each asset its parts use, set `m_PowerRating` to 1, and swap the clone into those parts' `CuttingTargetable` (both by reflection). Parts flagged as cuttable by demo charge only (`CuttableBy`) would stay that way unless their flags are changed too.
- **Cutters:** the scalpel (`ScalpelController`) and the saw (`CuttingController`, mode "Cutter") both aim from the main camera: `LynxCameraController.MainCameraTransform`, or `ScreenPointToRay` across the cut line. Both read the `CutterFire` input. One `CuttingToolController` holds one mode at a time, with a single shared state and heat.
- **Grapple:** `GrapplingHook` aims through an ECS screen raycast (`GrappleRaycastSystem`) from the camera, then joins a `LaserRope` between the player's rigidbody and the hooked body. The rope pulls both by their mass ratio.
- **Wrapper approach:** while the truck is in a tool mode, put the main camera at the tool's muzzle for the duration of that tool's own update, the same way `FlightCamera` already does for the HUD markers. Feed its fire input from the truck's triggers, and keep the suit tool equipped while seated.
- **Risks to prototype:**
  - **Cutter effects:** the cutters' effects may come from the suit's own cutter model, not the truck's arm.
  - **Two cutters at once:** firing both arms together may not work, because one tool holds one mode.
  - **Rope pull:** the rope pulls the suit's body, which is held in the seat. That pull has to be passed on to the truck.

## Status (2026-11-30, second pass)
- **Grapple:** done and confirmed in game ("moves as expected"). It's the suit's own `GrapplingHook`, and these are the changes made while seated in the truck:
  - **Aim:** the beam's raycast is cast from the leg grapplers.
  - **Beam start:** the beam is drawn from the left leg's grapple gun. A copy from the right leg is drawn only.
  - **Weight:** the mass split uses the truck's 400 t. The beam's mass range goes up to 2,000 t.
  - **Weight cutoff:** the game's kinematic mass threshold goes up to 2,000 t. The towed ship's bodies under that are made free.
  - **Holding:** it holds until Grapple Release (LB / B), and it isn't let go when the load goes off screen.
  - **Strength:** a load heavier than the suit's heaviest gets an extra push at its center of mass. That makes it respond like that heaviest stock object.
  - **Safety:** a load faster than 300 m/s is let go and stopped.
- **Cutters:** built, not yet confirmed in game. They're the suit's own cutter, run twice a frame. The scalpel works from the right arm on RT, and the saw works from the left arm on LT, with Rotate on D-pad right / G.
- **Cut level:** level 1 on the towed ship while seated, and demo-charge-only parts take the cutters.
- **Ship placement:** the ship spawns just ahead of the truck's nose, between the forks.
- **Controls:** Change View is on V / RB for all ships. On the wheel, HELM is at the bottom. The truck's wheel layout matches the suit's.

## Settled decisions
- **Cutter buttons:** right arm scalpel on RT or left mouse, left arm saw on LT or right mouse.
- **Grapple:** release with X or F. While in grapple mode, X does not stand up.
- **Weight limit:** 2,000 t for now.
- **Legs:** they hold their position until something is grappled, then hang toward the load.
- **Arms:** they point at the aim cursor in cutter mode and fold away otherwise.

## Open questions
- **Load limit:** does the 2,000 t limit still apply with the game's grapple, and how?
- **Whole ship:** can the game's grapple move a ship it holds fixed, like the whole Wombat, or only loose pieces?
