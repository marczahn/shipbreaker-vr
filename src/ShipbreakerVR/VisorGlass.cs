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
        // The small holes a pane has as soon as the suit loses its air.
        public const int LeakHoles = 3;
        // A small hole's rim, as a share of its crack's size.
        private const float SmallHole = 0.06f;
        // The points a hole's rim has around its crack's middle.
        public const int RimSteps = 12;
        // A shattered pane's large hole has more, so its rim is jagged and not a ring of long straight edges.
        public const int LargeRimSteps = 30;

        // A crack's lines: wide and clear at its middle, thin and faint at their ends.
        private const float WideAt = 0.0024f;
        private const float ThinAt = 0.0007f;
        private const float ClearAt = 0.6f;
        private const float FaintAt = 0.15f;
        // Around each line a wider, far fainter one, as the glass lights up along a crack.
        private const float HaloWidth = 3.5f;
        private const float HaloAlpha = 0.18f;
        // The glass is thick (Raik, 2026-12-04: one should sense a pane of 5 mm or more, above all at a hole): its
        // far side lies that much farther from the head, in pane distances (GlassThickness by the pane's distance).
        // What lies there each eye sees at another place, as with a real pane. Where the glass broke its face
        // shows, a little green as a pane's edge is.
        // Seen through glass its far side looks nearer than it is, by the glass's bending of the light (1.5).
        public const float GlassThickness = 0.006f;
        public const float SeenThickness = GlassThickness / 1.5f;
        private static readonly Color EdgeTint = new Color(0.78f, 1f, 0.92f, 1f);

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

        // The suit's state as damage of the glass: a crack for each of the suit's points lost. Below the points the
        // suit needs to hold its air (the game's SuitInformation.DangerPipCount; in the game 2 of 7) it leaks: small
        // holes in the newest cracks, three at once and one more for each further point lost. With no point left
        // the helmet is destroyed. Raik, 2026-12-04: a damaged helmet that loses air and a destroyed one differ;
        // through one large hole all air would be gone at once, so that one is for the destroyed helmet only.
        public struct Damage
        {
            public int Cracks;
            public int Holes;
            // The helmet is destroyed, the suit has no point left: the main crack then is one large hole in the
            // middle of the view.
            public bool Shattered;
        }

        public static Damage From(int current, int most, int danger)
        {
            if (most <= 0) return default;
            var cracks = Mathf.Clamp(most - current, 0, MaxCracks);
            var holes = current < danger ? Mathf.Clamp(danger - current + LeakHoles - 1, 0, cracks) : 0;
            return new Damage { Cracks = cracks, Holes = holes, Shattered = current <= 0 };
        }

        public class Crack
        {
            public Vector2 At;
            public float Size;
            public int Seed;
            // With a hole: how far its rim is from At, at as many angles around it as it has entries; else null.
            public float[] Rim;
            public bool Hole => Rim != null;
        }

        // The crack with that number in a shift (seed). The first is the main one: larger and about in the middle of
        // the view, as one hits with the middle of the helmet (Raik, 2026-12-04). The others lie around the middle,
        // not in it, each one a good way round from the one before, so they spread over the pane.
        // large: the main crack as the large hole of a shattered pane.
        public static Crack Place(int index, int seed, bool hole, bool large = false)
        {
            var random = new System.Random(unchecked(seed * 7919 + index * 104729 + 17));
            var angle = (index * 137.5f + (seed & 0xff) * 1.4f) * Mathf.Deg2Rad;
            var main = index == 0;
            large &= main;
            var away = large ? Between(random, 0.02f, 0.07f) : main ? Between(random, 0.05f, 0.14f) : Between(random, 0.34f, 0.6f);
            var crack = new Crack
            {
                At = new Vector2(Mathf.Cos(angle) * away, Mathf.Sin(angle) * away * 0.75f),
                Size = large ? Between(random, 0.56f, 0.64f) : main ? Between(random, 0.32f, 0.42f) : Between(random, 0.2f, 0.3f),
                Seed = random.Next(),
            };
            if (large)
            {
                // About 20 degrees to each side, its rim jagged.
                // In and out from corner to corner, and here and there a tooth of glass standing into the hole.
                crack.Rim = new float[LargeRimSteps];
                var share = 0.95f;
                for (var i = 0; i < LargeRimSteps; i++)
                {
                    share = Mathf.Lerp(share, Between(random, 0.78f, 1.12f), 0.55f);
                    crack.Rim[i] = crack.Size * 0.6f * (random.NextDouble() < 0.2 ? share * Between(random, 0.72f, 0.86f) : share);
                }
            }
            else if (hole)
            {
                crack.Rim = new float[RimSteps];
                // Raik, 2026-12-04: the single holes of a leaking helmet small, a little more than a pinhead
                // (3 to 4 mm across at the pane's 12 cm).
                for (var i = 0; i < RimSteps; i++) crack.Rim[i] = crack.Size * SmallHole * Between(random, 0.75f, 1.15f);
            }
            return crack;
        }

        // How far the hole's rim is from the crack's middle in that direction (an angle in the pane); 0 without a hole.
        public static float RimAt(Crack crack, float angle)
        {
            if (!crack.Hole) return 0f;
            var steps = crack.Rim.Length;
            var turn = Mathf.Repeat(angle, 2f * Mathf.PI) / (2f * Mathf.PI) * steps;
            var first = Mathf.FloorToInt(turn) % steps;
            return Mathf.Lerp(crack.Rim[first], crack.Rim[(first + 1) % steps], turn - Mathf.Floor(turn));
        }

        public static bool InHole(Crack crack, Vector2 place)
        {
            if (!crack.Hole) return false;
            var from = place - crack.At;
            // No rim reaches as far as the crack's size: most places are done here.
            if (from.sqrMagnitude > crack.Size * crack.Size) return false;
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

            // All the pane's cracks and the one being built: nothing of it is drawn in another one's hole.
            public IList<Crack> All;
            public Crack Own;

            public void Clear()
            {
                Vertices.Clear();
                Colors.Clear();
                Triangles.Clear();
            }

            private bool Gone(Vector2 place)
            {
                if (All == null) return false;
                for (var i = 0; i < All.Count; i++)
                    if (All[i] != Own && InHole(All[i], place)) return true;
                return false;
            }

            // A line from a to b (places on the pane), as wide and as clear at each end as given; far: on the
            // glass's far side, that much farther from the head than the near side (0: on the near side).
            public void Segment(Vector2 a, Vector2 b, float widthA, float widthB, float alphaA, float alphaB, float far = 0f)
            {
                var along = b - a;
                var length = along.magnitude;
                if (length < 1e-6f || Gone((a + b) * 0.5f)) return;
                var across = new Vector2(-along.y, along.x) / length;
                var tint = far > 0f ? EdgeTint : Color.white;
                var start = Vertices.Count;
                Add(a + across * (widthA * 0.5f), alphaA, far, tint);
                Add(a - across * (widthA * 0.5f), alphaA, far, tint);
                Add(b + across * (widthB * 0.5f), alphaB, far, tint);
                Add(b - across * (widthB * 0.5f), alphaB, far, tint);
                Triangles.Add(start); Triangles.Add(start + 2); Triangles.Add(start + 1);
                Triangles.Add(start + 1); Triangles.Add(start + 2); Triangles.Add(start + 3);
            }

            // The face where the glass broke, through its thickness: from a to b on the near side, to c (beside a)
            // and d (beside b) on the far side.
            public void Face(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float far, float near, float farther)
            {
                if (Gone((a + b) * 0.5f)) return;
                var start = Vertices.Count;
                Add(a, near, 0f, EdgeTint);
                Add(b, near, 0f, EdgeTint);
                Add(c, farther, far, EdgeTint);
                Add(d, farther, far, EdgeTint);
                Triangles.Add(start); Triangles.Add(start + 2); Triangles.Add(start + 1);
                Triangles.Add(start + 1); Triangles.Add(start + 2); Triangles.Add(start + 3);
            }

            private void Add(Vector2 place, float alpha, float far, Color tint)
            {
                Vertices.Add(Direction(place.x, place.y) * (1f + far));
                Colors.Add(new Color(tint.r, tint.g, tint.b, alpha));
            }
        }

        // The shares of a ray's length at which lines across to the next ray may start, and how likely each is: many
        // close to the blow, few far out.
        private static readonly float[] AcrossAt = { 0.14f, 0.3f, 0.52f, 0.78f };
        private static readonly float[] AcrossOften = { 0.8f, 0.65f, 0.45f, 0.22f };

        // A crack's lines, as a blow leaves them in a pane: straight rays from its middle that turn in sharp bends
        // and not in curves, a few of them long and most short; a ray splits at a small angle far out; straight lines
        // across between neighboring rays, many close to the middle and few far out, so the pane breaks into
        // wedges; crushed glass at the middle; and each stretch of a line as bright as its face happens to stand to
        // the light. With a hole its rim, the rays starting there and nothing inside it. thick: the glass's
        // thickness in pane distances; a crack then is a narrow band through the glass, standing a little askew,
        // and a hole's rim the broken face of the pane. all: the pane's cracks, to keep out of the others' holes.
        public static void Build(Crack crack, Lines into, float thick = 0f, IList<Crack> all = null)
        {
            into.All = all;
            into.Own = crack;
            var random = new System.Random(crack.Seed);
            var rays = 8 + random.Next(5);
            var marks = new Vector2?[rays][];
            for (var i = 0; i < rays; i++)
            {
                var angle = (i + Between(random, -0.38f, 0.38f)) * 2f * Mathf.PI / rays;
                // Most rays end early, a few run the whole way.
                var reach = Between(random, 0f, 1f);
                var length = crack.Size * Mathf.Lerp(0.35f, 1f, reach * reach);
                var from = crack.Hole ? RimAt(crack, angle) : crack.Size * 0.015f;
                // From a hole every ray runs on a good way.
                if (crack.Hole) length = Mathf.Max(length, from + crack.Size * Between(random, 0.12f, 0.3f));
                marks[i] = new Vector2?[AcrossAt.Length];
                Ray(crack, random, into, crack.At + Along(angle) * from, angle, length - from, 1f, marks[i], thick);
            }
            for (var i = 0; i < rays; i++)
            {
                var next = (i + 1) % rays;
                for (var k = 0; k < AcrossAt.Length; k++)
                    Across(crack, random, into, marks[i][k], marks[next][k], AcrossOften[k], Mathf.Lerp(1.6f, 1f, AcrossAt[k]));
            }
            if (!crack.Hole)
            {
                // The crushed glass where the blow fell: short lines every way, close together.
                var crushed = crack.Size * 0.07f;
                for (var i = 0; i < 14; i++)
                {
                    var a = crack.At + Along(Between(random, 0f, 2f * Mathf.PI)) * (crushed * Between(random, 0f, 1f));
                    var b = a + Along(Between(random, 0f, 2f * Mathf.PI)) * (crushed * Between(random, 0.3f, 0.8f));
                    var clear = ClearAt * Between(random, 0.5f, 1.3f);
                    into.Segment(a, b, WideAt * 0.8f, ThinAt, clear, clear * 0.6f);
                }
                return;
            }
            // The hole's rim. With a thick pane the broken face between its near and its far edge: the far edge
            // lies farther out, by another measure at each corner, as glass breaks in shells and not straight
            // through; each stretch of the face as bright as it happens to stand, and lines down it.
            var steps = crack.Rim.Length;
            var out_ = new float[steps];
            // Around a small hole the far edge stays close, or the broken face would be far wider than the hole.
            for (var i = 0; i < steps; i++) out_[i] = Mathf.Min(thick * Between(random, 0.25f, 1.1f), crack.Rim[i] * 1.2f);
            for (var i = 0; i < steps; i++)
            {
                var j = (i + 1) % steps;
                var a = RimPoint(crack, i);
                var b = RimPoint(crack, j);
                // The rim's line no wider than a small hole leaves room for.
                var least = Mathf.Min(crack.Rim[i], crack.Rim[j]);
                var wide = Mathf.Min(WideAt * 1.8f, least * 0.25f);
                var glow = Mathf.Min(wide * HaloWidth, least * 0.3f);
                into.Segment(a, b, wide, wide, 0.75f, 0.75f);
                into.Segment(a, b, glow, glow, 0.75f * HaloAlpha, 0.75f * HaloAlpha);
                if (thick <= 0f) continue;
                var c = a + (a - crack.At).normalized * out_[i];
                var d = b + (b - crack.At).normalized * out_[j];
                var face = Between(random, 0.1f, 0.32f);
                into.Face(a, b, c, d, thick, face, face * 0.55f);
                into.Segment(c, d, WideAt * 1.1f, WideAt * 1.1f, 0.5f, 0.5f, thick);
                var down = 1 + random.Next(3);
                for (var k = 0; k < down; k++)
                {
                    var share = Between(random, 0.1f, 0.9f);
                    var near = Vector2.Lerp(a, b, share);
                    var farther = Vector2.Lerp(c, d, Mathf.Clamp01(share + Between(random, -0.12f, 0.12f)));
                    var across = (b - a).normalized * (ThinAt * 0.8f);
                    into.Face(near - across, near + across, farther - across, farther + across, thick, 0.4f, 0.2f);
                }
            }
        }

        public static Vector2 RimPoint(Crack crack, int step) => crack.At + Along(step * 2f * Mathf.PI / crack.Rim.Length) * crack.Rim[step % crack.Rim.Length];

        // A ray of a crack: stretches of several steps, each straight, with a sharp bend between them. width is its
        // share of a full ray's width (a branch is thinner); marks takes the places at the shares AcrossAt, or is
        // null for a branch, which also does not split again.
        private static void Ray(Crack crack, System.Random random, Lines into, Vector2 from, float angle, float length, float width, Vector2?[] marks, float thick)
        {
            if (length <= 0f) return;
            var step = crack.Size * 0.05f;
            var heading = angle + Between(random, -0.08f, 0.08f);
            var at = from;
            var gone = 0f;
            var straight = 0;
            var facet = Between(random, 0.55f, 1.3f);
            // How far to its side the crack comes out on the glass's far side.
            var lean = thick * Between(random, -0.35f, 0.35f);
            var split = false;
            while (gone < length)
            {
                if (straight <= 0)
                {
                    // A bend: to one side, but never far from its way out; and another face to the light.
                    heading = Mathf.Lerp(heading + Between(random, -0.42f, 0.42f), angle, 0.45f);
                    straight = 2 + random.Next(4);
                    facet = Between(random, 0.55f, 1.3f);
                    lean = Mathf.Lerp(lean, thick * Between(random, -0.35f, 0.35f), 0.5f);
                }
                straight--;
                var stride = Mathf.Min(step, length - gone);
                var next = at + Along(heading) * stride;
                var share = gone / length;
                var shareNext = (gone + stride) / length;
                var widthA = Mathf.Lerp(WideAt, ThinAt, share) * width;
                var widthB = Mathf.Lerp(WideAt, ThinAt, shareNext) * width;
                var alphaA = Mathf.Lerp(ClearAt, FaintAt, share) * facet;
                var alphaB = Mathf.Lerp(ClearAt, FaintAt, shareNext) * facet;
                into.Segment(at, next, widthA, widthB, alphaA, alphaB);
                into.Segment(at, next, widthA * HaloWidth, widthB * HaloWidth, alphaA * HaloAlpha, alphaB * HaloAlpha);
                if (thick > 0f)
                {
                    // The crack through the glass: a faint band to its line on the far side.
                    var side = new Vector2(-Mathf.Sin(heading), Mathf.Cos(heading)) * lean;
                    into.Face(at, next, at + side, next + side, thick, alphaA * 0.14f, alphaB * 0.05f);
                    into.Segment(at + side, next + side, widthA * 0.6f, widthB * 0.6f, alphaA * 0.3f, alphaB * 0.3f, thick);
                }
                at = next;
                gone += stride;
                if (marks != null)
                {
                    for (var k = 0; k < marks.Length; k++)
                        if (marks[k] == null && gone >= length * AcrossAt[k]) marks[k] = at;
                    // Far out a ray may split in two, at a small angle.
                    if (!split && shareNext > 0.35f && shareNext < 0.8f && random.NextDouble() < 0.14)
                    {
                        split = true;
                        var side = random.Next(2) == 0 ? -1f : 1f;
                        Ray(crack, random, into, at, heading + side * Between(random, 0.22f, 0.5f), (length - gone) * Between(random, 0.5f, 0.95f), width * Mathf.Lerp(1f, 0.6f, shareNext), null, thick);
                    }
                }
            }
        }

        private static void Across(Crack crack, System.Random random, Lines into, Vector2? a, Vector2? b, float often, float wide)
        {
            var drawn = random.NextDouble() < often;
            var clear = Between(random, 0.2f, 0.42f);
            if (!drawn || a == null || b == null) return;
            if (InHole(crack, a.Value) || InHole(crack, b.Value) || InHole(crack, (a.Value + b.Value) * 0.5f)) return;
            // Not far across, and not straight through a large hole's corner.
            if ((b.Value - a.Value).magnitude > crack.Size * 0.5f) return;
            if (InHole(crack, Vector2.Lerp(a.Value, b.Value, 0.25f)) || InHole(crack, Vector2.Lerp(a.Value, b.Value, 0.75f))) return;
            into.Segment(a.Value, b.Value, ThinAt * 1.3f * wide, ThinAt * 1.3f * wide, clear, clear);
        }

        // The dust on the glass as a picture's alpha (size x size, row by row from the bottom left), laid over the
        // pane several times (VrVisorGlass), so it has to meet itself at its edges. Raik, 2026-12-04, after the first
        // look: far finer and far less of it. So only specks about a point of the picture wide, few of them, and a
        // handful of hair-thin short scratches; no smears. Made here, from no file.
        public static byte[] Dust(int size, int seed)
        {
            var random = new System.Random(seed);
            var alpha = new float[size * size];
            var specks = size * size / 900;
            for (var i = 0; i < specks; i++)
                Blot(alpha, size, Between(random, 0f, size), Between(random, 0f, size), Between(random, 0.2f, 0.75f), Between(random, 0.25f, 1f));
            for (var i = 0; i < 5; i++)
            {
                var x = Between(random, 0f, size);
                var y = Between(random, 0f, size);
                var way = Along(Between(random, 0f, 2f * Mathf.PI));
                var length = size * Between(random, 0.01f, 0.03f);
                for (var gone = 0f; gone < length; gone += 0.6f)
                    Blot(alpha, size, x + way.x * gone, y + way.y * gone, 0.25f, 0.2f);
            }
            return Bytes(alpha);
        }

        // Where the sun is seen on the pane from an eye (both in the head's frame, the pane's distance from the head
        // as 1): where the eye's line towards the sun goes through the pane. The eyes sit off the pane's middle, so on
        // a near pane that is a different place for each eye; drawn at one place for both, the reflection would stand
        // beside the sun for both of them.
        public static Vector3 SunPoint(Vector3 eye, Vector3 toSun)
        {
            var length = toSun.magnitude;
            if (length < 1e-6f) return Vector3.forward;
            toSun /= length;
            var along = Vector3.Dot(eye, toSun);
            var inside = along * along - (eye.sqrMagnitude - 1f);
            if (inside <= 0f) return toSun;
            return (eye + toSun * (-along + Mathf.Sqrt(inside))).normalized;
        }

        // How brightly the dust at a place of the pane lights up for the sun seen at another: strongly close around
        // it, a little in a wide ring, nothing far from it. Dust scatters light mostly onwards, so it shines where
        // one looks nearly into the light.
        public static float Lit(Vector3 direction, Vector3 sunPoint)
        {
            var angle = Mathf.Acos(Mathf.Clamp(Vector3.Dot(direction, sunPoint), -1f, 1f));
            var near = angle / 0.22f;
            var wide = angle / 0.7f;
            return Mathf.Min(1f, Mathf.Exp(-near * near) + 0.06f * Mathf.Exp(-wide * wide));
        }

        // How much of the sun's reflection shows for where the sun stands (in the head's frame): all of it ahead,
        // fading out as it goes to the side, none from behind.
        public static float SunGain(Vector3 sunInHead)
        {
            var length = sunInHead.magnitude;
            if (length < 1e-6f) return 0f;
            return Mathf.Clamp01(sunInHead.z / length * 2.5f);
        }

        // Where a reflection of the sun lies on the pane: across the middle of the view from it, as far out as given
        // (1: as far as the sun itself; below 0: on the sun's own side).
        public static Vector3 Ghost(Vector3 sunPoint, float share) => new Vector3(-sunPoint.x * share, -sunPoint.y * share, Mathf.Max(sunPoint.z, 0.2f)).normalized;

        // The pictures the sun's reflection is made of, each a square's alpha, bright in the middle and nothing at its
        // edge. A soft glow.
        public static byte[] Glow(int size)
        {
            var alpha = new float[size * size];
            Each(size, (i, far, angle) =>
            {
                var share = Mathf.Clamp01(1f - far);
                alpha[i] = share * share;
            });
            return Bytes(alpha);
        }

        // The sun's star: a bright core, a bloom around it and rays of different length and strength, as a lens or a
        // scratched pane draws them.
        public static byte[] Star(int size, int seed)
        {
            var random = new System.Random(seed);
            const int rays = 18;
            var at = new float[rays];
            var width = new float[rays];
            var reach = new float[rays];
            var strength = new float[rays];
            for (var k = 0; k < rays; k++)
            {
                at[k] = (k + Between(random, -0.35f, 0.35f)) * 2f * Mathf.PI / rays;
                width[k] = Between(random, 0.012f, 0.04f);
                reach[k] = Between(random, 0.35f, 1f);
                strength[k] = Between(random, 0.25f, 1f);
            }
            var alpha = new float[size * size];
            Each(size, (i, far, angle) =>
            {
                if (far >= 1f) return;
                var core = Mathf.Exp(-(far / 0.05f) * (far / 0.05f));
                var bloom = 0.3f * Mathf.Exp(-(far / 0.22f) * (far / 0.22f));
                var beams = 0f;
                for (var k = 0; k < rays; k++)
                {
                    var off = Mathf.Abs(Mathf.DeltaAngle(angle * Mathf.Rad2Deg, at[k] * Mathf.Rad2Deg)) * Mathf.Deg2Rad;
                    // A ray keeps its width in the picture, so it is a wider angle near the middle.
                    var across = off * Mathf.Max(far, 0.02f) / width[k];
                    if (across > 3f || far > reach[k]) continue;
                    var along = 1f - far / reach[k];
                    beams += strength[k] * Mathf.Exp(-across * across) * along * along;
                }
                alpha[i] = (core + bloom + 0.55f * beams) * Mathf.Clamp01((1f - far) * 6f);
            });
            return Bytes(alpha);
        }

        // A thin ring of light, as the halo around the sun.
        public static byte[] Ring(int size, float middle = 0.82f)
        {
            var alpha = new float[size * size];
            Each(size, (i, far, angle) =>
            {
                var off = (far - middle) / 0.045f;
                alpha[i] = Mathf.Exp(-off * off) + (far < middle ? 0.06f * far : 0f);
            });
            return Bytes(alpha);
        }

        // A six-sided disc, brighter at its rim: the shape a lens's aperture gives its reflections.
        public static byte[] Hexagon(int size)
        {
            var alpha = new float[size * size];
            for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var px = Mathf.Abs((x + 0.5f) / size * 2f - 1f);
                    var py = Mathf.Abs((y + 0.5f) / size * 2f - 1f);
                    var far = Mathf.Max(px, px * 0.5f + py * 0.8660254f) / 0.86f;
                    if (far >= 1f) continue;
                    var rim = far * far * far * far;
                    alpha[y * size + x] = (0.3f + 0.7f * rim) * Mathf.Clamp01((1f - far) * 14f);
                }
            return Bytes(alpha);
        }

        // The glass lit by the sun, for drawing that adds light to the picture (VrVisorGlass, with a shader that adds).
        // Glass scatters a little of the light that goes through it: most of it close around the sun, less and less
        // far from it, but never quite nothing, so the whole pane lifts a little as one looks towards the sun. 1 on
        // the sun. Made of two fractions over 1 - cos of the angle, as it runs for every corner of the pane each frame.
        // Raik, 2026-12-07: the glass in the sun still looked milky, the view clearly flatter than with the glass off;
        // the wide part halved (0.15 before), the glow close around the sun as it was.
        public static float Veil(Vector3 direction, Vector3 sunPoint)
        {
            var off = Mathf.Max(0f, 1f - Vector3.Dot(direction, sunPoint));
            var wide = 1f + off / 0.04f;
            return 0.925f / (1f + off / 0.004f) + 0.075f / (wide * wide);
        }

        // The sheen towards the pane's rim, where one looks through the glass at a flat angle: none over the middle
        // of the pane, rising to its rim. rim: how far a place is from the nearest edge, 0 at it and 1 in the middle.
        public static float Sheen(float rim)
        {
            var share = 1f - Mathf.Clamp01(rim / 0.4f);
            return share * share;
        }

        // How far a place on the pane is from its nearest edge: 0 at the edge, 1 in the middle, below 0 off the pane.
        public static float Rim(float u, float v) => Mathf.Min(1f - Mathf.Abs(u) / HalfWidth, 1f - Mathf.Abs(v) / HalfHeight);

        // How much glass a place of the pane has by its edge alone: all of it, fading out to the rim so the pane has
        // no edge one could see.
        public static float Pane(float rim) => Mathf.Clamp01(rim * 6f);

        // The share of light the glass's own haze has in its picture (Glass), 0 to 1.
        public const float Haze = 0.3f;

        // The glass's picture for adding light: a haze with a fine grain everywhere (what makes the lit glass a
        // surface and keeps wide, faint light from showing steps), the dust's specks far brighter in it, and a few
        // hair-thin short scratches. Laid over the pane several times, so it meets itself at its edges.
        public static byte[] Glass(int size, int seed)
        {
            var random = new System.Random(seed);
            var alpha = new float[size * size];
            for (var i = 0; i < alpha.Length; i++) alpha[i] = Haze + Between(random, -0.07f, 0.07f);
            var specks = size * size / 700;
            for (var i = 0; i < specks; i++)
                Blot(alpha, size, Between(random, 0f, size), Between(random, 0f, size), Between(random, 0.2f, 0.75f), Between(random, 0.25f, 1f));
            for (var i = 0; i < 8; i++)
                Scratch(alpha, size, random, Between(random, 0f, 2f * Mathf.PI), 0.01f, 0.03f, 0.3f);
            return Bytes(alpha);
        }

        // Fine scratches that run about one way (angle, 15 degrees to either side), on nothing. A scratch lights up
        // when the light comes from across it, so the pane has several of these pictures, each for its own way, and
        // around the sun those light up whose scratches run around it (VrVisorGlass): the rings of fine lines one
        // sees around a light through a used pane. Meets itself at its edges.
        public static byte[] Scratches(int size, int seed, float angle)
        {
            var random = new System.Random(seed);
            var alpha = new float[size * size];
            var count = size * size / 3250;
            for (var i = 0; i < count; i++)
            {
                var peak = Between(random, 0.3f, 1f);
                Scratch(alpha, size, random, angle + Between(random, -0.26f, 0.26f), 0.02f, 0.12f, peak * peak);
            }
            return Bytes(alpha);
        }

        // A hair-thin line added to the picture, fading out at both ends.
        private static void Scratch(float[] alpha, int size, System.Random random, float angle, float shortest, float longest, float peak)
        {
            var x = Between(random, 0f, size);
            var y = Between(random, 0f, size);
            var way = Along(angle);
            var length = size * Between(random, shortest, longest);
            for (var gone = 0f; gone < length; gone += 0.5f)
            {
                var end = Mathf.Clamp01(Mathf.Min(gone, length - gone) / (length * 0.3f));
                Blot(alpha, size, x + way.x * gone, y + way.y * gone, 0.2f, peak * end * 0.5f);
            }
        }

        // The sun's glare in the glass: a core, a bloom with a long tail, and a great many fine needles of light of
        // different length and strength outwards from it, a few wide soft ones under them. The needles are as many
        // as fit a point of the picture apart only away from the middle, so they come in from there.
        public static byte[] Glare(int size, int seed)
        {
            var random = new System.Random(seed);
            var wide = Needles(random, 72, 2f);
            var fine = Needles(random, 360, 4f);
            var wideReach = Reaches(random, 72);
            var fineReach = Reaches(random, 360);
            var alpha = new float[size * size];
            Each(size, (i, far, angle) =>
            {
                if (far >= 1f) return;
                var core = Mathf.Exp(-(far / 0.035f) * (far / 0.035f));
                var bloom = 0.35f / (1f + (far / 0.06f) * (far / 0.06f));
                var turn = Mathf.Repeat(angle / (2f * Mathf.PI), 1f);
                var rays = 0.35f * Ray(wide, wideReach, turn, far)
                    + Mathf.Clamp01((far - 0.18f) / 0.2f) * Ray(fine, fineReach, turn, far);
                // Out to nothing at the picture's edge without a rim one could see.
                var inside = 1f - far;
                alpha[i] = (core + bloom + rays) * inside * inside * (3f - 2f * inside);
            });
            return Bytes(alpha);
        }

        private static float[] Needles(System.Random random, int count, float power)
        {
            var needles = new float[count];
            for (var i = 0; i < count; i++) needles[i] = Mathf.Pow((float)random.NextDouble(), power);
            return needles;
        }

        private static float[] Reaches(System.Random random, int count)
        {
            var reaches = new float[count];
            for (var i = 0; i < count; i++) reaches[i] = Between(random, 0.3f, 1f);
            return reaches;
        }

        // The needles' light at a turn around the middle (0 to 1) and a distance from it.
        private static float Ray(float[] needles, float[] reaches, float turn, float far)
        {
            var at = turn * needles.Length;
            var first = Mathf.FloorToInt(at) % needles.Length;
            var next = (first + 1) % needles.Length;
            var share = at - Mathf.Floor(at);
            var along = Mathf.Clamp01(1f - far / Mathf.Lerp(reaches[first], reaches[next], share));
            return Mathf.Lerp(needles[first], needles[next], share) * along * along;
        }

        // Every point of a square picture: its number, how far it is from the middle (1 at the middle of an edge) and
        // its angle around the middle.
        private static void Each(int size, System.Action<int, float, float> point)
        {
            for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var dx = (x + 0.5f) / size * 2f - 1f;
                    var dy = (y + 0.5f) / size * 2f - 1f;
                    point(y * size + x, Mathf.Sqrt(dx * dx + dy * dy), Mathf.Atan2(dy, dx));
                }
        }

        private static byte[] Bytes(float[] alpha)
        {
            var bytes = new byte[alpha.Length];
            for (var i = 0; i < bytes.Length; i++) bytes[i] = (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha[i]) * 255f);
            return bytes;
        }

        // A soft dot added to the picture; what falls over an edge comes in again at the other side.
        private static void Blot(float[] alpha, int size, float x, float y, float radius, float peak)
        {
            var reach = Mathf.CeilToInt(radius + 1f);
            var left = Mathf.FloorToInt(x);
            var bottom = Mathf.FloorToInt(y);
            for (var py = bottom - reach; py <= bottom + reach; py++)
                for (var px = left - reach; px <= left + reach; px++)
                {
                    var dx = px + 0.5f - x;
                    var dy = py + 0.5f - y;
                    var share = 1f - (dx * dx + dy * dy) / ((radius + 0.5f) * (radius + 0.5f));
                    if (share <= 0f) continue;
                    alpha[((py % size + size) % size) * size + (px % size + size) % size] += peak * share * share;
                }
        }

        private static Vector2 Along(float angle) => new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));

        private static float Between(System.Random random, float least, float most) => least + (float)random.NextDouble() * (most - least);
    }
}
