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
            // A name that changes with another setting (the turning value's), shown on every refresh; else Label.
            public Func<string> LabelNow;
            // Whether the row can be used now; greyed out and passed over when not (Raik, 2026-12-07).
            public Func<bool> Enabled;
            // Shown anew whenever any setting changes: its value, name or use hangs on others.
            public bool Dynamic;
            public bool Usable => Enabled == null || Enabled();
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
            // The setting, or one picked by another setting (Pick): the turning row is speed or step.
            public ConfigEntry<float> Entry { get => Pick != null ? Pick() : entry; set => entry = value; }
            private ConfigEntry<float> entry;
            public Func<ConfigEntry<float>> Pick;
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

        // A tab's preset (Raik, 2026-12-06/07): the first row of Comfort, Gameplay and Physics sets the rows below it to
        // one of three levels; it shows the level all of them are at, or Custom when one differs. Rows that are a
        // person's own (head height, hand tilt, the turning speed, forces) are not part of it.
        private sealed class Preset
        {
            public string[] NamesEn, NamesDe;
            public string HintEn, HintDe;
            public (ConfigEntryBase Entry, object[] Values)[] Sets;

            public int Matching()
            {
                for (var level = 0; level < NamesEn.Length; level++)
                    if (Sets.All(set => set.Entry == null || Same(set.Entry.BoxedValue, set.Values[level]))) return level;
                return -1;
            }

            public void Apply(int level)
            {
                foreach (var set in Sets)
                    if (set.Entry != null && !Same(set.Entry.BoxedValue, set.Values[level])) set.Entry.BoxedValue = set.Values[level];
                Plugin.Log.LogInfo($"Options: preset {NamesEn[level]} set ({Sets.Length} rows)");
            }

            private static bool Same(object a, object b) => a is float x && b is float y ? Mathf.Abs(x - y) < 1e-3f : Equals(a, b);
        }

        private class PresetRow : ListRow
        {
            public Preset Preset;
            public override ConfigEntryBase Setting => null;
            public override string Hint => L(Preset.HintEn, Preset.HintDe);
            public override string ValueText
            {
                get
                {
                    var level = Preset.Matching();
                    return level < 0 ? L("Custom", "Eigene") : L(Preset.NamesEn, Preset.NamesDe)[level];
                }
            }
        }

        private static (ConfigEntryBase, object[]) S(ConfigEntryBase entry, params object[] values) => (entry, values);

        private static PresetRow PresetOf(Preset preset)
        {
            var count = preset.NamesEn.Length;
            return new PresetRow
            {
                Label = L("Preset", "Preset"), Preset = preset, Dynamic = true,
                Get = preset.Matching,
                // From Custom one step goes to the first level or back to the last.
                Set = i =>
                {
                    var now = preset.Matching();
                    preset.Apply(now < 0 ? (i >= 0 ? 0 : count - 1) : (i % count + count) % count);
                },
            };
        }

        private static Preset ComfortPreset() => new Preset
        {
            NamesEn = new[] { "Gentle", "Standard", "Immersive" }, NamesDe = new[] { "Sanft", "Standard", "Immersiv" },
            HintEn = "Sets the rows below at once. Gentle: for those who get queasy or lose their bearings easily: turning in steps, keep level, brake assist, the edge darkened while moving, a steadier visor, larger screens. Standard: as most VR games. Immersive: everything free, turning around the body. What is yours alone stays as it is (head height, hands, visor and menus, turning speed). Custom: a row differs from all three.",
            HintDe = "Setzt die Zeilen darunter auf einmal. Sanft: für alle, denen schnell übel wird oder die leicht die Orientierung verlieren: Drehen in Schritten, Horizont halten, Bremshilfe, Bewegungsvignette, ruhigeres Visier, große Screens. Standard: wie in den meisten VR-Spielen. Immersiv: alles frei, Drehen um den Körper. Was nur dich betrifft, bleibt, wie es ist (Kopfhöhe, Hände, Visier und Menüs, Drehgeschwindigkeit). Eigene: Eine Zeile weicht von allen dreien ab.",
            Sets = new[]
            {
                S(VrSettings.TurnStyle, VrControls.TurnStyle.Schritte, VrControls.TurnStyle.Stufenlos, VrControls.TurnStyle.Stufenlos),
                S(VrSettings.TurnAround, VrControls.TurnAxis.Kopf, VrControls.TurnAxis.Kopf, VrControls.TurnAxis.Koerper),
                S(VrSettings.Vignette, VrVignette.Strength.Mittel, VrVignette.Strength.Aus, VrVignette.Strength.Aus),
                S(VrSettings.Stabilized, true, false, false),
                S(VrSettings.BrakeAssist, true, false, false),
                S(VrSettings.HelmetShown, true, true, true),
                S(VrSettings.VisorGlassOn, false, true, true),
                S(VrSettings.VisorGlass, 0f, 0.5f, 0.7f),
                S(VrSettings.GlassCracks, VrVisorGlass.Cracks.Spiel, VrVisorGlass.Cracks.Eigene, VrVisorGlass.Cracks.Eigene),
                S(VrSettings.HandSmoothing, 1f, 0f, 0f),
                S(VrSettings.UiInVr, true, true, true),
                S(VrSettings.HudSteadying, VrUi.Steadying.Stark, VrUi.Steadying.Schwach, VrUi.Steadying.Aus),
                S(VrSettings.ImmersiveScreens, VrHab.Screens.Gross, VrHab.Screens.Ein, VrHab.Screens.Ein),
            },
        };

        private static Preset GameplayPreset() => new Preset
        {
            NamesEn = new[] { "Vanilla", "Extended", "Realistic" }, NamesDe = new[] { "Vanilla", "Erweitert", "Realistisch" },
            HintEn = "Sets the rows below at once. Vanilla: close to the game: one tool at a time, tools stay on the body, simple climbing, no walking in the station. Extended: two tools, stowing over the shoulder, realistic climbing, walking in the station. Realistic: a shorter line, charges placed by hand, climbing with the trigger and the wrist (Hachimaki), realistic thrust. Yours alone stays (how you fly, dead zones). Custom: a row differs from all three.",
            HintDe = "Setzt die Zeilen darunter auf einmal. Vanilla: nah am Spiel: ein Werkzeug zur Zeit, Werkzeuge bleiben am Körper, einfaches Hangeln, kein Gehen in der Station. Erweitert: zwei Werkzeuge, Einpacken über die Schulter, realistisches Hangeln, Gehen in der Station. Realistisch: kürzere Leine, Sprengsätze von Hand, Hangeln mit Trigger und Handgelenk (Hachimaki), realistischer Schub. Was nur dich betrifft, bleibt (wie du fliegst, Totzonen). Eigene: Eine Zeile weicht von allen dreien ab.",
            Sets = new[]
            {
                S(VrSettings.AimWithHand, true, true, true),
                S(VrSettings.TwoTools, false, true, true),
                S(VrSettings.ToolLineLength, 5f, 5f, 3f),
                S(VrSettings.ShoulderStow, false, true, true),
                S(VrSettings.ChargePlacing, VrChargeByHand.Placing.Automatisch, VrChargeByHand.Placing.Automatisch, VrChargeByHand.Placing.Manuell),
                S(VrSettings.Climbing, true, true, true),
                S(VrSettings.ClimbTurning, VrClimb.Turning.Einfach, VrClimb.Turning.Realistisch, VrClimb.Turning.Hachimaki),
                S(VrSettings.ThrustMode, VrFlightComfort.Thrust.Standard, VrFlightComfort.Thrust.Standard, VrFlightComfort.Thrust.Realistisch),
                S(VrSettings.FreeWalking, false, true, true),
            },
        };

        private static Preset PhysicsPreset() => new Preset
        {
            NamesEn = new[] { "Vanilla", "Extended", "Realistic" }, NamesDe = new[] { "Vanilla", "Erweitert", "Realistisch" },
            HintEn = "Sets the rows below at once. Vanilla: the game's physics. Extended: pushing heavy parts, tools with weight that bump into things, the pull up to the shaft walls. Realistic: also your body bumps into things, the pull takes loose tools, the grapple's beam is a spring. Forces and the experiments stay as they are. Custom: a row differs from all three.",
            HintDe = "Setzt die Zeilen darunter auf einmal. Vanilla: die Physik des Spiels. Erweitert: schwere Teile schieben, Werkzeuge mit Gewicht, die anstoßen, der Sog bis zur Schachtwand. Realistisch: auch dein Körper stößt an, der Sog erfasst lose Werkzeuge, der Grappler-Strahl ist eine Feder. Kräfte und Experimente bleiben, wie sie sind. Eigene: Eine Zeile weicht von allen dreien ab.",
            Sets = new[]
            {
                S(VrSettings.BracedPush, false, true, true),
                S(VrSettings.ToolPhysics, false, true, true),
                S(VrSettings.BodyPhysics, false, false, true),
                S(VrSettings.ShaftPull, false, true, true),
                S(VrSettings.ShaftPullTools, false, false, true),
                S(VrSettings.GrappleMode, VrGrappleSwing.Mode.Normal, VrGrappleSwing.Mode.Normal, VrGrappleSwing.Mode.Erweitert),
            },
        };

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

            // A list offering only some of its values (Thrust complexity without the old Simple): a step goes to the
            // next one offered that way.
            ListRow SomeOf<T>(string label, ConfigEntry<T> entry, params T[] offered) where T : Enum
            {
                var values = (T[])Enum.GetValues(typeof(T));
                return new ListRow
                {
                    Label = label,
                    Entry = entry,
                    Get = () => Array.IndexOf(values, entry.Value),
                    Set = i =>
                    {
                        var at = Array.IndexOf(offered, entry.Value);
                        var step = i >= Array.IndexOf(values, entry.Value) ? 1 : -1;
                        entry.Value = offered[at < 0 ? 0 : ((at + step) % offered.Length + offered.Length) % offered.Length];
                    },
                };
            }

            // A heading: a row that does nothing, in capitals. A group's heading is a tab of the VR options; a sub-heading
            // (Raik, 2026-11-28) is a line between the rows of one tab, in bold, skipped by keyboard and gamepad.
            ActionRow Header(string label) => new ActionRow { Label = $"— {label.ToUpperInvariant()} —", Group = label, Run = () => { }, Explained = () => "", Silent = true };
            ActionRow Sub(string label) => new ActionRow { Label = label.ToUpperInvariant(), Run = () => { }, Explained = () => "", Silent = true };
            // A row usable only while another setting allows it (greyed out otherwise).
            T With<T>(T row, Func<bool> enabled) where T : Row
            {
                row.Enabled = enabled;
                row.Dynamic = true;
                return row;
            }

            return new Row[]
            {
                Header(L("Comfort", "Komfort")),
                PresetOf(ComfortPreset()),
                Sub(L("Camera control", "Kamerasteuerung")),
                new ActionRow
                {
                    Label = L("Center view", "Ansicht zentrieren"), Run = VrCamera.RecenterView,
                    Explained = () => L($"Puts the view and the menus in front of you again, like {VrSettings.CenterKey.Value} or pressing the left stick. Use it after you turned around or moved away from your spot.",
                        $"Richtet Blick und Menüs wieder vor dir aus, wie {VrSettings.CenterKey.Value} oder ein Druck auf den linken Stick. Nutzen, wenn du dich umgedreht oder von deinem Platz entfernt hast."),
                },
                EnumRow(L("Turning", "Drehen"), VrSettings.TurnStyle),
                new SliderRow
                {
                    Label = L("Turning speed (°/s)", "Drehgeschwindigkeit (°/s)"), Format = "0", Step = 5f, Dynamic = true,
                    Pick = () => VrSettings.TurnStyle.Value == VrControls.TurnStyle.Schritte ? VrSettings.TurnStepDegrees : VrSettings.TurnSpeedDegrees,
                    LabelNow = () => VrSettings.TurnStyle.Value == VrControls.TurnStyle.Schritte ? L("Turn step (°)", "Drehschritt (°)") : L("Turning speed (°/s)", "Drehgeschwindigkeit (°/s)"),
                },
                EnumRow(L("Turn around", "Drehen um"), VrSettings.TurnAround),
                EnumRow(L("Motion vignette", "Bewegungsvignette"), VrSettings.Vignette),
                new BoolRow { Label = L("Keep level", "Horizont halten"), Entry = VrSettings.Stabilized },
                new BoolRow { Label = L("Brake assist", "Bremshilfe"), Entry = VrSettings.BrakeAssist },
                Sub(L("Body and head", "Körper und Kopf")),
                EnumRow(L("Handedness (tools)", "Händigkeit Werkzeuge"), VrSettings.Handedness),
                new SliderRow { Label = L("Head height (cm)", "Kopfhöhe (cm)"), Entry = VrSettings.HeadHeight, Format = "0", Step = 1f },
                new SliderRow { Label = L("Head sideways (cm)", "Kopf seitlich (cm)"), Entry = VrSettings.HeadSideways, Format = "0", Step = 1f },
                new SliderRow { Label = L("World scale", "Weltmaßstab"), Entry = VrSettings.WorldScale, Format = "0.00" },
                new BoolRow { Label = L("Show helmet", "Helm einblenden"), Entry = VrSettings.HelmetShown },
                new BoolRow { Label = L("Helmet glass", "Helmglas"), Entry = VrSettings.VisorGlassOn },
                new SliderRow { Label = L("Glass dust and glare", "Glas: Staub und Lichtreflex"), Entry = VrSettings.VisorGlass, Format = "0.00", Step = 0.05f },
                EnumRow(L("Glass damage", "Glasschäden"), VrSettings.GlassCracks),
                Sub(L("Hands", "Hände")),
                new SliderRow { Label = L("Hand tilt (°)", "Handneigung (°)"), Entry = VrSettings.HandTilt, Format = "0", Step = 1f },
                new SliderRow { Label = L("Hand smoothing", "Handglättung"), Entry = VrSettings.HandSmoothing, Format = "0.0", Step = 0.5f },
                Sub(L("Visor and HUD", "Visier und HUD")),
                new BoolRow { Label = L("HUD and menus in world", "HUD und Menüs im Raum"), Entry = VrSettings.UiInVr },
                EnumRow(L("Visor steadying", "Visierberuhigung"), VrSettings.HudSteadying),
                new SliderRow { Label = L("Visor size", "Visiergröße"), Entry = VrSettings.HudScale, Format = "0.00" },
                new SliderRow { Label = L("Visor distance (m)", "Visierabstand (m)"), Entry = VrSettings.HudDistance, Format = "0.0" },
                new SliderRow { Label = L("Visor curve", "Visierwölbung"), Entry = VrSettings.HudBend, Format = "0.00" },
                new SliderRow { Label = L("Visor height (cm)", "Visierhöhe (cm)"), Entry = VrSettings.HudHeight, Format = "0", Step = 1f },
                Sub(L("Menus and screens", "Menüs und Bildschirme")),
                new SliderRow { Label = L("Menu distance (m)", "Menüabstand (m)"), Entry = VrSettings.MenuDistance, Format = "0.0" },
                new SliderRow { Label = L("Menu width (m)", "Menübreite (m)"), Entry = VrSettings.MenuWidth, Format = "0.0" },
                EnumRow(L("Immersive computer screens", "Immersive Computerscreens"), VrSettings.ImmersiveScreens),
                Header(L("Gameplay", "Gameplay")),
                PresetOf(GameplayPreset()),
                Sub(L("Tools", "Werkzeuge")),
                new BoolRow { Label = L("Aim with the hand", "Zielen mit der Hand"), Entry = VrSettings.AimWithHand },
                new BoolRow { Label = L("Two tools at once", "Zwei Werkzeuge gleichzeitig"), Entry = VrSettings.TwoTools },
                new SliderRow { Label = L("Tool line length (m)", "Leinenlänge (m)"), Entry = VrSettings.ToolLineLength, Format = "0.0", Step = 0.5f },
                new BoolRow { Label = L("Stow over the shoulder", "Über die Schulter einpacken"), Entry = VrSettings.ShoulderStow },
                new BoolRow { Label = L("Adjust tool grip", "Werkzeuggriff justieren"), Entry = VrToolFit.Adjusting },
                new BoolRow { Label = L("Place tools on the body", "Werkzeugposition anpassen"), Entry = VrToolPlace.Positioning },
                EnumRow(L("Demo charge placing", "Sprengsatzplatzierung"), VrSettings.ChargePlacing),
                new BoolRow { Label = L("Target display (grapple)", "Zielanzeige (Greifer)"), Entry = VrSettings.GrappleTargetDisplay },
                Sub(L("Climbing and hands", "Hangeln und Hände")),
                new BoolRow { Label = L("Hold on and climb", "Festhalten und Hangeln"), Entry = VrSettings.Climbing },
                EnumRow(L("Climbing", "Hangeln"), VrSettings.ClimbTurning),
                new SliderRow { Label = L("Climbing turn dead zone (cm)", "Dead Zone für Hangelrotation (cm)"), Entry = VrSettings.ClimbTurnDeadzone, Format = "0", Step = 1f },
                Sub(L("Flying", "Fliegen")),
                SomeOf(L("Thrust complexity", "Schubkomplexität"), VrSettings.ThrustMode, VrFlightComfort.Thrust.Standard, VrFlightComfort.Thrust.Realistisch),
                EnumRow(L("Thrust control type", "Art der Schubsteuerung"), VrSettings.ControlScheme),
                With(EnumRow(L("Movement direction", "Bewegungsausrichtung"), VrSettings.ShooterAim), () => VrSettings.ControlScheme.Value == VrControls.Scheme.Shooter),
                With(EnumRow(L("Rolling (VTOL)", "Rollen (VTOL)"), VrSettings.VtolRollWay), () => VrSettings.ControlScheme.Value == VrControls.Scheme.Vtol),
                new SliderRow { Label = L("Thrust deadzone (cm)", "Schub-Totzone (cm)"), Entry = VrSettings.ThrustDeadzone, Format = "0", Step = 1f },
                new SliderRow { Label = L("Full thrust at (cm)", "Voller Schub ab (cm)"), Entry = VrSettings.ThrustFull, Format = "0", Step = 1f },
                Sub(L("Station", "Station")),
                new BoolRow { Label = L("Walk in the station", "Frei gehen in der Station"), Entry = VrSettings.FreeWalking },
                Header(L("Physics", "Physik")),
                PresetOf(PhysicsPreset()),
                Sub(L("Extended physics", "Erweiterte Physik")),
                new BoolRow { Label = L("Extended world physics", "Erweiterte Weltphysik"), Entry = VrSettings.BracedPush },
                new BoolRow { Label = L("Extended tool physics", "Erweiterte Werkzeugphysik"), Entry = VrSettings.ToolPhysics },
                new BoolRow { Label = L("Extended body physics", "Erweiterte Körperphysik"), Entry = VrSettings.BodyPhysics },
                new BoolRow { Label = L("Pull up to the shaft walls", "Sog bis zur Schachtwand"), Entry = VrSettings.ShaftPull },
                new BoolRow { Label = L("Pull takes loose tools", "Sog erfasst lose Werkzeuge"), Entry = VrSettings.ShaftPullTools },
                EnumRow(L("Grapple function", "Grappler-Funktion"), VrSettings.GrappleMode),
                Sub(L("Forces and weight", "Kräfte und Gewicht")),
                new SliderRow { Label = L("Tool weight (kg)", "Werkzeuggewicht (kg)"), Entry = VrSettings.ToolWeight, Format = "0", Step = 1f },
                new SliderRow { Label = L("Glove brake (N)", "Handschuh-Bremse (N)"), Entry = VrSettings.GloveBrake, Format = "0", Step = 5f },
                new SliderRow { Label = L("Arm force (N)", "Armkraft (N)"), Entry = VrSettings.ArmPull, Format = "0", Step = 10f },
                new SliderRow { Label = L("Catch force (N)", "Abfangkraft (N)"), Entry = VrSettings.CatchForce, Format = "0", Step = 10f },
                Sub(L("Experimental", "Experimentell")),
                new BoolRow { Label = L("Body tracking", "Bodytracking"), Entry = VrSettings.BodyTracking },
                new BoolRow { Label = L("Body tracking: arms", "Bodytracking: Arme"), Entry = VrSettings.BodyTrackingArms },
                new BoolRow { Label = L("Body tracking: lean to roll", "Bodytracking: Neigen rollt"), Entry = VrSettings.BodyTrackingRoll },
                new BoolRow { Label = L("Hand gestures", "Handgesten"), Entry = VrSettings.HandGestures },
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
                new BoolRow { Label = L("New cutter model", "Neues Cutter-Modell"), Entry = VrSettings.NewCutter },
                Sub(L("Performance", "Leistung")),
                new BoolRow { Label = L("Share work between eyes", "Augen teilen"), Entry = VrSettings.EyeSharing },
                new BoolRow { Label = L("Alternate eyes", "Augen abwechselnd"), Entry = VrSettings.AlternateEyes },
                new BoolRow { Label = L("Performance display", "Leistungsanzeige"), Entry = VrSettings.PerformanceOverlay },
            };
        }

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
                if (heading && name != null) Heading(clone.transform, name, row is ActionRow { Group: not null });
                clone.SetActive(true);
                addedHeight += ((RectTransform)template.transform).rect.height;
                added++;
            }
            return (addedHeight, added);
        }

        // A heading reads as a break between the groups (Raik, 2026-12-04): only its name is left, no box beside it
        // (all of the row's parts that do not hold the name go), and its name bold and larger, a group's more than a
        // sub-heading's.
        private const float GroupHeadingScale = 1.3f;
        private const float SubHeadingScale = 1.15f;

        private static void Heading(Transform row, TextMeshProUGUI name, bool group)
        {
            HideAllBut(row, name.transform);
            name.fontStyle |= FontStyles.Bold;
            var scale = group ? GroupHeadingScale : SubHeadingScale;
            if (name.enableAutoSizing)
            {
                name.fontSizeMin *= scale;
                name.fontSizeMax *= scale;
            }
            name.fontSize *= scale;
            Rule((RectTransform)row, name);
        }

        // A yellow bar from just after the heading's name to the row's right end (Raik, 2026-12-04: "to set it apart
        // better"; a thin line first, not seen: laid out when the row was copied, it had no width yet and was never made,
        // so it is now laid out by HeadingRule once the row has its size, and thicker). Outside the row's own layout
        // (LayoutElement.ignoreLayout).
        internal static readonly Color RuleColor = new Color(1f, 0.78f, 0.1f, 1f);
        internal const float RuleThickness = 6f;
        internal const float RuleGap = 16f;
        internal const float RuleMargin = 10f;
        internal static int RuleLogs;

        private static void Rule(RectTransform row, TextMeshProUGUI name)
        {
            var line = new GameObject("ShipbreakerVR Heading Line", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            line.layer = row.gameObject.layer;
            line.GetComponent<LayoutElement>().ignoreLayout = true;
            var rect = (RectTransform)line.transform;
            rect.SetParent(row, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.sizeDelta = Vector2.zero;
            var image = line.GetComponent<Image>();
            image.color = RuleColor;
            image.raycastTarget = false;
            var rule = line.AddComponent<HeadingRule>();
            rule.Row = row;
            rule.Name = name;
        }

        private static void HideAllBut(Transform parent, Transform keep)
        {
            foreach (Transform child in parent)
            {
                if (child == keep) continue;
                if (keep.IsChildOf(child)) HideAllBut(child, keep);
                else child.gameObject.SetActive(false);
            }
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
            if (row.LabelNow != null) SetText(t.Field("m_OptionNameText").GetValue<TextMeshProUGUI>(), row.LabelNow());
            if (row.Enabled != null) Grey(entry, t, row.Usable);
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

        // A row that cannot be used now: not selectable, faded (Raik, 2026-12-07: "greyed out while VTOL is chosen").
        private static void Grey(OptionEntry entry, Traverse t, bool usable)
        {
            var button = t.Field("m_BackgroundButton").GetValue<Component>();
            var selectable = button != null ? button.GetComponent<Selectable>() : null;
            if (selectable != null && selectable.interactable != usable) selectable.interactable = usable;
            var group = entry.GetComponent<CanvasGroup>();
            if (group == null) group = entry.gameObject.AddComponent<CanvasGroup>();
            group.alpha = usable ? 1f : 0.4f;
        }

        // Shows a changed setting in all rows bound to it, and the rows that hang on other settings (presets, the
        // turning value, greyed rows).
        private static void Refresh(ConfigEntryBase setting)
        {
            foreach (var pair in Rows)
            {
                if (pair.Key == null || (pair.Value.Setting != setting && !pair.Value.Dynamic)) continue;
                if (pair.Key == sliding) SetText(Traverse.Create(pair.Key).Field("m_ValueText").GetValue<TextMeshProUGUI>(), pair.Value.ValueText);
                else TryRefresh(pair.Key);
            }
        }

        public static bool TryToggle(OptionEntry entry)
        {
            if (!Rows.TryGetValue(entry, out var row)) return false;
            if (!row.Usable) return true;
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
            if (filling || !row.Usable) return true;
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

        // Raik, 2026-12-06: the body's list (Graphics > Body) went two values on for one press: with two values it
        // seemed to do nothing, with three it sprang from the new body on to none. The log with the steps showed why:
        // building the new suit stops the game for over a second (frame 18929 to 18931: 1.1 s), so the stick still
        // pushed counts as held past the game's first repeat (0.8 s, OptionEntryList.Update) and steps once more, two
        // frames after the press. So a second step of the same row is held back within StepFrames frames as well as
        // within StepGap seconds: a hand does not press twice in a few frames, and the game's repeat of a held stick
        // comes every 0.1 s (9 frames at 90 Hz). Each step and each one held back is logged with its callers.
        private const float StepGap = 0.2f;
        private const int StepFrames = 5;
        private static OptionEntry lastStepped;
        private static float lastStepAt = -1f;
        private static int lastStepFrame = -100;
        private static int stepLogs;

        public static bool TryStep(OptionEntry entry, int step)
        {
            if (!Rows.TryGetValue(entry, out var row) || !(row is ListRow l)) return false;
            if (!row.Usable) return true;
            var now = Time.unscaledTime;
            var held = entry == lastStepped && (now - lastStepAt < StepGap || Time.frameCount - lastStepFrame <= StepFrames);
            if (stepLogs++ < 60)
            {
                var frames = new System.Diagnostics.StackTrace(2, false).GetFrames() ?? new System.Diagnostics.StackFrame[0];
                var callers = string.Join(" < ", frames.Take(3).Select(f => f.GetMethod()).Select(m => m == null ? "?" : m.DeclaringType?.Name + "." + m.Name));
                Plugin.Log.LogInfo($"Options list '{l.Label}': {(held ? "second step held back" : "step")} {step:+0;-0} from '{l.ValueText}' "
                    + $"(frame {Time.frameCount}, {Time.frameCount - lastStepFrame} frames and {now - lastStepAt:0.000} s after the last step, from {callers})");
            }
            if (held) return true;
            lastStepped = entry;
            lastStepAt = now;
            lastStepFrame = Time.frameCount;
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
    // Lays the heading's bar out each frame from the row's and the name's rects as they are then (VrOptions.Rule): from
    // where the name's text ends plus RuleGap to RuleMargin before the row's right edge, at the name's middle height.
    internal class HeadingRule : MonoBehaviour
    {
        public RectTransform Row;
        public TMPro.TextMeshProUGUI Name;
        private readonly Vector3[] corners = new Vector3[4];
        private bool logged;

        private void LateUpdate()
        {
            if (Row == null || Name == null) return;
            var rect = (RectTransform)transform;
            if (Row.rect.width <= 1f)
            {
                rect.sizeDelta = Vector2.zero;
                return;
            }
            Name.rectTransform.GetWorldCorners(corners);
            var left = Row.InverseTransformPoint(corners[0]).x;
            var right = Row.InverseTransformPoint(corners[3]).x;
            var text = Name.preferredWidth;
            var start = (Name.horizontalAlignment == TMPro.HorizontalAlignmentOptions.Center ? (left + right + text) / 2f
                : Name.horizontalAlignment == TMPro.HorizontalAlignmentOptions.Right ? right : left + text) + VrOptions.RuleGap;
            var end = Row.rect.xMax - VrOptions.RuleMargin;
            var middle = Row.InverseTransformPoint((corners[0] + corners[1]) / 2f).y - (0.5f - Row.pivot.y) * Row.rect.height;
            rect.anchoredPosition = new Vector2(start - Row.rect.xMin, middle);
            rect.sizeDelta = new Vector2(Mathf.Max(end - start, 0f), VrOptions.RuleThickness);
            if (logged || VrOptions.RuleLogs >= 3) return;
            logged = true;
            VrOptions.RuleLogs++;
            Plugin.Log.LogInfo($"Options: heading '{Name.text}' ruled from {start:0} to {end:0} (row {Row.rect.xMin:0}..{Row.rect.xMax:0}, text {text:0} wide, {Name.horizontalAlignment})");
        }
    }
}
