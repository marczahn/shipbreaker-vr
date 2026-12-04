using System.Collections.Generic;
using UnityEngine;

namespace ShipbreakerVR
{
    // The helmet's glass in front of the face (Raik, 2026-12-04), the part of it that needs no engine: where things
    // lie on the pane, how the suit's damage becomes cracks and holes, the cracks' lines and the dust's picture.
    // VrVisorGlass draws them.
    // The pane is a part of a sphere around the head. A place on it is two angles in radians, u to the right and v up,
    // (0, 0) straight ahead.
    internal static class VisorGlass
    {
        // The pane's half width and half height (60 and 50 degrees).
        public const float HalfWidth = 1.05f;
        public const float HalfHeight = 0.87f;
        // More damage than this adds no further crack.
        public const int MaxCracks = 6;
        // The points a hole's rim has around its crack's middle.
        public const int RimSteps = 12;

        // A crack's lines: wide and clear at its middle, thin and faint at their ends.
        private const float WideAt = 0.0024f;
        private const float ThinAt = 0.0007f;
        private const float ClearAt = 0.6f;
        private const float FaintAt = 0.15f;
        // Around each line a wider, far fainter one, as the glass lights up along a crack.
        private const float HaloWidth = 3.5f;
        private const float HaloAlpha = 0.18f;

        // The direction from the head of a place on the pane (x right, y up, z ahead), and back.
        public static Vector3 Direction(float u, float v) => new Vector3(Mathf.Sin(u) * Mathf.Cos(v), Mathf.Sin(v), Mathf.Cos(u) * Mathf.Cos(v));

        public static Vector2 Angles(Vector3 direction)
        {
            var length = direction.magnitude;
            if (length < 1e-6f) return Vector2.zero;
            direction /= length;
            return new Vector2(Mathf.Atan2(direction.x, direction.z), Mathf.Asin(Mathf.Clamp(direction.y, -1f, 1f)));
        }

        // Where a place on the pane lies in its picture (0 to 1 each way).
        public static Vector2 Uv(float u, float v) => new Vector2((u + HalfWidth) / (2f * HalfWidth), (v + HalfHeight) / (2f * HalfHeight));

        // The suit's state as damage of the glass: a crack for each of the suit's points lost, and a hole in the newest
        // ones for each point below those the suit needs to hold its air (the game's SuitInformation.DangerPipCount:
        // below it the game counts the helmet as shattered).
        public struct Damage
        {
            public int Cracks;
            public int Holes;
        }

        public static Damage From(int current, int most, int danger)
        {
            if (most <= 0) return default;
            var cracks = Mathf.Clamp(most - current, 0, MaxCracks);
            var holes = current < danger ? Mathf.Clamp(danger - current, 0, cracks) : 0;
            return new Damage { Cracks = cracks, Holes = holes };
        }

        public class Crack
        {
            public Vector2 At;
            public float Size;
            public int Seed;
            // With a hole: how far its rim is from At, at RimSteps angles around it; else null.
            public float[] Rim;
            public bool Hole => Rim != null;
        }

        // The crack with that number in a shift (seed): around the middle of the view, not in it, each one a good way
        // round from the one before, so they spread over the pane.
        public static Crack Place(int index, int seed, bool hole)
        {
            var random = new System.Random(unchecked(seed * 7919 + index * 104729 + 17));
            var angle = (index * 137.5f + (seed & 0xff) * 1.4f) * Mathf.Deg2Rad;
            var away = Between(random, 0.3f, 0.6f);
            var crack = new Crack
            {
                At = new Vector2(Mathf.Cos(angle) * away, Mathf.Sin(angle) * away * 0.75f),
                Size = Between(random, 0.2f, 0.32f),
                Seed = random.Next(),
            };
            if (hole)
            {
                crack.Rim = new float[RimSteps];
                for (var i = 0; i < RimSteps; i++) crack.Rim[i] = crack.Size * 0.22f * Between(random, 0.75f, 1.15f);
            }
            return crack;
        }

        // How far the hole's rim is from the crack's middle in that direction (an angle in the pane); 0 without a hole.
        public static float RimAt(Crack crack, float angle)
        {
            if (!crack.Hole) return 0f;
            var turn = Mathf.Repeat(angle, 2f * Mathf.PI) / (2f * Mathf.PI) * RimSteps;
            var first = Mathf.FloorToInt(turn) % RimSteps;
            return Mathf.Lerp(crack.Rim[first], crack.Rim[(first + 1) % RimSteps], turn - Mathf.Floor(turn));
        }

        public static bool InHole(Crack crack, Vector2 place)
        {
            if (!crack.Hole) return false;
            var from = place - crack.At;
            return from.magnitude < RimAt(crack, Mathf.Atan2(from.y, from.x));
        }

        public static bool InHole(IList<Crack> cracks, Vector2 place)
        {
            for (var i = 0; i < cracks.Count; i++)
                if (InHole(cracks[i], place)) return true;
            return false;
        }

        // Triangles with a color at each corner, on the pane at the distance 1 from the head.
        public class Lines
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Color> Colors = new List<Color>();
            public readonly List<int> Triangles = new List<int>();

            public void Clear()
            {
                Vertices.Clear();
                Colors.Clear();
                Triangles.Clear();
            }

            // A line from a to b (places on the pane), as wide and as clear at each end as given.
            public void Segment(Vector2 a, Vector2 b, float widthA, float widthB, float alphaA, float alphaB)
            {
                var along = b - a;
                var length = along.magnitude;
                if (length < 1e-6f) return;
                var across = new Vector2(-along.y, along.x) / length;
                var start = Vertices.Count;
                Add(a + across * (widthA * 0.5f), alphaA);
                Add(a - across * (widthA * 0.5f), alphaA);
                Add(b + across * (widthB * 0.5f), alphaB);
                Add(b - across * (widthB * 0.5f), alphaB);
                Triangles.Add(start); Triangles.Add(start + 2); Triangles.Add(start + 1);
                Triangles.Add(start + 1); Triangles.Add(start + 2); Triangles.Add(start + 3);
            }

            private void Add(Vector2 place, float alpha)
            {
                Vertices.Add(Direction(place.x, place.y));
                Colors.Add(new Color(1f, 1f, 1f, alpha));
            }
        }

        // A crack's lines: rays from its middle that wander and fork, a few lines across between neighboring rays as
        // in a spider's web, and with a hole its rim, the rays starting there and nothing inside it.
        public static void Build(Crack crack, Lines into)
        {
            var random = new System.Random(crack.Seed);
            var rays = 7 + random.Next(4);
            var inner = new Vector2?[rays];
            var outer = new Vector2?[rays];
            for (var i = 0; i < rays; i++)
            {
                var angle = (i + Between(random, -0.3f, 0.3f)) * 2f * Mathf.PI / rays;
                var length = crack.Size * Between(random, 0.55f, 1f);
                var from = crack.Hole ? RimAt(crack, angle) : crack.Size * 0.02f;
                Ray(crack, random, into, crack.At + Along(angle) * from, angle, length - from, true, out inner[i], out outer[i]);
            }
            for (var i = 0; i < rays; i++)
            {
                var next = (i + 1) % rays;
                Across(crack, random, into, inner[i], inner[next]);
                Across(crack, random, into, outer[i], outer[next]);
            }
            if (!crack.Hole) return;
            for (var i = 0; i < RimSteps; i++)
            {
                var a = RimPoint(crack, i);
                var b = RimPoint(crack, (i + 1) % RimSteps);
                into.Segment(a, b, WideAt * 1.8f, WideAt * 1.8f, 0.75f, 0.75f);
                into.Segment(a, b, WideAt * 1.8f * HaloWidth, WideAt * 1.8f * HaloWidth, 0.75f * HaloAlpha, 0.75f * HaloAlpha);
            }
        }

        public static Vector2 RimPoint(Crack crack, int step) => crack.At + Along(step * 2f * Mathf.PI / RimSteps) * crack.Rim[step % RimSteps];

        private static void Ray(Crack crack, System.Random random, Lines into, Vector2 from, float angle, float length, bool forks, out Vector2? third, out Vector2? twoThirds)
        {
            third = twoThirds = null;
            if (length <= 0f) return;
            var step = crack.Size * 0.07f;
            var heading = angle;
            var at = from;
            var gone = 0f;
            while (gone < length)
            {
                // Wanders, but keeps to its way out.
                heading = Mathf.Lerp(heading + Between(random, -0.35f, 0.35f), angle, 0.3f);
                var stride = Mathf.Min(step, length - gone);
                var next = at + Along(heading) * stride;
                var share = gone / length;
                var shareNext = (gone + stride) / length;
                var widthA = Mathf.Lerp(WideAt, ThinAt, share) * (forks ? 1f : 0.7f);
                var widthB = Mathf.Lerp(WideAt, ThinAt, shareNext) * (forks ? 1f : 0.7f);
                var alphaA = Mathf.Lerp(ClearAt, FaintAt, share);
                var alphaB = Mathf.Lerp(ClearAt, FaintAt, shareNext);
                into.Segment(at, next, widthA, widthB, alphaA, alphaB);
                into.Segment(at, next, widthA * HaloWidth, widthB * HaloWidth, alphaA * HaloAlpha, alphaB * HaloAlpha);
                if (forks && random.NextDouble() < 0.2)
                {
                    var side = random.Next(2) == 0 ? -1f : 1f;
                    Ray(crack, random, into, next, heading + side * Between(random, 0.5f, 0.9f), length * Between(random, 0.2f, 0.4f), false, out _, out _);
                }
                at = next;
                gone += stride;
                if (third == null && gone >= length * 0.33f) third = at;
                if (twoThirds == null && gone >= length * 0.66f) twoThirds = at;
            }
        }

        private static void Across(Crack crack, System.Random random, Lines into, Vector2? a, Vector2? b)
        {
            var drawn = random.NextDouble() < 0.55;
            if (!drawn || a == null || b == null) return;
            if (InHole(crack, a.Value) || InHole(crack, b.Value) || InHole(crack, (a.Value + b.Value) * 0.5f)) return;
            into.Segment(a.Value, b.Value, ThinAt * 1.3f, ThinAt * 1.3f, 0.3f, 0.3f);
        }

        // The dust on the glass as a picture's alpha (size x size, row by row from the bottom left): a few large soft
        // smears, many fine specks and some short scratches. Made here, from no file.
        public static byte[] Dust(int size, int seed)
        {
            var random = new System.Random(seed);
            var alpha = new float[size * size];
            for (var i = 0; i < 22; i++)
                Blot(alpha, size, Between(random, 0f, size), Between(random, 0f, size), size * Between(random, 0.04f, 0.12f), Between(random, 0.06f, 0.14f));
            var specks = size * size / 300;
            for (var i = 0; i < specks; i++)
                Blot(alpha, size, Between(random, 0f, size), Between(random, 0f, size), Between(random, 0.7f, 2.4f), Between(random, 0.15f, 0.6f));
            for (var i = 0; i < 22; i++)
            {
                var x = Between(random, 0f, size);
                var y = Between(random, 0f, size);
                var way = Along(Between(random, 0f, 2f * Mathf.PI));
                var length = size * Between(random, 0.015f, 0.05f);
                for (var gone = 0f; gone < length; gone += 0.7f)
                    Blot(alpha, size, x + way.x * gone, y + way.y * gone, 0.9f, 0.18f);
            }
            var bytes = new byte[size * size];
            for (var i = 0; i < bytes.Length; i++) bytes[i] = (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha[i]) * 255f);
            return bytes;
        }

        // The dust with nothing where the glass has a hole: no glass, no dust on it.
        public static byte[] WithHoles(byte[] dust, int size, IList<Crack> cracks)
        {
            var cut = (byte[])dust.Clone();
            for (var i = 0; i < cracks.Count; i++)
            {
                var crack = cracks[i];
                if (!crack.Hole) continue;
                var reach = 0f;
                foreach (var rim in crack.Rim) reach = Mathf.Max(reach, rim);
                var low = Pixel(crack.At - Vector2.one * reach, size);
                var high = Pixel(crack.At + Vector2.one * reach, size);
                for (var y = Mathf.Max(0, low.y); y <= Mathf.Min(size - 1, high.y); y++)
                    for (var x = Mathf.Max(0, low.x); x <= Mathf.Min(size - 1, high.x); x++)
                        if (InHole(crack, PlaceOf(x, y, size))) cut[y * size + x] = 0;
            }
            return cut;
        }

        // The place on the pane of a point of its picture, and the point of a place.
        public static Vector2 PlaceOf(int x, int y, int size) =>
            new Vector2(((x + 0.5f) / size * 2f - 1f) * HalfWidth, ((y + 0.5f) / size * 2f - 1f) * HalfHeight);

        public static Vector2Int Pixel(Vector2 place, int size)
        {
            var uv = Uv(place.x, place.y);
            return new Vector2Int(Mathf.FloorToInt(uv.x * size), Mathf.FloorToInt(uv.y * size));
        }

        // How strongly the sun lights the glass up: fully when one looks into it, not at all from the side on or behind.
        public static float SunGain(Vector3 sunInHead)
        {
            var length = sunInHead.magnitude;
            if (length < 1e-6f) return 0f;
            var ahead = sunInHead.z / length;
            return ahead <= 0f ? 0f : ahead * ahead * ahead;
        }

        // Where a reflection of the sun lies on the pane: across the middle of the view from it, as far out as given
        // (1: as far as the sun itself).
        public static Vector3 Ghost(Vector3 sunInHead, float share) => new Vector3(-sunInHead.x * share, -sunInHead.y * share, sunInHead.z).normalized;

        private static void Blot(float[] alpha, int size, float x, float y, float radius, float peak)
        {
            var reach = Mathf.CeilToInt(radius + 1f);
            var left = Mathf.FloorToInt(x);
            var bottom = Mathf.FloorToInt(y);
            for (var py = bottom - reach; py <= bottom + reach; py++)
            {
                if (py < 0 || py >= size) continue;
                for (var px = left - reach; px <= left + reach; px++)
                {
                    if (px < 0 || px >= size) continue;
                    var dx = px + 0.5f - x;
                    var dy = py + 0.5f - y;
                    var share = 1f - (dx * dx + dy * dy) / ((radius + 0.5f) * (radius + 0.5f));
                    if (share <= 0f) continue;
                    alpha[py * size + px] += peak * share * share;
                }
            }
        }

        private static Vector2 Along(float angle) => new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));

        private static float Between(System.Random random, float least, float most) => least + (float)random.NextDouble() * (most - least);
    }
}
