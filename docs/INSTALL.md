# Installing ShipbreakerVR (test build)

> **Built with AI.** This mod was developed with the help of AI: most of its code and documentation were written by
> an AI assistant (Claude by Anthropic), directed, reviewed and tested in the headset by a human. See the
> [disclaimer](../DISCLAIMER.md).

## Requirements
- Hardspace: Shipbreaker (Steam, version 1.3.x) on Windows
- A PC VR headset with an active OpenXR runtime (Meta Quest via Virtual Desktop, Quest Link/Air Link, SteamVR, …)

## Install
By installing you accept the [disclaimer](../DISCLAIMER.md). Back up your save games first.

1. In Steam: right-click Hardspace: Shipbreaker → Manage → Browse local files.
2. Extract the whole release ZIP into that folder (where `Shipbreaker.exe` is). Merge folders, overwrite files.
3. Start the game. The first start takes a bit longer while BepInEx sets itself up.

## Use
- Connect the headset and start the game; VR starts right away. **F3** toggles VR.
- **F4** (or holding the **left stick** in for 1.2 seconds on the controllers) recenters the view on the headset: position, and in menus also view direction and the menu canvas.
  Menus always appear at eye height, also when you look up or down.
  The row "Center view" at the top of the VR options does the same.
- Own posters: put PNG or JPG files into `BepInEx\ShipbreakerVR-Poster`, the folder appears after the first visit to the station. They join the pictures you can choose for the posters there, once LYNX has allowed them by a message in the station's inbox after the tutorial shift.
- **F7** at one of the station's monitors switches its screen look.
- For bug reports, set `Diagnose = true` under `[Debug]` in `BepInEx\config\de.marczahn.shipbreakervr.cfg`. Then
  **F8** or **B and Y together** writes what is drawn around you into the log, and load screens and frame times are logged too.
- The keys can be changed under `[Tasten]` in the config file, for example `AnsichtZentrieren = F9` or
  `VrAnAus = F3 + LeftControl`.
- The station between shifts has its own render resolution, the row "Station resolution" in the VR options. If the view wobbles
  slightly at the monitors when you move your head, the graphics card misses the headset's frame rate there; lower it
  until that stops.
- If your view sits too low or off to one side in the suit, move it with the rows "Head height" and "Head sideways" in
  the VR tab (up to 10 cm each way). The helmet stays put; only your eyes move inside it.
- Settings: in the game's options (tab "VR") or in
  `BepInEx\config\de.marczahn.shipbreakervr.cfg`.

### Flying with the controllers
![Flying controls](images/flying.svg)

Switch it in the options row "Thrust control type" in the VR options. Hold the left trigger, then:
- move the controller away from where it was when you pressed it to fly that way,
- tilt it sideways to roll; the further, the faster.

With the row "Rolling (VTOL)" on *Left stick* you roll with the left stick's left and right instead, without the
trigger, also with a tool in the left hand (not while a hand holds on); tilting the controller then rolls nothing.

Thrust starts 2 cm away from that point and is full at 10 cm. While the controller is tilted, the hand has to move further: 2.5 cm more per 10 degrees of tilt, so rolling alone gives no thrust. The rows "Thrust deadzone" and "Full thrust at" change
both; full thrust always stays at least 5 cm beyond the deadzone.

The right stick turns (left/right) and pitches (up/down), the further, the faster; it needs no trigger. The row "Turning"
switches turning to steps of 30, 45 or 90 degrees per flick. Y brakes. Pressing the right stick opens the pause menu
(also in the station), holding the left stick in for 1.2 seconds recenters the view, and a short press while flying straightens you up. Mouse, keyboard and gamepad keep working.

While the grapple holds something heavy, the flat game stops thrust and brake and lets you swing on the rope instead.
With controller flying you keep flying and braking as usual; the rope keeps pulling, and it snaps if you fly farther
away than the grapple reaches.

A small globe at the bottom of the visor shows where the left controller is while you hold the trigger: its center is
where you pressed it, its surface full thrust, the small inner globe the deadzone, and a small cross in it moves and turns with your hand. It is
always shown while you fly.

### Tools in the hand
![Hands](images/hands.svg)

![Tools on your suit](images/body.svg)

![Tool buttons](images/tools.svg)

With the row "Aim with the hand" in the VR options on (the default), the tools aim where the controller that holds them
points, from the tool's muzzle. A thin laser shows where; the crosshair in the middle of the view is hidden meanwhile.
With an empty hand there is no laser: A uses what is in the middle of your view, marked by the game's dot, as in the
flat game.
- Squeeze the grip at your body to take a tool: grapple at the right hip, the demo charges' detonator at the left hip,
  the demo charges behind your lower back (with either hand), cutter over the right shoulder, scanner at the right side
  of the helmet. The controller buzzes when it is in such a spot. The grapple and the detonator hang where you can see
  them. The left hand at the left side of the helmet switches the flashlight on or off with the grip. Keep the
  grip squeezed to hold the tool; let go to put it away. The row "Handedness" in the VR options mirrors all these places
  and the backpack for the left-handed.
- With the row "Extended tool physics" on, a tool is put away by letting go at its place. Let go of the cutter, the
  grapple or the detonator anywhere else and it stays afloat, with the shape of its model, on a 5 m line to your hip:
  take it again by its grip, or take the line with a free hand and pull the tool in. A free hand can also take hold of
  the cutter or the grapple in the other hand: the grapple follows more quickly then, the cutter gets steadier.
- Each hand can hold a tool, so two of the cutter, the grapple and the demo charges can be out at once; each hand's
  trigger and buttons work its own tool. Every tool exists only once: the grip of the other hand squeezed right at the tool's
  grip hands it over. The scanner hides the other hand's tool while you scan; keep that hand's grip squeezed and its tool
  comes back when you let go of the scanner. The row "Two tools at once" in the VR options switches this off, so a tool taken
  with one hand replaces the one in the other hand.
- On the controller that holds the tool: trigger = use the tool (cut, grapple, place or detonate demo charges), A =
  use what you point at (A or X works from either hand, also an empty one), trigger + A = throw, B = switch the tool's
  mode, trigger + B = reel in. In the left hand X and Y stand for A and B, and controller flying pauses until you let
  go; the right stick still turns. With a demo charge or the detonator in the left hand Y brakes instead. The grapple's
  tethers are below.
- The cutter's line starts out horizontal. A on the cutter switches between horizontal and vertical cuts (the right
  mouse button in the flat game), and the line also turns with your wrist. That hand's A then does not use things;
  the other hand's A or X does.
- The suit's hands follow your controllers and close while you squeeze the grip.
- The flat game never showed the cutter's right side, which is coarse and plain. With "New cutter model" on in the VR
  options (the default), the mod builds a cutter with the left side's detail on both sides, its own paint on the right
  and a grip that leans forward. With it off, the mod copies the detailed left side onto the right, mirrored (small
  print there reads backwards); `CutterSpiegeln = false` under `[Bild]` in the config file switches that off too.
- If the cutter, the grapple or the detonator does not sit right in your hand, switch on "Adjust tool grip" in the
  VR options. While one hand holds the tool, squeeze the grip of the other hand at the tool to grab it, then move and
  turn it into place; letting go stores it, separately for each tool and hand (the detonator once, mirrored for the
  other hand). A demo charge placed by hand is passed from hand to hand until it lies right; when the other hand lets
  go, that hold is stored. Switch the row off again when you are done (while it is on,
  the other hand does not take tools from the body). The values are in `BepInEx\config\de.marczahn.shipbreakervr.cfg`
  under `[Justierung]`; delete one to get its default back.

### Cutter and demo charges
![Cutter](images/cutter.svg)

![Demo charges](images/charges.svg)

- Cutter: the trigger cuts, A switches the Splitsaw between horizontal and vertical cuts (the line also turns with your
  wrist), B switches between the Splitsaw (a line) and the Stinger (the point the laser shows). A bright dot marks
  where the laser hits; with the Splitsaw, small dots on the parts show where the cut goes.
- Demo charges: they are behind your lower back, their detonator hangs at the left hip. A charge comes into your hand
  as a thing of its own; bring its back to the surface and let go, and it goes on as you hold it. The line on the
  charge is the cut. Let go away from a surface it floats (with "Extended tool physics", else it goes back by itself);
  take it again, hand it to the other hand or put it back behind your back. The detonator goes into the other hand.
  The row "Demo charge placing" in the VR options adds the game's preview: *Automatic* (the default) shows where the
  charge goes on, at the surface you hold it to, or else where you point the controller. The trigger puts it on there;
  keep the grip squeezed and the next charge comes into your hand. A red preview means the place is taken: the charge
  does not go on there. *Manual*: no preview, no trigger.
- To take a charge off a wall, hold on to the ship with one hand, hold the charge with the other and pull it away
  from the wall for about two seconds. The charge comes off into that hand.
- With the detonator in your hand the trigger detonates: two fingers press its lever. The visor shows how many charges
  are left while you hold a charge or the detonator.

### Grapple and tethers
![Grapple and tethers](images/grapple.svg)

B switches the grapple between two modes. The controller buzzes twice when the tether mode starts and once when
grappling comes back.
- Grappling (light blue laser, a bright dot where it hits): the trigger grapples, as in the flat game. B only switches to
  the tether mode, however long you hold it; tethers are placed and recalled there.
- Placing tethers (light blue laser, a blue ring lying where it points): pull the trigger at the start of the tether and let go at
  the end; a line shows the tether meanwhile. The tether you point at lights up orange, and a tap on A removes it;
  pointing at no tether, A uses what you point at. Hold A to recall all tethers. B switches back to grappling however
  long you hold it.

### Holding on and climbing
Squeeze the grip of a hand that holds no tool close to anything: the hand holds on right there. Move the hand to pull
yourself along it, hand over hand with both hands, or with one hand while the other works a tool. Who moves depends on
the masses: the station, fixed hulls and anything too heavy for the game's own grab stay put, light parts come to your
hand instead. Let go while the hand moves to push off; you keep that speed. While the left hand holds on, controller
flying pauses. Near an airlock console or a switch the grip holds on too; A or X works it. The row "Hold on and climb"
in the VR options switches this off.

On large things the hand lies on the surface, its fingers laid on and curling over edges; only small things and a
lever's grip are held in a fist. At an air conditioner's button the fingers stay straight and press it in.

An empty hand away from any surface closes into a fist as far as you squeeze the grip, and opens the same way.

Taking hold faster than 2 m/s along a surface, the glove glides on and brakes evenly ("Glove brake", 215 N a hand);
seams take some speed, a step up catches the hand, at a drop-off it lets go. With "Climbing" set to *Realistic* your
body has inertia: your arms speed it up only with their force ("Arm force"), and taking hold, a hand held still stops
the body after a short glide ("Catch force"), while a hand moved back along with the body, hand over hand, keeps your
speed. Too fast to stop within half a meter, the hand is torn off.

With your free hand you can also take hold of the tool in your other hand, anywhere on it.

Things to collect (cables, circuit boards, data cassettes and the like) can be held like any light part. Bring one
behind your left shoulder, where a light buzz tells you are there, and let go of the grip: it is collected as with A or X, with a short rattle and a buzz in the
controller. The row "Stow over the shoulder" in the VR options switches this off.

### Free walking in the station
![Free walking in the station](images/station.svg)

### Menus with the controllers
![Menus and keyboard](images/menus.svg)

In menus both controllers act as one Xbox gamepad, each button where its counterpart sits, so the game shows gamepad
button prompts:
- sticks = sticks (left: navigate, right: scroll), right stick pressed = R3 in menus
- A/B/X/Y = A/B/X/Y (A confirms, B goes back)
- triggers = shoulder buttons (switch tabs), grips = triggers
- pressing the right stick = Start: in gameplay and in the station it opens the pause menu, on loading screens it
  cycles the tips. In the station it works where Esc does, not inside a terminal screen. In menus it is R3, since the
  game would read Start as "confirm".
- holding the left stick in for 1.2 seconds recenters the view, like F4, everywhere; a short press straightens you up in flight (with the thrust mode *Realistic* on the suit's fuel, like the maneuvering thrusters). To center again, let go and hold it once more.

There is no View button and no D-pad; the left menu button stays with Virtual Desktop. In gameplay only the right
stick press reaches the game.

## Uninstall
Delete `winhttp.dll` from the game folder (disables all BepInEx mods). For a full removal also delete `BepInEx\`,
`doorstop_config.ini`, `.doorstop_version`, `Shipbreaker_Data\Plugins\x86_64\UnityOpenXR.dll`,
`Shipbreaker_Data\Plugins\x86_64\openxr_loader.dll` and `Shipbreaker_Data\UnitySubsystems\UnityOpenXR\`,
or let Steam verify the game files.

When reporting problems, please attach `BepInEx\LogOutput.log`.

## Included third-party components
All license texts are in `BepInEx\plugins\ShipbreakerVR\licenses\`; `THIRD-PARTY-NOTICES.md` lists the sources.

| Component | Files | License |
|---|---|---|
| BepInEx 5.4.23.3 | `BepInEx\core\BepInEx*.dll` | MIT |
| HarmonyX, MonoMod, Mono.Cecil (shipped with BepInEx) | `BepInEx\core\0Harmony*.dll`, `MonoMod.*.dll`, `Mono.Cecil*.dll` | MIT |
| Unity Doorstop 4.4.0 (BepInEx loader) | `winhttp.dll` | LGPL-2.1 |
| Unity OpenXR 1.2.8, XR Management 4.2.1, Input System 1.0.2 | `Unity.XR.*.dll`, `Unity.InputSystem.dll`, `UnityOpenXR.dll` | Unity Companion License |
| Khronos OpenXR loader | `openxr_loader.dll` | Apache-2.0 |
| XR settings derived from ShipbreakerVR by Raicuparta | AssetBundle | MIT |

The LGPL-licensed `winhttp.dll` is shipped unmodified; its source code is available at
https://github.com/NeighTools/UnityDoorstop (tag v4.4.0).
