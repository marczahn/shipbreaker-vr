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
    // - light: a light of ours from the Rail Gate's direction, blue-white, with shadows. HDRP gives shadows to only one
    //   directional light, so either a spotlight (Dreh/BlitzLichtArt = Scheinwerfer, default) Dreh/BlitzSpotAbstand
    //   metres from the head towards the gate, its cone Dreh/BlitzSpotBreite metres wide there (it follows the head), or
    //   a directional light (Richtungslicht) for which the sun's shadows are switched off while it shines. Its strength
    //   is Dreh/BlitzLichtStaerke times the sun's. It glows faintly from the shot's sound on (Dreh/BlitzVorgluehen
    //   seconds before), rises in 0.1 s and fades over Dreh/BlitzAbklingen seconds;
    // - blinding: our global volume lowers the exposure by Dreh/BlitzAbdunkeln EV within 0.4 s of the flash and gives it
    //   back over Dreh/BlitzErholung seconds (fixed exposure: the fixed EV raised; otherwise the compensation lowered);
    // - glare: the same volume raises bloom (intensity, scatter) with the light, Dreh/BlitzUeberstrahlen;
    // - god rays: a fan of rays on a quad at the gate, turned to the head and slowly rolling, additive, depth-tested, so
    //   the station's parts in front cut them; Dreh/BlitzStrahlen, Dreh/BlitzStrahlenWinkel. Its material is a copy of a
    //   loaded transparent HDRP/Unlit material of the game (shader variants of our own may be stripped);
    // - optionally (Dreh/BlitzNebel) HDRP's volumetric fog for the flash only, lit by our light: real shafts, but
    //   expensive in VR, so off by default; the frame time is logged.
    // Called off with the flash (X+B again, the shift left, Drehwerkzeuge off) and at its end: our volume, light and rays
    // gone, the sun's shadows and the camera's frame settings back. Logs "Trailer flash light:" at the start, the peak
    // and the end, with the frame time before and during.
    internal static class VrTrailerFlashLight
    {
        static VrTrailerFlashLight() => VrSession.OnUnload("trailer flash light", () => Stop("unload"));

        private static readonly Color Tint = new Color(0.78f, 0.88f, 1f);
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
        private static bool spot;
        private static Material raysMaterial;
        private static Texture2D raysTexture;
        private static Light sun;
        private static LightShadows sunShadows;
        private static bool sunSwapped;
        private static float sunLux;
        private static Vector3 gate;
        private static ExposureMode gameMode;
        private static float gameFixed, gameCompensation, gameBloom, gameScatter;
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
            Apply(shine, blind);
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
                Plugin.Log.LogInfo($"Trailer flash light: peak, light {lightData.intensity:0} {(spot ? "cd" : "lux")} (x{shine * Strength:0.0} the sun), "
                    + $"exposure {(gameMode == ExposureMode.Fixed ? $"fixed {exposure.fixedExposure.value:0.00} EV (game {gameFixed:0.00})" : $"compensation {exposure.compensation.value:0.00} (game {gameCompensation:0.00})")}, "
                    + $"bloom {bloom.intensity.value:0.00}/{bloom.scatter.value:0.00}; frame {Avg(frameSum)} ms (before {frameBefore * 1000f:0.0} ms)");
            }
        }

        private static float PreGlow => Mathf.Max(0f, Setting(VrSettings.TrailerFlashPreGlow, 1.6f));
        private static float Decay => Mathf.Max(0.3f, Setting(VrSettings.TrailerFlashDecay, 4f));
        private static float Recover => Mathf.Max(0.5f, Setting(VrSettings.TrailerFlashRecover, 7f));
        private static float Strength => Setting(VrSettings.TrailerFlashStrength, 8f);
        private static float End => Mathf.Max(Rise + Decay * 1.5f, BlindStart + BlindIn + Recover);

        private static float Setting(BepInEx.Configuration.ConfigEntry<float> entry, float fallback) => entry != null ? entry.Value : fallback;

        // 0..1: a faint glow from the shot's sound on, up in 0.1 s at the flash, then fading (5 % after Decay seconds).
        internal static float LightLevel(float t)
        {
            if (t < 0f) return PreGlow > 0f ? PreLevel * Smooth(Mathf.Clamp01((t + PreGlow) / PreGlow)) : 0f;
            if (t < Rise) return Mathf.Lerp(PreLevel, 1f, t / Rise);
            return Mathf.Exp(-(t - Rise) * 3f / Decay);
        }

        // 0..1: how far the eye is blinded: down in 0.4 s just after the flash, back over Recover seconds.
        internal static float BlindLevel(float t)
        {
            if (t < BlindStart) return 0f;
            if (t < BlindStart + BlindIn) return Smooth((t - BlindStart) / BlindIn);
            var back = (t - BlindStart - BlindIn) / Recover;
            return back >= 1f ? 0f : 1f - Smooth(back);
        }

        private static float Smooth(float x) => x * x * (3f - 2f * x);

        private static string Avg(float sum) => frameCount > 0 ? (sum / frameCount * 1000f).ToString("0.0") : "-";

        private static bool Begin()
        {
            made = true;
            var vr = VrCamera.Instance;
            var stack = VolumeManager.instance != null ? VolumeManager.instance.stack : null;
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

            sun = Object.FindObjectsOfType<Light>().Where(l => l != null && l.type == LightType.Directional && l.isActiveAndEnabled)
                .OrderByDescending(l => l.intensity).FirstOrDefault();
            var sunData = sun != null ? sun.GetComponent<HDAdditionalLightData>() : null;
            sunLux = sunData != null ? sunData.intensity : sun != null ? sun.intensity : 0f;
            if (sunLux <= 0f) sunLux = 10000f;
            var gateFrom = FindGate(vr.Camera.transform.position);

            spot = VrSettings.TrailerFlashLightKind == null || VrSettings.TrailerFlashLightKind.Value == VrSettings.FlashLightKind.Scheinwerfer;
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
                fog.meanFreePath.Override(100000f);
                fog.albedo.Override(Tint);
                fog.baseHeight.Override(100000f);
                fog.maximumHeight.Override(200000f);
                fog.maxFogDistance.Override(100000f);
                fog.depthExtent.Override(Mathf.Max(50f, Setting(VrSettings.TrailerFlashSpotDistance, 150f) * 2f));
            }
            volume.sharedProfile = profile;

            var lit = new GameObject("Flash");
            lit.transform.SetParent(holder.transform, false);
            lightData = lit.AddHDLight(spot ? HDLightTypeAndShape.ConeSpot : HDLightTypeAndShape.Directional);
            light = lit.GetComponent<Light>();
            lightData.SetColor(Tint);
            lightData.EnableShadows(true);
            lightData.SetShadowResolution(2048);
            lightData.lightlayersMask = LightLayerEnum.Everything;
            if (spot)
            {
                var distance = Setting(VrSettings.TrailerFlashSpotDistance, 150f);
                var cover = Setting(VrSettings.TrailerFlashSpotCover, 150f);
                lightData.SetSpotAngle(Mathf.Clamp(2f * Mathf.Atan(cover * 0.5f / distance) * Mathf.Rad2Deg, 1f, 170f));
                lightData.SetRange(distance * 3f);
            }
            light.enabled = false;

            MakeRays();
            holder.SetActive(true);
            frameSum = renderSum = peakFrame = 0f;
            frameCount = 0;
            Plugin.Log.LogInfo($"Trailer flash light: start ({by}), {(spot ? "spotlight" : "directional light")}{(withFog ? $" with volumetric fog (the pipeline {(GraphicsSettings.renderPipelineAsset is HDRenderPipelineAsset hdrp && hdrp.currentPlatformRenderPipelineSettings.supportVolumetrics ? "supports it" : "does NOT support it")})" : "")}, "
                + $"sun '{(sun != null ? sun.name : "none")}' {sunLux:0} lux (shadows {(sun != null ? sun.shadows.ToString() : "-")}), gate {gateFrom} {Vector3.Distance(gate, vr.Camera.transform.position):0} m away; "
                + $"the game's exposure {gameMode} (fixed {gameFixed:0.00} EV, compensation {gameCompensation:0.00}){(gameMode == ExposureMode.UsePhysicalCamera ? " - physical camera: the compensation may not take" : "")}, "
                + $"bloom {gameBloom:0.00}/{gameScatter:0.00}; rays {(raysMaterial != null ? $"from '{raysName}'" : "none (no transparent HDRP/Unlit material loaded)")}; frame before {frameBefore * 1000f:0.0} ms");
            return true;
        }

        // Where the flash comes from: the Rail Gate's effect FX_Gate, else the Rail Gate itself; both logged.
        private static string FindGate(Vector3 head)
        {
            string found = null;
            if (VisualEffectType != null)
            {
                var effects = Object.FindObjectsOfType(VisualEffectType).OfType<Behaviour>().Where(b => b != null).ToList();
                var effect = effects.FirstOrDefault(b => b.name == "FX_Gate")
                    ?? effects.FirstOrDefault(b => b.name.IndexOf("FX_Gate", StringComparison.OrdinalIgnoreCase) >= 0 && b.name.IndexOf("Near", StringComparison.OrdinalIgnoreCase) < 0);
                if (effect != null)
                {
                    gate = effect.transform.position;
                    found = $"FX_Gate {VrUtil.Path(effect.transform)}";
                }
            }
            var railGate = Resources.FindObjectsOfTypeAll<RailGateBehaviour>().FirstOrDefault(g => g != null && g.gameObject.scene.IsValid());
            if (railGate != null)
            {
                var at = railGate.transform.position;
                Plugin.Log.LogInfo($"Trailer flash light: Rail Gate at {at}, {Vector3.Distance(at, head):0} m; {found ?? "no FX_Gate"}{(found != null ? $" at {gate}, {Vector3.Angle(gate - head, at - head):0.0}° apart seen from the head" : "")}");
                if (found == null)
                {
                    gate = at;
                    found = $"Rail Gate {VrUtil.Path(railGate.transform)}";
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

        private static void MakeRays()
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
            if (best == null) return;
            raysName = $"{best.name}{(bestScore == 2 ? ", additive" : ", blended")}";
            if (raysTexture == null) raysTexture = RaysTexture();
            raysMaterial = new Material(best) { name = "ShipbreakerVR Flash Rays" };
            raysMaterial.SetTexture("_UnlitColorMap", raysTexture);
            raysMaterial.SetTextureScale("_UnlitColorMap", Vector2.one);
            raysMaterial.SetTextureOffset("_UnlitColorMap", Vector2.zero);
            raysMaterial.SetColor("_UnlitColor", Color.black);
            if (raysMaterial.HasProperty("_AlphaCutoffEnable")) raysMaterial.SetFloat("_AlphaCutoffEnable", 0f);
            raysMaterial.DisableKeyword("_ALPHATEST_ON");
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
        private static Mesh Quad()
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

        private static void Apply(float shine, float blind)
        {
            var vr = VrCamera.Instance;
            if (vr == null || vr.Camera == null) return;
            var head = vr.Camera.transform.position;
            var toGate = gate - head;
            var distance = Mathf.Max(1f, toGate.magnitude);
            var dir = toGate / distance;

            var level = shine * Strength;
            light.enabled = level > 0.0005f;
            if (spot)
            {
                var away = Setting(VrSettings.TrailerFlashSpotDistance, 150f);
                light.transform.SetPositionAndRotation(head + dir * away, Quaternion.LookRotation(-dir));
                lightData.SetIntensity(level * sunLux * away * away, LightUnit.Candela);
            }
            else
            {
                light.transform.rotation = Quaternion.LookRotation(-dir);
                lightData.SetIntensity(level * sunLux, LightUnit.Lux);
                if (!sunSwapped && sun != null && light.enabled)
                {
                    sunShadows = sun.shadows;
                    sun.shadows = LightShadows.None;
                    sunSwapped = true;
                    Plugin.Log.LogInfo($"Trailer flash light: the sun's shadows off while the flash shines (were {sunShadows})");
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
                fog.meanFreePath.value = Mathf.Lerp(100000f, Setting(VrSettings.TrailerFlashFogPath, 600f), Mathf.Clamp01(shine));
                ForceVolumetrics(vr);
            }

            if (rays != null)
            {
                var strength = shine * Setting(VrSettings.TrailerFlashRays, 1f);
                rays.SetActive(strength > 0.002f);
                if (rays.activeSelf)
                {
                    var far = vr.Camera.farClipPlane * 0.9f;
                    var at = Mathf.Min(distance, far);
                    var angle = Mathf.Clamp(Setting(VrSettings.TrailerFlashRaysAngle, 70f), 5f, 170f);
                    var size = 2f * at * Mathf.Tan(angle * 0.5f * Mathf.Deg2Rad) * (0.7f + 0.3f * Mathf.Clamp01(shine));
                    rays.transform.SetPositionAndRotation(head + dir * at, Quaternion.LookRotation(dir, vr.Camera.transform.up) * Quaternion.Euler(0f, 0f, Time.time * 3f));
                    rays.transform.localScale = new Vector3(size, size, 1f);
                    raysMaterial.SetColor("_UnlitColor", Tint * (strength * RaysHdr));
                }
            }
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
                sunSwapped = false;
            }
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
