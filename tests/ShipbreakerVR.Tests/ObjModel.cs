using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace ShipbreakerVR.Tests
{
    // A triangulated OBJ file with UVs and normals, turned into Unity's left-handed axes. Only for CutterBuildTests'
    // local comparison with the Blender model; the mod itself reads no model file.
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
