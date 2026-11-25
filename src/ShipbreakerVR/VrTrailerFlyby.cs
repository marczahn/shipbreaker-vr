using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShipbreakerVR
{
    // Trailer shoot only (branch claude/dreh-build), never part of a release: a ship flying past for the trailer's end
    // scene (Raik, 2026-11-25: floating in the bay before a half-dismantled ship, one hears a ship come, a small ship
    // flies past the station with its engines burning, the look follows it a little, fade out).
    // Built at run time from what the bay already has loaded, nothing is shipped:
    // - the ship: one of the background ships of the station's surroundings (PRF_VillageSpaceShips, meshes
    //   SM_BGShip_A/B, SM_BGShips_C/D/E, material M_Village_01), its material copied and brightened (Dreh/VorbeiflugHell);
    // - the engines: the Polaris's thruster (the big ship that docks at the station; Thruster_L, a quad with
    //   M_PolarisThrusters facing back along the ship), copied to the ship's stern as a disc facing back and, so it shows
    //   from the side too, two crossed quads along the ship (Dreh/VorbeiflugFlammeLaenge, 0 for the disc only);
    // - the sound: a Wwise event of the game on the ship (Dreh/VorbeiflugTon, sfx_polaris_undocking by default), started
    //   Dreh/VorbeiflugTonVorlauf seconds before the ship moves.
    // The path is laid out once, from the head when it starts: its nearest point Dreh/VorbeiflugAbstand metres away in
    // the direction Dreh/VorbeiflugRichtung (degrees from where the head looks, to the right; 0 ahead) and
    // Dreh/VorbeiflugHoehe metres above the head; across that line (Dreh/VorbeiflugLinksNachRechts), turned by
    // Dreh/VorbeiflugWinkel degrees towards the player so the stern is not seen straight on; Dreh/VorbeiflugStrecke
    // metres long in Dreh/VorbeiflugDauer seconds. The ship is Dreh/VorbeiflugLaenge metres long.
    // Started from the shoot tools' tab (after Dreh/VorbeiflugVerzoegerung seconds, to close the menu and settle), with
    // Ctrl+F8 (the same delay; again while one flies stops it) or the script build's "flyby". Logged throughout.
    internal static class VrTrailerFlyby
    {
        private static readonly Color Cyan = new Color(0.2f, 1f, 0.95f);

        private static GameObject ship;
        private static uint sound;
        private static float startAt = -1f, soundAt = -1f, moveAt = -1f;
        private static Vector3 from, to;
        private static int flights;

        public static bool Busy => startAt >= 0f || ship != null;

        // From VrFrame every frame.
        public static void Update()
        {
            if (!VrTrailerMark.ToolsOn)
            {
                if (Busy) Stop("Drehwerkzeuge off");
                return;
            }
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
            if (ship != null)
            {
                Object.Destroy(ship);
                Plugin.Log.LogInfo($"Trailer flyby: over ({why})");
            }
            else if (startAt >= 0f) Plugin.Log.LogInfo($"Trailer flyby: called off before it started ({why})");
            ship = null;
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
            var hull = FindShip(out var shipName);
            if (hull == null)
            {
                Plugin.Log.LogWarning("Trailer flyby: no background ship of the station in this scene (PRF_VillageSpaceShips: SM_BGShip_*), nothing flies; only in the bay");
                VrTrailerCounter.Notice("KEIN SCHIFF", new Color(1f, 0.25f, 0.2f), 3f);
                return;
            }
            var thruster = FindThruster();

            // The path, from the head now.
            var head = camera.transform;
            var up = head.parent != null ? head.parent.up : Vector3.up;
            var ahead = Vector3.ProjectOnPlane(head.forward, up);
            if (ahead.sqrMagnitude < 1e-4f) ahead = Vector3.ProjectOnPlane(head.up, up);
            ahead.Normalize();
            var bearing = Setting(VrSettings.TrailerFlybyBearing, 0f);
            var towards = Quaternion.AngleAxis(bearing, up) * ahead;
            var nearest = head.position + towards * Setting(VrSettings.TrailerFlybyDistance, 300f) + up * Setting(VrSettings.TrailerFlybyHeight, 40f);
            var across = Vector3.Cross(up, towards).normalized;
            if (VrSettings.TrailerFlybyLeftToRight != null && !VrSettings.TrailerFlybyLeftToRight.Value) across = -across;
            // Turned towards the player: it comes a little nearer, the nose and the side show, not the stern.
            var direction = Quaternion.AngleAxis(Setting(VrSettings.TrailerFlybyAngle, 20f), up) * across;
            if (Vector3.Dot(direction, towards) > 0f) direction = Quaternion.AngleAxis(-2f * Setting(VrSettings.TrailerFlybyAngle, 20f), up) * across;
            var half = Setting(VrSettings.TrailerFlybyPath, 1200f) * 0.5f;
            from = nearest - direction * half;
            to = nearest + direction * half;

            ship = Build(hull, thruster, direction, up, out var length);
            ship.transform.position = from;
            var lead = Mathf.Max(0f, Setting(VrSettings.TrailerFlybySoundLead, 3f));
            soundAt = Time.time;
            moveAt = Time.time + lead;
            Show(false);
            flights++;
            Plugin.Log.LogInfo($"Trailer flyby {flights}: ship {shipName} {length:0} m long, thruster {(thruster != null ? "copied from the Polaris" : "not found")}; "
                + $"nearest {Vector3.Distance(head.position, nearest):0} m away at {bearing:0}° from the look, {Setting(VrSettings.TrailerFlybyHeight, 40f):0} m up, "
                + $"{half * 2f:0} m in {Setting(VrSettings.TrailerFlybyDuration, 14f):0.0} s, sound {lead:0.0} s before; from {from} to {to}");
        }

        private static void Show(bool on)
        {
            if (ship == null) return;
            foreach (var r in ship.GetComponentsInChildren<Renderer>(true))
                if (r.enabled != on) r.enabled = on;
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
            var letter = VrSettings.TrailerFlybyShip == null ? "A" : VrSettings.TrailerFlybyShip.Value.ToString();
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

        // The Polaris's thruster: a quad with its glowing material.
        private static MeshRenderer FindThruster() =>
            Resources.FindObjectsOfTypeAll<MeshRenderer>()
                .FirstOrDefault(r => r != null && r.name.StartsWith("Thruster_", StringComparison.Ordinal) && r.sharedMaterial != null
                    && r.sharedMaterial.name.StartsWith("M_PolarisThrusters", StringComparison.Ordinal) && r.GetComponent<MeshFilter>()?.sharedMesh != null);

        private static GameObject Build(MeshFilter hull, MeshRenderer thruster, Vector3 direction, Vector3 up, out float length)
        {
            var root = new GameObject("ShipbreakerVR Trailer Flyby");
            var body = new GameObject("Hull");
            body.transform.SetParent(root.transform, false);
            body.layer = hull.gameObject.layer;
            body.AddComponent<MeshFilter>().sharedMesh = hull.sharedMesh;
            var renderer = body.AddComponent<MeshRenderer>();
            var material = new Material(hull.GetComponent<MeshRenderer>().sharedMaterial);
            var bright = Setting(VrSettings.TrailerFlybyBrightness, 1.6f);
            foreach (var property in new[] { "_BaseColor", "_Color" })
                if (material.HasProperty(property))
                {
                    var c = material.GetColor(property);
                    material.SetColor(property, new Color(c.r * bright, c.g * bright, c.b * bright, c.a));
                }
            renderer.sharedMaterial = material;

            // The mesh's long axis is its length; the nose at its + end (Dreh/VorbeiflugNaseVorn), the engines at the other.
            var bounds = hull.sharedMesh.bounds;
            var e = bounds.extents;
            var axis = e.x >= e.y && e.x >= e.z ? 0 : e.y >= e.z ? 1 : 2;
            var along = axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;
            var noseFirst = VrSettings.TrailerFlybyNosePlus == null || VrSettings.TrailerFlybyNosePlus.Value;
            var nose = noseFirst ? along : -along;
            length = Mathf.Max(5f, Setting(VrSettings.TrailerFlybyLength, 90f));
            var scale = length / Mathf.Max(1e-3f, 2f * e[axis]);
            body.transform.localScale = Vector3.one * scale;
            body.transform.localPosition = -(Vector3.Scale(bounds.center, Vector3.one * scale));
            // The hull's up: of the other two axes the one with the smaller extent stands up (a ship is wider than high).
            var sideA = (axis + 1) % 3;
            var sideB = (axis + 2) % 3;
            var upAxis = e[sideA] <= e[sideB] ? sideA : sideB;
            var hullUp = upAxis == 0 ? Vector3.right : upAxis == 1 ? Vector3.up : Vector3.forward;
            // Turn the hull so its nose points along the flight and its up up.
            body.transform.localRotation = Quaternion.Inverse(Quaternion.LookRotation(nose, hullUp));
            body.transform.localPosition = body.transform.localRotation * body.transform.localPosition;
            root.transform.rotation = Quaternion.LookRotation(direction, up);
            Plugin.Log.LogInfo($"Trailer flyby: hull {hull.sharedMesh.name} bounds {bounds.center} ± {e}, long axis {"XYZ"[axis]} (nose at its {(noseFirst ? "+" : "-")} end), up {"XYZ"[upAxis]}, scale {scale:0.0000}");

            if (thruster != null) AddEngines(root, thruster, length, e[upAxis] * scale, e[3 - axis - upAxis] * scale);
            return root;
        }

        // The engines at the stern (the root's -z), at Dreh/VorbeiflugDuesen: "side,height" pairs separated by ";" in
        // halves of the hull's width and height (0,0 the middle of the stern).
        private static void AddEngines(GameObject root, MeshRenderer thruster, float length, float halfHeight, float halfWidth)
        {
            var mesh = thruster.GetComponent<MeshFilter>().sharedMesh;
            var material = thruster.sharedMaterial;
            var size = Mathf.Max(0.5f, Setting(VrSettings.TrailerFlybyPlumeSize, 0.5f) * Mathf.Min(halfHeight, halfWidth) * 2f);
            var plumeLength = Setting(VrSettings.TrailerFlybyPlumeLength, 2f) * size;
            var spots = Spots(VrSettings.TrailerFlybyEngines?.Value);
            foreach (var spot in spots)
            {
                var engine = new GameObject("Engine");
                engine.transform.SetParent(root.transform, false);
                engine.transform.localPosition = new Vector3(spot.x * halfWidth, spot.y * halfHeight, -length * 0.5f);
                // The disc facing back, both ways round.
                Quad(engine, mesh, material, Vector3.zero, Quaternion.identity, new Vector3(size, size, 1f));
                Quad(engine, mesh, material, Vector3.zero, Quaternion.Euler(0f, 180f, 0f), new Vector3(size, size, 1f));
                if (plumeLength <= 0f) continue;
                // Two crossed quads along the flight, behind the disc, so the flame shows from the side.
                var back = new Vector3(0f, 0f, -plumeLength * 0.5f);
                foreach (var roll in new[] { 0f, 90f })
                {
                    Quad(engine, mesh, material, back, Quaternion.Euler(0f, 0f, roll) * Quaternion.Euler(0f, 90f, 0f), new Vector3(plumeLength, size, 1f));
                    Quad(engine, mesh, material, back, Quaternion.Euler(0f, 0f, roll) * Quaternion.Euler(0f, -90f, 0f), new Vector3(plumeLength, size, 1f));
                }
            }
            Plugin.Log.LogInfo($"Trailer flyby: {spots.Count} engines at the stern, flame {size:0.0} m wide, {plumeLength:0.0} m long ({material.name}, mesh {mesh.name})");
        }

        private static void Quad(GameObject parent, Mesh mesh, Material material, Vector3 at, Quaternion turn, Vector3 scale)
        {
            var quad = new GameObject("Flame");
            quad.transform.SetParent(parent.transform, false);
            quad.transform.localPosition = at;
            quad.transform.localRotation = turn;
            quad.transform.localScale = scale;
            quad.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = quad.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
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
