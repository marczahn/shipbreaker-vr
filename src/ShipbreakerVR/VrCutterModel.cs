using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BepInEx;
using UnityEngine;

namespace ShipbreakerVR
{
    // Bild/NeuerCutter: a model of one's own for the cutter, from cutter.obj and cutter.png in BepInEx\ShipbreakerVR-Modelle,
    // in the axes and size of SM_CuttingTool_02 (muzzle at +z). Without those files the game's model stays. The rail,
    // the barrel and the beam stay where the game has them; the file's model is placed to meet them. The game's maps
    // for glow and heat follow its own model's UVs, so they go black here.
    internal static class VrCutterModel
    {
        private const string MeshPrefix = "SM_CuttingTool_";
        private const string ModelFile = "cutter.obj";
        private const string TextureFile = "cutter.png";
        private const string BenchCutter = "PRF_HAB_CuttingTool";

        // Of the material's shader graph (Shader Graphs/LynxBlendDamage 1): the two base colors, then glow and heat.
        private static readonly string[] Colors = { "Texture2D_DA9BD997", "Texture2D_9D771D85", "_BaseColorMap", "_MainTex" };
        private static readonly string[] Glows = { "Texture2D_9F333178", "Texture2D_AEE920C6", "Texture2D_D175FDC5", "_EmissiveColorMap" };

        private static readonly Dictionary<MeshFilter, (Mesh Mesh, Renderer Renderer, Material Material)> replaced =
            new Dictionary<MeshFilter, (Mesh, Renderer, Material)>();
        private static readonly List<Material> materials = new List<Material>();
        private static Mesh mesh;
        private static Texture2D texture;
        private static bool failed;
        private static Renderer bench;
        private static GameObject benchModel;

        private static string Folder => Path.Combine(Paths.BepInExRootPath, "ShipbreakerVR-Modelle");

        public static bool Wanted => VrSettings.NewCutter.Value && !failed;

        public static void Apply(Transform point)
        {
            foreach (var filter in point.GetComponentsInChildren<MeshFilter>(true))
            {
                var shown = filter.sharedMesh;
                if (shown == null || replaced.ContainsKey(filter) || !shown.name.StartsWith(MeshPrefix)) continue;
                var renderer = filter.GetComponent<Renderer>();
                if (renderer == null || !Load()) return;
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
            if (renderer == null || !Load()) return;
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
            foreach (var color in Colors)
                if (material.HasProperty(color)) material.SetTexture(color, texture);
            foreach (var glow in Glows)
                if (material.HasProperty(glow)) material.SetTexture(glow, Texture2D.blackTexture);
            if (material.HasProperty("_NormalMap")) material.SetTexture("_NormalMap", Texture2D.normalTexture);
            if (material.HasProperty("_MaskMap")) material.SetTexture("_MaskMap", Texture2D.linearGrayTexture);
            materials.Add(material);
            return material;
        }

        private static bool Load()
        {
            if (mesh != null) return true;
            try
            {
                var model = Path.Combine(Folder, ModelFile);
                var picture = Path.Combine(Folder, TextureFile);
                if (!File.Exists(model) || !File.Exists(picture))
                {
                    failed = true;
                    Plugin.Log.LogInfo($"Cutter model: nothing in {Folder}, the game's model stays");
                    return false;
                }
                var image = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                if (!image.LoadImage(File.ReadAllBytes(picture))) throw new InvalidDataException($"cannot read {picture}");
                image.hideFlags = HideFlags.HideAndDontSave;
                texture = image;
                var data = ObjModel.Parse(File.ReadAllLines(model));
                mesh = new Mesh { name = "Cutter model", hideFlags = HideFlags.HideAndDontSave };
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(data.Vertices);
                mesh.SetNormals(data.Normals);
                mesh.SetUVs(0, data.Uvs);
                mesh.SetTriangles(data.Triangles, 0);
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                return true;
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogWarning($"Cutter model: {e.Message}");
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
            if (texture != null) UnityEngine.Object.Destroy(texture);
            mesh = null;
            texture = null;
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
