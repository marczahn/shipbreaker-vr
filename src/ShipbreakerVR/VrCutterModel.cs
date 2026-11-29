using System;
using System.Collections.Generic;
using System.Globalization;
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
        private static Mesh mesh;
        private static readonly List<Texture> textures = new List<Texture>();
        private static Texture2D paint;
        private static Texture2D ink;
        private static bool paintRead;
        private static bool failed;
        // The game's mesh is looked for at most once a second until it is loaded.
        private static float nextLook;
        private static Renderer bench;
        private static GameObject benchModel;

        private static string PaintPath => Path.Combine(Paths.PluginPath, "ShipbreakerVR", "Cutter", PaintFile);

        public static bool Wanted => VrSettings.NewCutter.Value && !failed;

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
                ClearBench();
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

        private static Material Dressed(Material original)
        {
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
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var material = renderer.sharedMaterial;
                Composed(First(material, Colors), Kind.Color);
                Composed(Map(material, Worn), Kind.Color);
                Composed(First(material, Glows), Kind.Dark);
                Composed(Map(material, Heat), Kind.DarkLinear);
                Plugin.Log.LogInfo($"Cutter model: maps of '{material.name}' made in {clock.ElapsedMilliseconds} ms");
                return;
            }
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

        private static Texture Composed(Texture source, Kind kind)
        {
            if (source == null) return null;
            if (composed.TryGetValue((source.GetInstanceID(), kind), out var known) && known != null) return known;
            var linear = kind == Kind.DarkLinear;
            var target = new RenderTexture(source.width * 2, source.height, 0, RenderTextureFormat.ARGB32,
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
            Graphics.DrawTexture(new Rect(0, 0, source.width, source.height), source);
            Graphics.DrawTexture(new Rect(source.width, 0, source.width, source.height), source);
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
            Plugin.Log.LogInfo($"Cutter model: '{source.name}' {source.width}x{source.height} drawn twice side by side{(layer != null ? ", own paint over it" : kind == Kind.Color ? ", without own paint" : ", new parts dark")}");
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
                if (!image.LoadImage(File.ReadAllBytes(path))) throw new InvalidDataException($"cannot read {path}");
                textures.Add(image);
                paint = image;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Cutter model: own paint not read: {e.Message}");
            }
            return paint;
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
                nextLook = Time.unscaledTime + 1f;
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
        }

        public static void Release()
        {
            Restore();
            if (mesh != null) UnityEngine.Object.Destroy(mesh);
            foreach (var image in textures)
                if (image != null) UnityEngine.Object.Destroy(image);
            textures.Clear();
            composed.Clear();
            paint = ink = null;
            paintRead = false;
            mesh = null;
        }
    }

    // A triangulated OBJ file with UVs and normals, turned into Unity's left-handed axes as the game's own export does.
    internal sealed class ObjModel
    {
        public readonly List<Vector3> Vertices = new List<Vector3>();
        public readonly List<Vector3> Normals = new List<Vector3>();
        public readonly List<Vector2> Uvs = new List<Vector2>();
        public readonly List<int> Triangles = new List<int>();

        public static ObjModel Parse(IEnumerable<string> lines)
        {
            var positions = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var model = new ObjModel();
            var seen = new Dictionary<string, int>();
            foreach (var line in lines)
            {
                var parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0) continue;
                switch (parts[0])
                {
                    case "v": positions.Add(new Vector3(-Number(parts[1]), Number(parts[2]), Number(parts[3]))); break;
                    case "vn": normals.Add(new Vector3(-Number(parts[1]), Number(parts[2]), Number(parts[3]))); break;
                    case "vt": uvs.Add(new Vector2(Number(parts[1]), Number(parts[2]))); break;
                    case "f":
                        if (parts.Length != 4) throw new InvalidDataException("the model has faces that are not triangles");
                        // Mirroring x turned the faces around.
                        foreach (var corner in new[] { parts[1], parts[3], parts[2] })
                            model.Triangles.Add(model.Corner(corner, seen, positions, uvs, normals));
                        break;
                }
            }
            return model;
        }

        private int Corner(string corner, Dictionary<string, int> seen, List<Vector3> positions, List<Vector2> uvs, List<Vector3> normals)
        {
            if (seen.TryGetValue(corner, out var index)) return index;
            var parts = corner.Split('/');
            if (parts.Length != 3) throw new InvalidDataException("the model needs UVs and normals");
            index = Vertices.Count;
            Vertices.Add(positions[int.Parse(parts[0]) - 1]);
            Uvs.Add(uvs[int.Parse(parts[1]) - 1]);
            Normals.Add(normals[int.Parse(parts[2]) - 1]);
            seen[corner] = index;
            return index;
        }

        private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);
    }
}
