using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShipbreakerVR
{
    // The new cutter's mesh, built from the game's own SM_CuttingTool_02 as it is loaded (VrCutterModel), so that nothing
    // of the game's goes into the mod's files (Raik, 2026-11-28: "a build command that builds the cutter from the
    // game's original with our additional information"). The same steps as the Blender script it was designed with
    // (Cutter-Modell\Neue Version\Skripte\build.py, kept locally): the game's parts are found by their bounds; the strut
    // and the handle's coarse rear piece go; the left half is kept and mirrored onto the right, its UVs moved one tile
    // to the right (u 1..2, the right side's own paint); the tube keeps its own right half, whose outside gets UVs of
    // its own; then the mod's own parts are added, all from numbers: the grip, the heel under it and the bridge above it.
    // Normals as Blender's: smooth, split at edges sharper than 38 degrees. Engine-free apart from the vector types.
    //
    // Axes: the work is done in the script's (Blender's) axes, +X the game's left side, -Y the muzzle, +Z up; the game's
    // mesh comes in and goes out in its own (Unity's), +x right, +z muzzle, +y up: X = -x, Y = -z, Z = y.
    internal static class CutterBuild
    {
        public sealed class Result
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Vector2> Uvs = new List<Vector2>();
            public readonly List<int> Triangles = new List<int>();
            // Per vertex: whether it belongs to the mod's own parts (grip, heel, bridge).
            public readonly List<bool> Own = new List<bool>();
            public string Parts;
            // What is wrong with the game's mesh for this build (a part not known, or one of those the build works on
            // missing), or null. The game's cutter may change with an update: the caller keeps the game's model then.
            public string Unknown;
        }

        // The game's parts the build takes away, cuts or leaves whole on purpose.
        private static readonly string[] Needed = { "strut", "handle", "tube" };

        private const float SharpAngle = 38f;

        // Places in the 4096x2048 paint (pixels, y down) for the new UVs, as in build.py.
        private const float Tile = 2048f;
        private static Vector4 RectUv(float x0, float y0, float x1, float y1) => new Vector4(x0 / Tile, 1f - y1 / Tile, x1 / Tile, 1f - y0 / Tile);
        private static readonly Vector4 RectTube = RectUv(2720, 502, 3070, 802);
        private static readonly Vector4 RectGrip = RectUv(3086, 502, 3306, 742);
        private static readonly Vector4 RectBridgeL = RectUv(3322, 502, 3674, 582);
        private static readonly Vector4 RectBridgeR = RectUv(3322, 592, 3674, 672);
        private static readonly Vector4 RectHeelL = RectUv(3690, 502, 3830, 592);
        private static readonly Vector4 RectHeelR = RectUv(3690, 602, 3830, 692);
        private static readonly Vector4 RectBridgeStrip = RectUv(3382, 814, 3482, 1658);
        private static readonly Vector4 RectHeelStrip = RectUv(3494, 814, 3642, 1180);

        // The same places as pixel rectangles of the 4096x2048 paint, y down: where the new parts and the tube's own
        // half lie, which the game's maps use for nothing (VrCutterModel keeps glow and heat dark there).
        public const float PaintWidth = 4096f, PaintHeight = 2048f;
        public static readonly Rect[] OwnPlaces =
        {
            Rect.MinMaxRect(2720, 502, 3070, 802), Rect.MinMaxRect(3086, 502, 3306, 742), Rect.MinMaxRect(3322, 502, 3674, 582),
            Rect.MinMaxRect(3322, 592, 3674, 672), Rect.MinMaxRect(3690, 502, 3830, 592), Rect.MinMaxRect(3690, 602, 3830, 692),
            Rect.MinMaxRect(3382, 814, 3482, 1658), Rect.MinMaxRect(3494, 814, 3642, 1180),
        };

        private sealed class Face
        {
            public List<int> V;
            public List<Vector2> Uv;
            // The game's own normals at the corners (none for the mod's own parts).
            public List<Vector3> N;
            public string Part;
            public int Tag;
        }

        private sealed class Work
        {
            public readonly List<Vector3> P = new List<Vector3>();
            public List<Face> Faces = new List<Face>();
            public readonly HashSet<string> FaceKeys = new HashSet<string>();

            public int Add(Vector3 p)
            {
                P.Add(p);
                return P.Count - 1;
            }

            // As bmesh's faces.new: no second face on the same vertices.
            public Face AddFace(List<int> v, List<Vector2> uv, string part, int tag)
            {
                for (var i = 0; i < v.Count; i++)
                    for (var j = i + 1; j < v.Count; j++)
                        if (v[i] == v[j]) return null;
                var sorted = new List<int>(v);
                sorted.Sort();
                if (!FaceKeys.Add(string.Join(",", sorted))) return null;
                var face = new Face { V = v, Uv = uv, Part = part, Tag = tag };
                Faces.Add(face);
                return face;
            }
        }

        // Whether the game's faces keep the game's own normals (mirrored on the copy) rather than smooth ones of their own.
        internal static bool GameNormals = true;

        public static Result Build(IList<Vector3> positions, IList<Vector2> uvs, IList<int> triangles, IList<Vector3> normals = null)
        {
            var w = new Work();

            // The game's mesh, its vertices merged within 0.01 mm as bmesh's remove_doubles does.
            var ids = Weld(positions, 1e-5f, w);
            for (var t = 0; t + 2 < triangles.Count; t += 3)
            {
                // Unity's winding is the other way round in Blender's axes.
                var corners = new[] { triangles[t], triangles[t + 2], triangles[t + 1] };
                var v = new List<int>();
                var uv = new List<Vector2>();
                var n = normals != null && GameNormals ? new List<Vector3>() : null;
                foreach (var c in corners)
                {
                    v.Add(ids[c]);
                    uv.Add(uvs[c]);
                    n?.Add(ToWork(normals[c]));
                }
                var face = w.AddFace(v, uv, null, 0);
                if (face != null) face.N = n;
            }

            // The game's parts, each a connected piece told apart by its bounds.
            var parts = new List<string>();
            foreach (var piece in Components(w.Faces))
            {
                Bounds(w, piece, out var lo, out var hi);
                var name = Classify(lo, hi);
                if (!parts.Contains(name)) parts.Add(name);
                foreach (var f in piece) f.Part = name;
            }

            // The strut goes (the new bridge takes its place), and the handle's coarse rear piece (the new grip).
            w.Faces.RemoveAll(f => f.Part == "strut" || f.Part == "handle" && f.V.Exists(v => w.P[v].y > 0.53f));

            // Cut in half at X = 0: the tube keeps both halves, the rest only its left one (+X).
            var cuts = new Dictionary<long, int>();
            var faces = new List<Face>();
            foreach (var f in w.Faces)
            {
                Split(w, f, cuts, out var left, out var right);
                if (left != null) faces.Add(left);
                if (right != null && f.Part == "tube") faces.Add(right);
            }
            w.Faces = faces;
            w.FaceKeys.Clear();
            foreach (var f in w.Faces) f.Tag = 0;

            // The left half mirrored onto the right, its UVs one tile to the right.
            var copies = new Dictionary<int, int>();
            var mirrored = new List<Face>();
            foreach (var f in w.Faces)
            {
                if (f.Part == "tube") continue;
                var v = new List<int>();
                var uv = new List<Vector2>();
                var n = f.N != null ? new List<Vector3>() : null;
                for (var i = f.V.Count - 1; i >= 0; i--)
                {
                    if (n != null) n.Add(new Vector3(-f.N[i].x, f.N[i].y, f.N[i].z));
                    if (!copies.TryGetValue(f.V[i], out var copy))
                    {
                        var p = w.P[f.V[i]];
                        copy = w.Add(new Vector3(-p.x, p.y, p.z));
                        copies[f.V[i]] = copy;
                    }
                    v.Add(copy);
                    uv.Add(f.Uv[i] + new Vector2(1f, 0f));
                }
                mirrored.Add(new Face { V = v, Uv = uv, N = n, Part = f.Part, Tag = 1 });
            }
            w.Faces.AddRange(mirrored);

            // The tube's right half: its outside gets UVs of its own, unrolled round the tube's axis.
            var tube = w.Faces.FindAll(f => f.Part == "tube");
            var tubeAxis = 0f;
            if (tube.Count > 0)
            {
                Bounds(w, tube, out var lo, out var hi);
                var zc = (lo.z + hi.z) / 2f;
                tubeAxis = zc;
                foreach (var f in tube)
                {
                    var c = Center(w, f);
                    if (c.x >= 0f) continue;
                    var radial = new Vector3(c.x, 0f, c.z - zc);
                    f.Tag = 6;
                    if (radial.magnitude > 0.080f && Vector3.Dot(Normal(w, f), radial.normalized) > 0.35f)
                    {
                        f.Tag = 2;
                        for (var i = 0; i < f.V.Count; i++)
                        {
                            var p = w.P[f.V[i]];
                            var phi = Mathf.Atan2(p.z - zc, -p.x) * Mathf.Rad2Deg;
                            f.Uv[i] = new Vector2(RectTube.x + (RectTube.z - RectTube.x) * (p.y - lo.y) / (hi.y - lo.y),
                                RectTube.y + (RectTube.w - RectTube.y) * (phi + 100f) / 200f);
                        }
                    }
                }
            }

            // The middle's vertices of both halves are one again.
            Join(w, 1e-6f);

            AddGrip(w);
            AddPrism(w, Heel, false, 4, "heel_new", RectHeelL, RectHeelR, RectHeelStrip);
            AddPrism(w, Bridge, true, 5, "bridge_new", RectBridgeL, RectBridgeR, RectBridgeStrip);

            // The new parts' faces face outward: the game draws one side only.
            Outward(w, 3, OnGripAxis);
            Outward(w, 4, MiddleOf(Heel));
            Outward(w, 5, MiddleOf(Bridge));

            var result = Output(w);
            var lacking = new List<string>();
            foreach (var needed in Needed)
                if (!parts.Contains(needed)) lacking.Add(needed);
            if (parts.Contains("other")) result.Unknown = "a part that is not known";
            if (lacking.Count > 0) result.Unknown = (result.Unknown != null ? result.Unknown + ", " : "") + $"no {string.Join(", no ", lacking)}";
            result.Parts = $"parts {string.Join(", ", parts)}; tube axis z {tubeAxis:0.0000}; {w.Faces.Count} faces";
            return result;
        }

        // --- the game's mesh -------------------------------------------------------------------------------------------

        private static Vector3 ToWork(Vector3 u) => new Vector3(-u.x, -u.z, u.y);
        private static Vector3 ToUnity(Vector3 b) => new Vector3(-b.x, b.z, -b.y);

        private static int[] Weld(IList<Vector3> positions, float within, Work w)
        {
            var ids = new int[positions.Count];
            var grid = new Dictionary<(long, long, long), List<int>>();
            for (var i = 0; i < positions.Count; i++)
            {
                var p = ToWork(positions[i]);
                var key = Cell(p, within);
                var found = -1;
                for (var dx = -1; dx <= 1 && found < 0; dx++)
                    for (var dy = -1; dy <= 1 && found < 0; dy++)
                        for (var dz = -1; dz <= 1 && found < 0; dz++)
                            if (grid.TryGetValue((key.Item1 + dx, key.Item2 + dy, key.Item3 + dz), out var near))
                                foreach (var id in near)
                                    if ((w.P[id] - p).sqrMagnitude <= within * within)
                                    {
                                        found = id;
                                        break;
                                    }
                if (found < 0)
                {
                    found = w.Add(p);
                    if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<int>();
                    list.Add(found);
                }
                ids[i] = found;
            }
            return ids;
        }

        private static (long, long, long) Cell(Vector3 p, float size) =>
            ((long)Math.Floor(p.x / size), (long)Math.Floor(p.y / size), (long)Math.Floor(p.z / size));

        private static List<List<Face>> Components(List<Face> faces)
        {
            var byEdge = new Dictionary<long, List<Face>>();
            foreach (var f in faces)
                for (var i = 0; i < f.V.Count; i++)
                {
                    var key = Edge(f.V[i], f.V[(i + 1) % f.V.Count]);
                    if (!byEdge.TryGetValue(key, out var list)) byEdge[key] = list = new List<Face>();
                    list.Add(f);
                }
            var seen = new HashSet<Face>();
            var result = new List<List<Face>>();
            foreach (var start in faces)
            {
                if (!seen.Add(start)) continue;
                var piece = new List<Face>();
                var stack = new Stack<Face>();
                stack.Push(start);
                while (stack.Count > 0)
                {
                    var f = stack.Pop();
                    piece.Add(f);
                    for (var i = 0; i < f.V.Count; i++)
                        foreach (var g in byEdge[Edge(f.V[i], f.V[(i + 1) % f.V.Count])])
                            if (seen.Add(g)) stack.Push(g);
                }
                result.Add(piece);
            }
            return result;
        }

        private static long Edge(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

        private static void Bounds(Work w, List<Face> faces, out Vector3 lo, out Vector3 hi)
        {
            lo = Vector3.one * float.MaxValue;
            hi = Vector3.one * float.MinValue;
            foreach (var f in faces)
                foreach (var v in f.V)
                {
                    lo = Vector3.Min(lo, w.P[v]);
                    hi = Vector3.Max(hi, w.P[v]);
                }
        }

        private static string Classify(Vector3 lo, Vector3 hi)
        {
            bool Near(float a, float b) => Math.Abs(a - b) < 0.012f;
            if (Near(lo.y, 0.155f) && Near(hi.y, 0.771f)) return "rear_body";
            if (Near(lo.y, -0.615f) && Near(hi.y, -0.214f) && hi.x > 0.1f && lo.x < -0.1f) return "front_housing";
            if (Near(lo.y, -0.021f) && Near(hi.y, 0.697f)) return "handle";
            if (Near(lo.y, -0.585f) && Near(hi.y, 0.028f)) return "front_grip";
            if (Near(lo.y, -0.188f) && Near(hi.y, 0.155f)) return "tube";
            if (Near(lo.y, -0.438f) && Near(hi.y, -0.290f)) return "strap";
            if (Near(lo.y, -0.771f) && Near(hi.y, -0.615f)) return "nozzle";
            if (Near(lo.y, 0.404f) && Near(hi.y, 0.604f)) return "strut";
            if (Near(lo.y, 0.153f) && Near(hi.y, 0.404f)) return "rail";
            if (Near(lo.y, -0.214f) && Near(hi.y, -0.164f) && hi.x < 0.07f) return "inner_lens";
            if (Near(lo.y, -0.214f) && Near(hi.y, -0.171f)) return "ring_front";
            if (Near(lo.y, 0.140f) && Near(hi.y, 0.153f)) return "ring_rear";
            if (Near(lo.y, 0.072f) && Near(hi.y, 0.081f)) return "inner_ring_rear";
            if (Near(lo.y, -0.098f) && Near(hi.y, -0.090f)) return "inner_ring_front";
            if (Near(lo.y, -0.371f) && Near(hi.y, -0.228f)) return "side_plate";
            if (Near(hi.z, 0.230f) && Near(lo.z, 0.220f)) return "top_rail";
            return "other";
        }

        // A face cut at X = 0, as bmesh's bisect_plane: the new corners on an edge are shared by both faces at that edge.
        private static void Split(Work w, Face f, Dictionary<long, int> cuts, out Face left, out Face right)
        {
            const float on = 1e-6f;
            var n = f.V.Count;
            var side = new int[n];
            bool anyLeft = false, anyRight = false;
            for (var i = 0; i < n; i++)
            {
                var x = w.P[f.V[i]].x;
                side[i] = x > on ? 1 : x < -on ? -1 : 0;
                anyLeft |= side[i] > 0;
                anyRight |= side[i] < 0;
            }
            if (!anyRight)
            {
                left = anyLeft ? f : null;
                right = null;
                return;
            }
            if (!anyLeft)
            {
                left = null;
                right = f;
                return;
            }
            var lv = new List<int>();
            var luv = new List<Vector2>();
            var rv = new List<int>();
            var ruv = new List<Vector2>();
            var ln = f.N != null ? new List<Vector3>() : null;
            var rn = f.N != null ? new List<Vector3>() : null;
            for (var i = 0; i < n; i++)
            {
                var j = (i + 1) % n;
                if (side[i] >= 0)
                {
                    lv.Add(f.V[i]);
                    luv.Add(f.Uv[i]);
                    ln?.Add(f.N[i]);
                }
                if (side[i] <= 0)
                {
                    rv.Add(f.V[i]);
                    ruv.Add(f.Uv[i]);
                    rn?.Add(f.N[i]);
                }
                if (side[i] * side[j] < 0)
                {
                    var a = w.P[f.V[i]];
                    var b = w.P[f.V[j]];
                    var t = a.x / (a.x - b.x);
                    var key = Edge(f.V[i], f.V[j]);
                    if (!cuts.TryGetValue(key, out var cut))
                    {
                        var p = Vector3.Lerp(a, b, t);
                        p.x = 0f;
                        cuts[key] = cut = w.Add(p);
                    }
                    var uv = Vector2.Lerp(f.Uv[i], f.Uv[j], t);
                    lv.Add(cut);
                    luv.Add(uv);
                    rv.Add(cut);
                    ruv.Add(uv);
                    if (f.N != null)
                    {
                        var normal = Vector3.Lerp(f.N[i], f.N[j], t).normalized;
                        ln.Add(normal);
                        rn.Add(normal);
                    }
                }
            }
            left = lv.Count >= 3 ? new Face { V = lv, Uv = luv, N = ln, Part = f.Part } : null;
            right = rv.Count >= 3 ? new Face { V = rv, Uv = ruv, N = rn, Part = f.Part } : null;
        }

        private static void Join(Work w, float within)
        {
            var map = new Dictionary<int, int>();
            var middle = new List<int>();
            for (var i = 0; i < w.P.Count; i++)
            {
                if (Math.Abs(w.P[i].x) >= within) continue;
                var hit = -1;
                foreach (var m in middle)
                    if ((w.P[m] - w.P[i]).sqrMagnitude <= within * within)
                    {
                        hit = m;
                        break;
                    }
                if (hit >= 0) map[i] = hit;
                else middle.Add(i);
            }
            foreach (var f in w.Faces)
                for (var i = 0; i < f.V.Count; i++)
                    if (map.TryGetValue(f.V[i], out var to)) f.V[i] = to;
        }

        // --- the mod's own parts ---------------------------------------------------------------------------------------

        private static void AddFace(Work w, List<(int V, Vector2 Uv)> corners, int tag, string part)
        {
            var v = new List<int>();
            var uv = new List<Vector2>();
            foreach (var c in corners)
            {
                v.Add(c.V);
                uv.Add(c.Uv);
            }
            w.AddFace(v, uv, part, tag);
        }

        // Maps 2D island points into rect, the same scale both ways, centered.
        private static Func<Vector2, Vector2> Fit(List<Vector2> points, Vector4 rect, bool rotate = false)
        {
            Vector2 Turn(Vector2 p) => rotate ? new Vector2(p.y, p.x) : p;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            foreach (var point in points)
            {
                var p = Turn(point);
                minX = Math.Min(minX, p.x);
                maxX = Math.Max(maxX, p.x);
                minY = Math.Min(minY, p.y);
                maxY = Math.Max(maxY, p.y);
            }
            float wide = maxX - minX, high = maxY - minY;
            var s = Math.Min((rect.z - rect.x) / wide, (rect.w - rect.y) / high);
            var ox = rect.x + ((rect.z - rect.x) - wide * s) / 2f - minX * s;
            var oy = rect.y + ((rect.w - rect.y) - high * s) / 2f - minY * s;
            return point =>
            {
                var q = Turn(point);
                return new Vector2(ox + q.x * s, oy + q.y * s);
            };
        }

        private static float Area(List<Vector2> pts)
        {
            var area = 0f;
            for (var i = 0; i < pts.Count; i++)
            {
                var a = pts[i];
                var b = pts[(i + 1) % pts.Count];
                area += a.x * b.y - b.x * a.y;
            }
            return area / 2f;
        }

        // Each point of a closed polygon moved inward by its own distance (mitred).
        private static List<Vector2> Inset(List<Vector2> pts, List<float> by)
        {
            var n = pts.Count;
            var sign = Area(pts) > 0f ? 1f : -1f;
            var result = new List<Vector2>();
            for (var i = 0; i < n; i++)
            {
                Vector2 before = pts[(i - 1 + n) % n], p = pts[i], after = pts[(i + 1) % n];
                var e0 = (p - before).normalized;
                var e1 = (after - p).normalized;
                var n0 = new Vector2(-e0.y, e0.x) * sign;
                var n1 = new Vector2(-e1.y, e1.x) * sign;
                var k = 1f + Vector2.Dot(n0, n1);
                var off = k > 0.2f ? (n0 + n1) / k : (n0 + n1).normalized;
                result.Add(p + off * by[i]);
            }
            return result;
        }

        // A part with the side outline profile [(y, z, half width, chamfer)], symmetric in X. Open outlines have no face
        // between their last and first point (they meet another part there).
        private static void AddPrism(Work w, float[,] profile, bool closed, int tag, string part, Vector4 rectLeft, Vector4 rectRight, Vector4 rectStrip)
        {
            var n = profile.GetLength(0);
            var pts = new List<Vector2>();
            var cs = new List<float>();
            for (var i = 0; i < n; i++)
            {
                pts.Add(new Vector2(profile[i, 0], profile[i, 1]));
                cs.Add(profile[i, 3]);
            }
            var ins = Inset(pts, cs);
            var side = new Dictionary<int, List<int>> { [1] = new List<int>(), [-1] = new List<int>() };
            var edge = new Dictionary<int, List<int>> { [1] = new List<int>(), [-1] = new List<int>() };
            for (var i = 0; i < n; i++)
            {
                float y = profile[i, 0], z = profile[i, 1], half = profile[i, 2], c = profile[i, 3];
                foreach (var sx in new[] { 1, -1 })
                {
                    side[sx].Add(w.Add(new Vector3(sx * half, ins[i].x, ins[i].y)));
                    edge[sx].Add(c > 1e-6f ? w.Add(new Vector3(sx * (half - c), y, z)) : side[sx][side[sx].Count - 1]);
                }
            }
            // Side faces with planar UVs, the right one mirrored, so that writing reads right on both.
            var toLeft = Fit(ins, rectLeft);
            var flipped = ins.ConvertAll(p => new Vector2(-p.x, p.y));
            var toRight = Fit(flipped, rectRight);
            var leftFace = new List<(int, Vector2)>();
            var rightFace = new List<(int, Vector2)>();
            for (var i = 0; i < n; i++)
            {
                leftFace.Add((side[1][i], toLeft(ins[i])));
                rightFace.Add((side[-1][i], toRight(flipped[i])));
            }
            leftFace.Reverse();
            AddFace(w, leftFace, tag, part);
            AddFace(w, rightFace, tag, part);

            // The strip round the outline with its two chamfers, unrolled: along = arc length, across = X.
            var count = closed ? n : n - 1;
            var arc = new List<float> { 0f };
            for (var i = 0; i < count; i++) arc.Add(arc[i] + (pts[(i + 1) % n] - pts[i]).magnitude);
            float Across(int i, int col)
            {
                float half = profile[i % n, 2], c = profile[i % n, 3];
                switch (col)
                {
                    case 0: return -(half - c) - c * 1.3f;
                    case 1: return -(half - c);
                    case 2: return half - c;
                    default: return half - c + c * 1.3f;
                }
            }
            var island = new List<Vector2>();
            for (var i = 0; i <= count; i++)
                for (var col = 0; col < 4; col++)
                    island.Add(new Vector2(arc[i], Across(i, col)));
            var toStrip = Fit(island, rectStrip, true);
            int ColumnVertex(int i, int col)
            {
                i %= n;
                switch (col)
                {
                    case 0: return side[-1][i];
                    case 1: return edge[-1][i];
                    case 2: return edge[1][i];
                    default: return side[1][i];
                }
            }
            var area = Area(pts);
            for (var i = 0; i < count; i++)
                for (var col = 0; col < 3; col++)
                {
                    var quad = new List<(int V, Vector2 Uv)>
                    {
                        (ColumnVertex(i, col), toStrip(new Vector2(arc[i], Across(i, col)))),
                        (ColumnVertex(i + 1, col), toStrip(new Vector2(arc[i + 1], Across(i + 1, col)))),
                        (ColumnVertex(i + 1, col + 1), toStrip(new Vector2(arc[i + 1], Across(i + 1, col + 1)))),
                        (ColumnVertex(i, col + 1), toStrip(new Vector2(arc[i], Across(i, col + 1)))),
                    };
                    // Corners that coincide (no chamfer at that point) are dropped.
                    var seen = new HashSet<int>();
                    var clean = quad.FindAll(c => seen.Add(c.V));
                    if (clean.Count < 3) continue;
                    if (area <= 0f) clean.Reverse();
                    AddFace(w, clean, tag, part);
                }
        }

        // The grip: where the hand holds the cutter, leaning forward as a pistol's grip (Raik, 2026-11-18). It stands on
        // the heel behind the bar and runs up and forward into the bridge under the body.
        private static readonly Vector3 GripA = new Vector3(0f, 0.640f, -0.208f);
        private static readonly Vector3 GripB = new Vector3(0f, 0.498f, -0.044f);

        private static void GripSection(float s, out float hw, out float front, out float back)
        {
            hw = 0.0325f;
            front = 0.0360f;
            back = 0.0390f;
            if (s < 0.16f)
            {
                var k = Mathf.Pow(1f - s / 0.16f, 2f);
                hw += 0.012f * k;
                front += 0.010f * k;
                back += 0.006f * k;
            }
            if (s > 0.86f)
            {
                var k = Mathf.Pow((s - 0.86f) / 0.14f, 2f);
                hw += 0.008f * k;
                front += 0.006f * k;
                back += 0.010f * k;
            }
            if (s >= 0.14f && s <= 0.86f)
            {
                back += 0.0045f * Mathf.Sin(Mathf.PI * (s - 0.14f) / 0.72f);
                hw += 0.0015f * Mathf.Sin(Mathf.PI * (s - 0.14f) / 0.72f);
            }
            if (s >= 0.19f && s <= 0.83f)
                front -= 0.0055f * (0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * 4f * (s - 0.19f) / 0.64f));
        }

        private static void AddGrip(Work w)
        {
            const int Rings = 49, Around = 32;
            var dir = (GripB - GripA).normalized;
            var length = (GripB - GripA).magnitude;
            var front = new Vector3(0f, -dir.z, dir.y);
            var rings = new List<(float S, int[] Ring)>();
            for (var i = 0; i < Rings; i++)
            {
                var s = -0.06f + 1.12f * i / (Rings - 1);
                GripSection(Mathf.Clamp01(s), out var hw, out var ahead, out var behind);
                var center = GripA + dir * (s * length);
                var ring = new int[Around];
                for (var k = 0; k < Around; k++)
                {
                    var a = 2f * Mathf.PI * k / Around - Mathf.PI / 2f;
                    float cx = Mathf.Cos(a), sy = Mathf.Sin(a);
                    const float ex = 2f / 2.7f;
                    var px = hw * Math.Sign(cx) * Mathf.Pow(Math.Abs(cx), ex);
                    var depth = sy > 0f ? ahead : behind;
                    var py = depth * Math.Sign(sy) * Mathf.Pow(Math.Abs(sy), ex);
                    ring[k] = w.Add(center + new Vector3(px, 0f, 0f) + front * py);
                }
                rings.Add((s, ring));
            }
            for (var i = 0; i < Rings - 1; i++)
            {
                var (sa, ra) = rings[i];
                var (sb, rb) = rings[i + 1];
                var va = RectGrip.y + (RectGrip.w - RectGrip.y) * (sa + 0.06f) / 1.12f;
                var vb = RectGrip.y + (RectGrip.w - RectGrip.y) * (sb + 0.06f) / 1.12f;
                for (var k = 0; k < Around; k++)
                {
                    var k2 = (k + 1) % Around;
                    var ua = RectGrip.x + (RectGrip.z - RectGrip.x) * k / Around;
                    var ub = RectGrip.x + (RectGrip.z - RectGrip.x) * (k + 1) / Around;
                    AddFace(w, new List<(int, Vector2)>
                    {
                        (ra[k], new Vector2(ua, va)), (ra[k2], new Vector2(ub, va)), (rb[k2], new Vector2(ub, vb)), (rb[k], new Vector2(ua, vb)),
                    }, 3, "grip_new");
                }
            }
        }

        // The heel: the bar's rear end, rounded off, with the grip standing on it; its front outline is the bar's open
        // end. (y, z, half width, chamfer), from the bar's top edge round the back to its bottom edge.
        private static readonly float[,] Heel =
        {
            { 0.5184f, -0.1713f, 0.0654f, 0.0f },
            { 0.5700f, -0.1700f, 0.0580f, 0.0060f },
            { 0.6720f, -0.1650f, 0.0480f, 0.0080f },
            { 0.6980f, -0.1780f, 0.0460f, 0.0080f },
            { 0.7050f, -0.2050f, 0.0460f, 0.0080f },
            { 0.6870f, -0.2300f, 0.0480f, 0.0080f },
            { 0.6300f, -0.2410f, 0.0530f, 0.0060f },
            { 0.5184f, -0.2435f, 0.0654f, 0.0f },
        };

        // The bridge: a block under the body behind the rail that takes the grip's top, in place of the strut that
        // crossed the fingers.
        private static readonly float[,] Bridge =
        {
            { 0.4042f, 0.0200f, 0.0237f, 0.0f },
            { 0.4042f, -0.0320f, 0.0237f, 0.0040f },
            { 0.4270f, -0.0540f, 0.0390f, 0.0070f },
            { 0.5880f, -0.0540f, 0.0410f, 0.0070f },
            { 0.6140f, -0.0330f, 0.0390f, 0.0070f },
            { 0.6140f, 0.0200f, 0.0340f, 0.0f },
        };

        private static Vector3 OnGripAxis(Vector3 p)
        {
            var dir = (GripB - GripA).normalized;
            return GripA + dir * Vector3.Dot(p - GripA, dir);
        }

        private static Func<Vector3, Vector3> MiddleOf(float[,] profile)
        {
            float cy = 0f, cz = 0f;
            var n = profile.GetLength(0);
            for (var i = 0; i < n; i++)
            {
                cy += profile[i, 0];
                cz += profile[i, 1];
            }
            return _ => new Vector3(0f, cy / n, cz / n);
        }

        private static void Outward(Work w, int tag, Func<Vector3, Vector3> inside)
        {
            foreach (var f in w.Faces)
            {
                if (f.Tag != tag) continue;
                var c = Center(w, f);
                if (Vector3.Dot(Normal(w, f), c - inside(c)) >= 0f) continue;
                f.V.Reverse();
                f.Uv.Reverse();
            }
        }

        // --- shared ----------------------------------------------------------------------------------------------------

        private static Vector3 Center(Work w, Face f)
        {
            var c = Vector3.zero;
            foreach (var v in f.V) c += w.P[v];
            return c / f.V.Count;
        }

        // Newell's normal, as bmesh's for a polygon that is not flat.
        private static Vector3 Normal(Work w, Face f)
        {
            var n = Vector3.zero;
            for (var i = 0; i < f.V.Count; i++)
            {
                var a = w.P[f.V[i]];
                var b = w.P[f.V[(i + 1) % f.V.Count]];
                n.x += (a.y - b.y) * (a.z + b.z);
                n.y += (a.z - b.z) * (a.x + b.x);
                n.z += (a.x - b.x) * (a.y + b.y);
            }
            return n.normalized;
        }

        // Smooth normals, split at edges sharper than SharpAngle and at open or shared-by-more edges, each corner's
        // normal the sum of its fan's face normals weighted by the corner's angle; then fans into triangles, in the
        // game's axes and winding, with the UVs halved into the one 4096x2048 texture.
        private static Result Output(Work w)
        {
            var normals = w.Faces.ConvertAll(f => Normal(w, f));
            var byEdge = new Dictionary<long, List<int>>();
            for (var fi = 0; fi < w.Faces.Count; fi++)
            {
                var f = w.Faces[fi];
                for (var i = 0; i < f.V.Count; i++)
                {
                    var key = Edge(f.V[i], f.V[(i + 1) % f.V.Count]);
                    if (!byEdge.TryGetValue(key, out var list)) byEdge[key] = list = new List<int>();
                    list.Add(fi);
                }
            }
            // Per vertex, the faces round it joined across smooth edges.
            var parent = new Dictionary<(int V, int F), (int V, int F)>();
            (int, int) Root((int, int) x)
            {
                while (parent.TryGetValue(x, out var up) && !up.Equals(x)) x = up;
                return x;
            }
            void Union((int, int) a, (int, int) b)
            {
                var ra = Root(a);
                var rb = Root(b);
                if (!ra.Equals(rb)) parent[ra] = rb;
            }
            var cos = Mathf.Cos(SharpAngle * Mathf.Deg2Rad);
            foreach (var pair in byEdge)
            {
                if (pair.Value.Count != 2) continue;
                int f0 = pair.Value[0], f1 = pair.Value[1];
                if (Vector3.Dot(normals[f0], normals[f1]) < cos) continue;
                var a = (int)(pair.Key >> 32);
                var b = (int)(pair.Key & 0xffffffff);
                Union((a, f0), (a, f1));
                Union((b, f0), (b, f1));
            }
            var sums = new Dictionary<(int, int), Vector3>();
            var corners = new List<(int, int)>[w.Faces.Count];
            for (var fi = 0; fi < w.Faces.Count; fi++)
            {
                var f = w.Faces[fi];
                corners[fi] = new List<(int, int)>();
                for (var i = 0; i < f.V.Count; i++)
                {
                    var p = w.P[f.V[i]];
                    var angle = Vector3.Angle(w.P[f.V[(i - 1 + f.V.Count) % f.V.Count]] - p, w.P[f.V[(i + 1) % f.V.Count]] - p) * Mathf.Deg2Rad;
                    var root = Root((f.V[i], fi));
                    sums.TryGetValue(root, out var sum);
                    sums[root] = sum + normals[fi] * angle;
                    corners[fi].Add(root);
                }
            }

            var result = new Result();
            var index = new Dictionary<(int, int, int, int, int), int>();
            for (var fi = 0; fi < w.Faces.Count; fi++)
            {
                var f = w.Faces[fi];
                var at = new int[f.V.Count];
                for (var i = 0; i < f.V.Count; i++)
                {
                    var root = corners[fi][i];
                    var uv = new Vector2(f.Uv[i].x * 0.5f, f.Uv[i].y);
                    var normal = f.N != null ? f.N[i].normalized : sums[root].normalized;
                    var key = (f.V[i], (int)Math.Round(normal.x * 1e4) * 100000 + (int)Math.Round(normal.y * 1e4), (int)Math.Round(normal.z * 1e4),
                        (int)Math.Round(uv.x * 1e6), (int)Math.Round(uv.y * 1e6));
                    if (!index.TryGetValue(key, out var vi))
                    {
                        vi = result.Vertices.Count;
                        result.Vertices.Add(ToUnity(w.P[f.V[i]]));
                        result.Normals.Add(ToUnity(normal));
                        result.Uvs.Add(uv);
                        result.Own.Add(f.Tag >= 3 && f.Tag <= 5);
                        index[key] = vi;
                    }
                    at[i] = vi;
                }
                for (var i = 1; i + 1 < f.V.Count; i++)
                {
                    result.Triangles.Add(at[0]);
                    result.Triangles.Add(at[i + 1]);
                    result.Triangles.Add(at[i]);
                }
            }
            return result;
        }
    }
}
