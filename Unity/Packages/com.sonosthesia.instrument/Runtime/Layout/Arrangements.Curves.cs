using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout
{
    /// <summary>The arrangements on Bézier curves (Phase 3 §5.5, §5.6): along one, and between two.</summary>
    public static partial class Arrangements
    {
        /// <summary>The least length of an object between two curves, in metres.</summary>
        public const float LeastSpan = 0.005f;
        /// <summary>The most of the room between neighbours that <see cref="SpanWidth.Fill"/> leaves empty.</summary>
        public const float MostGap = 0.9f;

        // ------------------------------------------------------------------ one curve

        public static void Curve(CurveParameters p, in Input input, List<LayoutSlot> slots, List<string> problems)
        {
            if (input.Ordered.Count == 0) return;
            float[] t = Places(p.spacing, input);
            if (p.HasSegments && p.closed) LeaveTheSeam(t);
            CurvePath path = new(p);
            if (!path.HasLength) problems?.Add("The curve has no length, and its objects are all in one place: drag one of its ends.");
            for (int i = 0; i < t.Length; i++)
            {
                Quaternion rotation = CurveFrame(p, path, t[i]);
                slots.Add(new LayoutSlot { Id = input.Ordered[i], HasStep = true, Step = input.Ordered[i], Place = t[i], Position = path.At(t[i]), Rotation = rotation });
            }
        }

        /// <summary>On a curve that closes, its end is its start: the places keep one step clear of it.</summary>
        private static void LeaveTheSeam(float[] t)
        {
            if (t.Length < 2) return;
            for (int i = 0; i < t.Length; i++) t[i] *= (t.Length - 1) / (float)t.Length;
        }

        private static Quaternion CurveFrame(CurveParameters p, CurvePath path, float place)
        {
            Vector3 along, up;
            if (p.turn == CurveTurn.Level)
            {
                along = path.Heading(place);
                up = Vector3.up;
            }
            else
            {
                along = path.Direction(place);
                up = path.Up(place);
            }
            return Quaternion.AngleAxis(p.roll, along) * Quaternion.LookRotation(Vector3.Cross(along, up), up);
        }

        // ------------------------------------------------------------------ two curves

        /// <summary>
        /// Each object from its place on curve a to the same place on curve b: its long axis on the
        /// span between them, less the margins; up from the surface between the curves, the same
        /// side of it for every object.
        /// </summary>
        public static void TwoCurves(TwoCurvesParameters p, in Input input, List<LayoutSlot> slots, List<string> problems)
        {
            int n = input.Ordered.Count;
            if (n == 0) return;
            float[] t = Places(p.spacing, input);
            if (p.a.HasSegments && p.a.closed || p.b.HasSegments && p.b.closed) LeaveTheSeam(t);
            CurvePath a = new(p.a), b = new(p.b);
            if (!a.HasLength && !b.HasLength) problems?.Add("Neither curve has a length, and the objects are all in one place: drag an end of each.");
            else if (Opposed(a, b)) problems?.Add("The two curves run in opposite directions, and the objects cross: reverse curve b.");

            Vector3[] from = new Vector3[n], to = new Vector3[n], spans = new Vector3[n], alongs = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                from[i] = a.At(t[i]);
                to[i] = b.At(t[i]);
                Vector3 span = to[i] - from[i];
                spans[i] = span.magnitude > 1e-5f ? span.normalized : Vector3.zero;
                // The way the middle of the span moves; between curves that run against each other, curve a's.
                Vector3 onA = a.Direction(t[i]) * a.Length, onB = b.Direction(t[i]) * b.Length;
                alongs[i] = (onA + onB).magnitude > 0.05f * (a.Length + b.Length) ? onA + onB : a.Length >= b.Length ? onA : onB;
            }
            // By their places, which an order may give out of turn: neighbours are neighbours on the curves.
            int[] order = new int[n];
            for (int i = 0; i < n; i++) order[i] = i;
            Array.Sort(order, (x, y) => t[x] != t[y] ? t[x].CompareTo(t[y]) : x.CompareTo(y));
            FillSpans(p.longAxis, order, spans, alongs);
            Vector3[] normals = Normals(p.longAxis, order, spans, alongs);

            int axis = (int)p.longAxis, wide = WidthAxis(p.longAxis);
            List<int> held = null, narrow = null;
            for (int k = 0; k < n; k++)
            {
                int i = order[k];
                Vector3 span = spans[i], normal = normals[i], along = Vector3.Cross(normal, span);
                Quaternion rotation = p.longAxis switch
                {
                    LayoutAxis.X => Quaternion.LookRotation(-along, normal),
                    LayoutAxis.Y => Quaternion.LookRotation(-normal, span),
                    _ => Quaternion.LookRotation(span, normal),
                };
                Vector3 first = from[i] + span * p.marginA, last = to[i] - span * p.marginB;
                float length = Vector3.Dot(last - first, span);
                if (length < LeastSpan)
                {
                    length = LeastSpan;
                    (held ??= new List<int>()).Add(input.Ordered[i]);
                }
                Vector3 size = Vector3.zero;
                size[axis] = length;
                float room = 0f;
                if (p.width == SpanWidth.Fill && n > 1)
                {
                    room = float.MaxValue;
                    if (k > 0) room = Mathf.Min(room, Room(from, to, i, order[k - 1], along));
                    if (k < n - 1) room = Mathf.Min(room, Room(from, to, i, order[k + 1], along));
                    size[wide] = room * (1f - Mathf.Clamp(p.fillGap, 0f, MostGap));
                    if (size[wide] < ElementSizes.Least)
                    {
                        size[wide] = ElementSizes.Least;
                        (narrow ??= new List<int>()).Add(input.Ordered[i]);
                    }
                }
                slots.Add(new LayoutSlot
                {
                    Id = input.Ordered[i], HasStep = true, Step = input.Ordered[i], Place = t[i],
                    Position = (first + last) * 0.5f, Rotation = Quaternion.AngleAxis(p.roll, span) * rotation, Size = size, Room = room,
                });
            }
            if (held != null) problems?.Add($"The curves, less the margins, are less than {Millimetres(LeastSpan)} apart at {Named(held)}: held at {Millimetres(LeastSpan)}.");
            if (narrow != null) problems?.Add($"Fill finds no room at the narrow end of {Named(narrow)}: held at {Millimetres(ElementSizes.Least)} wide.");
        }

        private static string Named(List<int> ids)
        {
            ids.Sort();
            return ids.Count == 1 ? $"slot {ids[0]}" : ids.Count <= 4 ? $"slots {string.Join(", ", ids)}" : $"{ids.Count} slots from {ids[0]} to {ids[ids.Count - 1]}";
        }

        /// <summary>The axis of an object between two curves that runs along them.</summary>
        public static int WidthAxis(LayoutAxis longAxis) => longAxis == LayoutAxis.X ? 2 : 0;

        /// <summary>The room between two neighbours at the narrower end, measured across the first of them.</summary>
        private static float Room(Vector3[] from, Vector3[] to, int i, int other, Vector3 along) =>
            Mathf.Min(Mathf.Abs(Vector3.Dot(from[other] - from[i], along)), Mathf.Abs(Vector3.Dot(to[other] - to[i], along)));

        /// <summary>Where the curves meet a span has no direction: it takes its neighbour's.</summary>
        private static void FillSpans(LayoutAxis longAxis, int[] order, Vector3[] spans, Vector3[] alongs)
        {
            int known = Array.FindIndex(order, i => spans[i] != Vector3.zero);
            if (known < 0)
            {
                foreach (int i in order)
                {
                    Vector3 across = Vector3.Cross(alongs[i], Vector3.up);
                    spans[i] = longAxis == LayoutAxis.Y || across.sqrMagnitude < 1e-8f ? Vector3.up : across.normalized;
                }
                return;
            }
            for (int k = known - 1; k >= 0; k--) spans[order[k]] = spans[order[k + 1]];
            for (int k = known + 1; k < order.Length; k++)
                if (spans[order[k]] == Vector3.zero) spans[order[k]] = spans[order[k - 1]];
        }

        /// <summary>
        /// The normal of the surface between the curves at each object, at right angles to its
        /// span. Neighbours are on the same side of it, and for objects that lie the side is the
        /// upper one.
        /// </summary>
        private static Vector3[] Normals(LayoutAxis longAxis, int[] order, Vector3[] spans, Vector3[] alongs)
        {
            Vector3[] normals = new Vector3[order.Length];
            foreach (int i in order)
            {
                Vector3 along = alongs[i].sqrMagnitude > 1e-12f ? CurvePath.Across(alongs[i].normalized, spans[i]) : Vector3.zero;
                normals[i] = Vector3.Cross(spans[i], along).normalized;
            }
            int known = Array.FindIndex(order, i => normals[i] != Vector3.zero);
            if (known < 0)
            {
                // Curves and spans on one line: any side will do, and the upper one if there is one.
                normals[order[0]] = CurvePath.Any(spans[order[0]]);
                known = 0;
            }
            void After(int k, int before)
            {
                int i = order[k];
                Vector3 last = normals[order[before]];
                if (normals[i] == Vector3.zero) normals[i] = CurvePath.Across(last, spans[i]);
                if (normals[i] == Vector3.zero) normals[i] = CurvePath.Any(spans[i]);
                if (Vector3.Dot(normals[i], last) < 0f) normals[i] = -normals[i];
            }
            for (int k = known - 1; k >= 0; k--) After(k, k + 1);
            for (int k = known + 1; k < order.Length; k++) After(k, k - 1);

            if (longAxis == LayoutAxis.Y) return normals;
            float upright = 0f;
            foreach (Vector3 normal in normals) upright += normal.y;
            if (upright < -1e-3f * normals.Length)
                for (int i = 0; i < normals.Length; i++) normals[i] = -normals[i];
            return normals;
        }

        /// <summary>
        /// Whether two curves are drawn in opposite directions, so that the objects between them
        /// cross: with one reversed the objects would be shorter all together, and the directions
        /// say so too, or, for curves that bend round and whose directions do not tell, they
        /// would be shorter by a tenth.
        /// </summary>
        public static bool Opposed(TwoCurvesParameters p) => Opposed(new CurvePath(p.a), new CurvePath(p.b));

        private static bool Opposed(CurvePath a, CurvePath b)
        {
            if (!a.HasLength || !b.HasLength) return false;
            const int samples = 8;
            float together = 0f, across = 0f, reversed = 0f;
            for (int i = 0; i <= samples; i++)
            {
                float place = i / (float)samples;
                Vector3 onA = a.At(place);
                together += Vector3.Dot(a.Direction(place), b.Direction(place));
                across += (b.At(place) - onA).magnitude;
                reversed += (b.At(1f - place) - onA).magnitude;
            }
            return reversed < (together < 0f ? 1f : 0.9f) * across;
        }

        // ------------------------------------------------------------------ their points

        /// <summary>The curves of the arrangement in use: none, one or two. The Editor draws them; the points of the second are of group 1.</summary>
        public static void Curves(LayoutDefinition d, List<CurveShape> curves)
        {
            curves.Clear();
            if (d.arrangement == ArrangementKind.Curve) curves.Add(d.curve);
            else if (d.arrangement == ArrangementKind.TwoCurves)
            {
                curves.Add(d.twoCurves.a);
                curves.Add(d.twoCurves.b);
            }
        }

        /// <summary>The points of one curve, with its middle for one of two; none for a curve taken from a spline, which is shaped there.</summary>
        private static void CurvePoints(string block, string label, CurveShape c, Vector3 plane, int group, List<ControlPoint> points, string middle = null)
        {
            if (c.HasSegments) return;
            points.Add(new ControlPoint(block + "start", label + "start", ControlKind.Move, c.start, plane, null, group));
            points.Add(new ControlPoint(block + "end", label + "end", ControlKind.Move, c.end, plane, null, group));
            points.Add(new ControlPoint(block + "startHandle", label + "start handle", ControlKind.Move, c.start + c.startHandle, plane, c.start, group));
            points.Add(new ControlPoint(block + "endHandle", label + "end handle", ControlKind.Move, c.end + c.endHandle, plane, c.end, group));
            if (middle != null) points.Add(new ControlPoint(block + "middle", middle, ControlKind.Move, new CurvePath(c).At(0.5f), plane, null, group));
        }

        private static void CurveControlPoints(LayoutDefinition d, List<ControlPoint> points)
        {
            if (d.arrangement == ArrangementKind.Curve)
            {
                CurveParameters c = d.curve;
                Vector3 chord = c.end - c.start, first = Vector3.Cross(c.startHandle, chord), last = Vector3.Cross(c.endHandle, chord);
                CurvePoints("curve.", "", c, DragPlane(first.sqrMagnitude >= last.sqrMagnitude ? first : last), 0, points);
                return;
            }
            TwoCurvesParameters p = d.twoCurves;
            CurvePath a = new(p.a), b = new(p.b);
            Vector3 alongA = a.At(1f) - a.At(0f), along = alongA + b.At(1f) - b.At(0f);
            if (along.sqrMagnitude < 1e-6f) along = alongA;
            Vector3 plane = DragPlane(Vector3.Cross(along, b.At(0.5f) - a.At(0.5f)));
            CurvePoints("twoCurves.a.", "a ", p.a, plane, 0, points, "curve a");
            CurvePoints("twoCurves.b.", "b ", p.b, plane, 1, points, "curve b");
        }

        /// <summary>The normal of the plane points are dragged in: the layout's own (zero), or for curves that stand, the upright plane they stand in.</summary>
        private static Vector3 DragPlane(Vector3 normal)
        {
            if (normal.sqrMagnitude < 1e-10f || Mathf.Abs(normal.normalized.y) >= 0.5f) return Vector3.zero;
            return new Vector3(normal.x, 0f, normal.z).normalized;
        }

        /// <summary>The curve a point's identifier names, and which of its points.</summary>
        private static bool TryCurve(LayoutDefinition d, string id, out CurveShape curve, out string point)
        {
            curve = null;
            point = null;
            if (id == null) return false;
            foreach ((string block, CurveShape of) in new (string, CurveShape)[] { ("curve.", d.curve), ("twoCurves.a.", d.twoCurves.a), ("twoCurves.b.", d.twoCurves.b) })
            {
                if (!id.StartsWith(block, StringComparison.Ordinal)) continue;
                curve = of;
                point = id.Substring(block.Length);
                return true;
            }
            return false;
        }

        private static string DescribeCurvePoint(LayoutDefinition d, string id, CurveShape curve, string point)
        {
            string of = curve == d.twoCurves.a ? "a " : curve == d.twoCurves.b ? "b " : "";
            switch (point)
            {
                case "start": return $"{of}start {Metres(curve.start)}";
                case "end": return $"{of}end {Metres(curve.end)}";
                case "startHandle": return $"{of}start handle {Millimetres(curve.startHandle.magnitude)}";
                case "endHandle": return $"{of}end handle {Millimetres(curve.endHandle.magnitude)}";
                case "middle":
                    float apart = (new CurvePath(d.twoCurves.b).At(0.5f) - new CurvePath(d.twoCurves.a).At(0.5f)).magnitude;
                    return $"curves {Millimetres(apart)} apart";
            }
            return "";
        }

        private static bool ApplyCurvePoint(CurveShape curve, string point, Vector3 position)
        {
            switch (point)
            {
                case "start": return Set(ref curve.start, position);
                case "end": return Set(ref curve.end, position);
                case "startHandle": return Set(ref curve.startHandle, position - curve.start);
                case "endHandle": return Set(ref curve.endHandle, position - curve.end);
                case "middle":
                {
                    Vector3 by = position - new CurvePath(curve).At(0.5f);
                    if (by == Vector3.zero) return false;
                    curve.start += by;
                    curve.end += by;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Bends a curve so that the point at a part of its length goes to a position: at an end
        /// the end moves, and between them the two handles, each by its share there, while the
        /// ends stay. Between them only what is across the curve counts: the ends and the spacing
        /// decide how far along it the point lies, and following a drag along it would fold it. A handle grows to one and a half times the distance between the ends at the
        /// most, unless it is longer already.
        /// </summary>
        public static void Reshape(CurveShape curve, float place, Vector3 position)
        {
            if (curve.HasSegments)
            {
                ReshapeSegments(curve, place, position);
                return;
            }
            if (place < 1e-4f)
            {
                curve.start = position;
                return;
            }
            if (place > 1f - 1e-4f)
            {
                curve.end = position;
                return;
            }
            float chord = 1.5f * (curve.end - curve.start).magnitude;
            float mostStart = Mathf.Max(chord, curve.startHandle.magnitude), mostEnd = Mathf.Max(chord, curve.endHandle.magnitude);
            Vector3 bestStart = curve.startHandle, bestEnd = curve.endHandle;
            float least = float.MaxValue;
            // The part of the length lies elsewhere on the curve once it has another shape: a few rounds.
            for (int round = 0; round < 24; round++)
            {
                CurvePath path = new(curve);
                float u = path.Parameter(place);
                Vector3 left = Vector3.ProjectOnPlane(position - path.Point(u), path.Direction(place));
                float distance = left.magnitude;
                if (distance < least)
                {
                    least = distance;
                    bestStart = curve.startHandle;
                    bestEnd = curve.endHandle;
                }
                if (distance < 1e-5f) break;
                float start = 3f * (1f - u) * (1f - u) * u, end = 3f * (1f - u) * u * u, both = start * start + end * end;
                if (both < 1e-8f) break;
                curve.startHandle = Vector3.ClampMagnitude(curve.startHandle + left * (start / both), mostStart);
                curve.endHandle = Vector3.ClampMagnitude(curve.endHandle + left * (end / both), mostEnd);
            }
            curve.startHandle = bestStart;
            curve.endHandle = bestEnd;
        }

        /// <summary>
        /// The same for a curve of several segments: at its ends the end moves, between them the
        /// two knots on either side, each by its share there, and with their handles, so that it
        /// stays as smooth as it was. One segment alone is bent by its handles.
        /// </summary>
        private static void ReshapeSegments(CurveShape curve, float place, Vector3 position)
        {
            List<CurveSegment> segments = curve.segments;
            if (segments.Count == 1)
            {
                CurveSegment only = segments[0];
                CurveShape one = new(only.p0, only.p1 - only.p0, only.p3, only.p2 - only.p3);
                Reshape(one, place, position);
                segments[0] = new CurveSegment(one.start, one.start + one.startHandle, one.end + one.endHandle, one.end);
                return;
            }
            bool atStart = place < 1e-4f, atEnd = place > 1f - 1e-4f;
            if (atStart || atEnd && !curve.closed)
            {
                MoveKnot(curve, atStart ? 0 : segments.Count, position - (atStart ? segments[0].p0 : segments[segments.Count - 1].p3));
                return;
            }
            for (int round = 0; round < 24; round++)
            {
                CurvePath path = new(curve);
                float u = path.Parameter(place);
                Vector3 left = Vector3.ProjectOnPlane(position - path.Point(u), path.Direction(place));
                if (left.magnitude < 1e-5f) return;
                int i = path.Segment(u, out float within);
                float second = within * within * (3f - 2f * within), first = 1f - second, both = first * first + second * second;
                MoveKnot(curve, i, left * (first / both));
                MoveKnot(curve, i + 1, left * (second / both));
            }
        }

        /// <summary>Moves the end of one segment that is the start of the next, with the handles on both sides.</summary>
        private static void MoveKnot(CurveShape curve, int knot, Vector3 by)
        {
            List<CurveSegment> segments = curve.segments;
            int n = segments.Count, before = knot - 1, after = knot;
            if (curve.closed)
            {
                before = (knot - 1 + n) % n;
                after = knot % n;
            }
            if (after < n)
            {
                CurveSegment s = segments[after];
                s.p0 += by;
                s.p1 += by;
                segments[after] = s;
            }
            if (before >= 0)
            {
                CurveSegment s = segments[before];
                s.p2 += by;
                s.p3 += by;
                segments[before] = s;
            }
        }
    }
}
