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
        public static ConfigEntry<float> HudBend;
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
        public static ConfigEntry<bool> BodyTracking;
        public static ConfigEntry<bool> BodyTrackingArms;
        public static ConfigEntry<bool> BodyTrackingRoll;
        public static ConfigEntry<bool> ShaftPull;
        public static ConfigEntry<bool> ShaftPullTools;
        public static ConfigEntry<VrGrappleSwing.Mode> GrappleMode;
        public static ConfigEntry<bool> FreeWalking;
        public static ConfigEntry<VrHelmet.Mode> Helmet;
        public static ConfigEntry<bool> HelmetShown;
        public static ConfigEntry<bool> VisorGlassOn;
        public static ConfigEntry<float> VisorGlass;
        public static ConfigEntry<VrVisorGlass.Cracks> GlassCracks;
        public static ConfigEntry<float> GlassDistance;
        public static ConfigEntry<int> GlassTest;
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
        public static ConfigEntry<VrControls.TurnStyle> TurnStyle;
        public static ConfigEntry<float> TurnSpeedDegrees;
        public static ConfigEntry<float> TurnStepDegrees;
        public static ConfigEntry<bool> TurnSpeedTaken;
        public static ConfigEntry<VrVignette.Strength> Vignette;
        public static ConfigEntry<bool> BrakeAssist;
        public static ConfigEntry<VrControls.MoveAim> ShooterAim;
        public static ConfigEntry<VrControls.VtolRoll> VtolRollWay;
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
        public static ConfigEntry<bool> HandGestures;
        public static ConfigEntry<bool> ShoulderStow;
        public static ConfigEntry<bool> Stabilized;
        public static ConfigEntry<VrToolBelt.Handed> Handedness;
        public static ConfigEntry<VrChargeByHand.Placing> ChargePlacing;
        public static ConfigEntry<bool> GrappleTargetDisplay;
        public static ConfigEntry<float> TargetDepthNear;
        public static ConfigEntry<float> TargetDepthFar;
        public static ConfigEntry<bool> Diagnostics;
        public static ConfigEntry<bool> TestMode;
        public static ConfigEntry<bool> MockRuntime;
        public static ConfigEntry<KeyboardShortcut> ToggleVrKey;
        public static ConfigEntry<KeyboardShortcut> CenterKey;
        public static ConfigEntry<KeyboardShortcut> MonitorLookKey;
        public static ConfigEntry<KeyboardShortcut> DiagnosticsKey;
        public static ConfigEntry<KeyboardShortcut> EyeSharingKey;
        public static ConfigEntry<KeyboardShortcut> AlternateEyesKey;

        // What the VR options show for a setting: its hint, and for a list the names of its values in enum order.
        private sealed class Texts
        {
            public string HintEn, HintDe;
            public string[] NamesEn, NamesDe;
        }

        private static readonly Dictionary<ConfigEntryBase, Texts> Shown = new Dictionary<ConfigEntryBase, Texts>();

        // The hint for a setting's option row, in the game's language; null for a setting without one.
        // For a list setting only what tells of the choice that is set (OptionHint).
        public static string Hint(ConfigEntryBase entry)
        {
            if (entry == null || !Shown.TryGetValue(entry, out var t)) return null;
            var whole = VrOptions.L(t.HintEn, t.HintDe);
            var value = entry.BoxedValue;
            if (t.NamesEn == null || !(value is System.Enum)) return whole;
            if (ActiveHints.TryGetValue(entry, out var kept) && Equals(kept.Value, value) && ReferenceEquals(kept.Whole, whole)) return kept.Text;
            var text = OptionHint.Active(whole, VrOptions.L(t.NamesEn, t.NamesDe), System.Array.IndexOf(System.Enum.GetValues(value.GetType()), value));
            ActiveHints[entry] = (value, whole, text);
            return text;
        }

        // Asked for each frame the options are open: the part for a setting's value is cut out once.
        private static readonly Dictionary<ConfigEntryBase, (object Value, string Whole, string Text)> ActiveHints =
            new Dictionary<ConfigEntryBase, (object, string, string)>();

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
                ("Which body you have: none (only arms and hands), the game's own, or the new body (prototype): the new suit with the game's own arms.",
                    "Welchen Körper du hast: keinen (nur Arme und Hände), den des Spiels oder den neuen Körper (Prototyp): den neuen Anzug mit den Armen des Spiels."),
                (new[] { "None", "Game's body", "New body (prototype)" }, new[] { "Kein Körper", "Körper des Spiels", "Neuer Körper (Prototyp)" }),
                "Files in BepInEx\\plugins\\ShipbreakerVR\\Anzug.");

            ControlScheme = Bind("Steuerung", "Controllersteuerung", VrControls.Scheme.Vtol,
                ("VTOL: hold the left trigger, moving the controller thrusts that way, tilting it sideways rolls (or the left stick, see Rolling (VTOL)). Shooter: the left stick thrusts forward, back, left and right, as strongly as you push it; forward is where the left controller points, so tilt it up or down to thrust up or down; with the left trigger held, left and right roll. Both: right stick turns and pitches, Y brakes. Off if you fly with mouse and keyboard or a gamepad.",
                    "VTOL: Linken Trigger halten, Controller verschieben gibt Schub in diese Richtung, seitlich Kippen rollt (oder der linke Stick, siehe Rollen (VTOL)). Shooter: Der linke Stick gibt Schub nach vorne, hinten, links und rechts, so stark du ihn drückst; vorne ist, wohin der linke Controller zeigt, also nach oben oder unten kippen für Schub nach oben oder unten; mit gehaltenem linken Trigger rollt links und rechts. Beide: Rechter Stick dreht und neigt, Y bremst. Aus, wenn du mit Maus und Tastatur oder Gamepad fliegst."),
                (new[] { "Off", "VTOL (trigger)", "Shooter (stick)" }, new[] { "Aus", "VTOL (Trigger)", "Shooter (Stick)" }),
                "While the left hand holds a tool or holds on, it works that instead.");
            // Replaced by Drehart, Drehgeschwindigkeit and Drehschritt (Raik, 2026-12-07); kept so an older choice is taken over.
            TurnMode = Bind("Steuerung", "Drehen", VrControls.Turning.Fliessend,
                "Replaced by Steuerung/Drehart and Steuerung/Drehschritt and no longer used; kept so that an older choice is taken over. Values: Fliessend, Snap30, Snap45, Snap90.");
            TurnStyle = Bind("Steuerung", "Drehart", TurnMode.Value == VrControls.Turning.Fliessend ? VrControls.TurnStyle.Stufenlos : VrControls.TurnStyle.Schritte,
                ("How the right stick turns you when flying with the controllers: smoothly, as fast as the row below says, or in steps, each flick as far as the row below says. Steps are easier on the stomach.",
                    "Wie der rechte Stick dich beim Fliegen mit den Controllern dreht: stufenlos, so schnell wie die Zeile darunter sagt, oder in Schritten, jedes Antippen so weit wie die Zeile darunter sagt. Schritte sind magenfreundlicher."),
                (new[] { "Smooth", "Snap" }, new[] { "Stufenlos", "In Schritten" }));
            TurnSpeedDegrees = Bind("Steuerung", "Drehgeschwindigkeit", 60f,
                ("How fast the right stick turns you with smooth turning, pushed all the way, in degrees per second.",
                    "Wie schnell dich der rechte Stick beim stufenlosen Drehen dreht, ganz durchgedrückt, in Grad pro Sekunde."),
                "In degrees per second. Taken once from the game's mouse sensitivity (47.5 times it), as before.", Between(10f, 240f));
            TurnSpeedTaken = Bind("Steuerung", "DrehgeschwindigkeitUebernommen", false,
                "Whether Drehgeschwindigkeit was taken once from the game's mouse sensitivity, as turning was before it had its own setting.");
            TurnStepDegrees = Bind("Steuerung", "Drehschritt", TurnMode.Value == VrControls.Turning.Snap30 ? 30f : TurnMode.Value == VrControls.Turning.Snap90 ? 90f : 45f,
                ("How far one flick of the right stick turns you with snap turning, in degrees.",
                    "Wie weit dich ein Antippen des rechten Sticks beim Drehen in Schritten dreht, in Grad."),
                "In degrees.", Between(10f, 90f));
            Vignette = Bind("Anzeige", "Bewegungsvignette", VrVignette.Strength.Aus,
                ("Darkens the edge of your view while you turn or are moved, so you see only the middle clearly; it fades in and out over about a quarter of a second, the more the faster you turn or speed up. Light leaves about 85 % of the view free, Medium about 70 %, Strong about 55 %. Helps many people who get queasy.",
                    "Dunkelt den Rand deines Sichtfelds ab, während du dich drehst oder bewegt wirst, sodass du nur die Mitte scharf siehst; sie blendet in etwa einer Viertelsekunde ein und aus, stärker, je schneller du dich drehst oder beschleunigst. Leicht lässt etwa 85 % des Sichtfelds frei, Mittel etwa 70 %, Stark etwa 55 %. Hilft vielen, denen schnell übel wird."),
                (new[] { "Off", "Light", "Medium", "Strong" }, new[] { "Aus", "Leicht", "Mittel", "Stark" }));
            TurnAround = Bind("Steuerung", "DrehenUm", VrControls.TurnAxis.Kopf,
                ("What the right stick turns you left and right around when flying: your head's up, so you turn where you look, or your body's, so looking up or down does not tip the turn.",
                    "Worum der rechte Stick dich beim Fliegen nach links und rechts dreht: um die Hochachse des Kopfes, also dorthin, wohin du schaust, oder um die des Körpers, sodass Hoch- oder Runterschauen die Drehung nicht kippt."),
                (new[] { "Head", "Body" }, new[] { "Kopf", "Körper" }));
            Stabilized = Bind("Steuerung", "Stabilisierung", false,
                ("Keep level. For those who lose their bearings quickly: you never roll or tip over sideways, head up and feet down, neither by yourself nor by what happens in the game. The right stick turns you left and right around the horizon's up, wherever you look, and tips your view up and down as a mouse does in a shooter (at most 85 degrees). Thrust in every direction stays. Off: you turn freely.",
                    "Horizont halten. Für alle, die schnell die Orientierung verlieren: Du rollst und kippst nie zur Seite, Kopf oben, Beine unten, weder selbst noch durch das Spielgeschehen. Der rechte Stick dreht dich nach links und rechts immer um die Senkrechte des Horizonts, egal wohin du schaust, und neigt deinen Blick nach oben und unten wie die Maus in einem Shooter (höchstens 85 Grad). Schub in alle Richtungen bleibt. Aus: Du drehst dich frei."));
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
            HandGestures = Bind("Steuerung", "Handgesten", true,
                ("Experimental. Hand gestures with a free hand and the grip pressed, nothing to take hold of in reach. Index finger held off the trigger for a moment: the hand points, a fist with the index finger held out, stiff, to push a button or to push yourself gently off a wall. Thumb held off the buttons and the stick for a moment: thumbs up. Needs a controller whose trigger, buttons and stick sense touch; tested only with the Quest 3's. Off: the fist stays a fist.",
                    "Experimentell. Handgesten mit freier Hand und gedrückter Grifftaste, wenn nichts zum Greifen in Reichweite ist. Zeigefinger einen Moment vom Trigger abgehoben: Die Hand zeigt, eine Faust mit ausgestrecktem, starrem Zeigefinger, zum Knopfdrücken oder um dich sanft von einer Wand wegzuschieben. Daumen einen Moment von Tasten und Stick abgehoben: Daumen hoch. Braucht einen Controller, dessen Trigger, Tasten und Stick Berührung erkennen; nur mit denen der Quest 3 getestet. Aus: Die Faust bleibt eine Faust."));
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
            GrappleTargetDisplay = Bind("Steuerung", "ZielanzeigeGreifer", true,
                ("The grapple's crosshair from the flat game, with its distance and its colors for in range, out of range and not hookable, shows where the grapple's laser hits instead of in the middle of the view, as if projected onto the visor. Near targets it lies at their depth, far ones at infinity; at the edge of the HUD it is cut off. Off: hidden while the hand aims, as before.",
                    "Das Zielkreuz des Greifers aus der Flachansicht, mit Entfernung und seinen Farben für in Reichweite, zu weit und nicht greifbar, erscheint dort, wo der Laser des Greifers auftrifft, statt in der Mitte des Blicks, wie aufs Visier projiziert. Bei nahen Zielen liegt es in ihrer Tiefe, bei fernen im Unendlichen; am Rand des HUDs wird es abgeschnitten. Aus: ausgeblendet, solange die Hand zielt, wie bisher."),
                "Needs ZielenMitHand. Depth: ZielanzeigeTiefeNah and ZielanzeigeTiefeFern.");
            TargetDepthNear = Bind("Steuerung", "ZielanzeigeTiefeNah", 5f,
                "Grapple target display (ZielanzeigeGreifer): up to this distance of the laser's point (m) the display lies at the point's depth; beyond it glides to infinity.",
                new AcceptableValueRange<float>(0.5f, 50f));
            TargetDepthFar = Bind("Steuerung", "ZielanzeigeTiefeFern", 10f,
                "Grapple target display (ZielanzeigeGreifer): from this distance of the laser's point (m) on, and when the laser hits nothing, the display lies at infinity.",
                new AcceptableValueRange<float>(1f, 100f));
            Handedness = Bind("Steuerung", "Haendigkeit", VrToolBelt.Handed.Rechts,
                ("Where the tools and the backpack sit on your body. Right-handed: grapple at the right hip, cutter over the right shoulder, detonator at the left hip, backpack over the left shoulder, scanner at the right and flashlight at the left of the helmet. Left-handed: all of it mirrored. The demo charges are behind the lower back either way.",
                    "Wo Werkzeuge und Rucksack am Körper sitzen. Rechtshänder: Greifer an der rechten Hüfte, Cutter über der rechten Schulter, Zünder an der linken Hüfte, Rucksack über der linken Schulter, Scanner rechts und Lampe links am Helm. Linkshänder: alles gespiegelt. Die Sprengsätze sitzen in beiden Fällen hinter dem unteren Rücken."),
                (new[] { "Right-handed", "Left-handed" }, new[] { "Rechtshänder", "Linkshänder" }));

            Diagnostics = Bind("Debug", "Diagnose", false,
                "For finding problems: Tasten/Diagnose (F8, or B and Y together) writes what is drawn around the player into the log and saves screenshots next to it (also on its own 6 s after entering the Hab), load screens are logged frame by frame, and frame times are logged every 30 s.");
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
                "Times the window's size (a window less than 1440 high counts as 1440 high), at most 4096 wide.", Between(1f, 2f));
            HudDistance = Bind("Anzeige", "HudAbstand", 1.5f,
                ("How far in front of your eyes the visor display floats. Change it if reading the display or switching focus between it and the world is uncomfortable.",
                    "Wie weit die Visieranzeige vor den Augen schwebt. Anpassen, wenn das Lesen der Anzeige oder der Blickwechsel zwischen ihr und der Welt unangenehm ist."),
                "In meters.", Between(0.5f, 3f));
            HudBend = Bind("Anzeige", "VisierBiegung", 0.05f,
                ("How much the visor display curves like the helmet glass: the middle stays, the edges and above all the corners round in. 0 is flat.",
                    "Wie stark sich die Visieranzeige wie das Helmglas wölbt: Die Mitte bleibt, die Ränder und vor allem die Ecken runden sich nach innen. 0 ist flach."),
                "0.05 is light, 0.11 clearly bent.", Between(0f, 0.15f));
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
                ("What happens when you stop thrusting. Standard: as in the game, its auto brake slows you to 1 m/s after 3 seconds. Realistic: no auto brake, you keep your speed, and straightening up (left stick pressed in) costs fuel as the maneuvering thrusters do and goes no faster than they could turn you; the brake (Y) is the thrusters' too: no harder than thrusting against your way, for the fuel that takes, so braking takes clearly longer.",
                    "Was passiert, wenn du keinen Schub gibst. Standard: wie im Spiel, seine automatische Bremse verlangsamt dich nach 3 Sekunden auf 1 m/s. Realistisch: keine automatische Bremse, du behältst dein Tempo, und das Aufrichten (linken Stick drücken) kostet Treibstoff wie die Manöverdüsen und geht nicht schneller, als sie dich drehen könnten; auch die Bremse (Y) sind die Düsen: nicht stärker als voller Schub gegen deine Flugrichtung, für den Treibstoff, den das kostet, Bremsen dauert also deutlich länger."),
                (new[] { "Simple", "Standard", "Realistic" }, new[] { "Einfach", "Standard", "Realistisch" }),
                "Einfach is no longer offered: it became Komfort's brake assist (Steuerung/Bremshilfe) with Standard.");
            // Raik, 2026-12-07: the old Simple thrust is brake assist now, a comfort switch of its own.
            BrakeAssist = Bind("Steuerung", "Bremshilfe", ThrustMode.Value == VrFlightComfort.Thrust.Einfach,
                ("As soon as you stop thrusting, the suit brakes you evenly to a stop by itself. Off: what Thrust complexity says.",
                    "Sobald du keinen Schub mehr gibst, bremst dich der Anzug automatisch gleichmäßig bis zum Stillstand ab. Aus: Es gilt die Einstellung der Schubkomplexität."),
                "Brakes as hard as the jetpack thrusts (Y stays the stronger brake), for the fuel thrusting would take; also with the grapple's beam on. Reeling in with the grapple it lets you go up to 15 m/s and brakes again once you let go of the reel. After pushing off with a hand you drift freely for 2 seconds first. Never while a hand holds on.");
            if (ThrustMode.Value == VrFlightComfort.Thrust.Einfach) ThrustMode.Value = VrFlightComfort.Thrust.Standard;
            ShooterAim = Bind("Steuerung", "Bewegungsausrichtung", VrControls.MoveAim.Controller,
                ("With Shooter (stick): which way is forward for the left stick. Controller: where the controller points, tilted up or down it thrusts up or down. Head: where you look, up and down too.",
                    "Mit Shooter (Stick): Wohin vorne für den linken Stick ist. Controller: wohin der Controller zeigt, nach oben oder unten gekippt gibt er Schub nach oben oder unten. Kopf: wohin du schaust, auch nach oben und unten."),
                (new[] { "Controller", "Head" }, new[] { "Controller", "Kopf" }));
            VtolRollWay = Bind("Steuerung", "RollenVtol", VrControls.VtolRoll.Handgelenk,
                ("With VTOL (trigger): what rolls you. Wrist: hold the left trigger and tilt the controller sideways. Left stick: push it left or right, no trigger needed, also with a tool in the left hand; tilting the hand then rolls nothing. No effect with Shooter or Off.",
                    "Mit VTOL (Trigger): Womit du rollst. Handgelenk: Linken Trigger halten und den Controller seitlich kippen. Linker Stick: Nach links oder rechts drücken, ohne Trigger, auch mit Werkzeug in der linken Hand; Kippen der Hand rollt dann nicht. Bei Shooter oder Aus ohne Wirkung."),
                (new[] { "Wrist", "Left stick" }, new[] { "Handgelenk", "Linker Stick" }));
            // Test (Raik, 2026-11-14): whether twisting the arms at a large part turns the body, and from how far.
            ClimbTurning = Bind("Steuerung", "Hangeln", VrClimb.Turning.Einfach,
                ("How the body moves when both hands hold the same large part that moves. Simple: you move along it but never turn or swing round; you stay level as you are. Realistic: twisting your arms against each other turns you round the part as far as its weight lets you, past a dead zone (Climbing turn dead zone); and your body has inertia: your arms move it only with their force (Arm force), and taking hold it glides on a little (Catch force). Hachimaki: as Realistic, and with one hand on a fixed hold your way past it is not stopped but swings you round the hand, your view with it; hold the trigger too and the hand stays as it is, turn it and your body slowly turns after it. With both hands on fixed holds, holding a trigger lets you tip your body by tipping the wrists as well. Not for sensitive stomachs.",
                    "Wie sich der Körper bewegt, wenn beide Hände dasselbe große Teil halten, das sich bewegen kann. Einfach: Du bewegst dich daran entlang, drehst und schwenkst dich aber nie; du bleibst in deiner Ebene. Realistisch: Verdrehst du die Arme gegeneinander, drehst du dich um das Teil, so weit sein Gewicht es zulässt, erst nach einer Totzone (Dead Zone für Hangelrotation); außerdem hat dein Körper Trägheit: Deine Arme bewegen ihn nur mit ihrer Kraft (Armkraft), und beim Zugreifen gleitet er kurz nach (Abfangkraft). Hachimaki: wie Realistisch, und mit einer Hand an einem festen Halt wird dein Schwung daran vorbei nicht abgefangen, sondern schwingt dich um die Hand, die Sicht geht mit; hältst du dazu den Trigger, bleibt die Hand, wie sie ist, und drehst du sie, dreht sich dein Körper langsam hinterher. Mit beiden Händen an festem Halt kippst du den Körper bei gehaltenem Trigger zusätzlich durch Umklappen der Handgelenke. Nichts für empfindliche Mägen."),
                (new[] { "Simple", "Realistic", "Hachimaki" }, new[] { "Einfach", "Realistisch", "Hachimaki" }));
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
                ("The processor's and the furnace's pull reaches the whole shaft, up to its walls: parts beside the game's flow are drawn in and off the walls. Only parts; your own tools only with the option for them. Off: the game's pull, only in the middle of the shaft.",
                    "Der Sog von Processor und Furnace reicht durch den ganzen Schacht bis an die Wände: Teile neben dem Sog des Spiels werden mit eingezogen und von den Wänden gelöst. Nur Teile; deine eigenen Werkzeuge nur mit der Option dafür. Aus: der Sog des Spiels, nur in der Mitte des Schachts."));
            ShaftPullTools = Bind("Steuerung", "SogErfasstWerkzeuge", false,
                ("The processor's and the furnace's pull also takes your tools afloat on their lines (with extended tool physics), anywhere in the shaft, and by the line it draws you in after them: get the tool back or hold on to something. Needs the pull up to the shaft walls. Off: the pull leaves your tools alone.",
                    "Der Sog von Processor und Furnace erfasst auch deine Werkzeuge, die an ihrer Leine schweben (mit erweiterter Werkzeugphysik), überall im Schacht, und zieht dich über die Leine hinterher: Hol das Werkzeug zurück oder halt dich fest. Braucht den Sog bis zur Schachtwand. Aus: Der Sog lässt deine Werkzeuge in Ruhe."));
            GrappleMode = Bind("Steuerung", "GrapplerFunktion", VrGrappleSwing.Mode.Normal,
                ("What the grapple's beam does on things too heavy to pull in. Normal: as in the game. Extended: the beam is a spring. It keeps the length it had when it took hold or when you let go of the reel; fly away from where it holds and it brakes you, stops you and snaps you back, let go at the turning point and you stand still, fly past and you swing around it.",
                    "Was der Strahl des Grapplers an Dingen tut, die zu schwer zum Heranziehen sind. Normal: wie im Spiel. Erweitert: Der Strahl ist eine Feder. Er behält die Länge, die er beim Festmachen oder beim Loslassen der Rolle hatte; fliegst du von seinem Haltepunkt weg, bremst er dich, hält dich an und schnellt dich zurück, lässt du am Umkehrpunkt los, stehst du still, fliegst du vorbei, schwingst du darum herum."),
                (new[] { "Normal", "Extended" }, new[] { "Normal", "Erweitert" }));
            // Experimental (VrBodyTracking). Asked of the runtime only when on at the game's start.
            BodyTracking = Bind("Experimente", "Koerpertracking", false,
                ("Experimental. The suit's body stands as your real body does: it faces where your chest faces while your head turns freely, and it bends forward with you, the hips staying back. Needs the headset's body tracking, handed on to the PC (OpenXR XR_FB_body_tracking). Tested only with a Quest 3 over Virtual Desktop: allow body tracking on the headset and switch on \"Forward tracking data to PC\" in Virtual Desktop (its two sub-switches are not needed). Restart the game after switching this on. Without the data nothing changes.",
                    "Experimentell. Der Körper im Anzug steht wie dein echter Körper: Er zeigt dorthin, wohin deine Brust zeigt, während sich der Kopf frei dreht, und beugt sich mit dir nach vorn, die Hüfte bleibt hinten. Braucht das Körper-Tracking des Headsets, an den PC weitergegeben (OpenXR XR_FB_body_tracking). Nur mit Quest 3 über Virtual Desktop getestet: Körper-Tracking am Headset erlauben und in Virtual Desktop \"Forward tracking data to PC\" einschalten (die beiden Unterschalter braucht es nicht). Nach dem Einschalten das Spiel neu starten. Ohne die Daten ändert sich nichts."));
            // Experimental (Raik, 2026-12-07; LeanRoll, VrControls.RollFromLean).
            BodyTrackingRoll = Bind("Experimente", "KoerpertrackingRollen", false,
                ("Experimental, with body tracking on. Lean sideways more than 8 degrees and the suit rolls that way around its long axis, as tilting the hand with the trigger held does: the further you lean, the faster, full speed at 25 degrees. Not while a hand holds on, not with Keep level. Off: leaning only bends the suit's body.",
                    "Experimentell, mit Bodytracking an. Neigst du dich mehr als 8 Grad zur Seite, rollt der Anzug in diese Richtung um seine Längsachse, wie beim Kippen der Hand mit gehaltenem Trigger: je weiter du dich neigst, desto schneller, volle Geschwindigkeit ab 25 Grad. Nicht, solange eine Hand sich festhält, nicht mit Horizont halten. Aus: Neigen beugt nur den Körper des Anzugs."));
            // Experimental (VrBodyTracking.ArmsWanted, VrHands.Elbow).
            BodyTrackingArms = Bind("Experimente", "KoerpertrackingArme", false,
                ("Experimental, with body tracking on. The suit's elbows bend the way your real elbows do, as the headset's body tracking sees them, instead of a guess from your hands. Your hands stay on the controllers; only the way the elbow points is taken. With the arm straight, and without the data, the guess as before. Off: the guess.",
                    "Experimentell, mit Bodytracking an. Die Ellenbogen des Anzugs zeigen dorthin, wohin deine echten Ellenbogen zeigen, so wie das Körper-Tracking des Headsets sie sieht, statt geschätzt aus deinen Händen. Deine Hände bleiben an den Controllern; übernommen wird nur, wohin der Ellenbogen zeigt. Bei gestrecktem Arm und ohne die Daten wie bisher geschätzt. Aus: geschätzt."));
            ToolPhysics = Bind("Steuerung", "ErweiterteWerkzeugphysik", false,
                ("Extended tool physics. On: the cutter and the grapple bump into things instead of going through them and have weight (Tool weight); let go away from their place on the body they float on a line to the hip, and a demo charge let go floats where it is, until you put them back by hand. Swung or thrust against loose things they knock them aside, harder than a hand: light things fly off, heavier ones get a blow. Off: as in the game, and a tool or a demo charge let go is back at its place on the body.",
                    "Erweiterte Werkzeugphysik. An: Cutter und Grappler stoßen an, statt durch Dinge hindurchzugehen, und haben Gewicht (Werkzeuggewicht); abseits ihres Platzes am Körper losgelassen schweben sie an einer Leine zur Hüfte, und ein losgelassener Sprengsatz schwebt, wo er ist, bis du sie von Hand zurücksteckst. Geschwungen oder gestoßen schlagen sie lose Dinge weg, kräftiger als eine Hand: Leichtes fliegt davon, Schwereres bekommt einen Stoß. Aus: wie im Spiel, und ein losgelassenes Werkzeug oder ein losgelassener Sprengsatz ist wieder an seinem Platz am Körper."));
            BodyPhysics = Bind("Steuerung", "ErweiterteKoerperphysik", false,
                ("Extended body physics. On: your arms push small loose things, your chest has a slim shape of its own down to the hip, so you no longer fit through every hole your head passes, and what you throw pushes your body back as much as it takes along (your body weighs 100 kg, with suit, in everything that pushes or pulls it: throwing, the tool's line, climbing, pushing parts): a tool thrown forward pushes you gently back, and its line catching it pulls you forward again. While a hand holds on to something, the hold takes the push. Off: throwing does not move you, and your body weighs the game's 50 kg.",
                    "Erweiterte Körperphysik. An: Deine Arme stoßen kleine lose Dinge an, dein Oberkörper hat bis zur Hüfte eine eigene schmale Form, sodass du nicht mehr durch jedes Loch passt, durch das dein Kopf passt, und was du wirfst, stößt deinen Körper so weit zurück, wie es Schwung mitnimmt (dein Körper wiegt mit Anzug 100 kg, überall, wo etwas ihn stößt oder zieht: beim Werfen, an der Werkzeugleine, beim Hangeln, beim Teileschieben): Ein nach vorn geworfenes Werkzeug schiebt dich leicht zurück, fängt die Leine es auf, zieht sie dich wieder nach vorn. Hält sich eine Hand irgendwo fest, nimmt der Halt den Stoß auf. Aus: Werfen bewegt dich nicht, und dein Körper wiegt die 50 kg des Spiels."));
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
            // Until 0.33.1 a choice of three; "Game default" left the helmet on the body, a thing hanging over it in
            // VR (Raik, 2026-12-05: "total nonsense"). Now on or off (HelmetShown), which takes its first value from
            // this one; no longer in the options.
            Helmet = Bind("Anzeige", "Helm", VrHelmet.Mode.Kopf,
                ("Replaced by Anzeige/HelmEinblenden and no longer used; kept so an older setting carries over.",
                    "Ersetzt durch Anzeige/HelmEinblenden und nicht mehr benutzt; bleibt, damit eine ältere Einstellung übernommen wird."),
                (new[] { "Follows head", "Hidden", "Game default" }, new[] { "Folgt dem Kopf", "Ausgeblendet", "Spielstandard" }));
            HelmetShown = Bind("Anzeige", "HelmEinblenden", Helmet.Value != VrHelmet.Mode.Aus,
                ("On: the helmet's frame around your view, moving with your head. Off: a clear view without the frame.",
                    "An: der Helmrahmen um dein Sichtfeld, er bewegt sich mit deinem Kopf. Aus: freie Sicht ohne Rahmen."));
            VisorGlassOn = Bind("Anzeige", "HelmglasAn", true,
                ("Shows the glass of your helmet in front of your face, with the helmet frame shown or hidden: a trace of dust that lights up around the sun, the sun's reflection on the glass, and the VR mod's cracks and holes when your suit is damaged. Off: none of it; damage then shows as the game's own cracks.",
                    "Zeigt das Glas deines Helms vor dem Gesicht, mit eingeblendetem oder ausgeblendetem Helmrahmen: ein Hauch Staub, der rund um die Sonne aufleuchtet, der Lichtreflex der Sonne auf dem Glas und die Risse und Löcher der VR-Mod, wenn dein Anzug beschädigt ist. Aus: nichts davon; Schaden erscheint dann als die Risse des Spiels."));
            VisorGlass = Bind("Anzeige", "Helmglas", 0.5f,
                ("How strong the dust and the sun's reflection on the helmet glass are. 0 switches both off; cracks still show.",
                    "Wie stark Staub und Lichtreflex der Sonne auf dem Helmglas sind. 0 schaltet beides aus; Risse bleiben sichtbar."),
                "Strength, from 0 to 1.", Between(0f, 1f));
            GlassCracks = Bind("Anzeige", "Glasschaeden", VrVisorGlass.Cracks.Eigene,
                ("How damage to your suit shows on the helmet glass. VR mod: a crack for every point your suit has lost, and holes in the glass once the suit loses its air; where the glass has a hole there is no dust and no reflection. Game: the game's own cracks, now also with the helmet frame hidden. Both: the two together.",
                    "Wie Schaden an deinem Anzug am Helmglas erscheint. VR-Mod: ein Riss für jeden Punkt, den dein Anzug verloren hat, und Löcher im Glas, sobald der Anzug Luft verliert; wo das Glas ein Loch hat, gibt es keinen Staub und keinen Lichtreflex. Spiel: die Risse des Spiels, jetzt auch bei ausgeblendetem Helmrahmen. Beide: beides zusammen."),
                (new[] { "VR mod", "Game", "Both" }, new[] { "VR-Mod", "Spiel", "Beide" }));
            GlassDistance = Bind("Anzeige", "HelmglasAbstand", 0.12f,
                "How far in front of the head the helmet glass (dust, reflection, cracks) is drawn, in meters. Raik, 2026-12-04: 0.3 was far too far away; 0.08 too close, the eyes cannot hold on to the scratches and cracks there; 0.12.",
                Between(0.05f, 1f));
            GlassTest = Bind("Experimente", "GlasRisseTest", 0,
                "Shows that many cracks on the helmet glass instead of the suit's damage, to look at them without getting hurt: from the fourth on with a hole each, from 7 on the pane shattered with a large hole in the middle. 0: the suit's damage.",
                new AcceptableValueRange<int>(0, 9));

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
            EyeSharingKey = Bind("Tasten", "AugenTeilen", new KeyboardShortcut(KeyCode.F10),
                "Switches Rendering/AugenTeilen on and off.");
            AlternateEyesKey = Bind("Tasten", "AugenAbwechselnd", new KeyboardShortcut(KeyCode.F11),
                "Switches Rendering/AugenAbwechselnd on and off.");
        }

        // A setting without an option row, described in the .cfg only.
        public static ConfigEntry<T> Bind<T>(string section, string key, T value, string description, AcceptableValueBase range = null) =>
            File.Bind(section, key, value, new ConfigDescription(description, range));

        // A setting with an option row: hint in English and German, note for the .cfg only.
        public static ConfigEntry<T> Bind<T>(string section, string key, T value, (string En, string De) hint, string note = null, AcceptableValueBase range = null) =>
            Bind(section, key, value, new Texts { HintEn = hint.En, HintDe = hint.De }, note, range);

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
