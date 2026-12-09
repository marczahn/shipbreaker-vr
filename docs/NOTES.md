# Development notes

Findings about the game and decisions made while building the mod. Newest sections at the bottom.

## Game
- Hardspace: Shipbreaker 1.3.0.1263554, Unity 2020.3.35f1, Mono, HDRP 10.x
- Game logic lives in `BBI.Unity.Game.dll` (`Assembly-CSharp` is nearly empty)
- Input: InControl (`GameplayActions`, `LynxControls`)
- Camera: `LynxCameraController` (static `MainCamera`, `ScreenCenter`, `ScreenWidth/Height`), driven by Cinemachine
- Test setup: Meta Quest via Virtual Desktop (VDXR OpenXR runtime)

## XR bootstrapping
- The game ships without XR. OpenXR 1.2.8 + XR Management 4.2.1 are loaded at runtime: the XR settings come from an
  AssetBundle (`xrmanager`) built by the Unity helper project, the managed DLLs sit next to the plugin, and the native
  `UnityOpenXR.dll`/`openxr_loader.dll` plus `UnitySubsystemsManifest.json` go into `Shipbreaker_Data`.
- Single Pass Instanced shows only a distorted left eye (the game's shaders lack the stereo variants), so
  `OpenXRSettings.renderMode` is forced to MultiPass before the loader initializes.
- Patching an HDRP type by name with `[HarmonyPatch("Type", "Method")]` threw a `TypeLoadException` that aborted
  `PatchAll`; patches now use `TargetMethod()` + `AccessTools.TypeByName` and are applied class by class in a try/catch.
- A missing or broken AssetBundle used to throw from `VrXr.LoadSettings` on every F3. Now the first try logs
  `VR cannot start: ...` as an error with a hint to reinstall, and later F3 presses repeat it as a warning (the bundle
  cannot be loaded a second time in one game session anyway).
- The runtime can end the session on its own (Virtual Desktop closed, the link to the headset lost). OpenXR 1.2.8's
  `OpenXRRestarter` then stops the loader and either restarts it (session loss) or calls `Application.Quit` (the runtime
  exits) unless its `ShouldCancelQuit` returns false. `VrXr.Watch` (every frame) follows the loader: gone for 3 s, VR
  counts as stopped and the flat view comes back (`VR session ended by the runtime ...`); back after a restart, VR
  counts as running again (`VR session restarted by the runtime ...`). `ShouldCancelQuit` is set to return false, so the
  game keeps running instead of quitting. Not yet seen in the headset.

## Tool aiming
All tools raycast through `LynxCameraController.MainCamera.ScreenPointToRay(...)`:
`CuttingController` (595, 602, 621), `TetherController` (991), `Scanner` (237).
With XR enabled, `LynxCameraController.UpdateScreenDimensions` takes the eye texture size (e.g. 2688x2880) as
`ScreenWidth/ScreenCenter`, while the rays go through the flat camera (e.g. 2560x1440), so the cutter fired upwards.
`ScreenSizePatch` always uses the flat camera's pixel size.

### Aiming with the hand (`VrAim`, config `Steuerung/ZielenMitHand`)
Besides `ScreenPointToRay`, the tools use `MainCameraTransform.position/forward` (tether, grapple throw, magnet, demo
charge placement, throwing, the cutter's single ray and cut distance), `WorldToViewportPoint`/`WorldToScreenPoint`
(tether and grapple pick the hit closest to the screen center), and `RaycastSystem.OnUpdate` passes the camera's
matrices into jobs (`PrepareScreenDualRaycastCommandsJob`, `ScoreRaycastHits`); its subclasses feed grabbing,
interacting, the grapple and the "entity of interest".
- A disabled camera (`ShipbreakerVR Aim`, never renders, `stereoTargetEye` None) sits on the aim pose of the controller
  that holds the tool (`VrToolInput.ToolNode`, the right one unless the left one drew the tool; `PointerPosition`/
  `PointerRotation`, grip pose as fallback) in the rig's space, with the main camera's field of
  view, rect, aspect and clip planes, so screen points map to the same angles as from the eye.
- `AimPatch` is a transpiler over every method of `CuttingController`, `CuttingFXController`, `ScalpelController`,
  `ScalpelFXController`, `ScalpelTarget`, `TetherController`, `GrapplingHook`, `MagnetController`, `Scanner`,
  `ThrowController`, `DemoChargeController` and `RaycastSystem` (and
  nested types) that calls `get_MainCamera` or `get_MainCameraTransform`; the calls go to `VrAim.Camera` /
  `VrAim.CameraTransform`, which return the aim camera only in gameplay with VR, the option on, the controller
  tracked and a tool drawn (`VrAim.Aiming`; `HandGrab.CurrentEquipmentType` of the game's right hand, which the scanner
  sets too). With an empty hand they return the main camera: interacting (A), tethers and the hand's grab rays aim at
  the middle of the view as in the flat game, where the game's center dot shows again. At first the empty hand aimed
  too, with a laser; Marc wanted the laser only with a tool and the dot back otherwise, and a dot that marks the head
  while the hand aims would mislead. `PushOff` keeps the head: it moves the body.
- `CuttingFXController.StartCutLine` places the beam ends at `this.transform.position + aimRay.direction *
  LastMinCutLength`, and `LastMinCutLength` is now measured from the hand; `this.transform` there is redirected to the
  aim camera too. The beam itself still starts at `m_CutOriginTransform` on the tool model in front of the head. The
  beam's line colliders (`m_CuttingBeamColliderA/B`) may take part in the cut, so the ends matter.
- The cut pattern is defined in screen space around `ScreenCenter`, so rolling the hand rolls the cut line. The rail
  (`CuttingFXController.UpdateToolRotation`, `LookRotation(forward, CutRotation)` in the model's local space) rolls
  along now that the model is in the hand. Before that, with the model in front of the head, `CutRotation` there went
  through a conversion to the hand's cut direction as seen from the head; with the model in the hand that turned the
  rail twice and was removed.
- `VrStingerDots`: three dots circle the Stinger's end point while `ScalpelController.Target.Part` is set, so within its `Range`.
- `VrGrappleMarks` (Raik, 2026-12-03): four small triangles around the grapple's laser dot while it points at a part
  fixed to something larger that the grapple can tear off (a fuel tank on a ship's wall); on anything else the laser is
  as it was. First what the grapple can take at all, as its reticle checks (`GrappleCrosshairController.Update`): the
  collider's layer in its `HookableLayerMask` (read from the reticle, `VrCrosshair.HookableMask`), within
  `GrapplingHook.MaxDistance` from the laser's start; only in the grapple mode, not in the tether mode, not while the
  grapple holds something. Then, as the grapple checks when it pulls or pushes: the collider's `StructurePart` has a
  `BreakableJointComponent` breakable by `GrappleThrow` (`StructureHelpers.TryGetBreakableJointComponent`) whose
  `GetMassOfBreakable` is not above `MaxMass`; asked again for another collider or every 0.25 s, log "Grapple marks:".
  First (same day) they showed on anything the grapple could take and faced the eye; Raik: only on what can be torn off,
  and "projected" like the other pointers. So they lie flat on the surface (4 mm above it, as the Stinger's dots), on
  the diagonals of the grapple's up and right laid onto it (45 degrees as the hand holds it), point at the dot and pulse
  in two pictures (4 a second), keeping their size to the dot: 3.6 and 2.75 dot radii out, 2.1 dot radii big (Raik,
  2026-12-04, after the headset test: first 15 to 20 percent larger, 3.05/2.2/1.05, then twice that, "clearer", the
  tips as near the dot as before; at first 2.6, 1.9 and 0.9).
- The Stinger (`CutterMode.Scalpel`) is a separate controller: `ScalpelController` (polls `CutterFire`, raycasts along
  `MainCameraTransform`), `ScalpelFXController` and `ScalpelTarget`. They are in both patch lists; without them the
  Stinger ignored the trigger while the Splitsaw worked.
- Thrown demo charges: `DemoChargeController.ThrowDemoCharge` spawns the charge at `ThrowOffset` (a transform in front
  of the head), and `DemoChargeAsset.SetComponentData` gives it `InitDemoChargeVelocity.Direction` = the local player's
  `Transform.forward`, the body, not the head, which is why they flew only roughly where one looked. With hand aiming
  `ThrowOffset` becomes a point 0.2 m in front of the hand and the direction the hand's forward. Placed charges are
  jointed and drop the velocity component, so the direction does not matter for them.
- Pointer, only with a tool drawn (`VrAim.Aiming`): a cyan laser (2 mm, fading slightly) from the muzzle to the first
  hit of a plain raycast (default layers minus layers whose name contains "Player", "UI" and our pass layer), 5 m long
  without a hit. Drawn with `UI/Default` in our after-post-process pass (`VrUiPass`) per eye, under the UI. Since issue #39 the
  lasers are tested against the camera's depth buffer (`ZTest LessEqual`, depth bound with the color buffer), so the
  tool in the hand hides the part of the laser behind it; the tether mode's ring, the traced tether and the placing line
  stay drawn over everything, because they lie on or along surfaces and would flicker in them. Log `Aim laser depth
  tested: depth buffer WxH, color WxH` once per session.
  Later Marc asked for a bright dot where the grapple's or cutter's laser hits after all: a disc facing the eye (glow
  in the laser's color fading out, white core). At first it kept its size on screen (radius 0.6 % of the distance);
  Marc found it too big and wanted it to shrink with distance like a real laser dot, so now it has a size in the world
  (radius 6 mm, core 2 mm, times the world scale), at least 0.12 % / 0.05 % of the distance so it stays visible, drawn 3 % of the way towards
  the eye and depth tested, so the surface does not cut into it but the tool in the hand hides it. On the Splitsaw,
  dots like the laser's (first 0.35 %, then 0.2 % of the distance; Marc wanted them finer, then like the grapple's) mark the line it will cut, three times as dense
  as the game's points: each stretch between two neighboring points of which one is Valid is sampled three times, and
  a sample gets a dot where it meets a part in the cutter's targets (`mTargetBuffer`). A first version only filled in
  between two Valid points on the same part, which left small parts with a single game point as before. Log
  `Splitsaw line: N edge points of the game, V on the P part(s) the cut reaches, D dots` the first time there are dots, and in the F8 dump. The game has 50 edge points across the screen width. Based on the game's own edge detection points
  (`CuttingController.EdgeDetectionPoints`, screen points across the whole screen width along the cut direction,
  refreshed in `TryGetCutLineTargetables` while anything is targetable, `State == Valid` where the ray meets a part on
  the cut line within 3x the cut range). They are in the screen space of the camera the cutter aimed through
  (`VrAim.CameraFor`), turned onto the laser's latest pose and cast again with the cutter's `RaycastLayerMask`. Only
  shown while `AnyValidTargetables`, since the points keep their old states otherwise.
  The grapple's B no longer places or recalls tethers in the grappling mode (Marc: that belongs to the tether mode);
  it switches the mode however long it is held. B held on the other tools still does. The first version was a 4 mm cyan beam that faded out; Marc wanted something more like a laser pointer. For a
  while it took the color the game gives the tool's reticle (`GrappleCrosshairController.CrosshairIcon`, lerped to
  `HookableInRange`, `HookableOutOfRange`, `NotHookableColor`, `NothingColor`; the cutter's
  `CuttingUIController.m_AimedCenterReticleIcon`; the Stinger's `m_ScalpelReticle`; grapple `#FFC300`, Stinger
  `#DBB332` fading to grey), first the whole laser, which Marc took for the old beam, then only a dot of about 0.5
  degrees with a white core on the hit. Marc did not want the dots either, so the laser is plain now. For the grapple's
  color, `GrappleCrosshairController.Update` had to judge its target from the hand (its own camera field
  `PlayerCamera`, which `AimPatch` does not reach, swapped by a transpiler); that went with the color. The grapple's
  own in-world reticle (`GrapplingHook.m_ReticleObject`, placed by `HandleAimingReticle` on the closest grapple point
  and scaled with distance) stays: it is in the world, and its point comes from the hand.
- The grapple's target display (`VrGrappleReticle`, 0.34.1, `Steuerung/ZielanzeigeGreifer`, on by default): the
  grapple's crosshair of the flat game is shown at the laser's point instead of hidden. `GrappleCrosshairController.Update`
  judges from the hand again (its `PlayerCamera` loads swapped for `VrGrappleReticle.ViewFrom`, the grapple's
  `VrAim.CameraFor`; transpiler "Grapple reticle", 3 loads), so distance, colors and the lock sound follow the hand.
  `UpdateCrosshair` is held in the middle of the HUD (postfix: icon and denied image put on the canvas rect's world center; a first try handed the game the HUD camera's pixel center as its screen point, which put the icon far off the HUD and drew nothing); the snap target
  shows the grapple's world marker, and `m_GrappleSnapImage` stays hidden. In `VrCrosshair.LateUpdate` a fixed box of 0.1 of the HUD's height each way around the canvas's middle is taken (the graphics' own rectangles were no help: the first measure was half the visor across and up, then the icon came out at no size at all; and the triangles the game shows around a part it can tear off sit in the middle too, put there through the hand's aim camera, and stayed behind); two seconds in, what is drawn in the box is logged once (`Grapple target display: HUD ...`); `VrUi.Draw` draws the visor
  as four bands around it and that part of the HUD texture once more around the laser's point (`VrAim.TryGetGrappleBeam`),
  at the visor's angular size, cut at the visor's edges. Depth per eye: the head's direction to the point plus the eye's
  offset times the diopters, 1/d up to `ZielanzeigeTiefeNah` (5 m), SmoothStep to 0 at `ZielanzeigeTiefeFern` (10 m),
  gliding with a 0.05 s time constant; with nothing hit (aimed into the sky) the copy is not drawn, it looked odd off the laser's end. The first draw logs `Grapple target display drawn at the
  laser's point`.
- The game's crosshair (`VrCrosshair`): while a tool aims from the hand (`VrAim.Aiming`), the reticles in the middle of
  the view mark where the head looks, which that tool does not use. Hidden through `CanvasRenderer.SetAlpha(0)` (the
  game never touches that alpha, so its own enabling and coloring go on): the center dot (`CentreDotUIController`, which the game only switches off for
  the tool menu), the grapple's icon, grips, denied image, center dot, snap image, thrust indicators and distance text
  (`GrappleCrosshairController`), the cutter's center reticle, cooldown ring, cut lines (`mCutLines`, created as needed,
  so the list is collected every second, and at once when it grows: Raik 2026-12-08 saw a new one for up to a second as dots between the Splitsaw's arms, jumping with the HUD) and edge points, and the Stinger's reticle (`CuttingUIController`). The cut
  warnings stay. Also the scanner's center dot (`ScannerUIController.m_CenterDot`, enabled while the scanner is
  active). Marc still saw a dot in the middle of the HUD, and the log said `center dot missing`: no
  `CentreDotUIController` was found. Since the log did not tell what draws it, `VrCrosshair.Scan` looks for it: 2, 5,
  10, 30, 60 and 120 s after a HUD appears, every enabled, visible `Graphic` on a screen-space canvas whose rectangle's
  center lies within 2 % of the canvas height of the canvas's center and which is at most 6 % of the height in both
  directions is hidden too, logged as `Crosshair: search N for graphics in the middle of the view: '<path>' (<type>)`.
  Back to alpha 1 with an empty hand or hand aiming off. Log `Crosshair hidden while aiming with the hand: N
  graphic(s): ...` once.
- The cutter's angle: the Splitsaw cuts along `CuttingController.mCutRotation` in the aim camera's screen space,
  `Vector2.right` (horizontal, the default, `mHorizontalCutNext = true`) or `Vector2.up`, switched by `CutterAltFire`
  (right mouse button) and, with `AutoAlternate`, after every cut. The part at the front of the model that shows it is
  `CuttingFXController.m_CuttingRail` (and `m_CuttingRailReticles`, `m_CuttingRailShadow`), turned in
  `UpdateToolRotation` to `LookRotation(forward, CutRotation)`: crosswise for horizontal cuts. Marc asked for the rail
  lengthwise, but kept it as it is once it was clear that only switching the cut to vertical would keep the rail
  telling the truth. Now A (X in the left hand) on the cutter presses `CutterAltFire` (`VrToolInput`, `Action.Angle`),
  so the cut and the rail switch together; the line still turns with the wrist on top of that. That A no longer
  interacts or throws (nothing to throw on the cutter); the other hand's A or X interacts as before. The Stinger does
  not poll `CutterAltFire`, so A does nothing there.
- Tool buttons (`VrToolInput`, only while hand aiming is active): all on the controller of the hand that holds the tool
  (the right one by default; on the left X stands for A and Y for B), the right stick stays with turning. Trigger =
  `GrappleFire`/`CutterFire`/`DemoChargeFire`; A = `Interact`, or `Throw` if the trigger was held when A went down (the
  grapple charges while `Throw` is held and throws on release); B with the trigger held = `RetractionModifier` (reel in;
  the game only knows reeling in at a fixed speed, there is no reeling out; the rope pulls only while B is held: Raik, 2026-11-27, grappled
  to the station's wall he went on speeding up with B let go, and at times pressed long for nothing. The game shortens
  `LaserRope.mTotalLength` by its retract speed while reeling and pulls with a spring whenever the ends are farther apart
  (`GetPositionForceInfo`); reeled faster than one moves, the length runs ahead, so after letting go it pulls on, and
  pressed again nothing pulls until the length is below how far one is. `VrToolInput.ReelLength` sets the length to the
  ends' distance when reeling stops (if shorter) and starts (if longer, at least 0.5 m); `ReelStart` reels while B is
  held with the rope fixed, as the game reads the press only as an edge after the rope is fixed); B tap = `ToolMode` (sent on release); B
  held 0.4 s = `PlaceTether` held until B is released (the tether runs from where the hand points at the start to where
  it points at the release), or one `RecallTethers` press if the hand points at nothing. On the grapple B tap switches
  the mod's own tether mode instead (`VrTetherMode`, Marc's wish, like the cutter's mode switch): there the trigger
  sends `PlaceTether` instead of `GrappleFire` (decided at the press, only if the hand points at something), A does not
  throw, B does not reel, A held recalls, and B only switches back (any length, so a slow tap never recalls). The game's grapple has modes of its own (`GunController`,
  `GunMode` Grapple/Magnet, `CycleGunMode` on `ToolMode`, only through the modes in `m_AvailableGunModes`); the
  magnet (`MagnetController`, fixed magnets that hold parts on springs) seems unreleased. B tap no longer sends
  `ToolMode` to the grapple; the first switch logs whether the game's grapple has more than one mode. The mode shows as
  an orange laser, a ring where it hits and a line from the tether's start while the trigger is held (`VrAim`), and
  one buzz back to grappling, two into the tether mode. In the tether mode A lets go of the tether the laser points at
  (the active tether whose straight line from start to end passes closest to the laser, within about 3°; traced in
  orange meanwhile), on release of a tap: `Tether.DespawnRope`, which recalling calls for each tether (`TetherController.TryDespawnTether`)
  and which removes it from `mActiveTethers` through `OnTetherDespawned`. Pointing at no tether, A interacts. (Until pause and centering
  moved to the stick presses, a button counted only without its twin on the other controller.) The throwing gesture was considered and dropped: an
  accidental throw would look like a bug. The stick press was dropped too: it is imprecise and wears out.
- The game polls actions through `LynxControlExtensions.GetInputWasPressed/IsPressed/IsHolding/WasReleased`, which
  Mono inlines; `ToolInputPatch` redirects those calls in the tool classes (grapple, tether, magnet, cutter, demo charge,
  scanner, interaction, throw, hand grab) to versions that OR in the virtual presses. Earlier the trigger went through
  the InControl gamepad (right trigger), but several tool actions share gamepad bindings (tether and reel are both the
  left trigger), so the presses go straight to the actions now. `CuttingToolController` also reacts to input events for
  `CutterFire`/`ToolMode` (animations, prompts); virtual presses post none.
- F8 logs the aim state, what the beam hits and the parent chain of the cutter model (`CuttingFXController.m_CuttingTool`)
  for moving the tool models into the hand later.
- Tool models (`VrToolModels`): every equipped tool is parented to the right hand's equipment point
  (`HandGrab.EquipmentGeoTransform`, `Right Hand Equipment Point < Right Hand Targets < GrabController <
  EquipmentController < Player`, so on the body, not the camera; returned by
  `GrabController.GetHandPositionTransformAndSetEquipment`); unequipped tools go to rest points. The grapple
  (`PRFB_GrappleGun`) and the cutter (`CuttingTool`) are models on it, demo charges and scanner have none. The game's
  hand (`HandGrab.m_HandTarget`, `rig_RHand_Target`) lerps to the tool's grip
  (`m_EquipmentHandTargetTransforms[equipment]`, `RHandTarget` inside the model), but nothing moves the arm there: for
  every tool but demo charges `HandGrab` enters `Equipped` with the same parameters as a grab (`xPrepGrab` trigger,
  `xGrab` on), so the animation alone has to close the hand around the model at the point. The point rests at local
  rotation (358, 350, 0), i.e. turned 10° to the left so the barrels converge on the screen center: the barrels run
  along the point's forward. In `Application.onBeforeRender`, after the rig has moved (`VrCamera.FollowGameCamera`), the
  point gets the aim pose's rotation turned by the tool's fit, and a position relative to the wrist of the game's hand
  (8 cm behind the grip pose, where `VrHands` puts it), both set per tool and hand (`VrToolFit`, config section
  `Justierung`: `GreifhakenRechts`, `GreifhakenLinks`, `CutterRechts`, `CutterLinks`, each `"x y z / pitch yaw roll"`
  in cm and degrees, x right, y up, z forward in the aim pose's axes). The first placement put the grip target on the
  grip pose, but the grip target lies about 0.5 m from the hand (grapple: (-0.2, -0.5, 0.2) m in point space, muzzle at
  (0, 0.2, 0.7)), and Marc saw the tools well above the hands. The second measured the flat game's hold once per tool (a
  second after the right hand held it closed: the animated wrist and the hand's directions relative to the point at
  rest, mirrored for the left hand) and turned the hand to match; Marc found the tools off in both hands, each
  differently. The measured wrist positions (grapple (-0.25, -0.30, 0.34) m, i.e. the point at (25, 30, -34) cm from the
  wrist) were the starting values of the fit. Marc set the fit in the headset, and his values were the defaults (grapple
  right `-6.5 12.1 -20.7 / 5.9 1.1 8.6`, left `3.7 10.0 -23.2 / 4.9 -0.3 -1.6`; cutter right `1.6 -4.6 -0.5 / 7.0 5.2
  10.8`, left `2.8 -4.9 1.9 / 6.5 6.2 -6.7`) until Raik asked for his own fit as the mod's standard (2026-11-17, branch
  `idea/werkzeug-leine`: grapple right `-1.3 6.0 -19.1 / 2.0 -3.9 7.0`, left `-3.4 10.0 -17.5 / 10.6 10.8 -4.5`; cutter
  right `-3.2 -4.5 20.5 / -10.0 -8.2 4.3`, left `4.7 -4.9 18.6 / -9.4 12.0 -5.0`). A config that already holds the
  entries keeps its values: BepInEx writes the defaults into the file. Meant as temporary, the option stays at his wish, so anyone can fit the
  tools to their own hands: with `WerkzeugeJustieren` (VR tab, "Fit tools in the hand"), the grip of the other hand grabs the tool in the hand (press
  above 0.5, release below 0.4) and moves it rigidly with that controller; letting go writes the entry (log `Tool fit:
  <key> grabbed with the <hand> hand` and `Tool fit: <key> = ...`). Meanwhile that grip does not draw from the belt.
  The first version kept the point's rest angle to the eye, which
  left the barrels 10° off the beam. Its rest local pose is restored when hand aiming is inactive and on unload. The
  tools' shadow copies (`m_...Shadow`, `ShadowActivePoint`) stay where they were. The log line `Tool in hand: <tool>;
  equipment point ...` shows the hierarchy, offsets and muzzle once per tool (and cutter mode).
- Demo charges have no model on the equipment point: the game's right hand holds them (and later the detonator), driven
  by its animator (`DemoChargeController.m_HandAnimatorController`, triggers like `DemoChargeEquipParameter`) and
  Animation Rigging IK towards `HandGrab.m_HandTarget` (`rig_RHand_Target`). Moving that target in a postfix on
  `HandGrab.UpdateHandTarget` had no visible effect (the log confirmed the postfix ran). Now `VrToolModels.PoseArm`
  bends the arm after the animation, from `VrCamera.LateUpdate` (after Animation Rigging, before skinning;
  `onBeforeRender` would be too late for skinned meshes): the bones come from the `TwoBoneIKConstraint` whose target is
  `rig_RHand_Target` (read by reflection from the field `m_Data`: `RigConstraint.data` returns by reference, which
  reflection cannot call; the first try threw there and never bent anything), or else the humanoid bones of the player's
  animator. The player has no Animation Rigging constraints: the humanoid fallback found `rig_right_shoulder` >
  `rig_right_elbow` > `rig_right_hand` on `unit_player`, and the detonator (`PRF_Tool_ExplosiveChargeDetonator`) is a
  child of `rig_right_hand`. A charge put away with the grip stayed in the animated hand: the game leaves the charge
  state only by drawing another tool (its grab animation takes over), and the animator's stow triggers
  (`AnimationParameters.DemoChargeStowParameter`/`DetonatorStowParameter`) are never fired by the game's code. The mod
  fires the matching one when the right hand goes from demo charge to nothing (log `Tool in hand: demo charge put away`)
  and resets them when the charge is drawn again. Stopping the arm pose at once showed the charge for a moment at the
  flat game's spot at the right, where the stow animation starts; now the charge's renderers on the hand bone are
  disabled at once and the arm blends from the controller into the animation over 0.35 s. The charge hangs on the hand
  bone from the start, too, where the flat game keeps the hand out of view. Marc saw the demo charge active on every
  fresh start, while the log showed the grapple as the starting tool, put away at once; presumably he saw the charge in
  the hand that follows its controller. So the charge's renderers (those under an object named `*Charge*`, i.e.
  `SM_Props_Demo_Charge` and `PRF_Tool_ExplosiveChargeDetonator`) stay disabled whenever hand aiming is active and the
  charge is not held (log `hid N renderer(s) on the hand`), and come back when it is drawn. That still left the charge
  in the right hand at the start: when they were first hidden no piece was enabled yet (`hid 0 renderer(s)`), and the
  game enabled the charge later. Now the pieces are collected once, inactive ones included (log `charge pieces on the
  hand: ...`), and checked every frame while hidden. A two-bone solve puts the
  wrist 8 cm behind the grip pose, and the hand keeps the animation's angle to the game camera. The rig only follows the
  game camera in `onBeforeRender`, so the hand is placed relative to the rig shifted by the game camera's movement
  since. The log line `Tool in hand: game arm ...` lists all rig constraints, and `Tool in hand: demo charge; wrist ...`
  whether the detonator hangs on the hand. The equip log of the other tools is written a second after drawing, since the
  models used to slide in from their rest points (the first frame showed offsets over a meter): `EquipCurrentMode` /
  `EquipGun` parent the model to the equipment point keeping its world pose, and `CuttingFXController` /
  `GunController` spring its local pose to zero. With the point on the controller, the cutter came flying from in
  front of the body although the hand had taken it over the shoulder, so `ToolDrawPatch` sets the model's local pose
  to zero right after equipping (log `Tool in hand: '<model>' drawn straight into the hand (<distance> m from it)`).
- Aiming from the muzzle: the aim camera (and the beam) sits on the muzzle of the tool in the hand, pointing along the
  aim pose turned by the tool's fit, i.e. along the barrel: grapple `GrapplingHook.m_GrapplingGunBarrel`, Splitsaw `CuttingFXController.m_CutOriginTransform` +
  `m_CutOriginOffset`, Stinger `ScalpelFXController.m_CutOriginTransform` + `m_CutOriginOffset`. The muzzle's offset to
  the point is measured in `Place` and applied to the current hand pose in `VrAim` (which runs in the game's update,
  before `Place`). Without a tool model the aim stays on the hand's aim pose.
- `Steuerung/SchwereTeileSchieben` (`BracedPush`, "Extended world physics" in the Physics tab): braced on something fixed, the other hand pushes parts of 30 kg to 5 t with up to 250 N, also those above the grab mass range. Off by default. With both hands on two parts above that range (none of them fixed), they push each other apart: each hand's force goes to its part and back onto the body. Held without a brace, a part above the grab range up to 5 t moves with the hands like a lighter one (`Hand.Heavy`), so a push or throw is shared. The body counts as 100 kg in pulls and pushes (`ExtendedBodyMass`; the rigidbody keeps the game's 50 kg).
- Held parts that move (`VrClimb.Separate`): body and part ignore each other's collisions while held and until they are 45 cm apart or 3 s after letting go (`clearing`, `FirmClearTime`). Drawn in, `HoldOff` stops their closing 4 cm short by equal and opposite impulses shared by their masses (15 % bounce from 0.4 m/s on). Before, a 56 kg crate stopped by a wall was run into by the body and the physics engine threw the body off with some 900 kg m/s in a second. A part that moves is pulled over 0.15 s (`PartPullTime`) at half the correction per step (`PartRelax`), worked out twice per step from the velocities the first pass left (`PullPasses`, the part's changed at once by `Kick`), and its turning dies down over 0.3 s with at most 150 N m (`CalmSpin`, `CalmTorque`): closed in one step from the same velocities, hand tremor and two hands on one crate made some 1800 kg m/s go back and forth in a second. A part pushed while braced is kept off the body too, the braced body not giving way, and its push loses the part towards the body once there (`Push`, `NearBody`). After the 3 s a part let go stays apart from the body while it still reaches into its sphere (`InBody`). Switching world physics while holding a heavy part applies at once (`Rethink`); climbing along a heavy part that moves keeps the gain near the head (`PullPoint`).
- `Steuerung/ErweiterteWerkzeugphysik` (`ToolPhysics`, "Extended tool physics", off by default) switches on `VrToolCollide` and `VrToolWeight` (see Steadier tools). Since 0.31.0 it also lets tools and demo charges stay afloat when let go (`VrLooseTools.On`, `VrChargeByHand.Floats`).
- Tools let go (`VrLooseTools`, 0.31.0): the cutter, the grapple and the charges' detonator stay afloat as a rigidbody with the shape of the model (`VrToolShape`, `ToolPieces`), tied to the hip by a line (`VrToolLine`, `ToolLine`). The game knows no tool lying about: its model hangs on the tool's rest point, which follows the floating body. The detonator is a prop on the hand to the game (`PRF_Tool_ExplosiveChargeDetonator`), so its body carries copies of the prop's meshes, letting go is told from the grip opening, and `VrBeltGrapple.HangDetonator` shows a copy at the hip. Config `Experimente/WerkzeugeLoslassen`, `LeinenLaenge`, `GriffstelleGreifhaken|Cutter|Zuender` (where the hand holds the tool on its model, measured while held).
- Demo charges by hand (`VrChargeByHand`, `VrChargeDisarm`, `VrChargeCount`, 0.31.0): `Steuerung/Sprengsatzplatzierung` = `Manuell` takes a charge from the stock as the game's own floating charge (`InstantiateDemoCharge`, count minus one) into the hand, held as any loose part (`VrClimb.HoldOn`); let go with its back within 20 cm of a wall it is put on (`JointStructureParts` to the part hit). `Automatisch` keeps the game's tool. Taking one off a wall runs the game's ring (`GolfSwingController`) from the hand that holds it. Places: charges behind the lower back (`VrToolBelt.LowerBack`), detonator at the hip opposite the tools' (`ChargeBox`), mirrored by `Steuerung/Haendigkeit`. The hold a charge comes into the hand with is `Justierung/SprengsatzHaltung` (empty: `HeldBack`, `HeldTop`, `TakeOutAt`), the detonator's `Justierung/ZuenderHaltung`.
- `VrPickupLayer` leaves a part a hand holds on its own layer: put on the tools' layer, a held demo charge was pushed some centimeters off the hand by something of the one layer the two collide differently with (not found).
- `VrInput.Hand.Steady`: the controller's pose is filtered while its hand holds a demo charge or the detonator (4 mm, 1.2 degrees, 50 ms), once a frame, and every pose read in that frame is moved rigidly by the same step.
- `VrBeltGrapple`: the game's own tools hang on the body while not in a hand, always: their rest points (`GunController` and `CuttingToolController`, where the game puts a tool away) move each frame, the grapple to the right hip (its grip zone a 13 cm ball), the cutter onto the back with its grip at the right shoulder. Before, the tools lay at the feet, below the flat game's view.
- Tool belt (`VrToolBelt`): zones relative to the head in tracking space, turned with the head's heading (x right,
  y up, z forward): hips below -0.45 m and less than 0.25 m forward, right of +0.08 m grapple, left of -0.08 m demo
  charges; the right side of the helmet (within 0.22 m, x > 0.06, z > -0.05) scanner; over the shoulder (y > -0.12,
  z < -0.05, x > -0.1) cutter. A short buzz on entering a zone, logged as `Tool belt: hand at <zone> (x, y, z m from
  the head)`. The first test hit all four; the right hip sat at about (0.1, -0.5, 0.1), the shoulder at (0.2, -0.1,
  -0.06), the helmet at (0.2, -0.07, 0). Grip pressed in a zone without the trigger pulses the game's `SelectGrapple`/
  `SelectCutter`/`SelectDemoCharge`/`ActivateScanner` (`EquipmentController.Update`, now in the input patch list);
  `CanEquip` and `IsEquipmentBlocked` are checked first, because virtual presses bypass the action blocker.
- The tool stays in the hand only while the grip is held (Marc's wish): with the grip released and a tool equipped,
  whatever equipped it, `UnequipCurrentEquipment` is pulsed (at most 10 times per tool, only while
  `CanUnequipCurrentEquipment`); the game ignores that key for the scanner, which goes through the private
  `EquipmentController.SetEquipment(None)` instead (allowed for the scanner only). Since the grip is now taken, reeling in
  moved from grip + trigger to B + trigger (latched at B's press, like A's throw).
- Both hands (Marc's wish, one of the zones is at the left hip): either hand draws from the belt, with the same zones;
  one tool at a time (except cutter and grapple, below). `VrToolInput.ToolNode` is the hand that holds it: set by a grip press in a zone, back to the right
  once nothing is equipped and that hand's grip is open (or the left controller is gone). A grip press at the zone of
  the tool that is already out only moves it to that hand (no select key). This replaced "the same zone again puts the
  tool away", which grip-hold had made pointless. Only the tool hand's grip holsters. While the left hand holds a tool
  (`VrToolInput.LeftHoldsTool`, with hand aiming active) its controller works the tool like the right one would, and
  `VrControls` neither flies nor brakes; the right stick still turns. A left trigger still held when the tool goes
  flies only after a new press. The belt buzzes per hand, but not while that hand's trigger is held (the grip does not
  draw then, and flying passes the left hip): the buzz comes when the trigger is let go inside the zone. The grips are
  read also while hand aiming is inactive, so a grip held through a tracking loss no longer counts as a new press
  afterwards. Log: `Tool control: <left|right> hand draws|takes the <tool>`, `Tool belt: <left|right> hand at <zone>`.
- Two tools at once (`VrDualTools`, config `Steuerung/ZweiWerkzeuge`, Marc's wish: the cutter in one hand, the grapple
  in the other, each tool only once; then the demo charges with either of them). The game knows one equipped tool (`EquipmentController.CurrentEquipment`), and
  `SetEquipment` puts the old one away (`UnequipEquipment`) before equipping the next. The tool controllers are
  separate, though, with their own fire actions (`CutterFire`, `GrappleFire`), and gate their work on
  `CurrentEquipment == <their tool>` (`GunController.Update`, `GrapplingHook`, `TetherController`,
  `CuttingToolController.Update`, `CuttingController`/`ScalpelController.IsCurrentEquipment`, `ScalpelFXController`,
  `CutterHeatBarUIController`). So: an empty hand that draws the cutter or the grapple while the other hand holds the
  other one calls `SetEquipment` directly (no select key, which would also check `CanUnequip` of the kept tool), and a
  prefix on `UnequipEquipment` skips the kept tool. The kept tool is `VrDualTools.Second` in `SecondNode`; the drawing
  hand becomes the tool hand with the game's tool. `GatePatch` redirects the `CurrentEquipment` reads in those classes
  (and `TetherController.IsEquipped`, small enough to inline) so that the second tool's family sees its tool as
  equipped. Each game class belongs to a family (cutter, grapple, other; `VrDualTools.FamilyOf`, nested types by their
  outer class, `RaycastSystem.OnUpdate` by the instance's class), and the input polls (`ToolInputPatch`) and camera
  reads (`AimPatch`) pass that family on: the second tool's family reads the second hand's buttons and aims through a
  second aim camera on its muzzle, everything else the tool hand's. The tool actions are per hand now
  (`VrToolInput.Hand.Now`), drawing and putting away stay global. The second model is moved off the game's equipment
  point onto a point of its own (a sibling of it under `Right Hand Targets`), placed at the second controller with that
  tool's fit for that hand (`VrToolFit`), and gets its own laser. Letting go: the second hand puts its tool away
  through its controller (`UnequipCutter`/`UnequipGun`, after `CanBeUnequipped`); the tool hand hands the game the
  second tool (`SetEquipment(second)`, which unequips the first and re-equips the second onto the right hand's point),
  and that hand becomes the tool hand.
  The first test (cutter and grapple) worked, holding a part with the grapple while cutting another, but the log showed
  the second grapple's model taken back onto the game's right hand on every shot: the tools re-equip themselves while
  working (`GrapplingHook`/`TetherController` call `EquipGun`, `CuttingController`/`ScalpelController` call
  `EquipCutter`), and those call `GrabController.GetHandPositionTransformAndSetEquipment`, which hands the right hand
  to that tool (`EndGrab`, `StartEquipment`). For the second tool a prefix (`HandPatch`) returns its own point and leaves
  the right hand alone, and `EquipPatch` suppresses the `EquipmentChangedEvent` they post.
  Demo charges pair too, but stay the game's tool whichever hand drew first: their arm (`VrToolModels.PoseArm`), hand
  animation and pieces hang on the game's right hand. A cutter or grapple drawn next to them is added through its own
  controller (`EquipCutter(false)`/`EquipGun(false)`, onto its own point via `HandPatch`, `VrDualTools.Add`), without
  `SetEquipment`, which would put the charges away; `DemoChargeController` gates on its own copy of the equipped tool
  from `EquipmentChangedEvent`, hence the suppressed events. In the first test the charge vanished from its hand as soon as the other hand
  drew: `VrHands.Fingers` closed the game's right hand around the second tool, and the grab parameters (`RPrepGrab`,
  `RGrab`) are on the same animator as the charge's states; the right hand's fingers are left to the charge's
  animation again while the game's right hand holds the charges (a guess from the log, not confirmed). The scanner does not pair: it does its raycasts whenever
  it is activated, but its outlines and info panel follow the game's equipped tool, and with a tool in each hand no hand
  is free to draw it anyway. Drawn while the other hand holds the game's tool, that tool is remembered
  (`VrDualTools.Suspend`) and put away by the game as usual; when the scanner is put away and that hand still holds its
  grip, the tool comes back (`SetEquipment(tool)` instead of `SetEquipment(None)`, `Resume`), and the hand becomes the
  tool hand again. Letting go of that grip during the scan forgets it.
  The second tool is put away when the option or hand aiming goes off, outside gameplay (not on pause) and on unload.
  Logs: `Two tools: <hand> hand keeps the <tool>, the other hand draws the <tool>`, `... adds the <tool> to the
  DemoCharge`, `... is put away`, `... becomes the game's tool`, `the scanner hides the <tool>`, `... comes back into
  the <hand> hand`, `Patch Two tools: N call(s) redirected in M method(s)`; F8 shows `second tool: ...`.
- The game has two hands (`GrabController.LeftHand`/`RightHand`, both `HandGrab`): each with its own hand target
  (`m_HandTarget`), grab/rest/miss targets, equipment point and equipment grip targets, animator parameters of its own
  (`LGrab`/`RGrab`, `LPrepGrab`, `LReact`, ...) and its own grab action (`LeftHandGrab`/`RightHandGrab`); the flat game
  grabs with both at once. Equipment always goes to the right hand (`GetHandPositionTransformAndSetEquipment` uses
  `RightHand`), although `HandGrab.StartEquipment` would work for either, and the left hand has an equipment point of
  its own (`Left Hand Equipment Point < Left Hand Targets < GrabController`). The hand targets are `rig_LHand_Target`/
  `rig_RHand_Target` under `unit_player/rig_root`. `BBI.Unity.Game` has a two-bone IK component (`BBI.IKLimb`), but the
  player has none (log `Hands: no IKLimb on the player` in a test build), and no Animation Rigging either: the arms come
  from the humanoid animator alone. Animator parameters: `LPrepGrab`, `RPrepGrab`, `LGrab`, `RGrab`, `LCancelGrab`,
  `RCancelGrab`, `LHIdle`, `RHIdle`, `LBringOut`, `RBringOut`, `LStow`, `RStow`, `LThrow`, `RThrow`, `LRecoil`,
  `RRecoil`, `PushOff`, `LPushOff`, `RPushOff`, `LPushRate`, `RPushRate`, `LInteract`, `LInteractionType`, `RInteract`,
  `RInteractionType`, `Dead`, `DeathType`, `Damaged`, `DamageType`, `LReact`, `LReactType`, `RReact`, `RReactType`,
  `LLunge`, `RLunge`, `randomizer`, `revive`, `LCrush`, `RCrush`, `LCrushing`, `RCrushing`, `LSuffocating`,
  `RSuffocating`, `LSuffocate`, `RSuffocate`, `IceElementAmount`, `UtilityKeyVisible`, `RigidBodyDisable`,
  `PrepDemoCharge`, `ThrowDemoCharge`, `PlaceDemoCharge`, `StowDemoCharge`, `DemoChargeVisible`, `PrepDetonator`,
  `TriggerDetonator`, `StowDetonator`, `DetonatorVisible`, `DetonatorFail`. The demo charge ones have no left variant.
- The first version with a tool in the left hand folded the right arm into its shoulder (upper arm scaled to 0.001 for
  rendering). Marc wanted two real hands instead, so now `VrHands` lets each arm follow its controller: in
  `VrCamera.LateUpdate`, after the animation and `PoseArm`, it bends the arm with the same two-bone solve as the demo
  charge until the wrist sits 8 cm behind the grip pose, and turns the hand so that wrist to middle finger runs along
  the aim pose and little to index finger points up (humanoid finger bones; without them the hand keeps the animation's
  angle to the eye). Driven, blended in and out over 0.2 s, while hand aiming is active and the game's hand is idle
  (`None`, `Resting`, `Leading`); the right one also while it holds a tool (`Equipped`), whichever controller holds it.
  At first the right hand with a tool stayed with the game, at the flat game's spot. For a while the hand that held a
  tool model was turned by the measured flat-game hold; with the fit set by hand (`VrToolFit`) it is turned like the
  others again, and the tool is fitted to the hand instead. Demo charges in the right hand stay with
  `VrToolModels.PoseArm`. In the left hand, at first the right arm reached over for them (they hang on the right hand
  bone) and the left arm stayed with the game. Now `VrToolModels.ChargeInLeftHand` is set while the left hand holds
  them (latched while the tool hand switches back to the right one, unless the right grip is held, i.e. takes them
  over), PoseArm leaves the right arm alone, both arms follow their controllers (the right one keeps the charge
  animation's fingers: no grab parameters while the game's right hand holds the charge), and after posing the arms
  `VrHands.Charges` moves the pieces on the right hand bone whose name contains `Charge` (`PRF_Demo_Charge`,
  `PRF_Tool_ExplosiveChargeDetonator`) to the left hand: their pose relative to the right hand's own axes (forward
  wrist to middle finger, up little to index finger; `VrHands.Frame`) mirrored onto the left hand's (x negated; the
  rotation turned over the piece's x to stay a rotation, quaternion (x, -y, -z, w)). Each piece starts from the
  animation's local pose, or from its earlier one if the local pose is still what was set the frame before; that pose
  comes back when the charge leaves the left hand. No stow blend for the right arm then. Logs `Hands: demo charge
  pieces on the right hand: ...` and `Hands: demo charge pieces moved to the left hand (N)`. Marc found the charge well
  placed, but the left hand did not throw: the right hand's throw shows only in how the animation turns it (PoseArm
  keeps the animation's angle to the eye), and the left hand was turned along its controller. So with the charge in
  the left hand, that hand takes the right hand's animated axes relative to the eye, read before the right arm is
  posed and mirrored (quaternion (x, -y, -z, w) in eye space), as its axes relative to the controller
  (`VrHands.Mirrored`). Its fingers stay in the grab pose. Logs: `Hands: <left|right> arm ...` once (bones,
  fingers) and `Hands: <arm> follows the controller | back to the game`. Marc found both hands looking good in the first
  test.
- Fingers: the animator's grab parameters (`xPrepGrab` trigger + `xGrab` on; `xGrab` off + `xCancelGrab` trigger, as
  `HandGrab` sets them) barely move the fingers: in the headset they only stretched a little (Raik). So while a hand
  follows its controller the animator gets the open pose, and `VrHands.Curl` bends the humanoid finger bones itself
  after the animation, each about the hand's thumb-side axis towards the palm (left of the right hand, right of the left
  one): around a tool or a small part (`GripBend`), into a loose fist with the grip held or on a control, the thumb's
  base turned so that its tip lies over the middle finger's last joint (`FistBend`, `ThumbOnMiddle`), and flat on a
  wall, a hull or a large part (`VrClimb.HoldsFlat`): the fingers along the knuckles with a few degrees of bend, the
  thumb in their plane 3 degrees towards the palm down to its tip (the rig has thumb bones past the humanoid three), and
  each finger curled from the first joint whose next bone has no collider within 3.5 cm under it (`OverEdges`). A joint
  the animation does not write starts from the pose it had before Curl set it (`Restore`), so it does not bend further
  each frame. Handed back to the game, the hand gets closed for `Success` and `Equipped` (not demo charges), open
  otherwise. Logs `Hands: <hand> closes | opens`, the finger and thumb bones found, and each flat thumb's angles.
- On a hold (`VrHands.Grip`) the hand no longer turns with its controller: it is fixed on the thing held as it took
  hold, flat on large ones with the palm on the surface (the face a ray from the hand meets, `VrClimb.SurfaceNormal`)
  and the knuckles where the controller pointed, and only the arm moves around it. A flat hand is moved out along the
  palm's way as deep as the deepest of six points on it went into a collider (`OutOfSurface`). A grip near a fixed
  control goes onto the control's `HandTarget` as a fist, unless the nearest surface is more than 5 cm nearer
  (`VrClimb.NearestControl`). Log `Hands: <hand> hand fixed on '<thing>'`.
- `VrToolHaptics`: pulses of 80 ms every 50 ms. The Splitsaw hums at 0.6 while `CuttingController.IsCutting`; the
  Stinger only from half its heat on (`CuttingToolController.CurrentHeatPercent`, 0 to 1), 0.08 rising to 0.9 at
  overheating. The grapple hums by how near its part is to being lost: the game snaps the rope when the part stays out
  of the aim's view a while (`GrapplingHook.CheckIfObjectInBounds`, `mOutOfBoundsTimer`) or beyond `MaxDistance`, so
  the hum follows the part's distance from the aim camera's middle (squared, viewport) and, from 80 % of the range on,
  its distance; full while out of view. A first try with the part's lag behind the rope's hold measured up to 114 m
  while the grapple drew parts in, no pull. Each tether end fired (`TetherController.SpawnFireFX`) buzzes once.
- Arm length (`VrHands.KeepLength`, right after `VrToolModels.Unstretch`): the game's animations move the elbow and
  wrist bones out; drawing the cutter stretched the right arm by 81 % for a moment, folded at the elbow, and an arm
  left longer stayed bent where the real one was straight. Each frame both arms go back to the bone lengths of
  `geo_arms`'s bind pose (upper 0.325 m, lower 0.222 m), before anything poses them. The posed arm's elbow points
  down, 0.4 out and 0.3 back in the body's axes (`VrHands.Elbow`, the pole of `VrToolModels.Bend`), not into the
  animation's plane, which turned it inwards while drawing a tool. That is with the hand thumb up; since 2026-11-26
  (Raik: right hand palm down and drawn in, the elbow goes out to the right, turned back it comes down, palm up it
  stays down and a little in) the elbow turns about shoulder to wrist by half the hand's turn from thumb up
  (`Pronation`: palm down +90°, palm up -90°), at most 70° out and 35° in, at 400°/s. The forearm itself turns only
  some 50 to 80° either way and the shoulder takes the rest (a study with splinted forearms: the shoulder made up
  the turn). The forearm's twist bone (`rig_*_lowerarm_twist`, `VrHands.Twist`) takes half the wrist's turn about
  the forearm from the bind pose, so the skin turns along instead of twisting at the wrist.

- A hand flat on a large fixed surface slides along it when the body turns on with the controls (`VrClimb.Slide`): past 100° of the body's facing since taking hold (a roll about it does not count), the hold moves to under the hand (its position onto the surface's plane, found on the collider by a ray) over 0.35 s, eased. The count starts again from there.
- A hand flat on a surface, an edge or a handle turns with its controller (`VrHands.Grip`, `HoldFrame`; Raik 2026-11-26: the hand's turn depended much on where the body was, "I cannot turn my hand much otherwise"): the palm stays on the surface, the knuckles go where the controller points, eased with a time constant of 0.15 s and at most 240° a second, so it trails the controller a little as if rubbing on the wall (Raik, after 0.08 s unlimited: "a little slower … as if there were friction"); on an edge or bar (`VrClimb.TryGetEdge`) the face under the palm is turned round the edge's line to where the controller's palm faces, up to 90° from the face held. Before, the hand stayed as it took hold until 45° off and then turned over in 0.35 s (`RollAlong`). Taking hold, the face the palm turns to counts over the nearest point's (`VrClimb.SurfaceNormal`, `PalmPrefer` 10°); before, the nearest was taken up to 60° off the palm, and on an edge that depended on where the controller was beside it. Letting go, the log gives how far the hand was off its controller ("Hands: … hand held … off its controller by … on average").
  Raik's first test the same day: holding a terminal's edge thumb up and pushing past it, the hand turned over as if the controller had been turned 180°. The knuckles went where the controller's aim lay on the surface, and with the aim nearly into it a little turn of the wrist sent them the other way. Now the hand starts from its turn as it took hold (`GripStart`) and turns on by as much as the controller turned since, in the rig's axes (`GripController`), so a body turned by the controls does not turn it either. Only past 100° off where the controller lays it now (`TurnOver`), and not while the controller's aim is within 45° of the surface's normal, does it start from the controller anew.
- Handles (Raik 2026-11-26: the handles beside the door switches, `SM_HandGrab_02_2`, were held flat on whichever face was nearest; reaching a little deep that was the back against the wall and the hand went into it). A first try held them as a fist round their line; Raik: the open hand with its fingers over the bar looked better, the hand should rather be drawn to the normal grip. Now a fixed collider thin both ways and long (`VrClimb.HandleLine`) named `HandGrab` or no thicker than 6 cm (`GrabHandle`) is held on its front (`HandleFront`): its wall is what a ray from its middle meets nearest across it (within 25 cm), a hold on the wall's side is moved round to the front at the same place along it, and the palm goes on the front unless it faces the bar's top or bottom (within 60°). Reaching past it to the wall, the wall is the nearest and is held.
- Wall or handle, not both (Raik 2026-11-26: holding the wall just below such a handle and turning the hand a little, it jumped onto the handle and back, 17.8 cm each way). `VrHands.OutOfSurface` cast its rays from 20 cm out along the palm's way and pushed the hand out by the deepest hit; with the fingers under the handle the ray met the handle in front of them. It now counts only the held collider (`VrClimb.HeldCollider`); what lies beside is left to `HeldOut`, which pushes the shortest way out. Log: "not pushed … cm out onto '…' beside it".
- A palm turned more than 100° away from the surface it holds is not turned over onto it (`VrHands.HoldFrame`, `PalmAway`): on an airlock's plate the hand had turned by up to 180°. The hand then stays as the controller holds it.
- The elbow with the hand turned past palm down to thumb down (Raik's picture: right hand palm out, thumb down before a wall, the elbow went down): about 180° the turn's sign flipped and it counted as palm up. A forearm turns palm up only so far, so past 120° that way it counts as turned in (`SupinationMost`); out at most 90° now.
- The right arm's forearm twist bone: the search took the left arm's bone by its name first and stopped; it now goes on to the bone on its own arm.
- The arms' helper bones (`rig_*_lowerarm_twist`, `rig_*_shoulder_twist1`, `rig_*_elbow_stretchtracker`: names with twist or stretch under the collarbone) go back to their bind-pose places on their parents each frame with the arm's length (`VrHands.KeepLength`, `FindHelpers`): with the main bones right, a helper the cutter's draw animation moved still made the forearm look long (Raik). Logged once per bone with how far it was off.
- Using things needs a hand on them (`VrInteractHeld`, a postfix on `InteractionController.UpdateClosestInteractable`): while aiming with the hand and with `Steuerung/Festhalten` on, the game's pick of the closest interactable along the view (`mClosestInteractable`) becomes the interactable on what the hand that took hold last holds (`VrClimb.HeldInteractable`), or none; its hit info is cleared for a thing the game did not find itself. So a door switch, a console or a thing to collect shows its prompt only once grabbed (Raik).

## Body follows head
- The body rotates in `OrientationController.HandleAxisRotation` via `Rigidbody.MoveRotation(rotation * mouseDelta)`.
- A transpiler redirects that call to `VrBody.MoveRotation`: the mouse delta rotates the "playspace" P, and the body
  is set to P * head. Rotations from elsewhere (death spin, respawn) are detected and P is resynced.
- The VR rig is not a child of the game camera (that would double the rotation); it only follows its position.
- `HandleReorient` is skipped in VR; the reorient key levels P instead.
- This is always on in VR. The config option `Steuerung/KoerperFolgtKopf` (off: the head looks around freely and only
  the mouse turns the body) was dropped: in VR that made no sense in practice. An old entry in the config file is
  ignored.

- The player model hangs on that body, so it turned with the whole head too (heading, pitch and roll), around the eye.
  The shoulders (`rig_*_shoulder`, the humanoid upper arms, under `rig_*_collarbone < rig_spine3`) sit about 20 cm
  below the eye and swung around it with every look while the controllers stayed put, so the arms' reach changed with
  the head (issue #37): looking down took the shoulders back, looking right took the right one back. `VrTorso` (first of
  the LateUpdate steps) turns the model back upright after the animation: the hips (the humanoid root, set by the
  animator every frame) turn around the neck bone onto `Playspace * heading`, and the neck turns back, so the head stays
  at the eye. The heading lives in tracking space: it heads for the middle between the hands when that is at least
  15 cm in front of the head (within 90 degrees of where it looks), otherwise for the head's heading, turns after it
  beyond 10 degrees and never stays more than 40 degrees from the head (`VrTorso.Follow`; 60 until 0.28.2, which
  after holding on and rolling left one shoulder forward, that arm looking long with its elbow out). The hands do not
  count while one holds on: pinned to its hold it drew the body round. Heading for the head, the body also settles
  onto it all the way at 0.6 of the angle per second (`VrTorso.SettleOnto`), back in front of the eyes within seconds. The body also ignored the
  tracked head's position (the rig follows the game camera, which stays where the game puts it), so leaning and the
  eyes moving forward when looking down left the shoulders behind: the hips also move so that the neck sits below the
  tracked head as it sits below the game camera (at most 60 cm). Bone poses relative to the eye (the charge arm's
  wrist, the mirrored charge hand) use `VrTorso.Frame` instead of the camera's rotation. Body, camera and aiming are
  untouched. Setting `Steuerung/OberkoerperAufrecht` until 0.34.1; since then always on (Raik, 2026-12-07: the body
  turning with every look no longer fit all that hangs on it). Logs: `Torso: upright, turned around the neck, the neck below
  the tracked head | back to the game`, once `Torso: from the eye, neck ... shoulders ...`.
- Measured in test mode with the mock runtime, the head moving as on a neck (pivot 12 cm below and 8 cm behind the
  eyes), both controllers 70 cm in front at chest height: the hands fall short of the controllers by up to 11 cm
  looking down 45 degrees (21 cm with the setting off), 5 cm looking 50 degrees to the side (20 cm off), 4 cm looking
  up, 8 cm leaning 15 cm forward with the hands 15 cm further (24 cm off), none looking straight ahead.
- A target beyond the arm's reach first turns the collarbone (up to 8 cm at the shoulder, 30 degrees,
  `VrToolModels.Reach`), as one pushes the shoulder forward. Then the arm gets up to 15 % longer
  (`VrToolModels.MostStretch`): the elbow and the wrist bone move out along their parents, so both bones and the skin
  on them stretch by the same share. The model's arm is 55 cm from shoulder to wrist (upper arm 32.5 cm, forearm
  22 cm), shorter than most players' arms, so a stretched-out hand stopped short of the controller; in the test above
  the hands kept 4 to 11 cm short. `VrToolModels.Unstretch` (first LateUpdate step) puts the arms back to their own
  length every frame before they are posed again. Logs once per arm `Hands: <arm> arm upper ..., lower ...,
  reach ...; shoulder at ... from the eye`, and every 10 s `Hands: <arm> hand short of the controller in N% of frames,
  by up to ... m` while it stays short.

## UI
- The game renders its UI with a camera tagged `UI_Camera` inside HDRP custom passes (`HUDCustomPass`,
  `DrawUICameraCustomPass`) as a full-screen overlay. `CustomPass.Execute` is overloaded, so patches must name the
  `CustomPassContext` parameter type.
- Many menus and hints are Screen Space Overlay canvases; in VR Unity draws them into the left eye only.
  `VrCanvases` re-parents them to the UI camera while VR runs, also Screen Space Camera canvases on other cameras
  (the VR camera would otherwise see them in the world, in front of a camera it doesn't render with).
- `VrUi` renders the UI camera into its own RenderTexture once per frame and draws it per eye on a quad
  (`UI/Default`, ZTest Always, eye matrices via reflection from `HDCamera.xr`). In gameplay the quad is a visor in
  front of the head; elsewhere it is a canvas fixed in the playspace, upright at eye height in the direction the head
  faces. It follows the eye height once the eyes are more than 30 cm above or below its center (standing up, sitting
  down). F4 (or pressing the left stick, `VrCamera.UpdateCenterPress`) places it in front of the head again and, in menus, turns the playspace to the gaze. The VR tab row "Center view" (`VrOptions.ActionRow`, a toggle row
  without the toggle) does the same.
- The game switches its custom pass volumes off outside gameplay (e.g. pause), so the mod uses its own
  `CustomPassVolume` (AfterPostProcess) and only disables the game's UI passes for the VR camera.
- The main menu has no `LynxCameraController` and no UI camera: the VR camera attaches to the active menu camera and
  `VrUi` creates its own UI camera.
- TAA on the VR camera (MultiPass) looks washed out and makes objects jitter; SMAA is the default. The game itself
  uses no anti-aliasing.

## Helmet
`HelmetController.m_HelmetContainer` (under `Main Camera/Helmet_Rig`) follows the VR head, keeping its offset to the
game camera. It can also be hidden.

## Intro and loading screens
The VR rig lives in `DontDestroyOnLoad` and outlives scene changes. When the game camera is destroyed (scene teardown)
or `SceneLoader.LoadScreenVisible` is set, the VR camera culls everything and clears to black, so only the UI canvas
shows (menu placement). The next camera (`LynxCameraController.Start` or the highest enabled camera) takes over the
existing rig. `VrCanvases` restores and re-attaches the canvases when the UI camera changes. VR starts on the first
frame (`[Rendering] VrBeimStart`), so the launch intro video (`LynxVideoPlayer`, a RawImage on a canvas) is visible too.

The game's own custom post-processes (`DigitalDistortion` scanlines/CRT at shift start, RetroLookPro glitches) are
not XR-aware and fill the view with grey. `CustomPostProcessPatch` blits source to destination instead for the VR camera.

Level loads use `PRF_UI_LoadScreen` (core_assets_all, under `master_lazy_load/SceneLoader`): `LoadScreenCamera`
(depth 10, culling mask UI only, grey clear color, volume mask UI only) with the volume "Loadscreen Post" (CRT
aperture, VHS scanlines, vignette, bleed, bloom, film grain) and `LoadScreenCanvas` (Screen Space Camera). HDRP renders
every active game camera without a target texture into the headset (`XRSystem.SetupFrame` checks only that and
`xrRendering`), so this camera drew its grey background and non-XR scanlines over the VR image until the load
screen closed. While VR runs, `VrCamera` switches off UI-only cameras (their canvases are on the UI canvas anyway) and
`FindMenuCamera` never picks them. Our UI pass volume sits on layer 29 (unused by the game), which the VR camera
always adds to its volume mask; while the world is hidden the mask holds only that layer.

At 1.25x per eye (RTX 4070 Ti, 12 GB, 2688x2880 native) the level start ran out of video memory
(`Failed to create RenderTexture ... 0x8007000e` right after "Initializing Session 1", then a native crash). While the
world is hidden the eye resolution drops to 1.0x (native, still sharp; 0.5x made the load screen blurry) and the
shared HDRP targets shrink; afterwards `VrResolution` raises it again through the memory probe.

Loading the bay, the rig switches cameras twice behind the load screen: first to a `Main Camera` that `Plugin.Update`
finds while `LynxCameraController.MainCamera` is not set yet, then, from the `LynxCameraController.Start` postfix, to
the controller's main camera. `Retarget` used to switch the previously followed camera back on (as the game had it),
and the next line in every bay load read `Other cameras rendering next to 'Main Camera': 'Main Camera' (depth -1,
screen)`: a second world camera rendering into the headset next to the rig's black. Marc saw a view of the station
flash up about two thirds into the load screen. While VR runs the previous camera now stays off and joins the
cameras `VrCameraSilencer` restores when VR stops (each as far as `GameWantsEnabled` says). Not yet confirmed in
the headset. A second effect, the view going dark for a blink at another point of the load, is still open; see the
load trace under Diagnostics.

## Settings menu
"VR options" above "Options" in the main and the pause menu (`VrOptionsMenu`, a copy of the game's Options button,
found by its text's localization ID `LocID:69`; both are Doozy buttons, neither a `MainMenuButton` nor in
`PauseMenuController.m_PauseMenuButtons`, which the first attempts looked for)
opens the game's options screen with four VR tabs (Comfort, Gameplay, Physics, Graphics, the groups of `VrOptions`) instead of
the game's tabs. `VrOptionsTab` keeps both sets of the screen's three arrays and gives the screen one of them in its
`OnEnable` (`VrOptionsMenu.VrMode`, cleared in `OnDisable`), switching the other set's tab buttons off. Reset to
defaults on a VR tab resets that tab's settings only. Before, all VR rows were in one long "VR" tab next to the game's
(Raik: hard to search).
The VR rows are clones of real option rows (bool, slider, list) in their own tabs. The game's logic for those
clones is intercepted via Harmony and redirected to the BepInEx config. Templates are taken from all tabs of the
options screen. Earlier the rows were appended to the Video tab (the Gameplay list does not scroll past its own rows);
that is still the fallback if the tab cannot be built.

The tab (`VrOptionsTab`): `UnifiedOptionsScreen` holds parallel arrays of screen controllers, Doozy `UIView`s and
`GenericTab` buttons and switches tabs by index (`ShowTab`, `Next/PreviousOptionTab`). On its first `OnEnable` the
video view is copied (controller and rows removed, `VrOptionsScreen` and the VR rows added, list height fitted, view
renamed so Doozy's lookups by category/name don't hit it; a `UIView` also shows and hides its child views by
its own category/name, so child views with the video name would be renamed too, though the video view has none), the last tab button is copied with its click redirected to
`ShowTab(new index)`, and both are appended to the arrays. `UIView.Show` does not hide other views and the game's way
of hiding the previous tab does not know the copy, so after every tab switch all other views are hidden.
The video tab's description field (`m_DisplayPerformanceDescription`) is not assigned in the game, so the VR view gets
its own text strip at the bottom (the list's viewport is shortened for it) showing the hint of the selected VR row
(`VrOptionsScreen.Update`, from the EventSystem selection, which the mouse pointer also sets). The first template
lookup searched under the `UnifiedOptionsScreen` object, which holds no rows; the templates come from the views'
container ("Options Body Container", a VerticalLayoutGroup that lays out the active views).

Empty VR page: the video view is copied before it was ever shown, so its `Visibility` still holds the default
`Visible`. `UIView.Show` returns early for a visible view and never enables its canvas, and its first `Start` would apply
`BehaviorAtStart` on top. The copy starts as `NotVisible` with `BehaviorAtStart = DoNothing`. While invisible but active
it also took space in the container's layout. A tab switch logs every view's state (active, visibility, canvas, alpha,
rect, list rows).
Labels, values and hints are German when the game's language (`LynxGameUserOptions.Language`) starts with "de",
otherwise English.

The settings themselves (`VrSettings`): every entry is bound there, with its range and texts. A setting with a VR row
is described once, by its hint in English and German; the menu shows it in the game's language, and the `.cfg` gets the
English hint, for a list the menu's names of its values (`Values: Kopf = Follows head, ...`) and a note for what only
the file needs (units). Before, each setting had a `.cfg` description and two hints, and they drifted apart. Number
settings carry an `AcceptableValueRange`: BepInEx clamps a value edited into the `.cfg` when it loads it (and every
value set in code), and the sliders take their ends from it, so a range is written down once. Relations between two
settings stay in code (`VrControls.KeepThrustRange`: full thrust at least 5 cm beyond the deadzone).
The rows follow their settings through the config file's `SettingChanged`: a value clamped or pushed along by
another one (thrust range, render resolution limited by video memory) shows at once, without the code that changed it
knowing about the menu. While a slider is dragged its own value only updates the text, so rounding to the slider's
step does not fight the drag. The keys (F3, F4, F7, F8, Shift+F8) are settings too (`[Tasten]`); `VrSettings.Pressed`
checks them like BepInEx's `KeyboardShortcut.IsDown`, except that other held keys (flying with the keyboard) do not
block them, only an extra Shift, Ctrl or Alt does, so F8 and Shift+F8 stay apart. `Anzeige/UiSpiegeln` takes effect
at once (the UI quad is rebuilt when it changes).

Keyboard/gamepad navigation (`UIInControlBridge`): Unity's navigation events are off; the selected row's
bridge reads the arrow keys from its serialized action set (FrontEnd or Paused). `LynxControls` loads only the set of
the current game state, so a bridge with the wrong set gets no input at all. With explicit navigation the bridge moves
only to an active, interactable target and never falls back to automatic search. Title-screen-only rows are
non-interactable in-game. `VrOptionsNavigation` therefore links only interactable rows (the last usable game row
leads down into the VR rows, the first VR row leads back up), recomputes that every 0.25 s while the list is visible,
gives the VR rows' bridges the action set of the game's rows, and logs the list and every selection change.

Selection jumping back up while scrolling by keyboard: Doozy's `UIButton` selects a row on pointer enter, and
`StandaloneInputModule` re-raycasts the mouse position every frame even when the mouse does not move. Keyboard
navigation scrolls the list under the resting cursor (in the pause menu it sits in the middle of the screen), so the
row sliding under it took the selection, one row further down each time. In lists with VR rows a pointer enter now
selects only if the pointer moved (`PointerEventData.delta`) or the mouse wheel was used in the last half second.

## World scale
Config `Bild/Weltmassstab` (also in the options menu) scales the VR rig. Unity derives the eye positions from the
camera's world transform, so the rig scale also scales eye separation and tracked head movement: above 1 distant
objects keep more stereo depth (hyperstereo) and sizes are easier to judge, but the world looks smaller. Visor,
menu canvas and helmet are scaled along so they keep their felt size. The log line "eye separation in the world"
shows whether the scale actually reaches the stereo rendering (about 63 mm times the scale is expected).

## Head offset
Configs `Bild/KopfHoehe` and `Bild/KopfSeitlich` (also in the VR tab, -10 to 10 cm each) shift the eyes against the
game camera after recentering. Height runs along the playspace's up axis, sideways (positive is right) along the head's
heading within the playspace, so the offset stays on the same side of the body when the player turns. Both are in the player's own centimeters and
scale with the world scale like the tracked head movement. With the helmet following the head, `VrHelmet` subtracts
the offset again, so the eyes move inside the helmet instead of taking it along. Background: Raik's head sat too low
in the game, which Marc could not reproduce; the cause is unknown, the offset lets each player correct it.

Their slider rows use whole steps (`SliderRow.Step = 1`): `Slider.wholeNumbers` for dragging, and the game's
`OptionEntrySlider` fields `m_ControllerSliderStep`/`mSpeed` set to the step with `m_AccelerateWhenHeld` off, because
by default the stick moves the value by a small fraction per tick and speeds up while held.

## Menu stick
In menus `VrMenuInput` passes only the stronger axis of the left stick on to InControl. The game navigates rows with
the stick's up/down, so a sideways push that was slightly tilted jumped to the next row while adjusting a slider.

## Render resolution and video memory
`XRSettings.eyeTextureResolutionScale` reallocates every HDRP render target. At 2.0 (5376x5760 per eye) a 12 GB
RTX 4070 Ti ran out of memory (D3D11 error 0x8007000e in Player.log); after that even 1.0 failed and the image
smeared until the game was restarted. The plugin now estimates the limit from `SystemInfo.graphicsMemorySize`
(about 250 bytes per pixel and eye, half of the video memory as budget; 1.55 still failed on 12 GB), clamps the setting to it and applies a
change only after the slider has rested for a second. Before raising it, it allocates test textures of the new size; if the driver refuses one, the previous value stays.

HDRP's shared render targets never shrink: `RTHandleSystem.SetReferenceSize` keeps the largest width and the largest
height any camera rendered at, and the game never calls `ResetReferenceSize` (`HDRenderPipeline.ResetRTHandleReferenceSize`
is public but unused). A flat 3840x2160 view followed by VR at 2688x2880 therefore leaves every target at 3840x2880.
The plugin resets the shared targets to the eye size (or the screen size) two seconds after VR starts or stops and
one second after the render resolution goes down. A game crash during a mission load ran out of memory exactly when
the eye textures were recreated a second after VR started (1.0, then 0.95); a lower setting is now applied at VR start.

## Motion controller flying (proof of concept)
`ThrustController.Update` reads the thrust axes via `LynxControls.GetOneAxisInputControlValue` (`ThrustMove...Composite`)
and thrusts along its orientation transform (the body, or a steering transform). A postfix on that extension method adds
the controller thrust, converted into that transform's axes, so fuel, forces and the thrust HUD stay the game's.
Rotation from the controllers is applied in `VrBody`, to the playspace.
Config `Steuerung/Controllersteuerung` (Aus/Vtol/Shooter; the earlier "point and twist" Pavlov scheme was removed for now).
Shooter, in gameplay only: the left stick thrusts along the left controller's aim pose, stick up its forward and right its right, from the
stick deadzone 0.15 to full at the edge (`VrControls.ShooterThrust`); tilting the controller up or down thrusts up or down.
With the left trigger held, the stick's left and right roll at up to 100°/s (`ShooterRoll`) and only forward and back thrust; the right stick, Y and the left stick's click work as with VTOL, and the stick counts as holding the thrust
(`Holding`, for the simple thrust mode). The flight globe shows the stick's thrust and roll as the hand offset and tilt
that would give the same with VTOL (`TryGetHand`). The left stick is free in gameplay (the menus read it only outside it).
VTOL rolling on the stick (`Steuerung/RollenVtol` = Stick, Raik 2026-12-08, `StickRollsVtol`): the same roll as
Shooter's (`StickRoll`), without the trigger and also with a tool in the left hand, not while a hand holds on (as the
lean roll); the hand's tilt then rolls nothing (`RollFromReference` left out) and the globe shows the stick's roll as
the tilt. The tutorial's roll tip shows the left stick without the trigger then. VTOL:
- Hold the left trigger; moving the controller away from where it was when pressed thrusts that way (deadzone
  `Steuerung/SchubTotzone`, 2 cm, full at `Steuerung/SchubVoll`, 10 cm; full stays at least 5 cm beyond the deadzone,
  changing one pushes the other along; until 0.14.0 fixed at 2 and 15 cm), measured at the point the hand turns about when it tilts (`VrControls.ThrustAnchor`, 1 cm right, 4 cm below and 3 cm behind the grip pose, from the controller's velocity and angular velocity while Raik rolled; the angular velocity comes in the controller's own axes; 8 cm straight behind it before, some 6 cm off the axis): measured at the controller, tilting
  the hand to turn swung it past the deadzone and added thrust in a direction nobody asked for. Rotation uses the aim pose (`PointerRotation`; the `deviceRotation` grip pose runs along the handle).
  The hand's roll away from the reference (`eulerAngles.z`) rolls the body around the head's forward axis (8 degree
  deadzone, full 45 degrees/s at 45). Turning and pitching by twisting the hand worked, but holding the trigger and the
  hand angle at the same time was tiring, so both moved to the stick.
- Right stick (no trigger needed, gameplay only; in menus it works them as a gamepad): left/right turns around the head's up axis, up/down pitches around its right axis
  (stick up looks up), 15% deadzone, full 45 degrees/s at full deflection. It was the left stick until the flight
  globe; it moved to the right one so the left hand only flies (thrust, roll, brake) and the right hand only steers.
- Config `Steuerung/Drehen` (Fliessend/Snap30/Snap45/Snap90) makes the right stick's turn one step per flick (press at
  0.7, release below 0.3), around the head's up axis like the smooth turn (the playspace's up axis tilted the view after
  rolling). An earlier fixed 30 degree snap turn on the right stick was dropped when turning moved to the left stick. Y (left `secondaryButton`) presses the game's brake actions (`ThrustBrakeLeft/Right`); it used to be the
  left stick press. A postfix on
  `LynxControlExtensions.GetInputIsPressed` never ran because Mono inlines it, so a transpiler redirects the calls in
  `ThrustController.Update`.
The grip stays free for holding on (`VrClimb`, below). The left controller's name and features are logged once. OpenXR only reports
controllers because `VrXr` enables the Oculus Touch interaction profile, which the AssetBundle's settings carry disabled.

Hanging on the grapple: grappling something heavy (`GrappledMassRatio >= 1`, or reeling in something medium) makes the
game skip thrust and brake alike (`GrapplingHook.IsSwinging`, checked in `ThrustController.Update`); the player swings
around the anchor with the swing axes instead (`SwingLeftRightComposite`, `SwingUpDownComposite`; W, S, A, D in the flat
game, `LaserRope.SetSwingOffset`). The controller does not feed those, so Marc drifted on without braking when already
moving and could not get going when standing still. While flying with the controller `GrappleThrustPatch` answers that
check with false, so thrust and brake work as with light objects and the rope keeps pulling. Flying away against the
rope is limited by `GrappleSnapPatch`: beyond the grapple's reach (`GrapplingHook.MaxDistance`) the rope snaps through the
game's own `TriggerRopeBreak(OutOfBounds)`, with its effects and the durability damage the game applies to a snapped
rope (log: "Grapple: rope snapped at ..."). The game skips its out-of-view snap for heavy objects, so this is the only
snap there apart from the rope passing through something. Holding something heavy with a hand still blocks thrust
(`GrabController.IsGrabPreventingThrust`).

Holding with the grapple (`VrGrappleHold`): the grapple's rope (`LaserRope`, caught in `GrapplingHook.SetHookPoint` with
the player's rigidbody as the start anchor and manipulator) pulls a light part towards the player's attach point plus
the rope direction times the rope length (`GetPositionForceInfo`), and turns it to keep its attitude to the player
(`GetRotationForceInfo`, through `m_ReorientObject` or the stored attach forward/up). Both directions are stored in the
player's space (`AnchorData.LocalRopeDirection`, `LocalAttachForward`, `LocalAttachUp`), and in VR the player's body
follows the head (`VrBody`), so Marc saw the held part follow his gaze instead of the grapple. Postfixes on both methods
now take the player's pose from the hand that holds the grapple (`VrAim.CameraTransformFor` for the grapple family), as
if the body were fixed to that hand from the moment the rope caught: the target moves by the difference, and the
springs (`mMaxSpring * SpringPercent`, `RotationSpringPercent`, scaled by the inertia tensor for `Force`/`Impulse`) by
that difference too, since they are linear in it. The part does not jump when the rope catches, when the hand starts to
aim later or when the grapple changes hands (the body's pose is carried over). Only the grapple's own rope, only while
the hand aims, and only where the game pulls the part to the player; something too heavy to move still pulls the player
as before (log: "Grapple hold: '<part>' follows '<aim camera>' ...", once per catch, at most 20 times).

### Holding on and climbing (`VrClimb`, config `Steuerung/Festhalten`)
The game has its own grab (`GrabController`, `HandGrab`): it reaches for a raycast hit and holds the player with springs
1.75 m behind the grabbed point (`HandSettings.ConnectedAnchorZOffset`), with lead and sticky animations. That does not
fit a hand that should stay exactly where it holds, so the mod does its own: the grip of a hand that is free
(`VrToolInput.Free`: no tool, not at the belt, not fitting a tool) looks for the nearest non-trigger collider within 15 cm
of the controller (`Physics.OverlapSphere`, the player's own colliders skipped; 15 cm since the magnet grip) and fixes the hand's position on it (on
its rigidbody, or its transform without one). Each physics step (`VrCamera.FixedUpdate`) an impulse between the player's
body (`GrabController.m_PlayerRigidbodyReference`) and the hold sets their relative velocity so the hand reaches the hold
by the end of the step: a deadbeat constraint, no joints. Its share follows the masses; the station's static layer (27,
`InStaticLayer`), kinematic bodies and masses above `GrabController.RawGrabbedMassRange` count as immovable, as in the
game's `RigidbodyUtils.MassRatio`. Off the center of mass the part's effective mass along the push is used, which
includes its turning. Two hands share the player's mass (and a part both hold, its mass). The controllers are measured
on the rig, which moves once per frame at render (`VrClimb.RigPlaced`); within physics steps the hand moves along by how
far the body moved since. Letting go of the last hold keeps the body's velocity relative to the holds smoothed over
80 ms, capped at 5 m/s, so a push off flies on; a hand held back more than 0.5 m from its hold lets go without it.
While the left hand holds on, controller flying rests. Log lines start with "Climbing:".

Some door switches have only the trigger `Interaction Volume` (layer 15) and nothing solid: without a solid collider in reach, the
grip holds on to that trigger of an `InteractableObject`.

A firmly held part (up to 30 kg) must not use the deadbeat impulse: with the spin set on top it shook, and at the size of a
crate it knocked into the body each step, deadly. It now goes part of the way to the hand each step (half at no mass, 8 % at
30 kg, so heavier parts lag behind), by velocity,
interpolated, with no pull on the player, and does not collide with the body until its bounds are 45 cm away after letting go.
A second hand on such a part only stays on it (`Hand.Follower`), and takes over when the first lets go: with the deadbeat pull two
hands on a light part spun it and built up speed on the player out of nothing.

While a hand holds on the game's squishy collide is off (`PlayerMotion.SetSquishyCollide`, its switch for noclip): it casts a
ray along the velocity and pushes the body off a surface in range, with a crackle and a shake. Found on `climb-trace`.

The constraint's velocity knows nothing of the body's colliders, and `PlayerMotion.OnCollisionEnter` treats every new
contact as an impact (sound, sparks, shake, damage by `ImpactDamageRangeAsset` from the relative velocity). Pulling up
to a surface ran into it at up to 10 m/s. So each step a sphere cast of the body's solid sphere along the velocity relative to the
holds removes what would close to under 4 cm from anything ahead (`VrClimb.KeepClear`), for moving things relative to
their velocity. Sliding along a surface stays. What still touches the thing held at up to 3 m/s skips the game's
`OnCollisionEnter` (`ImpactPatch`); ship parts share one kinematic rigidbody, so that is the whole hull. Faster hits and
other things stay impacts. The colliders stay on. The sweep sees only the body's colliders, not the head leaning out
past them.

A grip pressed up to 0.25 s before a surface is in reach still catches. The game's hand then goes to the surface within
0.1 s, while the body keeps the hold at the controller, so catching moves nothing. Non-convex meshes have no
`ClosestPoint`, so 26 rays around the hand find the surface.

An empty hand stops at walls (`VrHands.OutOfWalls`, a sphere cast from the shoulder each frame): only the model, not physics.
Parts up to 30 kg that a single hand holds turn with it (`VrClimb.TurnWithHand`): their angular velocity is set each step
so they keep their turn relative to the controller. They also stay at the real hand, `Closer` is only for fixed holds.

The last part of a pull counts for more (`ClimbContact.Closer`): within 40 cm of the head a hand counts as 1.5 m closer per
meter nearer, since a real hand stops about 30 cm ahead of the head and left the body that far from a wall grabbed at
arm's length. Taking hold stores the difference, so nothing moves then.

With the body resting there the real hand can go on past the hold. The game's hand stays on the hold (`VrHands.Pose`
adds the way from the controller to the hold to the wrist, and it returns at 2 m/s after letting go), and the 0.5 m tear
off does not apply while `KeepClear` holds the body back: an early build let go at 0.51 m of pulling. Nothing pushes the
body while the real hand comes back, since the error still points into the surface until it has passed the hold.

Controls are `InteractableObject`s; the airlock console (`SM_AirlockConsole_LockPanel`) has a trigger collider
"Interaction Volume" with activation `LineOfSight`, progress `Press`, `WaitForRelease` and a `HandTarget` the game's
hand reaches for. The flat game starts the interaction when the control is in the middle of the view
(`InteractionController.HandleLineOfSightActivation`) and works it while interact is held. For a while (0.18.0) the
grip near such a control (within 15 cm, triggers included) started the interaction through
`InteractionController.StartInteraction` and pressed interact while held. Marc wanted the grip to always hold on, so
that was removed: the grip holds on at controls too (`TryHold` ignores trigger colliders, so it takes the console's
solid collider), and A or X of either hand interacts (`VrToolInput` adds a free hand's interact to the tool hand's,
which `InteractionController` reads).

Empty hand: the demo charges keep their last equipment state after being put away (`DemoChargeController` takes
`mCurrentEquipment` from `EquipmentChangedEvent`) and equip themselves on `DemoChargeFire`
(`EquipDemoCharge`, in the detonation states) behind `EquipmentController`'s back. A trigger pulled with an empty hand
did that and left their red placement marker in the view, impossible to use or put away. So an empty tool hand only
presses interact (A); trigger and B send nothing.

### Flight globe
`VrFlightGlobe` draws a small globe at the bottom of the visor (config `Anzeige/Flugkugel`: Immer/BeimFliegen/Aus;
`FlugkugelGroesse` = radius relative to the visor height, `FlugkugelX/Y` = position on the visor from -0.5 to 0.5). The
defaults (radius 0.06, X -0.159, Y -0.38) put it in the gap between the scanner/helmet lamp keys and the hull/suit bars,
its lowest point on the baseline of the lower row, measured on an F8 dump of the gameplay HUD (2560x1440: the gap runs
from x 774 to 971, the baseline is at y 1354). Its radius is the full-thrust offset (`SchubVoll`), a small inner globe the
deadzone (`SchubTotzone`; the mesh is rebuilt when the share changes). A 3D cross (the hand's axes; the upper arm longer and capped so up stays clear at any roll) sits at the
hand's offset from the reference (tracking space) and turns by the hand's rotation relative to the reference in the
controller's own frame, the same rotation whose `z` is the roll. Everything is one light HUD color; while the trigger is
held, the cross and the line from the center to it take the orange of the game's gauge bars (255, 139, 0), the line
faint at the deadzone and solid at full thrust. The globe is fixed to the visor (Marc wanted a steady instrument), its
axes along and across the view; the offset (tracking space) is turned into the head's frame
(`Inverse(HeadRotation)`). Shown in raw tracking axes it was off by the head's yaw against the tracking space's
forward: facing 90 degrees away from it, the cross moved 90 degrees off. A first version kept the globe aligned with the playspace, so it swung around when the head turned; a 10 degree
tilt towards the eyes was tried and dropped. After the trigger is released the cross eases back to the center. Drawn per
eye right after the visor quad, with `Hidden/Internal-Colored` (vertex colors, `_Cull` Back, `_ZTest` Always;
`UI/Default` without culling as fallback) on meshes built at runtime. The first draw logs `Flight globe drawn (<shader>,
radius ...)`. Since 0.34.1 the lines are flat ribbons facing the eye, rebuilt once a frame and never thinner than 1.75
pixels of the eye's picture (from the XR projection and `XRSettings.eyeTextureHeight`, not above the native resolution),
with a 1 pixel fade on each side and at open ends (`_Cull` Off; only the cross's center box culls). The old square tubes
were 0.5 to 0.9 pixels wide at the default size on a Quest 3, too thin to hit every pixel center, and broke up into
dots in the headset; the log line now also gives the globe's radius in pixels.

## Menu control with the motion controllers
The game's menus are fully usable with a gamepad. Each selected control has a `UIInControlBridge` that reads the
navigation composite of the action set for the current game state (`FrontEnd` in the main menu and the Hab, `Paused` in
the pause menu, `NIS` in cutscenes; `LynxControls.AdjustControlsForGameState` loads only that one). Default gamepad
bindings (`LynxConfigurableControlOptions`): Confirm Action1, Decline Action2, Navigate left stick and D-pad, Scroll
right stick, tabs bumpers, Start/Pause `GenericStart` (= Menu, Start or Options), Back `GenericBack` (= View/Back).
Actions read `InputManager.ActiveDevice`, the device with the most recent input. InControl runs in manual mode and is
updated from `LynxControls.Update`.
`VrMenuInput` is an InControl `InputDevice` (class Controller, style XboxOne, so the prompts show Xbox glyphs) attached
with `InputManager.AttachDevice` once InControl is set up. In its `Update` it reads both XR controllers and maps them
by place: sticks = sticks, A/B/X/Y = A/B/X/Y, triggers = bumpers, grips = analog triggers. Pressing the right stick
is Menu (Start) in `Gameplay` and `LoadingInProgress` (it cycles the loading tips) and R3 elsewhere: the left menu
button belongs to Virtual Desktop, and in menus the Doozy button bridges read Start like Confirm on the selected
button. History: Menu was first the left stick press (too easy to hit while that stick steered), then A + X; since
steering moved to the right stick Marc moved it to the right stick press. In the Hab (`GameState.Hab`) the press opens the station's pause menu, but not as Start: the Hab is a
`FrontEnd` state, where Start is bound to both `FrontEndActionSet.Pause` (read by `Hab3DController.Update`) and
`FrontEndActionSet.Start` (read by the Doozy bridges like Confirm). So the press sets `VrMenuInput.HabPauseRequested`
and a postfix on `Hab3DController.Update` (`HabPausePatch`) does what the game does for Pause: post `HabPauseEvent`
and call `ToggleHabPaused(true)`, with the game's conditions (not in a navigable screen, past the splash) plus
`ActionBlockerService` not blocking Pause (the game blocks it while going to sleep). Logged as `Menu control: right
stick press opens the station's pause menu` or `... ignored (...)`. No View button (Back; `BackButtonService` treats Decline/B the same, so B covers Esc in menus) and no D-pad. In
`Gameplay` it reports only the right stick press, which opens the pause menu; everything else stays with controller flying. A press held across a game state change is ignored until released, so the
press that opens the pause menu does not close it again. Pressing the left stick centers the view (`VrCamera`, logged
as `Left stick pressed: centering the view`); no L3 is sent. It was B + Y before, which kept B, Y and the brake silent
while held. Pressed buttons are logged as `Menu control: ...`.
InControl makes a device active only when its last input is strictly newer than the active one's. An "Unknown
Device" (probably a joystick exposed by the runtime) had input every frame and kept the role, so the first version's
presses never reached the game. A postfix on `InputManager.UpdateActiveDevice` gives our device the role while it has
input. The device list is logged on attach and on the first presses.

## Hab (the station between shifts)
The Hab is an extra scene (`Hab Container`, loaded additively next to the bay after a shift or at the start of a
career session). It has its own camera, `PRF_HAB_Camera_Navigation/Unity_Camera` (depth 2, all layers, sky clear,
`xrRendering` on), driven by `Hab3DController.CinemachineBrain`, which blends between about 20 virtual cameras (bed,
kitchen, terminal, suit, ...), each with Cinemachine Perlin noise as camera sway. On `GameState.Hab`,
`LynxCameraController.OnGameStateChangedEvent` switches the bay's main camera off (on again in `Gameplay`).

The VR rig used to stay on the main camera. In the Hab the headset then got two full stereo HDRP renders per frame:
our camera drew the whole bay with the ship from the player's position (invisible), then the Hab camera drew the Hab
on top. That doubled GPU time and render targets (at 1.25x the log showed `Failed to create RenderTexture ...
0x8007000e` after re-entering VR in the Hab), the visible image came from a camera without head tracking (the room
stuck to the head and swayed with the noise), and it painted over our UI pass, so the prompts of
`PRF_HAB_3DNav_UI_Canvas` (an overlay canvas: R, Tab, location markers) never showed.

Now a postfix on `OnGameStateChangedEvent` records whether the game has the main camera off (`VrHab.MainCameraOff`).
While it is off and a `Hab3DController` exists, the rig follows the Hab camera and switches it off like any game
camera; switching back never re-enables the main camera while the game wants it off. The playspace follows only the
Hab camera's heading (its pitch would tilt the room), standing on the room's floor: `PRF_Hab_Interior` is 3.99 degrees
off the world's up (`Hab Container` 19.31), so with the world's up the floor rose about 4 degrees from the bed to the door, the Perlin noise amplitude of the Hab's virtual cameras is set
to 0 while VR runs (the game itself toggles their enabled flag), and the helmet only follows the head while the rig
is on the main camera (it would otherwise come along from the bay). The Hab's overlay and screen-space canvases
(3D navigation prompts, the terminal `Hab ScreenStack` at 0.25 m) go onto the UI canvas like other menus.

The Hab scene is loaded while the load screen still shows (a career load starts in the Hab), and everything in it is
active, so `Unity_Camera` already renders then. In the flat game the load screen camera (depth 10) covers it. In VR
that camera is off and the Hab camera (depth 2) drew the Hab over our black image and the UI pass, without head
tracking: the headset seemed frozen while the game waited for a key. `VrCamera` therefore switches the Hab camera off
like the UI-only cameras whenever the rig follows another camera. `GameState.Hab` is posted on that key press and
the load screen hides afterwards (`SceneLoader.EndProcess`), so the Hab camera is checked every frame and the rig is
already on it when the Hab appears.

Cinemachine applies each virtual camera's lens to `Unity_Camera` every frame. Most Hab views have a far clip plane of
500 m, the window view 5000 m (the ship and the dock below), the comms view 5000 m and the Hab screen 2555 m. The VR
camera copied it only when attaching, so the window view was cut off at 500 m: the ship showed only in part, and only
near the edge of the view (the far plane is a distance along the view direction). The far clip plane is now copied
every frame, and in the Hab it is at least the farthest of the Hab's virtual cameras (5000 m): the game sets each
view's far plane for what its camera looks at, but in VR one looks out of the window from anywhere. At the terminal
(2555 m) parts of the earth outside were cut off depending on the head.

Three views are "navigable screens" on a monitor: the one above the bed (`Entry` -> `WakeUpMonitor`, the good morning
screen after waking up), the terminal (`Comms` -> `HabScreen`) and the workbench (`Workstation` ->
`Workstation_Screen`). Their virtual cameras sit 0.35 to 0.45 m in front of a `PRF_Computer_Terminal_Hab`, and
`Hab3DLocationNavigation.Navigate` sets the trigger `FadeOut` on the monitor's `LYNX_Screensaver` animator: the screen
in the room goes dark and its content comes as the `Hab ScreenStack` overlay over the whole picture. (`Exit` is a
navigable screen too, without a monitor.)

In VR that overlay was on the menu canvas (about 66 degrees wide, 2.4 m away and drawn over everything) while the rig
followed the virtual camera to 0.35 m in front of the monitor: the room showed around the canvas, and the eyes got the
canvas at 2.4 m and the monitor at 0.35 m at once. Now the canvas lies on the monitor. Each terminal prefab has a world
space canvas for its "locked" screensaver (`LYNX_Screensaver_Locked/Canvas`, inactive, 0.56 x 0.31 m) that covers
exactly its screen; `VrHab` maps the virtual cameras of every `NavigationOption` with a `ScreenAnimator`
(`CameraToGoTo`, `CameraToSwapToAfterBlend`, from `m_NavigationOptions` and on `Navigate`) to that canvas. While one of
them is active, `VrUi` draws the UI texture on the canvas's corners (as large as fits at the texture's aspect), moved
1 cm along the normal onto the glass (the screensaver's canvas floats about that far in front of it), and the rig puts
the head 0.7 m in front of the screen along its normal (about 43 degrees wide), with the heading of the virtual
camera. The monitor above the bed faces down onto the pillow (`WakeUpMonitor` sits 0.44 m below it): there the rig
stays where it was (`Entry` after waking up, about 1 m away), without a fade going in or back out; only if the Hab
opens right at that monitor does the head go where the game's camera is. Otherwise the rig and the canvas change spot
only once the view is black, like any other Hab move. The Hab's 3D waypoint markers (`PRF_3DHAB_WaypointMarkers`, the
green arrows pointing at the terminal) stuck into the monitor from 0.7 m; in the flat game the overlay covers them, so
in VR their renderers are hidden (`forceRenderingOff`) while the rig is at a monitor. The game's `FadeOut` of the monitor stays, as in the flat game the overlay is over the
dark monitor; a postfix on `Navigate` resets it only for a screen whose monitor canvas was not found, where the overlay
is on the menu canvas in front of the player and the dark monitor would otherwise stay in the room as a black
rectangle.

On a monitor the canvas gets a screen look (`[Anzeige] MonitorEffekt`, F7 at a monitor switches it), since our pass
runs after post-processing and the flat UI looked pasted onto the room: the UI texture slightly dimmer and cooler,
128 fine scan lines and edges darkened over the outer 10 % (one black texture), a faint sheen from the upper left
(white), and light around the screen over 12 % of its height that the game's bloom would give a lit screen. All of it
is drawn with `UI/Default` and textures made at runtime for the canvas's aspect; the plugin has no shaders of its own
(an AssetBundle with shaders would need the Unity editor).

The Hab's virtual cameras have heights made for the flat game: with the same tracked height the head was 1.68 m and
2.00 m above the floor at two spots where one stands. While standing the head now goes to `HabStanding.Height` (1.90 m,
Raik's value) along `VrHab.RoomUp`, at a monitor, lying and at spots below 1.5 m (the room seen from the bed, 1.28 m,
where one sits) it stays. That is the height held at the last recentering. The prompts are placed through the game's
camera (`Hab3DLocationNavigation.UpdateNavLocation`, `Hab3DPosterLocation.UpdateButtonLocations`, `UITrackTransform`),
so patches place them as seen from the head instead. Poster buttons and the call prompt: the camera moved by
`VrHab.StandShift` is the spot moved the other way. That left the spots' frames off, differently from each side, since
the flat view's field of view differs from the canvas's, so those go where the line from the resting head
(`VrCamera.RestingHead`; from the tracked head they moved on the canvas with the head) to their `TransformToTrack` crosses the menu canvas (`VrUi.OnMenuCanvas`, log `Hab frame ...` with size and place). The canvas
spans about 66 degrees, so a near spot such as the kitchen could lie beyond it, and its frame was gone; frames are held
inside the canvas. The kitchen has one poster (`Posters_Kitchen/Poster_Kitchen`), the others three. `Habitation_Virtual_Camera` leaves left free, so in VR it gets a copy of the bed's left to `Comms_Virtual_Camera`
with a copied prompt (`VrHab.AddTerminalTurn`). The log lists every spot's options (`Hab spot ...`). The game reads a
held stick every frame, so holding it spun between two spots that are each other's down; after a move
`VrHab.WaitForStick` keeps the sticks at zero until they are let go. The Hab keeps this way of use as one option; free walking is planned as the other.
The floor has no collider (a ray from the head hits nothing within 5 m) and its mesh is static batched (`MeshFilter`
bounds cover the batch, in the F8 room list those come out around 358 m), so the foot of the loose chair stands for the
floor. Log `Hab: camera spot N m above the floor`.

Lying in bed (`Entry` after waking up and `WakeUpMonitor`) the Hab camera looks up at the ceiling (57 and 63 degrees).
With only its heading the player looked straight ahead at the wall while the monitor with the morning menu was
overhead. For a Hab camera looking up more than 30 degrees the playspace now takes its pitch too, as if lying on one's
back; the change happens with the cut, inside the fade.

After loading into the Hab (and when waking up), a black area about the size of the menu canvas hung in the room
in VR, as if a piece of the world were missing, and was gone a few seconds later. Most likely it was the game's
full-screen fades to black (`FadeScreen`, `HAB_General_Fade`, `WakeUpFade`, `QuitFromHabFade`; the dump 6 s after
entering showed them done and nothing else dark around the player), which in VR land on the UI texture like any other
canvas. On the visor in gameplay that covers the view as meant; on the menu canvas fixed in the room it is a black
rectangle with the room around it. In menu mode `VrCanvases` puts these canvases on our pass layer (which neither the UI
camera nor the VR camera draws) and reports how dark they would make the screen; `VrUi` darkens the whole view by that
under the canvas, so subtitles and prompts stay on top as in the flat game. `VrCanvases` also scans inactive canvases
now: a canvas the game switches on later used to show for up to half a second where the game put it, which for the
Hab's fades is 25 cm in front of the Hab camera, in the room in front of the VR camera.

The prompt to answer a call at the terminal (`Comms_UI/Comms Interact Button`) never showed in VR. Its
`UITrackTransform` sets the prompt's world position to `WorldToScreenPoint` of the spot it tracks, which only works on
an overlay canvas (one unit per pixel). On the canvas attached to the UI camera the prompt landed far off it. A postfix
turns the screen point into the matching point on the canvas (`RectTransformUtility.ScreenPointToWorldPointInRectangle`
with the UI camera). The other Hab prompts are placed by `Hab3DLocationNavigation` through `localPosition` scaled to the
canvas and work as they are.

## Performance in the Hab
The Hab stuttered in VR while the bay ran smoothly at the same settings (Ultra, 1.25x, 3360x3600 per eye). What the
scene data shows (`scenes-gameplay_scenes_all`, Hab scene CAB-11cf266b; profile in `vfx_assets_all`):
- Ambient occlusion makes the difference. The bay's global `BaseSessionPostprocessProfile` uses HDRP's Low level (half
  resolution, 4 steps). The Hab's local volume `HAB_PostprocessProfile2` (priority 15) sets a custom level: full
  resolution, 16 steps, up to 50 pixels radius. Per eye that is roughly 30 times the work, at 2 x 12 million pixels.
- Lights are not the cause: 45 lights, but almost all are baked; only two realtime lights cast shadows (512 and 1024).
- The single reflection probe is baked. The space truck viewer (`Root/CameraRig/Main Camera`, `SpaceTruck3DHABController`)
  renders into a texture every frame, in the flat game as well.
- The Hab camera has no custom frame settings, so it uses the HDRP asset's defaults; the bay's main camera switches
  off contact shadows, subsurface scattering, transmission, depth of field and a few others. None of those have a
  volume override in the Hab, so they should cost little.

`VrPerformance` adds a global volume on our pass layer (priority 1000, only the VR camera has the layer in its mask)
that sets the occlusion quality back to Low (`[Bild] Umgebungsverdeckung`, also in the options menu: Low, Off, Game
default). With `Debug/Diagnose` on it also logs frame times every 30 s and whenever the place or a setting changes, and once per camera switch
which other cameras render, to compare bay and Hab from one Player.log.

With the occlusion at Low the Hab still ran at a steady 22.2 ms per frame (45 fps), and `XRDevice.refreshRate` read
45 Hz instead of 90 Hz: Virtual Desktop's Synchronous Spacewarp halves the rate when the app misses 90 fps and
synthesizes every second frame. During the Hab's fast Cinemachine moves those synthesized frames smear sideways
(ghosting). Entering the Hab at 1.25x also failed several render target allocations every time, because the bay stays
loaded next to the Hab. The resolution in the Hab is therefore capped at 1.0x (native), and the rig moves onto the
Hab camera in `VrCamera.LateUpdate` as well, since the game can post `GameState.Hab` and hide the load screen in the
same frame after `Plugin.Update` ran (the bay then showed for a frame and the resolution went up for it).

At 1.0x the Hab still did not reach 90 fps, so in VR its camera moves are replaced by fades. The Hab brain blends with
`EaseInOut` 1 s by default plus a `CinemachineBlenderSettings` asset. While the rig follows the Hab camera in VR,
`VrHab.CutBlends` sets the default blend to `Cut` and removes the custom blends (both restored when VR stops or the rig
leaves the Hab), so the flat game keeps its moves. When the brain's `ActiveVirtualCamera` changes, the rig stays on
the old spot while the view fades to black (0.15 s), jumps while black (0.05 s) and fades in on the new spot (0.25 s).
The game's own follow-up switch (`CameraToSwapToAfterBlend`, about 0.1 s after the cut) lands inside the black.
`Hab3DController` only waits for `!IsBlending`, so cuts don't change its logic. The black is drawn in our pass after
the UI, as a quad with identity matrices.

Close to a monitor (0.7 m) the synthesized frames show: nodding the head, the screen and its frame seem to move back
and forth slightly (Player.log of 22.10.: the Hab at 22.4 ms per frame, headset at 45 Hz). The space truck viewer
(`SpaceTruck3DHABController`, camera `Root/CameraRig/Main Camera`) renders into a 960x540 texture every frame, an extra
HDRP camera with its own culling, shadows and lighting, while only the `TruckImage` of the truck screen in the
`Hab ScreenStack` shows it. In VR in the Hab `VrPerformance` now switches that camera off while none of the raw images
showing its texture is drawn (inactive, on a disabled canvas or under a canvas group at alpha 0). That alone did not
get the Hab to 90 fps. The frame time line now also gives the main thread's time from `Update` until rendering starts
(game logic), the time rendering takes on the main thread (including the wait for the headset's next frame) and, if
the runtime reports it, the app's GPU time (`XRDisplaySubsystem.TryGetAppGPUTimeLastFrame`). Unity's
`FrameTimingManager` reports nothing in this build, and a main thread time from `Update` to the end of rendering
came out at the full frame time, because the wait for the headset falls inside it.

The next log (22.10., Hab at 1.0x and 0.75x) settled it. The runtime reports no GPU time either, and the wait for the
headset falls between `Update` and the start of rendering: at 45 Hz "game logic" read about 15 ms, at 90 Hz 3.5 to
3.9 ms, with rendering on the main thread at 6 ms in both. At 0.75x the Hab ran at 90 Hz (11.2 ms per frame, slowest
5 % from 12.3 ms) and the wobble at the monitors was gone; at 1.0x it fell back to 45 Hz. So the GPU sets the limit,
and the main thread (about 10 ms at 90 Hz) has little room left.

The frame settings the game gives the bay's main camera (`GameCameras/Main Camera`, override mask in the scene data)
switch off, among others, contact shadows, shadowmask, transmission, subsurface scattering, depth of field and sky
reflection; the Hab camera uses the HDRP defaults. Most of those cost little where nothing uses them, and shadowmask
and sky reflection change the Hab's baked lighting, so they were left alone.

Instead the Hab has its own render resolution (`[Bild] AufloesungStation`, in the options menu as "Station
resolution", 0.75 by default, at most 1.0x), independent of the one for everywhere else (`[Bild] Aufloesung`).
A first version lowered it automatically by 0.05 while the median frame time was above 1.3 headset intervals. It
stopped at 0.8x, where the view still wobbled: the Hab ran at 90 Hz on average (11.4 ms per frame) but missed about
3 % of the frames, and each of those is synthesized. At 0.7x it was steady. Rather than tuning a threshold that
depends on the runtime and the scene, the setting is now set by hand. The frame time line gives the share of missed
frames (1.4 to 4 intervals of the highest refresh rate seen, the headset's own; longer ones are hitches) to help with
that.

## Play area in the bay

The bay's boundary is `PlayableArea` (`GameSession.PlayableArea`, in the bay scene `PRF_Playable_Area`): node
transforms and three radii, class defaults 100/125/130 m; the bay sets 40/55/55 m around 83 nodes spanning
96 x 94 x 176 m. `PlayableAreaUIController.Update` checks the player against the first two every frame (within 40 m
of any node: safe; up to 55 m from the nearest: visor warning; beyond: a 10 s countdown, then damage).
`PlayableAreaSystem` gives every object further than the third radius from all nodes an `OutOfBounds` component, and
`OutOfBoundsSystem` destroys it after `SalvageSettings.OutOfBoundsDestructionDelay`. Nothing else in the game's
assemblies reads the radii.

Lifting all three while VR runs (PR #24, a postfix on `PlayableArea.Awake` writing the private fields) worked, but the
test run missed frames and ran out of video memory (`Failed to create RenderTexture ... 0x8007000e` right after the
session started), with about 50,000 more loaded objects at the bay load than the comparison run. Those were counted
before the boundary could change anything, so a different ship is the likelier cause, but it was not settled. Marc
parked the change for a later performance audit; the PR is closed, its commits stay under `refs/pull/24/head`.

## Input and frame order
`VrInput` reads both controllers once per frame: buttons, triggers, grips and sticks, with one hysteresis for trigger
and grip (pressed at 0.5, let go below 0.4) and press/release edges. Every module reads that snapshot, so they agree on
whether a grip is held. Poses are read live through the same devices, because the runtime updates them again right
before rendering, where the tool models, arms and laser are placed.

`VrFrame` runs the per-frame logic in a fixed order from a step at the end of Unity's `EarlyUpdate` (inserted into the
player loop, removed on unload): after the runtime delivered the controller state, before the physics steps and before
any of the game's `Update`s. The order is `VrInput` → `VrToolInput` (`VrHand`, then drawing, holding and putting away tools, the tool
hand, the buttons' actions, `VrDualTools.Check`) → `VrAim` (the aim camera on the tool hand) → `VrDualTools.UpdateAim`
→ `VrControls` (flying, braking, turning). The patched game code and `VrClimb` (in the physics step) only read the
results. Before, each module computed its state on the first read in a frame, so the order depended on which game
method asked first: `VrAim` could cache the old tool hand for a frame after the other hand took the tool. If the step
goes missing from the player loop (the game's ECS world can rebuild it), `Plugin.Update` runs the frame instead and puts
the step back within a second, with a warning in the log.

The steps later in the frame hang on the VR camera's callbacks and are listed in `VrFrame` too: frame statistics, load
trace and F8 in `Update`; `VrClimb` in `FixedUpdate`; the demo charge arm, the suit's hands and the crosshair at the
start of `LateUpdate`, before the rig; `VrClimb.RigPlaced` and the tool models once the rig is placed before
rendering. Each step runs in its own try/catch, so one that throws no longer stops the rest of the camera's update.
`VrUi` and `VrHelmet` sit on the VR camera's object but have no `LateUpdate` of their own: `VrCamera.LateUpdate` calls
them at its end, UI first, so their order no longer depends on Unity's.

`VrHand` keeps what each hand does as one state: `Empty`, `GameTool` (the game's equipped tool, aimed and worked with
that hand), `SecondTool` (`VrDualTools`), `HiddenTool` (hidden by the scanner in the other hand) or `Holding`
(`VrClimb`). Before, the tool hand lived in `VrToolInput`, the second and the hidden tool's hands in `VrDualTools` and
holding on in `VrClimb`, and "is this hand free?" combined five of them. The modules change the state only through
`VrHand`'s transitions (take the game's tool, keep or drop the second tool, hide or bring back a tool, start or stop
holding on); a hand gets a tool only after letting go and holds on only while free, so it never does two things at
once. `VrToolInput.Update` brings the state up to date with the game's equipped tool each frame; every change is logged
as `Hands: left Empty -> GameTool (GrappleHook)`, and F8 lists both hands.

## Diagnostics
The tools below are off by default, so players' logs stay readable: config `Debug/Diagnose` turns on F8, the automatic
dump in the Hab, the load trace and the frame time statistics (`VrPerformance`).

After patching, `PatchReport` logs one line per transpiler, `Patch <name>: N call(s) redirected in M method(s)`. It
warns when a transpiler reached fewer methods than with game 1.3.0.1263554, or redirected nothing in one of them: a
game update that renamed a type or changed a method body. The per-method counts are at Debug level.

A feature that needs a patch that failed or came out incomplete switches itself off instead of half working:
aiming with the hand needs `Aim`, `Tool control`, `AimPatch` and `ToolInputPatch`; two tools at once needs `Two tools`,
`GatePatch`, `UnequipPatch`, `HandPatch`, `EquipPatch` and aiming with the hand. The log then says
`Aiming with the hand is off: patch ... failed or is incomplete`, and the F8 dump shows `(off, patches incomplete)`.
The game classes the three tool transpilers reach into are one table, `GameTools`: each class with its tool family
(whose input, aim and "is it equipped" check it gets with two tools) and the redirects that apply to it. Before, the
three patches and `VrDualTools` had four lists that had to match.

The player's `EquipmentController`, `GrabController`, `CuttingToolController` and `GunController` are found once in
`GameRefs` and shared, searched again at most once a second while missing. Reflection left in the code runs once or
only when something changes (the options rows, the screen size, the F8 dump), not every frame.

With Debug/Diagnose on, Y while walking switches the floor limits off and A then appends the head's place to `BepInExShipbreakerVR-hab-floor.txt`, for drawing the floor by hand.

Own posters (`VrHabCustomPosters`): PNG and JPG files in `BepInExShipbreakerVR-Poster` join `GeneratePosterImageCollection`, at most 2048 pixels, keeping their shape. `HabSavedPosters` holds places in that list, which grows with messages read, so the choice of an own picture is saved by name in `auswahl.txt` there, and the save game gets the empty picture.

The grapple model is at 0.9 of its size while hand aiming is active (`VrGrappleSize`), scaled around `RHandTarget`; its `StickerSlot`s are scaled back up so stickers keep their size.

Comfort in flight (`VrFlightComfort`). Holding the left stick in for 0.5 s while flying turns the rig to the world's up at 90 degrees per second through `VrControls`' turn, keeping the heading; at the end a gaze within 5 degrees of level is turned level, as a head held a little off level left the view off the horizon; a shorter press recenters on release. `Steuerung/EinfacherSchub`: in `ThrustController.FixedUpdate`, without the trigger, brake or a hold, the velocity drops by a third of `BrakingForce` and the charge by a third of `BrakingDrainPerSecond`, with the game's refill held back in `Update`; directly, not through the brake action, which has only full strength.

`Station/FreiGehen` (`VrHabWalk`, off by default): it replaces the spots: on `BedSitting_Virtual_Camera` the sticks and the game's prompts are out, A stands up, there is no way back to the bed; the game stays on that spot, only the rig leaves it, at `HabStanding.Height`, inside `HabFloor.Outline`, a floor edge Raik walked and measured, then smoothed to 47 points (no walls or floor have colliders), 10 cm in from it. Left stick walks along the head's heading, right stick turns 45 degrees. `HabScreenFilterPatch` keeps the base post-processing off with this option from waking up on, except towards the exit, which leaves it on for the shift. `VrHabStations`: near the terminal, workbench or exit one looks at, a prompt shows and A takes the game's own way to them from any spot, X the exit from anywhere; the rig stays, except that the exit, reachable from 3 m, puts it 1 m from its wall. When the screen closes the game goes back to the bed spot. No fades while walking: the rig does not move. The poster looked at from within 1.2 m gets the game's border, and the triggers change its picture through a `Hab3DPosterLocation` (`VrHabPosters`), without the game's poster spots. While walking the spot's frames are off the canvas and the sticks, A, B and X do not reach the game, unless a screen is open.

The speakers' portraits (`SubtitleTalkingHeadContainer`) use `Lynx/Portrait_UI`, whose picture did not show in the UI camera's texture although `Head_Image` was active on the canvas. In VR they get the plain UI material (`PortraitPatch`), which loses the game's scan lines and shake. A portrait's alpha marks only its background and is 0 on the person, and `_CutoutTex` (red) cuts the card out of the 512 square, so `PortraitPatch` builds a texture per portrait with the colors and that red as alpha.

In the Hab each dump also writes `BepInExShipbreakerVR-hab-survey.txt` (`VrHabSurvey`): spots, ways, what blocks them, colliders and renderer boxes in the room's axes, the floor plan for walking through the Hab.

F8, or B and Y together, (`VrDiagnostics`) is for things only seen in the headset. It writes into the log: game state, head pose, what lies
below the head along `VrHab.RoomUp` (solid colliders within 5 m, for the height above a floor), the camera the rig follows, where the UI canvas hangs, every active root canvas (render mode, camera, layer, whether `VrCanvases`
attached it, direction and distance from the head for the non-overlay ones, and its dark, large or specially shaded
graphics, and its visible texts with their position on the canvas, so a prompt that is off the canvas or covered
shows up), and the visible renderers within 4 m that reach above eye height. It also runs on its own 6 s after the rig
enters the Hab, for things that show right after waking up. Directions are relative to the gaze: "ahead 10, up 60"
is 10 degrees right of where the head points and 60 degrees above the horizon. It also saves the UI texture and the
game window as PNG files to `BepInEx\ShipbreakerVR-F8`.

## The cutter's right side
The flat game only ever showed the cutter (`SM_CuttingTool_02` on `PRF_CuttingTool_02`, shader
`Shader Graphs/LynxBlendDamage 1`, base color `T_CuttingTool_BC_02`/`_03`, no real normal map: the normal and mix
maps are 32x32 generic ones) from its left. The Shift+F8 export shows that both sides get about the same texture
space (15 % each), but the right side has a quarter of the triangles facing sideways (755 against 2985) and its texture
islands are mostly plain yellow, so a better texture alone would not bring back the modeled detail. The mesh is
readable and mirror-symmetric across its own X axis (78 % of the vertices have a mirrored partner within 2 mm), so
`VrToolMirror` replaces the triangles of the plain half with mirrored copies of the other half's (same UVs, normals
and tangents mirrored, winding reversed), in a copy of the mesh put on the model's MeshFilter. Nothing of the game's
is changed on disk or shipped. Small print (the WARNING label) reads backwards on the mirrored side. Config
`Bild/CutterSpiegeln`.

`VrLoadTrace` covers what happens too fast to see. While the rig hides the world (load screens, intro) and for 3 s
after, it logs every frame in which the picture changes (`Load trace frame N: ...`): the cameras that rendered (from
`RenderPipelineManager.beginCameraRendering`, the rig's own as `VR`, others with their path and depth), whether our UI
pass drew the canvas, the eye texture size, whether the load screen is on, whether the world is hidden and which
camera the rig follows. Frames more than 50 ms after the previous one get a line of their own. At most 400 lines per
load.

## Reloading without restarting the game
For development the plugin can be reloaded while the game runs, with BepInEx's ScriptEngine (BepInEx.Debug, release
r11: `ScriptEngine.dll` into `BepInEx\plugins`). The plugin DLL and its PDB then live in `BepInEx\scripts` instead of
`BepInEx\plugins\ShipbreakerVR` (both at once and ScriptEngine refuses the second copy). ScriptEngine reads the
assembly with symbols, and Mono.Cecil most likely throws without the PDB, so it goes along. The OpenXR DLLs and the
AssetBundle stay where they are. Settings in `BepInEx\config\com.bepis.bepinex.scriptengine.cfg`: `LoadOnStart = true`
(otherwise the mod only loads with the first F6) and, for reloading on every copy of a new DLL,
`EnableFileSystemWatcher = true` (reload `AutoReloadDelay` seconds after the file changed). F6 reloads by hand, but
not while a tool is held: ScriptEngine checks its key with BepInEx's `KeyboardShortcut.IsDown`, which refuses while any
other key or button counts as held, most likely the grip as a joystick button (a guess). Copying the DLL again reloads
with the tools in the hands.

How a reload goes: ScriptEngine destroys its object with the plugin on it, then a frame later loads the DLL from memory
under a new assembly name (`ShipbreakerVR-<ticks>`) and adds the new plugin.
- `Plugin.OnDestroy` (`VrSession.Unload`) hands everything back to the game, as stopping VR does: the VR tab and the VR rows leave the
  options screen (`VrOptionsTab.RemoveAll`), the InControl device is detached (as a passive one: the game opens the
  pause menu for a detached controller, taking it for an unplugged gamepad), the game cameras and the silenced ones are
  switched on as the game wants them, the Hab's sway and blends come back, the truck viewer renders again, the canvases
  return to their render modes and layers, the helmet goes back onto the body, the rig is destroyed right away (with
  the UI pass and the quality volume), the render pipeline events are removed, and the Harmony patches are undone. Not
  when the game quits.
- Each module registers its own teardown with `VrSession.OnUnload` in its static constructor, which runs on the
  module's first use; unloading runs them in reverse order, the patches last, and logs the order as
  `Unloaded: crosshair, hands, ..., patches`. A module that was never used changed nothing and has nothing to undo.
  Before, `Plugin.OnDestroy` called a hand-kept list, and a new module had to remember to add itself.
- The Harmony ID contains the assembly name, so the old instance's `UnpatchSelf` only removes its own patches.
- OpenXR keeps running. The AssetBundle with the XR settings cannot be loaded twice, and `XRGeneralSettings.Instance`
  survives the reload, so the new instance takes both over (`VrXr.Adopt`) and does not toggle VR at launch (that would
  stop it). Its rig then starts like at VR start: recentered on the current head pose.
- `VrHab.MainCameraOff` came from game state events that are long past; after the old instance gave the main camera
  back to the game, its enabled flag tells whether the game shows the Hab (`VrHab.Adopt`).

What a reload cannot change: the OpenXR setup (`VrXr.LoadSettings`: render mode, controller profile), which runs once
per game session; that needs a restart. Reload with the options menu closed; an options screen open on
the VR tab falls back to the first tab. Mono never unloads assemblies, so every reload leaves the old code in memory
(about 140 KB each), which is harmless for a test session.

## Testing without the headset
`[Test] Testmodus` lets a developer, also one who is not at the computer, check a change without wearing the
headset: test scripts move the head and the controllers, press buttons, save screenshots and collect the log.
`[Test] MockRuntime` additionally runs VR without a headset at all. Both need a restart to switch on.

- **Scripts** (`VrTestScript`): a `.txt` file dropped into `BepInEx\ShipbreakerVR-test\inbox` runs on its own (the
  inbox is checked once a second, files in name order), then moves to `...\done`. Results go to
  `...\results\<script>\`: `log.txt` with every log line during the run, the screenshots, and `finished.txt` at the
  end. The commands are listed at the top of `VrTestScript.cs`; examples are in `tools/vr-tests/`. `restart` quits the
  game and starts it again through Steam (`steam://rungameid/1161580` after 20 seconds): started directly, the exe
  finds no Steam and quits.
- **Poses and buttons** (`VrTestXr`, `VrTestFeature`): an OpenXR feature hooks `xrGetInstanceProcAddr` and wraps
  `xrLocateViews`, `xrLocateSpace`, `xrCreateReferenceSpace`, `xrCreateActionSpace`,
  `xrSuggestInteractionProfileBindings` and `xrGetActionState*`. It remembers which space is the view space, which
  action space belongs to which action and hand, and which binding paths each action has; a pose or input the script
  sets then replaces what the runtime reports (the runtime's own poses are still logged by `dump`). Works with the real
  headset too: the script's head pose wins over the real one until `reset`. Unity's poses become OpenXR's by flipping z
  (position `(x, y, -z)`, rotation `(-x, -y, z, w)`).
- **Mock runtime** (`VrTestRuntime`): Unity OpenXR 1.2.8 ships a mock runtime for its tests,
  `MockRuntime/windows/x64/openxr_loader.dll`, a loader and runtime in one DLL. Renamed to `mock_runtime.dll` in
  `BepInEx\plugins\ShipbreakerVR\MockRuntime`, it is chosen through `XR_RUNTIME_JSON`, which points at a manifest
  written next to it. It must get a trace callback (`SetXRTrace`) before it starts: without one it calls a null pointer
  while processing events and the game crashes. It reports zero poses and frames as fast as the game renders (150-290
  fps in the main menu); it is not part of a release.
- **Images**: with the mock runtime the game window shows little of what the eyes see, so `screenshot` saves each
  eye's last image from alternate eyes (`VrAlternateEyes.EyeImage`), flipped upright, beside the window and the UI
  texture.
- **Several hooks on `xrGetInstanceProcAddr`**: alternate eyes and the test input both chain it. Under Mono,
  `Marshal.GetDelegateForFunctionPointer` on a pointer that came from a managed delegate returns that very delegate,
  and casting it to another delegate type throws `InvalidCastException`. So every feature uses the one delegate type
  `VrXr.GetInstanceProcAddrFn`.
- **Across reloads**: the hooks are installed once per game session, but a reload brings new code. The hook calls the
  current handler through `AppDomain` data (with system delegate types only, which both assemblies share), and the
  spaces and bindings it saw are kept there too. The handler registers in `VrXr.Start`, before VR starts, so it sees
  the bindings and spaces being created.
- **Copying from a cloud session**: copying a build to the game folder under the same staged file name has delivered
  the previous build at least twice. Stage each build under a new name and compare the checksum after copying.

## Performance audit: work done twice per eye
The bay ran at 45 Hz at 1.05x (22-24 ms per frame), and at 90 Hz the main thread already used about 10 of the 11.1 ms
(NOTES above, "Performance in the Hab"). So both the GPU and the CPU are close to the limit on an i7-7700K with an
RTX 4070 Ti. An audit against the HDRP 10.9.0 source (the game ships some HDRP 10.x) found
these points. None of them was measured in the headset yet; the log lines below are there to measure them.

What MultiPass does per eye (HDRP `HDRenderPipeline.Render`, `XRSystem.CreateLayoutFromXrSdk`): every eye is its own
`XRPass`, its own `HDCamera` (history, exposure, volume stack) and its own render request. Most of that work depends on
the view and cannot be shared (G-buffer, lighting, SSAO, SSR, volumetrics, post-processing). Two things don't:
- Culling. HDRP reuses the first eye's culling results for the second eye only if the runtime gives both passes the
  same culling pass (`cullingPassId`). Otherwise it culls the scene, every light's shadow casters, decals and probes
  twice. `VrEyeSharing` logs what the runtime does (`XR culling passes from the runtime: ...`) and, with
  `[Rendering] AugenTeilen`, gives the first eye a culling volume that holds both eyes (per plane the looser of the two,
  5 cm out) and the second eye the first eye's culling pass id. HDRP's own branch then shares the results.
- Shadow maps. `HDShadowManager.RenderShadows` runs in every render request and redraws the punctual, cascade and
  area atlases. The atlases are persistent RTHandles imported into the render graph, and with shared culling the
  second eye's shadow requests (from the culling results and the camera transform both eyes share) are the same as
  the first eye's. With `AugenTeilen` a prefix on `HDShadowAtlas.RenderShadows` skips the second eye for atlases the
  first eye rendered this frame, except blurred ones (EVSM, IM) and the cached atlases. The second eye still builds its
  own shadow data, so sampling uses its own camera-relative matrices. An atlas that anything else renders after the first
eye (a reflection probe draws its own shadows into the same atlases) is rendered again for the second eye.
With shared culling HDRP has a bug of its own: it marks the shared result as "don't release" in a set it clears at
the start of every camera in its culling loop, so a camera after the second eye would make both eyes release the
same result into the pool. While the eyes share, `VrEyeSharing` moves them to the end of the frame's camera passes.
`beginCameraRendering` then also fires once per frame for the VR camera instead of once per eye (`VrHelmet` and
`VrLoadTrace` are fine with that). The shared culling also shares the first eye's cascade fit, so far shadows at the
outer edge of the right eye could fade a little earlier. F10 switches it while the game runs; the frame
  time line names the state, so before and after land in separate lines.

Single Pass Instanced stays out of reach: HDRP issues every draw twice with `STEREO_INSTANCING_ON`, and a shader
without that variant draws both instances into the left eye. The game was built without XR, so none of its shaders,
HDRP's own included, has those variants, and there is no per-material fallback.

Texture array slices. HDRP allocates every screen-sized target with `TextureXR.slices` slices. `XRSystem`'s constructor
sets it to 2 whenever an XR display exists when the pipeline is created, and nothing lowers it. In MultiPass only
slice 0 is used. The pipeline is normally created before the plugin starts OpenXR, but one recreated afterwards (for
example by a quality level with another asset) would carry a second slice in every target, roughly doubling HDRP's
render target memory. `XrMaxViewsPatch` makes `GetMaxViews` return 1 with MultiPass. `XRSystem` takes the larger of that and the current
value, so this only helps while the slices are still 1; lowering them at runtime would pair existing two-slice
targets with new one-slice ones in one render target bind, which D3D11 refuses. If they are 2 anyway, the log says so
(`HDRP render targets have 2 texture array slices ...`), and `Render info: ... texture array slices N` tells which case
it is.

XR settings in the HDRP asset (`HdrpXrSettings.Update`): the occlusion mesh (the hidden area outside the lenses) is
only drawn if the asset's `xrSettings.occlusionMesh` is on and the runtime supplies one; the mod switches the flag on.
Camera jitter (`xrSettings.cameraJitter`) is off by default, and in XR HDRP then leaves the jitter out of TAA, which
only blurs: the washed-out TAA from the UI section. With TAA selected the mod switches the jitter on.

Effects that are wrong in a headset (motion blur, depth of field, lens distortion, chromatic aberration, Panini
projection) are switched off for the VR camera through the quality volume (`[Bild] VrUnpassendeEffekteAus`). The Hab
camera has no custom frame settings, so depth of field is allowed there; at full resolution per eye it is among the
most expensive effects, if a volume uses it.

Measuring. Neither the runtime nor `FrameTimingManager` reports GPU time, and HDRP's profiling samplers are compiled out
of release players. The mod opens a `CustomSampler` in a BeforeRendering pass and closes it after post-processing
(`GPU timer: ...` says once whether Unity's recorder works in this player; if it does, the frame time line gets
`GPU both eyes`). The frame time line also gives how often HDRP culls per frame and how long it takes (Harmony timer on
`HDRenderPipeline.TryCull`), physics steps per frame, garbage collections and managed memory. `Render info` lines, 3 s
after the rig follows a new camera, list the frame settings in effect, the active post effects, the occlusion mesh,
realtime shadow lights and planar probes, the asset's settings (as JSON) and once the timing settings (target frame
rate, fixed step, incremental GC). The game's `boot.config` already turns incremental GC on (`gc-max-time-slice=3`)
and graphics jobs (`gfx-enable-gfx-jobs=1`).

The frame time lines need `Debug/Diagnose` or `Anzeige/Leistungsanzeige`. The latter also shows the numbers in the
headset, in the upper left of the visor and menus (`VrPerformanceOverlay`, a canvas of our own that `VrCanvases` attaches
to the UI camera): fps, the headset's rate, the share of frames that missed the best rate seen, the main thread's game
logic and render times, the resolution and whether eye sharing is on. Comparing settings only works near the edge:
once the runtime halves the rate (Virtual Desktop reports 45 Hz), every frame takes 22.2 ms whatever was saved. The
first eye sharing test ran at 1.15x and 1.25x, all of it at 45 Hz, and showed no difference for that reason; culling
went from twice per frame (about 1 ms) to once (about 0.65 ms) and two shadow atlases were reused. With Virtual
Desktop's Synchronous Spacewarp switched off the runtime keeps 90 Hz and the frame rate shows what the game manages.
The second test (i7-7700K, RTX 4070 Ti, 2688x2880 per eye):
- Bay, 1.0x: 77 fps and 7 % missed with eye sharing, 69-73 fps and 28-33 % missed without. Game logic and rendering
  took about 6 ms each on the main thread. 0.5x, 0.7x, 0.8x and 1.0x all gave 13.1 ms per frame: in the bay the main
  thread sets the pace, not the GPU.
- Hab, 1.0x: 83 fps with, 84 without, about 3 % missed either way; game logic is only about 3 ms there.
No visible differences between the eyes. `AugenTeilen` is on by default since.

Where the main thread's time goes: `VrFrameProfile` puts a marker before every step of Unity's player loop (and after
each phase's last) that takes a timestamp, and logs with each frame time line a `Frame steps` line: the steps that
took the most per frame (`Update.ScriptRunBehaviourUpdate`, the game's ECS groups, `PostLateUpdate.FinishFrameRendering`
where HDRP renders, ...) and the phases' totals. The step that holds the wait for the headset shows up there too. The
game's ECS world rebuilds the player loop, so the markers are checked once a second and put in again.
`VrRenderProfile` splits HDRP's part (`FinishFrameRendering`) further, as a `Render steps` line: per eye render
request the time for building the render graph, compiling it and executing its passes, the passes that take the most
by name, and the other cameras' requests (the UI camera). First result in the full bay (0.7x, eye sharing on): HDRP's
render takes 7.8-8.3 ms, the two eye requests only 3.4-4.0 ms of it (building the graph 1.6-1.9, compiling 0.2, passes
1.2-1.4; no single pass above 0.3 ms), culling 0.6-1.2 ms. The passes only record commands and queue the draws; Unity
works through the queued draws (sorting, batching, setting up each draw) in `ScriptableRenderContext.Submit`, so the
line also has HDRP's whole render, its Submits (a transpiler on `HDRenderPipeline.Render`) and the rest, plus whether
the SRP Batcher is on (HDRP sets it from its asset when the pipeline starts).
Second result, same place: HDRP's render 7.1-9.1 ms = eye requests 3.6-4.2 + Submits 2.3-3.0 (two per frame) +
culling 0.6-1.2 + rest 0.6-0.7, so it is fully accounted for. The SRP Batcher is on in the game; switching it off
(with a test key, since removed) changed nothing measurable on the main thread (Submits 2.3-2.5 ms with it, 2.3-3.0 without, at a load that varied
more than that). The line now also has Unity's draw counters per frame (draw calls, batches, SetPass calls, shadow
casters, triangles; a release player keeps these) and the main and render thread times where the player has them.
DirectX 12 (`-force-d3d12`, for native graphics jobs that spread the render thread's work) is no way out either: the
player starts on D3D12 and the OpenXR session runs, but HDRP's pipeline fails to start every frame (`Kernel
'KSampleCopy4_1_x_8' not found` in `GPUCopy`'s constructor), so nothing is drawn. The game's build holds its compute
shaders for D3D11 only.

Two more measurements with test code that is gone again. The game's ECS systems (timed per class through
`SystemBase`/`ComponentSystem`/`JobComponentSystem.Update`): 316 systems together 2.0-2.4 ms per frame in the bay,
4.6 ms when busy; the largest is `LynxCopyTransformsSystem` with 0.6-0.85 ms, nothing else above 0.2 ms, so there is
no single system worth making cheaper. Fewer job workers (`JobsUtility.JobWorkerCount` 2 or 4 instead of Unity's 7):
the Submits took about 25 % less per draw call (0.36-0.43 against 0.53-0.56 µs), the frame time perhaps 0.5 ms less,
within the noise of the scene. The bay draws 3,500-5,100 draw calls per frame for both eyes, with 1,100-2,500 shadow
casters.

### Alternate eyes

The main thread's render cost is per eye, so `VrAlternateEyes` (`[Rendering] AugenAbwechselnd`, F11) renders one
eye per frame, the left and the right in turn, the way Luke Ross's R.E.A.L. VR mods and UEVR do for games that are
limited by the processor:
- After `XRSystem.SetupFrame` the other eye's (Camera, XRPass) entry is taken out of the frame's passes (the list
  SetupFrame returns is `framePasses` itself) and put back before `ReleaseFrame`, which returns the passes to their
  pool. With one eye left, `VrEyeSharing` does nothing that frame.
- In `endFrameRendering` the rendered eye's target is copied into a texture of ours, and the other eye's texture from
  the frame before goes into its target (`CopyTexture`, the target's slice). Both eyes render once before it starts
  and again after the target's size or format changed.
- The runtime has to know the copied image is older: OpenXR submits each view with the pose it was rendered with,
  and the compositor turns the image to the current head pose. `VrAlternateEyesFeature`, an OpenXR feature added to
  the settings before the loader starts (`VrXr.AddAlternateEyesFeature`), hooks `xrGetInstanceProcAddr`
  (`HookGetInstanceProcAddr`) and so `xrEndFrame`; the hook hands on a copy of the frame end info whose skipped view
  has the pose and field of view it had when it was rendered. Offsets are those of a 64 bit build
  (`XrCompositionLayerProjectionView`: pose and fov at 16, 44 bytes, 96 bytes per view).
- Which eye a frame skipped reaches the render thread, where Unity calls `xrEndFrame`, through a plugin event in the
  frame's commands (`CommandBuffer.IssuePluginEvent` with a delegate's function pointer).
- The hook survives a reload of the plugin (the OpenXR instance does) and finds the current plugin's handler through
  `AppDomain` data. The feature is only added when VR starts, so the option needs VR started with a version that
  has it.

First test in the bay (0.7x, 7 job workers, same scene right before and after F11): 54 fps and 100 % missed at 90 Hz
with both eyes, 63 fps and 24 % missed alternating; HDRP's main thread time 7.4 ms against 4.3 ms, 5,100 against 2,700
draw calls. No visible problems in a first look; the runtime got no depth for the views, so the old pose is all it
reprojects with. Game logic (about 9 ms busy) is now the larger part.

The mod's own main thread cost is small (estimated 0.2-0.5 ms per frame). The largest item was `VrCanvases` scanning
every canvas including prefabs (`Resources.FindObjectsOfTypeAll`) twice a second and allocating an array per inactive
canvas; it now scans scene objects only and walks the parents.

Ideas not done yet, for after the measurements:
- HDRP's software dynamic resolution (`DynamicResolutionHandler`, XR-aware in 10.9, upscaling with CAS or Catmull-Rom)
  instead of `eyeTextureResolutionScale` below the maximum: no reallocation and no video memory spike per change, so
  the bay and the Hab, or an automatic controller, could change the resolution from one frame to the next. `VrUi` would
  have to draw with the final viewport instead of `actualWidth/actualHeight`.
- The desktop mirror is blitted every frame (`XRSystem.RenderMirrorView`, 0.1-0.3 ms); it could be switched off with
  `SetPreferredMirrorBlitMode`, at the cost of the game window (and the F8 window dump) staying black.
- Our AfterPostProcess pass makes HDRP render post-processing into an intermediate target and copy it once more per eye
  (`HDUtils.PostProcessIsFinalPass`).
- Passes that run per frame setting even when nothing uses them (rough distortion and refraction color pyramids,
  low-res transparency, Stop NaNs) could be switched off in the VR camera's frame settings once the render info shows
  they are on and a scan shows no material needs them.

## Roadmap
1. Inventory – done
2. Foundation (BepInEx, plugin, camera hook) – done
3. Seeing VR (stereo, head tracking) – working
4. Playing VR: controllers, tools in hand, bindings – flying done, aiming with the hand in progress
5. Using VR: HUD as visor, menus with the right controller (no pointer yet) – in progress
6. Comfort and performance

## The body's hitbox
The player collides as one sphere of radius 0.32 m on `Player Collider`, centered on the player and so on the head (a
trigger sphere of 0.5 m, `PlayerTouchTransferCollider`, sits on it and stays). In VR `VrHitbox` makes it 0.22 m and moves
it 0.1 m towards the legs, which have no collider, and 0.07 m back, so it reaches 15 cm ahead: airlocks were a tight fit. The body's center of mass is kept.
## Steadier tools
`VrToolSteady` filters the turn of cutter and grapple: within 0.5 degrees of the filtered turn it closes `(angle / 0.5)^2` of the gap, the micro filter of the ITR 2 aiming mod, and always follows with a lag of 40 ms for some weight in the hand. The aim uses the same turn.
With extended tool physics the turn then goes through `VrToolWeight` (a damped spring, 800 N/m, 0.85 of critical damping, at most 20 cm and 50° behind the controller, for `Steuerung/Werkzeuggewicht` kg, 5 by default; it moves the tool's place too, and the hand with it: `VrToolWeight.Grip`, used by `VrAim`, `VrHands.Pose` and the collision) and `VrToolCollide`: oriented boxes around the parts of the tool's model (shrunk to 0.85), tested with `OverlapBox`; the tool turns towards the controller in 2° steps and stops before the first that goes into something. What it went into gives the way out from `Physics.ComputePenetration` (a disabled probe `BoxCollider`); within 15° of straight on it holds, further off it is turned out along the surface at 15 to 270°/s (from 15 to 45°). Still in something, it moves back along itself with the hand, up to 20 cm (`HoldBack`). Not run the frame before (the tool put away), each of the three starts afresh at the controller.
Tilting the left controller to roll still gave thrust although it is measured at the wrist: 8 cm behind the grip is an estimate, and the arm moves along. So the offset counts 2.5 mm less per degree the hand is tilted from where the trigger was pressed, at most 15 cm (`VrControls.ThrustOffset`). With the measured anchor (above) that is 1 mm and at most 5 cm.

## The collection (0.32.0, reworked in 0.32.1)
Things to take home: the ghost ships' AI nodes (`VrAiNode`, `VrAiNodeInventory`, `VrAiNodeMail`), a radio
(`VrRadio`, `VrRadioModel`, `VrRadioMusic`, `VrContactShadow`) and LYNX's messages (`VrModMail`, `VrMoraleMail`).
`VrCollection` keeps what a save has collected.

**Never in the save.** Everything lives in the mod's config. The mod's messages are in the game's inbox only while
`HabNarrativeMessageButtonController.RefreshMessages` builds its list: a prefix puts them into the profile's
`NarrativeInventory`, a Harmony finalizer takes them out again. It is a finalizer and not a postfix so that an
exception in the game's list building cannot leave them in the inventory, which the game writes to the save. Opening
one is not handed to `NarrativeItemSystem.ProcessOpenedNarrativeMessage`.

**For each save on its own (0.32.1).** A profile is known by `PlayerProfile.ProfileName`: the game keeps the names
unique (`PlayerProfileSaveLoadManager.IsProfileNameUnique`) and names the save's file after it
(`SaveFile.MakePlayerProfileFilePath`), and there is no other id in the profile. Each profile has a config section
`Sammlung <name>` (`VrCollection.Section` writes what BepInEx does not take in a section name as `%` and its code). A profile deleted
and made again under the same name finds the old one's collection. Free play runs on a profile named `FreeMode`.
The keys 0.32.0 kept for all saves under `[Experimente]` (`KiKnotenSammlung`, `KiKnotenImRucksack`,
`KiKnotenAbmahnung...`, `RadioGesammelt`, `RadioWurf`, `MoralMitteilung...`) are bound no more; BepInEx leaves them in
the file as orphans. Settings that are not a save's state stay under `[Experimente]` (`RadioPlatz`, `RadioChance`,
`RadioAbStufe`, `KiKnotenPlatzGross`, `KiKnotenStrafe`, ...).

**Booked when the shift ends (0.32.1).** A node or the radio put in the backpack is only noted in memory
(`VrCollection.NoteNode`, `NoteRadio`). How a shift ends in the game:
- The regular end goes through the shift's summary (`PostMissionScreen`). Closing it calls
  `PostMissionScreen.EndShiftAndLoadHabAsync`, which in a career loads the Hab
  (`SceneLoader.LoadHabForPostShiftAsync`); on that way `SceneLoader.PreTearDown` saves the profile and the ship
  (career and destination Hab). The mod books in a prefix on `EndShiftAndLoadHabAsync`, just before that save, with one
  write of the config.
- Every change of scene starts with `SceneLoader.StartProcess`. A prefix there drops whatever is still noted: after a
  regular end nothing is, so what is left belongs to a shift left for the title or another save. Closing the game
  drops the notes with the process.
- The Hab is loaded additively next to the bay; going back to work unloads it (`UnloadHabAndResumeShiftAsync`) and the
  ship stays as it is. A shift left for the title gives the ship as the game saved it before, so a node taken in it is
  on the ship again, and the radio is put back (below).
- Free play and the weekly ship have no Hab: `EndShiftAndLoadHabAsync` loads it only for
  `GameSession.SessionType.Career`, and no other caller asks for a Hab start but a career profile's load
  (`TeleportUtils`, `LevelSelectButton.m_ForceHabStart`, which is serialized and was not checked in the assets). So
  the notes are booked in a career only (`GameSession.CurrentSessionType`), and dropped at the end of any other shift:
  booked into the `FreeMode` profile, the radio would count as collected for good and never float in a free play
  ship again.
The inventory row counts booked nodes only.

**AI nodes.** A node's part is called `SM_Props_AI_Node_Regular` whatever its kind; the kind is told by its drawn
mesh and size against the three prefabs. A node comes off with the grapple held on it for
`Experimente/KiKnotenGreiferSekunden` (4 s; 6 s in 0.32.0): `RemoveHierarchyJointsEvent` makes the game give it a
hierarchy of its own, so it is no longer part of the ship's structure (otherwise the barge lights the whole ship
red). In 0.32.0 a hand also pulled a node off (`VrPullOff`, 5 to 6 s); that made taking one too easy and is gone
(Raik, 2026-11-22), and with it the mod's own body for a node and its later separation. Over the shoulder is asked as for the things to collect (`VrShoulderStow.Over`: the zone sits on the body
and the held thing reaching into it is enough); 0.32.0 asked for the hand in a zone that turned with the head. With
the shoulder stow off, the primary button of the holding hand collects. A kind whose prefab does not load is left out
until the game starts again and stays in the save's collection.

**Radio.** In the ship it is the mod's own loose body, no entity of the game's, so the game's save does not know it.
Whether a ship has it is rolled once and kept in the save's section (`RadioWurf`, seed and ship name). `VrRadio.Ship`
looks at the ship each time it stands ready again (`ModuleService`: a manifest, no spawning or despawning): the same
ship built again has the radio back if the roll says so and it is neither floating there nor the save's nor noted in
this shift. In the Hab it stands at `Experimente/RadioPlatz`, or at a built-in place where that is empty: BepInEx
keeps an empty value once written to the cfg whatever the entry's default is, so the built-in place cannot be the
default. Its model and texture are read from the DLL as a save is loaded (`VrRadioModel.Warm`), not in the middle of
a shift. Materials found among the loaded ones (`VrRadioModel.LitTemplate`, `VrContactShadow.Template`) belong to a
scene's assets and are unloaded with them, so they are looked for again whenever the one kept is gone.

**Radio music.** See the comment in `VrRadioMusic`: the shift music is a Wwise music switch by the global state
`Main_Flow`, which has no branch for the Hab, so the radio sets `Main_Flow` to `Level` while it plays and puts it
back after. The Hab's own background plays on the emitter `state_mainFlow_HAB` is posted on; a prefix on
`AkSoundEngine.PostEvent` remembers that emitter to turn it down. (0.32.0 also logged the first 150 sounds in the Hab
by name, read from the game's `SoundbanksInfo.xml`; that diagnosis is gone.)

**Open: a read message without LYNX's group.** A read mod message is shown in the group of LYNX's own read messages
(`VrModMail.AdoptLynx` takes the category from a read message whose category's name says LYNX). A save that has read
none of LYNX's messages yet has no such group, and the read mod message is then not shown at all until one exists.
Proposal, not built: keep it among the new messages until the group exists.

## Demo charges: the game's limit (0.32.1)
In the game's data (`Default_DemoChargeControllerAsset`) the limit is 15 and 5 charges are carried (`MaxCarryAmount`,
raised by upgrades; the limit is not), so the limit is only reached after buying more charges at the kiosk in the same
shift. `Experimente/SprengsatzLimit` sets a smaller number for the mod's own check (never more than the game's; 0, the
default, is the
game's number). With as many out as may
be, *Automatisch* hands out no further charge (`TakesOut`); *Manuell* does, with the warning, and that charge stays
loose until fewer are out again (`Reactivate`, the oldest loose one first). The game's detonation sequence
(`DemoChargeDetonationSequenceSystem`) takes every entity with `DemoCharge`, oldest first, so a loose surplus charge
goes off with the others; keeping it out of that is not built.

The game allows `IDemoChargeControllerData.InWorldLimit` charges out at once and asks before it places or throws one
(`DemoChargeController`: `mDemoChargeQuery.CalculateEntityCount() >= InWorldLimit` gives `InWorldLimitReached`: a
sound and the HUD's line for it, `InWorldLimitUIController`). A charge taken into the hand as a thing of its own
(`VrChargeByHand`) is one of the counted entities already, so the mod asks `count - 1 >= InWorldLimit` when it is let
go at a wall, since 0.32.1 with either way of placing (before, only *Automatisch* asked). At the limit:
- the charge does not go on;
- it does not cling by itself either: the `Sticky` on its hierarchy parent, which the mod removes while a hand holds
  the charge, is not given back, and is kept (`LeftLoose`) until a hand takes the charge again;
- the game's warning is shown with the mod's text in it (LYNX allows at most so many active charges, further ones are not
  armed for now; with a charge in the hand also: stow it, lost ones are billed). It is written into the game's own
  label in a postfix on `InWorldLimitUIController.ToggleWarnings`, which also sets the controller's time left
  (`mRemainingTime`) to 3.5 s; a `CanvasGroup` the mod puts on the label fades it over the last half second. The
  label's own text is put back at the game's next call of it.

### Only the back clings (Manuell)
The game makes a clinging part fast in `HierarchyCollisionListener.HandleECSCollisions`: a part whose hierarchy parent
has `Sticky` is turned to the contact's normal, set on the surface and jointed, whichever side met it. With the
charges placed by hand (*Manuell*) a prefix leaves that call out for a demo charge that did not meet the wall with its
back, or tilted more than 45 degrees against it (`Experimente/SprengsatzHaftWinkel`, 0: any side): it bounces off and
keeps its `Sticky` for a later touch. The normal handed over is the same for both parts of a contact, so which side
met the wall is told by where the contact lies against the charge's origin, which lies between back and front. A
charge held to a wall by hand goes on under the same rule. With *Automatisch* nothing changes.

`Physics.RaycastNonAlloc` returns any of the hits along a ray, not the nearest ones: with more colliders along the
ray than its array holds, the nearest can be missing. The charges' aimed ray over the game's whole reach
(`VrChargeByHand.FirstHit`) therefore asks `Physics.Raycast` for one hit at a time and goes on behind the mod's own
shapes.

## The new body (0.31.5, a prototype)
`VrSuitLocal` draws the mod's own suit in place of the game's body in a shift: Raik's model (made with Meshy, fitted
in Blender), the body without arms plus helmet and visor, with the game's own arms as they are. Their round cap at
the shoulder sits in the body's side like a ball joint, so nothing of the suit has to follow the arms. The texture
carries no LYNX logo; the earlier suits that did are gone, and so are the ones with sleeves of their own.

The files are the mod's own, not the game's: `Anzug-Koerper.suit`, `Anzug-Helm.suit`, `Anzug-Visier.suit` (meshes in
the mesh space of the game's `geo_suit`, with skin weights for its bones; knees, feet and toes have joints of their
own in the file), `Anzug-Farbe.png`, `Anzug-Normal.png` (4096, the ripstop fabric baked in) and `Anzug-Maske.png`
(metal, occlusion, smoothness). A release ships them in `BepInEx\plugins\ShipbreakerVR\Anzug` (`SUIT_DIR` of
`tools/build-release.sh`); `BepInEx\ShipbreakerVR-suit-local\Originalarme` goes first where it is there, for trying
other files. Without the files, or with *Body* set to *Game's body* in the VR options (`Bild/Anzugqualitaet = Aus`),
the game's own body shows; *None* (`Keiner`) hides `geo_suit` as well, only the arms and hands draw. Raik
(2026-12-06) took the switch for doing nothing: it had only *Off* (the game's body) and the new body, and from the
head both are an orange suit below the chest; the log showed it switching each time. Hence the third value and the
plain names; the names in the .cfg stay.
With three values Raik saw *New body* spring on to *None* (log 17:44: the suit dressed and at once hidden, three
times): one press went two values on, which with two values had looked like doing nothing. The game's
`OptionEntryList.Update` steps at most once a frame and repeats a held stick only after 0.8 s, so the second step
comes from elsewhere; `VrOptions.TryStep` now holds back a second step of the same row within 0.2 s and logs every
step with its callers ('Options list ...'), to find the source. Raik's test (18:04) found it: both steps come from
`OptionEntryList.Update`, the second two frames after the first but 1.1 s later, since building the new suit stops
the game that long; the stick still pushed then counts as held past the first repeat (0.8 s). Time alone did not hold
it back, so a second step within 5 frames is held back too.

`geo_suit` stays and only stops drawing, so the game keeps switching it as before and the suit follows. The helmet
hangs on the head bone and, for the player wearing it, only casts its shadow, since the camera sits inside it. The
thruster pack is the game's own, hung on the chest bone by `VrBackpack`; the suit model has none of its own on the
player (it had one until 0.32.1, under the thruster pack). The mannequin and the mirror by the kiosk (`Showroom`) are
local test tools and off in a release.

Known, to be reworked: parts of the suit go through each other with the arms hanging down, and in a deep crouch the
cloth over the knee pads stretches.

## The suit and a new player (0.32.1)
The game makes a new `Player` with new bones at least with every level it loads (a new ship). `VrSuitLocal` builds its meshes, its own
joints and the arms' caps on the bones of the body it first dressed; kept for the next player, the suit hung on
destroyed bones and did not draw. It now remembers the `geo_suit` it was built on and builds again for another one
(log: `Local suit: a new body, the suit is built again on its bones`). Materials and textures do not depend on the
body and are kept.

## VTOL: the thrust reference turns with the body (experiment)
With VTOL the thrust is the left hand's offset from where it was when the trigger went down. That reference was a
point in the room (tracking space): turning round physically with the trigger held, the hand goes round with the body
and away from it, which gave thrust and turned it (Raik, 2026-11-22). A reference that follows the headset instead
would turn with every look to the side.

`VrControls.TurnReference` tells the body's turn from the head and the left controller together, since there is no
tracker on the body: each one's turn about the up axis since the trigger went down (the twist of its rotation,
counted on from frame to frame), and of the two the smaller one where they go the same way. By that angle the
reference goes round the neck (below the tracked head, `VrTorso.NeckFromEye`), and the reference pose for rolling turns
with it. Only while that angle changes faster than 8 degrees a second does the reference also move along with the
neck; it does not follow the head otherwise, because the thrust's deadzone can be a centimetre (Raik's) and every
sway of the head would be thrust. `VrTorso`'s heading was not used: it follows the hands with a 10 degree dead band
and stays within 40 degrees of the head, so it lags a turn and moves with a long look aside.

Known to fool it: head and left wrist turning the same way without the body (the reference then goes round by the
smaller of the two), and rolling the hand with the controller pointing steeply up or down while the head turns the
same way. `Experimente/SchubReferenzDrehtMit = false` gives the reference in the room back. The log says how far the
reference went round when the trigger is let go after more than 15 degrees (`Controls: with the thrust held ...`).

## The tool line runs through the fist
A hand that held a tool's line held one point of the chain (`ToolLine`), at the controller, and the line bent right in
the hand. A fist is now a tube for it (Raik, 2026-11-22): two points next to each other are held, 5 cm either side
of the fist's middle (the hollow between palm and closed fingers: 3.5 cm out from the controller's place along the
palm's normal and 1.5 cm towards the finger tips, `Experimente/LeineFaustTiefe` and `LeineFaustZuFingern`; at the
controller's own place the line ran through the palm, at `VrClimb.PalmPoint` through the closed fingers) along the way through the fist, which is across the drawn hand (square to the palm's normal and
to wrist-to-knuckles; without the drawn hand the grip pose's forward, OpenXR's axis of the closed fingers). Which
end is towards the hip is fixed as the hand takes hold, by the way the line lies there. The link between the two
points is not worked on (both are held) and is drawn straight instead of as part of the Catmull-Rom curve; the line
inside the fist counts as 10 cm of line. A pull of the hand goes to the tool from where the line leaves the fist
(`VrToolLine.ToolSide`). `ToolLine.Step` and `Spread` take any number of held points for this.

Taking the line: within 18 cm of the fist's middle (12 before), and a grip that closed up to 0.25 s ago still takes
a line the hand comes to (before, only in the frame the grip closed).

## Stripping devices by hand (experiment)
The devices one strips for a part of the truck (computer terminal, data bank, comms array, power junction and the
like) are interactables of the kind `SalvageShort_InteractionTypeAsset`: the prompt's button held for a second
completes the interaction, the part comes out and the device is wrecked. What a hand holds of such a device is its
`VOL_Interactable`, a trigger volume, not its mesh. `VrPullOff` completes the same interaction (`StripNow`:
`Complete()` and the `ProgressComplete` event) in three ways, and the button does nothing while a hand holds the
device:

- one hand on the ship, the other holds the device and pulls away from its hold, 1.5 s;
- one hand on the device, the other closed within 25 cm between the controllers (about 20 cm between the hands), on
  the device as well or beside it, and the two go apart by 8 cm for 1.5 s, whichever of them pulls. With both on the
  device, the hand that came later is held free of the body, so it pulls without moving the body;
- three blows of the fist (`VrDevicePunch`, `Experimente/GeraeteSchlag`): a closed, empty hand that comes onto the
  device at 1.5 m/s or more, measured in the rig so the body's flight does not count. The fist has to be closed before
  it arrives: a grip closed within 0.25 s of touching takes hold instead (`VrClimb.CatchTime`).

The log names each step (`Pull off: the device in the ... hand: ...`, `Device punch: ...`), also a fist that came on
too slowly, with its speed.

## Prompts where a button does it (0.32.1)
Rule (Raik, 2026-11-23): where an option switches the hand's way of doing something off and a button does it
instead, the game's prompt for that button shows.
- *Stow over the shoulder* off: an AI node or the radio in a hand is collected with A or X. They are the mod's own
  things and have no interaction of the game's, so `VrStowPrompt` fills the game's prompt widget
  (`InteractionUIController`: button picture, action, name) while a hand holds one and the game shows no prompt of
  its own. The widget is switched on by the game at an interaction's `Init` and off at its end and filled only then,
  so in between the mod can use it; its labels read their localized text again as it comes on (`OnEnable`), hence
  the mod clears their IDs and writes each frame.
- *Holding on* off, or the tools not aimed with the hand: levers and push buttons are offered from the view and used
  with A, so `VrLeverPrompt` no longer hides their prompt then (it did whenever VR ran).
- The other way round: a demo charge on a wall and a device to strip are worked by the hand that holds them, and the
  button does nothing meanwhile, so `VrLeverPrompt` hides their prompt for that time (`PulledByHand`).

## The placed steps run twice a frame
`VrCamera.FollowGameCamera` places the rig in `LateUpdate` and again in `Application.onBeforeRender`, and both call
`VrFrame.RigPlaced`, so every step in `PlacedSteps` runs twice a frame: once with the pose of the frame and once with
the latest one right before rendering. A step that counts time or looks for an edge has to do so once a frame
(review, 2026-11-23). `VrPullOff` counted `Time.deltaTime` in both passes, so its hold times ran twice as fast as
their numbers said (the "3 s" for a device took 1.5 s, the log said 3.0); `VrDevicePunch` saw the hand's speed of the
second pass, next to nothing, and missed blows. Both step once a frame now (`steppedFrame`), and the pull times are
halved in the code so they stay what was felt and approved in the headset: 1 s for a thing on a wall, 0.5 s for a
poster, 1.5 to 2 s for a demo charge, 1.5 s for a device.

## The empty hand's fist follows the grip (0.33.0)
Raik, 2026-11-23: the fist of an empty hand that holds nothing closes as far as the grip's button is pressed, no longer
all at once (`VrHands.Curl`, the hand that is `free`; `VrInput.Squeezed`, from 3 % to 90 % of the travel). It is one
pose all the way from the loose hand (`IdleBend`) to the fist (`ToolBend`): before, the fist came on at the grip's
press point and ran from the animation's pose, which is not the loose hand. `Grip.Down` (0.5) still decides holding
on, drawing tools and the fist's blows.
- Closed up to a quarter the fingers are still kept out of things as the loose hand's (`KeepOut`), fading out up to
  half; closed further they are not, as the fist never was, and what held the hand back for them goes back to nothing.
- Lying flat on a surface and right at a button win over the grip's travel, also while the hand comes off them, so
  letting go of a hold opens the hand as it did.

**Taken out again, for the next release** (Raik after three headset tests on 2026-11-23: "not working optimally yet,
we take the finger gestures out again for now; the dynamic closing stays"): fingers that follow the controller's
touch sensors (index finger out off the trigger, thumb out and thumbs up off the buttons, the stick and the thumb
rest) and the stiff index finger that pushes buttons and pushes the body off a wall. The whole state is the branch
`idea/finger-gestures` (56e4dbc), with a local trace of the sensors on `idea/finger-gestures-test`. What was learned:
- Virtual Desktop sets the touch usages of the trigger, A/X, B/Y and the stick. The thumb rest's
  (`/input/thumbrest/touch`) is named by Unity's Oculus Touch profile (OpenXR plugin 1.2.8) but not bound; an action
  added to the profile's map in a prefix on `OpenXRInput.SendToOpenXR` brings it, and Virtual Desktop sets it too.
- Raik's wish: a finger is out only when it is clearly and on purpose out of the sensor's field; with half signals it
  stays laid on, and nothing may wobble with a loosely held controller. A thumb on the thumb rest is down.
- His right controller's stick sensor told of a touch for 41 s on end, through clear lifts of the thumb; the left
  one's let go within 0.15 s. Leaving out a stick that still tells of a touch after the thumb lay on the thumb rest
  for 0.75 s made the lifts count in the trace, but it was still not good enough in the headset.
- The stiff finger did push the body off (176 N with the controller 7 cm further in, of 250 N at most).

## A light smoothing of the hands (0.33.0, for the trailer)
Raik, 2026-11-23, for the trailer's videos: hands held in front of the face tremble, and it shows. Every controller
pose read through `VrInput` is smoothed a little (`Experimente/HandGlaettung`, 1 by default, 0 for none, up to 3):
within 2 mm and 0.8 degrees (times the setting) the pose follows slowly, beyond that the faster the further it is
behind (`VrToolSteady.Follow`), so a hand moved at 1 m/s lags under a centimeter and a tremor of 1 mm at 10 Hz shows
less than half. It is the filter that steadies a hand with a demo charge, with the same rigid step for the grip and
the aim pose, so hand, tool and beam stay together; the charges' stronger steadying goes first.
**It may be taken out again** before 0.33.0 is released: it was made for the videos, and it puts a little lag on
aiming and climbing for everyone. Ask Raik before the release.

- **Hold A to skip** (Raik 2026-11-26): the text before the campaign's desk is skipped by holding Space through `HotkeyHandler` (Assembly-CSharp), which reads the keyboard itself (`Input.GetKey`), not InControl, so A (Confirm) never reached it. `VrHotkeySkip` replaces its `Update` for Space while VR runs: Space or the right A held (outside gameplay), same down / held / up events. Log: "Skip: A held as Space on ...".

- **Thumb over edges** (Raik 2026-11-26, a picture of the thumb flat in the air past an edge): `VrHands.ThumbOverEdge` finds the thumb's first bone whose end has no surface under it (as `OverEdges` for the fingers) and bends its joints from there towards the palm over 0.15 s: CMC 10°, MCP 40°, IP 55° (about two thirds of the measured ranges, MCP 55–60°, IP 80–90°), as far as it stays out of the surface (`ClawPress`). Log: "thumb's '…' reaches over an edge".

- **Placing the tools on the body** (Raik 2026-11-26): `VrToolPlace`, switch Justierung/WerkzeugPositionAnpassen in the VR options right under "Werkzeuge justieren". On, the grip at the grapple (right hip) or the detonator (left hip), in their zones, takes the hanging tool itself instead of drawing it; it moves rigidly with the controller and stays where the grip lets go, stored as GreifhakenPlatz / ZuenderPlatz ("x y z / pitch yaw roll", body-local as `VrBeltGrapple.BodyAt` / `DetonatorAt`, turn against the heading; mirrored for the left-handed). The grapple's grip ball (`VrToolBelt.GripAt`) moves and turns with it, the detonator's box moves by as much (`DetonatorShift`). The dragging hand is blocked from climbing and handing over (`VrToolFit.Blocks`). Log "Tool place: ...".
- **The wall before the tools** (Raik 2026-11-26): a hand in a body zone (grapple, detonator, charges, cutter) with something fixed within `VrClimb.Reach` (`VrClimb.WallNear`: no rigidbody or a kinematic one, not the player's, not a tool afloat) is in no zone, so the grip holds the wall; to draw a tool, turn a little away. Log "Tool belt: ... the wall comes first".

- **Loading screens as sharp as the Hab's screens** (Raik 2026-11-26: their edges look restless): while `SceneLoader.LoadScreenVisible`, the UI texture is drawn as at a Hab screen (`VrUi`: Anzeige/MonitorSchaerfe times the window, at most 4096 wide, mip levels, trilinear, anisotropic, `MonitorMipBias`). Since 0.34.1 a window less than 1440 high counts as 1440 high (`MinSharpHeight`): with a 1080p window the HUD came out coarser in the same headset. To be brought to other screens step by step where needed. Log: "UI texture ... created" as it changes.

- **No detonator before the charges are unlocked** (Raik 2026-11-26): the game keeps the charges in the loadout but blocks `SelectDemoCharge` (`DemoChargeController.Start`, until `UnlockAbilityEvent` DemoCharge or unlimited charges). While that is blocked, `VrBeltGrapple.HangDetonator` hangs nothing at the hip. Log: "the demo charges are locked / unlocked".
- Skipping (Raik 2026-11-26: "all video sequences with one press of A", station dialogues with Y "one line or one
  speaker after the other"), `VrSkip`: A stops any `LynxVideoPlayer` video (its `StopVideo`, whether or not the game
  lets the gamepad skip it); in the onboarding A does in PlayVideo and Extracting what the game's B/Start skip does
  (to Cloning, the state set before the video stops, else `OnVideoStopped` advances once more; the popups keep A as
  Confirm); the text before the desk (`InputHandlerFrontEnd` "Action - Skip On Confirm") takes A directly. The
  earlier `VrHotkeySkip` (A held as Space for `HotkeyHandler`) is gone: no bundle uses that component. In the Hab, Y
  (not with B held, the diagnostics' chord) stops the line playing now with a `LynxSpeechCancelEvent` for that
  speaker only, so a sequence of lines goes on with its next by itself; in a scene after a shift that is a timeline,
  the timeline jumps to the next clip on a `TriggerableSpeechAssetTrack` and `Hab3DController.mWaitTimeForFade` by
  as much; after the last line (and in a plain speech scene) the clock goes to the scene's length, so it ends as it
  would have. The log tells each skip ("Skip: ...").
- The onboarding's list of the debts (`FeesScreenController`, Raik 2026-11-26: "sped up, so everything stands there at
  once and one only confirms with the thumbprint"): A while it counts up gives it one line a frame (its own way, with
  its sounds), then the total at its end; that last step waits until A is let go, so the press does not also confirm
  the thumbprint, which the game selects as the total ends (`VrSkipDebtList`).
- Tools held back in the tutorial (Raik 2026-11-26: after Weaver says to take the grapple it could not be taken in VR,
  with F3 it could): the hand asked `EquipmentController.IsEquipmentBlocked`, which also counts the tool wheel
  (ToolMenu) blocked, and the tutorial keeps the wheel blocked while it hands out the tools one by one. The game's
  select keys only ask about the tool's own action (SelectGrapple, SelectCutter, SelectDemoCharge, ActivateScanner),
  and so does the hand now (`VrToolInput.Blocked`, log "the game holds the ... back now").
- The HUD in a shift is drawn sharper too (Raik 2026-11-26, after the loading screens: "much better; the same for the
  HUD in the mission"): `VrUi` takes the larger, mipmapped UI texture (`Anzeige/MonitorSchaerfe`) in gameplay outside
  the menus as well. Costs the UI camera's drawing at that size every frame of a shift.
- Bars on the HUD's brackets (Raik 2026-11-26: the scales left and right "are used for nothing"), `VrHudBars`, while
  VR runs: on the left bracket's ticks (the speed under it) a yellow bar of the thrust the game gives now
  (`ThrustController`: `mPrevThrustMagnitude` while Draining with a push this frame and not braking, so keys and
  gamepad count too), 0 to full, 30 % see-through; on the right bracket's ticks (the room's state under it) the air
  pressure where the player is (ECS `AirPressure` on the `SingletonLocalPlayer`, 0..1), full atmosphere at 75 % of the
  scale, its thirds red, yellow, green, 25 % see-through. Children of the brackets (`Bracket_Left_Container`,
  `Bracket_Right_Container`, found from `VelocityUIController` and `RoomInfoUIController`), 9 wide, 3 off the line,
  as tall as the ticks; made on the first `VelocityUIController.Update` in VR. Log "HUD bars: ...".
- Extended body physics, a new option (`Steuerung/ErweiterteKoerperphysik`, off by default; Raik 2026-11-26: "when we
  throw something, be it a tool or an object in the hand, that gives the body an impulse too ... and when the grapple
  falls into its line, that should even out"). `VrRecoil.Throw`: what is thrown pushes the body back by its mass times
  its speed against the body over the body's mass (`VrClimb.BodyWeight`, 50 kg, 100 kg with extended world physics,
  the same the tool's line pulls with, so the line catching a thrown tool about cancels it). At the three throws: a
  firmly held part (`VrClimb.Throw`), a tool let go (`VrLooseTools`, its 5 kg or the detonator's 1.5 kg), a demo
  charge let go by hand (`VrChargeByHand.ThrowFrom`, 1.6 kg). While a hand holds on to something the hold takes it.
  Log "Recoil: ...".
- Body weight, an option of its own under the body physics (`Steuerung/Koerpergewicht`, 100 kg, 50–150; Raik
  2026-11-27: "the body weight as its own option, so that throwing always acts on a 100 kg body"). With extended
  world or body physics the body weighs that everywhere the mod pushes or pulls it (`VrClimb.BodyMass`: throwing,
  the tool's line, climbing, pushing parts); without either the game's 50 kg. Before, body physics alone left the
  game's 50 kg, so a throw pushed twice as hard as with world physics.
- Body weight back to two steps (Raik 2026-11-27: "extended body physics on: 100 kg, off: 50; 150 is not needed"):
  no slider; `VrClimb.BodyMass` is 100 kg with extended body physics, otherwise the game's 50 kg, also with extended
  world physics (before, world physics gave the 100 kg). Throwing, the tool's line, pushing parts and the climbing
  momentum go by it; the arm and catch forces of climbing keep their own 100 kg (`ClimbContact`).
- The local mirror washed out light red (Raik's screenshot 2026-11-27): it copies a loaded HDRP/Unlit material, and
  that time it was the additive glow `M_FX_Glow_Red_01`; with its keywords gone its blend states stayed, so the
  mirror's picture was added onto the bay. `Mirror.Look` now prefers an opaque one and makes the copy opaque
  (surface type, blend, depth write, queue Geometry). Log "Local suit: mirror ... made opaque".
- Tool places as Raik fitted them, the standard (2026-11-27, "a little more comfortable for the hands"):
  `SprengsatzHaltung` "-15.6 -2.5 2.9 / -21.8 -142.2 -10.4" (before empty), `ZuenderHaltung` "-2.7 -9.8 -3.3 / 18.1
  -8.9 6.0" (before "-1.8 -13.0 -3.3 / 15.7 -20.5 -5.5"), `GreifhakenPlatz` "33.0 -72.2 -10.4 / 58.8 11.0 28.2" and
  `ZuenderPlatz` "-27.1 -76.1 3.4 / 44.2 41.4 17.5" (before empty, the mod's own places). Cutter and grapple in the
  hand were already his. Stored entries stay as they are; deleting one gives the new standard.
- The cutter with the second hand on it, steadied for real (Raik 2026-11-27: "it moves just as without the hand"):
  before only its turn, within 1.5° and with 0.1 s lag, little more than with one hand (0.5°, 0.04 s), and its place
  not at all. Now (`VrToolSteady`) the turn within 3° and with 0.3 s lag, and the place too (`Place`, within 2 cm,
  0.25 s lag, before the tool's weight and collision), so it moves clearly slower and a precise cut keeps its line.
  Still only with extended tool physics (the second hand takes hold of the tool only then). Log "Tool steady: ...".
- After a shift (the tutorial's too) the game puts one at 'Entry For After Shift_Virtual_Camera', at the other end of
  the room, not on the bed; walking only began from the bed, so there one hopped between spots as in the flat game, and
  that spot (1.50 m) counted as sitting and stayed low (Raik 2026-11-27). Now with Station/FreiGehen one walks from
  there at once, from where the spot is in the room (VrHabWalk.StartAt, log "Hab: after the shift ..."), to the terminal
  and the rest as before; and a spot counts as sitting only below 1.4 m (the bed's view is at 1.28 m).
- Under the subtitles in the station a small line '[Y] Skip' / '[Y] Überspringen' (VrSkipHint, Raik 2026-11-27): the
  mod's own, under the lowest subtitle showing, in its font at 0.6 of its size; only in the Hab, not paused, with VR.
- The hand goes along with the tool's recoil (Raik 2026-11-27: on the grapple's push and the cutter's cuts, the wide
  split saw too, the tool moved through the hand). From the game's data: the cutter's Animator (Anim_CuttingTool,
  state Anim_CuttingTool_Recoil, 1.5 s) moves and turns its own transform, the grapple's (AC_GrappleTool_01, states
  Recoil 0.5 s, Push 1, Push 2, Impact) its bone SK_GrappleTool_Root with the pieces on it; resting states
  Anim_CuttingTool_Idle, Idle, Idle2. `VrToolRecoil` (LateUpdate, before the hands) compares that part's pose against
  the tool's point with its pose at rest and moves and turns the tool hand, and a second hand on the tool, by just as
  much about the grip (in tracking space, before the arm's bend), so the grip stays in the hand and the arm follows.
  The tool is placed as before. Not for a second tool (VrDualTools). Log "Tool recoil: ..." (which part, how far).
  Untested in the headset.
- The left HUD bar shows the speed, no longer the thrust (Raik 2026-11-27): the player's speed as the game's number
  under it, full for the fastest the jetpack gets fully upgraded (BUFF_Thruster_Speed: 3.5 m/s free; the thrusters' own
  top if higher), yellow; red from the lowest speed at which a crash hurts, read from the player's
  ImpactDamageRangeAsset (8.51 m/s against parts from 100 kg, 10 m/s from 7.5 kg). Log "HUD bars: speed ... (red from ...)".
- Walking in the station after the tutorial, the call could not be answered (Raik 2026-11-27): after a shift with a
  call waiting the game keeps only the entry spot, waits for one to go to the comms speaker by the workbench (its light
  blinking) and keeps the exit and the terminal shut (IsCameraBlocked while mCurrentAfterShiftData is set). Now within
  2 m of that light (VrHabStations.CallReach, wherever one looks) '[A] Answer the call' starts the scene as the flat
  game's way there does (Hab3DController.TryStartAfterShiftSequence; log "Hab: answering the call ..."), and '[X] Exit'
  shows only while the game lets the exit open.
- The '[Y] Skip' hint under the subtitles was there but too small to see (Raik 2026-11-27, at the call after the
  tutorial; log: font size 8): the subtitle's text sits under scaled parents of its own, so its font size is now taken
  as seen (times its scale against the hint's parent) before the hint's 0.6 of it.
- After the call the night did not come (Raik 2026-11-27): started straight away (TryStartAfterShiftSequence) the call
  played, but the game's flow waits on the event its "Answer intercom" way sends (NavigationOption.GoTo); after the
  call the screen went black, input stayed blocked (no pause menu) and one stayed standing. A now takes that way from
  the entry (the button the game labels for the call, else its way up), as the flat game does; straight away only
  without it. And walking ends when the game wakes one in the bed (Entry_Virtual_Camera, WakeUpMonitor_Virtual_Camera),
  so the morning goes on from the bed.
- The call took three presses of A (Raik 2026-11-27; log: entry to HabitationTurned, to Bed, then straight away), each
  with the game's sound of moving on: the game's way to the call goes over several places. One A now goes all of it,
  a step each time the game's camera has arrived (no blend, 0.3 s), by the labelled way, else the one to the Comms
  place, else up, never back to a place passed, at most 5 steps; then the call starts (log "Hab: the call starts at
  ... ways there: ..."). The prompt shows only once nobody speaks in the station (the line saying a call waits, played
  or skipped). The intercom's green waypoint (PRF_Waypoint_Intercom, switched by the game's scene scripting) stayed on
  after the night; it goes off as soon as the call is answered and stays off until the call is over, and the way ends
  at the Comms place (it went on to the window) (log "Hab: the call is answered, the intercom's waypoint
  goes off").
- A skipped line in the station still held up what came after it as long as the line would have lasted (Raik
  2026-11-27): the game's timelines place lines as clips of their length. Now when Y ends a line, each timeline playing a
  speech clip runs at 25 times its speed to that clip's end (VrSkipTimelines, not a jump, so its signals and
  activations in between still happen); the after-shift scene's own timeline still moves on to its next line as before.
- While anyone speaks in the station the intercom's light is on in the game's Conversation state (Raik 2026-11-27,  flavor: the talk comes in over it), without the waypoint; only from Off, and back to Off when the talk ends unless the  game set another state meanwhile (VrHabStations.SpeakerLight, its own step in VrFrame so it works in bed and sitting
  too, checked every 0.2 s; log "Hab: someone speaks ...").
- Comfort option Anzeige/ImmersiveComputerscreens (Raik 2026-11-27, 'Immersive Computerscreens' in the comfort tab):  Ein = the station's screens on their monitors as before; Gross = each screen as large as the menus (MenuWidth for  MenuDistance, the same angle, measured from the resting head), just in front of the monitor's glass and parallel to
  it, fixed in the room (facing the tracked head it turned with it), without the screen look; the head  stays where it is at that monitor (VrHab.LargeScreen).
- Menu prompts in VR showed the keyboard's keys (Raik 2026-11-27, main menu): ContextualButtonPrompt picks its picture  by LynxControls.LastInputType, and a key pressed last (F3, F4) or none yet left it on the keyboard's. While VR runs a  prompt that went to the keyboard is switched to Xbox One right after (VrMenuPrompts, a postfix on ChangeControlType;  the controllers are an Xbox-style gamepad to the game, VrMenuInput); VR starting or stopping refreshes the prompts  showing (log "Menu prompts: ...").

## A light part lies fast in the hand (0.33.0)
Raik (2026-11-28): the hand turning on large things and surfaces with the controller (`VrHands.Grip`, `GripFollow`, `TurnOver`) is fine, but a small thing such as the radio must lie fast in the hand. A part larger than `VrClimb.SmallMost` counts as held flat (`HoldsFlat`), so a light one carried along (`Firm`) had its hand turning on it with the controller while the part itself also followed the controller. Now `VrClimb.HeldRigid` (a `Firm` or `Follower` hand on a part up to `RigidMass` = 10 kg) leaves the hand at the turn it took hold with on the part, so hand and part move as one. Heavier carried parts (up to `FirmMass`) and fixed surfaces keep the turning hand. Log "Hands: ... flat on it, one with the light part".

## The suit shut down: only the head moves (0.33.0)
In the industrial action (act 3) the campaign shuts the suit down: `PATTriggerListener` "Turn Suit Off" calls `HUDRebootController.ShutDownSuit` on `PAT_CMP_A3_SC07_Suit_Off` ("Turn Suit On" calls `RebootSuit`, and "Start/Stop Suit Shutdown Cycling" cycle it at random). Its `HUDRebootEvent` Off sets `mRebootShutdown` on `OrientationController` (the roll keys stop) and `ThrustController` (no thrust), until On. The mod's own turning (`VrControls`: right stick, Shooter's roll on the left stick, VTOL's roll by the hand's tilt) and straightening up (`VrFlightComfort`) went on (Raik, 2026-11-28). `VrSuitPower` (a postfix on `OrientationController.OnHUDReboot`, reading its `mRebootShutdown`) tells the mod; while it is set, none of those turn, straightening up under way stops and a new one is refused (a weak buzz). Log "Suit power: ...".

## The radio's malfunction: knock by hand (0.33.0)
Raik (2026-11-28). The game's PlayerFX ElectricalDamage, ExplosionDamage and ImpactDamageAudio_9pip (vfx bundle, `PlayerFXActionAudio`, cooldown 20 s) post `mus_fastTakeover_start` (Wwise 4110815201, "hillbilly takeover": radio noise loop and interference on the helmet radio; its own stop is delayed inside the event). `GrabController.OnSFXPlayed` sees it as a `MasterSFXEvent`, shows the HUD's RADIO MALFUNCTION (`HelmetMalfunctionUIController`, `PRF_Radio_Malfunction_Controller`) and after `m_HelmetKnockDelayTime` = 21 s `TryHelmetKnock` plays the left hand's react animation 5 (the knock on the helmet), turning the warning off 21 s later. In VR with both controllers (`VrHelmetKnock`): `TryHelmetKnock` does only its end (no animation, warning off); either hand coming into 0.22 m of the head (tracking space) towards it at 0.2 m/s or more is a knock, heard as the game's animation plays it (`sfx_helmet_radio_knock`, 0.32 s, on the game's master SFX object) with a buzz; the second knock (Raik 2026-11-28: two blows, both heard; at least 0.15 s apart) ends it: `ExecuteActionOnEvent` Stop on the start event (300 ms fade), `mus_fastTakeover_stop` and `mix_music_sendToHelmet_andRestartTimeline` posted, warning off. The start event is posted on an emitter of the mod's under the game's master SFX object, at 1.5 times the output bus volume (a prefix on `AkSoundEngine.PostEvent`). Until `Hinweise/FunkKlopfenGelernt` is true (set by the first knock by hand), a line under the warning comes 4 s on, with a knocking figure drawn at runtime. With VR off all is the game's. Log "Helmet knock: ...". Untested in the headset: whether the stop cuts the hiss and the music comes back cleanly.

## Hand smoothing is a comfort option (0.33.0)
Raik (2026-11-28): the light smoothing made for the trailer (`VrInput.Steady`) stays, as a comfort option off by default: `Anzeige/HandGlaettung`, 0 to 3, a slider in the comfort rows after the immersive screens. The key moved from `Experimente/HandGlaettung` (1 by default), so a config that had the experiment starts at 0.

## A new career starts at a desk (0.33.0)
Raik, 2026-11-23: at the start of a new career the contract was a tiny terminal somewhere in the room. What the game
has there (read from the front end's scene `master_frontend` and its prefab `PRF_ContractScene`):
- `PRF_IntroCanvas`: the intro's lines of text ("Humankind has industrialized ..."), a screen-space canvas.
- `3D Scene` (off until the apartment shows): the apartment's picture `Background_Main`, a sprite 7.7 m from the front
  end's `Main Camera` (at 0 0 -4, 25 degrees); the model `PRF_ApartmentComputer` 0.47 m in front of that camera; two
  lights and a volume.
- `UI/PRF_ContractScreen_WorldSpace`: the contract (mail, news, the contract app and its pop-up) as a **world-space
  canvas**, 1156 x 716 at a scale of 0.00019, so 22 cm wide, on layer 10, which the main camera draws itself. Flat,
  25 degrees make it fill the screen. In VR the rig stands at that camera and the canvas was a 22 cm terminal.
- `PRF_OnboardingScene` (`OnboardingSceneController`: video, pop-ups, extraction, cloning, the fees with the thumb
  print) and `PRF_CinematicIntroCanvas` (the flight's video): screen-space canvases, which the mod draws through its
  UI texture as every menu.

`VrContractDesk` puts a copy of the Hab's desk in front of the player while `3D Scene` is on and the flight's video is
not up: on the playspace's floor, the terminal's screen 72 cm ahead of the head, facing the player; ahead is where the
head looks, level. Once the head has moved 20 cm from where the desk was placed for and has come to rest for 0.6 s,
the desk is placed again (Raik's first test, 2026-11-23: placed by where the playspace faces and only once, the
terminal was off to the left after he sat down again, and 60 cm was a little too near).
- **The models** come from the game at run time, nothing of them is in the mod: `Addressables.LoadAssetAsync` of
  `.../Hab/Prefabs/PRF_Hab_Rev_03.prefab` (the Hab's interior: of it the group `GRP_Hab_Interior_Desk` within 2.6 m of
  the screen and `PRF_Computer_Terminal_Hab`, the message terminal on the desk) and `.../Hab/Models/PRF_Props_Hab_Chair.prefab`.
  The keys are the paths in the game's catalog; that they load was not tried when this was written. The prefabs are
  only read: each mesh becomes a plain object with the mesh and its materials (the finest level of detail only), so
  none of the game's components runs. The chair is placed as it stands in `Decoupled_Hab` against `PRF_Hab_Rev_03`
  (-7.74 -0.01 -32.49, turned -90 degrees). The whole interior's assets are in memory for that time and let go with
  the desk (`Addressables.Release`).
- **The screen** is the rectangle of the canvas under the terminal's `LYNX_Screensaver_Locked` (54 x 30 cm in the
  prefab, which has it), or the measured one if a prefab has none. The terminal's mesh (104 vertices) has one flat
  front face exactly in that canvas' plane; the frame with the set-in look is the desk's own part
  `SM_Hab_Interior_Desk_Screen` round it. The contract lies 1 mm before that face: at 3 mm it seemed to float (Raik's
  first test), 7 mm behind it it was inside the model and invisible (his second). The UI texture is drawn 10 mm
  behind, as on the Hab's monitors, where the depth does not hide it. The screen counts as 1 cm higher (Raik).
- **The contract** goes onto it by moving its parent `UI` each frame (turn, scale to fit, place), so what the game's
  views do with the canvas itself stays; `PRF_ApartmentComputer` is hidden meanwhile. All of it is put back when the
  desk goes.
- **The onboarding's screens** lie on the same screen: `VrUi` takes `VrContractDesk.TryGetScreen` as it takes a
  monitor of the Hab (monitor look included), only while `PRF_OnboardingScene` is on, so the UI texture cannot cover
  the contract before.
- **The picture** stands straight behind the desk: ahead of the head as far as the game has it from its camera
  (7.7 m), its middle at the head's height, 100 degrees wide from there; placed again with the desk. First it was only
  stretched where the game has it (120 degrees): askew behind a desk that goes where the head looks, and too large.
- **Depth on the canvas**: the contract's window, the mail and the news lie before the canvas by centimeters, in
  meters whatever the canvas' scale. One camera never saw that; in VR the contract's window floated before the glass
  (Raik's picture, 2026-11-24). The parent's depth scale is pressed to 2 %, which leaves their order and takes the
  floating.
- **Coming into the room** (Raik, 2026-11-24: "a blue background when you come into the room, it stays too long"): a
  dark rectangle with the apartment around it, on the menu canvas fixed in the room. Two of the scene's canvases can
  be it: the intro text's `Image - Background` and the scene's `Fade Screen` (fade from black, not in
  `VrCanvases.FadeNames` before, so drawn as a rectangle). The background is switched off while the desk is shown;
  `Fade Screen` is now a fade (whole view darkened, never a rectangle), and its fade from black is let run out
  without darkening once the desk is there (at most 8 s). The log says which of the two was dark as the desk came.
- **The halt as the name is confirmed** (Raik, 2026-11-24, 768 ms in one frame): the new profile's save is there at
  that moment, and `VrRadio` read the radio's model and its 2.7 MB texture ahead then, meant for a loading screen.
  It now waits while a career starts (`VrContractDesk.CareerStarting`: apartment or flight video), for the loading
  screen after the video; the log gives how long the reading takes ("Radio: read ahead in …").
  Raik's next test: the halt was still there (706 ms), with no radio read in it. It is the game's own work in
  `ContractToggleCheck.SubmitContract`: writing its options (`LynxUserOptions.HotWriteAndReload`), making, loading
  and saving the profile and the meta progress, and the next page's event, all in that one frame. That cannot be made
  shorter from the mod. A first try hid it in a short dark; Raik (2026-11-26): make the profile when the desk is
  left, before the intro video, so the form runs through smoothly. What the game needs when (from its code and the
  front end's data):
  - the footer's Next is one button for every page, `SubmitContract` is on it from page 2 on; its first press makes
    the profile and sends `m_FinishCreatingProfile` (page 3); every later press only runs `ApplyOptions` (voice, meal,
    orientation into the profile, options written);
  - page 5's fingerprint (long press) runs `TrySkipTutorialOnProfile`; the contract's end ("Listen for
    ContractComplete") turns `3D Scene` off and fades `Fade Screen` to black; the flight video follows, and only when
    it is over is `PRF_OnboardingScene` switched on;
  - the onboarding's fees screen reads the profile's difficulty and books the starting debt into it
    (`FeesScreenController.Initialize`, `IncrementTotal`), its end marks the profile done and saves it
    (`FinalizePlayerProfile`) and loads the level.
  So in VR at the desk (`VrContractSubmit`): the name page's Next only sends the page event (the name checked as the
  game checks it); later Nexts do nothing; the fingerprint's skip is kept. Once `3D Scene` is off and the fade is
  95 % dark (at most 1.5 s), the profile is made as `TryCreateProfile` would, then `ApplyOptions`, a save, and the
  tutorial skip. The fees screen and the onboarding's end make it first if it still waits. The log: "Contract
  submit: the profile … made in … ms (…)". Raik's test (2026-11-26): no judder any more; made in 39 ms.
- **The contract during the flight video** (Raik 2026-11-26: the character creation's menu seen in the background
  of the intro video, on the left eye): the game leaves `PRF_ContractScreen_WorldSpace` on until the onboarding
  comes; flat nothing draws it then. In VR its canvas stood back at the game's camera, in the room around the video.
  While the apartment is off, `UI` is shrunk to nothing (`VrContractDesk.Away`), and set back once the game turns
  the contract off or the apartment comes again.
- **Picture and video placed** (Raik 2026-11-26): the apartment's picture 10% smaller (`PictureSize`) and 2° lower
  as seen from the head (`PictureLower`); the flight video, on the menu canvas (`VrUi`), 5° lower about the eyes at the
  same distance (`VideoLower`) and 15% wider (`VideoSize`).
- **Sitting higher, keys lower** (Raik 2026-11-26): the desk with its chair placed 25 cm lower under the head (first 15, then 10 more)
  (`SitHigher`), as if the camera were 15 cm higher (one seemed too small and looked at the screen at an awkward
  angle); the typing keyboard 7 cm lower, just above the desk's own keys (`VrDeskKeyboard.Lift` 3 cm -> -1 cm -> -4 cm).
- **The contract as sharp as the Hab's screens** (Raik 2026-11-26: the Hab's screens are readable and smooth, the
  campaign's screen flickers at its edges): the contract's canvas was drawn by the headset's camera straight into the
  room. Now (`VrContractPicture`) it is moved onto the pass layer (29, which the headset's camera leaves out), an
  orthographic camera of its own (no XR, no post-processing, cleared to clear) draws that layer into a texture as the
  UI texture at a Hab screen is made (MonitorSchaerfe times the window's width, at most 4096, mip levels, trilinear,
  aniso 8, mip bias -0.8), and a world-space canvas on the contract's layer shows it where the contract lies. The
  canvas stays in place for the keyboard; its parts go back to their layers when the desk goes.
  Raik's first test: the terminal stayed empty, and no click sounds either. The camera drew through
  `SetTargetBuffers`, which HDRP does not take (it renders to `targetTexture`). Now `targetTexture`, and the contract
  leaves the headset's view only once the camera has rendered (`RenderPipelineManager.endCameraRendering`) and a read of
  the texture's small mip levels 1.5 s later finds something drawn (up to 3 looks); else the contract is drawn as
  before ("the contract's picture stayed empty"). The missing sounds are not explained yet; to be checked with the
  picture working.
- **Clicking through** (`VrContractDesk.Advance`): a toggle of the contract that was just ticked, or a button of it
  that was just clicked, hands the selection on 0.15 s later to what lies below it (else to its right), past the
  other choices of the same toggle group, if the game left the selection where it was. So A alone goes through the
  form (Raik, 2026-11-23).
- **The account name** (`VrDeskKeyboard`, a stopgap, Raik's word): while the contract's name field
  (`ContractToggleCheck.m_RequiredInputField`, a `TMP_InputField`) is selected, a board of keys lies below the screen
  (54 x 21.5 cm, sloping 25 degrees), and each controller shows as a bar with a beam along its aim pose. The key a
  beam meets lights up, that hand's trigger types it (a capital at the start and after a space), OK ends it and
  selects what is below the field. Board, bars and beams are world-space canvases of plain images on the contract's
  layer 10, with the field's font: the path the contract itself is drawn by, so no shader or model of the mod's own.
  `VrMenuInput` leaves the triggers out of the menu meanwhile. Not seen in the headset when this was written.
- First test (Raik, 2026-11-23): the keys load (8 parts of desk and terminal, the chair), the contract works on the
  screen, "fits quite well already". Not seen yet: the onboarding's screens on the terminal and whether the apartment
  stays on through them. The log tells each step (`Contract desk: ...`).
- Tutorial step "roll" (Raik 2026-11-26: it never completed in VR): its objective (`ControlActionObjective`, checked in
  `UpdateControlActionObjectiveProgressSystem.OnUpdate`) waits for the game's roll actions held (RollBodyLeft/Right; on
  a gamepad the sticks pressed in), but the mod rolls the body itself. `VrTutorialRoll` redirects that check's reads of
  the actions (IsPressed, Value, WasPressed, WasReleased): while VTOL or Shooter rolls left, the left roll actions count
  as held at full value (right for right, ModifiedRoll for either), going down and up with the roll
  (`VrControls.Rolling`, `RolledBefore`). Nowhere else, so the game does not roll a second time. The hint on the HUD
  still names the gamepad's sticks; a small picture of the controllers for VTOL was Raik's idea for it.
- Tutorial step "thrust left, right, forward, back" (Raik 2026-11-26, as with rolling): the same objective waits for
  ThrustMoveForward/Backward/Left/Right/Up/Down held, while the mod's thrust goes into the game's thrust axes
  (`ThrustAxisPatch`). `VrTutorialRoll` became `VrTutorialControls`: in that check an action also counts as held while
  the controllers thrust along its axis by at least 0.3 of full (`ThrustShare`, the objectives' own least axis value),
  in the body's axes (`VrControls.TryGetThrust`). Log: "Tutorial controls: ...".
- The tutorial's tips show the controllers (Raik 2026-11-26), `VrTutorialPrompts`: the pictures of the tips
  (`ContextualButtonPrompt` in the `PRF_A1_TUT_..._Tip` popups; the words beside them are separate texts and stay)
  are set again after the game's `ChangeControlType` while VR runs with VTOL or Shooter: roll = trigger + left stick
  (Shooter) or trigger + an arc bowing down, heads up left and up right (VTOL); thrust (all six) = left stick (Shooter)
  or trigger + a cross of four arrows (VTOL); brake = Y, the gamepad's second brake picture left out (ignored by the
  layout); look around = right stick. Under the roll tip's last line a copy of it, its prompt and localization taken
  out: the left stick pressed in, "Gerade ausrichten" / "Straighten up". The game's glyphs come from its own table
  (`ControlSpriteListAsset.XboxOne_ControlSprites`), the mod's from `Icons/*.png` (trigger, roll, thrust, plus; drawn
  for the mod, 256 px shown at 64 units like the game's). VR or the controllers' flying off: the added parts go and
  the game's picture comes back (`ChangeControlType` once more). Log: "Tutorial prompts: ...".
- The tutorial hands out the flight step by step (Raik 2026-11-26: "thrust is locked at first and given free piece by
  piece"), by blocking the game's actions (`ActionBlockerService`). The controllers fly past the game's input, so they
  ask the same now (`VrControls.Allowed`): `TryGetThrust` leaves out a direction whose action (or its axis) is blocked,
  a blocked roll left or right gives no roll, Y brakes only while a brake action is free. Log "Controls: the game holds
  ... back now". And the brake objective (both ThrustBrakeLeft and ThrustBrakeRight held) counts Y braking
  (`VrTutorialControls`).
- Thrust in the tutorial's tips with VTOL (Raik 2026-11-26: the same controller and cross six times "looks silly";
  "an arrow only one way, really flat forward, back, up, down, a bit in 3D"): trigger + plus + an arrow of its own
  for each direction (`Icons/thrust_<direction>.png`), a thick flat arrow in perspective from a little above and to
  the right, one scale for all: forward and back lie flat into the depth, left and right lie flat across, up and down
  stand. Drawn by `tools/draw-arrows.py` (the trigger and roll pictures by `tools/draw-icons.py`).
- The tutorial's tool steps (Raik 2026-11-27: "I use the grapple, but it waits for other input"): the objectives that
  want a game action (from the game data: `CA_TUT_01_07_GrappleIntro_GrapplePush` = Throw, `..._GrappleReel` =
  GrappleFire + RetractionModifier, `CA_TUT_01_08/06_02_Scanner` = ActivateScanner, `CA_TUT_01_10_RadialMenu` =
  ToolMenu, `CA_TUT_04_05_CancelTethers` = RecallTethers) read the actions themselves, while the tools get the
  controllers' presses through `VrToolInput`'s redirect. `VrTutorialControls` now counts those too
  (`VrToolInput.Presses`, either hand); drawing any tool counts as the tool wheel. The cutter's steps (CutPoints,
  Vapourize, SplitSaw, CutAngle, CutAluminum) are PAT objectives on what the game does, not on presses. Tethers are
  bought in the HAB's upgrades first (`PAT_OBJ_TUT_04_03_TethersPurchased`).
- The grapple's tether mode only once the game has unlocked the tethers (Raik 2026-11-27: "as long as I have not
  unlocked the tethers, the grapple has to stay in the grapple mode"): `VrTetherMode.On` also asks
  `TetherController.TetherUnlocked` (set by the game's `UnlockAbilityEvent`, in the tutorial with the upgrade
  purchase); B on the grapple does not switch before. Log "Grapple mode: the tethers are not unlocked yet ...".
- The waypoints tip showed braking as "Y or Y" (Raik 2026-11-27: "only the Y button and done", VTOL and Shooter): its
  "Brakes Container" has the single key ("Button - Not Simul - Brake") and the pair held together ("Simul - Brake
  Left", "Simul - Brake Right KEYBOARD") with a word between. `VrTutorialPrompts`: a pair prompt beside a "Not Simul"
  one is taken out of the layout and drawn at no size, with the short texts (up to 4 letters) beside it; back when VR
  or the controllers' flying is off.
- The cutter's tip with the tool menu (Raik 2026-11-27: "controller prompts are nonsense in VR; write Scalpel right
  shoulder, Grapple right hip; leave the tool menu out"): in the tutorial's tips the ToolMenu prompt's line is taken
  out of the layout, and the SelectCutter / SelectGrapple lines show no picture but "Skalp-L: rechte Schulter" /
  "Wurfhaken: rechte Hüfte" ("Stinger: right shoulder" / "Grapple: right hip"; the game's own names; left for the
  left-handed). Untested: the tip's layout was not found offline, it is guessed from the other tips.
- The tools' tips with the controllers' buttons (Raik 2026-11-27, the cutter's tips: "you know how the game runs"),
  as `VrToolInput` has them: CutterFire, GrappleFire and DemoChargeFire show the mod's trigger picture, CutterAltFire
  (cut angle) and Throw (grapple push) A, ToolMode (Stinger/Splitsaw) and RetractionModifier (reel) B; push and reel
  with trigger + plus before them unless their line already shows the trigger's prompt; X and Y for the
  left-handed. ActivateScanner's lines say "Scanner: rechte Helmseite". Untested in the headset.
- The tutorial tips' controller pictogram (Icons/trigger.png, tools/draw-icons.py): its button no longer the curved
  trigger but a short straight bar on the grip's front edge halfway down, half in front of it, a third of the first
  try's length, with the press marks in front (Raik 2026-11-27, at the
  grapple's tip about holding on).
- Tutorial tips: the second pictures for choosing a tool with the tool menu open (the game's second binding, the
  mouse's; "equip ... (with the tool menu open)") go away altogether (Raik 2026-11-27). Every tutorial prompt is logged
  once ("Tutorial prompts: '<path>' <set> <action>, line '...'") to find any still left.

## The tools' lines no longer go through ships and larger things (0.34.0, experiment)
Raik (2026-11-28): "the line must not slip through ships and physical things; small things (screws, the radio,
cassettes) do not matter, everything larger and the ships do". Switch `Experimente/LeineKollision` (on),
`Experimente/LeineKollisionAb` (0.5 m: a loose thing counts from that size of its collider's bounds along the longest
side; everything fixed or kinematic always counts; never the player, the tools afloat, the demo charges, triggers or the
Ignore Raycast layer, where the small debris is).
- `LineWrap` (engine-free, `LineWrapTests`) keeps the line's way as straight stretches with bends 2.5 cm off a thing's
  edge. Each frame (`VrToolLine.Around`) every stretch is asked with a ray. A stretch that was free and no longer is gets
  a bend: between how it last lay free and how it lies now the first touching place is found by halving six times, and
  the bend goes off that place towards the side the line was free on. A bend is taken out when the straight way past
  it is free and two more rays across the triangle it spans are (so a line around a thin post is not let through). A
  stretch never seen free passes through until it is: a line laid through something (a respawn), and also **a thing
  that drifts into a resting line** (known gap). At most 8 bends; a round thing uses them up in about 5 cm steps, after
  that the line cuts through.
- A bend remembers its place in its collider's own axes and goes along with it; a collider that is gone (cut up) takes
  its bends with it.
- The way starts at the hip, or at the fist nearest to the tool while a hand holds the line (the line between hip and
  hand is not asked). A hand that takes the line beyond some bends drops those.
- What is drawn: the bends are held points of the chain (`ToolLine.Step`'s holds, after the fists'), the chain's points
  and the line shared out by each stretch's length; the points are laid anew (`Spread`) only when a bend's point moves
  by more than one. Besides, every free point of the chain is stopped where a ray from its last place to its new one
  meets something (`ToolLine.Stops`), 1 cm off it, so slack lies against a wall. That is up to 24 short rays a line a
  frame.
- What it does (`VrLooseTools.Tighten`): the line's length counts along the bends; the tool is pulled towards the last
  bend, the body towards the first, and the things the line lies around take nothing (they are taken as standing
  still). The reel and what is paid out go by the way around as well.
- After Raik's first test (2026-11-28: "goes the right way, but it sticks a little where it touches a wall; it should
  move freely and only not go through"): a stopped point no longer rests at the place its way met the surface. It is
  set onto the surface under where it would have gone and keeps its movement along the surface, losing only what went
  into it (`ToolLine.Step`, `VrToolLine.Stop`). The chain has 36 points, were 26.
- Two hands on one line (Raik 2026-11-28, `VrToolLine.Through`): while the hands move apart with the line between them
  taut, the hand that clearly moves more decides (speeds against the hip, smoothed over 0.12 s; 1.5 times the other's
  and more than 8 cm/s; otherwise as before). The inner hand pulls: the line runs through the outer hand, what the hands
  gain comes off `Rest` (the line from the outer hand to the tool, never below 10 cm), and the tool comes in at that
  speed (`VrToolLine.Drawing` into `VrLooseTools.Tighten`). The outer hand pulls: more line comes out through the inner
  hand from the hip, as any pull apart did before. Letting the inner hand go gives its slack to the hip's reel, so the
  tool is hauled in hand over hand. Log "Tool line N: two hands, ...".
- The line heard where it runs through a hand (Raik 2026-11-28, `VrLineSound`): while `VrToolLine.Through` moves line
  through a hand (either way, from 5 cm/s), the game's looping Wwise event `sfx_mech_grapple_retract` (the grapple
  reeling in) plays on an emitter of the mod at that hand, its output bus volume by the speed (35 % to 100 % of
  `Experimente/LeineTonLautstaerke`, 0.6), stopped by its playing id with a 120 ms fade 0.15 s after the line last ran;
  the hand's controller hums. `Experimente/LeineTon` takes another event's name (found in the game's
  `SoundbanksInfo.xml`: `fol_suit_shake_medium_LP` is the suit's rustle, also a loop) or empty for none. Chosen by its
  name and kind, not by ear. Log "Line sound: ...".
- Drawn in with two hands the tool stops 2 cm before the outer hand (`LeastRest`, were 10 cm); what the hands gain
  beyond that is paid out from the hip, so the hands can still move along the line. Reaching that end knocks once in the
  outer hand's controller (`VrToolLine.Arrived`, buzz 0.9 for 0.1 s), again only after more than 4 cm were out. Log
  "Tool line N: drawn in as far as it goes".
- Bends as eyelets (Raik 2026-11-28: the line "sticks to one point and makes folds, as if something did not work"):
  a bend no longer stays where the line first touched the thing. Each step it slides by the pull of its two stretches
  (the sum of the unit ways to its neighbors, taken along the edge only: square to the way it was set off the edge by and to the way the line runs through it), up to 10 cm a
  step, halved twice while the bend's own way or one of its stretches would be blocked (`LineWrap.Step`). So on an
  edge it goes to where the line is shortest. The chain's points next to a held point (bend, fist, end) are no longer
  stopped by surfaces (`ToolLine.Step`): held point and stop together folded the line.
- The knock of a tool drawn in with two hands comes when the tool itself has come to the outer hand (its line's end
  within 3 cm of what the line can still reach, `VrLooseTools.Carry`), not when the line's end is reached. Log "Loose
  tools: ... drawn in, it knocks against the ... hand".
- A tool put back at its place while a hand still holds its line (Raik 2026-11-28: the line vanished from the hand):
  the line stays shown, from the hip over the hand to where the tool's grip hangs on the body (`TryGetGripOnBody`,
  else the hip), and the part from the hand to the tool is wound in to the way there plus the reel's slack
  (`VrToolLine.Update`'s `winds`). Once the hand lets go the reel winds all of it in at its 1.2 m/s, and the line is
  hidden when no more is out than the reel leaves (`VrToolLine.Wound`), after 6 s at the latest (`WindUntil`).
  Since 0.34.1 the same when a tool is put back with no hand on its line but more of it out than the reel leaves
  (Raik 2026-12-08: put away with the line far out, it was gone at once): the reel winds it in from the moment the
  tool is at its place. Log `Tool line N: put away with X m out, wound in`.
- The line that is seen is held by nothing any more (Raik 2026-11-28, with screenshots of knots and sharp folds at the
  tool and of the line through a thin antenna: "it should slide over edges sideways and move along its own length; it
  should not hang anywhere, only not get into a collision body"). The bends of `LineWrap` are no longer held points of
  the chain and no point is stopped by a ray; they only give the way for what the line does to the tool
  (`VrLooseTools.Tighten`) and the least line that is out. The chain itself (48 points) collides link by link
  (`ToolLine.Collide`, twice a step: halfway through the rounds and after them): `VrToolLine.Push` asks
  `Physics.OverlapCapsuleNonAlloc` for a capsule 1.2 cm around the link and moves both its points out by
  `Physics.ComputePenetration` (a capsule of the mod against any collider, also a mesh that is not convex); a moved
  point loses only what it moved into the thing. A link is as thick as it is long between its points, so thin things
  (an antenna) are met as well, as long as the line does not cross them in one frame. With no hand on the line, a line
  that lies around more than the kept way knows (2 % longer than what is out) gets that much paid out.
- Raik's test of that (2026-11-28): the line ran through things again. Most collision shapes of a ship are meshes that
  are not convex, hollow shells: the 1.2 cm capsule of a link overlaps one only while it crosses the shell, and slack
  moves further than that in a frame. So each point's own way since the step before is asked with a ray again
  (`ToolLine.Stops`, `VrToolLine.Stop`), which keeps it on the surface it would cross, 1.5 cm off, sliding on; the
  capsules stay for what lies between two points (thin things, edges). The knock of a tool drawn in was never logged
  though the line's end was reached twice: the tool's end does not come within 3 cm of what the line reaches; now 10 cm.
- The knock's place (Raik 2026-11-28: "5 cm, and take the thumb's end as the reference"): the tool's line end within
  5 cm of the thumb's end of the outer fist (`VrToolLine.DrawnIn`), or within 5 cm of what its line reaches from the
  fist's other end, for a line that runs through the hand the other way round. The first frame the line is drawn in
  and the knock log both distances ("Loose tools: ... drawn in, its line's end N cm from the thumb's end ...").

## The tool line carried by the body's way, not its speed (0.34.0)
Raik (2026-11-29): with a tool in the hand, thrust in one direction drew a loop out of the line, as if something
sped it up. `VrToolLine` carries the line's points along with the player (`ToolLine.Step`'s carried), and
`VrLooseTools.Place` passed the player body's speed for it, which `Update` turned into a way by `Time.deltaTime`. But
`Place` is one of VrFrame's placed steps and runs twice a frame (see "The placed steps run twice a frame"), so the
points went twice as far as the body and its hip and hand, the line's ends; the links pulled them back and the line
kept the difference as its own movement, ahead of the player and the more the faster the player flew. The speed was also a
physics step (20 ms) ahead of the body as drawn (interpolated), which bowed it further while thrusting. A simulation
(50 Hz physics, 80 Hz frames, two steps a frame, 10 m/s² for 2 s) gave a bow of 39 cm against 19 cm at rest. Now the
line is carried by the way the body (its interpolated transform) moved since the call before: the whole frame's way
in the first pass, none in the second. The line lies as at rest then (test `LineInTheHandKeepsItsShapeUnderThrust`).
The rest of the line's step still runs twice a frame, as tuned in the headset (reel, loss of its own movement,
stiffness).

## Stabilization: always level with the horizon (0.33.1)
Raik (2026-11-28; on his list since 2026-11-27 as "never tipped, always at the horizon, rather like Shooter flying"):
`Steuerung/Stabilisierung` (Comfort, off). The body's turning in VR all goes through `VrBody.MoveRotation` (the game's
own turn, `VrClimb.TakeSpin`, `VrControls.TakeTurn`), so the playspace is brought back there each step
(`VrFlightComfort.Level`: its up to the world's by the shortest turn, which keeps the heading, at most 180 degrees per
second, so switched on while tipped over it comes upright within a second or two). `VrControls` leaves out what would
only fight that: no roll (VTOL's hand tilt, Shooter's stick with the trigger; the input still counts for the tutorial's
roll goals through `Rolling`), and its left and right turn around the world's up. Not while the suit is shut down by
the campaign (`VrSuitPower`). Takes no fuel, also with the Realistic thrust mode. Log "Flight: stabilized, ...".
Raik (2026-12-04, after the headset test: "works well"): up and down as a mouse in a shooter. The right stick's up and
down tips the playspace about its own right axis laid level (`VrControls.TurnFromStick`), cut at
`VrFlightComfort.MaxPitch` (85 degrees, `PitchAllowed`; beyond it, tipped there by the game or climbing, the stick may
only bring it back); left and right stays around the world's up, so looking 80 degrees down the stick turns one on the
spot. `Level` now takes out only the roll: the target is `LookRotation` of the playspace's forward (its pitch cut at
MaxPitch; straight up or down the heading is taken from where the head's up points) with the world's up; upside down
(the playspace's up below the horizon) the old shortest turn upright first.

## VR options sorted anew (0.33.1)
Raik (2026-11-28), first step towards presets: Glove brake, Arm force, Catch force from Comfort to the end of Physics;
Fit tools in the hand and Place tools on the body from Comfort to Gameplay, after the tool line's length. The flight
globe is always on while flying: `Anzeige/Flugkugel` and `VrFlightGlobe.Mode` are gone (an old cfg line is ignored);
its size and place on the visor stay in the cfg.
Step 2 (Raik, same day): Thrust mode and Climbing (with its dead zone) to Gameplay, and every tab in groups under
sub-headings (`Sub` in `VrOptions.CreateRows`): an `ActionRow` with `Silent` and no `Group`, its label in capitals and
bold. Since 2026-12-04 (Raik: they should read as breaks) a heading keeps only its name: every part of the row that does
not hold it is switched off (`VrOptions.Heading`, so no box beside it), and the name is larger, a group's 1.3 times, a
sub-heading's 1.15 times, and a thin yellow line runs from a little after the name to the row's right end
(`VrOptions.Rule`, a 6-unit yellow bar laid out each frame by `HeadingRule` once the row has its size: made when the
row was copied, a first 3-unit line had no width yet and never showed; log "Options: heading ... ruled from"). Keyboard and gamepad pass over headings (`VrOptions.IsHeading` in `VrOptionsNavigation`), the tab selects its
first real row, and only that row is the list's top item (scroll reset). The mouse can still point at a heading; it
does nothing there and shows no hint.
Step 3 (Raik, same day): Helmet to "Body and head", Stow over the shoulder to "Tools" (so "Climbing and hands" is only
about moving). Renamed, config keys unchanged: Werkzeuge justieren → Werkzeuggriff justieren (Adjust tool grip),
Hangeln-Totzone → Dead Zone für Hangelrotation (Climbing turn dead zone; Raik's own words), Schubmodus →
Schubkomplexität (Thrust complexity), Controllersteuerung → Art der Schubsteuerung (Thrust control type).

## The new cutter, built at load (0.33.1)
Raik (2026-11-28): the new cutter comes into the release, but no game files: "a build command that builds the cutter
at the start from the game's original with our additional information", and loaded as the shift begins, not as the
hand takes it. `CutterBuild` does in C# what the local Blender script did (`Cutter-Modell\Neue Version\Skripte\build.py`):
parts found by their bounds, strut and the handle's rear piece removed, cut at the middle, the left half mirrored onto
the right with its UVs one tile over, the tube's right half with UVs of its own, then the own grip, heel and bridge
from numbers. `VrCutterModel` builds it from the loaded `SM_CuttingTool_02` (readable) under the loading screen
(`Preload`, looking for the mesh at most once a second) or at the latest from the mesh being shown. Normals: the game's
own on its parts (mirrored on the copy), smooth by 38 degrees on the own parts; the Blender result had carried the
imported custom normals along half decoded, so its normals on the game's parts are neither. The maps: the game's own,
drawn twice side by side into render textures (`Composed`), with the mod's own paint laid over the two color maps
(fresh and worn): `BepInEx\plugins\ShipbreakerVR\Cutter\Cutter-Farbe.png`, 4096x2048 RGBA, straight alpha, only the
own paint (the right side's paint and markings, the tube's right half, grip, heel and bridge, the spots the game left
unpainted), clear elsewhere so the game's texels show through; Raik chose this "own picture layer" (2026-11-28) over
shipping a full texture, which would hold the game's pixels. Glow and heat are drawn black over the own places
(`CutterBuild.OwnPlaces`, 8 px margin), as the game's maps hold other things there. All maps are made under the
loading screen right after the build (`Prepare`, from the material the game's cutter mesh is shown with), so the
first grab only swaps them in; `Prepare` passes over filters whose material has none of the cutter's maps (the first
one found had Unity's default material, so nothing was made ready and the first grab stalled for 121 ms; code review,
2026-11-29). Video memory: the maps are uncompressed with mipmaps, the two color maps 4096x2048 at about 45 MB each,
glow and heat at half that size (2048x1024, 11 MB each; a trial since 2026-11-30, Raik decides after a look in the
headset whether it stays; `SoftMapShrink`), about 112 MB in all while the setting is on; the paint (another 45 MB) is let go of once the maps are drawn (`DropPaint`) and read without
a copy in main memory, and with the setting off the maps are freed (`FreeMaps`). One dressed material per material of
the game's, kept across shifts. A build whose parts are not all known, or that lacks strut, handle or tube
(`Result.Unknown`: the game's cutter changed), is not used; the game's model stays, with a warning. The game's mesh is
looked for once a second, after 20 looks in one game state only every 10 s. Without the file the right side shows the left side's paint mirrored (writing reads
backwards), with a warning in the log. The layer is made locally: `Cutter-Modell\Neue Version\Skripte\paint_layer.py`
(written from `paint.py` by `make_layer_script.py`) paints the full texture as before and records every own stroke
"over" into the layer; the step that copies game texels (the blue lines) is left out, and the islands' padding grows
from the layer's own texels only. Checked: doubled game texture plus layer gives the full painted texture except the
blue lines, the padding and texels outside any island. The file lies outside the repo (`Cutter-Modell\Für die Mod`)
and goes into the ZIP through `CUTTER_DIR` of `tools/build-release.sh`.
The markings ("02", "KEEP CLEAR OF BEAM") are set in Inter (SIL Open Font License 1.1, Copyright 2020 The Inter Project
Authors), the copy that ships with Blender; first they were in Windows' Bahnschrift, whose license is unclear for
pictures handed on, so Raik chose the free font to be safe (2026-11-29). The "02" is drawn 14 % narrower so it keeps
the height it had in the condensed Bahnschrift. Only rendered pixels are in the layer, no font file is shipped. Check: `SHIPBREAKER_CUTTER_DIR=<Cutter-Modell>` makes `CutterBuildTests` compare the build with the
Blender `cutter.obj`: all 8344 corners at the same place with the same UVs, 11312 triangles. Log "Cutter model: built
from ...".

## The machines' pull up to the shaft walls (0.33.1)
Raik (2026-11-29): parts at the processor's and the furnace's shaft walls are not drawn in. The game's pull is three
trigger boxes in a row per machine (`ForceVolume`, `Flow_Right_Gentle/Moderate/Heavy_<Furnace|Processor>` under
`PRF_Bay_ScriptingandEffects (Left|Right)`, which is scaled 0.6): 18 by 18 m across in the world, Gentle 10.2 m deep
(furnace 1 m/s², processor 3 m/s²), Moderate 4.2 m (6 m/s²), Heavy 45 m (100 m/s²) behind the deadly trigger
(`Trigger_Processor`/`Trigger_Furnace`, 17.4 by 17.4 by 4.4 m, which sets the player's vitality to 0 absolutely and
takes in each part). `ForceVolume.ApplyForce` pushes along `m_Velocity` (local -z, 0.6 m/s in the world after
`TransformVector`) and stops per world axis once that axis' speed is reached, so nothing moves faster than about
0.6 m/s inwards and nothing is drawn towards the axis. Its layers include Gameplay_Player; only free mode leaves the
player out. A part beside the boxes gets nothing.
`VrShaftPull` adds a pull of its own beside the game's, which stays unchanged: for each machine it measures the shaft
once with eight rays from the axis in 2 m slices (from the Moderate box's inner face out past the Gentle box while six
of eight rays meet a wall within 40 m; log "Shaft pull: ... slices"; a slice is as wide as its sixth nearest wall,
the corners of a square shaft, not the farthest, which at the mouth was a wall of the bay up to 30 m away), then a few times a second takes the loose parts
in it (the game's layers without Gameplay_Player, not kinematic, at most 17.5 t, nothing in the player's hierarchy or
in a hand, no tool afloat on its line, `VrLooseTools.Owns`). Each physics step a part outside the game's boxes is pulled inwards (2.5 m/s² up to 0.8 m/s along the
axis), and one farther than 7 m from the axis towards it (2 m/s² up to 0.6 m/s). With the setting
`Steuerung/SogBisZurSchachtwand` off or VR stopped, nothing is added. The boxes register themselves through a prefix
on `ForceVolume.FixedUpdate`, so the scene is not searched. Should the game's field `m_AffectedLayers` be gone after an
update, the mod's pull is off with a warning and the game's own goes on; should no box be found by its name, one line
says so. Open: whether the player should be drawn in too (that
would make the deadly trigger much easier to reach; Raik decides).

## The detonator's lever after a new shift (0.33.1)
Raik (2026-12-01): the detonator's red lever sometimes did not move under the trigger. `VrHands.PressDetonator`
looked for the lever ('..._Trigger' on `PRF_Tool_ExplosiveChargeDetonator`) once per game start and kept it. A new
shift builds the player and its detonator anew, so from the second shift on the kept lever was a destroyed object
and the lever stayed still, while the fingers still closed. The log of 2026-12-01 had the lever found once, before a
trailer restart, and never again. Now the lever is looked for on each detonator (`leverOf`), and forgotten with the
rest of the hands on unload.

## The scanner's zone nearer the head (0.33.1)
Raik (2026-12-02): the scanner's zone at the right of the helmet lay a little too close to the cutter's over the right
shoulder; it is to come about 3 cm nearer the head. `VrToolBelt.ZoneAt` gave the scanner everything within
`HelmetReach` (22 cm from the head) at the right of the helmet and in front of `ShoulderBehind`; the scanner is looked
for first, so that shell took hands reaching back for the cutter. The scanner now has its own `ScannerReach` of 19 cm;
the flashlight keeps 22 cm. The 3 cm given up are the cutter's where the body-measured cutter zone reaches them, and
nothing otherwise. Headset test open.

## The helmet's glass: dust, the sun's reflection, cracks and holes (0.34.0)
Raik (2026-12-04): damage to the helmet must show in VR with the helmet's frame shown or hidden (he uses the frame as a
vignette at most), and one should always see that there is glass in front of the face: a little dust, a little lens
flare. Where a crack's picture shows a hole, the pane should have a hole in fact.
- The game's cracks are `FXElement`s spawned as children of the helmet's model
  (`PlayerFXActionVitalityCountHelmetVFX.VFXParentTransform` = `HelmetObjectContainer.MeshGameObject`), their number by
  a vitality. `VrHelmet` hid the frame by switching that object off, which took the cracks along. It now leaves the
  object on and switches off only the renderers that are not under an `FXElement`; hidden, the helmet follows the head
  as in "Kopf" (the lamp with it), so the cracks stay in front of the face. The log names the model's renderers and
  materials once per helmet (`Helmet model '...'`), to tell how the game builds its glass.
- `VrVisorGlass` draws a pane of its own in the UI pass, under the visor display: a part of a sphere around the head
  (`VisorGlass`, 60 degrees to each side, 50 up and down, `Anzeige/HelmglasAbstand` 0.3 m out, fading at its rim), with
  `UI/Default` as the other overlays. Nothing of it is a file: the dust (specks, smears, scratches, 512 x 512) and the
  glow are made at run time.
- Dust and reflection follow the brightest directional light: faint in the shade, strong when one looks into the sun
  and a ray from the head towards it meets nothing. `Anzeige/Helmglas` (VR options, 0 to 1, 0.5) is their strength.
- Cracks of the mod's own: the player's `SuitComponent` against its `Max` and `SuitInformation.DangerPipCount` (below
  it the game counts the helmet as shattered, `GameOverMessageController`). A crack for each point lost (at most 6), at
  a place of its own for the shift, around the middle of the view; for each point below the danger count the newest
  cracks have a hole. Inside a hole nothing is drawn: no dust (cut out of the picture), no reflection while the sun
  stands in it. `Anzeige/Glasschaeden`: the mod's cracks (default; the game's effects on the model are then not
  shown), the game's, or both. `Experimente/GlasRisseTest` shows 1 to 9 cracks without damage, to look at them.
- Open, not seen in the headset: the pane's distance (too near cannot be looked at, too far and it is no visor), the
  dust against the stars, how the game's own cracks look in VR, where an impact struck (the cracks' places are not
  where one hit something), sound and a jolt as a crack comes.

Raik after the first look in the headset (2026-12-04): the pane and its round shape work, the cracks are all right;
the dust was far too coarse and too much and its light "looks like nothing"; the pane at 0.3 m is far too far away
(0.08 m to try); the sun's reflection should be a real lens flare; and a switch for the glass next to the helmet's.
- The log of that test names the helmet's model: the frame is the model's own renderer `Helmet_visor_shell`
  (`M_HelmetProxy`); below it are the game's damaged glass (`polySurface3` with `M_Glass_Cracked_HelmetVisor`,
  `Sprite_Visor_Crack2`, `FX_Helmet`, a `Quad` with `M_FX_VisorCrack`) and six `FXElement`s. So the frame is now the
  renderer on the model's object itself, and all below it counts as the game's cracks. The suit had 7 points and
  loses its air below 2, so holes come at 1 and 0.
- Dust: only specks about a texel wide and five hair-thin scratches, a picture of 1024 laid three times across the
  pane (about a pixel of the headset per texel). Next to nothing in the shade; it lights up around where the sun is
  seen through the pane (`VisorGlass.Lit`), written into the pane's corners (84 x 70) every frame. A hole is no longer
  cut out of the picture but out of the pane: its corners inside a hole are clear.
- The sun's reflection: thirteen parts (`VrVisorGlass.Parts`) from four pictures made at run time: a veil over the
  glass, a star with rays, a streak, a halo in three colors, six-sided reflections across the middle of the view.
- Each eye its own: at 8 cm the eyes are 0.4 pane distances off the pane's middle, so each sees the sun through
  another place of it (`VisorGlass.SunPoint`); the dust's light has a pane per eye and the reflection is placed for
  the eye drawn, else it would stand beside the sun for both.
- `Anzeige/HelmglasAn` (VR options "Helmet glass") switches all of it; off, the game's cracks show whatever is chosen.
- Limits: `UI/Default` blends, it does not add light, and nothing here reads the game's picture, so there is no real
  glare, no light bending in the glass, no reflection of the helmet's inside. That would need a shader of our own,
  shipped in the AssetBundle of the Unity helper project.

Raik's second look (2026-12-04): the reflection was cut off at some angles, looked flat instead of following the
glass, and lay over the whole view "as through opal glass".
- Cut off: the VR camera's near plane is 5 cm; a pane 8 cm from the head's middle is nearer than that to an eye in
  places. Everything of the glass is now drawn 12 times as far from the eye as it is, each point on its own line of
  sight (`Away`: a scale about the eye's place), so the eye's picture is the same and nothing is clipped.
- Flat: the reflection's parts were flat squares touching the pane. Each is now a patch of 10 x 10 fields bent onto
  the pane every frame (`Bend`).
- Opal glass: the wide veil (2.6 pane distances) is gone, the glow around the sun is small, all parts are weaker and
  the dust lights up only close around the sun.
- Two suns: Raik's pictures show the reflection about 12 degrees beside the sun the game draws (which has a star and
  a glare of its own). The eye's place was right (0.40 pane distances off the middle, by the log), so the bay's main
  light does not shine from where the sun is drawn. `VrVisorGlass.FindBody` now looks for the sun's body, something
  drawn with "sun" in its name or its parent's, far away, and the reflection stands where that is seen; without one it
  stays with the light. The log names the candidates (`could be the sun`). Not seen yet whether the game has such an
  object or paints its sun into the sky.

### The glass lit: light added to the picture (2026-12-04)
Raik asked for "a really good, realistic effect where the glass itself is lit". What was checked first:
- No Unity editor is installed on Raik's machine (no Hub, no editor on any drive), so no shader of our own can be
  built there; the `xrmanager` bundle comes from Marc's build of `unity/ShipbreakerVRUnity` (menu *ShipbreakerVR →
  Build for the game*). A shader would go into a bundle the same way, built with 2020.3.35f1.
- Shaders the game always has loaded (names in `Resources/unity_builtin_extra`, `unity default resources`,
  `globalgamemanagers.assets`, `resources.assets`): `UI/Default`, `Sprites/Default` and `Legacy
  Shaders/Particles/Alpha Blended` only lay a picture over the image; `Hidden/Internal-Colored` takes any blend but no
  picture; `HDRP/Unlit` can add, but draws through HDRP's own camera constants, not the matrices our pass sets. The one
  that fits is the engine's own lens flare shader, `Hidden/Internal-Flare`: `Blend One One`, no depth, no culling, the
  picture `_FlareTexture` times the corners' colors. It names no properties, so `_FlareTexture_ST` has to be set by
  hand (1, 1, 0, 0), else every corner reads the picture's first point.
- Whether it does that here is tried once when the glass is made (`VrVisorGlass.Tried`): a grey square in the colors
  (1, 0.5, 0) onto black, once and twice, read back. The log line `Visor glass: light is added to the picture with
  ...` has the values read; if they are off, or the shader is missing, everything is drawn with `UI/Default` as before
  (`Visor glass: ... drawn with UI/Default`).

What is drawn with it (`VrVisorGlassLight.cs`, the other part of `VrVisorGlass`; pictures and falloffs in
`VisorGlass`):
- The pane: its picture is a haze (`VisorGlass.Haze`, 0.3) with a fine grain and the dust's specks; the corners' colors
  are the light in the glass for the eye drawn. In the shade next to nothing (0.0015 of white), around where that eye
  sees the sun a veil (`VisorGlass.Veil`, 0.12 at the sun, a fifth of that 11 degrees off), and a sheen towards the
  rim on the sun's side, also with the sun beside the view (the ray towards the sun is now cast up to about 107
  degrees off the view). The grain is what keeps the wide, faint light from showing steps.
- Scratches: three pictures of hair-thin scratches, each running one way (0, 60, 120 degrees), fixed on the glass;
  around the sun a small mesh of rings lights each where its scratches run around the sun (a scratch shines when the
  light comes from across it). The sun's place only chooses which scratches shine, so nothing swims with the head.
- The glare: ten parts from one picture (an atlas 1024 x 512: a glare with needles, the halo with its colors apart, a
  glow, a hexagon), each a patch bent onto the pane, all in one mesh per eye and one draw.
- Cracks: laid over as before, plus light added along each (`Hidden/Internal-Colored` set to add), by how near the sun
  stands to that crack for the eye drawn; the strength goes with the draw as a property block, so the eyes do not
  share it. Each crack is a part of the cracks' mesh for that.
- A hole has none of it: the pane's corners in a hole are black, the scratches' corners too, and with the sun seen
  through a hole there is no glare.
- The amounts are shares of white added after the game's post-processing, where the picture is not yet in the
  screen's steps: 0.01 is already a clear grey on black space. Raik's "opal glass" came from light of that kind over
  the whole view, so the veil is weak and close.

Cost per frame: on the main thread the pane's 6035 corners are written for each eye only while the sun reaches the
glass (in the shade once), plus about 1300 corners of scratches and glare while one looks towards the sun. For the
graphics card one pass over the view per eye that adds one picture (as the dust before), and near the sun four small
draws more. Video memory about 12 MB of pictures (before: 6 MB).

Limits, as before without a shader of our own: nothing reads the game's picture, so the glass does not bend what is
seen through it and mirrors nothing; the light is added after the game's bloom, so it has none of its own beyond what
the pictures paint; the sun counts as hidden or not by one ray from the head. Not seen in the headset yet.

#### Raik's first looks at the added light (2026-12-04, evening)

- The self-test passed in the game (`Hidden/Internal-Flare`, drawn once (0.50, 0.25, 0.00), twice (1.00, 0.50, 0.00)),
  and the sun's body was found: `.../Salvage Bay Directional  (MAIN)/SunCard`, 17 degrees off the light.
- "Looks quite good already", then fine tuning: fewer and fainter scratches (one per 2600 points of a sheet instead of
  1500, `GlintAtSun` 0.65), the glare weaker and smaller (0.7 rad, light 0.42; glow, streak, ring and veil with it).
- 0.08 m was too close: the eyes cannot hold on to scratches and cracks there, each eye sees them elsewhere, which is
  tiring. `Anzeige/HelmglasAbstand` is 0.12 by default now. A value already in a player's config file stays as it is.
- The cracks: the first is the main one, larger and about in the middle of the view (one hits with the middle of the
  helmet); the others keep off the middle as before. Their lines follow a blow in a pane more closely: straight
  stretches with sharp bends, most rays short and a few long, a split at a small angle far out, straight lines across
  at four distances (many close in, few far out), crushed glass at the middle, each stretch its own brightness.
  Not seen in the headset yet.
- A shattered pane (`Damage.Shattered`: the suit at its last point and losing its air; `Experimente/GlasRisseTest`
  7 or more): the main crack becomes one large hole in the middle of the view, about 20 degrees to each side, its
  rim jagged (`LargeRimSteps` 30 corners, teeth standing in). The other cracks draw nothing inside another one's
  hole (`Lines.All`).
- The glass is thick (`GlassThickness` 6 mm, seen as 4 mm through the glass's bending of the light): lines and faces
  on the pane's far side are corners farther from the head (`Lines.Segment(..., far)`, `Lines.Face`), so each eye
  sees them at another place, as with a real pane; no shader does this, only depth. A hole's rim shows the broken
  face between its near and far edge (far edge farther out, another measure at each corner, lines down the face, a
  little green); a crack is a faint band to a second line on the far side, a little askew. Rebuilt when
  `Anzeige/HelmglasAbstand` changes, as the thickness is in pane distances. Not seen in the headset yet.
- Second round of fine tuning (Raik: "the right direction"): the glare thinner and smaller again (0.6 rad, light 0.32;
  glow, streak, ring and veil with it), a fifth fewer scratches (one per 3250 points of a sheet).
- Third round (Raik: glass, scratches, sun and halo "look quite good"): the reflections across the middle of the view
  (the six-sided ones) are gone, in the fallback drawing too. The glare is cut out where the glass has a hole,
  corner by corner (`ShineCells` 20, so a hole over a third of the glare takes that third away; before, the whole
  glare went when the sun stood in a hole). And as the glass keeps some light off the eye, the sun seen through a hole
  has a glow of its own that shows only in holes (`Shine.Through`).
- Raik in the headset (2026-12-04, late evening): the glass's thickness at holes and cracks is "quite cool" and stays
  as it is for now; glass, scratches, sun and halo look good. Not yet reported on: the cut of the glare at a hole's rim
  and the brighter sun in a hole.
- Leaking and destroyed differ (Raik, after seeing the large hole at 1 of 7 points): below `DangerPipCount` the pane
  has `LeakHoles` (3) small holes at once and one more per further point lost; the large hole in the middle is only
  for the destroyed helmet, no point left. In the game: 7 points, air lost below 2, so 1 point = three small holes,
  0 points = the large hole.
- The small holes of a leaking helmet are a little more than pinheads now (`SmallHole`: rim 0.06 of the crack's size,
  3 to 4 mm across at 12 cm, before 1 to 1.6 cm), their rim's line and broken face narrower to fit.

## "VR MOD" under the game's title (0.34.0)

Raik, 2026-12-04: the main menu shows "VR MOD" under the game's title as the mod's videos do, while VR runs. The title is the image `Canvas - FrontEnd/View - Logos/Logo` (455 x 100, left, its lower edge 3 units below the top of the button column; read from the frontend scene's bundle). `VrMenuTitle` hangs the lettering under it as a child and moves the title up by what the lettering needs; with VR off both are as the game has them. The picture (`Menu/VrMod.png`) is cut from the title card of Raik's videos and is the mod's own; the game's logo is neither changed nor shipped. Not yet seen in the headset: the log line "Menu title, ..." gives the sizes it found.

## The machines' pull takes the player's tools (0.34.0)

Raik, 2026-12-04: tools afloat on their lines should be caught by the processor's and the furnace's pull and draw the
player in by the line, "then one has to think of something"; a switch in the VR options under Physics. Until now
`VrShaftPull` left them out on purpose. With `Steuerung/SogErfasstWerkzeuge` (VR options, Physics: *Pull takes loose
tools*, off by default) the tools `VrLooseTools.Afloat` names are pulled anywhere in the shaft, also inside the game's
boxes, with 6 m/s² up to 2 m/s along the axis (parts: 2.5 m/s² up to 0.8 m/s) and towards the axis like parts. The
line (`VrLooseTools.Tighten`) passes that on to the body by the masses, and not at all while a hand holds on to
something. A 5 kg tool pulls with about 30 N: gentle on the body, the suit's thrust is stronger. Not yet seen in the
headset; the log says "Shaft pull: ... the player's tool ...".
## The grapple's function: Extended, first called Spider-Man (0.34.0)

Raik, after his first test (2026-12-04): it works; the step is called "Erweitert" (Extended), not Spider-Man.

Raik, 2026-12-04: an option "Grappler-Funktion" in the VR options under Physics, Normal or Spider-Man (an "extended"
step with a weak recoil from light parts is put off). His three pictures of Spider-Man: pulled to a wall at speed, he
turns and fixes the beam where he came from, and it brakes him and snaps him back; letting go at the turning point
he stands still; flying past a ship and fixing the beam to it, he swings around it.
What the game does (`LaserRope`, `GrapplingHook`, read from the decompiled code): by the mass of what is held
against the grapple's range (100 to 3000 kg, each strength upgrade adds 1000 kg to the upper end) only the part moves,
both move, or only the player (mass ratio 1). In that last case the rope pulls the player only when the ends are
farther apart than its length, with a soft spring that grows over 5 m of stretch; reeling shortens the length at
15 m/s. `VrGrappleSwing` (`Steuerung/GrapplerFunktion`) takes that case over while the reel is not held: its own
length (the distance at taking hold, or when the reel is let go), a pull of 4 m/s² per metre of stretch with a loss
of 0.3 m/s² per m/s, 40 m/s² at most (`GrappleSpring`, tested), and the same force the other way on what is held if
it can move. The game's own pull is kept out by raising its rope length to how far apart the ends are. Not yet seen
in the headset; the log says "Grapple swing: ...".
## F3: with VR off, as the flat game (0.34.0)

Raik, 2026-12-04: F3 is not an unload. The mod stays loaded and has two states it switches between at once, both
ways; with VR off everything of play is the game's: HUD, aim dots, tools as the game shows them, prompts for keyboard
or gamepad, the whole control. What stays with VR off, by his word: the "VR options" entry, the mod's mails, the own
posters (shown and selectable), the radio and the AI nodes (in the station and to be found in ships), and the two
plain fixes (the grapple's reel, the option lists' scrolling).
How the mod runs: `Plugin.cs` attaches the rig (`VrCamera`) to every game camera, VR or not, so every step of
`VrFrame` runs always and has to ask `VrXr.IsRunning` itself; `VrXr.Stop` tears nothing down, `VrCamera.LateUpdate`
does on the change. An audit of all 140 files found most steps going back by themselves and these that did not, now
closed:
- the new or mirrored cutter in the hand and on the workbench (`VrToolMirror.Off`, applied only in VR);
- arms and fingers: `VrHands.KeepLength`, `Shorten` (undone by `Unshorten`) and `AtControl` only in VR, and
  `VrToolModels.PosesRightArm`;
- the game's UI camera stayed on the mod's texture with its size and aspect (`VrUi.Late` gives it back);
- the station: walking went on when F3 came while walking (`VrCamera.FollowGameCamera`, `VrHabWalk.AtBed`), the
  extra way to the terminal stayed (`VrHab.TerminalTurn`);
- a second tool stayed out (`VrDualTools.PutAway` on the change, `Check`), thrust mode Realistisch switched the
  game's auto brake off in the flat game too (`NoAutoBrakePatch`), the kiosk's housing and platform stayed fitted
  (`VrKiosk.Off`), `ChargeMarkerPatch`.
Left as they are, small: the Hab's base post-processing volume stays off until the next Hab state event; a part
flying into the hand at the moment of F3 stays where it is (`VrPullOff.Reset`); charges let go at the limit stay
without their hold until the count drops; the controllers stay listed as a gamepad that sends nothing; AI nodes laid
out and radio music started in VR stay (content). Not yet seen in the game.
### Collecting the mod's own things with VR off

Raik, 2026-12-04: the radio and the AI nodes stay to be found with VR off and get a prompt there; an AI node only
once it is off its wall, which only the grapple does; the radio always, with the collect prompt and the standard
animation. So with VR off `VrAiNode` still lays the collected nodes out in the Hab and lets the grapple take a node
off (its `Update` ran neither before), and `VrFlatCollect` offers the game's prompt (`VrStowPrompt`, no longer VR
only) while the view's middle is on the radio or a loose node within 3 m and nothing is in between; the game's
interact button then collects it as a hand does over the shoulder (`VrRadio.Collect`, `VrAiNode.Collect`), with the
left hand's grab for 0.45 s through the animator's own parameters (`VrHands.FlatGrab`). Not while the game shows a
prompt of its own. Not yet seen in the game: whether the prompt shows the interact key's picture and whether the
grab reads as the game's pickup is to be looked at.
## Climbing as Hachimaki, first called Juri Gagarin (0.34.0)

Raik, 2026-12-05: the step is called "Hachimaki", the nickname of the main character of the anime Planetes (the
config value is `Hachimaki`). Only the word is used, nothing else of the series.

Raik, 2026-12-03/04: a third way of climbing beside Simple and Realistic (`Steuerung/Hangeln`, his name for it, in
jest). Flying along a hull and taking hold with one hand, the hand stays and the body's way carries it on round the
hand, the view with it, as hanging on a bar; and with grip and trigger the hand stays as it is, turned from there
the body follows slowly, with inertia. Not for sensitive players; the two other ways are unchanged.
How: `VrClimb.Gagarin`, from `Twist` when not both hands hold. With one hand on a fixed hold (`TwistsFixed`) and the
other on nothing, the body turns (`bodySpin`, taken by `VrBody` as the two-hand twist is) as fast as its way goes
round the hold: arm x way / arm² (`ClimbSwing.Spin`, tested), the arm from the hold to the body's own place,
`player.position`, about which `MoveRotation` turns it. That is what makes it hold together: turned so, the hand's
place against the body goes round, `Pull` measures that as the hand's motion and asks for just the velocity the body
has, so the catch brakes only the way towards or away from the hold. Taken from the head or the centre of mass the
two would not agree and the swing would feed or starve itself. At most 4 rad/s; what the arm cannot hold tears the
hand off as before (ArmPull, CatchForce). The trigger: the grip's rotation in the world is kept at its press, the
turn back to it (`ClimbSwing.Back`) over 0.6 s, eased in over 0.35 s, at most 1.5 rad/s. `VrFlightComfort.Level`
is left out while it swings (`VrClimb.Swings`). The turn ends as the hand lets go. Left for later: the same with
both hands by the trigger (Raik: "one could"). Not yet seen in the headset; the log says "Climbing: the body swings
round ..." and "... is fixed as it is".
Raik's first test of Hachimaki (2026-12-05): it works in principle, but standing at a ship with one hand on it "the
physics freak out and tip me over". The log shows why: the swing ran at 0.2 to 1.9 m/s, the speeds his own arm gives
the body, so every move of the arm turned him. His rule: the body is carried round the hand only by the way one
comes with; once it is down to a speed the hand holds, the control is his, and the body's turn at the hold changes
only with both hands or by the trigger. So the swing now begins only in the step a hand takes hold at 0.8 m/s or
more (`ClimbSwing.Begins`; not with the other hand off a hold less than 0.3 s ago, when the speed is the arms'), and
is over for that hold once the body is slower than 0.4 m/s. Still to come, by his word: a function for both hands on
the wall with the triggers.
Hachimaki with both hands (Raik, 2026-12-05, after the trigger turn with one hand worked): with both hands on the
wall the twisting and swivelling of realistic climbing happens only while at least one trigger is held, and the
wrists turn the body as well: hands level side by side, both wrists tipped over, the body tips about the axis
across, which the hands' places cannot ask for. `VrClimb.BothTurn`: a hand with its trigger held is fixed as it was
at the press; the mean of the turns back (`ClimbSwing.Back`), only its part about the line through the two hands
(`ClimbSwing.About`), eased as with one hand, added to the twist. Without a trigger `Twist` returns before it turns
anything and the hands pull as ever. Realistic climbing is unchanged.
Raik's second test of Hachimaki (2026-12-05): going hand over hand with one hand, pushing off again and again, the
body still tipped over without the trigger; and floating along the wall at 3 to 4 m/s and taking hold, the body was
not drawn at all. "The force still acts in the wrong places." The log shows both: each new hold at the arm's own
1.2 to 2 m/s began a swing, and from 3 to 4 m/s the hand "glides to a stop" (above `HoldsUpTo` the hold goes along
with the body and the glove brakes it to rest), so by the time the hand held there was no speed left to ask about.
Now:
- A swing is for a hold out of a free flight: no hand pulling at anything for 1.2 s before (`freeFlight`, kept in
  `Twist`), and not with the other hand just off a hold. Hand over hand is half a second off the wall: none.
- While the hand glides, the glove's braking draws the body on past the hand: a pendulum about the hold under that
  braking along the way (`ClimbSwing.Spin` of the arm and the pull, 0.75 of it for the body's own inertia, 1.5 of the
  turn lost each second), so the body comes to rest stretched out ahead of the hand, as hanging from a bar.
- Coming to hold, it goes on with the turn the glide gave it, or begins from 1.2 m/s as before, and the way across
  the arm dies down over 1.2 s (`SwingCalm`), so a swing ends.
All of it by reckoning, not yet seen in the headset; the log says "glides at ... the body is drawn round it" and
"holds at ... : the body swings round it / no swing".
Raik's third test of Hachimaki (2026-12-05): gliding and taking hold, the body is swung round, bumps into the wall,
and by that knock the hand lets go; it should keep its hold through this kind of bump. The log had the hand torn
off 0.53 m from the hold (`TearOff`): swung round, the hand's place against the body goes round faster than the arms
may move the body, and the wall holds the body back besides. Now the hand the body swings round keeps its hold while
it swings and 0.8 s after, up to three times as far from the hold (`SwingHolds`), and the wall ends the swing (the
body stopped short of something by `KeepClear`: the glide's turn dies within 0.08 s, a swing at a hold is over), so
the body is not pressed on against it.
Raik's fourth test of Hachimaki (2026-12-05), four things:
- Drawn long on a hold and come to rest, the hand at times went wild until he let go and took hold again. And on a
  thin antenna (in effect an edge) the body went round and round, ten times. Both from the swing at a hold being read
  from the body's speed each step while the pull set that speed from the swing: fed by itself, it stayed at its
  most (the 1 % a step that was taken off could not win), and when it stopped the hand's measured motion still had
  the turn in it. Now the swing at a hold is a turn of its own (`holdSpin`): begun with what the body came with,
  dying down over 0.9 s whatever else happens, so at the most (4 rad/s) a little over half a turn in all, as he
  asked ("at most one turn, rather a half or three quarters"); and when it is over the body is drawn back softly
  and the hand's motion measured anew (`EndSwing`). A free flight is used up by the hold it led to.
- With both hands gliding along the wall there was no pull: now a little of it (`BothGlide`, 0.4 of one hand's,
  only about the line through the hands).
- With both hands on the wall and no motion, the twisting and swivelling may come without a trigger again; only the
  tipping at the wrists needs one.
Raik's fifth test of Hachimaki (2026-12-05): works rather well by now; one thing left: with the trigger held the hands should no longer turn on the walls, "that is really holding fast". The hand shown turned with its controller as ever (`VrHands.Grip`, flat on a surface) while the body turned after it. Now it keeps the turn it shows while `VrClimb.HeldFixed` (Hachimaki, a fixed hold, the hand's trigger held); let go of the trigger, it turns with the controller again.

Raik's sixth test of Hachimaki (2026-12-05): the pull should set in only at the end of what climbing reaches, "rather 3 m/s or a little over": moving a little up or down and taking an edge still swung him round too fast and too hard. `SwingFrom` is 3 m/s now (it was 1.2), for a hold and for a glide alike (a glide draws the body only if it began that fast, `glideDrawn`; both hands the same).
And the wall before the tools (the rule of 2026-11-26, `VrToolBelt.Update`): reaching for the wall near the hip or the shoulder he still got a tool. `VrClimb.WallNear` counted only what has no body or a kinematic one, and a ship's hull is a body that can move; now what weighs 100 kg or more counts as a wall too, and the rule also holds at the shoulder (the scanner's place), no longer only at the hips and the back.

Raik's seventh test of Hachimaki (2026-12-05), "not perfectly real, but more pleasant", flying at an antenna and
taking it:
- The turn that tips him across the antenna (from not meeting his middle) less: on an edge or a bar only 0.3 of
  what does not go about its line counts (`TiltShare`).
- With the hand held far out to the side the turn round the antenna is the strong one; that is what
  `ClimbSwing.Spin` gives by itself, and it stays.
- Taking it near his middle, no pirouette: where the hold lies less than 0.3 m beside the body's way
  (`ClimbSwing.Beside`), the body goes on past it (`StartPast`: the catch simple climbing has on an edge, `Stretch`,
  the hand staying and the arm braking with the handle's 900 N), and is turned so the head looks at the hold
  (`FaceHold`, `ClimbSwing.Facing`, over 0.4 s, at most 3 rad/s, to within 12°). Stopped within 0.8 m it is drawn
  back softly as ever; farther, the hand lets go and he flies on backwards, looking at the antenna. From 3 m/s
  that is 0.5 m of way, from about 3.8 m/s the arm is too short.
Not yet seen in the headset. The log says "... lies N m beside the body's way ...: the body goes on past it" and
"too fast for the arm".
Raik's eighth test of Hachimaki (2026-12-05): works well by now; but coming at an antenna faster and letting it sling him, the hand came off the antenna to the eye and snapped back, though the hold held: "the connection to the eye has to come first, without this spring travel". The hold did hold (`SwingHolds`), but the arm drawn is at most 15 % longer than the model's (`VrToolModels.Reach`, `MostStretch`), so with the body lagging the wrist stayed short of the hold. Now, while the body swings round a hold or is drawn past it (`VrClimb.StaysOnHold`), the arm may get up to three times as long (`HoldStretch`), so the hand stays on the hold.

Raik (2026-12-05): the trigger at a wall works well, with one hand it is "really cool"; but tipping the body by the trigger and the wrist and letting go meanwhile gave a rather strong impulse. It should be a turn, not a way: let go, the body stays where it is and the turn goes on a very little and is over. Turned about itself with the hand on its hold, the body goes round the hold, and `LetGo` let it fly on with that speed (`pushOff`). Now a hand let go within 0.3 s of such a turn leaves the body at rest against the hold, and `TakeSpin` carries the turn on with a time constant of 0.12 s.

Raik on the long arm (2026-12-05): "the hand stays on the antenna, but the arm is stretched by it. All of it has to stay on; the whole energy goes into the turn. The body is not deformed." So the three times longer arm is out again. Instead, while the body swings round a hand (`SwingHolds`) the pull is not held to the arms' force: the body keeps to the hold at once, so there is no lag for an arm to bridge, and what the body came with is the turn's (`holdSpin`) or gone. Past a hold on the long arm (`StartPast`) the body goes only as far as the arm reaches (0.75 m from the head), braked to stop just there (v²/2s, at least the handle's 9 m/s², at most 25 m/s²: from about 4.5 m/s on the hand is lost); the arm drawn may get 40 % longer there instead of 15.

## Realistic thrust: the brake and straightening up are the thrusters' (0.34.0)

Raik, 2026-12-05: at the highest step of the thrust mode (Schubmodus Realistisch) straightening up with the left
stick and braking with Y take fuel and go only as fast as the thrust allows: braking clearly slower; straightening
up never faster than now, slower if the thrusters would be.
- Straightening up took fuel already (AlignFuelPatch, 2026-11-20). Its speed is now the slower of 90 degrees a
  second and what the thrusters could do (`FlightThrusters.TurnRate`: a quarter turn, sped up for half and stopped
  over the other, the game's sideways thrust on 100 kg at 0.3 m from the middle of a body of 12 kg m²).
- The brake: the game brakes with `IThrusterData.BrakingForce` against the way and its own drain. `RealBrakePatch`
  (a postfix on `ThrustController.Update`, in VR only) cuts what it asks for to what thrusting at full against the
  way gives (`FlightThrusters.Against`, each of the body's axes with the game's own thrust) and takes the fuel
  thrusting that way takes instead of the brake's (`FlightThrusters.Drain`). The game still sets the speed to zero
  once it is below what its own brake would take away in a step.
The log says once what the two come to with the game's numbers. Not yet seen in the headset.
## The one hand gesture: the index finger held out (0.34.0)

Raik, 2026-12-05, in place of the finger gestures by the touch sensors taken out of 0.33.0 (cf0d318): "the only
gesture we make is the index finger held out, with a hand that is really free, nothing to take hold of near it, only
the grip pressed and the index finger without pressure or held far out". No touch sensors: the trigger's pull tells
(below 0.06 the finger is off it, and it stays so up to 0.2, so it does not flicker), the grip is pressed, the hand
holds nothing and no tool, and nothing a hand could take hold of is within its reach (`VrClimb.GrabNear`). Then the
empty hand's fist (`VrHands.Curl`) keeps its index finger straight (`arm.Point`, eased as the fist is) and the thumb
lies on the middle finger. The stiff finger that pushed the body off (0.33.0's try) is not part of it. Not yet seen
in the headset.
The blow of the fist on a device (`VrDevicePunch`) is heard through the suit since the commit before: the game's
sound of that hand taking hold, at the head; a first try, Raik and Marc may choose another.
Raik's test the same evening: "the index finger is somehow always out", also with the finger lying on the trigger. By the trigger's pull alone a finger lying on it cannot be told from one held away. So the trigger's touch sensor after all (`VrInput.TriggerTouch`, as 0.33.0's try read it; over Virtual Desktop it comes): the finger is off only when the sensor, having told of touches before, tells of none for 0.15 s and the trigger is not pulled (`IndexOff`). A controller without the sensor never points.

Raik, right after: the index finger held out should be stiff as well, unlike the other fingers, so it can push the air conditioner's button, and one can push oneself off a wall with it, slowly, "because of the little force in a finger". The buttons take every fingertip already (`VrButtons`, `VrHands.TryGetFingerTips`), so the pose is enough for them. For walls `VrHands.Poke`: a ray along the finger as drawn, from the knuckle to the tip, at where the hand is about to go; what it meets holds the hand back by how deep the tip would be in it, and that depth pushes the body off with 600 N a metre, 40 N at most (a loose thing met is pushed as hard the other way). Not right at a button, where the tip has to go in. And what is in reach decides as the grip is pressed, not afterwards (`GrabNear` is gone again): near a wall the grip takes hold, a fist made before may come to it.

The blow's sound on everything (Raik, 2026-12-05: the blow on a computer "works and sounds good"; the same sound for a blow on anything else, a wall, a sign, "simply more real, even if it does nothing"; the sparks stay with what can be stripped): `VrDevicePunch.Step` now also takes the fist coming onto anything solid that is not the player's own, at the same speed and no sooner again, and plays the sound with a short buzz.

The trigger's sensor, measured (2026-12-05): both controllers tell of a touch at no pull at all, and a finger lying on is lost only rarely (gaps mostly of a second and more, which are lifts; one of 0.28 s). The finger first counted as off after 0.15 s without a touch, then 0.4 s ("better, halfway"). Raik then: lying on should be the default and held out "what takes a little effort", the finger "really held far out by the sensor's data". The controller has only `TriggerTouch`, touch or none, no distance; so the effort is in the time: off after 0.8 s without a touch, on again at once.

## The body's shape: a head with the headset, a slim chest, tools that give way (0.34.0)

Raik, 2026-12-05, on extended body physics:
- The tool against the own arm stays where it is (with the tool physics): "for later, perhaps too much".
- The arms pushing small loose things (`VrArmPush`) belong to extended body physics and are on only with it.
- The head: he comes close to every surface, which is good, but very often slides a little too far and looks
  through it. The game's one sphere (`VrHitbox`) sits where the game has the head; the headset leans out of it.
  `VrBodyShape` adds a ball of 13 cm that goes with the headset itself, always while VR runs.
- The chest: with extended body physics a slim shape from 20 to 72 cm below the eyes, 30 cm across, along the
  playspace's up: no wider than the chest itself, no legs. For the feel of a body and so that one no longer fits
  through every hole the head alone passes.
  Both are capsules on children of the player's body, on its sphere's layer, placed against the body each frame the
  rig is placed; the body's centre of mass and inertia are set back after they are added.
- The tools on the body (`VrBeltGrapple.Give`, with extended body physics): a ray from the chest's middle out
  through where the grapple, the cutter or the detonator hangs and 14 cm beyond; what lies within pushes the tool
  back along that surface's outward direction, at most 8 cm, eased over 0.08 s. Closer than that it slips into the
  wall, which he accepts: it is about what one sees.
Not yet seen in the headset. To watch: a blow of the head or the chest counts for the game as any collision of the
body does (its damage from impacts), and a part held in a hand is kept from colliding with the body's shapes as
with its sphere (`VrClimb.Collide` takes all of the player's colliders).
Raik's first test of the body's shape (2026-12-05): the chest and the head "look good for now"; the tools on the body showed no movement at all, they clipped into the wall as ever. The log had them giving way by 0 to 4 cm: the one ray through where a tool hangs saw the wall only when it was nearly at the body, while the tool's ends were long in it. `VrBeltGrapple.Give` now asks the tool's own box as drawn, its middle and eight corners, and gives way by the deepest of them, up to 15 cm.

The tools on the body giving way to a wall is out again (Raik, 2026-12-05, after the second try with the tool's whole box: "still a little janky"; the effect is small and gives the game too little; an idea for later). `VrBeltGrapple.Give` is removed; the two tries are in the history (f3ea37a, 40ab5a0).

The options' hints (Raik, 2026-12-05): for a list setting (thrust complexity, thrust control, climbing, grapple function ...) the strip below the list no longer tells of every choice at once, only of the one that is set, in a somewhat larger type. `OptionHint.Active` cuts that part out of the one hint text (from the choice's name and a colon to the next choice's; a name with brackets by its first part), `VrSettings.Hint` keeps it per value; a hint without such parts stays whole. The strip's text is as large as fits (0.6 to 0.95 of the rows' size, before a fixed 0.75).

## Experiment: the body's heading from the headset's body tracking (0.34.0)

Raik, 2026-12-05, the last thing for this release: in his Titanfall 2 setup the headset's body tracking was tried to
turn the in-game body as the real one stands; whether that can be done here and tried. There it needed an OpenXR
layer of its own beside a closed DLL. Here the mod is inside Unity's OpenXR plugin already (its own features hook
xrGetInstanceProcAddr and xrEndFrame), so it asks itself: `VrBodyTrackingFeature` requests XR_FB_body_tracking
(`openxrExtensionStrings`, set before the loader starts), makes a body tracker for the session and reads the joints
once a frame, at the display time of the frame last handed in (`VrXr.FrameTime`, from the xrEndFrame hook), in the
app's space. `VrBodyTracking` takes only how far the chest is turned against the head joint and adds that to the
headset's own heading; `VrTorso` uses it as the body's heading in place of its guess from head and hands, and with
it everything that hangs on the body's frame (the model, the tools' places). Behind `Experimente/Koerpertracking`,
off by default, needs a restart; without the extension or the data nothing changes. From the Titanfall measurement:
a joint's +Y is its forward, the chest's turn jitters by half a degree, head against chest goes to 50 degrees
either way. Not yet run at all: whether the plugin (1.2.8) passes the extension on and the runtime gives a tracker
is what the first start's log says ("Body tracking: ...").

Since then (2026-12-05, all tried by Raik in the headset, Quest 3 over Virtual Desktop, runtime VirtualDesktopXR,
confidence 1.00):
- First it was kept local and always asked for. The chest's heading as the headset's heading plus a smoothed turn of
  chest against head made the body come along with the head for a moment and go back ("the only thing that really
  bothers me"). Now the heading is the line through the two shoulders (the upper arms' joints), taken as it is in the
  joints' space; only how that space lies against the headset's (head joint against headset) is added, followed
  slowly. The chest joint's own forward stood 25 to 30 degrees beside the head's with him standing straight.
- Bending forward ("that I bend forward to look down, and the standing point stays at the feet"): the line from the
  hips to the neck, less 8 degrees that count as standing straight, at most 75. `VrTorso.Lean` turns the model about
  its neck, the legs keep their direction, the tools on the body go with it (`VrToolBelt.BodyFrame`) and the chest's
  shape lies along the bent spine (`VrBodyShape`).
- "It works so well. Take it into the mod": VR options, Physics, its own heading *Experimental*, the row *Body
  tracking* (`VrSettings.BodyTracking`, still `Experimente/Koerpertracking`, off by default). The hint names what it
  needs: tested only with a Quest 3 over Virtual Desktop, body tracking allowed on the headset and the forwarding of
  tracking data switched on in Virtual Desktop; the same in the release notes and the README. The switch in Virtual
  Desktop is "Forward tracking data to PC" (Raik, 2026-12-06; its sub-switches, emulating SteamVR Vive trackers and
  Index controllers, do not matter here).
- The extension is asked for only with the option on at the game's start (`VrXr.LoadSettings`), so nobody else's
  runtime is asked for anything new; switching it on needs a restart, off works at once.
- Steam Link (looked up, 2026-12-05): it hands on hand tracking to OpenXR and SteamVR; nothing found that it hands on
  the Quest's body tracking, a user request for it from January 2024 is unanswered. Virtual Desktop also offers the
  body as emulated Vive trackers for SteamVR, which this does not use. Not tested: Quest Link (Meta's own runtime may
  offer the extension), anything else.
- The arms (Raik, 2026-12-06, experiment after 0.34.0: "the Quest really sees chest, shoulders, elbows and trunk"):
  the joints are read up to the right wrist's twist joint (17). Of each arm only the way the elbow stands off the line
  from its upper arm's joint (the shoulder) to its wrist's twist joint is taken (`VrBodyTracking.TryElbow`, smoothed
  over 0.05 s; 0.08 s first was a little slow for Raik), never the place: the suit's arms have their own lengths and the hands stay on the controllers.
  `VrHands.Elbow` turns its pole (the guess from the body and the hand's turn) towards that way, eased in and out over
  0.2 s (first 0.3 s), and by how clearly the arm is bent (nothing below 2 cm off the line, all of it from 6 cm), so a straight arm
  keeps the guess. Its own row *Body tracking: arms* (`Experimente/KoerpertrackingArme`, off by default, at once).
  The log names the tracked arm lengths and how far the tracked elbow stands from the guess. Not tried yet.
- Leaning to roll (Raik, 2026-12-07, to try): `VrBodyTracking.TrySideLean` gives the spine's angle out of the plane of
  up and the chest's forward (`LeanRoll.Side`, an arcsine, so bending forward neither counts nor magnifies the sideways
  part); `VrControls.RollFromLean` rolls around the head's forward as VTOL's hand tilt does (`RollSpeed`), nothing up to
  8 degrees, all of it from 25 (`LeanRoll.Rate`), through the tutorial's roll blocks. Not while a hand holds on, never
  with Stabilized. The lean is measured against the room, so the roll does not feed back. Row *Body tracking: lean to
  roll* (`Experimente/KoerpertrackingRollen`, off). Log: "Lean roll:" when it starts and stops. Not tried yet.
- Bending to pitch was tried the same day (forward or back more than 8 degrees tips the view, as the right stick)
  and taken out again: in the headset it threw the view about (Raik, 2026-12-07). Not to be tried again as is.

## Tools afloat are taken as they lie (0.34.0)

Raik, 2026-12-05, the last idea for this release: "when I take hold of tools afloat and reach into the grip, however
they are turned to me, they always fly into the hand. Make it so that, when they stand 90 degrees or more across the
hand, in any direction, one takes them as an object only and has to change one's hold, so that one has to reach for
the grip within a certain cone for it to glide into the hand at all."
While a tool is held, `VrLooseTools.Fit` measures how its model is turned against the controller of that hand
(`Tool.TurnIn`, smoothed as the hand's place on the model is). `VrLooseTools.Zone` gives a tool afloat as a grip to
take only while it is turned less than `ToolGripFit.Cone` (90 degrees, the whole turn between the two, so rolled over
counts as well) from that; for a hand that has not held it, the other hand's hold mirrored; not measured at all, any
way will do. Otherwise the hand's grip finds no tool and holds it by its housing as any loose part (`VrClimb`), as it
did outside the grip's ball before; the belt's light buzz at the grip comes only when the tool can be taken. A grip
pressed at a tool turned too far is logged ("Loose tools: ... turned N° from how that hand holds it"). Not yet seen
in the headset.

## Thumbs up (0.34.0)

Raik, 2026-12-06: "as with the index finger, we now do the thumbs up as well. The function is the same, only with the
thumb: when it does not touch the controller, it is thumbs up." And the hand gestures' switch goes under Physics,
Experimental, beside body tracking.
`VrInput.Hand.ThumbOff`: the touch sensors under the thumb (`primaryTouch`, `secondaryTouch`, `primary2DAxisTouch`, and
`ThumbrestTouch` where there is one), as many as the controller has, tell of no touch for 0.8 s (as the index finger's),
no button is pressed and the stick is not moved. Sensors that tell of nothing while a button is held for a second do
not count, until they tell of a touch. The first time, the controller's touch usages are logged ("Input: the ...
controller tells where the thumb is").
`VrHands.Curl`: the same free fist as for pointing (`arm.ThumbsUp`, eased as `arm.ThumbOut`), and `ThumbUp` on top of
where the fist's thumb lies: its bones in one line, the whole thumb turned at its base to stand up off the fist, from
the little finger's knuckle towards the index finger's, leaning back a little. The thumb is not stiff as the index
finger is. Each change is logged ("Hands: ... thumb goes up").
Raik's right controller: its stick's sensor hangs (tells of a touch for good), so his right thumb never goes up; he
tests with the left, the right hand runs the same code. Not yet seen in the headset.

## Tools knock loose things aside (0.34.1)

Raik, 2026-12-06: with a tool in the hand one should knock away small things and fragments that do not weigh 100 kg,
as with the hands' impulses, "but quite a bit stronger: the tools weigh 5 kg and are rigid, not as squishy as the
hands. 5 kg plus the movement."
Before, with extended tool physics, every loose thing stopped the tool as a wall does (`VrToolCollide.Free`), and the
tool pushed nothing; pushing heavy parts with the tool had been tried and left out earlier.
`VrToolPush`, late in the frame after the arms (`VrArmPush`): the tool's shape as `VrToolCollide` placed it this frame
(`TryGetPose`: the boxes of its model, or the ball along it for the second tool), grown by 1.5 cm and swept from last
frame's pose in steps of 3 cm. A blow as of a body of the tool's mass (Tool weight, 5 kg, plus 3 kg of the arm behind
it) into the thing at the speed the controller's pose goes into it at that point, half elastic: the thing gets
1.5 × M / (M + m) of that speed, at most 10 m/s. Up to 25 kg the tool goes through the thing (`VrToolPush.Passes`,
asked in `VrToolCollide.Free`) and pushes it on each frame it is in it (the bounce only the first frame); heavier, up
to 2000 kg, the tool stops at it as before and it gets one blow as the tool comes to it. Held things, tools afloat,
the player's body and parts just let go (`VrArmPush.Spares`) are left alone. A buzz per blow, the log names each
("Tool push: ..."). No push back on the body (the hands' blows have none either). Not yet seen in the headset.

## Options with presets (0.34.1)

Raik, 2026-12-06/07: the VR options were too long to find one's way. Comfort, Gameplay and Physics start with a preset
row (`VrOptions.Preset`, `PresetRow`): three levels, each a value for a list of rows; the row shows the level all of
them are at or Custom, and a step sets all of them (from Custom to the first or the last). Personal rows are left out
(head height and sideways, world scale, hand tilt, visor and menu places, the turning value, thrust dead zones, forces,
the experiments). Rows can hang on other settings: `Row.Dynamic` refreshes them on any change, `Row.LabelNow` renames
(the turning row is *Turning speed (°/s)* or *Turn step (°)*, `SliderRow.Pick` choosing `Drehgeschwindigkeit` or
`Drehschritt`), `Row.Enabled` greys a row out (selectable off, alpha 0.4) and makes it ignore input (*Movement
direction* only with Shooter). `SomeOf` offers only some values of an enum (Thrust complexity without Simple).
- Turning: `Steuerung/Drehart` (Stufenlos/Schritte), `Drehgeschwindigkeit` (°/s, 10-240) and `Drehschritt` (°, 10-90),
  taken over from the old `Drehen` (Snap30/45/90 to the step); smooth speed once from the game's mouse sensitivity (47.5
  times it, `DrehgeschwindigkeitUebernommen`). Pitch still follows the game's vertical sensitivity.
- Brake assist (`Steuerung/Bremshilfe`, `BrakeAssistPatch`): instead of Schubmodus Einfach (which becomes Standard with
  it). Brakes against the way at the jetpack's thrust that way (`FlightThrusters.Against`), fuel as thrusting
  (`FlightThrusters.Drain`), also with the beam on. While the grapple reels in (`GrapplingHook.IsRetracting`) no
  braking but at most 15 m/s; after the last hand lets go (`VrClimb.LetGoAt`) 2.25 s of drift unless thrust or the reel
  came after (`BrakeAssist.Drifts`). Log "Brake assist:".
- Motion vignette (`Anzeige/Bewegungsvignette`, `VrVignette`): measured on the rig (turn rate, speeding up, a little
  speed), faded over ~0.25 s; a ring per eye around that eye's straight ahead, clear within 42/35/28 degrees, black 14
  degrees beyond, drawn in our UI pass under the HUD. Not tried in the headset yet.
- Movement direction (`Steuerung/Bewegungsausrichtung`): Shooter's forward from the head (`HeadRotation`) instead of the
  left controller's aim.
- Not built yet: handedness of the controls (thrust hand and turning hand swapped); the buttons on the right
  controller need checking for conflicts first.
