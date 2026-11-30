using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace ShipbreakerVR
{
    // Trailer shoot only (branch claude/dreh-build), never part of a release: a ship flying past for the trailer's end
    // scene (Raik, 2026-11-25: floating in the bay before a half-dismantled ship, one hears a ship come, a small ship
    // flies past the station with its engines burning, the look follows it a little, fade out).
    // Built at run time from what the bay already has loaded, nothing is shipped:
    // - the ship (Dreh/VorbeiflugSchiff): "Werft", the copy of the ship in the bay made at the shift's start
    //   (VrTrailerYardShip; Raik, 2026-11-26: the Station Hopper in its light paint, more important), in its own size;
    //   or A to E, one of the background ships of the station's surroundings (PRF_VillageSpaceShips, meshes
    //   SM_BGShip_A/B, SM_BGShips_C/D/E, material M_Village_01), its material copied and brightened (Dreh/VorbeiflugHell),
    //   Dreh/VorbeiflugLaenge metres long. "Werft" before its copy is ready: background ship A. "Mackerel": the game's
    //   simplified Mackerel of the campaign (Narrative_MackerelShelledOut_NarrativeShip_PREFAB, six meshes
    //   Narrative_Ship_Part1-6, about 30 m, material M_OSCRInsideCrawl), loaded from the game's catalog when chosen
    //   (Raik's second idea, a simple ship model; the bay's background yards PRF_Bay_GenericBackground_V01 have none:
    //   frame, barge, crates and a Jax), in its own size; its material copied in a whitish grey (Raik, 2026-11-26: not
    //   all white; Dreh/VorbeiflugMackerelGrau, 0 for its own texture brightened): the colour texture replaced by white
    //   times that grey, its normal and mask maps kept so its panels still show. Since 2026-11-26 the default ship
    //   (Raik: first only the Mackerel; the yard's copy only if it does not look good enough).
    // - the engines (Dreh/VorbeiflugTriebwerk): "Leuchten", a glow of our own (Raik, 2026-11-26: the Polaris's flame
    //   read as a flat texture, it should be a blue glow): per engine a blue-white core and a soft blue halo turned to the
    //   eye, a flame fading out behind it (three crossed quads with a soft texture made at run time, additive, HDR, so
    //   the game's bloom makes light of it) and one blue point light at the stern; brightness Dreh/VorbeiflugFlammeHell,
    //   width Dreh/VorbeiflugFlammeBreite, length Dreh/VorbeiflugFlammeLaenge. "Polaris": as before, the Polaris's
    //   thruster quad copied (in the game it is only that texture, switched on and off by Polaris_Bay_Anim; its material
    //   M_PolarisThrusters is see-through HDRP/Unlit, blended, without glow).
    // - the sound: a Wwise event of the game on the ship (Dreh/VorbeiflugTon, sfx_polaris_undocking by default), started
    //   Dreh/VorbeiflugTonVorlauf seconds before the ship moves.
    // The path is laid out once, from the head when it starts: its nearest point Dreh/VorbeiflugAbstand metres away in
    // the direction Dreh/VorbeiflugRichtung (degrees from where the head looks, to the right; 0 ahead) and
    // Dreh/VorbeiflugHoehe metres above the head; across that line (Dreh/VorbeiflugLinksNachRechts), turned by
    // Dreh/VorbeiflugWinkel degrees towards the player so the stern is not seen straight on; Dreh/VorbeiflugStrecke
    // metres long in Dreh/VorbeiflugDauer seconds.
    // Its course set by the yard instead (Raik, 2026-11-30: not only where it starts, also which way it flies, e.g. along
    // the yard the way the ship to be taken apart points): with Dreh/VorbeiflugKursWerft the path runs on the course
    // Dreh/VorbeiflugKurs, degrees from the way the bay ship's root points (its nose, as the yard copy's +z), to the
    // right seen from above, through the same middle; without a ship in the bay across the look as before. And
    // Dreh/VorbeiflugSteigung degrees up (down with a minus), in both ways, about the same middle.
    // The course (Raik, 2026-11-26, so he need not look for the ship): a thin light yellow line along the path, only in
    // the counter's eye (VrTrailerCounter.Eye, the one OBS does not record), with a small mark where the ship is; while
    // waiting for it the path from where the head looks now (it is laid out for good when the sound starts).
    // Started from the shoot tools' tab (after Dreh/VorbeiflugVerzoegerung seconds, to close the menu and settle), with
    // Ctrl+F8 (the same delay; again while one flies stops it) or the script build's "flyby". Logged throughout, at the
    // end with the frame times during the flight.
    internal static class VrTrailerFlyby
    {
        private static readonly Color Cyan = new Color(0.2f, 1f, 0.95f);
        private static readonly Color CoreColor = new Color(0.75f, 0.88f, 1f);
        private static readonly Color HaloColor = new Color(0.3f, 0.55f, 1f);
        private static readonly Color PlumeColor = new Color(0.35f, 0.62f, 1f);

        private static GameObject ship, yard;
        private static uint sound;
        private static float startAt = -1f, soundAt = -1f, moveAt = -1f;
        private static Vector3 from, to;
        private static int flights, frames, drawn;
        private static float frameSum, frameMax;
        private static bool shown;
        private static string what = "";
        private static readonly List<Transform> Billboards = new List<Transform>();
        private static Material coreMaterial, haloMaterial, plumeMaterial;
        private static Texture2D glowTexture, plumeTexture;
        private static Mesh quad;
        private static GameObject mackerel;
        private static bool mackerelAsked;
        // The game's decal prefabs for the Mackerel's lettering (company name and logo), loaded with it.
        private static GameObject letteringName, letteringLogo;
        private const string LetteringCompany = "Hudson";
        private static readonly Dictionary<Material, Material> Brightened = new Dictionary<Material, Material>();
        private static Mesh seamMesh;
        private static float seamWidth;

        public static bool Busy => startAt >= 0f || ship != null;

        // From VrFrame every frame.
        public static void Update()
        {
            if (!VrTrailerMark.ToolsOn)
            {
                if (Busy) Stop("Drehwerkzeuge off");
                return;
            }
            VrTrailerYardShip.Update();
            if (!mackerelAsked && VrSettings.TrailerFlybyShip != null && VrSettings.TrailerFlybyShip.Value == VrSettings.FlybyShip.Mackerel) AskMackerel();
            var ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (ctrl && Input.GetKeyDown(KeyCode.F8))
            {
                if (Busy) Stop("Ctrl+F8");
                else Schedule("Ctrl+F8", Delay);
            }
            if (startAt >= 0f && Time.time >= startAt)
            {
                startAt = -1f;
                Launch();
            }
            if (ship == null) return;
            if (sound == 0 && soundAt >= 0f && Time.time >= soundAt) PlaySound();
            var duration = Mathf.Max(1f, Setting(VrSettings.TrailerFlybyDuration, 14f));
            var t = (Time.time - moveAt) / duration;
            Show(t >= 0f);
            ship.transform.position = Vector3.LerpUnclamped(from, to, Mathf.Clamp01(t));
            if (t >= 0f)
            {
                frames++;
                frameSum += Time.unscaledDeltaTime;
                frameMax = Mathf.Max(frameMax, Time.unscaledDeltaTime);
                Glow();
            }
            if (t >= 1f) Stop("flown past");
        }

        private static float Delay => Setting(VrSettings.TrailerFlybyDelay, 10f);

        // From the shoot tools' tab and the script build: the flight after delay seconds.
        internal static void Schedule(string by, float delay)
        {
            if (Busy) Stop(by + ", again");
            startAt = Time.time + Mathf.Max(0f, delay);
            Plugin.Log.LogInfo($"Trailer flyby: {by}, the sound starts in {delay:0.0} s");
            VrTrailerCounter.Notice(delay >= 1f ? $"VORBEIFLUG IN {Mathf.RoundToInt(delay)} S" : "VORBEIFLUG", Cyan, Mathf.Min(4f, Mathf.Max(1.5f, delay)));
        }

        // Like Ctrl+F8: a second press calls it off.
        internal static void StartFromMenu()
        {
            if (Busy) Stop("menu");
            else Schedule("menu", Delay);
        }

        internal static void Stop(string why)
        {
            if (sound != 0)
            {
                AkSoundEngine.StopPlayingID(sound, 1500);
                sound = 0;
            }
            if (yard != null)
            {
                // The yard ship's copy stays, hidden, for the next flight.
                yard.transform.SetParent(null, false);
                yard.SetActive(false);
                yard = null;
            }
            if (ship != null)
            {
                Object.Destroy(ship);
                var average = frames > 0 ? frameSum / frames * 1000f : 0f;
                Plugin.Log.LogInfo($"Trailer flyby: over ({why}); {what}, {drawn} renderers; {frames} frames in flight, on average {average:0.0} ms, at most {frameMax * 1000f:0.0} ms");
            }
            else if (startAt >= 0f) Plugin.Log.LogInfo($"Trailer flyby: called off before it started ({why})");
            ship = null;
            Billboards.Clear();
            startAt = soundAt = moveAt = -1f;
        }

        private static float Setting(BepInEx.Configuration.ConfigEntry<float> entry, float fallback) => entry != null ? entry.Value : fallback;

        private static void Launch()
        {
            var camera = VrCamera.Instance;
            if (camera == null)
            {
                Plugin.Log.LogWarning("Trailer flyby: no VR camera, nothing flies");
                return;
            }
            var wantYard = VrSettings.TrailerFlybyShip != null && VrSettings.TrailerFlybyShip.Value == VrSettings.FlybyShip.Werft;
            var useYard = wantYard && VrTrailerYardShip.Ready;
            var wantMackerel = VrSettings.TrailerFlybyShip != null && VrSettings.TrailerFlybyShip.Value == VrSettings.FlybyShip.Mackerel;
            var useMackerel = wantMackerel && mackerel != null;
            MeshFilter hull = null;
            GameObject mackerelBody = null;
            var shipName = "";
            if (wantMackerel && !useMackerel)
            {
                Plugin.Log.LogInfo("Trailer flyby: the simplified Mackerel is not loaded (yet), background ship A instead");
                VrTrailerCounter.Notice("MACKEREL NICHT GELADEN", new Color(1f, 0.6f, 0.2f), 3f);
            }
            if (!useYard && !useMackerel)
            {
                if (wantYard)
                {
                    Plugin.Log.LogInfo($"Trailer flyby: the yard ship's copy is not ready{(VrTrailerYardShip.Copy != null ? " (still being joined)" : " (made a few seconds after the shift starts, with Dreh/VorbeiflugSchiff = Werft)")}, background ship A instead");
                    VrTrailerCounter.Notice("WERFTSCHIFF NOCH NICHT BEREIT", new Color(1f, 0.6f, 0.2f), 3f);
                }
                hull = FindShip(out shipName);
                if (hull == null)
                {
                    Plugin.Log.LogWarning("Trailer flyby: no background ship of the station in this scene (PRF_VillageSpaceShips: SM_BGShip_*), nothing flies; only in the bay");
                    VrTrailerCounter.Notice("KEIN SCHIFF", new Color(1f, 0.25f, 0.2f), 3f);
                    return;
                }
            }

            // The path, from the head now.
            var head = camera.transform;
            Path(head, out from, out to, out var up, out var nearest, out var direction, out var bearing, out var half);

            var root = new GameObject("ShipbreakerVR Trailer Flyby");
            float length, halfHeight, halfWidth;
            if (useYard)
            {
                yard = VrTrailerYardShip.Copy;
                shipName = $"{VrTrailerYardShip.Name} (the yard's copy)";
                Place(root, yard, VrTrailerYardShip.Bounds, 1f, true, out length, out halfHeight, out halfWidth);
                yard.SetActive(true);
            }
            else if (useMackerel)
            {
                var body = mackerelBody = Mackerel(root, out var mackerelBounds, out var dressed);
                shipName = $"the simplified Mackerel (Narrative_Ship; {dressed})";
                Place(root, body, mackerelBounds, 1f, true, out length, out halfHeight, out halfWidth);
            }
            else
            {
                var body = Hull(root, hull);
                var e = hull.sharedMesh.bounds.extents;
                var longest = Mathf.Max(e.x, Mathf.Max(e.y, e.z));
                var scale = Mathf.Max(5f, Setting(VrSettings.TrailerFlybyLength, 90f)) / Mathf.Max(1e-3f, 2f * longest);
                Place(root, body, hull.sharedMesh.bounds, scale, false, out length, out halfHeight, out halfWidth);
            }
            root.transform.rotation = Quaternion.LookRotation(direction, up);
            var engine = VrSettings.TrailerFlybyEngine == null ? VrSettings.FlybyEngine.Leuchten : VrSettings.TrailerFlybyEngine.Value;
            var spots = EngineSpots(length, halfHeight, halfWidth);
            var size = FlameWidth(halfHeight, halfWidth);
            if (mackerelBody != null)
            {
                // The Mackerel's four engine pods at the stern's sides (Raik, 2026-11-26), their back faces about 3 by
                // 1.7 m, measured in the game's files; the flame as wide as Dreh/VorbeiflugFlammeBreite makes it.
                var placed = mackerelBody.transform;
                spots = MackerelPods.Select(p => placed.localRotation * p + placed.localPosition).ToList();
                size = Mathf.Max(0.5f, Setting(VrSettings.TrailerFlybyPlumeSize, 0.5f) * 3.4f);
            }
            var engines = engine == VrSettings.FlybyEngine.Polaris ? PolarisEngines(root, spots, size) : GlowEngines(root, length, spots, size);
            ship = root;
            ship.transform.position = from;
            var lead = Mathf.Max(0f, Setting(VrSettings.TrailerFlybySoundLead, 3f));
            soundAt = Time.time;
            moveAt = Time.time + lead;
            shown = true;
            Show(false);
            frames = 0;
            frameSum = frameMax = 0f;
            drawn = root.GetComponentsInChildren<Renderer>(true).Length;
            what = $"ship {shipName} {length:0} m long, engines: {engines}";
            flights++;
            Plugin.Log.LogInfo($"Trailer flyby {flights}: {what}, {drawn} renderers; "
                + $"nearest {Vector3.Distance(head.position, nearest):0} m away at {bearing:0}° from the look, {Setting(VrSettings.TrailerFlybyHeight, 40f):0} m up, "
                + $"{(VrSettings.TrailerFlybyCourseYard != null && VrSettings.TrailerFlybyCourseYard.Value ? $"course {Setting(VrSettings.TrailerFlybyCourse, 0f):0}° by the yard ({yardSaid}), " : "")}climb {Setting(VrSettings.TrailerFlybyClimb, 0f):0}°, "
                + $"{half * 2f:0} m in {Setting(VrSettings.TrailerFlybyDuration, 14f):0.0} s, sound {lead:0.0} s before; from {from} to {to}");
        }

        // The path from the head as it looks now: its nearest point, its direction, from and to.
        private static void Path(Transform head, out Vector3 start, out Vector3 end, out Vector3 up, out Vector3 nearest, out Vector3 direction, out float bearing, out float half)
        {
            up = head.parent != null ? head.parent.up : Vector3.up;
            var ahead = Vector3.ProjectOnPlane(head.forward, up);
            if (ahead.sqrMagnitude < 1e-4f) ahead = Vector3.ProjectOnPlane(head.up, up);
            ahead.Normalize();
            bearing = Setting(VrSettings.TrailerFlybyBearing, 0f);
            var towards = Quaternion.AngleAxis(bearing, up) * ahead;
            nearest = head.position + towards * Setting(VrSettings.TrailerFlybyDistance, 300f) + up * Setting(VrSettings.TrailerFlybyHeight, 40f);
            var across = Vector3.Cross(up, towards).normalized;
            if (VrSettings.TrailerFlybyLeftToRight != null && !VrSettings.TrailerFlybyLeftToRight.Value) across = -across;
            // Turned towards the player: it comes a little nearer, the nose and the side show, not the stern.
            direction = Quaternion.AngleAxis(Setting(VrSettings.TrailerFlybyAngle, 20f), up) * across;
            if (Vector3.Dot(direction, towards) > 0f) direction = Quaternion.AngleAxis(-2f * Setting(VrSettings.TrailerFlybyAngle, 20f), up) * across;
            if (VrSettings.TrailerFlybyCourseYard != null && VrSettings.TrailerFlybyCourseYard.Value)
            {
                var yardAhead = YardAhead(up);
                if (yardAhead.HasValue) direction = Quaternion.AngleAxis(Setting(VrSettings.TrailerFlybyCourse, 0f), up) * yardAhead.Value;
            }
            var climb = Mathf.Clamp(Setting(VrSettings.TrailerFlybyClimb, 0f), -89f, 89f) * Mathf.Deg2Rad;
            direction = (Mathf.Cos(climb) * direction + Mathf.Sin(climb) * up).normalized;
            half = Setting(VrSettings.TrailerFlybyPath, 1200f) * 0.5f;
            start = nearest - direction * half;
            end = nearest + direction * half;
        }

        // The way the ship in the bay points, level (its root's forward), looked up once a second; null without one.
        private static Vector3? YardAhead(Vector3 up)
        {
            if (Time.unscaledTime >= yardLookAt)
            {
                yardLookAt = Time.unscaledTime + 1f;
                var ship = VrTrailerSkin.CurrentShip(true);
                var ahead = ship != null ? Vector3.ProjectOnPlane(ship.transform.forward, up) : Vector3.zero;
                yardAhead = ahead.sqrMagnitude > 1e-4f ? ahead.normalized : (Vector3?)null;
                var said = yardAhead.HasValue ? $"along {ship.name} {yardAhead.Value}" : "no ship in the bay, across the look";
                if (said != yardSaid)
                {
                    yardSaid = said;
                    Plugin.Log.LogInfo($"Trailer flyby: course by the yard: {said}");
                }
            }
            return yardAhead;
        }

        private static float yardLookAt;
        private static Vector3? yardAhead;
        private static string yardSaid;

        // From VrUi.Draw with the eye's view and projection set on cmd: the course in the counter's eye.
        public static void DrawCourse(CommandBuffer cmd, int drawnEye)
        {
            if (!VrTrailerMark.ToolsOn || !Busy || drawnEye != VrTrailerCounter.Eye) return;
            var vr = VrCamera.Instance;
            if (vr == null || vr.Camera == null) return;
            var head = vr.Camera.transform;
            Vector3 a = from, b = to;
            if (ship == null) Path(head, out a, out b, out _, out _, out _, out _, out _);
            var eyeAt = head.position;
            CourseVertices.Clear();
            CourseColors.Clear();
            CourseTriangles.Clear();
            // Drawn on a sphere 3 m round the head (at world scale 1), so far points are not clipped; 64 pieces.
            const int pieces = 64;
            var half = CourseRadius * Mathf.Tan(0.06f * Mathf.Deg2Rad);
            var previous = OnSphere(a, eyeAt);
            for (var i = 1; i <= pieces; i++)
            {
                var next = OnSphere(Vector3.Lerp(a, b, i / (float)pieces), eyeAt);
                var side = Vector3.Cross(next - previous, previous).normalized * half;
                CourseQuad(previous - side, previous + side, next + side, next - side, CourseColor);
                previous = next;
            }
            // Where the ship is now (or starts): a small diamond.
            var at = OnSphere(ship != null ? ship.transform.position : a, eyeAt);
            var up = Vector3.ProjectOnPlane(head.up, at).normalized * CourseRadius * Mathf.Tan(0.5f * Mathf.Deg2Rad);
            var right = Vector3.Cross(at.normalized, up);
            CourseQuad(at - up, at - right, at + up, at + right, CourseColor);
            if (courseMesh == null)
            {
                courseMesh = new Mesh { name = "ShipbreakerVR Trailer Flyby Course", hideFlags = HideFlags.HideAndDontSave };
                courseMesh.MarkDynamic();
            }
            courseMesh.Clear();
            courseMesh.SetVertices(CourseVertices);
            courseMesh.SetColors(CourseColors);
            courseMesh.SetTriangles(CourseTriangles, 0);
            courseMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100f);
            if (courseMaterial == null) courseMaterial = VrUtil.OverlayMaterial();
            cmd.DrawMesh(courseMesh, Matrix4x4.TRS(eyeAt, Quaternion.identity, Vector3.one * VrCamera.WorldScale), courseMaterial, 0, 0);
        }

        private const float CourseRadius = 3f;
        private static readonly Color CourseColor = new Color(1f, 0.95f, 0.55f, 0.9f);
        private static readonly List<Vector3> CourseVertices = new List<Vector3>();
        private static readonly List<Color> CourseColors = new List<Color>();
        private static readonly List<int> CourseTriangles = new List<int>();
        private static Mesh courseMesh;
        private static Material courseMaterial;

        private static Vector3 OnSphere(Vector3 point, Vector3 eyeAt)
        {
            var d = point - eyeAt;
            return d.sqrMagnitude < 1e-6f ? Vector3.forward * CourseRadius : d.normalized * CourseRadius;
        }

        private static void CourseQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
        {
            var i = CourseVertices.Count;
            CourseVertices.Add(a);
            CourseVertices.Add(b);
            CourseVertices.Add(c);
            CourseVertices.Add(d);
            for (var k = 0; k < 4; k++) CourseColors.Add(color);
            // Both windings, so the overlay draws whichever way the quad faces.
            foreach (var t in new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 }) CourseTriangles.Add(i + t);
        }

        // Shown only once it moves; the root stays on for the sound.
        private static void Show(bool on)
        {
            if (ship == null || shown == on) return;
            shown = on;
            foreach (Transform child in ship.transform) child.gameObject.SetActive(on);
        }

        private static void PlaySound()
        {
            soundAt = -1f;
            var name = VrSettings.TrailerFlybySound?.Value;
            if (string.IsNullOrWhiteSpace(name)) return;
            try
            {
                if (ship.GetComponent<AkGameObj>() == null) ship.AddComponent<AkGameObj>();
                sound = AkSoundEngine.PostEvent(name.Trim(), ship);
                Plugin.Log.LogInfo($"Trailer flyby: sound '{name}' {(sound != 0 ? $"plays (id {sound})" : "did not start (not loaded here?)")}");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Trailer flyby: sound '{name}' failed: {e.Message}");
            }
        }

        // One of the station's background ships: its mesh and material.
        private static MeshFilter FindShip(out string name)
        {
            var choice = VrSettings.TrailerFlybyShip == null ? VrSettings.FlybyShip.A : VrSettings.TrailerFlybyShip.Value;
            var letter = choice == VrSettings.FlybyShip.Werft || choice == VrSettings.FlybyShip.Mackerel ? "A" : choice.ToString();
            var wanted = new[] { "SM_BGShip_" + letter, "SM_BGShips_" + letter };
            var all = Resources.FindObjectsOfTypeAll<MeshFilter>()
                .Where(f => f != null && f.sharedMesh != null && f.sharedMesh.name.StartsWith("SM_BGShip", StringComparison.OrdinalIgnoreCase)
                    && f.GetComponent<MeshRenderer>() != null && f.GetComponent<MeshRenderer>().sharedMaterial != null)
                .ToList();
            var hit = all.FirstOrDefault(f => wanted.Contains(f.sharedMesh.name)) ?? all.FirstOrDefault();
            name = hit != null ? hit.sharedMesh.name : "";
            if (hit != null && !wanted.Contains(hit.sharedMesh.name))
                Plugin.Log.LogInfo($"Trailer flyby: no {wanted[0]} here, {name} instead (there are: {string.Join(", ", all.Select(f => f.sharedMesh.name).Distinct())})");
            return hit;
        }

        private static GameObject Hull(GameObject root, MeshFilter hull)
        {
            var body = new GameObject("Hull");
            body.transform.SetParent(root.transform, false);
            body.layer = hull.gameObject.layer;
            body.AddComponent<MeshFilter>().sharedMesh = hull.sharedMesh;
            var renderer = body.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Brighter(hull.GetComponent<MeshRenderer>().sharedMaterial);
            return body;
        }

        // A copy of the material, brightened by Dreh/VorbeiflugHell.
        private static Material Brighter(Material source)
        {
            if (source == null) return null;
            var material = new Material(source) { name = source.name + " (flyby)" };
            var bright = Setting(VrSettings.TrailerFlybyBrightness, 1.6f);
            foreach (var property in new[] { "_BaseColor", "_Color" })
                if (material.HasProperty(property))
                {
                    var c = material.GetColor(property);
                    material.SetColor(property, new Color(c.r * bright, c.g * bright, c.b * bright, c.a));
                }
            return material;
        }

        // The Mackerel's whitish grey: white colour texture times Dreh/VorbeiflugMackerelGrau; 0: brightened as it is.
        private static Material Greyed(Material source)
        {
            var grey = Setting(VrSettings.TrailerFlybyMackerelGrey, 0.75f);
            if (grey <= 0f) return Brighter(source);
            var material = new Material(source) { name = source.name + " (flyby grey)" };
            var colour = new Color(grey, grey, Mathf.Min(1f, grey * 1.03f), 1f);
            foreach (var map in new[] { "_BaseColorMap", "_MainTex" })
                if (material.HasProperty(map)) material.SetTexture(map, Texture2D.whiteTexture);
            foreach (var property in new[] { "_BaseColor", "_Color" })
                if (material.HasProperty(property)) material.SetColor(property, colour);
            Plugin.Log.LogInfo($"Trailer flyby: Mackerel material {source.name} ({(source.shader != null ? source.shader.name : "-")}) whitish grey {grey:0.00}");
            return material;
        }

        // The simplified Mackerel from the game's catalog, once, in the background; with it the game's decals for its
        // lettering (Raik, 2026-11-30: the lettering was missing, as no ship in the yard had a company name decal loaded).
        private static void AskMackerel()
        {
            mackerelAsked = true;
            Ask("Narrative_MackerelShelledOut_NarrativeShip_PREFAB.prefab", "the simplified Mackerel", prefab =>
            {
                mackerel = prefab;
                if (prefab != null) Plugin.Log.LogInfo("Trailer flyby: simplified Mackerel loaded: " + Describe(prefab));
            });
            if (VrSettings.TrailerFlybyLettering != null && !VrSettings.TrailerFlybyLettering.Value) return;
            Ask($"PRF_Decal_CompanyNames_{LetteringCompany}.prefab", "the company name decal", prefab => letteringName = prefab);
            Ask($"PRF_Decal_CompanyLogo_{LetteringCompany}.prefab", "the company logo decal", prefab => letteringLogo = prefab);
        }

        // A prefab from the game's catalog by its file name, in the background.
        private static void Ask(string file, string what, Action<GameObject> done)
        {
            try
            {
                foreach (var locator in Addressables.ResourceLocators)
                    foreach (var key in locator.Keys)
                    {
                        if (!locator.Locate(key, typeof(GameObject), out var locations)) continue;
                        foreach (var location in locations)
                        {
                            if (location.InternalId == null || !location.InternalId.EndsWith(file, StringComparison.OrdinalIgnoreCase)) continue;
                            Plugin.Log.LogInfo($"Trailer flyby: loading {what} ({location.InternalId})");
                            Addressables.LoadAssetAsync<GameObject>(location).Completed += handle =>
                            {
                                if (handle.Result == null)
                                    Plugin.Log.LogInfo($"Trailer flyby: {what} did not load ({handle.OperationException?.Message})");
                                done(handle.Result);
                            };
                            return;
                        }
                    }
                Plugin.Log.LogInfo($"Trailer flyby: {file} not in the game's catalog");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Trailer flyby: {what} not loaded ({e.Message})");
            }
        }

        // The material of a decal prefab's projector.
        private static Material DecalMaterial(GameObject prefab)
        {
            if (prefab == null) return null;
            var projector = prefab.GetComponentsInChildren<DecalProjector>(true).FirstOrDefault(d => d.material != null);
            return projector != null ? projector.material : null;
        }

        private static string Describe(GameObject prefab) => string.Join(", ", prefab.GetComponentsInChildren<MeshFilter>(true)
            .Where(f => f.sharedMesh != null)
            .Select(f =>
            {
                var r = f.GetComponent<MeshRenderer>();
                return $"{f.sharedMesh.name} ({f.sharedMesh.vertexCount} v, {(r != null && r.sharedMaterial != null ? r.sharedMaterial.name : "-")})";
            }));

        // The Mackerel's engine pods: the middles of their back faces, in the prefab's axes.
        private static readonly Vector3[] MackerelPods =
        {
            new Vector3(6.74f, 1.78f, -12.1f), new Vector3(6.74f, -1.78f, -12.1f),
            new Vector3(-6.74f, 1.78f, -12.1f), new Vector3(-6.74f, -1.78f, -12.1f),
        };

        // Its meshes under one body, in the prefab's own axes; their bounds in them. With its seams and a company's
        // name and logo on its sides.
        private static GameObject Mackerel(GameObject root, out Bounds bounds, out string dressed)
        {
            var body = new GameObject("Mackerel");
            body.transform.SetParent(root.transform, false);
            bounds = new Bounds();
            var first = true;
            // Made anew each flight, so the grey slider counts.
            foreach (var old in Brightened.Values)
                if (old != null) Object.Destroy(old);
            Brightened.Clear();
            hullMaterial = null;
            var toRoot = mackerel.transform.worldToLocalMatrix;
            foreach (var filter in mackerel.GetComponentsInChildren<MeshFilter>(true))
            {
                var source = filter.GetComponent<MeshRenderer>();
                if (filter.sharedMesh == null || source == null) continue;
                var local = toRoot * filter.transform.localToWorldMatrix;
                var part = new GameObject(filter.sharedMesh.name);
                part.transform.SetParent(body.transform, false);
                part.transform.localPosition = local.GetColumn(3);
                part.transform.localRotation = local.rotation;
                part.transform.localScale = local.lossyScale;
                part.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var renderer = part.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = source.sharedMaterials.Select(m =>
                {
                    if (m == null) return null;
                    if (!Brightened.TryGetValue(m, out var copy) || copy == null) Brightened[m] = copy = Greyed(m);
                    hullMaterial = copy;
                    return copy;
                }).ToArray();
                var b = filter.sharedMesh.bounds;
                for (var i = 0; i < 8; i++)
                {
                    var corner = local.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    if (first) bounds = new Bounds(corner, Vector3.zero);
                    else bounds.Encapsulate(corner);
                    first = false;
                }
            }
            dressed = Seams(body, hullMaterial) + ", " + Lettering(body);
            return body;
        }

        // Fine dark grey lines where its boxy parts meet (VrTrailerMackerelSeams): Dreh/VorbeiflugFugenBreite metres
        // into each face, in the grey Dreh/VorbeiflugFugenGrau, on the hull's material otherwise.
        private static string Seams(GameObject body, Material hull)
        {
            var width = Setting(VrSettings.TrailerFlybySeamWidth, 0.08f);
            if (width <= 0f) return "no seams";
            if (hull == null) return "no seams (no hull material)";
            if (seamMesh == null || !Mathf.Approximately(seamWidth, width))
            {
                if (seamMesh != null) Object.Destroy(seamMesh);
                seamMesh = VrTrailerMackerelSeams.Build(width, 0.03f);
                seamWidth = width;
            }
            var grey = Setting(VrSettings.TrailerFlybySeamGrey, 0.25f);
            var material = new Material(hull) { name = "ShipbreakerVR Trailer Mackerel Seams" };
            foreach (var map in new[] { "_BaseColorMap", "_MainTex" })
                if (material.HasProperty(map)) material.SetTexture(map, Texture2D.whiteTexture);
            foreach (var property in new[] { "_BaseColor", "_Color" })
                if (material.HasProperty(property)) material.SetColor(property, new Color(grey, grey, Mathf.Min(1f, grey * 1.03f), 1f));
            // Destroyed with the hull's copies before the next flight.
            Brightened[material] = material;
            var seams = new GameObject("Seams");
            seams.transform.SetParent(body.transform, false);
            seams.AddComponent<MeshFilter>().sharedMesh = seamMesh;
            var renderer = seams.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return $"{seamMesh.vertexCount / 8} seams {width:0.00} m, grey {grey:0.00}";
        }

        // A company's name on the upper engine pods' outer sides and its logo on the lower ones (Raik: take some of the
        // station ship's textures, a lettering): the game's own decals T_CompanyNames_* / T_CompanyLogos_*, the company
        // whose name decal the ships in the scene use most (the hopper's), else any loaded one. Dreh/VorbeiflugAufschrift.
        private static string Lettering(GameObject body)
        {
            if (VrSettings.TrailerFlybyLettering != null && !VrSettings.TrailerFlybyLettering.Value) return "no lettering";
            const string names = "T_CompanyNames_", logos = "T_CompanyLogos_";
            Material name = null;
            try
            {
                name = Object.FindObjectsOfType<DecalProjector>()
                    .Select(d => d.material)
                    .Where(m => m != null && m.name.StartsWith(names, StringComparison.Ordinal))
                    .GroupBy(m => m.name).OrderByDescending(g => g.Count()).Select(g => g.First()).FirstOrDefault();
            }
            catch (Exception e)
            {
                Plugin.Log.LogInfo($"Trailer flyby: decals in the scene not read ({e.Message})");
            }
            var fromScene = name != null;
            var fromCatalog = false;
            if (name == null)
            {
                name = DecalMaterial(letteringName);
                fromCatalog = name != null;
            }
            if (name == null)
                name = Resources.FindObjectsOfTypeAll<Material>().FirstOrDefault(m => m != null && m.name.StartsWith(names, StringComparison.Ordinal)
                    && m.shader != null && m.shader.name.IndexOf("Decal", StringComparison.OrdinalIgnoreCase) >= 0);
            if (name == null) return $"no company name decal loaded{(letteringName != null ? " (the catalog's has no projector material)" : "")}, no lettering";
            var company = name.name.Substring(names.Length).Replace(" (Instance)", "");
            var logo = fromCatalog ? DecalMaterial(letteringLogo) : null;
            if (logo == null) logo = Resources.FindObjectsOfTypeAll<Material>().FirstOrDefault(m => m != null && m.name == logos + company);
            if (logo == null)
            {
                var texture = Resources.FindObjectsOfTypeAll<Texture2D>().FirstOrDefault(t => t != null && t.name == logos + company);
                if (texture != null)
                {
                    logo = new Material(name) { name = "ShipbreakerVR Trailer " + logos + company };
                    foreach (var map in new[] { "_BaseColorMap", "_MainTex" })
                        if (logo.HasProperty(map)) logo.SetTexture(map, texture);
                    Brightened[logo] = logo;
                }
            }
            foreach (var side in new[] { 1f, -1f })
            {
                // Seen from that side the text runs to the right; the pods' flat outer faces at x = ±8.54 m (z -10.96 to -5.63, each
                // 1.58 m high round y ±1.78), the projector 0.6 m out
                // (its box reaches size.z forward).
                var turn = Quaternion.LookRotation(new Vector3(-side, 0f, 0f), Vector3.up);
                Decal(body, name, new Vector3(side * 9.14f, 1.78f, -8.3f), turn, new Vector3(5.2f, 2.6f, 1.2f));
                if (logo != null) Decal(body, logo, new Vector3(side * 9.14f, -1.78f, -8.3f), turn, new Vector3(2f, 2f, 1.2f));
            }
            var said = $"lettering {company}{(fromScene ? " (from the ships here)" : fromCatalog ? " (the game's decal, loaded with the Mackerel)" : " (loaded, not on a ship here)")}{(logo != null ? " with its logo" : ", no logo")}";
            Plugin.Log.LogInfo("Trailer flyby: Mackerel " + said);
            return said;
        }

        private static void Decal(GameObject body, Material material, Vector3 at, Quaternion turn, Vector3 size)
        {
            var holder = new GameObject("Decal " + material.name);
            holder.SetActive(false);
            holder.transform.SetParent(body.transform, false);
            holder.transform.localPosition = at;
            holder.transform.localRotation = turn;
            var decal = holder.AddComponent<DecalProjector>();
            decal.material = material;
            decal.size = size;
            decal.drawDistance = 3000f;
            holder.SetActive(true);
        }

        // The body under the root, turned so its nose points along the root's +z and its up up, centred, scaled.
        // The long axis of its bounds is its length; the nose at its + end (Dreh/VorbeiflugNaseVorn). Up: for the yard
        // ship its own y (unless that is its length), for a background ship the shorter of the other two (a ship is
        // wider than high).
        private static void Place(GameObject root, GameObject body, Bounds bounds, float scale, bool ownUp, out float length, out float halfHeight, out float halfWidth)
        {
            var e = bounds.extents;
            var axis = e.x >= e.y && e.x >= e.z ? 0 : e.y >= e.z ? 1 : 2;
            var along = axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;
            var noseFirst = VrSettings.TrailerFlybyNosePlus == null || VrSettings.TrailerFlybyNosePlus.Value;
            var nose = noseFirst ? along : -along;
            var sideA = (axis + 1) % 3;
            var sideB = (axis + 2) % 3;
            var upAxis = ownUp && axis != 1 ? 1 : e[sideA] <= e[sideB] ? sideA : sideB;
            var hullUp = upAxis == 0 ? Vector3.right : upAxis == 1 ? Vector3.up : Vector3.forward;
            body.transform.SetParent(root.transform, false);
            body.transform.localScale = Vector3.one * scale;
            body.transform.localRotation = Quaternion.Inverse(Quaternion.LookRotation(nose, hullUp));
            body.transform.localPosition = -(body.transform.localRotation * (bounds.center * scale));
            length = 2f * e[axis] * scale;
            halfHeight = e[upAxis] * scale;
            halfWidth = e[3 - axis - upAxis] * scale;
            Plugin.Log.LogInfo($"Trailer flyby: body {body.name} bounds {bounds.center} ± {e}, long axis {"XYZ"[axis]} (nose at its {(noseFirst ? "+" : "-")} end), up {"XYZ"[upAxis]}, scale {scale:0.0000}");
        }

        private static Material hullMaterial;

        // The engines at the stern (the root's -z), at Dreh/VorbeiflugDuesen: "side,height" pairs separated by ";" in
        // halves of the hull's width and height (0,0 the middle of the stern).
        private static List<Vector3> EngineSpots(float length, float halfHeight, float halfWidth) =>
            Spots(VrSettings.TrailerFlybyEngines?.Value).Select(s => new Vector3(s.x * halfWidth, s.y * halfHeight, -length * 0.5f)).ToList();

        private static float FlameWidth(float halfHeight, float halfWidth) =>
            Mathf.Max(0.5f, Setting(VrSettings.TrailerFlybyPlumeSize, 0.5f) * Mathf.Min(halfHeight, halfWidth) * 2f);

        // As before: the Polaris's thruster quad, a disc facing back and two crossed quads along the ship.
        private static string PolarisEngines(GameObject root, List<Vector3> spots, float size)
        {
            var thruster = Resources.FindObjectsOfTypeAll<MeshRenderer>()
                .FirstOrDefault(r => r != null && r.name.StartsWith("Thruster_", StringComparison.Ordinal) && r.sharedMaterial != null
                    && r.sharedMaterial.name.StartsWith("M_PolarisThrusters", StringComparison.Ordinal) && r.GetComponent<MeshFilter>()?.sharedMesh != null);
            if (thruster == null) return "the Polaris's thruster not found, none";
            var mesh = thruster.GetComponent<MeshFilter>().sharedMesh;
            var material = thruster.sharedMaterial;
            var plumeLength = Setting(VrSettings.TrailerFlybyPlumeLength, 2f) * size;
            foreach (var spot in spots)
            {
                var engine = new GameObject("Engine");
                engine.transform.SetParent(root.transform, false);
                engine.transform.localPosition = spot;
                Quad(engine, mesh, material, Vector3.zero, Quaternion.identity, new Vector3(size, size, 1f));
                Quad(engine, mesh, material, Vector3.zero, Quaternion.Euler(0f, 180f, 0f), new Vector3(size, size, 1f));
                if (plumeLength <= 0f) continue;
                var back = new Vector3(0f, 0f, -plumeLength * 0.5f);
                foreach (var roll in new[] { 0f, 90f })
                {
                    Quad(engine, mesh, material, back, Quaternion.Euler(0f, 0f, roll) * Quaternion.Euler(0f, 90f, 0f), new Vector3(plumeLength, size, 1f));
                    Quad(engine, mesh, material, back, Quaternion.Euler(0f, 0f, roll) * Quaternion.Euler(0f, -90f, 0f), new Vector3(plumeLength, size, 1f));
                }
            }
            return $"{spots.Count} Polaris thrusters, {size:0.0} m wide, {plumeLength:0.0} m long ({material.name})";
        }

        // Our own glow: core and halo turned to the eye, a flame fading out behind, a blue light at the stern.
        private static string GlowEngines(GameObject root, float length, List<Vector3> spots, float size)
        {
            if (!GlowMaterials(out var source)) return "no see-through material for the glow found, none";
            var plumeLength = Setting(VrSettings.TrailerFlybyPlumeLength, 2f) * size;
            foreach (var spot in spots)
            {
                var engine = new GameObject("Engine");
                engine.transform.SetParent(root.transform, false);
                engine.transform.localPosition = spot;
                Billboards.Add(Quad(engine, quad, haloMaterial, Vector3.zero, Quaternion.identity, Vector3.one * size * 3.5f).transform);
                Billboards.Add(Quad(engine, quad, coreMaterial, Vector3.zero, Quaternion.identity, Vector3.one * size * 1.3f).transform);
                if (plumeLength <= 0f) continue;
                // Three planes through the flight's axis, each seen from both sides; u runs from the engine backwards.
                var back = new Vector3(0f, 0f, -plumeLength * 0.5f);
                foreach (var roll in new[] { 0f, 60f, 120f })
                {
                    var turn = Quaternion.Euler(0f, 0f, roll) * Quaternion.Euler(0f, 90f, 0f);
                    Quad(engine, quad, plumeMaterial, back, turn, new Vector3(plumeLength, size, 1f));
                    Quad(engine, quad, plumeMaterial, back, turn * Quaternion.Euler(180f, 0f, 0f), new Vector3(plumeLength, size, 1f));
                }
            }
            var lit = new GameObject("Engine light");
            lit.transform.SetParent(root.transform, false);
            lit.transform.localPosition = new Vector3(0f, 0f, -length * 0.5f - size);
            var light = lit.AddHDLight(HDLightTypeAndShape.Point);
            light.SetColor(HaloColor);
            light.SetIntensity(4000f * Bright, LightUnit.Lumen);
            light.SetRange(Mathf.Max(20f, size * 8f));
            light.EnableShadows(false);
            Glow();
            return $"{spots.Count} glowing, {size:0.0} m wide, flame {plumeLength:0.0} m long, brightness {Bright:0.0} ({source})";
        }

        private static float Bright => Mathf.Max(0f, Setting(VrSettings.TrailerFlybyGlow, 1f));

        // Every frame: core and halo face the eye, the glow flickers a little.
        private static void Glow()
        {
            if (coreMaterial == null) return;
            var view = VrCamera.Instance != null && VrCamera.Instance.Camera != null ? VrCamera.Instance.Camera.transform.position : Vector3.zero;
            foreach (var b in Billboards)
                if (b != null) b.rotation = Quaternion.LookRotation(b.position - view);
            var flicker = 1f + 0.12f * (Mathf.PerlinNoise(Time.time * 7f, 0.3f) - 0.5f);
            var bright = Bright * flicker;
            coreMaterial.SetColor("_UnlitColor", CoreColor * (10f * bright));
            haloMaterial.SetColor("_UnlitColor", HaloColor * (1.5f * bright));
            plumeMaterial.SetColor("_UnlitColor", PlumeColor * (4f * bright));
        }

        private static bool GlowMaterials(out string source)
        {
            source = "";
            if (coreMaterial != null && haloMaterial != null && plumeMaterial != null) return true;
            if (glowTexture == null) glowTexture = Texture("ShipbreakerVR flyby glow", 64, 64, (u, v) =>
            {
                var x = u * 2f - 1f;
                var y = v * 2f - 1f;
                var r = Mathf.Sqrt(x * x + y * y);
                return Mathf.Exp(-r * r / 0.08f) * Mathf.Pow(Mathf.Clamp01(1f - r), 2f);
            });
            if (plumeTexture == null) plumeTexture = Texture("ShipbreakerVR flyby flame", 128, 32, (u, v) =>
            {
                var y = v * 2f - 1f;
                var across = Mathf.Exp(-y * y / (0.10f + 0.25f * u));
                return Mathf.Pow(1f - u, 1.6f) * across * Mathf.Clamp01(u / 0.04f + 0.3f) * Mathf.Clamp01((1f - Mathf.Abs(y)) * 4f);
            });
            if (quad == null) quad = VrTrailerFlashLight.Quad();
            coreMaterial = VrTrailerFlashLight.AdditiveMaterial("ShipbreakerVR flyby core", glowTexture, out source);
            if (coreMaterial == null) return false;
            haloMaterial = new Material(coreMaterial) { name = "ShipbreakerVR flyby halo" };
            plumeMaterial = new Material(coreMaterial) { name = "ShipbreakerVR flyby flame" };
            plumeMaterial.SetTexture("_UnlitColorMap", plumeTexture);
            return true;
        }

        private static Texture2D Texture(string name, int width, int height, Func<float, float, float> value)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false, true) { name = name, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[width * height];
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    var b = (byte)(Mathf.Clamp01(value((x + 0.5f) / width, (y + 0.5f) / height)) * 255f);
                    pixels[y * width + x] = new Color32(b, b, b, b);
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private static GameObject Quad(GameObject parent, Mesh mesh, Material material, Vector3 at, Quaternion turn, Vector3 scale)
        {
            var quadObject = new GameObject("Flame");
            quadObject.transform.SetParent(parent.transform, false);
            quadObject.transform.localPosition = at;
            quadObject.transform.localRotation = turn;
            quadObject.transform.localScale = scale;
            quadObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = quadObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return quadObject;
        }

        internal static List<Vector2> Spots(string text)
        {
            var spots = new List<Vector2>();
            foreach (var part in (text ?? "").Split(';'))
            {
                var xy = part.Split(',');
                if (xy.Length == 2 && float.TryParse(xy[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                    && float.TryParse(xy[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
                    spots.Add(new Vector2(x, y));
            }
            if (spots.Count == 0) spots.Add(Vector2.zero);
            return spots;
        }
    }
}
