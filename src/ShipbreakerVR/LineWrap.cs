using UnityEngine;

namespace ShipbreakerVR
{
    // Experiment (Raik, 2026-11-28: "the line must not slip through ships and larger things any more"): where a tool's
    // line lies around the things in its way. The line runs from one end to the other in straight stretches, bent at
    // places just off a thing's edge (Bends). Each step the stretches are asked whether something stands in them (Cast,
    // the physics engine in the game): one that was free and no longer is gets a bend where it first touched the thing,
    // found by going back halfway and halfway again towards how it lay when it was free; a bend the line no longer
    // needs (the straight way past it is free, and so is the triangle it spans) is taken out again. A stretch that was
    // never seen free (the line was laid through something, or a thing drifted into it) passes through until it is.
    // A bend is an eyelet, not a clamp (Raik, 2026-11-28: the line stuck to one place): each step it slides along the
    // thing to where the line through it is shortest, as far as both its stretches stay free.
    // What the line does to the tool goes along these stretches (VrLooseTools), and the chain that is drawn is held at
    // the bends (VrToolLine). Engine-free, so the tests run it (LineWrapTests).
    internal sealed class LineWrap
    {
        // Whether something stands between from and to: where the way first meets it, the surface's normal there, and
        // what it is.
        public delegate bool Cast(Vector3 from, Vector3 to, out Vector3 at, out Vector3 normal, out object thing);

        // A bend: where it is in the world, what it lies on, its place in that thing's own axes (kept by the caller, so
        // the bend goes along when the thing moves), whether it was made in the last step or slid in it, and the way
        // off the thing's edge it was set by.
        public struct Bend
        {
            public Vector3 At;
            public object Thing;
            public Vector3 Local;
            public bool Fresh;
            public bool Slid;
            public Vector3 Off;
        }

        public const int Most = 8;
        public readonly Bend[] Bends = new Bend[Most];
        public int Count { get; private set; }

        // Each stretch (Count + 1 of them) as it last lay free.
        private readonly Vector3[] freeFrom = new Vector3[Most + 1];
        private readonly Vector3[] freeTo = new Vector3[Most + 1];
        private readonly bool[] free = new bool[Most + 1];
        private const int Halvings = 6;
        // Bends made and bends taken out in one step, at most.
        private const int EachStep = 2;

        public void Clear()
        {
            for (var i = 0; i < Count; i++) Bends[i] = default;
            Count = 0;
            free[0] = false;
        }

        // A stretch whose end was moved by hand (another end of the line): how it lay before says nothing any more.
        public void Forget(int stretch)
        {
            if (stretch >= 0 && stretch <= Count) free[stretch] = false;
        }

        // A bend is gone (what it lay on is): the stretches either side of it are one, not known to be free.
        public void Remove(int index)
        {
            if (index < 0 || index >= Count) return;
            for (var i = index; i + 1 < Count; i++) Bends[i] = Bends[i + 1];
            for (var s = index + 1; s < Count; s++)
            {
                freeFrom[s] = freeFrom[s + 1];
                freeTo[s] = freeTo[s + 1];
                free[s] = free[s + 1];
            }
            Count--;
            Bends[Count] = default;
            free[index] = false;
        }

        // The first bends are gone (the line now starts beyond them).
        public void RemoveFirst(int count)
        {
            for (var i = 0; i < count && Count > 0; i++) Remove(0);
            free[0] = false;
        }

        private Vector3 Node(int index, Vector3 from, Vector3 to) => index <= 0 ? from : index > Count ? to : Bends[index - 1].At;

        // The line's way from one end over the bends to the other.
        public float Length(Vector3 from, Vector3 to)
        {
            var length = 0f;
            for (var s = 0; s <= Count; s++) length += (Node(s + 1, from, to) - Node(s, from, to)).magnitude;
            return length;
        }

        // The way from the start up to the last bend.
        public float Used(Vector3 from)
        {
            var length = 0f;
            for (var s = 0; s < Count; s++) length += (Bends[s].At - Node(s, from, from)).magnitude;
            return length;
        }

        // One step, with the line's ends at from and to; the bends lie off the things' edges by off. What meets the way
        // within twice that of a stretch's end does not count: the end itself lies on something there (a bend on its
        // edge, a tool against a wall).
        public void Step(Vector3 from, Vector3 to, float off, Cast cast)
        {
            for (var i = 0; i < Count; i++) Bends[i].Fresh = Bends[i].Slid = false;
            var changed = 0;
            for (var i = 0; i < Count && changed < EachStep;)
            {
                var before = Node(i, from, to);
                var bend = Bends[i].At;
                var after = Node(i + 2, from, to);
                if (Blocked(cast, before, after, off, out _, out _, out _)
                    || Blocked(cast, before, (bend + after) * 0.5f, off, out _, out _, out _)
                    || Blocked(cast, after, (bend + before) * 0.5f, off, out _, out _, out _))
                {
                    i++;
                    continue;
                }
                Remove(i);
                freeFrom[i] = before;
                freeTo[i] = after;
                free[i] = true;
                changed++;
                // The one before it may be free now as well.
                if (i > 0) i--;
            }
            // Each bend slides along its edge to where the line through it is shorter, by the pull of its two stretches
            // along the edge, in steps of at most four times off, halved while something stands in the way of the bend
            // or of one of its stretches.
            for (var i = 0; i < Count; i++)
            {
                var before = Node(i, from, to);
                var bend = Bends[i].At;
                var after = Node(i + 2, from, to);
                var lengthBefore = (before - bend).magnitude;
                var lengthAfter = (after - bend).magnitude;
                if (lengthBefore < 1e-5f || lengthAfter < 1e-5f) continue;
                var toBefore = (before - bend) / lengthBefore;
                var toAfter = (after - bend) / lengthAfter;
                // Along the edge only: square to the way the bend was set off the edge by and to the way the line
                // runs through it. Around the edge it does not go, it would cut the corner.
                var along = Vector3.Cross(Bends[i].Off, toBefore - toAfter);
                if (along.sqrMagnitude < 1e-8f) continue;
                along.Normalize();
                // As far as takes it to the shortest way at once (the pull over how fast it changes along the edge), a
                // step of four times off at most; less than a tenth of off is not worth a step.
                var far = Vector3.Dot(toBefore + toAfter, along) * (lengthBefore * lengthAfter / (lengthBefore + lengthAfter));
                if (Mathf.Abs(far) < 0.1f * off) continue;
                var step = along * Mathf.Clamp(far, -4f * off, 4f * off);
                for (var attempt = 0; attempt < 3; attempt++, step *= 0.5f)
                {
                    var there = bend + step;
                    if (cast(bend, there, out _, out _, out _)
                        || Blocked(cast, before, there, off, out _, out _, out _)
                        || Blocked(cast, there, after, off, out _, out _, out _)) continue;
                    Bends[i].At = there;
                    Bends[i].Slid = true;
                    freeFrom[i] = before;
                    freeTo[i] = there;
                    free[i] = true;
                    freeFrom[i + 1] = there;
                    freeTo[i + 1] = after;
                    free[i + 1] = true;
                    break;
                }
            }
            changed = 0;
            for (var s = 0; s <= Count;)
            {
                var a = Node(s, from, to);
                var b = Node(s + 1, from, to);
                if (!Blocked(cast, a, b, off, out var at, out var normal, out var thing))
                {
                    freeFrom[s] = a;
                    freeTo[s] = b;
                    free[s] = true;
                    s++;
                    continue;
                }
                if (!free[s] || Count >= Most || changed >= EachStep)
                {
                    s++;
                    continue;
                }
                var fromFree = freeFrom[s];
                var toFree = freeTo[s];
                // The thing came to the line, not the line to the thing: nothing to go back to.
                if (Blocked(cast, fromFree, toFree, off, out _, out _, out _))
                {
                    free[s] = false;
                    s++;
                    continue;
                }
                var low = 0f;
                var high = 1f;
                for (var h = 0; h < Halvings; h++)
                {
                    var middle = (low + high) * 0.5f;
                    if (Blocked(cast, Vector3.Lerp(fromFree, a, middle), Vector3.Lerp(toFree, b, middle), off, out var middleAt, out var middleNormal, out var middleThing))
                    {
                        high = middle;
                        at = middleAt;
                        normal = middleNormal;
                        thing = middleThing;
                    }
                    else low = middle;
                }
                var lastFrom = Vector3.Lerp(fromFree, a, low);
                var lastTo = Vector3.Lerp(toFree, b, low);
                // Off the edge, on the side the line was last free on.
                var on = Nearest(lastFrom, lastTo, at);
                var away = on - at;
                away = away.sqrMagnitude > 1e-10f ? away.normalized : normal;
                Insert(s, new Bend { At = on + away * off, Thing = thing, Fresh = true, Off = away }, lastFrom, lastTo);
                changed++;
                // The same stretch again, now up to the new bend.
            }
        }

        private static bool Blocked(Cast cast, Vector3 a, Vector3 b, float off, out Vector3 at, out Vector3 normal, out object thing)
        {
            if (!cast(a, b, out at, out normal, out thing)) return false;
            var near = 4f * off * off;
            return (at - a).sqrMagnitude > near && (at - b).sqrMagnitude > near;
        }

        private static Vector3 Nearest(Vector3 a, Vector3 b, Vector3 point)
        {
            var along = b - a;
            var length = along.sqrMagnitude;
            return length > 1e-12f ? a + along * Mathf.Clamp01(Vector3.Dot(point - a, along) / length) : a;
        }

        // A bend into stretch s, which lay free from lastFrom to lastTo.
        private void Insert(int s, Bend bend, Vector3 lastFrom, Vector3 lastTo)
        {
            for (var i = Count; i > s; i--) Bends[i] = Bends[i - 1];
            for (var t = Count + 1; t > s + 1; t--)
            {
                freeFrom[t] = freeFrom[t - 1];
                freeTo[t] = freeTo[t - 1];
                free[t] = free[t - 1];
            }
            Bends[s] = bend;
            Count++;
            freeFrom[s] = lastFrom;
            freeTo[s] = bend.At;
            free[s] = true;
            freeFrom[s + 1] = bend.At;
            freeTo[s + 1] = lastTo;
            free[s + 1] = true;
        }
    }
}
