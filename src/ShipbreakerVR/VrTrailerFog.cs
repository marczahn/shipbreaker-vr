using BBI.Unity.Game;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using HdFog = UnityEngine.Rendering.HighDefinition.Fog;

namespace ShipbreakerVR
{
    // For trailer recordings (VrTestScript, fog): black fog that swallows the view, as the end of a take where the player
    // goes into the ship and into the dark (Raik, 2026-11-23). HDRP's plain distance fog, not the volumetric one, so it
    // costs next to nothing: a global volume of ours sets it to a constant black colour, and its mean free path (the
    // distance at which 63 % of what lies behind is gone) decides how far one still sees.
    //
    //   fog ship [NEAR] [DEPTH] [BLACK]  waits for the player to enter a room of the ship (the game's room tracking:
    //                             the airlock is a room too); from there the fog thickens with the distance the head has
    //                             come from where it entered, down to NEAR meters (default 1.5, HDRP's least is 1) after
    //                             DEPTH meters (default 3). It never thins again. Then the whole view, HUD included, fades
    //                             to black over BLACK seconds (default 1.5; 0: no fade, the fog alone). Logs "Trailer fog:
    //                             dark" once it is as dark as it gets
    //   fog on [NEAR]             the fog at once, wherever the player is (to look at it)
    //   fog off                   no fog
    //   fog info                  logs the game's fog and the player's room
    // The fog ends with the script.
    internal static class VrTrailerFog
    {
        private const float Clear = 300f;
        private static GameObject holder;
        private static VolumeProfile profile;
        private static HdFog fog;
        private static bool waitForRoom;
        private static bool inside;
        private static bool darkLogged;
        private static Vector3 entry;
        private static float reached;
        private static float near = 1.5f;
        private static float depth = 3f;
        private static float blackSeconds = 1.5f;
        private static float blackStart = -1f;

        // Black over the whole view (0 to 1), drawn by VrUi.DrawFade.
        public static float Blackout { get; private set; }
        private static Entity lastRoom;
        private static World queryWorld;
        // The VR camera's frame setting for fog (atmospheric scattering), as it was before ours (VrCamera copies the game
        // camera's settings, and those may leave fog out).
        private static HDAdditionalCameraData forcedOn;
        private static bool hadCustom, hadOverride, hadEnabled;
        private static EntityQuery playerQuery;

        public static void Ship(float nearMeters, float depthMeters, float black)
        {
            Remove();
            near = Mathf.Max(1f, nearMeters);
            depth = Mathf.Max(0.1f, depthMeters);
            blackSeconds = Mathf.Max(0f, black);
            waitForRoom = true;
            lastRoom = Room(out _);
            Plugin.Log.LogInfo($"Trailer fog: waiting for the player to enter the ship (now {Describe(lastRoom)}), black at {near:0.0} m after {depth:0.0} m inside");
        }

        public static void On(float nearMeters)
        {
            Remove();
            near = Mathf.Max(1f, nearMeters);
            Make();
            fog.meanFreePath.value = near;
            Plugin.Log.LogInfo($"Trailer fog: on, {near:0.0} m");
        }

        public static void Info()
        {
            var stack = VolumeManager.instance != null ? VolumeManager.instance.stack : null;
            var game = stack != null ? stack.GetComponent<HdFog>() : null;
            var room = Room(out var airlock);
            Plugin.Log.LogInfo(game == null ? "Trailer fog: no fog in the volume stack"
                : $"Trailer fog: camera fog {CameraFog()}; the game's fog {(game.enabled.value ? "on" : "off")}, mean free path {game.meanFreePath.value:0} m, colour mode {game.colorMode.value}, volumetric {game.enableVolumetricFog.value}, max distance {game.maxFogDistance.value:0} m; player in {Describe(room)}{(airlock ? " (airlock)" : "")}; ours {(holder != null ? $"{fog.meanFreePath.value:0.0} m" : "off")}");
        }

        // Every frame while a script runs.
        public static void Update()
        {
            if (holder != null) ForceCameraFog();
            if (!waitForRoom) return;
            var room = Room(out var airlock);
            if (room != lastRoom)
            {
                Plugin.Log.LogInfo($"Trailer fog: player from {Describe(lastRoom)} into {Describe(room)}{(airlock ? " (airlock)" : "")}");
                lastRoom = room;
            }
            var head = Head();
            if (!inside)
            {
                if (room == Entity.Null) return;
                inside = true;
                entry = head;
                reached = 0f;
                Make();
                Plugin.Log.LogInfo($"Trailer fog: the player is in the ship, the fog begins at {entry}");
            }
            reached = Mathf.Max(reached, Vector3.Distance(head, entry));
            var t = Mathf.Clamp01(reached / depth);
            // From clear to black evenly to the eye: the mean free path shrinks geometrically, not linearly.
            fog.meanFreePath.value = Mathf.Exp(Mathf.Lerp(Mathf.Log(Clear), Mathf.Log(near), Smooth(t)));
            if (t < 1f) return;
            if (blackStart < 0f) blackStart = Time.unscaledTime;
            Blackout = blackSeconds > 0f ? Mathf.Clamp01((Time.unscaledTime - blackStart) / blackSeconds) : 0f;
            if ((blackSeconds <= 0f || Blackout >= 1f) && !darkLogged)
            {
                darkLogged = true;
                Plugin.Log.LogInfo($"Trailer fog: dark ({near:0.0} m{(blackSeconds > 0f ? ", then black" : "")}) after {reached:0.0} m inside");
            }
        }

        public static void Remove()
        {
            waitForRoom = false;
            inside = false;
            darkLogged = false;
            blackStart = -1f;
            Blackout = 0f;
            RestoreCameraFog();
            if (holder != null) Object.Destroy(holder);
            if (profile != null) Object.Destroy(profile);
            holder = null;
            profile = null;
            fog = null;
        }

        private static HDAdditionalCameraData VrHd()
        {
            var vr = VrCamera.Instance;
            return vr != null && vr.Camera != null ? vr.Camera.GetComponent<HDAdditionalCameraData>() : null;
        }

        private static string CameraFog()
        {
            var hd = VrHd();
            if (hd == null) return "unknown";
            var field = (uint)FrameSettingsField.AtmosphericScattering;
            return $"custom settings {hd.customRenderingSettings}, overridden {hd.renderingPathCustomFrameSettingsOverrideMask.mask[field]}, on {hd.renderingPathCustomFrameSettings.IsEnabled(FrameSettingsField.AtmosphericScattering)}";
        }

        // Fog drawn by the VR camera whatever the game's camera says; again every frame, as VrCamera copies the game
        // camera's settings when it follows another one.
        private static void ForceCameraFog()
        {
            var hd = VrHd();
            if (hd == null) return;
            var field = (uint)FrameSettingsField.AtmosphericScattering;
            if (forcedOn != hd)
            {
                RestoreCameraFog();
                forcedOn = hd;
                hadCustom = hd.customRenderingSettings;
                hadOverride = hd.renderingPathCustomFrameSettingsOverrideMask.mask[field];
                hadEnabled = hd.renderingPathCustomFrameSettings.IsEnabled(FrameSettingsField.AtmosphericScattering);
                Plugin.Log.LogInfo($"Trailer fog: camera fog was {CameraFog()}");
            }
            if (hd.customRenderingSettings && hd.renderingPathCustomFrameSettingsOverrideMask.mask[field]
                && hd.renderingPathCustomFrameSettings.IsEnabled(FrameSettingsField.AtmosphericScattering)) return;
            hd.customRenderingSettings = true;
            hd.renderingPathCustomFrameSettingsOverrideMask.mask[field] = true;
            hd.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.AtmosphericScattering, true);
        }

        private static void RestoreCameraFog()
        {
            if (forcedOn != null)
            {
                var field = (uint)FrameSettingsField.AtmosphericScattering;
                forcedOn.customRenderingSettings = hadCustom;
                forcedOn.renderingPathCustomFrameSettingsOverrideMask.mask[field] = hadOverride;
                forcedOn.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.AtmosphericScattering, hadEnabled);
            }
            forcedOn = null;
        }

        private static float Smooth(float t) => t * t * (3f - 2f * t);

        private static void Make()
        {
            if (holder != null) return;
            var vr = VrCamera.Instance;
            holder = new GameObject("ShipbreakerVR Trailer Fog") { layer = VrUi.PassLayer };
            holder.SetActive(false);
            if (vr != null) holder.transform.SetParent(vr.transform.parent, false);
            var volume = holder.AddComponent<Volume>();
            volume.isGlobal = true;
            // Above the game's volumes and our quality volume (1000).
            volume.priority = 1001f;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "ShipbreakerVR Trailer Fog";
            fog = profile.Add<HdFog>();
            fog.enabled.Override(true);
            fog.colorMode.Override(FogColorMode.ConstantColor);
            fog.color.Override(Color.black);
            fog.tint.Override(Color.black);
            fog.meanFreePath.Override(Clear);
            // Height fog: the whole yard lies below its base, so it is equally thick everywhere.
            fog.baseHeight.Override(100000f);
            fog.maximumHeight.Override(200000f);
            fog.maxFogDistance.Override(100000f);
            fog.enableVolumetricFog.Override(false);
            volume.sharedProfile = profile;
            holder.SetActive(true);
            ForceCameraFog();
        }

        private static Vector3 Head()
        {
            var vr = VrCamera.Instance;
            if (vr != null && vr.Camera != null) return vr.Camera.transform.position;
            return Camera.main != null ? Camera.main.transform.position : Vector3.zero;
        }

        // The room the game has the player in (none outside the ship).
        private static Entity Room(out bool airlock)
        {
            airlock = false;
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return Entity.Null;
            var manager = world.EntityManager;
            if (queryWorld != world)
            {
                playerQuery = manager.CreateEntityQuery(ComponentType.ReadOnly<SingletonLocalPlayer>());
                queryWorld = world;
            }
            if (playerQuery.CalculateEntityCount() != 1) return Entity.Null;
            var player = playerQuery.GetSingletonEntity();
            if (!manager.HasComponent<RoomOccupancy>(player)) return Entity.Null;
            var room = manager.GetComponentData<RoomOccupancy>(player).CurrentRoom;
            if (room == Entity.Null || !manager.Exists(room) || !manager.HasComponent<RoomComponent>(room)) return Entity.Null;
            airlock = manager.GetComponentData<RoomComponent>(room).IsAirlock;
            return room;
        }

        private static string Describe(Entity room) => room == Entity.Null ? "no room" : $"room {room.Index}";
    }
}
