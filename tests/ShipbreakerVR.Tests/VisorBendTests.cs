using System.Collections.Generic;
using UnityEngine;
using Xunit;

namespace ShipbreakerVR.Tests
{
    public class VisorBendTests
    {
        [Fact]
        public void MiddleStaysCornersReachOut()
        {
            Assert.Equal(0f, VisorBend.Place(Vector2.zero, 0.05f).magnitude, 5);
            // Flat without a bend.
            Assert.Equal(0.5f, VisorBend.Place(new Vector2(0.5f, 0.5f), 0f).x, 5);
            var corner = VisorBend.Place(new Vector2(0.5f, 0.5f), 0.05f);
            var edge = VisorBend.Place(new Vector2(0.5f, 0f), 0.05f);
            // The corner goes out further than the middle of an edge, and both a little past the flat quad.
            Assert.True(corner.x > edge.x);
            Assert.True(edge.x > 0.5f && edge.x < 0.55f);
            Assert.Equal(0f, edge.y, 5);
            Assert.Equal(0.55f, corner.x, 4);
            Assert.Equal(0.55f, corner.y, 4);
        }

        [Fact]
        public void GridCoversThePartWithItsTexture()
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            VisorBend.AddGrid(new Rect(-0.5f, -0.5f, 1f, 1f), 0.05f, (x, y) => new Vector2(x + 0.5f, y + 0.5f), vertices, uvs, colors, triangles);
            Assert.Equal(33 * 33, vertices.Count);
            Assert.Equal(32 * 32 * 6, triangles.Count);
            Assert.Equal(new Vector2(0f, 0f), uvs[0]);
            Assert.Equal(new Vector2(1f, 1f), uvs[uvs.Count - 1]);
            // Flat: one quad.
            vertices.Clear();
            triangles.Clear();
            VisorBend.AddGrid(new Rect(-0.5f, -0.5f, 1f, 1f), 0f, (x, y) => new Vector2(x + 0.5f, y + 0.5f), vertices, uvs, colors, triangles);
            Assert.Equal(4, vertices.Count);
            Assert.Equal(6, triangles.Count);
        }
    }
}
