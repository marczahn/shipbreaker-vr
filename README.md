# ShipbreakerVR

Play **Hardspace: Shipbreaker** in VR: look around your cutting bay with your own head, fly with your controllers,
take your tools off your suit and aim them with your hands, hold on and climb along the ship, and use the menus with
your motion controllers.

**[Download the latest version](https://github.com/marczahn/shipbreaker-vr/releases/latest)**

> **Early test version (alpha).** The mod is playable, but expect rough edges and missing pieces. This is an
> unofficial fan project, not made or supported by the game's developers. Use it at your own risk, see the
> [disclaimer](DISCLAIMER.md).

> **Built with AI.** This mod was developed with the help of AI: most of its code and documentation were written by
> an AI assistant (Claude by Anthropic), directed, reviewed and tested in the headset by a human. See the
> [disclaimer](DISCLAIMER.md#8-ai-assisted-development).

- [What you get](#what-you-get)
- [What you need](#what-you-need)
- [Installing](#installing)
- [Playing](#playing)
- [Settings](#settings)
- [Something is wrong](#something-is-wrong)
- [Questions](#questions)
- [What does not work yet](#what-does-not-work-yet)
- [Getting help and reporting bugs](#getting-help-and-reporting-bugs)
- [Uninstalling](#uninstalling)
- [Keeping it free](#keeping-it-free)
- [Thanks](#thanks)

## What you get

- **Real VR from the first second.** The game starts in your headset, intro and loading screens included. Look around
  freely; your body turns with your head.
- **Fly with your controllers.** Move your hand where you want to go, the other controller turns you. How flying
  feels is up to you: the VR options offer several ways to turn and to slow down, from braking by yourself to keeping
  every bit of speed as in real space.
- **Tools in your hands.** Grab the grapple, cutter, demo charges, their detonator and the scanner from your hips,
  back, shoulder and helmet with either hand, one in each hand if you like, and aim them where your hand points. Let
  one go and it floats beside you on its line; demo charges can be put on by hand. A thin laser shows where, with a
  bright dot where the grapple's or cutter's laser hits. The grapple has a second mode for placing tethers. The cutter's
  plain right side, never seen in the flat game, gets the detail of its left side.
- **Hands that touch things.** Hold on to anything with an empty hand and climb along it, pull light parts to you, and
  with **Extended physics** push heavy ones. The suit's hands follow your controllers, close around tools and parts and
  lie flat on walls. The controllers vibrate while you cut, while the grapple holds something and when you fire a
  tether.
- **Menus with the controllers.** No need to reach for the mouse: your controllers work like a gamepad in all menus.
- **Your HUD inside the helmet.** The game's display sits in your visor, menus float in the room in front of you, and
  the helmet frame moves with your head.
- **Walk through the station** between shifts if you like, instead of hopping between its spots, and hang your own
  pictures on its posters.
- **All VR settings in the game.** A "VR options" entry in the main and pause menu, with a short explanation for every
  setting.
- **Mouse, keyboard and gamepad still work**, if you prefer them for some things.

## What you need

- **Hardspace: Shipbreaker on Steam** (Windows). Other store versions have not been tested.
- **A gaming PC that can run VR.** The mod runs on the PC, not on the headset itself. It is tested with an
  RTX 4070 Ti; on weaker graphics cards you will likely need lower settings.
- **A PC VR headset**, for example:
  - Meta Quest 2, 3 or Pro connected through Virtual Desktop (this is what the mod is tested with), Quest Link or
    Air Link
  - Valve Index, HTC Vive and other SteamVR headsets (not tested yet, but should work)
- **VR controllers** to fly and use the menus. Without them you can still play with mouse and keyboard or a gamepad
  and only use the headset to look around.
- **Good VR legs.** You float in zero gravity and turn in every direction. If VR easily makes you feel sick, start
  with short sessions.

The game does not run in a standalone headset (a Quest without a PC).

## Installing

Before you start, make a copy of your save games, just in case.

1. **Download** the ZIP file from the [latest release](https://github.com/marczahn/shipbreaker-vr/releases/latest)
   (the file called `ShipbreakerVR-<version>.zip`).
2. **Open the game folder:** in your Steam library, right-click Hardspace: Shipbreaker, then choose
   **Manage → Browse local files**. A folder opens that contains `Shipbreaker.exe`.
3. **Unpack the ZIP into that folder.** Everything in the ZIP goes right next to `Shipbreaker.exe`. If Windows asks
   whether to replace files or merge folders, say yes.
4. **Start the game** as usual from Steam, with your headset connected and your VR app running (for example Virtual
   Desktop). The first start takes a little longer.

That's it. Updating works the same way: unpack the new ZIP over the old one.

More details and a list of everything the ZIP contains: [installation guide](docs/INSTALL.md).

## Playing

The controls depend on your settings in the [VR options](#settings). The tables and pictures below show the **default
settings**; where a setting changes what a button does, it says so. Each setting's explanation in the VR options always
describes how it works right now, so look there if something here does not match.

The settings that change the controls the most:

- **Thrust control type:** fly with the motion controllers (VTOL, the default) or switch it off and fly with mouse and
  keyboard or a gamepad, as in the flat game.
- **Brake assist** (Comfort): as soon as you stop giving thrust, you slow down evenly to a stop by yourself.
- **Thrust complexity:** what happens when you stop giving thrust and brake assist is off. *Standard*: the game's own
  automatic brake slows you down after a few seconds. *Realistic*: no automatic brake, you keep your speed until you
  brake or thrust the other way.
- **Turning** and **Turn around:** smooth turning or turning in steps, around your head or your body.
- **Aim with the hand**, **Two tools at once** and **Hold on and climb:** switch them off and the tools and the grip
  work closer to the flat game.
- **Walk in the station:** walk freely between shifts instead of hopping between the station's spots.

### Flying (with a Thrust control type other than Off)

![Flying controls](docs/images/flying.svg)

The left hand flies, the right hand steers. While the left hand holds a tool or holds on to something, it works that
instead, and flying pauses until you let go. With a demo charge or the detonator in the left hand, Y still brakes.

| I want to … | How |
|---|---|
| Fly in a direction | Hold the left trigger and move the controller that way. The farther you move it, the faster you go. |
| Roll | Keep the left trigger held and tilt the controller sideways. With **Rolling (VTOL)** on *Left stick*: push the left stick left or right instead, no trigger needed. |
| Turn left or right | Push the right stick left or right, smoothly or in steps (setting **Turning**). |
| Look up or down | Push the right stick up or down. |
| Slow down | With **Brake assist** you stop by yourself when you let go of the thrust. Otherwise it depends on **Thrust complexity**: in *Standard* the game's automatic brake slows you after a few seconds, in *Realistic* nothing slows you. With a free left hand you can also use the game's brake with a button on the left controller; the picture above and the explanation of **Thrust control type** in the VR options name it. |
| Open the pause menu | Press the right stick (also in the station). |
| Put the view back in front of me | Hold the left stick in for 1.2 seconds (or press F4 on the keyboard). |
| Get upright again | Press the left stick briefly while flying. You turn back to level, keeping your heading. |
| Find the point where thrust starts | Watch the small **flight globe** in the visor while you hold the trigger: its center is where you pressed it, its surface is full thrust. |
| Fly while the grapple holds something big | Fly and brake as usual. If you fly farther away than the grapple reaches, the rope snaps. |

With **Thrust control type** set to *Off*, you fly with mouse and keyboard or a gamepad as in the flat game; the hands, tools and
menus still work with the controllers.

### Your hands

![Hands](docs/images/hands.svg)

![Tools on your suit](docs/images/body.svg)

| I want to … | How |
|---|---|
| Take a tool | Reach to where it sits and squeeze the grip: grapple at the right hip, detonator at the left hip, demo charges behind your lower back (with either hand), cutter over the right shoulder, scanner at the right side of the helmet. The controller buzzes when you are there. The grapple and the detonator hang where you can see them. Left-handed? **Handedness** in the VR options mirrors all places. |
| Flashlight | Reach to the left side of the helmet with the left hand and squeeze the grip to switch it on or off. |
| Put it away | Let go of the grip. With **Extended tool physics** on, do that at the tool's place; anywhere else the tool stays afloat. |
| Let a tool go | With **Extended tool physics** on, let go of the cutter, the grapple or the detonator away from its place: it floats where it is, with the shape of its model, on a 5 m line to your hip. Take it again by its grip, with your hand roughly as it holds the tool: turned 90 degrees or more across your hand, the tool does not come into the hand, you hold it as an object and change your hold. A free hand can also take the line and pull the tool in, hand over hand. |
| Hold a tool with both hands | With **Extended tool physics** on, take hold of the cutter or the grapple with your free hand anywhere on it. The grapple follows your hand more quickly then; the cutter gets steadier, for precise cuts. |
| Hold two tools at once | While one hand holds the cutter, the grapple or the demo charges, take another of them with your other hand. Each hand's trigger and buttons work its own tool. |
| Hand a tool to the other hand | Squeeze the grip of the other hand right at the tool's grip, hand next to hand. Further along the tool the second hand only holds it. |
| Scan with a tool in the other hand | Take the scanner with your free hand. The other tool disappears while you scan; keep its grip squeezed and it comes back when you let go of the scanner. |
| Hold on and climb | Squeeze the grip of a hand without a tool close to anything: the hand holds on there. Move the hand to pull yourself along, with both hands hand over hand, or with one while the other works a tool. Light parts come to your hand instead; the station and fixed hulls stay put. Only really small things (nuts, bolts, debris) are held in a fist; on anything larger, a hoist truck or a console, the hand lies on it. Let go while moving the hand to push off. |
| Collect something | Hold a thing to collect (cable, circuit board, data cassette, ...) behind your left shoulder (a light buzz tells you are there) and let go: it goes into your backpack, with a rattle and a short buzz. |
| Take an AI node or the radio home | Hold an AI node on a ghost ship with the grapple for about four seconds until it comes loose (it does not come off by hand); a radio floats inside a ship now and then. Put it in your backpack like a thing to collect. With **Stow over the shoulder** off, press A (right hand) or X (left hand) while you hold it. It is yours once the shift is over and you are back in the station, where it gets its place; leave the shift for the main menu and it is back in the ship. Each save has its own collection. |
| Strip a device for a spare part | The devices you strip for the truck's parts (computer terminal, data bank, comms array and the like) are stripped by hand. Hold the device with one hand, then either hold on to the ship with the other and pull the device hand away, or close the other hand right beside the first (within about 20 cm) and pull the two apart; keep pulling for a second or two. Or make a fist (grip held, nothing in the hand) and hit the device three times. |
| Push heavy parts | Switch on **Extended physics** in the VR options. Hold on to something fixed with one hand and move a heavy part with the other, or hold two heavy parts and push them apart. The heavier a part, the slower it gets going. |
| Turn myself on a big part | Set **Climbing** to *Realistic*, hold the same big part with both hands and twist your arms against each other: past the **Climbing turn dead zone** you turn round the part, the more the heavier it is. With *Simple* you never turn. With *Realistic* your body also has inertia: your arms speed it up only with their force (**Arm force**, 500 N each). Taking hold, the hand stops at once; hold it still and the body glides on a little before it stops (**Catch force**, 900 N), or move it back with your body, hand over hand, to keep your speed and push on. |
| Put out a fire on my suit | Shake each hand hard back and forth, about seven quick strokes, until its flames go out. Left alone, the fire keeps burning. |
| Work an airlock console or a switch | Look at it and press A or X. The grip only holds on, also there: your hand lies on it as on a wall, and closes as a fist only round a lever's grip. |
| End the shift or use the kiosk | Look at the exit door or the kiosk on the MasterJack and press A or X, with its prompt, as in the flat game. |
| Press an air conditioner's button | Push it in with your hand: right at the button your fingers stay straight and press it, broken or working. |
| Make a fist | Squeeze the grip of an empty hand away from any surface: it closes into a fist as far as you press the grip, and opens the same way. |
| Use a tool with the left hand | Take it with the left hand. X and Y then do what A and B do, and flying pauses until you let go. With a demo charge or the detonator Y brakes instead. |
| Feel what I do | The controllers vibrate: the cutter's hand while it cuts, the grapple's hand while it holds a part (stronger the closer the part comes to slipping away), and a short buzz for each tether end. |

### Tool buttons

![Tool buttons](docs/images/tools.svg)

| I want to … | How |
|---|---|
| Use it | Point the controller and pull the trigger: cut, grapple, place or detonate demo charges. |
| Push things away with the grapple | Press A (X in the left hand) with nothing grappled, or hold it to charge the push. It goes where the grapple points, also at consoles: those are used with an empty hand. |
| Use what I point at | Press A or X, with either hand. With an empty hand it uses what is in the middle of your view, marked by the game's dot. Without a tool the trigger and B do nothing. On the cutter A turns the cut instead, so use the other hand. |
| Throw | Hold the trigger and press A. |
| Reel in what the grapple holds | Hold the trigger and press B. |
| Switch the tool's mode | Press B (cutter: Splitsaw or Stinger; grapple: see below). The demo charges and their detonator have places of their own instead. |
| Turn the cutter's line | Press A to switch between horizontal and vertical cuts. The line also turns when you roll your wrist. |

### Cutter

![Cutter](docs/images/cutter.svg)

| I want to … | How |
|---|---|
| Cut with the Splitsaw | Pull the trigger. It cuts along a line, horizontal at first. Small dots on the parts show where the cut goes. |
| Turn the line | Press A (X in the left hand) to switch between horizontal and vertical cuts, as the right mouse button does in the flat game. The line also turns when you roll your wrist. |
| Switch to the Stinger and back | Press B. The Stinger cuts the point the laser shows. |

### Demo charges

![Demo charges](docs/images/charges.svg)

The charges are behind your lower back, their detonator hangs at your left hip. **Demo charge placing** in the VR
options chooses how a charge goes on: *Automatic* as in the flat game, or *Manual*, by hand.

| I want to … | How |
|---|---|
| Take a charge | Squeeze the grip behind your lower back, with either hand. |
| Place a charge (*Automatic*) | Point at a surface and pull the trigger; the game's preview shows where it goes. Pointing at nothing, the trigger throws it where your hand points. |
| Place a charge (*Manual*) | The charge comes into your hand as a thing of its own. Bring its back to the surface and let go: it goes on as you hold it, and the line on the charge is the cut. There is no preview. Only the back clings: thrown or drifting against a wall with the front or the side, or tilted more than 45 degrees, the charge bounces off. |
| Let a charge go | Let go away from a surface. With **Extended tool physics** it floats where it is, and you take it again or put it back behind your back; without, it goes back by itself. |
| Hand a charge over | Take hold of it with the other hand, then let go with the first. |
| Take a charge off a wall | Hold on to the ship with one hand, hold the charge with the other and pull it away from the wall for about two seconds (the controller buzzes harder as it comes loose). With *Manual* the charge comes off into that hand; with *Automatic* you hold the charges again. |
| Take the detonator | Squeeze the grip at your left hip, where it hangs. |
| Detonate | Pull the trigger with the detonator in your hand: two fingers press its lever, and all placed charges go off. |
| See how many charges are left | The visor shows it while you hold a charge or the detonator, the charges in your hands counted in. |

### Grapple and tethers

![Grapple and tethers](docs/images/grapple.svg)

B switches the grapple between grappling (light blue laser) and placing tethers (light blue laser with a blue ring lying where it points).
The controller buzzes twice when the tether mode starts and once when grappling comes back.

| I want to … | Grappling (light blue laser) | Placing tethers (light blue laser with a ring) |
|---|---|---|
| Place a tether | – | Pull the trigger at the start, let go at the end. |
| Remove one tether | – | Point at it (it lights up orange) and tap A. |
| Recall all tethers | – | Hold A. |
| Switch the mode | Press B, however long. | Press B, however long. |

### Menus and keyboard

![Menus and keyboard](docs/images/menus.svg)

**In menus** both controllers act together like one Xbox gamepad: left stick to move around, A to confirm, B to go
back, the triggers switch tabs.

### Free walking in the station

![Free walking in the station](docs/images/station.svg)

By default you move between the station's spots with a stick, as in the flat game, and use what you look at.

**Walk in the station** is an option in the VR options, off by default, and replaces the spots. Sitting on the bed, A
stands up. The left stick walks, the right stick turns in steps. Near a screen or the exit, A uses it and B leaves it;
X opens the exit from anywhere (a line at the top of your view says so while you walk). Look at a poster from close by
and the triggers change its picture. Walking with a stick can make you feel sick.

**Own posters:** put PNG or JPG files into `BepInEx\ShipbreakerVR-Poster` in the game folder (the folder appears after
your first visit to the station) and they join the pictures for the station's posters, once LYNX has allowed them by a
message in the station's inbox after the tutorial shift.

**Keyboard:** F3 turns VR on and off, F4 puts the view back in front of you. Both keys can be changed in the config file (section `[Tasten]`).

## Settings

Choose **VR options** in the main menu or the pause menu, right above **Options**. The settings are in four tabs,
**Comfort**, **Gameplay**, **Physics** and **Graphics**, and every row explains itself when you select it. Changes apply
right away. Comfort, Gameplay and Physics start with a **Preset** row that sets the rows below at once: *Gentle*,
*Standard* or *Immersive* for Comfort, *Vanilla*, *Extended* or *Realistic* for the other two; it shows *Custom* when a
row differs. What is yours alone (head height, hand tilt, visor, turning speed, forces) is left as it is.
The ones you are most likely to need:

- **Center view:** puts the view and the menus in front of you again.
- **Render resolution:** how sharp the picture is. Lower it if the game stutters.
- **Alternate eyes:** draws only one eye per picture, the left and the right in turn, which makes the bay run much
  smoother on most processors. Switch it off (or press F11) if fast movements flicker too much for you.
- **Station resolution:** the same for the station between shifts, which is harder on the graphics card.
- **Turning:** *Smooth* or *Snap* (in steps, easier on the stomach); the row below it sets the speed in degrees per
  second or the step in degrees.
- **Motion vignette:** *Off*, *Light*, *Medium* or *Strong*: darkens the edge of your view while you turn or are moved.
- **Brake assist:** you slow down to a stop by yourself when you let go of thrust; after pushing off with a hand you
  drift for 2 seconds first; reeling in with the grapple goes no faster than 15 m/s. The easiest start if you get lost
  in free flight.
- **Thrust complexity:** *Standard* or *Realistic*, see [Playing](#playing).
- **Movement direction** (with *Shooter (stick)*): forward for the left stick is where the controller points, or where
  you look.
- **Rolling (VTOL)** (with *VTOL (trigger)*): roll by tilting the left controller (*Wrist*, the default) or with the
  left stick's left and right (*Left stick*), without the trigger and also with a tool in the left hand. Not while a
  hand holds on.
- **Climbing** and **Climbing turn dead zone:** with both hands on the same big part, *Simple* keeps you level, *Realistic*
  turns you round the part when you twist your arms past the dead zone (3 cm by default). *Realistic* also gives your
  body inertia, see **Arm force** and **Catch force**.
- **Glove brake:** how hard a hand gliding along a hull brakes you when you take hold faster than 2 m/s (215 N).
- **Arm force** and **Catch force:** with *Realistic* climbing, how hard your arms speed your body up (500 N a hand)
  and how hard a hand held still stops it when you take hold (900 N).
- **Turn around:** whether the right stick turns you around your head's up (where you look) or your body's, so that
  looking up or down does not tip the turn.
- **Head height** and **Head sideways:** move your view if you seem to sit too low or off to one side in the suit.
- **Hand tilt:** tips the hands and tools forward or back against the controllers, if aiming feels bent.
- **Body tracking: arms** (Physics, *Experimental*, off by default, needs **Body tracking**): the suit's elbows point as
  your real ones do; your hands stay on the controllers.
- **Body tracking: lean to roll** (Physics, *Experimental*, off by default, needs **Body tracking**): leaning sideways
  more than 8 degrees rolls the suit that way, full speed at 25 degrees; not while holding on, not with **Keep level**.
- **Hand gestures** (Physics, *Experimental*): on, a free hand with the grip pressed points while the index finger is off the trigger, the finger stiff, and gives a thumbs up while the thumb is off the buttons and the stick; off, the fist stays a fist. Needs controllers that sense touch; tested only with the Quest 3's.
- **Show helmet:** on, the helmet frame is around your view and follows your head; off, the view is clear.
- **Helmet glass:** shows the glass in front of your face, with or without the helmet frame: a trace of dust, the sun's reflection, and cracks and holes when your suit is damaged.
- **Glass dust and glare:** how strong the dust and the sun's reflection are (0 is off; cracks still show).
- **Glass damage:** damage to your suit shows as cracks and holes of the VR mod, as the game's own cracks, or both.
- **Visor size**, **Visor distance** and **Visor height:** where and how large the display in your visor appears.
- **Visor curve:** how much the display curves like the helmet glass, its corners reaching out the furthest (0 is flat).
- **Thrust control type:** set it to *Off* if you fly with mouse and keyboard or a gamepad.
- **Thrust deadzone** and **Full thrust at:** how far you move the left controller before thrust starts and for full
  thrust. Raise the deadzone if you drift without meaning to.
- **Aim with the hand:** switch it off to aim your tools at the center of your view again, as in the flat game.
- **Two tools at once:** switch it off if you want a tool from one hand to replace the one in the other hand.
- **Hold on and climb:** switch it off if the grip of an empty hand should do nothing.
- **Extended physics:** switch it on to push heavy parts with your hands (see [Your hands](#your-hands)). Off, heavy
  parts behave as in the game and do not move.
- **Extended tool physics:** the cutter and the grapple bump into things instead of going through them and have
  weight, a second hand can hold them, and a tool or a demo charge you let go stays afloat (the tools on a line to
  your hip) until you put it back by hand. Swung against loose things the tools knock them aside, harder than a hand.
  Off: as in the game, and whatever you let go is back at its place.
- **Demo charge placing:** *Automatic*: the trigger places a charge where you point, with the game's preview, or throws
  it. *Manual*: you bring the charge to the surface by hand and let go (see [Demo charges](#demo-charges)).
- **Target display (grapple):** on by default. The grapple's crosshair from the flat game, with the distance and its
  colors for in range, out of range and not hookable, shows where the grapple's laser hits, as if projected onto the
  visor. Near targets (up to 5 m) it lies at their depth, farther ones at infinity; at the edge of the HUD it is cut
  off. Off: hidden while the hand aims, as before.
- **Handedness (tools):** *Right* or *Left*. *Left* mirrors the places of the tools and the backpack on your body.
- **New cutter model** (Graphics): the mod's own cutter instead of the game's.
- **Keep level:** for those who lose their bearings quickly. You always stay level with the horizon, head up and
  feet down: nothing rolls your body. The right stick turns you left and right and tips you up and down from where your
  body faces, never sideways, also when you have turned away from the play area's front. Your head moves freely.
  Off by default.
- **Upright body:** your suit's body always stays upright and faces your hands while you look around, and leans with
  you, so your hands reach the controllers the same way wherever you look.
- **Body tracking** (Physics, *Experimental*, off by default): your suit's body stands as your real body does. It
  faces where your chest faces while your head turns freely, and bends forward with you. It needs the headset's body
  tracking handed on to the PC (OpenXR extension `XR_FB_body_tracking`) and is **tested only with a Quest 3 over
  Virtual Desktop**: allow body tracking on the headset, switch on *Forward tracking data to PC* in Virtual Desktop
  (its sub-switches *Emulate SteamVR Vive trackers* and *Emulate Index controllers* are not needed), and restart the game after switching the option on. With other headsets or
  connections (Steam Link, Quest Link, SteamVR headsets) it will most likely do nothing; nothing else changes then.
- **Walk in the station:** walk freely between shifts instead of hopping between spots (see
  [Free walking in the station](#free-walking-in-the-station)).
- **Performance display:** shows the frame rate in the visor, to see what a setting changes.
- **Adjust tool grip:** if the cutter, the grapple or the detonator does not sit right in your hand, switch this
  on, grab the tool with your other hand and move it into place. Letting go stores it. A demo charge placed by hand
  (*Manual*) is passed from hand to hand until it lies right; when the other hand lets go, that hold is stored and
  charges come into your hand like that. Switch it off again when you are done.

## Something is wrong

### The game crashes right after loading into a shift
The render resolution is probably set too high and the graphics card runs out of memory. Set **Render resolution**
in the VR options back to 1.0.

### The game stutters or the picture smears when I move
Leave **Alternate eyes** and **Share work between eyes** on in the VR options. In the bay the processor is usually the
limit, not the graphics card; there a lower refresh rate for the headset in your VR app (72 or 80 Hz instead of 90)
helps more than a lower resolution. Otherwise lower **Render resolution** in the VR options, and leave **Ambient
occlusion** on Low or switch it off. In the game's own graphics settings, a lower quality level helps too.

### The view wobbles at the station's monitors
The graphics card does not keep up there. Lower **Station resolution** in the VR options step by step until it stops.

### I sit too low or off to one side in the suit
Use **Head height** and **Head sideways** in the VR options.

### The menu or the view is behind me or off to the side
Hold the **left stick** in for 1.2 seconds, press **F4**, or choose **Center view** in the VR options. This puts everything in front of
you again.

### I keep drifting or cannot stop
Switch on **Brake assist** (Comfort) in the VR options, or choose the *Gentle* preset: you then slow down to a stop by
yourself when you let go of thrust.
If you drift without touching anything, raise **Thrust deadzone**.

### The game starts, but not in the headset
Make sure the headset is connected and your VR app (Virtual Desktop, the Meta app or SteamVR) is running before you
start the game. Then restart the game.

### Nothing changed at all, the game looks like before
The files probably ended up in the wrong place. Check that the game folder now contains a folder called `BepInEx`
right next to `Shipbreaker.exe`. If the ZIP was unpacked into a subfolder of its own, move its contents up.

## Questions

**Are my save games safe?**
The mod does not touch your save games. It is still a test version, though, so a backup never hurts.

**Can I switch VR off without uninstalling?**
Yes, press F3 in the game.

**Can I play with mouse and keyboard or a gamepad?**
Yes. They keep working while you look around with the headset. Set **Thrust control type** to *Off* in the VR options if
you don't fly with the motion controllers.

**Is this the same as the ShipbreakerVr mod by Raicuparta?**
No. Raicuparta's mod was an earlier, simpler VR mode for the same game without motion controls; this mod builds on
parts of it. Use only one of the two at a time.

**Does it work with other mods?**
That has not been tested.

## What does not work yet

- There is no laser pointer for the menus yet; you move through them with the sticks.
- Leaning your real head into a wall goes through it, and so does flying in head first.
- Holding something heavy with the game's own grab stops thrust, as in the flat game.
- Walking in the station can make you feel sick, and there is no teleport yet. While walking, your head can lean
  through walls and furniture.
- During loading screens the view can go dark for a moment.
- Above 1.0, the render resolution can crash the game after loading (see above).

The [release notes](https://github.com/marczahn/shipbreaker-vr/releases) of each version list the known issues in
detail.

## Getting help and reporting bugs

1. Look through the [existing reports](https://github.com/marczahn/shipbreaker-vr/issues?q=is%3Aissue) first. If
   your problem is already there, add what you saw.
2. Otherwise [open a new report](https://github.com/marczahn/shipbreaker-vr/issues/new) (needs a free GitHub
   account). Describe what you did and what happened.
3. Please attach the file `LogOutput.log`. You find it in the game folder (see step 2 of
   [Installing](#installing)), inside the folder `BepInEx`. It is rewritten every time you start the game, so copy it
   right after the problem happened.

## Uninstalling

To switch off the mod, delete the file `winhttp.dll` in the game folder. To remove it completely, also delete the
`BepInEx` folder there. The [installation guide](docs/INSTALL.md#uninstall) lists the few remaining files, which do
nothing on their own.

## Keeping it free

This mod is a free fan project, and we want it to stay that way. Please do not sell it, put it behind a paywall or
otherwise make money with it, and if you share or build on it, please credit
**[marczahn](https://github.com/marczahn)** and **[Bobmightypirate](https://github.com/Bobmightypirate)**. This is our
request to you; the legal terms are in [LICENSE](LICENSE).

## Thanks

- **Raicuparta**, whose [ShipbreakerVr](https://github.com/Raicuparta/shipbreaker-vr) mod showed how to get VR into
  this game; our VR setup builds on it.
- **[Bobmightypirate](https://github.com/Bobmightypirate)**, for testing and ideas.
- **BepInEx** and **Unity's OpenXR plugin**, which make the mod possible.
- **Blackbird Interactive**, for making the game.

Health notes on VR use, liability and the legal details: [disclaimer](DISCLAIMER.md).

---

**For developers:** how to build the mod, how it works and how it came about: [CONTRIBUTING.md](CONTRIBUTING.md).
License: MIT, see [LICENSE](LICENSE); included third-party components keep their own licenses ([licenses/](licenses)).
