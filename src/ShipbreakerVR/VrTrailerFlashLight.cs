using System;
using System.Linq;
using BBI.Unity.Game;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using HdFog = UnityEngine.Rendering.HighDefinition.Fog;
using Object = UnityEngine.Object;

namespace ShipbreakerVR
{
    // Trailer shoot only (branch claude/dreh-build), never part of a release: the Rail Gate's flash as real light
    // (Raik, 2026-11-25: the flash looks like a blue shader, not like light; it should be bright, with shadows and a few
    // god rays, and what one sees of the station should darken for a moment, as the eye is blinded). Hung on the flash
    // of VrTrailerMark (the Rail Gate's step that switches on FX_Gate_Near, t = 0), on the game's clock like the sequence:
    // - light: a directional light of ours from the Rail Gate's direction, blue-white, with shadows. HDRP gives shadows
    //   to only one directional light: from the flash on the sun's are off and so is its light (its light dimmer 0;
    //   with only its shadows off it went dark anyway, take 21-46-41), our light carries all. The spotlight variant is
    //   gone (Raik, 2026-11-25: the directional light looks right). Its strength is Dreh/BlitzLichtStaerke times the
    //   sun's; before the flash it glows without shadows, the sun as it is. It glows
    //   faintly from the shot's sound on (Dreh/BlitzVorgluehen seconds before), rises in 0.1 s and fades (Dreh/BlitzAbklingen);
    // - blinding: our global volume lowers the exposure by Dreh/BlitzAbdunkeln EV within 0.4 s of the flash and gives it
    //   back (Dreh/BlitzErholung) (fixed exposure: the fixed EV raised; otherwise the compensation lowered);
    // - the end (Raik, 2026-11-25, take 20-28-16: the light stopped rather suddenly; as it is 3.8 s after the flash (video 32 s) it
    //   is right, from 5.8 s (34 s) it may slowly go back, normal by 10.8 s (39 s)): light and blinding stay as they are at
    //   Dreh/BlitzHaltenAb seconds until Dreh/BlitzHaltenBis, then go back to normal over Dreh/BlitzAusblenden seconds.
    //   Meanwhile the light goes over from the flash to the sun without moving and without a jump: the flash's shadows
    //   fade (its shadow dimmer to 0 by halfway) while it dims (from a fifth to four fifths of the way); halfway, when
    //   its shadows are gone, the sun gets the shadows back at dimmer 0 (the same picture), and from there the sun's
    //   light and shadows come back together. (Raik, take 21-46-41: handing the shadows back at once jumped from
    //   shaded to sunlit; take 21-55-16: turning our light over to the sun's direction swept the yard wall's shadow
    //   across the Jack.)
    // - glare: the same volume raises bloom (intensity, scatter) with the light, Dreh/BlitzUeberstrahlen;
    // - god rays: a fan of rays on a quad at the gate, turned to the head and slowly rolling, additive, depth-tested, so
    //   the station's parts in front cut them; Dreh/BlitzStrahlen, Dreh/BlitzStrahlenWinkel. Its material is a copy of a
    //   loaded transparent HDRP/Unlit material of the game (shader variants of our own may be stripped);
    // - optionally (Dreh/BlitzNebel) HDRP's volumetric fog for the flash only, lit by our light: real shafts, but
    //   expensive in VR, so off by default; the frame time is logged. Its thickness follows the light (Raik, 2026-11-30:
    //   the sky went darker at once when the light began and came back at once at its end): HDRP fogs the sky as at
    //   the fog's farthest distance (100 km), so a fixed 100 km fog from the start dimmed it to a third. Now the fog's
    //   extinction is the game's own plus the light's level over Dreh/BlitzNebelDichte, nothing added without light.
    // Called off with the flash (X+B again, the shift left, Drehwerkzeuge off) and at its end: our volume, light and rays
    // gone, the sun's shadows and the camera's frame settings back. Logs "Trailer flash light:" at the start, the peak
    // and the end, with the frame time before and during.
    internal static class VrTrailerFlashLight
    {
        static VrTrailerFlashLight() => VrSession.OnUnload("trailer flash light", () => Stop("unload"));

        private static readonly Color Tint = new Color(0.78f, 0.88f, 1f);
        // The rays white with a touch of blue (Raik: the first ones were green, from the copied material's glow).
        private static readonly Color RaysTint = new Color(0.9f, 0.95f, 1f);
        private const float PreLevel = 0.04f, Rise = 0.1f, BlindStart = 0.05f, BlindIn = 0.4f, RaysHdr = 6f;
        private static readonly Type VisualEffectType = Type.GetType("UnityEngine.VFX.VisualEffect, UnityEngine.VFXModule");

        private static float flashAt = -1f;
        private static string by;
        private static bool made, peakLogged;
        private static GameObject holder, rays;
        private static VolumeProfile profile;
        private static Exposure exposure;
        private static Bloom bloom;
        private static HdFog fog;
        private static Light light;
        private static HDAdditionalLightData lightData;
        private static Material raysMaterial;
        private static Texture2D raysTexture;
        private static Light sun;
        private static LightShadows sunShadows;
        private static HDAdditionalLightData sunData;
        private static float sunLightDimmer = 1f, sunShadowDimmer = 1f, flashShadowDimmer = 1f;
        private static bool sunShadowsBack;
        private static Color sunColor = Color.white;
        private static bool sunSwapped;
        private static float sunLux;
        private static Vector3 gate;
        // Where the rays sit: the Rail Gate's effect FX_Gate, the tip the shot comes from (Raik, 2026-11-25: from the
        // tip it fits; the station's centre plus 3° left and down was too far); the Rail Gate if it is not found.
        private static Vector3 raysAt;
        private static ExposureMode gameMode;
        private static float gameFixed, gameCompensation, gameBloom, gameScatter;
        // The game's own fog's extinction (1 / its mean free path, 0 without fog), kept under the flash's.
        private static float gameExtinction;
        private static string stackFrom;
        private static float frameBefore = 1f / 72f, frameSum, renderSum, peakFrame;
        private static int frameCount;
        private static HDAdditionalCameraData forcedOn;
        private static bool hadCustom, hadFogMask, hadFog, hadVolMask, hadVol;

        public static bool Busy => flashAt >= 0f;
        private static bool On => VrTrailerMark.ToolsOn && (VrSettings.TrailerFlashLight == null || VrSettings.TrailerFlashLight.Value);

        // From VrTrailerMark: the flash comes in seconds of game time.
        internal static void Plan(string from, float seconds)
        {
            if (!On) return;
            if (Busy) Stop("a new flash");
            flashAt = Time.time + Mathf.Max(0f, seconds);
            by = from;
            peakLogged = false;
            Plugin.Log.LogInfo($"Trailer flash light: planned ({from}), the flash in {seconds:0.00} s of game time");
        }

        // From the shoot tools' tab: the light alone, 1 s of game time after the menu closes; again calls it off.
        internal static void Try()
        {
            if (Busy) Stop("menu");
            else Plan("menu, the light alone", 1f);
        }

        // From VrFrame every frame.
        public static void Update()
        {
            var dt = Time.unscaledDeltaTime;
            if (!Busy)
            {
                frameBefore = Mathf.Lerp(frameBefore, dt, 0.05f);
                return;
            }
            if (!On)
            {
                Stop(VrTrailerMark.ToolsOn ? "Dreh/BlitzLicht off" : "Drehwerkzeuge off");
                return;
            }
            if (made && holder == null)
            {
                Stop("the scene changed");
                return;
            }
            var t = Time.time - flashAt;
            if (t < -PreGlow)
            {
                frameBefore = Mathf.Lerp(frameBefore, dt, 0.05f);
                return;
            }
            if (!made && !Begin())
            {
                flashAt = -1f;
                return;
            }
            if (t > End)
            {
                Stop("done");
                return;
            }
            var shine = LightLevel(t);
            var blind = BlindLevel(t);
            Apply(shine, blind, FadeProgress(t), t);
            if (t >= 0f && Time.timeScale > 0f)
            {
                frameSum += dt;
                renderSum += VrPerformance.FrameRender;
                frameCount++;
                peakFrame = Mathf.Max(peakFrame, dt);
            }
            if (!peakLogged && t >= BlindStart + BlindIn)
            {
                peakLogged = true;
                Plugin.Log.LogInfo($"Trailer flash light: peak, light {lightData.intensity:0} lux (x{shine * Strength:0.0} the sun), "
                    + $"exposure {(gameMode == ExposureMode.Fixed ? $"fixed {exposure.fixedExposure.value:0.00} EV (game {gameFixed:0.00})" : $"compensation {exposure.compensation.value:0.00} (game {gameCompensation:0.00})")}, "
                    + $"bloom {bloom.intensity.value:0.00}/{bloom.scatter.value:0.00}; frame {Avg(frameSum)} ms (before {frameBefore * 1000f:0.0} ms)");
            }
        }

        private static float PreGlow => Mathf.Max(0f, Setting(VrSettings.TrailerFlashPreGlow, 1.6f));
        private static float Decay => Mathf.Max(0.3f, Setting(VrSettings.TrailerFlashDecay, 4f));
        private static float Recover => Mathf.Max(0.5f, Setting(VrSettings.TrailerFlashRecover, 7f));
        private static float Strength => Setting(VrSettings.TrailerFlashStrength, 8f);
        private static float HoldFrom => Mathf.Max(BlindStart + BlindIn, Setting(VrSettings.TrailerFlashHoldFrom, 3.8f));
        private static float HoldUntil => Mathf.Max(HoldFrom, Setting(VrSettings.TrailerFlashHoldUntil, 5.8f));
        private static float FadeOut => Mathf.Max(0.5f, Setting(VrSettings.TrailerFlashFadeOut, 5f));
        private static float End => HoldUntil + FadeOut;

        // 0 until the hold ends, then up to 1 when all is back to normal.
        internal static float FadeProgress(float t) => t <= HoldUntil ? 0f : Mathf.Clamp01((t - HoldUntil) / FadeOut);

        // The time the early shape is taken at: as it runs until the hold, then standing still.
        private static float Held(float t) => Mathf.Min(t, HoldFrom);

        private static float Setting(BepInEx.Configuration.ConfigEntry<float> entry, float fallback) => entry != null ? entry.Value : fallback;

        // 0..1: a faint glow from the shot's sound on, up in 0.1 s at the flash, then fading (5 % after Decay seconds),
        // held from HoldFrom to HoldUntil and then faded out.
        internal static float LightLevel(float t)
        {
            if (t < 0f) return PreGlow > 0f ? PreLevel * Smooth(Mathf.Clamp01((t + PreGlow) / PreGlow)) : 0f;
            if (t < Rise) return Mathf.Lerp(PreLevel, 1f, t / Rise);
            return Mathf.Exp(-(Held(t) - Rise) * 3f / Decay) * (1f - Smooth(Mathf.Clamp01((FadeProgress(t) - 0.2f) / 0.6f)));
        }

        // 0..1: how far the eye is blinded: down in 0.4 s just after the flash, back over Recover seconds, held and faded
        // out like the light.
        internal static float BlindLevel(float t)
        {
            if (t < BlindStart) return 0f;
            if (t < BlindStart + BlindIn) return Smooth((t - BlindStart) / BlindIn);
            var back = (Held(t) - BlindStart - BlindIn) / Recover;
            return (back >= 1f ? 0f : 1f - Smooth(back)) * (1f - Smooth(FadeProgress(t)));
        }

        private static float Smooth(float x) => x * x * (3f - 2f * x);

        private static string Avg(float sum) => frameCount > 0 ? (sum / frameCount * 1000f).ToString("0.0") : "-";

        private static bool Begin()
        {
            made = true;
            var vr = VrCamera.Instance;
            // The VR camera's own volume stack (VolumeManager's default one may hold only default values).
            VolumeStack stack = null;
            stackFrom = "the VR camera's";
            try
            {
                if (vr != null && vr.Camera != null) stack = HDCamera.GetOrCreate(vr.Camera, 0).volumeStack;
            }
            catch (Exception e)
            {
                Plugin.Log.LogInfo($"Trailer flash light: the VR camera's volume stack not read ({e.Message})");
            }
            if (stack == null)
            {
                stack = VolumeManager.instance != null ? VolumeManager.instance.stack : null;
                stackFrom = "the default";
            }
            if (vr == null || vr.Camera == null || stack == null)
            {
                Plugin.Log.LogWarning("Trailer flash light: no VR camera or volume stack, no light");
                made = false;
                return false;
            }
            var gameExposure = stack.GetComponent<Exposure>();
            gameMode = gameExposure.mode.value;
            gameFixed = gameExposure.fixedExposure.value;
            gameCompensation = gameExposure.compensation.value;
            var gameGlow = stack.GetComponent<Bloom>();
            gameBloom = gameGlow.intensity.value;
            gameScatter = gameGlow.scatter.value;
            var gameFog = stack.GetComponent<HdFog>();
            gameExtinction = gameFog != null && gameFog.enabled.value && gameFog.meanFreePath.value > 0f ? 1f / gameFog.meanFreePath.value : 0f;

            sun = Object.FindObjectsOfType<Light>().Where(l => l != null && l.type == LightType.Directional && l.isActiveAndEnabled)
                .OrderByDescending(l => l.intensity).FirstOrDefault();
            sunData = sun != null ? sun.GetComponent<HDAdditionalLightData>() : null;
            sunLightDimmer = sunData != null ? sunData.lightDimmer : 1f;
            sunShadowDimmer = sunData != null ? sunData.shadowDimmer : 1f;
            sunShadowsBack = false;
            sunColor = sun != null ? (sun.useColorTemperature ? sun.color * Mathf.CorrelatedColorTemperatureToRGB(sun.colorTemperature) : sun.color) : Tint;
            sunLux = sunData != null ? sunData.intensity : sun != null ? sun.intensity : 0f;
            if (sunLux <= 0f) sunLux = 10000f;
            var gateFrom = FindGate(vr.Camera.transform.position);

            holder = new GameObject("ShipbreakerVR Trailer Flash Light") { layer = VrUi.PassLayer };
            holder.SetActive(false);
            var volume = holder.AddComponent<Volume>();
            volume.isGlobal = true;
            // Above the game's volumes, our quality volume (1000) and the trailer fog (1001).
            volume.priority = 1002f;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "ShipbreakerVR Trailer Flash Light";
            exposure = profile.Add<Exposure>();
            if (gameMode == ExposureMode.Fixed) exposure.fixedExposure.Override(gameFixed);
            else exposure.compensation.Override(gameCompensation);
            bloom = profile.Add<Bloom>();
            bloom.intensity.Override(gameBloom);
            bloom.scatter.Override(gameScatter);
            var withFog = VrSettings.TrailerFlashFog != null && VrSettings.TrailerFlashFog.Value;
            if (withFog)
            {
                fog = profile.Add<HdFog>();
                fog.enabled.Override(true);
                fog.enableVolumetricFog.Override(true);
                fog.meanFreePath.Override(FogPath(0f));
                fog.albedo.Override(Tint);
                fog.baseHeight.Override(100000f);
                fog.maximumHeight.Override(200000f);
                fog.maxFogDistance.Override(100000f);
                fog.depthExtent.Override(300f);
            }
            volume.sharedProfile = profile;

            var lit = new GameObject("Flash");
            lit.transform.SetParent(holder.transform, false);
            lightData = lit.AddHDLight(HDLightTypeAndShape.Directional);
            light = lit.GetComponent<Light>();
            // The sun's settings (shadow resolution, biases, angular size), so it can become the sun at the end; not the sky.
            var copied = false;
            if (sunData != null)
            {
                try
                {
                    sunData.CopyTo(lightData);
                    copied = true;
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"Trailer flash light: the sun's settings not copied: {e.Message}");
                }
            }
            if (!copied) lightData.SetShadowResolution(2048);
            flashShadowDimmer = lightData.shadowDimmer;
            lightData.interactsWithSky = false;
            lightData.lightDimmer = 1f;
            light.useColorTemperature = false;
            lightData.SetColor(Tint);
            lightData.EnableShadows(false);
            lightData.lightlayersMask = LightLayerEnum.Everything;
            light.enabled = false;

            MakeRays();
            holder.SetActive(true);
            frameSum = renderSum = peakFrame = 0f;
            frameCount = 0;
            Plugin.Log.LogInfo($"Trailer flash light: start ({by}), directional light, held {HoldFrom:0.0}-{HoldUntil:0.0} s, back to normal at {End:0.0} s{(withFog ? $" with volumetric fog (the pipeline {(GraphicsSettings.renderPipelineAsset is HDRenderPipelineAsset hdrp && hdrp.currentPlatformRenderPipelineSettings.supportVolumetrics ? "supports it" : "does NOT support it")})" : "")}, "
                + $"sun '{(sun != null ? sun.name : "none")}' {sunLux:0} lux (shadows {(sun != null ? sun.shadows.ToString() : "-")}, colour {sunColor}, sky {(sunData != null && sunData.interactsWithSky ? "yes" : "no")}, settings {(copied ? "copied" : "not copied")}), gate {gateFrom} {Vector3.Distance(gate, vr.Camera.transform.position):0} m away; "
                + $"from {stackFrom} volume stack: fog {(gameExtinction > 0f ? $"{1f / gameExtinction:0} m" : "off")}, "
                + $"the game's exposure {gameMode} (fixed {gameFixed:0.00} EV, compensation {gameCompensation:0.00}){(gameMode == ExposureMode.UsePhysicalCamera ? " - physical camera: the compensation may not take" : "")}, "
                + $"bloom {gameBloom:0.00}/{gameScatter:0.00}; rays {(raysMaterial != null ? $"from '{raysName}'" : "none (no transparent HDRP/Unlit material loaded)")}; frame before {frameBefore * 1000f:0.0} ms");
            return true;
        }

        // Where the flash comes from: the Rail Gate (GateCard) itself, else its effect FX_Gate. Always the Rail Gate first:
        // FX_Gate (10° off it) was found only in some takes (when active), and Raik placed the rays by the Rail Gate
        // (take 21-46-41).
        private static string FindGate(Vector3 head)
        {
            string found = null;
            raysAt = head + Vector3.up * 2000f;
            var railGate = Resources.FindObjectsOfTypeAll<RailGateBehaviour>().FirstOrDefault(g => g != null && g.gameObject.scene.IsValid());
            if (railGate != null)
            {
                gate = railGate.transform.position;
                raysAt = gate;
                found = $"Rail Gate {VrUtil.Path(railGate.transform)}";
            }
            if (VisualEffectType != null)
            {
                var effects = Resources.FindObjectsOfTypeAll(VisualEffectType).OfType<Behaviour>().Where(b => b != null && b.gameObject.scene.IsValid()).ToList();
                var effect = effects.FirstOrDefault(b => b.name == "FX_Gate")
                    ?? effects.FirstOrDefault(b => b.name.IndexOf("FX_Gate", StringComparison.OrdinalIgnoreCase) >= 0 && b.name.IndexOf("Near", StringComparison.OrdinalIgnoreCase) < 0);
                if (effect != null)
                {
                    raysAt = effect.transform.position;
                    Plugin.Log.LogInfo($"Trailer flash light: FX_Gate at {effect.transform.position} (the rays){(found != null ? $", {Vector3.Angle(effect.transform.position - head, gate - head):0.0}° from the Rail Gate seen from the head" : "")}");
                    if (found == null)
                    {
                        gate = effect.transform.position;
                        found = $"FX_Gate {VrUtil.Path(effect.transform)}";
                    }
                }
            }
            if (found == null)
            {
                gate = head + Vector3.up * 2000f;
                found = "not found (from straight above)";
            }
            return found;
        }

        private static string raysName;

        // A see-through, additive HDRP/Unlit material of the game's (the transparent one most like it), copied with the
        // texture given and without its own glow; its colour (_UnlitColor, HDR) is black until set. Also the flyby's flame.
        internal static Material AdditiveMaterial(string name, Texture texture, out string from)
        {
            Material best = null;
            var bestScore = 0;
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (m == null || m.shader == null || m.shader.name != "HDRP/Unlit") continue;
                if (!m.HasProperty("_SurfaceType") || m.GetFloat("_SurfaceType") < 0.5f) continue;
                var score = m.HasProperty("_BlendMode") && Mathf.Approximately(m.GetFloat("_BlendMode"), 1f) ? 2 : 1;
                if (score <= bestScore) continue;
                best = m;
                bestScore = score;
            }
            from = "";
            if (best == null) return null;
            from = $"{best.name}{(bestScore == 2 ? ", additive" : ", blended")}, its glow {(best.HasProperty("_EmissiveColor") ? best.GetColor("_EmissiveColor").ToString() : "none")}, albedo on glow {(best.HasProperty("_AlbedoAffectEmissive") ? best.GetFloat("_AlbedoAffectEmissive").ToString("0") : "-")}";
            var material = new Material(best) { name = name };
            material.SetTexture("_UnlitColorMap", texture);
            material.SetTextureScale("_UnlitColorMap", Vector2.one);
            material.SetTextureOffset("_UnlitColorMap", Vector2.zero);
            material.SetColor("_UnlitColor", Color.black);
            // Its own glow off: it tinted the rays green (the hologram material's glow, times the picture).
            if (material.HasProperty("_EmissiveColor")) material.SetColor("_EmissiveColor", Color.black);
            if (material.HasProperty("_EmissiveColorLDR")) material.SetColor("_EmissiveColorLDR", Color.black);
            if (material.HasProperty("_EmissiveColorMap")) material.SetTexture("_EmissiveColorMap", null);
            if (material.HasProperty("_AlbedoAffectEmissive")) material.SetFloat("_AlbedoAffectEmissive", 0f);
            material.DisableKeyword("_EMISSIVE_COLOR_MAP");
            if (material.HasProperty("_AlphaCutoffEnable")) material.SetFloat("_AlphaCutoffEnable", 0f);
            material.DisableKeyword("_ALPHATEST_ON");
            return material;
        }

        private static void MakeRays()
        {
            if (raysTexture == null) raysTexture = RaysTexture();
            raysMaterial = AdditiveMaterial("ShipbreakerVR Flash Rays", raysTexture, out raysName);
            if (raysMaterial == null) return;
            rays = new GameObject("Rays");
            rays.transform.SetParent(holder.transform, false);
            rays.AddComponent<MeshFilter>().sharedMesh = Quad();
            var renderer = rays.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = raysMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            rays.SetActive(false);
        }

        // A quad facing -z (seen from a camera behind it looking along +z).
        internal static Mesh Quad()
        {
            var mesh = new Mesh { name = "ShipbreakerVR Flash Rays" };
            mesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(0.5f, -0.5f, 0f) };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            mesh.normals = Enumerable.Repeat(Vector3.back, 4).ToArray();
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one);
            return mesh;
        }

        // Streaks round a small white core, fading out to the edge.
        private static Texture2D RaysTexture()
        {
            const int size = 256;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, true) { name = "ShipbreakerVR Flash Rays", wrapMode = TextureWrapMode.Clamp };
            var random = new System.Random(7);
            var waves = new[] { 5, 9, 13, 19, 29, 37 }.Select(n => (n, Phase: (float)(random.NextDouble() * Math.PI * 2), Weight: 0.4f + (float)random.NextDouble() * 0.6f)).ToArray();
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var u = (x + 0.5f) / size * 2f - 1f;
                    var v = (y + 0.5f) / size * 2f - 1f;
                    var r = Mathf.Sqrt(u * u + v * v);
                    var a = Mathf.Atan2(v, u);
                    var streak = 0f;
                    foreach (var w in waves) streak += w.Weight * Mathf.Pow(Mathf.Max(0f, Mathf.Cos(w.n * a + w.Phase)), 12f);
                    var fade = Mathf.Pow(Mathf.Clamp01(1f - r), 2f);
                    var value = Mathf.Exp(-r * r / 0.003f) + 0.35f * Mathf.Exp(-r * r / 0.04f) + 0.6f * streak * fade;
                    var b = (byte)(Mathf.Clamp01(value) * 255f);
                    pixels[y * size + x] = new Color32(b, b, b, b);
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private static void Apply(float shine, float blind, float fade, float t)
        {
            var vr = VrCamera.Instance;
            if (vr == null || vr.Camera == null) return;
            var head = vr.Camera.transform.position;
            var toGate = gate - head;
            var distance = Mathf.Max(1f, toGate.magnitude);
            var dir = toGate / distance;

            var level = shine * Strength;
            // At the flash (hidden by it) the sun hands over: its shadows and its light off, ours with shadows.
            if (!sunSwapped && t >= 0f && sun != null)
            {
                sunShadows = sun.shadows;
                sun.shadows = LightShadows.None;
                if (sunData != null) sunData.lightDimmer = 0f;
                lightData.EnableShadows(true);
                sunSwapped = true;
                Plugin.Log.LogInfo($"Trailer flash light: the flash takes over from the sun (its shadows {sunShadows} and light off)");
            }
            light.transform.rotation = Quaternion.LookRotation(-dir);
            lightData.SetIntensity(level * sunLux, LightUnit.Lux);
            light.enabled = level > 0.0005f;
            // The way back without a jump: the flash's shadows fade to nothing by halfway; then the sun takes the
            // shadows at dimmer 0 (the same picture) and its light and shadows come back together.
            if (sunSwapped)
            {
                lightData.shadowDimmer = flashShadowDimmer * (1f - Smooth(Mathf.Clamp01(fade / 0.5f)));
                if (!sunShadowsBack && fade >= 0.5f)
                {
                    sunShadowsBack = true;
                    lightData.EnableShadows(false);
                    if (sunData != null) sunData.shadowDimmer = 0f;
                    if (sun != null) sun.shadows = sunShadows;
                    Plugin.Log.LogInfo("Trailer flash light: halfway back, the sun has its shadows again (faded in with its light)");
                }
                if (sunShadowsBack && sunData != null)
                {
                    var back = Smooth(Mathf.Clamp01((fade - 0.5f) / 0.5f));
                    sunData.lightDimmer = sunLightDimmer * back;
                    sunData.shadowDimmer = sunShadowDimmer * back;
                }
            }

            var ev = blind * Setting(VrSettings.TrailerFlashDarken, 2.5f);
            if (gameMode == ExposureMode.Fixed) exposure.fixedExposure.value = gameFixed + ev;
            else exposure.compensation.value = gameCompensation - ev;

            var glare = Mathf.Clamp01(shine) * Setting(VrSettings.TrailerFlashBloom, 1f);
            bloom.intensity.value = Mathf.Clamp01(gameBloom + glare * 0.5f);
            bloom.scatter.value = Mathf.Lerp(gameScatter, 0.9f, Mathf.Clamp01(glare));

            if (fog != null)
            {
                fog.meanFreePath.value = FogPath(shine);
                ForceVolumetrics(vr);
            }

            if (rays != null)
            {
                var strength = shine * Setting(VrSettings.TrailerFlashRays, 1f);
                rays.SetActive(strength > 0.002f);
                if (rays.activeSelf)
                {
                    var toRays = raysAt - head;
                    var raysDistance = Mathf.Max(1f, toRays.magnitude);
                    var raysFrom = toRays / raysDistance;
                    var far = vr.Camera.farClipPlane * 0.9f;
                    var at = Mathf.Min(raysDistance, far);
                    var angle = Mathf.Clamp(Setting(VrSettings.TrailerFlashRaysAngle, 70f), 5f, 170f);
                    var size = 2f * at * Mathf.Tan(angle * 0.5f * Mathf.Deg2Rad) * (0.7f + 0.3f * Mathf.Clamp01(shine));
                    // Moved off FX_Gate by Dreh/BlitzStrahlenLinks/-Runter degrees if wanted (0 by default), left and down
                    // as seen with the head upright.
                    var side = Vector3.Cross(Vector3.up, raysFrom);
                    if (side.sqrMagnitude < 1e-4f) side = vr.Camera.transform.right;
                    side.Normalize();
                    var up = Vector3.Cross(raysFrom, side);
                    var raysDir = Quaternion.AngleAxis(-Setting(VrSettings.TrailerFlashRaysLeft, 0f), up)
                        * Quaternion.AngleAxis(Setting(VrSettings.TrailerFlashRaysDown, 0f), side) * raysFrom;
                    rays.transform.SetPositionAndRotation(head + raysDir * at, Quaternion.LookRotation(raysDir, vr.Camera.transform.up) * Quaternion.Euler(0f, 0f, Time.time * 3f));
                    rays.transform.localScale = new Vector3(size, size, 1f);
                    raysMaterial.SetColor("_UnlitColor", RaysTint * (strength * RaysHdr));
                }
            }
        }

        // The fog's mean free path: the game's extinction plus the light's level over Dreh/BlitzNebelDichte.
        private static float FogPath(float shine)
        {
            var extinction = gameExtinction + Mathf.Clamp01(shine) / Mathf.Max(1f, Setting(VrSettings.TrailerFlashFogPath, 600f));
            return extinction > 1e-9f ? Mathf.Min(1e9f, 1f / extinction) : 1e9f;
        }

        // The VR camera draws fog and volumetrics while the flash's fog is on, whatever the game's camera says; again
        // every frame, as VrCamera copies the game camera's settings when it follows another one.
        private static void ForceVolumetrics(VrCamera vr)
        {
            var hd = vr.Camera.GetComponent<HDAdditionalCameraData>();
            if (hd == null) return;
            var fogField = (uint)FrameSettingsField.AtmosphericScattering;
            var volField = (uint)FrameSettingsField.Volumetrics;
            if (forcedOn != hd)
            {
                RestoreVolumetrics();
                forcedOn = hd;
                hadCustom = hd.customRenderingSettings;
                hadFogMask = hd.renderingPathCustomFrameSettingsOverrideMask.mask[fogField];
                hadVolMask = hd.renderingPathCustomFrameSettingsOverrideMask.mask[volField];
                hadFog = hd.renderingPathCustomFrameSettings.IsEnabled(FrameSettingsField.AtmosphericScattering);
                hadVol = hd.renderingPathCustomFrameSettings.IsEnabled(FrameSettingsField.Volumetrics);
                Plugin.Log.LogInfo($"Trailer flash light: camera fog/volumetrics were custom {hadCustom}, fog {hadFogMask}/{hadFog}, volumetrics {hadVolMask}/{hadVol}");
            }
            hd.customRenderingSettings = true;
            hd.renderingPathCustomFrameSettingsOverrideMask.mask[fogField] = true;
            hd.renderingPathCustomFrameSettingsOverrideMask.mask[volField] = true;
            hd.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.AtmosphericScattering, true);
            hd.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.Volumetrics, true);
        }

        private static void RestoreVolumetrics()
        {
            if (forcedOn != null)
            {
                forcedOn.customRenderingSettings = hadCustom;
                forcedOn.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.AtmosphericScattering] = hadFogMask;
                forcedOn.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.Volumetrics] = hadVolMask;
                forcedOn.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.AtmosphericScattering, hadFog);
                forcedOn.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.Volumetrics, hadVol);
            }
            forcedOn = null;
        }

        // Everything back: called off (X+B again, the shift left, the switch off) or done.
        internal static void Stop(string why)
        {
            var was = flashAt >= 0f;
            if (sunSwapped)
            {
                if (sun != null) sun.shadows = sunShadows;
                if (sunData != null)
                {
                    sunData.lightDimmer = sunLightDimmer;
                    sunData.shadowDimmer = sunShadowDimmer;
                }
                sunSwapped = false;
            }
            sunShadowsBack = false;
            if (light != null) light.enabled = false;
            sunData = null;
            RestoreVolumetrics();
            if (holder != null) Object.Destroy(holder);
            if (profile != null)
            {
                foreach (var component in profile.components) Object.Destroy(component);
                Object.Destroy(profile);
            }
            if (raysMaterial != null) Object.Destroy(raysMaterial);
            if (made)
                Plugin.Log.LogInfo($"Trailer flash light: end ({why}), frame during the flash {Avg(frameSum)} ms (render {Avg(renderSum)} ms, slowest {peakFrame * 1000f:0.0} ms, {frameCount} frames), before {frameBefore * 1000f:0.0} ms");
            else if (was) Plugin.Log.LogInfo($"Trailer flash light: called off before it shone ({why})");
            holder = rays = null;
            profile = null;
            exposure = null;
            bloom = null;
            fog = null;
            light = null;
            lightData = null;
            raysMaterial = null;
            sun = null;
            made = false;
            flashAt = -1f;
        }
    }
}
