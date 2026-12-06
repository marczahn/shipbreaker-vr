using System;
using System.Collections.Generic;
using System.IO;
using BBI.Unity.Game;
using BepInEx;
using UnityEngine;

namespace ShipbreakerVR
{
    // Bild/NeuerCutter: the new cutter (grip leaning forward as a pistol's, both sides with the left side's detail),
    // built as a shift loads from the game's own SM_CuttingTool_02 (CutterBuild) with the mod's own parts; nothing of
    // the game's is in the mod's files (Raik, 2026-11-28). The rail, the barrel and the beam stay where the game has
    // them. The new UVs lie on a texture twice as wide as the game's: the game's layout left, the right side's own copy
    // right. Each map is the game's own drawn twice side by side on the GPU, with the mod's own paint laid over the
    // color maps (Cutter\Cutter-Farbe.png in the plugin's folder: the right side's fresh paint and markings, the tube's
    // right half, grip, heel and bridge, and the game's unpainted spots, all in colors of its own, clear elsewhere; made
    // locally with Cutter-Modell\Neue Version\Skripte\paint_layer.py) and the new parts kept dark in glow and heat.
    // All of it while the shift loads (Preload).
    internal static class VrCutterModel
    {
        private const string MeshPrefix = "SM_CuttingTool_";
        private const string SourceMesh = "SM_CuttingTool_02";
        private const string PaintFile = "Cutter-Farbe.png";
        private const string BenchCutter = "PRF_HAB_CuttingTool";

        // Of the material's shader graph (Shader Graphs/LynxBlendDamage 1), holding T_CuttingTool_BC_02, _BC_03, _EM_02 and _HeatMap.
        private static readonly string[] Colors = { "Texture2D_DA9BD997", "_BaseColorMap", "_MainTex" };
        private const string Worn = "Texture2D_9D771D85";
        private static readonly string[] Glows = { "Texture2D_9F333178", "Texture2D_AEE920C6", "_EmissiveColorMap" };
        private const string Heat = "Texture2D_D175FDC5";

        private static readonly Dictionary<MeshFilter, (Mesh Mesh, Renderer Renderer, Material Material)> replaced =
            new Dictionary<MeshFilter, (Mesh, Renderer, Material)>();
        private static readonly List<Material> materials = new List<Material>();
        // The dressed copy of each of the game's materials, made once: a new shift's cutter gets the same one.
        private static readonly Dictionary<Material, Material> dressed = new Dictionary<Material, Material>();
        private static readonly List<MeshFilter> goneFilters = new List<MeshFilter>();
        private static readonly List<Material> goneMaterials = new List<Material>();
        private static Mesh mesh;
        private static readonly List<Texture> textures = new List<Texture>();
        private static Texture2D paint;
        private static Texture2D ink;
        private static bool paintRead;
        private static bool failed;
        // The game's mesh is looked for at most once a second until it is loaded.
        private static float nextLook;
        // After this many looks in one game state without finding it, it is looked for only every SlowLook seconds:
        // each look goes through every loaded mesh.
        private const int QuickLooks = 20;
        private const float SlowLook = 10f;
        private static int looks;
        private static GameSession.GameState lookedIn;
        private static Renderer bench;
        private static GameObject benchModel;

        private static string PaintPath => Path.Combine(Paths.PluginPath, "ShipbreakerVR", "Cutter", PaintFile);

        public static bool Wanted => VrSettings.NewCutter.Value && !failed;
        // Whether the model stands in for the game's anywhere now.
        public static bool Shown => replaced.Count > 0 || benchModel != null || bench != null;

        // Builds the model once a shift loads, not as the cutter is first drawn, where the game stood still as the hand
        // took the cutter (Raik 2026-11-28, 0,36 s in the take, then from reading files). Under the loading screen it is
        // not seen. From VrCamera.Update while VR runs outside the Hab (the Hab's workbench builds it there).
        public static void Preload()
        {
            if (mesh != null || failed || !VrSettings.NewCutter.Value) return;
            var state = GameSession.CurrentGameState;
            if (state != GameSession.GameState.LoadingInProgress && state != GameSession.GameState.Gameplay) return;
            Load(null);
        }

        public static void Apply(Transform point)
        {
            foreach (var filter in point.GetComponentsInChildren<MeshFilter>(true))
            {
                var shown = filter.sharedMesh;
                if (shown == null || replaced.ContainsKey(filter) || !shown.name.StartsWith(MeshPrefix)) continue;
                var renderer = filter.GetComponent<Renderer>();
                if (renderer == null || !Load(shown)) return;
                Forget();
                replaced[filter] = (shown, renderer, renderer.sharedMaterial);
                filter.sharedMesh = mesh;
                renderer.sharedMaterial = Dressed(renderer.sharedMaterial);
                Plugin.Log.LogInfo($"Cutter model: {mesh.vertexCount} vertices on '{filter.name}'");
            }
        }

        // The cutter on the Hab's workbench. It may be part of a static batch, so its mesh cannot be swapped: it is hidden, and
        // the new model stands in its place as an object of its own. Runs every frame in the Hab.
        public static void UpdateBench()
        {
            var shown = Wanted;
            if (shown == (benchModel != null)) return;
            if (!shown)
            {
                Restore();
                return;
            }
            var room = VrHab.Room;
            var cutter = room != null ? room.Find(BenchCutter) : null;
            var renderer = cutter != null ? cutter.GetComponent<MeshRenderer>() : null;
            if (renderer == null || !Load(null)) return;
            var filter = renderer.GetComponent<MeshFilter>();
            benchModel = new GameObject("Cutter model");
            benchModel.layer = cutter.gameObject.layer;
            benchModel.transform.SetParent(cutter, false);
            benchModel.AddComponent<MeshFilter>().sharedMesh = mesh;
            var stand = benchModel.AddComponent<MeshRenderer>();
            stand.sharedMaterial = Dressed(renderer.sharedMaterial);
            stand.shadowCastingMode = renderer.shadowCastingMode;
            stand.receiveShadows = renderer.receiveShadows;
            stand.renderingLayerMask = renderer.renderingLayerMask;
            renderer.enabled = false;
            bench = renderer;
            Plugin.Log.LogInfo($"Cutter model: on the workbench instead of '{(filter != null && filter.sharedMesh != null ? filter.sharedMesh.name : "-")}', material '{renderer.sharedMaterial.name}' with shader '{renderer.sharedMaterial.shader.name}', static batch {renderer.isPartOfStaticBatch}, its size {renderer.bounds.size}, new {stand.bounds.size}");
        }

        private static void ClearBench()
        {
            if (bench != null) bench.enabled = true;
            bench = null;
            if (benchModel != null) UnityEngine.Object.Destroy(benchModel);
            benchModel = null;
        }

        // What went with an earlier shift or the Hab is let go of: filters no longer there, and the dressed copies of
        // materials no longer there.
        private static void Forget()
        {
            goneFilters.Clear();
            foreach (var filter in replaced.Keys)
                if (filter == null) goneFilters.Add(filter);
            foreach (var filter in goneFilters) replaced.Remove(filter);
            goneMaterials.Clear();
            foreach (var original in dressed.Keys)
                if (original == null) goneMaterials.Add(original);
            foreach (var original in goneMaterials)
            {
                var copy = dressed[original];
                dressed.Remove(original);
                materials.Remove(copy);
                if (copy != null) UnityEngine.Object.Destroy(copy);
            }
        }

        private static Material Dressed(Material original)
        {
            if (dressed.TryGetValue(original, out var known) && known != null) return known;
            var material = new Material(original);
            var color = Composed(First(original, Colors), Kind.Color);
            foreach (var name in Colors) Set(material, name, color);
            Set(material, Worn, Composed(Map(original, Worn), Kind.Color));
            var glow = Composed(First(original, Glows), Kind.Dark);
            foreach (var name in Glows) Set(material, name, glow);
            Set(material, Heat, Composed(Map(original, Heat), Kind.DarkLinear));
            if (material.HasProperty("_NormalMap")) material.SetTexture("_NormalMap", Texture2D.normalTexture);
            if (material.HasProperty("_MaskMap")) material.SetTexture("_MaskMap", Texture2D.linearGrayTexture);
            materials.Add(material);
            dressed[original] = material;
            DropPaint();
            return material;
        }

        // The maps of the material the game's cutter mesh is shown with, made ready while the shift loads.
        private static void Prepare(Mesh source)
        {
            foreach (var filter in Resources.FindObjectsOfTypeAll<MeshFilter>())
            {
                if (filter.sharedMesh != source) continue;
                var renderer = filter.GetComponent<Renderer>();
                if (renderer == null || renderer.sharedMaterial == null) continue;
                var material = renderer.sharedMaterial;
                // Not a filter shown with a material without the cutter's maps (one had Unity's default material, so
                // nothing was made ready and the first grab stalled, 2026-11-29).
                if (First(material, Colors) == null) continue;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                Composed(First(material, Colors), Kind.Color);
                Composed(Map(material, Worn), Kind.Color);
                Composed(First(material, Glows), Kind.Dark);
                Composed(Map(material, Heat), Kind.DarkLinear);
                DropPaint();
                Plugin.Log.LogInfo($"Cutter model: maps of '{material.name}' made in {clock.ElapsedMilliseconds} ms");
                return;
            }
            Plugin.Log.LogInfo("Cutter model: no material with the cutter's maps loaded yet, they are made as the cutter is first shown");
        }

        private static void Set(Material material, string name, Texture map)
        {
            if (map != null && material.HasProperty(name)) material.SetTexture(name, map);
        }

        private static Texture Map(Material material, string name) => material.HasProperty(name) ? material.GetTexture(name) : null;

        private static Texture First(Material material, string[] names)
        {
            foreach (var name in names)
            {
                var map = Map(material, name);
                if (map != null) return map;
            }
            return null;
        }

        // Color maps get the own paint laid over; glow and heat are kept dark on the new parts.
        private enum Kind { Color, Dark, DarkLinear }

        // The game's map drawn twice side by side, for the new UVs (u 0..0.5 the game's layout, 0.5..1 the right side's
        // copy), and the own paint or the dark places over it. The game's textures cannot be read from the CPU, so this
        // is drawn on the GPU into a render texture with mipmaps; done once per map.
        private static readonly Dictionary<(int, Kind), RenderTexture> composed = new Dictionary<(int, Kind), RenderTexture>();

        private const int SoftMapShrink = 2;

        private static Texture Composed(Texture source, Kind kind)
        {
            if (source == null) return null;
            if (composed.TryGetValue((source.GetInstanceID(), kind), out var known) && known != null) return known;
            var linear = kind == Kind.DarkLinear;
            // Glow and heat at half the game's size (trial, Raik 2026-11-30): soft maps, and each is 11 MB of video
            // memory instead of 45. Only these maps of the new cutter; the game's own cutter keeps the game's textures.
            var shrink = kind == Kind.Color ? 1 : SoftMapShrink;
            int wide = Math.Max(1, source.width / shrink), high = Math.Max(1, source.height / shrink);
            var target = new RenderTexture(wide * 2, high, 0, RenderTextureFormat.ARGB32,
                linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB)
            {
                name = $"{source.name} for the new cutter",
                useMipMap = true,
                autoGenerateMips = true,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = Math.Max(source.anisoLevel, 4),
                hideFlags = HideFlags.HideAndDontSave,
            };
            target.Create();
            var layer = kind == Kind.Color ? Paint() : null;
            var before = RenderTexture.active;
            RenderTexture.active = target;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, target.width, target.height, 0);
            GL.Clear(true, true, Color.black);
            Graphics.DrawTexture(new Rect(0, 0, wide, high), source);
            Graphics.DrawTexture(new Rect(wide, 0, wide, high), source);
            if (layer != null) Graphics.DrawTexture(new Rect(0, 0, target.width, target.height), layer);
            if (kind != Kind.Color)
            {
                // The new parts and the tube's repainted half lie where the game's maps hold something else.
                float sx = target.width / CutterBuild.PaintWidth, sy = target.height / CutterBuild.PaintHeight;
                foreach (var r in CutterBuild.OwnPlaces)
                    Graphics.DrawTexture(new Rect((r.x - 8f) * sx, (r.y - 8f) * sy, (r.width + 16f) * sx, (r.height + 16f) * sy), Ink());
            }
            GL.PopMatrix();
            RenderTexture.active = before;
            composed[(source.GetInstanceID(), kind)] = target;
            textures.Add(target);
            Plugin.Log.LogInfo($"Cutter model: '{source.name}' {source.width}x{source.height} drawn twice side by side at {target.width}x{target.height}{(layer != null ? ", own paint over it" : kind == Kind.Color ? ", without own paint" : ", new parts dark")}");
            return target;
        }

        // The own paint (see above), read once.
        private static Texture2D Paint()
        {
            if (paintRead) return paint;
            paintRead = true;
            try
            {
                var path = PaintPath;
                if (!File.Exists(path))
                {
                    Plugin.Log.LogWarning($"Cutter model: {path} is missing, the right side shows the left side's paint mirrored");
                    return null;
                }
                var image = new Texture2D(2, 2, TextureFormat.RGBA32, true, false) { hideFlags = HideFlags.HideAndDontSave, name = "Cutter paint" };
                // No copy kept in main memory: it is only drawn from.
                if (!image.LoadImage(File.ReadAllBytes(path), true)) throw new InvalidDataException($"cannot read {path}");
                textures.Add(image);
                paint = image;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Cutter model: own paint not read: {e.Message}");
            }
            return paint;
        }

        // The own paint is only needed while maps are drawn (4096x2048 with mipmaps, about 45 MB of video memory): let
        // go of afterwards, and read again should a map ever have to be drawn anew.
        private static void DropPaint()
        {
            if (paint == null) return;
            textures.Remove(paint);
            UnityEngine.Object.Destroy(paint);
            paint = null;
            paintRead = false;
        }

        // The maps drawn for the new cutter, about 45 MB of video memory each (four of them): let go of with the
        // setting off, drawn again when it is switched on.
        private static void FreeMaps()
        {
            if (textures.Count == 0 && composed.Count == 0) return;
            foreach (var image in textures)
                if (image != null) UnityEngine.Object.Destroy(image);
            textures.Clear();
            composed.Clear();
            paint = ink = null;
            paintRead = false;
        }

        private static Texture2D Ink()
        {
            if (ink != null) return ink;
            ink = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            ink.SetPixel(0, 0, Color.black);
            ink.Apply();
            textures.Add(ink);
            return ink;
        }

        // Builds the model from the game's mesh: the one being shown, or the loaded one of that name.
        private static bool Load(Mesh source)
        {
            if (mesh != null) return true;
            if (failed) return false;
            if (source == null || source.name != SourceMesh || !source.isReadable)
            {
                if (Time.unscaledTime < nextLook) return false;
                var state = GameSession.CurrentGameState;
                if (state != lookedIn)
                {
                    lookedIn = state;
                    looks = 0;
                }
                looks++;
                if (looks == QuickLooks + 1)
                    Plugin.Log.LogWarning($"Cutter model: '{SourceMesh}' not loaded after {QuickLooks} looks in {state}, looking only every {SlowLook:0} s now; the game's model stays until then");
                nextLook = Time.unscaledTime + (looks > QuickLooks ? SlowLook : 1f);
                source = null;
                foreach (var candidate in Resources.FindObjectsOfTypeAll<Mesh>())
                    if (candidate.name == SourceMesh)
                    {
                        source = candidate;
                        break;
                    }
                if (source == null) return false;
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                if (!source.isReadable) throw new InvalidOperationException($"'{source.name}' cannot be read");
                var built = CutterBuild.Build(source.vertices, source.uv, source.triangles, source.normals);
                if (built.Unknown != null) throw new InvalidOperationException($"the game's cutter is not the one this was made for: {built.Unknown} ({built.Parts})");
                mesh = new Mesh { name = "Cutter model", hideFlags = HideFlags.HideAndDontSave };
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(built.Vertices);
                mesh.SetNormals(built.Normals);
                mesh.SetUVs(0, built.Uvs);
                mesh.SetTriangles(built.Triangles, 0);
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                Plugin.Log.LogInfo($"Cutter model: built from '{source.name}' ({source.vertexCount} vertices) in {clock.ElapsedMilliseconds} ms, "
                    + $"{built.Vertices.Count} vertices, {built.Triangles.Count / 3} triangles, game state {GameSession.CurrentGameState}; {built.Parts}");
                Prepare(source);
                return true;
            }
            catch (Exception e)
            {
                failed = true;
                mesh = null;
                Plugin.Log.LogWarning($"Cutter model: not built, the game's model stays: {e}");
                return false;
            }
        }

        // The game's model goes back onto the filters (switched off, or on unload).
        public static void Restore()
        {
            ClearBench();
            foreach (var entry in replaced)
            {
                if (entry.Key != null) entry.Key.sharedMesh = entry.Value.Mesh;
                if (entry.Value.Renderer != null) entry.Value.Renderer.sharedMaterial = entry.Value.Material;
            }
            replaced.Clear();
            foreach (var material in materials)
                if (material != null) UnityEngine.Object.Destroy(material);
            materials.Clear();
            dressed.Clear();
            if (!VrSettings.NewCutter.Value) FreeMaps();
        }

        public static void Release()
        {
            Restore();
            if (mesh != null) UnityEngine.Object.Destroy(mesh);
            FreeMaps();
            mesh = null;
        }
    }
}
