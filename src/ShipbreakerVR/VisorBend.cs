using System.Collections.Generic;
using UnityEngine;

namespace ShipbreakerVR
{
    // The visor's HUD hints at the helmet glass's curve (Raik, 2026-12-09: "at least at the corners a little of that
    // rounding"; of the pictures he chose the light one). The HUD's picture is laid onto a fine grid instead of one flat
    // quad, each point of the picture moved towards the middle by its distance from it: a point of the quad (x, y from
    // -0.5 to 0.5) at r from the middle, measured as a share of the half width and height, shows the picture's point
    // r * (1 + bend * r^2) out. So the middle stays as it was and the edges round in, the corners the most. Bend 0: flat.
    internal static class VisorBend
    {
        // The grid has cells about this large, as a share of the quad's width and height.
        private const float Cell = 1f / 32f;

        // Where on the quad the picture's point (x, y, -0.5 to 0.5) lies with that bend.
        public static Vector2 Place(Vector2 picture, float bend)
        {
            if (bend <= 0f) return picture;
            // Solved for the place p with p * (1 + bend * |2p|^2) = picture, a few steps from the picture's point.
            var place = picture;
            for (var i = 0; i < 8; i++) place = picture / (1f + bend * 4f * place.sqrMagnitude);
            return place;
        }

        // That part of the picture (in quad coordinates, -0.5 to 0.5) as a grid of quads, bent; uv maps a point of the
        // picture to the texture's coordinates.
        public static void AddGrid(Rect part, float bend, System.Func<float, float, Vector2> uv, List<Vector3> vertices, List<Vector2> uvs, List<Color> colors, List<int> triangles)
        {
            if (part.width <= 1e-6f || part.height <= 1e-6f) return;
            var columns = bend > 0f ? Mathf.Max(1, Mathf.CeilToInt(part.width / Cell)) : 1;
            var rows = bend > 0f ? Mathf.Max(1, Mathf.CeilToInt(part.height / Cell)) : 1;
            var first = vertices.Count;
            for (var j = 0; j <= rows; j++)
                for (var i = 0; i <= columns; i++)
                {
                    var x = part.xMin + part.width * i / columns;
                    var y = part.yMin + part.height * j / rows;
                    vertices.Add(Place(new Vector2(x, y), bend));
                    uvs.Add(uv(x, y));
                    colors.Add(Color.white);
                }
            for (var j = 0; j < rows; j++)
                for (var i = 0; i < columns; i++)
                {
                    var a = first + j * (columns + 1) + i;
                    var b = a + 1;
                    var c = a + columns + 2;
                    var d = a + columns + 1;
                    triangles.Add(a);
                    triangles.Add(c);
                    triangles.Add(b);
                    triangles.Add(a);
                    triangles.Add(d);
                    triangles.Add(c);
                }
        }
    }
}
