using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace ShipbreakerVR
{
    // The settings in BepInEx\config\de.marczahn.shipbreakervr.cfg, bound in one place with their ranges and texts.
    // A setting with a row in the VR options (VrOptions) is described once, by its hint in English and German: the
    // menu shows the hint in the game's language, and the .cfg gets the English one, for a list setting with what its
    // values are called in the menu, plus a note for what only the file needs (units). Before, each setting was
    // described three times (.cfg, English and German hint), and the texts drifted apart. The ranges hold for the .cfg
    // too: BepInEx clamps a value edited there when it loads it, and the sliders take their ends from them.
    // The keys stay German so existing user settings survive (CLAUDE.md).
    internal static class VrSettings
    {
        public static ConfigFile File { get; private set; }

        public static ConfigEntry<bool> MultiPass;
        public static ConfigEntry<bool> SeparateEyeTextures;
        public static ConfigEntry<bool> StartVrAtLaunch;
        public static ConfigEntry<bool> EyeSharing;
        public static ConfigEntry<bool> AlternateEyes;
        public static ConfigEntry<bool> NoVrUnfitEffects;
        public static ConfigEntry<bool> PerformanceOverlay;
        public static ConfigEntry<bool> UiInVr;
        public static ConfigEntry<float> HudDistance;
        public static ConfigEntry<float> MonitorSharpness;
        public static ConfigEntry<float> HudHeight;
        public static ConfigEntry<float> HudScale;
        public static ConfigEntry<VrUi.Steadying> HudSteadying;
        public static ConfigEntry<float> MenuDistance;
        public static ConfigEntry<float> MenuWidth;
        public static ConfigEntry<bool> FlipUi;
        public static ConfigEntry<bool> MonitorLook;
        public static ConfigEntry<VrHab.Screens> ImmersiveScreens;
        public static ConfigEntry<VrFlightComfort.Thrust> ThrustMode;
        public static ConfigEntry<VrClimb.Turning> ClimbTurning;
        public static ConfigEntry<float> ClimbTurnDeadzone;
        public static ConfigEntry<float> GloveBrake;
        public static ConfigEntry<float> ArmPull;
        public static ConfigEntry<float> CatchForce;
        public static ConfigEntry<bool> BracedPush;
        public static ConfigEntry<bool> ToolPhysics;
        public static ConfigEntry<bool> BodyPhysics;
        public static ConfigEntry<bool> ShaftPull;
        public static ConfigEntry<bool> FreeWalking;
        public static ConfigEntry<VrHelmet.Mode> Helmet;
        public static ConfigEntry<VrResolution.AntiAliasing> AntiAliasing;
        public static ConfigEntry<float> ResolutionScale;
        public static ConfigEntry<float> StationResolution;
        public static ConfigEntry<float> WorldScale;
        public static ConfigEntry<float> HeadHeight;
        public static ConfigEntry<float> HeadSideways;
        public static ConfigEntry<VrPerformance.Occlusion> AmbientOcclusion;
        public static ConfigEntry<VrSuitLocal.Quality> SuitQuality;
        public static ConfigEntry<bool> DebrisRange;
        public static ConfigEntry<bool> NearLampShadows;
        public static ConfigEntry<VrControls.Scheme> ControlScheme;
        public static ConfigEntry<VrControls.Turning> TurnMode;
        public static ConfigEntry<VrControls.TurnAxis> TurnAround;
        public static ConfigEntry<float> ThrustDeadzone;
        public static ConfigEntry<float> ThrustFull;
        public static ConfigEntry<float> HandTilt;
        public static ConfigEntry<float> HandSmoothing;
        public static ConfigEntry<float> ToolWeight;
        public static ConfigEntry<float> ToolLineLength;
        public static ConfigEntry<float> FlightGlobeSize;
        public static ConfigEntry<float> FlightGlobeX;
        public static ConfigEntry<float> FlightGlobeY;
        public static ConfigEntry<bool> AimWithHand;
        public static ConfigEntry<bool> MirrorCutter;
        public static ConfigEntry<bool> NewCutter;
        public static ConfigEntry<bool> TwoTools;
        public static ConfigEntry<bool> Climbing;
        public static ConfigEntry<bool> ShoulderStow;
        public static ConfigEntry<bool> UprightBody;
        public static ConfigEntry<bool> Stabilized;
        public static ConfigEntry<VrToolBelt.Handed> Handedness;
        public static ConfigEntry<VrChargeByHand.Placing> ChargePlacing;
        public static ConfigEntry<bool> Diagnostics;
        public static ConfigEntry<bool> ToolExport;
        public static ConfigEntry<bool> LocalTools;
        public static ConfigEntry<bool> TestMode;
        public static ConfigEntry<bool> MockRuntime;
        public static ConfigEntry<KeyboardShortcut> ToggleVrKey;
        public static ConfigEntry<KeyboardShortcut> CenterKey;
        public static ConfigEntry<KeyboardShortcut> MonitorLookKey;
        public static ConfigEntry<KeyboardShortcut> DiagnosticsKey;
        public static ConfigEntry<KeyboardShortcut> ToolExportKey;
        public static ConfigEntry<KeyboardShortcut> EyeSharingKey;
        public static ConfigEntry<KeyboardShortcut> AlternateEyesKey;
        // Trailer shoot only (branch claude/dreh-build): all the shoot's tools under one switch, and the horizon.
        public static ConfigEntry<bool> TrailerTools;
        public static ConfigEntry<bool> TrailerHorizon;
        public static ConfigEntry<bool> TrailerHudInTake;
        public static ConfigEntry<TrailerEye> TrailerCounterEye;
        public static ConfigEntry<bool> TrailerLegend;
        public static ConfigEntry<bool> TrailerFrame;
        public static ConfigEntry<float> TrailerGrappleLevel;
        public static ConfigEntry<bool> TrailerGrappleStrength;
        public static ConfigEntry<float> TrailerHeadSmoothing;
        // The spectator camera (VrSpectatorCamera).
        public static ConfigEntry<bool> TrailerSpectator, TrailerSpectatorThirds;
        public static ConfigEntry<SpectatorMode> TrailerSpectatorMode;
        public static ConfigEntry<SpectatorRoll> TrailerSpectatorRoll;
        public static ConfigEntry<float> TrailerSpectatorSmoothing, TrailerSpectatorFov, TrailerSpectatorNear, TrailerSpectatorShoulderBack,
            TrailerSpectatorShoulderUp, TrailerSpectatorShoulderSide, TrailerSpectatorFrameDistance;
        public static ConfigEntry<int> TrailerSpectatorWidth, TrailerSpectatorHeight;
        public static ConfigEntry<float> TrailerHandSmoothing;
        public static ConfigEntry<FlybyShip> TrailerFlybyShip;
        public static ConfigEntry<FlybyEngine> TrailerFlybyEngine;
        public static ConfigEntry<float> TrailerFlybyGlow, TrailerFlybyMackerelGrey, TrailerFlybySeamWidth, TrailerFlybySeamGrey, TrailerFlybyYardWait, TrailerFlybyYardSmall, TrailerFlybyYardLod;
        public static ConfigEntry<float> TrailerFlybyBrightness, TrailerFlybyDistance, TrailerFlybyHeight, TrailerFlybyBearing, TrailerFlybyAngle,
            TrailerFlybyPath, TrailerFlybyDuration, TrailerFlybySoundLead, TrailerFlybyDelay, TrailerFlybyLength, TrailerFlybyPlumeSize, TrailerFlybyPlumeLength;
        public static ConfigEntry<bool> TrailerFlybyLeftToRight, TrailerFlybyNosePlus, TrailerFlybyYardHullOnly, TrailerFlybyCourseYard;
        public static ConfigEntry<float> TrailerFlybyCourse, TrailerFlybyClimb;
        public static ConfigEntry<string> TrailerFlybySound, TrailerFlybyEngines;
        public static ConfigEntry<bool> TrailerFlashLight, TrailerFlashFog, TrailerHeadTrack, TrailerKioskNeutral, TrailerKioskGrey, TrailerFlybyLettering;
        public static ConfigEntry<float> TrailerHeadTrackX, TrailerHeadTrackY, TrailerHeadTrackSize;
        public static ConfigEntry<float> TrailerFlashStrength, TrailerFlashDarken, TrailerFlashBloom, TrailerFlashRays, TrailerFlashDecay, TrailerFlashRecover,
            TrailerFlashPreGlow, TrailerFlashRaysAngle, TrailerFlashFogPath, TrailerFlashHoldFrom, TrailerFlashHoldUntil, TrailerFlashFadeOut,
            TrailerFlashRaysLeft, TrailerFlashRaysDown;
        public static ConfigEntry<string> TrailerSkin;
        public static ConfigEntry<int> TrailerSkinSeed;

        // What the VR options show for a setting: its hint, and for a list the names of its values in enum order.
        private sealed class Texts
        {
            public string HintEn, HintDe;
            public string[] NamesEn, NamesDe;
        }

        private static readonly Dictionary<ConfigEntryBase, Texts> Shown = new Dictionary<ConfigEntryBase, Texts>();

        // The hint for a setting's option row, in the game's language; null for a setting without one.
        public static string Hint(ConfigEntryBase entry) =>
            entry != null && Shown.TryGetValue(entry, out var t) ? VrOptions.L(t.HintEn, t.HintDe) : null;

        // The names of a list setting's values in the game's language, in the order of its enum.
        public static string[] Names(ConfigEntryBase entry) =>
            entry != null && Shown.TryGetValue(entry, out var t) && t.NamesEn != null ? VrOptions.L(t.NamesEn, t.NamesDe) : new string[0];

        // The ends of a number setting's range.
        public static (float Min, float Max) Range(ConfigEntry<float> entry) =>
            entry.Description.AcceptableValues is AcceptableValueRange<float> r ? (r.MinValue, r.MaxValue) : (0f, 1f);

        public static void Bind(ConfigFile config)
        {
            File = config;
            MultiPass = Bind("Rendering", "MultiPass", true,
                "Render each eye in its own pass. Single Pass Instanced needs shader variants the game lacks (result: only one eye, distorted image).");
            SeparateEyeTextures = Bind("Rendering", "SeparateEyeTextures", false,
                "A separate texture per eye instead of a Texture2DArray. Experimental, in case MultiPass alone is not enough.");
            StartVrAtLaunch = Bind("Rendering", "VrBeimStart", true,
                "Start VR as soon as the game launches, so the intro and loading screens already show in the headset. Off: start VR with Tasten/VrAnAus (F3).");
            EyeSharing = Bind("Rendering", "AugenTeilen", true,
                ("Works out what is in view and draws the shadows once for both eyes instead of once per eye. Saves processor time, most in the bay. Switch it off if objects appear late or are missing at the edge of one eye, or if shadows flicker or differ between the eyes.",
                    "Ermittelt einmal für beide Augen, was im Blickfeld ist, und zeichnet die Schatten nur einmal statt für jedes Auge. Spart Prozessorzeit, am meisten im Dock. Ausschalten, wenn am Rand eines Auges Objekte zu spät erscheinen oder fehlen, oder wenn Schatten flackern oder zwischen den Augen verschieden aussehen."),
                "Tasten/AugenTeilen (F10) switches it while the game runs.");
            AlternateEyes = Bind("Rendering", "AugenAbwechselnd", true,
                ("Draws only one eye per frame, the left and the right in turn; the other eye shows its last image, turned to where you look now. Saves about half of the rendering work on the processor. Fast-moving things (tools, hands, flying parts) can flicker slightly, because the eyes see them at different moments.",
                    "Zeichnet pro Bild nur ein Auge, abwechselnd links und rechts; das andere Auge zeigt sein letztes Bild, gedreht auf die aktuelle Blickrichtung. Spart etwa die Hälfte der Render-Arbeit des Prozessors. Schnell bewegte Dinge (Werkzeug, Hände, fliegende Teile) können leicht flimmern, weil die Augen sie zu verschiedenen Zeitpunkten sehen."),
                "Switch it off if the flicker bothers you or one eye looks wrong. Tasten/AugenAbwechselnd (F11) switches it while the game runs.");
            NoVrUnfitEffects = Bind("Bild", "VrUnpassendeEffekteAus", true,
                "Switch off effects that are wrong in a headset: motion blur, depth of field, lens distortion, chromatic aberration and Panini projection.");

            DebrisRange = Bind("Bild", "TruemmerWeiterSehen", false,
                ("Shows the small floating debris (nuts and bolts) out to 5 m instead of about 2 m. Costs a little performance where there is much of it.",
                    "Zeigt die kleinen schwebenden Trümmer (Muttern und Schrauben) bis 5 m statt etwa 2 m. Kostet etwas Leistung, wo viele davon sind."));
            NearLampShadows = Bind("Bild", "LampenschattenNurNah", false,
                ("Lamps cast shadows only within 20 m; farther away they still shine. Saves a lot where many lamps light a room, as in the large freighters.",
                    "Lampen werfen Schatten nur bis 20 m, weiter weg leuchten sie weiter. Spart viel, wo viele Lampen einen Raum erhellen, wie in den großen Frachtern."));
            AmbientOcclusion = Bind("Bild", "Umgebungsverdeckung", VrPerformance.Occlusion.Niedrig,
                ("Shading in corners and creases. Low looks nearly the same and saves a lot of performance; the game default can stutter on the station. Off for the most performance.",
                    "Schattierung in Ecken und Fugen. Niedrig sieht fast gleich aus und spart viel Leistung; der Spielstandard kann auf der Station ruckeln. Aus für die meiste Leistung."),
                (new[] { "Low", "Off", "Game default" }, new[] { "Niedrig", "Aus", "Spielstandard" }),
                "Low is half resolution and few steps, as the game uses it in the bay; the station asks for full resolution and 16 steps, which costs a lot of GPU time at VR resolution.");
            SuitQuality = Bind("Bild", "Anzugqualitaet", VrSuitLocal.Quality.Originalarme,
                ("The player's new body (prototype): the new suit with the game's own arms, or off for the game's own body.",
                    "Der neue Körper des Spielers (Prototyp): der neue Anzug mit den Armen des Spiels, oder aus für den Körper des Spiels."),
                (new[] { "Off", "New body (prototype)" }, new[] { "Aus", "Neuer Körper (Prototyp)" }),
                "Files in BepInEx\\plugins\\ShipbreakerVR\\Anzug.");

            ControlScheme = Bind("Steuerung", "Controllersteuerung", VrControls.Scheme.Vtol,
                ("VTOL: hold the left trigger, moving the controller thrusts that way, tilting it sideways rolls. Shooter: the left stick thrusts forward, back, left and right, as strongly as you push it; forward is where the left controller points, so tilt it up or down to thrust up or down; with the left trigger held, left and right roll. Both: right stick turns and pitches, Y brakes. Off if you fly with mouse and keyboard or a gamepad.",
                    "VTOL: Linken Trigger halten, Controller verschieben gibt Schub in diese Richtung, seitlich Kippen rollt. Shooter: Der linke Stick gibt Schub nach vorne, hinten, links und rechts, so stark du ihn drückst; vorne ist, wohin der linke Controller zeigt, also nach oben oder unten kippen für Schub nach oben oder unten; mit gehaltenem linken Trigger rollt links und rechts. Beide: Rechter Stick dreht und neigt, Y bremst. Aus, wenn du mit Maus und Tastatur oder Gamepad fliegst."),
                (new[] { "Off", "VTOL (trigger)", "Shooter (stick)" }, new[] { "Aus", "VTOL (Trigger)", "Shooter (Stick)" }),
                "While the left hand holds a tool or holds on, it works that instead.");
            TurnMode = Bind("Steuerung", "Drehen", VrControls.Turning.Fliessend,
                ("How the right stick turns you when flying with the controllers: smoothly, or in steps of 30, 45 or 90 degrees per flick. Steps are easier on the stomach.",
                    "Wie der rechte Stick dich beim Fliegen mit den Controllern dreht: fließend oder in Schritten von 30, 45 oder 90 Grad pro Antippen. Schritte sind magenfreundlicher."),
                (new[] { "Smooth", "30°", "45°", "90°" }, new[] { "Fließend", "30°", "45°", "90°" }));
            TurnAround = Bind("Steuerung", "DrehenUm", VrControls.TurnAxis.Kopf,
                ("What the right stick turns you left and right around when flying: your head's up, so you turn where you look, or your body's, so looking up or down does not tip the turn.",
                    "Worum der rechte Stick dich beim Fliegen nach links und rechts dreht: um die Hochachse des Kopfes, also dorthin, wohin du schaust, oder um die des Körpers, sodass Hoch- oder Runterschauen die Drehung nicht kippt."),
                (new[] { "Head", "Body" }, new[] { "Kopf", "Körper" }));
            Stabilized = Bind("Steuerung", "Stabilisierung", false,
                ("For those who lose their bearings quickly: you always stay level with the horizon, head up and feet down. You cannot roll or tip over, neither yourself nor by what happens in the game; the right stick only turns you left and right, and you look up and down with your head. Thrust in every direction stays. Off: you turn freely.",
                    "Für alle, die schnell die Orientierung verlieren: Du bleibst immer am Horizont ausgerichtet, Kopf oben, Beine unten. Du kannst dich nicht rollen oder kippen, weder selbst noch durch das Spielgeschehen; der rechte Stick dreht dich nur nach links und rechts, hoch und runter schaust du mit dem Kopf. Schub in alle Richtungen bleibt. Aus: Du drehst dich frei."));
            ThrustDeadzone = Bind("Steuerung", "SchubTotzone", 2f,
                ("How far you move the left controller from where you pressed the trigger before thrust starts. Raise it if you drift without meaning to.",
                    "Wie weit du den linken Controller von dort, wo du den Trigger gedrückt hast, bewegen musst, bevor Schub einsetzt. Erhöhen, wenn du ungewollt driftest."),
                "In centimeters.", Between(0f, VrControls.DeadzoneMax));
            ThrustFull = Bind("Steuerung", "SchubVoll", 10f,
                ("How far you move the left controller for full thrust. Shorter needs less arm movement, longer gives finer control. Always at least 5 cm beyond the deadzone.",
                    "Wie weit du den linken Controller für vollen Schub bewegst. Kürzer braucht weniger Armbewegung, länger erlaubt feinere Kontrolle. Immer mindestens 5 cm mehr als die Totzone."),
                "In centimeters.", Between(VrControls.MinThrustRange, VrControls.FullMax));
            HandTilt = Bind("Steuerung", "HandNeigung", 0f,
                ("Tips the hands, the tools and their beams forward (positive) or back against the controllers.",
                    "Kippt Hände, Werkzeuge und ihre Strahlen gegenüber den Controllern nach vorn (positiv) oder zurück."),
                "In degrees.", Between(-40f, 40f));
            ThrustDeadzone.SettingChanged += (_, __) => VrControls.KeepThrustRange(true);
            ThrustFull.SettingChanged += (_, __) => VrControls.KeepThrustRange(false);
            VrControls.KeepThrustRange(false);

            // The flight globe is always shown while flying (Raik, 2026-11-28: "the flight globe stays on, the option can go").
            FlightGlobeSize = Bind("Anzeige", "FlugkugelGroesse", 0.06f, "Radius of the flight globe relative to the visor height.", Between(0.02f, 0.2f));
            FlightGlobeX = Bind("Anzeige", "FlugkugelX", -0.159f, "Horizontal position of the flight globe on the visor, from -0.5 (left edge) to 0.5 (right edge).", Between(-0.5f, 0.5f));
            FlightGlobeY = Bind("Anzeige", "FlugkugelY", -0.38f, "Vertical position of the flight globe on the visor, from -0.5 (bottom edge) to 0.5 (top edge).", Between(-0.5f, 0.5f));

            AimWithHand = Bind("Steuerung", "ZielenMitHand", true,
                ("Tools, grabbing and interacting aim where the controller with the tool points, from the tool's muzzle; a laser shows where, and the crosshair leaves the middle of the view. With an empty hand: no laser, and with holding on A uses only what a hand holds: grab a switch, a console or a thing to collect first, then its prompt shows; only the kiosk at the start of a shift is used from the view, as before. Grip at the body draws a tool with either hand and holds it while held: right hip grapple, left hip detonator, behind the lower back demo charges, over the right shoulder cutter, right side of the helmet scanner; the left hand at the left side of the helmet switches the flashlight. Trigger: fire or grapple, A: use (with the trigger held: throw; on the cutter: horizontal or vertical cuts), B with the trigger held: reel in, B: tool mode (on the grapple: grappling or placing tethers, however long it is held; in the tether mode a blue ring lies where it points, the trigger places a tether, A removes the tether pointed at, A held recalls them all and B switches back), B held on the other tools: tether. A bright dot marks where the grapple's or cutter's laser hits; on the Splitsaw small dots show where the cut goes. In the left hand X and Y work as A and B, and flying pauses. The suit's hands follow the controllers. Off: aim at the center of your view.",
                    "Werkzeuge, Greifen und Benutzen zielen dorthin, wohin der Controller mit dem Werkzeug zeigt, vom Lauf des Werkzeugs aus; ein Laser zeigt die Stelle, und das Fadenkreuz verschwindet aus der Blickmitte. Mit leerer Hand: kein Laser, und mit Festhalten benutzt A nur, was eine Hand hält: erst einen Schalter, eine Konsole oder etwas zum Einsammeln greifen, dann erscheint die Aufforderung. Grip am Körper zieht mit jeder Hand ein Werkzeug und hält es, solange Grip gedrückt bleibt: rechte Hüfte Greifhaken, linke Hüfte Zünder, hinter dem unteren Rücken Sprengladungen, über die rechte Schulter Cutter, rechte Helmseite Scanner; die linke Hand an der linken Helmseite schaltet die Taschenlampe. Trigger: feuern oder greifen, A: benutzen (mit Trigger: werfen; beim Cutter: waagrechte oder senkrechte Schnitte), B mit Trigger: einholen, B: Werkzeugmodus (beim Greifhaken: greifen oder Tethers setzen, egal wie lange gedrückt; im Tether-Modus liegt ein blauer Ring auf der Stelle, der Trigger setzt einen Tether, A entfernt den anvisierten Tether, A halten holt alle zurück und B wechselt zurück), B halten bei den anderen Werkzeugen: Tether. Ein heller Punkt zeigt, wo der Laser von Greifhaken oder Cutter auftrifft; beim Splitsaw zeigen kleine Punkte, wo der Schnitt verläuft. In der linken Hand wirken X und Y wie A und B, und das Fliegen ruht. Die Hände des Anzugs folgen den Controllern. Aus: Ziel ist die Blickmitte."),
                "On the cutter and demo charges, B held while pointing at nothing recalls the tethers. Reaching for a tool in one hand with the other hand takes it over.");
            TwoTools = Bind("Steuerung", "ZweiWerkzeuge", true,
                ("Two of cutter, grapple and demo charges can be held at once, one in each hand: while one hand holds one of them, draw another with the other hand. Each hand's trigger and buttons work its own tool. The scanner hides the other hand's tool while it is out; keep that hand's grip and the tool comes back after the scan.",
                    "Zwei von Cutter, Greifhaken und Sprengladungen lassen sich gleichzeitig halten, je eins pro Hand: Während eine Hand eins davon hält, zieht die andere Hand ein weiteres. Trigger und Tasten jeder Hand bedienen ihr eigenes Werkzeug. Der Scanner blendet das Werkzeug der anderen Hand aus; hältst du dort den Grip, kommt es nach dem Scan zurück."),
                "Needs ZielenMitHand.");
            Climbing = Bind("Steuerung", "Festhalten", true,
                ("Grip with a hand that holds no tool, close to a surface, holds on there; moving the hand pulls you along it, hand over hand with both. A light part comes to the hand instead, the station and fixed hulls stay put. Letting go keeps your speed, so you can push off. While the left hand holds on, flying rests. At a control (airlock console, switch) the grip holds on too; A or X works it.",
                    "Grip mit einer Hand ohne Werkzeug, nah an einer Oberfläche, hält dich dort fest; bewegst du die Hand, ziehst du dich daran entlang, mit beiden Händen Hand über Hand. Ein leichtes Teil kommt stattdessen zur Hand, Station und feste Rümpfe bleiben, wo sie sind. Loslassen behält deinen Schwung, so kannst du dich abstoßen. Solange die linke Hand festhält, ruht das Fliegen. An einem Bedienelement (Schleusenkonsole, Schalter) hält der Grip dich ebenfalls fest; bedient wird es mit A oder X."),
                "How far you and a light part move depends on both masses.");
            ShoulderStow = Bind("Steuerung", "UeberDieSchulterEinpacken", true,
                ("Things to collect (cables, circuit boards, data cassettes and the like) are collected by holding them over your left shoulder and letting go there, as into a backpack: a light buzz tells you are there, a short rattle and a buzz confirm it. AI nodes and the radio go in the same way. Off: only with A or X while holding them.",
                    "Sammelteile (Kabel, Platinen, Datenkassetten und Ähnliches) sammelst du ein, indem du sie über die linke Schulter hältst und dort loslässt, wie in einen Rucksack: ein leichtes Vibrieren zeigt, dass du dort bist, ein kurzes Rasseln und ein Vibrieren bestätigen es. KI-Knoten und das Radio gehen genauso hinein. Aus: nur mit A oder X, während du sie hältst."),
                "Needs Festhalten.");

            ChargePlacing = Bind("Steuerung", "Sprengsatzplatzierung", VrChargeByHand.Placing.Automatisch,
                ("How demo charges are put on. Either way you take a charge from behind your back into your hand as a thing of its own, and the detonator from your hip into the other hand; bring the charge to the wall and let go, and it goes on as you hold it, the line on it shows the cut. Automatic adds the game's preview: it shows where the charge goes on, at the wall you hold it to, or else where you point; the trigger puts it on there, and with the grip kept squeezed the next charge comes into your hand. A red preview means the place is taken. Manual: no preview, no trigger. Let go away from a wall, a charge floats with extended tool physics, and goes back behind your back without.",
                    "Wie Sprengsätze angebracht werden. In beiden Fällen nimmst du einen Sprengsatz hinter dem Rücken als eigenes Objekt in die Hand und den Zünder von der Hüfte in die andere; du führst den Sprengsatz an die Wand und lässt los, er wird so gesetzt, wie du ihn hältst, die Linie darauf zeigt den Schnitt. Automatisch zeigt dazu die Vorschau des Spiels, wo er hinkommt: an der Wand, an die du ihn hältst, sonst dort, wohin du zeigst; der Trigger setzt ihn dort an, und hältst du den Grip weiter gedrückt, kommt der nächste Sprengsatz in die Hand. Eine rote Vorschau heißt: Der Platz ist belegt. Manuell: keine Vorschau, kein Trigger. Fern einer Wand losgelassen schwebt er mit erweiterter Werkzeugphysik, ohne sie kommt er zurück hinter den Rücken."),
                (new[] { "Automatic", "Manual" }, new[] { "Automatisch", "Manuell" }));
            Handedness = Bind("Steuerung", "Haendigkeit", VrToolBelt.Handed.Rechts,
                ("Where the tools and the backpack sit on your body. Right-handed: grapple at the right hip, cutter over the right shoulder, detonator at the left hip, backpack over the left shoulder, scanner at the right and flashlight at the left of the helmet. Left-handed: all of it mirrored. The demo charges are behind the lower back either way.",
                    "Wo Werkzeuge und Rucksack am Körper sitzen. Rechtshänder: Greifer an der rechten Hüfte, Cutter über der rechten Schulter, Zünder an der linken Hüfte, Rucksack über der linken Schulter, Scanner rechts und Lampe links am Helm. Linkshänder: alles gespiegelt. Die Sprengsätze sitzen in beiden Fällen hinter dem unteren Rücken."),
                (new[] { "Right-handed", "Left-handed" }, new[] { "Rechtshänder", "Linkshänder" }));
            UprightBody = Bind("Steuerung", "OberkoerperAufrecht", true,
                ("Your body stays upright and faces your hands while you look around, and follows your head when you lean, so the hands reach the controllers the same way wherever you look. Off: the body turns with every look and stays put when you lean, as before.",
                    "Dein Körper bleibt aufrecht und zu deinen Händen gewandt, während du dich umschaust, und geht mit, wenn du dich vorbeugst: Die Hände reichen gleich weit, egal wohin du schaust. Aus: Der Körper dreht sich wie bisher mit jedem Blick mit und bleibt stehen, wenn du dich vorbeugst."));

            LocalTools = Bind("Debug", "Testwerkzeuge", false,
                "Raik's local test tools, together (Raik, 2026-11-24: off for the trailer shoot, back on at any time, also while playing): the views on X and B (and F9), the hand snapshot on Y and A, the surveys and traces in the log, the mannequin and the mirror at the kiosk, the yard boundary off (the Home key switches it either way).");
            Diagnostics = Bind("Debug", "Diagnose", false,
                "For finding problems: Tasten/Diagnose (F8, or B and Y together) writes what is drawn around the player into the log and saves screenshots next to it (also on its own 6 s after entering the Hab), load screens are logged frame by frame, and frame times are logged every 30 s.");
            ToolExport = Bind("Debug", "WerkzeugExport", false,
                "Tasten/WerkzeugExport (Shift+F8) saves the model of the tool in the hand (meshes, textures, UV layouts) to BepInEx\\ShipbreakerVR-tools, for retexturing it.");
            TestMode = Bind("Test", "Testmodus", false,
                "For development: test scripts dropped into BepInEx\\ShipbreakerVR-test\\inbox move the head and the controllers and press their buttons, and save screenshots and logs to ...\\results (see VrTestScript). Needs a restart to switch on.");
            MockRuntime = Bind("Test", "MockRuntime", false,
                "For development, with Testmodus: start VR with Unity's mock OpenXR runtime (BepInEx\\plugins\\ShipbreakerVR\\MockRuntime\\mock_runtime.dll) instead of the headset's, so VR runs without a headset. Needs a restart.");
            NewCutter = Bind("Bild", "NeuerCutter", true,
                ("The new cutter: its grip leans forward as a pistol's and sits where your hand holds it, and both sides show the detail of the left one. Built from the game's own cutter as a shift loads. Off: the game's cutter.",
                    "Der neue Cutter: Sein Griff ist nach vorne geneigt wie bei einer Pistole und liegt da, wo deine Hand ihn hält, und beide Seiten zeigen die Details der linken. Wird beim Laden einer Schicht aus dem Cutter des Spiels gebaut. Aus: der Cutter des Spiels."));
            MirrorCutter = Bind("Bild", "CutterSpiegeln", true,
                "Copy the detailed left side of the cutter's model onto its plain right side, which the flat game never showed.");
            VrToolFit.Bind();
            VrToolPlace.Bind();

            UiInVr = Bind("Anzeige", "UiImRaum", true,
                ("Shows the HUD and the menus on a surface in the room instead of flat over the image. Leave it on; off is only for troubleshooting.",
                    "Zeigt HUD und Menüs auf einer Fläche im Raum statt flach über dem Bild. An lassen; aus nur zur Fehlersuche."));
            HudHeight = Bind("Anzeige", "VisierHoehe", -2f,
                ("Moves the visor display up (positive) or down (negative) in front of your eyes.",
                    "Verschiebt die Visieranzeige vor den Augen nach oben (positiv) oder unten (negativ)."),
                "In centimeters.", Between(-20f, 20f));
            MonitorSharpness = Bind("Anzeige", "MonitorSchaerfe", 1.5f,
                ("How much sharper the station's screens (while you use them), the loading screens and the HUD in a shift are drawn. 1 is off, higher costs more performance.",
                    "Wie viel schärfer die Bildschirme der Station (während du sie benutzt), die Ladebildschirme und das HUD in der Schicht gezeichnet werden. 1 ist aus, höher kostet mehr Leistung."),
                "Times the window's size, at most 4096 wide.", Between(1f, 2f));
            HudDistance = Bind("Anzeige", "HudAbstand", 1.5f,
                ("How far in front of your eyes the visor display floats. Change it if reading the display or switching focus between it and the world is uncomfortable.",
                    "Wie weit die Visieranzeige vor den Augen schwebt. Anpassen, wenn das Lesen der Anzeige oder der Blickwechsel zwischen ihr und der Welt unangenehm ist."),
                "In meters.", Between(0.5f, 3f));
            HudScale = Bind("Anzeige", "VisierGroesse", 0.55f,
                ("Size of the visor display. At 1 markers sit exactly on their objects, but the corners are outside your view. Smaller: everything in view, markers slightly offset.",
                    "Größe der Visieranzeige. Bei 1 sitzen Markierungen genau auf den Objekten, die Ecken liegen aber außerhalb des Blickfelds. Kleiner: alles im Blick, Markierungen leicht versetzt."),
                "Relative to the game camera's field of view.", Between(0.3f, 1f));
            HudSteadying = Bind("Anzeige", "HudBeruhigung", VrUi.Steadying.Schwach,
                ("Keeps the visor display still instead of copying every small head movement. Light follows your gaze quickly, Strong stays put longer. Off: fixed to the head.",
                    "Hält die Visieranzeige ruhig, statt jede kleine Kopfbewegung mitzumachen. Leicht folgt dem Blick schnell, Stark bleibt länger stehen. Aus: fest am Kopf."),
                (new[] { "Off", "Light", "Strong" }, new[] { "Aus", "Leicht", "Stark" }),
                "Turning the body (mouse, stick, controller) always applies at once.");
            MenuDistance = Bind("Anzeige", "MenueAbstand", 2.0f,
                ("How far away the menus appear. Together with the width it sets how large the text looks; adjust until it reads comfortably.",
                    "Wie weit entfernt die Menüs erscheinen. Bestimmt zusammen mit der Breite, wie groß der Text wirkt; anpassen, bis er sich bequem lesen lässt."),
                "In meters.", Between(1f, 4f));
            MenuWidth = Bind("Anzeige", "MenueBreite", 2.6f,
                ("Width of the menus. Wider makes the text larger but needs more head movement to see everything.",
                    "Breite der Menüs. Breiter macht den Text größer, braucht aber mehr Kopfbewegung, um alles zu sehen."),
                "In meters.", Between(1f, 4f));
            PerformanceOverlay = Bind("Anzeige", "Leistungsanzeige", false,
                ("Shows the frame rate in the upper left of the visor and menus: frames per second, the headset's rate, the share of frames that missed it, the main thread's time for game logic and for preparing the render, and the settings that matter for it.",
                    "Zeigt links oben in Visier und Menüs die Bildrate: Bilder pro Sekunde, die Rate des Headsets, den Anteil der Bilder, die sie verpasst haben, die Zeit des Hauptthreads für Spiellogik und für das Vorbereiten des Renderns, und die Einstellungen, die sie beeinflussen."),
                "While it is on, frame times are also logged every 30 s, as with Debug/Diagnose.");
            FlipUi = Bind("Anzeige", "UiSpiegeln", false, "Flip the UI vertically in case it is upside down.");
            ThrustMode = Bind("Steuerung", "Schubmodus", VrFlightComfort.Thrust.Standard,
                ("What happens when you stop thrusting. Simple: thrust only lasts while you hold it, you brake to a stop by yourself at a third of the brake's strength and fuel, not while holding on or with the grapple. Standard: as in the game, its auto brake slows you to 1 m/s after 3 seconds. Realistic: no auto brake, you keep your speed, and straightening up (left stick pressed in) costs fuel as the maneuvering thrusters do.",
                    "Was passiert, wenn du keinen Schub gibst. Einfach: Schub wirkt nur, solange du ihn hältst, du bremst von selbst bis zum Stillstand, mit einem Drittel der Bremskraft und des Treibstoffs, nicht beim Festhalten oder mit dem Grappler. Standard: wie im Spiel, seine automatische Bremse verlangsamt dich nach 3 Sekunden auf 1 m/s. Realistisch: keine automatische Bremse, du behältst dein Tempo, und das Aufrichten (linken Stick drücken) kostet Treibstoff wie die Manöverdüsen."),
                (new[] { "Simple", "Standard", "Realistic" }, new[] { "Einfach", "Standard", "Realistisch" }));
            // Test (Raik, 2026-11-14): whether twisting the arms at a large part turns the body, and from how far.
            ClimbTurning = Bind("Steuerung", "Hangeln", VrClimb.Turning.Einfach,
                ("How the body moves when both hands hold the same large part that moves. Simple: you move along it but never turn or swing round; you stay level as you are. Realistic: twisting your arms against each other turns you round the part as far as its weight lets you, past a dead zone (Climbing turn dead zone); and your body has inertia: your arms move it only with their force (Arm force), and taking hold it glides on a little (Catch force).",
                    "Wie sich der Körper bewegt, wenn beide Hände dasselbe große Teil halten, das sich bewegen kann. Einfach: Du bewegst dich daran entlang, drehst und schwenkst dich aber nie; du bleibst in deiner Ebene. Realistisch: Verdrehst du die Arme gegeneinander, drehst du dich um das Teil, so weit sein Gewicht es zulässt, erst nach einer Totzone (Dead Zone für Hangelrotation); außerdem hat dein Körper Trägheit: Deine Arme bewegen ihn nur mit ihrer Kraft (Armkraft), und beim Zugreifen gleitet er kurz nach (Abfangkraft)."),
                (new[] { "Simple", "Realistic" }, new[] { "Einfach", "Realistisch" }));
            ClimbTurnDeadzone = Bind("Steuerung", "HangelnTotzone", 3f,
                ("With realistic climbing: how far the hands have to be twisted against each other, crosswise, before the body starts to turn. Within it you hold on and move to and fro as before.",
                    "Beim realistischen Hangeln: wie weit die Hände quer gegeneinander verdreht sein müssen, bevor sich der Körper dreht. Darunter hältst du dich fest und bewegst dich wie bisher hin und her."),
                "In centimeters.", Between(0f, 15f));
            GloveBrake = Bind("Steuerung", "HandschuhBremse", 215f,
                ("How hard a hand holding on to a hull or other fixed surface brakes you when you take hold at speed and glide along it. Two hands brake twice as hard. 215 N (2.15 m/s²) stops you within 23 cm from 1 m/s and within 2.1 m from 3 m/s.",
                    "Wie stark eine Hand bremst, die an der Hülle oder einer anderen festen Fläche zugreift, während du darauf entlanggleitest. Zwei Hände bremsen doppelt so stark. 215 N (2,15 m/s²) halten dich aus 1 m/s nach 23 cm an, aus 3 m/s nach 2,1 m."),
                "In newtons.", Between(25f, 2000f));
            // Raik, 0.30.1: the body's inertia with realistic climbing.
            ArmPull = Bind("Steuerung", "Armkraft", 500f,
                ("With realistic climbing: how hard each arm speeds your body (100 kg) up on a fixed hold, pulling or pushing off; only your body, parts you move keep their own force. 500 N is 5 m/s² a hand; pushing off over an arm's length you reach about 2.2 m/s with one hand and 3.2 m/s with both, and hand over hand you keep your speed and can push it on.",
                    "Beim realistischen Hangeln: wie stark jeder Arm deinen Körper (100 kg) an einem festen Halt beschleunigt, beim Ziehen und Abstoßen; nur deinen Körper, Teile bewegst du weiter mit ihrer eigenen Kraft. 500 N sind 5 m/s² pro Hand; stößt du dich über eine Armlänge ab, erreichst du mit einer Hand etwa 2,2 m/s, mit beiden 3,2 m/s, und Hand über Hand behältst du dein Tempo und kannst weiter zulegen."),
                "In newtons.", Between(50f, 1500f));
            CatchForce = Bind("Steuerung", "Abfangkraft", 900f,
                ("With realistic climbing: how hard a hand that takes hold stops your body (100 kg), as far as you hold the hand still against your body; move it back along with your body and you keep your speed. The hand stays put at once, the body glides on a little and is drawn back. 900 N: about 6 cm from 1 m/s, 22 cm from 2 m/s; too fast to stop within half a meter (about 3 m/s with one hand), the hand is torn off.",
                    "Beim realistischen Hangeln: wie stark eine Hand, die zugreift, deinen Körper (100 kg) abfängt, so weit du die Hand gegenüber dem Körper stillhältst; nimmst du sie mit dem Körper nach hinten mit, behältst du dein Tempo. Die Hand steht sofort, der Körper gleitet kurz nach und wird zurückgezogen. 900 N: etwa 6 cm aus 1 m/s, 22 cm aus 2 m/s; zu schnell, um innerhalb eines halben Meters zu halten (mit einer Hand etwa 3 m/s), reißt die Hand ab."),
                "In newtons.", Between(100f, 5000f));
            // Extended world physics (the key's old name kept, so the setting survives the rename).
            BracedPush = Bind("Steuerung", "SchwereTeileSchieben", false,
                ("Extended world physics. On: holding on to something fixed, the other hand moves heavy parts up to 5 t with a limited force of 250 N, with each hand on a heavy part they push each other apart, and your body weighs 100 kg in these pulls and pushes with extended body physics, otherwise 50 kg. Off: the game's own physics, where such parts do not move.",
                    "Erweiterte Weltphysik. An: Hältst du dich an etwas Festem, bewegt die andere Hand schwere Teile bis 5 t mit begrenzter Kraft von 250 N, mit je einer Hand an zwei schweren Teilen drückst du sie auseinander, und dein Körper wiegt dabei mit erweiterter Körperphysik 100 kg, sonst 50 kg. Aus: die Physik des Spiels, in der solche Teile sich nicht bewegen."));
            ShaftPull = Bind("Steuerung", "SogBisZurSchachtwand", true,
                ("The processor's and the furnace's pull reaches the whole shaft, up to its walls: parts beside the game's flow are drawn in and off the walls. Only parts, never you. Off: the game's pull, only in the middle of the shaft.",
                    "Der Sog von Processor und Furnace reicht durch den ganzen Schacht bis an die Wände: Teile neben dem Sog des Spiels werden mit eingezogen und von den Wänden gelöst. Nur Teile, nie du selbst. Aus: der Sog des Spiels, nur in der Mitte des Schachts."));
            ToolPhysics = Bind("Steuerung", "ErweiterteWerkzeugphysik", false,
                ("Extended tool physics. On: the cutter and the grapple bump into things instead of going through them and have weight (Tool weight); let go away from their place on the body they float on a line to the hip, and a demo charge let go floats where it is, until you put them back by hand. Off: as in the game, and a tool or a demo charge let go is back at its place on the body.",
                    "Erweiterte Werkzeugphysik. An: Cutter und Grappler stoßen an, statt durch Dinge hindurchzugehen, und haben Gewicht (Werkzeuggewicht); abseits ihres Platzes am Körper losgelassen schweben sie an einer Leine zur Hüfte, und ein losgelassener Sprengsatz schwebt, wo er ist, bis du sie von Hand zurücksteckst. Aus: wie im Spiel, und ein losgelassenes Werkzeug oder ein losgelassener Sprengsatz ist wieder an seinem Platz am Körper."));
            BodyPhysics = Bind("Steuerung", "ErweiterteKoerperphysik", false,
                ("Extended body physics. On: what you throw pushes your body back as much as it takes along (your body weighs 100 kg, with suit, in everything that pushes or pulls it: throwing, the tool's line, climbing, pushing parts): a tool thrown forward pushes you gently back, and its line catching it pulls you forward again. While a hand holds on to something, the hold takes the push. Off: throwing does not move you, and your body weighs the game's 50 kg.",
                    "Erweiterte Körperphysik. An: Was du wirfst, stößt deinen Körper so weit zurück, wie es Schwung mitnimmt (dein Körper wiegt mit Anzug 100 kg, überall, wo etwas ihn stößt oder zieht: beim Werfen, an der Werkzeugleine, beim Hangeln, beim Teileschieben): Ein nach vorn geworfenes Werkzeug schiebt dich leicht zurück, fängt die Leine es auf, zieht sie dich wieder nach vorn. Hält sich eine Hand irgendwo fest, nimmt der Halt den Stoß auf. Aus: Werfen bewegt dich nicht, und dein Körper wiegt die 50 kg des Spiels."));
            ToolWeight = Bind("Steuerung", "Werkzeuggewicht", 5f,
                ("With extended tool physics, how heavy the cutter and the grapple are in your hand: moved fast they lag behind the controller and settle, and your hand stays on them. 0 for none.",
                    "Mit erweiterter Werkzeugphysik: wie schwer Cutter und Grappler in der Hand sind. Schnell bewegt hängen sie dem Controller nach und pendeln aus, deine Hand bleibt an ihnen. 0 für keins."),
                "In kg.", Between(0f, 20f));
            // The key is where the line's experiment had it (0.31.0), so a length already set stays; its range was 1 to 15.
            // Raik (2026-11-23): made for the trailer's videos. Raik (2026-11-28): a comfort option, off by default (a new
            // key, so the experiment's 1 does not carry over).
            HandSmoothing = Bind("Anzeige", "HandGlaettung", 0f,
                ("Smooths the hands a little, so their natural tremor shows less, for instance with the hands close to your face or for videos. 0 for none (default), 1 light, up to 3 for more; a hand moved fast is followed at once either way.",
                    "Glättet die Hände ein wenig, damit ihr natürliches Zittern weniger zu sehen ist, etwa mit den Händen nah vor dem Gesicht oder für Videos. 0 für keine (Standard), 1 leicht, bis 3 für mehr; eine schnell bewegte Hand folgt in jedem Fall sofort."),
                "From 0 to 3.", Between(0f, 3f));
            ToolLineLength = Bind("Experimente", "LeinenLaenge", 5f,
                ("With extended tool physics, how long the line is that keeps a tool you let go on your hip. A short line keeps the tool close, a long one lets it drift further before it holds.",
                    "Mit erweiterter Werkzeugphysik: wie lang die Leine ist, die ein losgelassenes Werkzeug an deiner Hüfte hält. Eine kurze Leine hält das Werkzeug nah, eine lange lässt es weiter treiben, bevor sie hält."),
                "In meters.", Between(1f, 5f));
            FreeWalking = Bind("Station", "FreiGehen", false,
                "Walk through the station instead of hopping between its spots. Replaces the spots: sitting on the bed A stands up, the left stick walks, the right stick turns in steps, the triggers change the poster you look at, and A uses the screen or door you stand at. Walking with a stick can make you feel sick.");
            MonitorLook = Bind("Anzeige", "MonitorEffekt", true,
                "Screen look for the menus on the station's monitors: a little dimmer, fine scan lines, darker edges, a faint reflection on the glass and light on the frame. Tasten/MonitorEffektUmschalten (F7) switches it on and off.");
            ImmersiveScreens = Bind("Anzeige", "ImmersiveComputerscreens", VrHab.Screens.Ein,
                ("On: the station's computer screens show on their monitors in the room. Large screens: each screen shows as large as the menus, in front of you where the monitor is, so every detail is easy to read with any headset or glasses.",
                    "Ein: die Computerscreens der Station erscheinen auf ihren Monitoren im Raum. Große Screens: jeder Screen erscheint so groß wie die Menüs vor dir, dort wo der Monitor ist, damit man alle Details mit jedem Headset und jeder Brille gut lesen kann."),
                (new[] { "On", "Large screens" }, new[] { "Ein", "Große Screens" }));
            Helmet = Bind("Anzeige", "Helm", VrHelmet.Mode.Kopf,
                ("Follows head: the helmet frame moves with the headset. Hidden: a clear view without the frame. Game default: the helmet stays on the body.",
                    "Folgt dem Kopf: der Helmrahmen bewegt sich mit dem Headset. Ausgeblendet: freie Sicht ohne Rahmen. Spielstandard: der Helm bleibt am Körper."),
                (new[] { "Follows head", "Hidden", "Game default" }, new[] { "Folgt dem Kopf", "Ausgeblendet", "Spielstandard" }));

            AntiAliasing = Bind("Bild", "Kantenglaettung", VrResolution.AntiAliasing.SMAA,
                ("Smooths jagged edges. SMAA stays sharp and is the best choice in VR. TAA looks blurry in VR and makes objects jitter, FXAA is cheap but soft.",
                    "Glättet treppige Kanten. SMAA bleibt scharf und ist in VR die beste Wahl. TAA wirkt in VR unscharf und lässt Objekte zittern, FXAA ist günstig, aber weich."),
                (new[] { "TAA", "SMAA", "FXAA", "None", "Game default" }, new[] { "TAA", "SMAA", "FXAA", "Keine", "Spielstandard" }));
            ResolutionScale = Bind("Bild", "Aufloesung", 1.0f,
                ("Resolution per eye relative to the headset's default. Higher is sharper but costs a lot of performance and video memory. Lower it if the game stutters.",
                    "Auflösung pro Auge im Verhältnis zum Standard des Headsets. Höher ist schärfer, kostet aber viel Leistung und Grafikspeicher. Senken, wenn das Spiel ruckelt."),
                "It is limited to what should fit into the graphics card's memory, and applied one second after the last change.",
                Between(VrResolution.ResolutionScaleMin, VrResolution.ResolutionScaleMax));
            StationResolution = Bind("Bild", "AufloesungStation", 0.75f,
                ("Own resolution for the station between shifts, which is harder on the graphics card. If the view wobbles at the monitors when you move your head, lower it step by step until that stops.",
                    "Eigene Auflösung für die Station zwischen den Schichten, die die Grafikkarte stärker fordert. Wackelt das Bild an den Monitoren, wenn du den Kopf bewegst, schrittweise senken, bis es aufhört."),
                "Instead of Aufloesung. The wobble comes from frames the runtime computes in between when the headset's frame rate is missed; an RTX 4070 Ti at 2688x2880 per eye needed 0.7.",
                Between(VrResolution.ResolutionScaleMin, VrResolution.HabResolution));
            WorldScale = Bind("Bild", "Weltmassstab", 1.0f,
                ("Your size relative to the world. Above 1, distant objects keep more depth and are easier to judge, but the world looks smaller; below 1 the opposite. 1 is true to scale.",
                    "Deine Größe im Verhältnis zur Welt. Über 1 behalten ferne Objekte mehr Tiefe und lassen sich besser einschätzen, die Welt wirkt aber kleiner; unter 1 umgekehrt. 1 ist maßstabsgetreu."),
                "Above 1 widens eye distance and head movement.", Between(0.5f, 3f));
            HeadHeight = Bind("Bild", "KopfHoehe", 0f,
                ("Moves your eyes up or down against the game's head position. Raise it if your view seems to sit too low in the suit.",
                    "Verschiebt die Augen gegenüber der Kopfposition des Spiels nach oben oder unten. Erhöhen, wenn du zu tief im Anzug zu sitzen scheinst."),
                "In centimeters, positive is up.", Between(-VrCamera.HeadOffsetRange, VrCamera.HeadOffsetRange));
            HeadSideways = Bind("Bild", "KopfSeitlich", 0f,
                ("Moves your eyes right (positive) or left (negative) against the game's head position, relative to the direction you face.",
                    "Verschiebt die Augen gegenüber der Kopfposition des Spiels nach rechts (positiv) oder links (negativ), bezogen auf die Blickrichtung."),
                "In centimeters.", Between(-VrCamera.HeadOffsetRange, VrCamera.HeadOffsetRange));

            ToggleVrKey = Bind("Tasten", "VrAnAus", new KeyboardShortcut(KeyCode.F3), "Starts and stops VR.");
            CenterKey = Bind("Tasten", "AnsichtZentrieren", new KeyboardShortcut(KeyCode.F4),
                "Puts the view and the menus in front of you again, like pressing the left stick.");
            MonitorLookKey = Bind("Tasten", "MonitorEffektUmschalten", new KeyboardShortcut(KeyCode.F7),
                "Switches the screen look of the station's monitors (Anzeige/MonitorEffekt) on and off while a monitor shows.");
            DiagnosticsKey = Bind("Tasten", "Diagnose", new KeyboardShortcut(KeyCode.F8),
                "With Debug/Diagnose on: writes what is drawn around the player into the log and saves screenshots.");
            ToolExportKey = Bind("Tasten", "WerkzeugExport", new KeyboardShortcut(KeyCode.F8, KeyCode.LeftShift),
                "With Debug/WerkzeugExport on: saves the model of the tool in the hand.");
            EyeSharingKey = Bind("Tasten", "AugenTeilen", new KeyboardShortcut(KeyCode.F10),
                "Switches Rendering/AugenTeilen on and off.");
            AlternateEyesKey = Bind("Tasten", "AugenAbwechselnd", new KeyboardShortcut(KeyCode.F11),
                "Switches Rendering/AugenAbwechselnd on and off.");
            TrailerTools = Bind("Dreh", "Drehwerkzeuge", true,
                ("Trailer shoot only: every shoot tool together. Off: the game as in the release (a running take is stopped).",
                    "Nur für den Trailer-Dreh: alle Drehwerkzeuge zusammen. Aus: das Spiel wie im Release (eine laufende Aufnahme wird gestoppt)."),
                "All together (Raik, 2026-11-24: switched off at once, nothing left behind): X+A and Ctrl+F9 for the OBS recording, X+B and Ctrl+F10 for the Rail Gate's flash, the take counter with its cues, HUD off and the aim lasers in the counter's eye only in takes, the horizon, the ship's paint (Lackierung), the shift's restart (X+Y then A+B, Ctrl+F5 then Ctrl+F6), Ctrl+F7, F11, F12, PageUp, PageDown, End, the spectator camera (Ctrl+Insert, Ctrl+Delete). Off: the game as in the release.");
            TrailerHorizon = Bind("Dreh", "Horizont", true,
                ("An artificial horizon in the counter's eye (lines every 10 degrees), to keep the head level. Ctrl+F7 switches it too.",
                    "Künstlicher Horizont im Zähler-Auge (Linien alle 10 Grad), um den Kopf gerade zu halten. Auch Strg+F7."));
            TrailerHudInTake = Bind("Dreh", "HudImTake", false,
                ("Off: no HUD while a take is recorded, the aim lasers only in the counter's eye. On: HUD and lasers as always. Ctrl+F11 switches it too.",
                    "Aus: während der Aufnahme kein HUD, Ziel-Laser nur im Zähler-Auge. An: HUD und Laser wie immer. Auch Strg+F11."));
            TrailerCounterEye = Bind("Dreh", "ZaehlerAuge", TrailerEye.Links,
                ("The eye the take counter, the horizon and the recording frame are drawn in: the one OBS does not record (OBS records the right one). Ctrl+F12 switches it too.",
                    "Auge für Sekundenzähler, Horizont und Aufnahmerahmen: das, das OBS nicht aufnimmt (OBS nimmt das rechte auf). Auch Strg+F12."),
                (new[] { "Left", "Right", "Off" }, new[] { "Links", "Rechts", "Aus" }));
            TrailerLegend = Bind("Dreh", "Legende", true,
                ("A small list of the shoot's controller buttons to the right of the HUD, while no take is recorded.",
                    "Kleine Liste der Controller-Tasten für den Dreh rechts neben dem HUD, solange keine Aufnahme läuft."));
            TrailerFrame = Bind("Dreh", "Aufnahmerahmen", true,
                ("A thin frame just outside what OBS records, in the eye OBS does not record (so never in the video), also during takes, with a small square at the recorded middle and a level wing on each side to line up with the horizon. Worked out from the OBS mirror's settings (overscan, smoothing margin, canvas).",
                    "Dünner Rahmen knapp außerhalb dessen, was OBS aufnimmt, in dem Auge, das OBS nicht aufnimmt (also nie im Video), auch während der Aufnahme, mit kleinem Viereck in der Bildmitte und je einem waagerechten Flügel daneben zum Ausrichten am Horizont. Berechnet aus den Einstellungen des OBS-Mirrors (Overscan, Glättungsrand, Leinwand)."));
            TrailerGrappleLevel = Bind("Dreh", "GrapplerStufe", 0f,
                ("The grapple at an upgrade level, e.g. a weaker beam as in the middle of the game: 0 as in the game, 1 to 5 that level's beam (and its pull, with Pull to match).",
                    "Grappler auf einer Ausbaustufe, z. B. ein schwächerer Strahl wie mitten im Spiel: 0 wie im Spiel, 1 bis 5 der Strahl dieser Stufe (und mit „Zugkraft passend“ auch ihre Kraft)."),
                "0 to 5.", Between(0f, 5f));
            TrailerGrappleStrength = Bind("Dreh", "GrapplerKraftMit", true,
                ("With a grapple level chosen: the pull, reach and throw of that level too (only the grapple upgrades you have up to it), so heavy parts come slower. Off: only the look.",
                    "Mit gewählter Grapplerstufe: auch Zugkraft, Reichweite und Wurf dieser Stufe (nur deine Grappler-Ausbauten bis zu ihr), schwere Teile kommen also träger. Aus: nur das Aussehen."));
            TrailerSpectator = Bind("Dreh", "Zuschauerkamera", false,
                ("A camera of its own for the game window, which OBS records (game capture): fixed size, its own field of view, smoothed. The headset stays as it is; the window no longer shows the headset's mirror. Ctrl+Insert switches it too. Costs a third render.",
                    "Eigene Kamera für das Spielfenster, das OBS aufnimmt (Spielaufnahme): feste Größe, eigenes Sichtfeld, geglättet. Das Headset bleibt wie es ist; das Fenster zeigt nicht mehr das Headset-Spiegelbild. Auch Strg+Einfg. Kostet einen dritten Render-Durchgang."));
            TrailerSpectatorMode = Bind("Dreh", "ZuschauerModus", SpectatorMode.Kopf,
                ("Where the spectator camera is: at the head (smoothed), behind and above the right shoulder (wide shots), or fixed where it was. Ctrl+Delete switches it too.",
                    "Wo die Zuschauerkamera ist: am Kopf (geglättet), hinter und über der rechten Schulter (Totale), oder fest, wo sie gerade war. Auch Strg+Entf."),
                (new[] { "Head", "Shoulder", "Fixed" }, new[] { "Kopf", "Schulter", "Fest" }));
            TrailerSpectatorSmoothing = Bind("Dreh", "ZuschauerGlaettung", 4f,
                ("How fast the spectator camera follows (per second): 0 not smoothed, 4 medium, 1 very calm.",
                    "Wie schnell die Zuschauerkamera folgt (pro Sekunde): 0 ungeglättet, 4 mittel, 1 sehr ruhig."),
                "0 to 20; smoothing 1 - exp(-k dt).", Between(0f, 20f));
            TrailerSpectatorFov = Bind("Dreh", "ZuschauerSichtfeld", 95f,
                ("The spectator camera's horizontal field of view in degrees.", "Waagerechtes Sichtfeld der Zuschauerkamera in Grad."),
                "60 to 120.", Between(60f, 120f));
            TrailerSpectatorRoll = Bind("Dreh", "ZuschauerRollen", SpectatorRoll.Frei,
                ("The spectator camera's roll: free (tilts with the head, smoothed), slowly level, or always level with the horizon. Level keeps its roll when looking straight up or down.",
                    "Rollen der Zuschauerkamera: frei (neigt sich mit dem Kopf, geglättet), langsam gerade, oder immer gerade zum Horizont. Gerade hält beim Blick senkrecht nach oben oder unten die Lage."),
                (new[] { "Free", "Slowly level", "Level" }, new[] { "Frei", "Langsam gerade", "Gerade" }));
            TrailerSpectatorThirds = Bind("Dreh", "ZuschauerDrittel", false,
                ("Thirds lines in the spectator camera's frame in the headset.", "Drittel-Linien im Rahmen der Zuschauerkamera im Headset."));
            TrailerSpectatorWidth = Bind("Dreh", "ZuschauerBreite", 1920, "The spectator camera's picture width in pixels (320 to 7680).");
            TrailerSpectatorHeight = Bind("Dreh", "ZuschauerHoehe", 1080, "The spectator camera's picture height in pixels (180 to 4320).");
            TrailerSpectatorNear = Bind("Dreh", "ZuschauerNah", 0.15f,
                "Meters (at world scale 1) in front of the spectator camera that it does not show: the suit's arms flickered right in front of the head.", Between(0.01f, 1f));
            TrailerSpectatorShoulderBack = Bind("Dreh", "ZuschauerSchulterHinten", 0.8f, "Shoulder mode: meters behind the head.", Between(0f, 5f));
            TrailerSpectatorShoulderUp = Bind("Dreh", "ZuschauerSchulterHoch", 0.25f, "Shoulder mode: meters above the head.", Between(-2f, 3f));
            TrailerSpectatorShoulderSide = Bind("Dreh", "ZuschauerSchulterSeite", 0.3f, "Shoulder mode: meters to the right of the head (negative: left).", Between(-2f, 2f));
            TrailerSpectatorFrameDistance = Bind("Dreh", "ZuschauerRahmenAbstand", 2f,
                "Meters (at world scale 1) in front of the spectator camera at which its frame is drawn in the headset.", Between(0.5f, 20f));
            TrailerHeadSmoothing = Bind("Dreh", "KopfGlaettung", 0f,
                ("Smooths the head's movements for takes: 0 none, 100 very strong (tremor and small movements nearly gone, a real turn still comes through). Also in the headset: the world floats a little behind a head movement, which can be uncomfortable at high values.",
                    "Glättet die Kopfbewegungen für Aufnahmen: 0 keine, 100 sehr kräftig (Zittern und kleine Bewegungen fast weg, eine echte Drehung kommt trotzdem an). Auch im Headset: die Welt schwimmt bei Kopfbewegungen etwas nach, bei hohen Werten kann das unangenehm sein."),
                "0 to 100.", Between(0f, 100f));
            TrailerHandSmoothing = Bind("Dreh", "HandGlaettung", 0f,
                ("Smooths the hands' movements for takes: 0 none (then Anzeige/HandGlaettung as before), 100 very strong. Hands, tools and grabbing follow the smoothed hands.",
                    "Glättet die Handbewegungen für Aufnahmen: 0 keine (dann wie bisher Anzeige/HandGlaettung), 100 sehr kräftig. Hände, Werkzeuge und Greifen folgen den geglätteten Händen."),
                "0 to 100. Above 0 it replaces Anzeige/HandGlaettung.", Between(0f, 100f));
            TrailerFlybyShip = Bind("Dreh", "VorbeiflugSchiff", FlybyShip.Mackerel,
                ("Which ship flies past: Yard, a copy of the ship in the bay as it was at the shift's start (in its own size and paint); Mackerel, the game's simplified Mackerel from the campaign (Narrative_Ship, 6 parts); or one of the station's background ships A to E.",
                    "Welches Schiff vorbeifliegt: Werft, eine Kopie des Schiffs in der Bucht wie zum Schichtbeginn (in eigener Größe und Lackierung); Mackerel, das vereinfachte Mackerel-Modell des Spiels aus der Kampagne (Narrative_Ship, 6 Teile); oder eines der Hintergrundschiffe A bis E."),
                (new[] { "Yard", "Mackerel", "A", "B", "C", "D", "E" }, new[] { "Werft", "Mackerel", "A", "B", "C", "D", "E" }));
            TrailerFlybyEngine = Bind("Dreh", "VorbeiflugTriebwerk", FlybyEngine.Leuchten,
                ("The flyby's engines: Glow, a blue glow of our own with a flame and light; Polaris, the Polaris's flat thruster texture as before.",
                    "Triebwerke beim Vorbeiflug: Leuchten, ein eigenes blaues Leuchten mit Schweif und Licht; Polaris, die flache Triebwerkstextur der Polaris wie bisher."),
                (new[] { "Glow", "Polaris" }, new[] { "Leuchten", "Polaris" }));
            TrailerFlybyGlow = Bind("Dreh", "VorbeiflugFlammeHell", 1f, "How bright the engines' glow is (VorbeiflugTriebwerk = Leuchten); 1 as made.", Between(0f, 5f));
            TrailerFlybyYardWait = Bind("Dreh", "VorbeiflugWerftWarten", 8f, "Seconds after the ship is in the bay before its copy for the flyby is made (it must be painted, and still whole).", Between(2f, 60f));
            TrailerFlybyYardSmall = Bind("Dreh", "VorbeiflugWerftKlein", 1f, "Parts of the yard ship smaller than this many metres are left out of its copy (fewer draw calls).", Between(0f, 10f));
            TrailerFlybyMackerelGrey = Bind("Dreh", "VorbeiflugMackerelGrau", 0.75f, "The Mackerel's whitish grey (1 white); 0 for its own texture, brightened by VorbeiflugHell.", Between(0f, 1f));
            TrailerFlybySeamWidth = Bind("Dreh", "VorbeiflugFugenBreite", 0.08f, "The Mackerel's seams: how far (m) each dark line reaches into the faces where its parts meet; 0 none.", Between(0f, 0.5f));
            TrailerFlybySeamGrey = Bind("Dreh", "VorbeiflugFugenGrau", 0.25f, "The grey of the Mackerel's seams (0 black, 1 white).", Between(0f, 1f));
            TrailerFlybyLettering = Bind("Dreh", "VorbeiflugAufschrift", true, "The Mackerel with a company's name and logo from the game's decals on its engine pods (the company of the ships here).");
            TrailerFlybyYardHullOnly = Bind("Dreh", "VorbeiflugWerftNurHuelle", true, "The yard ship's copy only with what is seen from outside (rays from all round at its colliders), the inside left out.");
            TrailerFlybyYardLod = Bind("Dreh", "VorbeiflugWerftLod", 1f, "Which detail level of the yard ship's parts the copy takes (0 the finest).", Between(0f, 3f));
            TrailerFlybyDistance = Bind("Dreh", "VorbeiflugAbstand", 300f,
                ("How far away the ship passes at its nearest, in metres.", "Wie weit entfernt das Schiff am nächsten Punkt vorbeifliegt, in Metern."), "Metres.", Between(30f, 3000f));
            TrailerFlybyBearing = Bind("Dreh", "VorbeiflugRichtung", 0f,
                ("Where its nearest point lies, in degrees from where you look when it starts: 0 ahead, 90 right, -90 left, 180 behind.",
                    "Wo sein nächster Punkt liegt, in Grad von deiner Blickrichtung beim Start: 0 vorn, 90 rechts, -90 links, 180 hinten."), "Degrees.", Between(-180f, 180f));
            TrailerFlybyHeight = Bind("Dreh", "VorbeiflugHoehe", 40f,
                ("How far above your head it passes, in metres (below with a minus).", "Wie hoch über deinem Kopf es vorbeifliegt, in Metern (darunter mit Minus)."), "Metres.", Between(-500f, 500f));
            TrailerFlybyCourseYard = Bind("Dreh", "VorbeiflugKursWerft", false,
                ("On: it flies on the fixed course VorbeiflugKurs, set by the yard (the way the ship in the bay points), not across your look; left to right and the angle then do nothing. Off: across your look as before.",
                    "An: es fliegt den festen Kurs VorbeiflugKurs, ausgerichtet an der Werft (wohin das Schiff in der Bucht zeigt), nicht quer zu deinem Blick; „links nach rechts“ und der Winkel wirken dann nicht. Aus: quer zum Blick wie bisher."));
            TrailerFlybyCourse = Bind("Dreh", "VorbeiflugKurs", 0f,
                ("With VorbeiflugKursWerft: the course in degrees, 0 the way the ship in the bay points (its nose), 90 to its right, -90 to its left, 180 the other way.",
                    "Mit VorbeiflugKursWerft: der Kurs in Grad, 0 dorthin, wohin das Schiff in der Bucht zeigt (seine Nase), 90 nach rechts davon, -90 nach links, 180 entgegen."), "Degrees.", Between(-180f, 180f));
            TrailerFlybyClimb = Bind("Dreh", "VorbeiflugSteigung", 0f,
                ("How steeply it climbs in degrees (falls with a minus); its middle stays where distance, direction and height put it.",
                    "Wie steil es steigt, in Grad (sinkt mit Minus); die Mitte der Bahn bleibt, wo Abstand, Richtung und Höhe sie hinlegen."), "Degrees.", Between(-60f, 60f));
            TrailerFlybyLeftToRight = Bind("Dreh", "VorbeiflugLinksNachRechts", true,
                ("On: it flies from left to right. Off: from right to left.", "An: es fliegt von links nach rechts. Aus: von rechts nach links."));
            TrailerFlybyBrightness = Bind("Dreh", "VorbeiflugHell", 1.6f,
                ("How much brighter than the background ships its paint is.", "Wie viel heller als die Hintergrundschiffe seine Farbe ist."), "Factor.", Between(0.5f, 5f));
            TrailerFlybyDelay = Bind("Dreh", "VorbeiflugVerzoegerung", 10f,
                ("Seconds from starting it (menu, Ctrl+F8) to its sound, to close the menu and settle.", "Sekunden vom Starten (Menü, Strg+F8) bis zu seinem Ton, um das Menü zu schließen und sich einzurichten."), "Seconds.", Between(0f, 60f));
            TrailerFlybyDuration = Bind("Dreh", "VorbeiflugDauer", 14f,
                ("How long the flight takes, in seconds.", "Wie lange der Flug dauert, in Sekunden."), "Seconds.", Between(2f, 60f));
            TrailerFlybySoundLead = Bind("Dreh", "VorbeiflugTonVorlauf", 3f,
                ("Seconds the sound starts before the ship moves.", "Sekunden, die der Ton vor dem Schiff beginnt."), "Seconds.", Between(0f, 15f));
            TrailerFlybyAngle = Bind("Dreh", "VorbeiflugWinkel", 20f,
                "Degrees the path is turned towards you from straight across, so the nose and the side show rather than the stern.", Between(-60f, 60f));
            TrailerFlybyPath = Bind("Dreh", "VorbeiflugStrecke", 1200f,
                ("How long the path is, in metres, half before and half after its middle (where distance, direction and height put it): longer moves its start and end further out. In the same time, so it flies faster.",
                    "Wie lang die Bahn ist, in Metern, je zur Hälfte vor und hinter ihrer Mitte (dort, wo Abstand, Richtung und Höhe sie hinlegen): länger schiebt Start und Ende weiter hinaus. In derselben Dauer, also schneller."), "Metres.", Between(100f, 6000f));
            TrailerFlybyLength = Bind("Dreh", "VorbeiflugLaenge", 90f, "How long the ship is, in metres.", Between(5f, 500f));
            TrailerFlybyNosePlus = Bind("Dreh", "VorbeiflugNaseVorn", true, "The ship's nose at the + end of its mesh's long axis (false: the - end, if it flies backwards).");
            TrailerFlybyPlumeSize = Bind("Dreh", "VorbeiflugFlammeBreite", 0.5f, "How wide each engine's flame is, against the hull's height.", Between(0.1f, 2f));
            TrailerFlybyPlumeLength = Bind("Dreh", "VorbeiflugFlammeLaenge", 2f, "How long the flame is behind the engine, against its width; 0 for only the disc facing back (as on the Polaris).", Between(0f, 10f));
            TrailerFlybyEngines = Bind("Dreh", "VorbeiflugDuesen", "0.4,0;-0.4,0",
                "Where the engines sit on the stern: side,height pairs separated by ; in halves of the hull's width and height (0,0 the middle).");
            TrailerFlybySound = Bind("Dreh", "VorbeiflugTon", "sfx_polaris_undocking",
                "The game's Wwise event played on the ship (e.g. sfx_polaris_undocking, sfx_polaris_docking, sfx_polaris_inrange, sfx_env_thrusterSmall); empty for none.");
            TrailerFlashLight = Bind("Dreh", "BlitzLicht", true,
                ("The Rail Gate's flash as real light: a bright light with shadows from the gate, the eye blinded for a moment (darker exposure), more glare and god rays.",
                    "Der Blitz der Rail Gate als echtes Licht: helles Licht mit Schatten von der Gate, das Auge kurz geblendet (dunklere Belichtung), mehr Überstrahlen und Lichtstrahlen."));
            TrailerFlashStrength = Bind("Dreh", "BlitzLichtStaerke", 8f,
                ("How bright the flash's light is at its peak, in times the sun.", "Wie hell das Licht des Blitzes an der Spitze ist, in mal der Sonne."), "Times the sun.", Between(0f, 40f));
            TrailerFlashDarken = Bind("Dreh", "BlitzAbdunkeln", 2.5f,
                ("How far the exposure drops just after the flash, in EV (stops): what the flash does not light sinks towards black.",
                    "Wie weit die Belichtung kurz nach dem Blitz sinkt, in EV (Blendenstufen): was der Blitz nicht anstrahlt, sackt Richtung Schwarz."), "EV.", Between(0f, 5f));
            TrailerFlashBloom = Bind("Dreh", "BlitzUeberstrahlen", 1f,
                ("How much more bloom the flash brings (0 none).", "Wie viel mehr Überstrahlen der Blitz bringt (0 keins)."), "Factor.", Between(0f, 2f));
            TrailerFlashRays = Bind("Dreh", "BlitzStrahlen", 1f,
                ("How bright the fan of rays at the gate is (0 none).", "Wie hell der Strahlenfächer an der Gate ist (0 keiner)."), "Factor.", Between(0f, 3f));
            TrailerFlashFog = Bind("Dreh", "BlitzNebel", false,
                ("Volumetric fog during the flash, lit by it: real light shafts, but expensive in VR (frame time in the log).",
                    "Volumetrischer Nebel während des Blitzes, von ihm angestrahlt: echte Lichtschächte, aber teuer in VR (Bildzeit im Log)."));
            TrailerFlashDecay = Bind("Dreh", "BlitzAbklingen", 4f, "Seconds the flash's light takes to fade (to 5 %), until the hold.", Between(0.3f, 20f));
            TrailerFlashRecover = Bind("Dreh", "BlitzErholung", 7f, "Seconds the eye takes to get its exposure back after the flash, until the hold.", Between(0.5f, 20f));
            TrailerFlashHoldFrom = Bind("Dreh", "BlitzHaltenAb", 3.8f, "Seconds after the flash from which light and blinding stay as they are.", Between(0.5f, 20f));
            TrailerFlashHoldUntil = Bind("Dreh", "BlitzHaltenBis", 5.8f, "Seconds after the flash until which they stay; then they go back to normal.", Between(0.5f, 30f));
            TrailerFlashFadeOut = Bind("Dreh", "BlitzAusblenden", 5f, "Seconds light and blinding take to go back to normal after the hold.", Between(0.5f, 20f));
            TrailerFlashRaysLeft = Bind("Dreh", "BlitzStrahlenLinks", 0f,
                ("How far left of the gate's tip (FX_Gate) the fan of rays sits, in degrees.", "Wie weit links von der Spitze der Gate (FX_Gate) der Strahlenfächer sitzt, in Grad."), "Degrees.", Between(-15f, 15f));
            TrailerFlashRaysDown = Bind("Dreh", "BlitzStrahlenRunter", 0f,
                ("How far below the gate's tip (FX_Gate) the fan of rays sits, in degrees.", "Wie weit unter der Spitze der Gate (FX_Gate) der Strahlenfächer sitzt, in Grad."), "Degrees.", Between(-15f, 15f));
            TrailerFlashPreGlow = Bind("Dreh", "BlitzVorgluehen", 1.6f, "Seconds before the flash (from the shot's sound) the light already glows faintly; 0 none.", Between(0f, 5f));
            TrailerFlashRaysAngle = Bind("Dreh", "BlitzStrahlenWinkel", 70f, "How wide the fan of rays is, in degrees seen from the head.", Between(5f, 170f));
            TrailerFlashFogPath = Bind("Dreh", "BlitzNebelDichte", 600f, "Volumetric fog at the flash's peak: metres one sees through (less is thicker).", Between(50f, 20000f));
            TrailerKioskNeutral = Bind("Dreh", "KioskNeutral", true,
                ("During takes the kiosk in the bay as a plain grey block: its repair sign, writing, screens, lights and effects hidden, its glow off (only drawing, it works as before). Not switched by Ctrl+F11.",
                    "Während der Takes der Kiosk in der Bucht als schlichter grauer Block: Reparaturzeichen, Schrift, Bildschirme, Lichter und Effekte ausgeblendet, sein Leuchten aus (nur die Darstellung, er funktioniert wie vorher). Strg+F11 schaltet ihn nicht."));
            TrailerKioskGrey = Bind("Dreh", "KioskGanzGrau", false,
                ("With Dreh/KioskNeutral: the kiosk's body also without its colour texture, all grey, if the sign is painted into it.",
                    "Mit Dreh/KioskNeutral: der Kiosk-Körper auch ohne seine Farbtextur, ganz grau, falls das Zeichen aufgemalt ist."));
            TrailerHeadTrack = Bind("Dreh", "Kopfspur", false,
                ("During takes: the recorded eye's pose every frame into BepInEx\\ShipbreakerVR-trailer\\kopfspur (.csv and a Gyroflow .gcsv), and a small black and white marker with the frame number in the recorded eye, to steady the head in the edit.",
                    "Während der Takes: die Pose des aufgenommenen Auges in jedem Bild nach BepInEx\\ShipbreakerVR-trailer\\kopfspur (.csv und eine Gyroflow-.gcsv), dazu eine kleine schwarz-weiße Marke mit der Bildnummer im aufgenommenen Auge, um den Kopf im Schnitt zu beruhigen."));
            TrailerHeadTrackX = Bind("Dreh", "KopfspurMarkeX", 0.02f,
                ("Where the marker starts, as a part of the eye's image from the left.", "Wo die Marke beginnt, als Anteil des Augenbilds von links."), "Part of the width.", Between(0f, 0.9f));
            TrailerHeadTrackY = Bind("Dreh", "KopfspurMarkeY", 0.19f,
                ("Where the marker's lower edge is, as a part of the eye's image from the bottom.", "Wo die Unterkante der Marke liegt, als Anteil des Augenbilds von unten."), "Part of the height.", Between(0f, 0.98f));
            TrailerHeadTrackSize = Bind("Dreh", "KopfspurMarkeGroesse", 10f, "The marker's cells, in pixels of the eye's image.", Between(3f, 40f));
            TrailerSkin = Bind("Dreh", "Lackierung", "",
                "With Drehwerkzeuge: every ship of this paint's family gets this paint (e.g. MackerelSkin_LynxRail002; the family is the name up to Skin), only drawn, never saved. Empty: the ship's own. Ctrl+PageUp/PageDown steps through the family's paints on the ship in the bay and writes the one shown here, Ctrl+End empties it.");
            TrailerSkinSeed = Bind("Dreh", "LackierungSeed", -1,
                "With Lackierung: the paint's seed (its small random changes), as the log names it; -1: the ship's own. Ctrl+PageUp/PageDown writes it too.");
        }

        // A setting without an option row, described in the .cfg only.
        public static ConfigEntry<T> Bind<T>(string section, string key, T value, string description, AcceptableValueBase range = null) =>
            File.Bind(section, key, value, new ConfigDescription(description, range));

        // A setting with an option row: hint in English and German, note for the .cfg only.
        public static ConfigEntry<T> Bind<T>(string section, string key, T value, (string En, string De) hint, string note = null, AcceptableValueBase range = null) =>
            Bind(section, key, value, new Texts { HintEn = hint.En, HintDe = hint.De }, note, range);

        // Where the spectator camera is (VrSpectatorCamera), and its roll.
        public enum SpectatorMode { Kopf, Schulter, Fest }
        public enum SpectatorRoll { Frei, Langsam, Gerade }

        // The eye of the take counter (VrTrailerCounter): left, right, none.
        public enum TrailerEye { Links, Rechts, Aus }

        // The background ship of the flyby (VrTrailerFlyby).
        public enum FlybyShip { Werft, Mackerel, A, B, C, D, E }

        // The flyby's engines (VrTrailerFlyby).
        public enum FlybyEngine { Leuchten, Polaris }

        // A list setting with an option row, with the menu's names of its values in enum order.
        private static ConfigEntry<T> Bind<T>(string section, string key, T value, (string En, string De) hint, (string[] En, string[] De) names, string note = null)
            where T : System.Enum
        {
            var values = System.Enum.GetNames(typeof(T));
            var legend = "Values: " + string.Join(", ", values.Select((v, i) => i < names.En.Length && names.En[i] != v ? $"{v} = {names.En[i]}" : v)) + ".";
            return Bind(section, key, value, new Texts { HintEn = hint.En, HintDe = hint.De, NamesEn = names.En, NamesDe = names.De },
                note == null ? legend : note + " " + legend, null);
        }

        private static ConfigEntry<T> Bind<T>(string section, string key, T value, Texts texts, string note, AcceptableValueBase range)
        {
            var entry = Bind(section, key, value, note == null ? texts.HintEn : texts.HintEn + " " + note, range);
            Shown[entry] = texts;
            return entry;
        }

        private static AcceptableValueRange<float> Between(float min, float max) => new AcceptableValueRange<float>(min, max);

        private static readonly KeyCode[][] ModifierKeys =
        {
            new[] { KeyCode.LeftShift, KeyCode.RightShift },
            new[] { KeyCode.LeftControl, KeyCode.RightControl },
            new[] { KeyCode.LeftAlt, KeyCode.RightAlt, KeyCode.AltGr },
        };

        // The shortcut's key went down this frame while its modifiers are held (either Shift for Shift, and so on) and no
        // other Shift, Ctrl or Alt is, so F8 and Shift+F8 stay apart. Unlike KeyboardShortcut.IsDown, other keys held
        // (flying with the keyboard) do not block it.
        public static bool Pressed(ConfigEntry<KeyboardShortcut> setting)
        {
            var shortcut = setting.Value;
            if (shortcut.MainKey == KeyCode.None || !Input.GetKeyDown(shortcut.MainKey)) return false;
            var modifiers = shortcut.Modifiers.ToArray();
            foreach (var key in modifiers)
            {
                var group = ModifierKeys.FirstOrDefault(g => g.Contains(key));
                if (!(group != null ? group.Any(Input.GetKey) : Input.GetKey(key))) return false;
            }
            foreach (var group in ModifierKeys)
                if (!group.Any(modifiers.Contains) && group.Any(Input.GetKey)) return false;
            return true;
        }
    }
}
