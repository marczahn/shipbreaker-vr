using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Xunit;
using Xunit.Abstractions;

namespace ShipbreakerVR.Tests
{
    public class CutterBuildTests
    {
        private readonly ITestOutputHelper output;

        public CutterBuildTests(ITestOutputHelper output) => this.output = output;

        // Local only: the game's cutter and the model built from it in Blender are game data and never in the repo.
        // With SHIPBREAKER_CUTTER_DIR set to the Cutter-Modell folder, the mod's own build of the game's mesh is compared
        // with the Blender script's result (Neue Version\cutter.obj): every corner of it must be there, at the same place
        // and with the same UVs. The normals differ on the game's parts (Blender carried the imported ones along half
        // decoded; the build takes the game's own), so they are only reported, except on the mod's own parts.
        [Fact]
        public void TheBuildMatchesTheBlenderModel()
        {
            var folder = Environment.GetEnvironmentVariable("SHIPBREAKER_CUTTER_DIR");
            if (string.IsNullOrEmpty(folder)) return;
            var game = ObjModel.Parse(File.ReadAllLines(Path.Combine(folder, "Original", "Cutter.obj")));
            var wanted = ObjModel.Parse(File.ReadAllLines(Path.Combine(folder, "Neue Version", "cutter.obj")));
            var built = CutterBuild.Build(game.Vertices, game.Uvs, game.Triangles, game.Normals);
            output.WriteLine(built.Parts);
            Assert.Null(built.Unknown);
            Assert.Equal(wanted.Triangles.Count, built.Triangles.Count);

            var grid = new Dictionary<(int, int, int), List<int>>();
            (int, int, int) Cell(Vector3 p) => ((int)Math.Floor(p.x * 1000f), (int)Math.Floor(p.y * 1000f), (int)Math.Floor(p.z * 1000f));
            for (var i = 0; i < built.Vertices.Count; i++)
            {
                var key = Cell(built.Vertices[i]);
                if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<int>();
                list.Add(i);
            }
            int matched = 0, own = 0, ownBent = 0, gameBent = 0;
            for (var i = 0; i < wanted.Vertices.Count; i++)
            {
                var p = wanted.Vertices[i];
                var c = Cell(p);
                var same = false;
                var isOwn = false;
                var best = 180f;
                for (var dx = -1; dx <= 1; dx++)
                    for (var dy = -1; dy <= 1; dy++)
                        for (var dz = -1; dz <= 1; dz++)
                        {
                            if (!grid.TryGetValue((c.Item1 + dx, c.Item2 + dy, c.Item3 + dz), out var near)) continue;
                            foreach (var j in near)
                            {
                                if ((built.Vertices[j] - p).magnitude > 2e-4f || (built.Uvs[j] - wanted.Uvs[i]).magnitude > 1e-3f) continue;
                                same = true;
                                isOwn |= built.Own[j];
                                best = Math.Min(best, Vector3.Angle(built.Normals[j], wanted.Normals[i]));
                            }
                        }
                if (!same) continue;
                matched++;
                if (isOwn) own++;
                if (best > 10f)
                {
                    if (isOwn) ownBent++;
                    else gameBent++;
                }
            }
            output.WriteLine($"corners {wanted.Vertices.Count}, built at the same place with the same UVs {matched}; normals over 10 degrees off: own parts {ownBent} of {own}, game's parts {gameBent}");
            Assert.True(matched >= wanted.Vertices.Count * 0.999, $"{wanted.Vertices.Count - matched} corners missing");
            Assert.True(ownBent <= own * 0.05, $"{ownBent} normals off on the own parts");
        }

        [Fact]
        public void AnObjFileTurnsIntoUnityAxes()
        {
            var model = ObjModel.Parse(new[] { "v 1 0 0", "v 0 1 0", "v 0 0 1", "vt 0.5 0.25", "vn 1 0 0", "f 1/1/1 2/1/1 3/1/1" });
            Assert.Equal(-1f, model.Vertices[0].x, 3);
            Assert.Equal(0.25f, model.Uvs[0].y, 3);
            Assert.Equal(new[] { 0, 1, 2 }, model.Triangles);
            Assert.Equal(1f, model.Vertices[1].z, 3);
        }

        [Fact]
        public void ATriangleCutInTheMiddleIsMirrored()
        {
            // A triangle across the middle (Unity's x = 0), part of no known piece: its left half (x < 0, the game's
            // left) stays and comes back mirrored, and the new parts are added.
            var built = CutterBuild.Build(
                new[] { new Vector3(-0.1f, 0f, 0f), new Vector3(0.1f, 0f, 0f), new Vector3(0f, 0.1f, 0f) },
                new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 1f) },
                new[] { 0, 2, 1 },
                new[] { Vector3.back, Vector3.back, Vector3.back });
            Assert.Contains("other", built.Parts);
            // Not the game's cutter: said so, and the mod keeps the game's model then.
            Assert.Contains("not known", built.Unknown);
            Assert.Contains("no strut", built.Unknown);
            var maxX = float.MinValue;
            for (var i = 0; i < built.Vertices.Count; i++)
            {
                if (built.Own[i]) continue;
                maxX = Math.Max(maxX, built.Vertices[i].x);
                Assert.Equal(-1f, built.Normals[i].z, 3);
            }
            Assert.Equal(0.1f, maxX, 3);
            Assert.True(built.Triangles.Count / 3 > 1000);
        }
    }
}
