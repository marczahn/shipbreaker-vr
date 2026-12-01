using System;
using System.Collections.Generic;
using System.Linq;
using BBI.Unity.Game;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShipbreakerVR
{
    // The VR settings as option rows, shown in their own "VR" tab (VrOptionsTab) or, if that cannot be built, appended to
    // the video options. The rows are copies of real game option rows so that look, selection and mouse handling are right.
    // We intercept the copies' game logic (fixed enums for game options) via Harmony and read/write
    // the BepInEx config instead. Values take effect and are saved immediately.
    internal static class VrOptions
    {
        private abstract class Row
        {
            public string Label;
            // The setting the row shows (none for an action).
            public abstract ConfigEntryBase Setting { get; }
            // What the setting is for and when to change it, shown below the list in the VR tab; it comes with the
            // setting (VrSettings).
            public virtual string Hint => VrSettings.Hint(Setting);
            public abstract string ValueText { get; }
        }

        private class BoolRow : Row
        {
            public ConfigEntry<bool> Entry;
            public override ConfigEntryBase Setting => Entry;
            public override string ValueText => Entry.Value ? L("On", "An") : L("Off", "Aus");
        }

        // A row that runs something when activated, shown as a toggle row without the toggle.
        private class ActionRow : Row
        {
            // A group's heading: in the single list it separates the groups, in the VR options each group has its tab.
            public string Group;
            public Action Run;
            public Func<string> Explained;
            public bool Silent;
            public override ConfigEntryBase Setting => null;
            public override string Hint => Explained();
            public override string ValueText => Silent ? "" : L("Go", "Los");
        }

        // A number setting; the slider's ends are the setting's range.
        private class SliderRow : Row
        {
            public ConfigEntry<float> Entry;
            public string Format;
            // Values snap to multiples of this.
            public float Step = 0.01f;
            public override ConfigEntryBase Setting => Entry;
            public float Min => VrSettings.Range(Entry).Min;
            public float Max => VrSettings.Range(Entry).Max;
            public override string ValueText => Entry.Value.ToString(Format, System.Globalization.CultureInfo.InvariantCulture);
        }

        private class ListRow : Row
        {
            public ConfigEntryBase Entry;
            public Func<int> Get;
            public Action<int> Set;
            public override ConfigEntryBase Setting => Entry;
            public override string ValueText
            {
                get
                {
                    var names = VrSettings.Names(Entry);
                    return names.Length > 0 ? names[Mathf.Clamp(Get(), 0, names.Length - 1)] : Entry.BoxedValue.ToString();
                }
            }
        }

        private static readonly Dictionary<OptionEntry, Row> Rows = new Dictionary<OptionEntry, Row>();

        // The rows show every change of their setting, from the menu or not (a value clamped or pushed along by another
        // one, as with the thrust range and the render resolution). Before, the code that changed a value had to
        // refresh the options itself. The config file goes with the plugin instance on a reload, and the handler with it.
        static VrOptions() => VrSettings.File.SettingChanged += (_, e) => Refresh(e.ChangedSetting);

        // The slider row being dragged: its value only shows as text, so rounding it does not fight the slider.
        private static OptionEntry sliding;

        private static Row[] CreateRows()
        {
            ListRow EnumRow<T>(string label, ConfigEntry<T> entry) where T : Enum
            {
                var values = (T[])Enum.GetValues(typeof(T));
                return new ListRow
                {
                    Label = label,
                    Entry = entry,
                    Get = () => Array.IndexOf(values, entry.Value),
                    Set = i => entry.Value = values[(i % values.Length + values.Length) % values.Length],
                };
            }

            // A heading: a row that does nothing, in capitals. A group's heading is a tab of the VR options; a sub-heading
            // (Raik, 2026-11-28) is a line between the rows of one tab, in bold, skipped by keyboard and gamepad.
            ActionRow Header(string label) => new ActionRow { Label = $"— {label.ToUpperInvariant()} —", Group = label, Run = () => { }, Explained = () => "", Silent = true };
            ActionRow Sub(string label) => new ActionRow { Label = label.ToUpperInvariant(), Run = () => { }, Explained = () => "", Silent = true };

            return new Row[]
            {
                Header(L("Comfort", "Komfort")),
                Sub(L("Turning and flying", "Rotation und Fliegen")),
                new ActionRow
                {
                    Label = L("Center view", "Ansicht zentrieren"), Run = VrCamera.RecenterView,
                    Explained = () => L($"Puts the view and the menus in front of you again, like {VrSettings.CenterKey.Value} or pressing the left stick. Use it after you turned around or moved away from your spot.",
                        $"Richtet Blick und Menüs wieder vor dir aus, wie {VrSettings.CenterKey.Value} oder ein Druck auf den linken Stick. Nutzen, wenn du dich umgedreht oder von deinem Platz entfernt hast."),
                },
                EnumRow(L("Turning", "Drehen"), VrSettings.TurnMode),
                EnumRow(L("Turn around", "Drehen um"), VrSettings.TurnAround),
                new BoolRow { Label = L("Stabilization", "Stabilisierung"), Entry = VrSettings.Stabilized },
                Sub(L("Body and head", "Körper und Kopf")),
                new BoolRow { Label = L("Upright body", "Oberkörper aufrecht"), Entry = VrSettings.UprightBody },
                EnumRow(L("Handedness", "Händigkeit"), VrSettings.Handedness),
                new SliderRow { Label = L("Head height (cm)", "Kopfhöhe (cm)"), Entry = VrSettings.HeadHeight, Format = "0", Step = 1f },
                new SliderRow { Label = L("Head sideways (cm)", "Kopf seitlich (cm)"), Entry = VrSettings.HeadSideways, Format = "0", Step = 1f },
                new SliderRow { Label = L("World scale", "Weltmaßstab"), Entry = VrSettings.WorldScale, Format = "0.00" },
                EnumRow(L("Helmet", "Helm"), VrSettings.Helmet),
                Sub(L("Hands", "Hände")),
                new SliderRow { Label = L("Hand tilt (°)", "Handneigung (°)"), Entry = VrSettings.HandTilt, Format = "0", Step = 1f },
                new SliderRow { Label = L("Hand smoothing", "Handglättung"), Entry = VrSettings.HandSmoothing, Format = "0.0", Step = 0.5f },
                Sub(L("Visor and HUD", "Visier und HUD")),
                new BoolRow { Label = L("HUD and menus in world", "HUD und Menüs im Raum"), Entry = VrSettings.UiInVr },
                EnumRow(L("Visor steadying", "Visierberuhigung"), VrSettings.HudSteadying),
                new SliderRow { Label = L("Visor size", "Visiergröße"), Entry = VrSettings.HudScale, Format = "0.00" },
                new SliderRow { Label = L("Visor distance (m)", "Visierabstand (m)"), Entry = VrSettings.HudDistance, Format = "0.0" },
                new SliderRow { Label = L("Visor height (cm)", "Visierhöhe (cm)"), Entry = VrSettings.HudHeight, Format = "0", Step = 1f },
                Sub(L("Menus and screens", "Menüs und Bildschirme")),
                new SliderRow { Label = L("Menu distance (m)", "Menüabstand (m)"), Entry = VrSettings.MenuDistance, Format = "0.0" },
                new SliderRow { Label = L("Menu width (m)", "Menübreite (m)"), Entry = VrSettings.MenuWidth, Format = "0.0" },
                EnumRow(L("Immersive computer screens", "Immersive Computerscreens"), VrSettings.ImmersiveScreens),
                Header(L("Gameplay", "Gameplay")),
                Sub(L("Tools", "Werkzeuge")),
                new BoolRow { Label = L("Aim with the hand", "Zielen mit der Hand"), Entry = VrSettings.AimWithHand },
                new BoolRow { Label = L("Two tools at once", "Zwei Werkzeuge gleichzeitig"), Entry = VrSettings.TwoTools },
                new SliderRow { Label = L("Tool line length (m)", "Leinenlänge (m)"), Entry = VrSettings.ToolLineLength, Format = "0.0", Step = 0.5f },
                new BoolRow { Label = L("Stow over the shoulder", "Über die Schulter einpacken"), Entry = VrSettings.ShoulderStow },
                new BoolRow { Label = L("Adjust tool grip", "Werkzeuggriff justieren"), Entry = VrToolFit.Adjusting },
                new BoolRow { Label = L("Place tools on the body", "Werkzeugposition anpassen"), Entry = VrToolPlace.Positioning },
                new BoolRow { Label = L("New cutter model", "Neues Cutter-Modell"), Entry = VrSettings.NewCutter },
                EnumRow(L("Demo charge placing", "Sprengsatzplatzierung"), VrSettings.ChargePlacing),
                Sub(L("Climbing and hands", "Hangeln und Hände")),
                new BoolRow { Label = L("Hold on and climb", "Festhalten und Hangeln"), Entry = VrSettings.Climbing },
                EnumRow(L("Climbing", "Hangeln"), VrSettings.ClimbTurning),
                new SliderRow { Label = L("Climbing turn dead zone (cm)", "Dead Zone für Hangelrotation (cm)"), Entry = VrSettings.ClimbTurnDeadzone, Format = "0", Step = 1f },
                Sub(L("Flying", "Fliegen")),
                EnumRow(L("Thrust complexity", "Schubkomplexität"), VrSettings.ThrustMode),
                EnumRow(L("Thrust control type", "Art der Schubsteuerung"), VrSettings.ControlScheme),
                new SliderRow { Label = L("Thrust deadzone (cm)", "Schub-Totzone (cm)"), Entry = VrSettings.ThrustDeadzone, Format = "0", Step = 1f },
                new SliderRow { Label = L("Full thrust at (cm)", "Voller Schub ab (cm)"), Entry = VrSettings.ThrustFull, Format = "0", Step = 1f },
                Sub(L("Station", "Station")),
                new BoolRow { Label = L("Walk in the station", "Frei gehen in der Station"), Entry = VrSettings.FreeWalking },
                Header(L("Physics", "Physik")),
                Sub(L("Extended physics", "Erweiterte Physik")),
                new BoolRow { Label = L("Extended world physics", "Erweiterte Weltphysik"), Entry = VrSettings.BracedPush },
                new BoolRow { Label = L("Extended tool physics", "Erweiterte Werkzeugphysik"), Entry = VrSettings.ToolPhysics },
                new BoolRow { Label = L("Extended body physics", "Erweiterte Körperphysik"), Entry = VrSettings.BodyPhysics },
                new BoolRow { Label = L("Pull up to the shaft walls", "Sog bis zur Schachtwand"), Entry = VrSettings.ShaftPull },
                Sub(L("Forces and weight", "Kräfte und Gewicht")),
                new SliderRow { Label = L("Tool weight (kg)", "Werkzeuggewicht (kg)"), Entry = VrSettings.ToolWeight, Format = "0", Step = 1f },
                new SliderRow { Label = L("Glove brake (N)", "Handschuh-Bremse (N)"), Entry = VrSettings.GloveBrake, Format = "0", Step = 5f },
                new SliderRow { Label = L("Arm force (N)", "Armkraft (N)"), Entry = VrSettings.ArmPull, Format = "0", Step = 10f },
                new SliderRow { Label = L("Catch force (N)", "Abfangkraft (N)"), Entry = VrSettings.CatchForce, Format = "0", Step = 10f },
                Header(L("Graphics", "Grafik")),
                Sub(L("Image", "Bild")),
                new SliderRow { Label = L("Render resolution", "Renderauflösung"), Entry = VrSettings.ResolutionScale, Format = "0.00" },
                new SliderRow { Label = L("Station resolution", "Auflösung Station"), Entry = VrSettings.StationResolution, Format = "0.00" },
                new SliderRow { Label = L("Screen sharpness", "Monitor-Schärfe"), Entry = VrSettings.MonitorSharpness, Format = "0.0", Step = 0.1f },
                EnumRow(L("Anti-aliasing", "Kantenglättung"), VrSettings.AntiAliasing),
                Sub(L("Details", "Details")),
                EnumRow(L("Ambient occlusion", "Umgebungsverdeckung"), VrSettings.AmbientOcclusion),
                EnumRow(L("Body", "Körper"), VrSettings.SuitQuality),
                new BoolRow { Label = L("Debris farther away", "Trümmer weiter sehen"), Entry = VrSettings.DebrisRange },
                new BoolRow { Label = L("Lamp shadows only nearby", "Lampenschatten nur nah"), Entry = VrSettings.NearLampShadows },
                Sub(L("Performance", "Leistung")),
                new BoolRow { Label = L("Share work between eyes", "Augen teilen"), Entry = VrSettings.EyeSharing },
                new BoolRow { Label = L("Alternate eyes", "Augen abwechselnd"), Entry = VrSettings.AlternateEyes },
                new BoolRow { Label = L("Performance display", "Leistungsanzeige"), Entry = VrSettings.PerformanceOverlay },
                // Trailer shoot only (branch claude/dreh-build): every shoot tool that can be switched, in one tab, which
                // the pause menu's "Shoot tools" entry opens at once (VrOptionsMenu), as Raik asked (2026-11-25).
                Header(ShootTools),
                new BoolRow { Label = L("Shoot tools", "Drehwerkzeuge"), Entry = VrSettings.TrailerTools },
                new BoolRow { Label = L("Button list next to the HUD", "Tasten-Legende neben dem HUD"), Entry = VrSettings.TrailerLegend },
                new BoolRow { Label = L("Recording frame", "Aufnahmerahmen"), Entry = VrSettings.TrailerFrame },
                new BoolRow { Label = L("Artificial horizon", "Künstlicher Horizont"), Entry = VrSettings.TrailerHorizon },
                EnumRow(L("Counter eye", "Zähler-Auge"), VrSettings.TrailerCounterEye),
                new BoolRow { Label = L("HUD and lasers in takes", "HUD und Laser in der Aufnahme"), Entry = VrSettings.TrailerHudInTake },
                new BoolRow { Label = L("Spectator camera (window)", "Zuschauerkamera (Fenster)"), Entry = VrSettings.TrailerSpectator },
                EnumRow(L("Spectator camera at", "Zuschauerkamera am"), VrSettings.TrailerSpectatorMode),
                new SliderRow { Label = L("Spectator smoothing (0 = off)", "Zuschauer-Glättung (0 = aus)"), Entry = VrSettings.TrailerSpectatorSmoothing, Format = "0.0", Step = 0.5f },
                new SliderRow { Label = L("Spectator field of view (°)", "Zuschauer-Sichtfeld (°)"), Entry = VrSettings.TrailerSpectatorFov, Format = "0", Step = 5f },
                EnumRow(L("Spectator roll", "Zuschauer-Rollen"), VrSettings.TrailerSpectatorRoll),
                new BoolRow { Label = L("Thirds in the frame", "Drittel-Linien im Rahmen"), Entry = VrSettings.TrailerSpectatorThirds },
                new BoolRow { Label = L("Test tools (script build)", "Testwerkzeuge (Skriptbuild)"), Entry = VrSettings.LocalTools },
                new SliderRow { Label = L("Grapple level (0 = game)", "Grapplerstufe (0 = Spiel)"), Entry = VrSettings.TrailerGrappleLevel, Format = "0", Step = 1f },
                new BoolRow { Label = L("Grapple pull to match", "Zugkraft passend zur Stufe"), Entry = VrSettings.TrailerGrappleStrength },
                new SliderRow { Label = L("Head smoothing", "Kopfglättung"), Entry = VrSettings.TrailerHeadSmoothing, Format = "0", Step = 5f },
                new SliderRow { Label = L("Hand smoothing", "Handglättung"), Entry = VrSettings.TrailerHandSmoothing, Format = "0", Step = 5f },
                new BoolRow { Label = L("Kiosk neutral in takes", "Kiosk im Take neutral"), Entry = VrSettings.TrailerKioskNeutral },
                new BoolRow { Label = L("Kiosk all grey", "Kiosk ganz grau"), Entry = VrSettings.TrailerKioskGrey },
                new ActionRow
                {
                    Label = L("Try the kiosk neutral", "Kiosk neutral probieren"), Run = VrTrailerKiosk.Try,
                    Explained = () => L("Shows the kiosk as in a take, without recording. Again: back as it was.",
                        "Zeigt den Kiosk wie im Take, ohne Aufnahme. Nochmal: wieder wie vorher."),
                },
                new BoolRow { Label = L("Head track in takes", "Kopfspur im Take"), Entry = VrSettings.TrailerHeadTrack },
                new SliderRow { Label = L("Head track marker X", "Kopfspur-Marke X"), Entry = VrSettings.TrailerHeadTrackX, Format = "0.00", Step = 0.01f },
                new SliderRow { Label = L("Head track marker Y", "Kopfspur-Marke Y"), Entry = VrSettings.TrailerHeadTrackY, Format = "0.00", Step = 0.01f },
                new BoolRow { Label = L("Flash as light", "Blitz-Licht"), Entry = VrSettings.TrailerFlashLight },
                new ActionRow
                {
                    Label = L("Try the flash's light", "Blitz-Licht probieren"), Run = VrTrailerFlashLight.Try,
                    Explained = () => L("The flash's light, blinding, glare and rays alone (no Rail Gate), 1 s after the menu closes. Again: called off. Careful: bright.",
                        "Licht, Blendung, Überstrahlen und Strahlen des Blitzes allein (ohne Rail Gate), 1 s nach dem Schließen des Menüs. Nochmal: abgebrochen. Vorsicht: grell."),
                },
                new SliderRow { Label = L("Flash light (x sun)", "Blitz-Licht (x Sonne)"), Entry = VrSettings.TrailerFlashStrength, Format = "0", Step = 1f },
                new SliderRow { Label = L("Flash blinding (EV)", "Blitz-Abdunkeln (EV)"), Entry = VrSettings.TrailerFlashDarken, Format = "0.0", Step = 0.5f },
                new SliderRow { Label = L("Flash glare", "Blitz-Überstrahlen"), Entry = VrSettings.TrailerFlashBloom, Format = "0.0", Step = 0.1f },
                new SliderRow { Label = L("Flash rays", "Blitz-Strahlen"), Entry = VrSettings.TrailerFlashRays, Format = "0.0", Step = 0.1f },
                new SliderRow { Label = L("Flash rays left (°)", "Blitz-Strahlen links (°)"), Entry = VrSettings.TrailerFlashRaysLeft, Format = "0.0", Step = 0.5f },
                new SliderRow { Label = L("Flash rays down (°)", "Blitz-Strahlen runter (°)"), Entry = VrSettings.TrailerFlashRaysDown, Format = "0.0", Step = 0.5f },
                new BoolRow { Label = L("Flash volumetric fog (expensive)", "Blitz-Nebel (teuer)"), Entry = VrSettings.TrailerFlashFog },
                new ActionRow
                {
                    Label = L("Start the ship flyby", "Vorbeiflug starten"), Run = VrTrailerFlyby.StartFromMenu,
                    Explained = () => L($"A background ship flies past with the Polaris's engines and sound, its sound {VrSettings.TrailerFlybyDelay.Value:0} s after this (close the menu meanwhile). Again: called off. Like Ctrl+F8.",
                        $"Ein Hintergrundschiff fliegt mit Triebwerken und Ton der Polaris vorbei, sein Ton {VrSettings.TrailerFlybyDelay.Value:0} s danach (Menü solange schließen). Nochmal: abgebrochen. Wie Strg+F8."),
                },
                EnumRow(L("Flyby ship", "Vorbeiflug-Schiff"), VrSettings.TrailerFlybyShip),
                new SliderRow { Label = L("Mackerel grey (0 = own texture)", "Mackerel-Grau (0 = eigene Textur)"), Entry = VrSettings.TrailerFlybyMackerelGrey, Format = "0.00", Step = 0.05f },
                new SliderRow { Label = L("Mackerel seams (m, 0 = none)", "Mackerel-Fugen (m, 0 = keine)"), Entry = VrSettings.TrailerFlybySeamWidth, Format = "0.00", Step = 0.02f },
                new SliderRow { Label = L("Mackerel seam grey", "Fugen-Grau"), Entry = VrSettings.TrailerFlybySeamGrey, Format = "0.00", Step = 0.05f },
                new BoolRow { Label = L("Mackerel lettering", "Mackerel-Aufschrift"), Entry = VrSettings.TrailerFlybyLettering },
                EnumRow(L("Flyby engines", "Vorbeiflug-Triebwerk"), VrSettings.TrailerFlybyEngine),
                new SliderRow { Label = L("Flyby engine glow", "Triebwerk-Helligkeit"), Entry = VrSettings.TrailerFlybyGlow, Format = "0.0", Step = 0.1f },
                new SliderRow { Label = L("Flyby flame width", "Schweif-Breite"), Entry = VrSettings.TrailerFlybyPlumeSize, Format = "0.0", Step = 0.1f },
                new SliderRow { Label = L("Flyby flame length", "Schweif-Länge"), Entry = VrSettings.TrailerFlybyPlumeLength, Format = "0.0", Step = 0.5f },
                new SliderRow { Label = L("Flyby distance (m)", "Vorbeiflug-Abstand (m)"), Entry = VrSettings.TrailerFlybyDistance, Format = "0", Step = 10f },
                new SliderRow { Label = L("Flyby direction (°)", "Vorbeiflug-Richtung (°)"), Entry = VrSettings.TrailerFlybyBearing, Format = "0", Step = 5f },
                new SliderRow { Label = L("Flyby height (m)", "Vorbeiflug-Höhe (m)"), Entry = VrSettings.TrailerFlybyHeight, Format = "0", Step = 5f },
                new BoolRow { Label = L("Flyby left to right", "Vorbeiflug links nach rechts"), Entry = VrSettings.TrailerFlybyLeftToRight },
                new BoolRow { Label = L("Flyby course set by the yard", "Vorbeiflug-Kurs an der Werft"), Entry = VrSettings.TrailerFlybyCourseYard },
                new SliderRow { Label = L("Flyby course (°, 0 = bay ship's nose)", "Vorbeiflug-Kurs (°, 0 = Nase des Werftschiffs)"), Entry = VrSettings.TrailerFlybyCourse, Format = "0", Step = 5f },
                new SliderRow { Label = L("Flyby climb (°)", "Vorbeiflug-Steigung (°)"), Entry = VrSettings.TrailerFlybyClimb, Format = "0", Step = 1f },
                new SliderRow { Label = L("Flyby path length (m)", "Vorbeiflug-Strecke (m)"), Entry = VrSettings.TrailerFlybyPath, Format = "0", Step = 50f },
                new SliderRow { Label = L("Flyby duration (s)", "Vorbeiflug-Dauer (s)"), Entry = VrSettings.TrailerFlybyDuration, Format = "0", Step = 1f },
                new SliderRow { Label = L("Flyby sound ahead (s)", "Vorbeiflug-Tonvorlauf (s)"), Entry = VrSettings.TrailerFlybySoundLead, Format = "0.0", Step = 0.5f },
                new SliderRow { Label = L("Flyby delay (s)", "Vorbeiflug-Verzögerung (s)"), Entry = VrSettings.TrailerFlybyDelay, Format = "0", Step = 1f },
                new SliderRow { Label = L("Flyby brightness", "Vorbeiflug-Helligkeit"), Entry = VrSettings.TrailerFlybyBrightness, Format = "0.0", Step = 0.1f },
                new ActionRow
                {
                    Label = L("Next ship paint", "Nächste Lackierung"), Run = VrTrailerSkin.Next,
                    Explained = () => L($"The ship in the bay gets the next paint of its family, and every ship of that family after it (now: {Paint()}). Like Ctrl+PageUp.",
                        $"Das Schiff in der Bucht bekommt die nächste Lackierung seiner Familie, ebenso jedes weitere Schiff dieser Familie (jetzt: {Paint()}). Wie Strg+Bild hoch."),
                },
                new ActionRow
                {
                    Label = L("Previous ship paint", "Vorige Lackierung"), Run = VrTrailerSkin.Previous,
                    Explained = () => L($"The previous paint of the family (now: {Paint()}). Like Ctrl+PageDown.", $"Die vorige Lackierung der Familie (jetzt: {Paint()}). Wie Strg+Bild runter."),
                },
                new ActionRow
                {
                    Label = L("Ship's own paint", "Eigene Lackierung"), Run = VrTrailerSkin.Own,
                    Explained = () => L("Every ship keeps its own paint again. Like Ctrl+End.", "Jedes Schiff hat wieder seine eigene Lackierung. Wie Strg+Ende."),
                },
            };
        }

        // The shoot tools' tab (Groups), which the pause menu's "Shoot tools" entry opens.
        public static string ShootTools => L("Shoot tools", "Drehwerkzeuge");

        private static string Paint() => string.IsNullOrEmpty(VrSettings.TrailerSkin?.Value) ? L("the ship's own", "die eigene") : VrSettings.TrailerSkin.Value;

        // Texts follow the game's language: German, otherwise English.
        public static string L(string english, string german) => German ? german : english;

        public static string[] L(string[] english, string[] german) => German ? german : english;

        private static bool German => (LynxGameUserOptions.Language ?? "").StartsWith("de", StringComparison.OrdinalIgnoreCase);

        public static string HintFor(OptionEntry entry) => entry != null && Rows.TryGetValue(entry, out var row) ? row.Hint : null;

        // Fallback when the VR tab cannot be built: append the rows to the video options like before.
        public static void AppendTo(OptionsScreenController screen)
        {
            var entries = screen.GetComponentsInChildren<OptionEntry>(true);
            if (entries.Length == 0) return;
            var parent = entries.Last().transform.parent;
            var (height, added) = AddRows(parent, screen.transform.parent != null ? screen.transform.parent : screen.transform, false);
            GrowContent(parent as RectTransform, height, added);
            if (added > 0) parent.gameObject.AddComponent<VrOptionsNavigation>();
        }

        // The groups' names (Comfort, Gameplay, Graphics), in order: the VR options have a tab for each.
        public static string[] Groups() => CreateRows().OfType<ActionRow>().Where(row => row.Group != null).Select(row => row.Group).ToArray();

        // The rows of one group (by its place in Groups), without its heading; all rows with the headings for -1.
        private static IEnumerable<Row> RowsOf(int group)
        {
            var at = -1;
            foreach (var row in CreateRows())
            {
                if (row is ActionRow action && action.Group != null)
                {
                    at++;
                    if (group >= 0) continue;
                }
                if (group < 0 || at == group) yield return row;
            }
        }

        // Adds a copy of a game option row for each VR setting to parent, of one group (Groups) or all of them (-1). The
        // templates come from all option rows under templateRoot, so every row type is available. Returns the height of
        // the added rows and their number.
        public static (float height, int count) AddRows(Transform parent, Transform templateRoot, bool firstIsTop, int group = -1)
        {
            Prune();
            var all = templateRoot.GetComponentsInChildren<OptionEntry>(true);
            var boolTemplate = PickTemplate<OptionEntryBool>(all);
            var sliderTemplate = PickTemplate<OptionEntrySlider>(all);
            var listTemplate = PickTemplate<OptionEntryList>(all);
            Plugin.Log.LogInfo($"Options '{VrUtil.Path(parent)}': templates from '{templateRoot.name}': toggle {Describe(boolTemplate)}, slider {Describe(sliderTemplate)}, list {Describe(listTemplate)}");

            var addedHeight = 0f;
            var added = 0;
            var topGiven = false;
            foreach (var row in RowsOf(group))
            {
                OptionEntry template = row switch
                {
                    BoolRow _ => boolTemplate,
                    ActionRow _ => boolTemplate,
                    SliderRow _ => sliderTemplate,
                    _ => listTemplate,
                };
                if (template == null) continue;
                // Copy while deactivated so the clone's Awake/OnEnable already find our row.
                var wasActive = template.gameObject.activeSelf;
                template.gameObject.SetActive(false);
                var clone = UnityEngine.Object.Instantiate(template.gameObject, parent, false);
                template.gameObject.SetActive(wasActive);
                clone.name = "ShipbreakerVR " + row.Label;
                var entry = clone.GetComponent<OptionEntry>();
                // Only the list's first row that can be selected resets the scroll position when selected.
                var heading = row is ActionRow { Silent: true };
                Traverse.Create(entry).Field("m_IsTopItem").SetValue(firstIsTop && !heading && !topGiven);
                if (!heading) topGiven = true;
                Rows[entry] = row;
                var name = Traverse.Create(entry).Field("m_OptionNameText").GetValue<TextMeshProUGUI>();
                SetText(name, row.Label);
                if (heading && name != null) name.fontStyle |= FontStyles.Bold;
                clone.SetActive(true);
                addedHeight += ((RectTransform)template.transform).rect.height;
                added++;
            }
            return (addedHeight, added);
        }

        // Puts the VR settings back to their defaults and shows them: those with a row under within (one tab), or all.
        public static void ResetToDefaults(Transform within = null)
        {
            foreach (var setting in Rows.Where(pair => pair.Key != null && (within == null || pair.Key.transform.IsChildOf(within)))
                .Select(pair => pair.Value.Setting).Where(setting => setting != null).Distinct().ToList())
                setting.BoxedValue = setting.DefaultValue;
        }

        // Rows whose options screen was destroyed (a scene change) leave the table, so Refresh and ResetToDefaults
        // only go through the rows that exist. Before, the table grew with every options screen built in a session.
        private static void Prune()
        {
            var gone = Rows.Keys.Where(entry => entry == null).ToList();
            foreach (var entry in gone) Rows.Remove(entry);
        }

        public static bool IsOurs(OptionEntry entry) => entry != null && Rows.ContainsKey(entry);

        // A heading between the rows (a group's in the single list, or a sub-heading): nothing to select there.
        public static bool IsHeading(OptionEntry entry) => entry != null && Rows.TryGetValue(entry, out var row) && row is ActionRow { Silent: true };

        // Unloading: destroys the VR rows still left (those appended to the video options when the tab could not be
        // built; the tab's rows went with its view). Returns how many.
        public static int RemoveRows()
        {
            var count = 0;
            foreach (var entry in Rows.Keys)
            {
                if (entry == null) continue;
                UnityEngine.Object.DestroyImmediate(entry.gameObject);
                count++;
            }
            Rows.Clear();
            return count;
        }

        // The scroll content has a fixed height in the game's prefab, so the extra rows would hang outside the
        // viewport, invisible and not clickable. Grow it by the height of the added rows.
        private static void GrowContent(RectTransform content, float rowsHeight, int rowCount)
        {
            if (content == null || rowsHeight <= 0f) return;
            if (content.GetComponent<ContentSizeFitter>() != null)
            {
                Plugin.Log.LogInfo($"Options content '{content.name}' sizes itself, height {content.rect.height:0}");
                return;
            }
            var layout = content.GetComponent<VerticalLayoutGroup>();
            var extra = rowsHeight + (layout != null ? layout.spacing * rowCount : 0f);
            var before = content.rect.height;
            // With the usual top pivot the content grows downwards; the position keeps the top edge in place.
            content.sizeDelta += new Vector2(0f, extra);
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            Plugin.Log.LogInfo($"Options content '{content.name}' grown from {before:0} to {content.rect.height:0} (pivot {content.pivot}, layout {(layout != null ? "vertical" : "none")})");
        }

        // A row usable in-game (not title-screen only, no restart required).
        private static T PickTemplate<T>(IEnumerable<OptionEntry> entries) where T : OptionEntry
        {
            return entries.OfType<T>().FirstOrDefault(e =>
                !Traverse.Create(e).Field("m_TitleScreenOnly").GetValue<bool>() &&
                !Traverse.Create(e).Field("m_RequiresRestart").GetValue<bool>() &&
                !e.name.StartsWith("ShipbreakerVR"));
        }

        public static void SetText(TextMeshProUGUI text, string value)
        {
            if (text == null) return;
            // Otherwise localized text would overwrite ours again on activation.
            var localized = text.GetComponent<LocalizedTextMeshProUGUI>();
            if (localized != null) localized.ClearLocalizedID(value);
            text.text = value;
        }

        private static bool filling;

        public static bool TryRefresh(OptionEntry entry)
        {
            if (!Rows.TryGetValue(entry, out var row)) return false;
            var t = Traverse.Create(entry);
            switch (row)
            {
                case BoolRow b:
                    SetText(t.Field("m_EnabledDisabledText").GetValue<TextMeshProUGUI>(), row.ValueText);
                    var fill = t.Field("m_ToggleFill").GetValue<Image>();
                    if (fill != null) fill.gameObject.SetActive(b.Entry.Value);
                    break;
                case SliderRow s:
                    var slider = t.Field("m_Slider").GetValue<Slider>();
                    // Setting the range clamps the slider's value and reports it as a change: a setting above the game
                    // slider's own range (0 to 1) came back as the new minimum and was saved (Raik, 2026-11-14: the glove
                    // brake at 100 N instead of 500, full thrust at 5 instead of 10). Changes while filling are not taken.
                    filling = true;
                    try
                    {
                        slider.maxValue = s.Max;
                        slider.minValue = s.Min;
                        // Whole steps (centimeters): the stick moves by exactly one step, without the game's acceleration,
                        // and dragging snaps to whole values.
                        if (s.Step >= 1f)
                        {
                            slider.wholeNumbers = true;
                            t.Field("m_ControllerSliderStep").SetValue(s.Step);
                            t.Field("mSpeed").SetValue(s.Step);
                            t.Field("m_AccelerateWhenHeld").SetValue(false);
                        }
                        slider.SetValueWithoutNotify(Mathf.Clamp(s.Entry.Value, s.Min, s.Max));
                    }
                    finally
                    {
                        filling = false;
                    }
                    SetText(t.Field("m_ValueText").GetValue<TextMeshProUGUI>(), row.ValueText);
                    break;
                case ActionRow _:
                    SetText(t.Field("m_EnabledDisabledText").GetValue<TextMeshProUGUI>(), row.ValueText);
                    var box = t.Field("m_ToggleFill").GetValue<Image>();
                    if (box != null) box.gameObject.SetActive(false);
                    break;
                case ListRow _:
                    SetText(t.Field("m_ListText").GetValue<TextMeshProUGUI>(), row.ValueText);
                    break;
            }
            return true;
        }

        // Shows a changed setting in all rows bound to it.
        private static void Refresh(ConfigEntryBase setting)
        {
            foreach (var pair in Rows)
            {
                if (pair.Key == null || pair.Value.Setting != setting) continue;
                if (pair.Key == sliding) SetText(Traverse.Create(pair.Key).Field("m_ValueText").GetValue<TextMeshProUGUI>(), pair.Value.ValueText);
                else TryRefresh(pair.Key);
            }
        }

        public static bool TryToggle(OptionEntry entry)
        {
            if (!Rows.TryGetValue(entry, out var row)) return false;
            if (row is ActionRow action)
            {
                action.Run();
                return true;
            }
            if (!(row is BoolRow b)) return false;
            b.Entry.Value = !b.Entry.Value;
            return true;
        }

        public static bool TrySlide(OptionEntry entry, float value)
        {
            if (!Rows.TryGetValue(entry, out var row) || !(row is SliderRow s)) return false;
            // The range being set (TryRefresh): not the player's change.
            if (filling) return true;
            sliding = entry;
            try
            {
                s.Entry.Value = Mathf.Round(value / s.Step) * s.Step;
            }
            finally
            {
                sliding = null;
            }
            return true;
        }

        public static bool TryStep(OptionEntry entry, int step)
        {
            if (!Rows.TryGetValue(entry, out var row) || !(row is ListRow l)) return false;
            l.Set(l.Get() + step);
            return true;
        }

        private static string Describe(OptionEntry e) => e == null ? "none" : $"'{e.name}'";

    }

    [HarmonyPatch]
    internal static class OptionRefreshPatch
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(OptionEntryBool), nameof(OptionEntry.RefreshOptionData));
            yield return AccessTools.Method(typeof(OptionEntrySlider), nameof(OptionEntry.RefreshOptionData));
            yield return AccessTools.Method(typeof(OptionEntryList), nameof(OptionEntry.RefreshOptionData));
        }

        private static bool Prefix(OptionEntry __instance) => !VrOptions.TryRefresh(__instance);
    }

    [HarmonyPatch(typeof(OptionEntryBool), "ToggleOption")]
    internal static class OptionToggledPatch
    {
        private static bool Prefix(OptionEntry __instance) => !VrOptions.TryToggle(__instance);
    }

    [HarmonyPatch(typeof(OptionEntrySlider), "SliderValueChanged")]
    internal static class OptionSlidPatch
    {
        private static bool Prefix(OptionEntry __instance, float newValue) => !VrOptions.TrySlide(__instance, newValue);
    }

    [HarmonyPatch(typeof(OptionEntryList), "LeftButtonClicked")]
    internal static class OptionLeftPatch
    {
        private static bool Prefix(OptionEntry __instance) => !VrOptions.TryStep(__instance, -1);
    }

    [HarmonyPatch(typeof(OptionEntryList), "RightButtonClicked")]
    internal static class OptionRightPatch
    {
        private static bool Prefix(OptionEntry __instance) => !VrOptions.TryStep(__instance, 1);
    }
}
