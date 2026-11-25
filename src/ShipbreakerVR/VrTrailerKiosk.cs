using System;
using System.Collections.Generic;
using System.Linq;
using BBI.Unity.Game;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShipbreakerVR
{
    // Trailer shoot only (branch claude/dreh-build): the kiosk in the bay as a plain grey block during takes, so the eye
    // stays on the ship (Raik, 2026-11-25: "Solange aufgenommen wird, ist dieses Reparaturzeichen und die Schrift auf dem
    // Kiosk nicht zu sehen"). Dreh/KioskNeutral (on by default): from "OBS start" to "OBS stop" everything under the
    // kiosk ('PRF_Kiosk_MasterJack', found from its UI canvas 'PRFB_Kiosk_UI/Canvas') that glows or is written is hidden:
    // canvases, text, effects, lights, decals and see-through meshes switched off (only the components, never a
    // GameObject, so the kiosk works and collides as before); opaque unlit meshes (screens) drawn dark grey; the lit body
    // without its glow (emission 0 by a MaterialPropertyBlock). Dreh/KioskGanzGrau (off) also draws the body without
    // its colour texture, a grey block, if the sign is painted into it. Ctrl+F11 (HUD in takes) leaves it alone.
    // "Kiosk neutral probieren" in the menu shows it without a take. Everything is logged and put back exactly.
    internal static class VrTrailerKiosk
    {
        static VrTrailerKiosk()
        {
            VrSession.OnUnload("trailer kiosk", () => Restore("unload"));
        }

        private enum Way { Hidden, DarkScreen, NoGlow }

        private sealed class Entry
        {
            public Component Thing;
            public Way Way;
            public bool WasEnabled;
            public MaterialPropertyBlock Before;
        }

        private static readonly List<Entry> Entries = new List<Entry>();
        private static Transform kiosk;
        private static bool active, applied, appliedGrey, preview;
        private static float nextSearch;
        private static Texture2D grey;
        private static readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
        private static readonly int EmissiveColor = Shader.PropertyToID("_EmissiveColor");
        private static readonly int UnlitColor = Shader.PropertyToID("_UnlitColor");
        private static readonly int UnlitColorMap = Shader.PropertyToID("_UnlitColorMap");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int BaseColorMap = Shader.PropertyToID("_BaseColorMap");
        private static readonly Color Grey = new Color(0.16f, 0.16f, 0.17f, 1f);

        private static bool On => VrTrailerMark.ToolsOn && VrSettings.TrailerKioskNeutral != null && VrSettings.TrailerKioskNeutral.Value;
        private static bool AllGrey => VrSettings.TrailerKioskGrey != null && VrSettings.TrailerKioskGrey.Value;

        // From the menu: shown neutral without a take, again: back.
        public static void Try()
        {
            preview = !preview;
            Plugin.Log.LogInfo($"Trailer kiosk: tried from the menu, {(preview ? "neutral" : "back")}");
        }

        // From VrFrame every frame.
        public static void Update()
        {
            var want = VrTrailerMark.ToolsOn && (preview || (On && VrTrailerMark.Recording));
            if (!want)
            {
                if (active) Restore(VrTrailerMark.Recording ? "Dreh/KioskNeutral off" : "no take, not tried");
                return;
            }
            if (!active || kiosk == null)
            {
                if (Time.unscaledTime < nextSearch) return;
                nextSearch = Time.unscaledTime + 2f;
                if (active) Restore("the kiosk is gone");
                if (!Collect()) return;
                active = true;
            }
            if (!applied || appliedGrey != AllGrey) Apply();
            Keep();
        }

        private static Transform Find()
        {
            foreach (var canvas in Object.FindObjectsOfType<Canvas>())
            {
                if (canvas == null) continue;
                for (var t = canvas.transform; t != null; t = t.parent)
                    if (t.name.StartsWith("PRF_Kiosk", StringComparison.OrdinalIgnoreCase)) return t;
            }
            foreach (var thing in Object.FindObjectsOfType<InteractableObject>())
            {
                if (thing == null) continue;
                for (var t = thing.transform; t != null; t = t.parent)
                    if (t.name.StartsWith("PRF_Kiosk", StringComparison.OrdinalIgnoreCase)) return t;
            }
            return null;
        }

        private static bool Collect()
        {
            Entries.Clear();
            kiosk = Find();
            if (kiosk == null)
            {
                Plugin.Log.LogInfo("Trailer kiosk: no kiosk found (looked for 'PRF_Kiosk…' above the canvases), looking again in 2 s");
                return false;
            }
            var counts = new Dictionary<string, int>();
            void Add(Component c, Way way, string what)
            {
                Entries.Add(new Entry { Thing = c, Way = way });
                counts[what] = counts.TryGetValue(what, out var n) ? n + 1 : 1;
                Plugin.Log.LogInfo($"Trailer kiosk:   {what} '{VrUtil.Path(c.transform)}'{Describe(c)}");
            }
            foreach (var canvas in kiosk.GetComponentsInChildren<Canvas>(true)) Add(canvas, Way.Hidden, "canvas");
            foreach (var light in kiosk.GetComponentsInChildren<Light>(true)) Add(light, Way.Hidden, "light");
            foreach (var behaviour in kiosk.GetComponentsInChildren<Behaviour>(true))
            {
                if (behaviour == null || behaviour is Canvas) continue;
                var type = behaviour.GetType().Name;
                if (type == "VisualEffect") Add(behaviour, Way.Hidden, "effect");
                else if (type == "DecalProjector") Add(behaviour, Way.Hidden, "decal");
            }
            foreach (var renderer in kiosk.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null) continue;
                if (renderer.GetType().Name == "ParticleSystemRenderer" || renderer is LineRenderer || renderer is TrailRenderer || renderer is SpriteRenderer)
                {
                    Add(renderer, Way.Hidden, "effect");
                    continue;
                }
                if (renderer.GetComponent<TMPro.TMP_Text>() != null)
                {
                    Add(renderer, Way.Hidden, "text");
                    continue;
                }
                var materials = renderer.sharedMaterials.Where(m => m != null).ToList();
                if (materials.Count == 0) continue;
                var seeThrough = materials.All(m => m.renderQueue >= 2500 || (m.HasProperty("_SurfaceType") && m.GetFloat("_SurfaceType") > 0.5f));
                var unlit = materials.All(m => m.shader != null && m.shader.name.IndexOf("Unlit", StringComparison.OrdinalIgnoreCase) >= 0);
                if (seeThrough) Add(renderer, Way.Hidden, "see-through");
                else if (unlit) Add(renderer, Way.DarkScreen, "screen");
                else Add(renderer, Way.NoGlow, "body");
            }
            Plugin.Log.LogInfo($"Trailer kiosk: '{VrUtil.Path(kiosk)}' at {kiosk.position}: {string.Join(", ", counts.Select(c => $"{c.Value} {c.Key}"))}");
            return true;
        }

        private static string Describe(Component c)
        {
            if (!(c is Renderer r)) return "";
            var parts = r.sharedMaterials.Where(m => m != null).Select(m =>
            {
                var glow = m.HasProperty("_EmissiveColor") ? m.GetColor("_EmissiveColor") : Color.black;
                return $"{m.name} [{(m.shader != null ? m.shader.name : "-")}, queue {m.renderQueue}{(glow.maxColorComponent > 0.001f ? $", glow {glow}" : "")}]";
            });
            return $" ({(r.enabled ? "drawn" : "not drawn")}): {string.Join("; ", parts)}";
        }

        private static void Apply()
        {
            var first = !applied;
            foreach (var e in Entries)
            {
                if (e.Thing == null) continue;
                if (first)
                {
                    e.WasEnabled = Enabled(e.Thing);
                    if (e.Thing is Renderer r && e.Way != Way.Hidden)
                    {
                        e.Before = new MaterialPropertyBlock();
                        if (r.HasPropertyBlock()) r.GetPropertyBlock(e.Before);
                        else e.Before = null;
                    }
                }
                if (e.Way == Way.Hidden) continue;
                var renderer = (Renderer)e.Thing;
                Block.Clear();
                if (e.Before != null) renderer.GetPropertyBlock(Block);
                Block.SetColor(EmissiveColor, Color.black);
                if (e.Way == Way.DarkScreen)
                {
                    Block.SetColor(UnlitColor, Grey);
                    Block.SetTexture(UnlitColorMap, Texture2D.whiteTexture);
                }
                else if (AllGrey)
                {
                    Block.SetColor(BaseColor, new Color(0.45f, 0.45f, 0.46f, 1f));
                    Block.SetTexture(BaseColorMap, GreyTexture());
                }
                renderer.SetPropertyBlock(Block);
            }
            applied = true;
            appliedGrey = AllGrey;
            Plugin.Log.LogInfo($"Trailer kiosk: neutral{(preview ? " (tried from the menu)" : "")}{(AllGrey ? ", the body all grey" : "")}");
        }

        // Every frame: what the game switches on again stays off.
        private static void Keep()
        {
            foreach (var e in Entries)
                if (e.Way == Way.Hidden && e.Thing != null && Enabled(e.Thing)) SetEnabled(e.Thing, false);
        }

        private static void Restore(string why)
        {
            if (!active && Entries.Count == 0) return;
            var put = 0;
            foreach (var e in Entries)
            {
                if (e.Thing == null) continue;
                if (applied)
                {
                    if (e.Way == Way.Hidden) SetEnabled(e.Thing, e.WasEnabled);
                    else if (e.Thing is Renderer r) r.SetPropertyBlock(e.Before);
                }
                put++;
            }
            if (applied) Plugin.Log.LogInfo($"Trailer kiosk: back as it was ({why}), {put} of {Entries.Count} parts still there");
            Entries.Clear();
            kiosk = null;
            active = applied = false;
            if (why == "unload") preview = false;
        }

        private static bool Enabled(Component c) => c is Renderer r ? r.enabled : c is Behaviour b && b.enabled;

        private static void SetEnabled(Component c, bool on)
        {
            if (c is Renderer r) r.enabled = on;
            else if (c is Behaviour b) b.enabled = on;
        }

        private static Texture2D GreyTexture()
        {
            if (grey != null) return grey;
            grey = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "ShipbreakerVR kiosk grey", hideFlags = HideFlags.HideAndDontSave };
            grey.SetPixels(Enumerable.Repeat(Color.white, 4).ToArray());
            grey.Apply();
            return grey;
        }
    }
}
