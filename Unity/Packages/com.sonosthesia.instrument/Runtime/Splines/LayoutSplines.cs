using System;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;
using Object = UnityEngine.Object;

namespace Sonosthesia.Instrument.Layout.Splines
{
    /// <summary>One spline of the scene, as a curve of a layout.</summary>
    [Serializable]
    public struct SplineChoice
    {
        public SplineContainer container;
        [Tooltip("Which of the container's splines: 0 is the first.")]
        [Min(0)] public int index;
        [Tooltip("Take the spline from its end to its start. The spline itself is not changed.")]
        public bool reversed;

        public SplineChoice(SplineContainer container, int index = 0, bool reversed = false)
        {
            this.container = container;
            this.index = index;
            this.reversed = reversed;
        }

        /// <summary>The spline, or null when there is none of that number, or it has too few knots to be a curve.</summary>
        public Spline Find()
        {
            if (container == null || index < 0 || index >= container.Splines.Count) return null;
            Spline spline = container.Splines[index];
            return spline != null && spline.Count >= 2 ? spline : null;
        }
    }

    /// <summary>
    /// Lays a <see cref="PitchedLayout"/> out on Unity's splines: along one (<i>Curve</i>), or
    /// between two (<i>Two Curves</i>). The splines are drawn and shaped with Unity's own spline
    /// tool, with as many knots as wanted, and the layout follows them. A knot's rotation is not
    /// read: how the objects turn is the arrangement's. A curve with no spline is the layout's own.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Instrument/Layout Splines")]
    public sealed class LayoutSplines : LayoutCurveSource
    {
        [Tooltip("The curve of a layout along one, or curve a of a layout between two.")]
        [SerializeField] private SplineChoice splineA;
        [Tooltip("Curve b of a layout between two.")]
        [SerializeField] private SplineChoice splineB;

        public SplineChoice SplineA
        {
            get => splineA;
            set => splineA = value;
        }

        public SplineChoice SplineB
        {
            get => splineB;
            set => splineB = value;
        }

        public SplineChoice Choice(int curve) => curve == 0 ? splineA : splineB;

        public override bool Gives(int curve) => Choice(curve).Find() != null;

        public override void Reverse(int curve)
        {
            if (curve == 0) splineA.reversed = !splineA.reversed;
            else splineB.reversed = !splineB.reversed;
        }

        /// <summary>What keeps a spline from being used, or null.</summary>
        public string Problem(int curve)
        {
            SplineChoice choice = Choice(curve);
            if (choice.container == null || choice.Find() != null) return null;
            int count = choice.container.Splines.Count;
            return choice.index < 0 || choice.index >= count
                ? $"'{choice.container.name}' has {count} spline{(count == 1 ? "" : "s")}, and none of number {choice.index}."
                : $"The spline of '{choice.container.name}' needs two knots at least: draw it with the Spline tool.";
        }

        // ------------------------------------------------------------------ from the splines

        protected override bool Read(LayoutDefinition d, bool write) => d.arrangement switch
        {
            ArrangementKind.Curve => Read(splineA, d.curve, write),
            ArrangementKind.TwoCurves => Read(splineA, d.twoCurves.a, write) & Read(splineB, d.twoCurves.b, write),
            _ => true,
        };

        private bool Read(in SplineChoice choice, CurveShape shape, bool write)
        {
            Spline spline = choice.Find();
            if (spline == null)
            {
                // A spline still being drawn leaves the curve as it was; none at all gives it back to the layout.
                if (choice.container != null || !shape.HasSegments) return true;
                if (write) shape.Simplify();
                return false;
            }
            int count = spline.Closed ? spline.Count : spline.Count - 1;
            bool same = shape.segments != null && shape.segments.Count == count && shape.closed == spline.Closed;
            if (!same)
            {
                if (!write) return false;
                shape.segments ??= new();
                shape.segments.Clear();
                shape.closed = spline.Closed;
                for (int i = 0; i < count; i++) shape.segments.Add(default);
            }
            Transform from = choice.container.transform;
            for (int i = 0; i < count; i++)
            {
                BezierCurve c = spline.GetCurve(choice.reversed ? count - 1 - i : i);
                CurveSegment segment = choice.reversed
                    ? new CurveSegment(Local(from, c.P3), Local(from, c.P2), Local(from, c.P1), Local(from, c.P0))
                    : new CurveSegment(Local(from, c.P0), Local(from, c.P1), Local(from, c.P2), Local(from, c.P3));
                if (segment.IsNear(shape.segments[i], Tolerance)) continue;
                same = false;
                if (!write) return false;
                shape.segments[i] = segment;
            }
            return same;
        }

        /// <summary>A point of a container in the layout's frame.</summary>
        private Vector3 Local(Transform from, float3 point) => transform.InverseTransformPoint(from.TransformPoint(point));

        // ------------------------------------------------------------------ to the splines

        public override void Write(LayoutDefinition d, Action<Object> record = null)
        {
            if (d.arrangement == ArrangementKind.Curve) Write(splineA, d.curve, record);
            else if (d.arrangement == ArrangementKind.TwoCurves)
            {
                Write(splineA, d.twoCurves.a, record);
                Write(splineB, d.twoCurves.b, record);
            }
        }

        private void Write(in SplineChoice choice, CurveShape shape, Action<Object> record)
        {
            Spline spline = choice.Find();
            if (spline == null || !shape.HasSegments) return;
            int count = spline.Closed ? spline.Count : spline.Count - 1;
            if (shape.segments.Count != count || shape.closed != spline.Closed) return;
            CurveSegment[] now = new CurveSegment[count];
            for (int i = 0; i < count; i++)
            {
                CurveSegment s = shape.segments[choice.reversed ? count - 1 - i : i];
                now[i] = choice.reversed ? new CurveSegment(s.p3, s.p2, s.p1, s.p0) : s;
            }
            // As they are before any is written: a smooth knot changes its neighbours'.
            Transform to = choice.container.transform;
            BezierKnot[] knots = spline.ToArray();
            bool recorded = false;
            for (int i = 0; i < knots.Length; i++)
            {
                BezierKnot knot = knots[i];
                bool hasIn = spline.Closed || i > 0, hasOut = spline.Closed || i < count;
                CurveSegment before = hasIn ? now[(i - 1 + count) % count] : default, after = hasOut ? now[i % count] : default;
                Vector3 position = hasOut ? after.p0 : before.p3;
                Vector3 leaves = hasOut ? after.p1 - after.p0 : Vector3.zero, comes = hasIn ? before.p2 - before.p3 : Vector3.zero;
                Vector3 wasLeaving = Direction(to, knot, knot.TangentOut), wasComing = Direction(to, knot, knot.TangentIn);
                bool bent = hasOut && (leaves - wasLeaving).magnitude > Tolerance || hasIn && (comes - wasComing).magnitude > Tolerance;
                if (!bent && (position - Local(to, knot.Position)).magnitude <= Tolerance) continue;
                if (!recorded) record?.Invoke(choice.container);
                recorded = true;
                knot.Position = to.InverseTransformPoint(transform.TransformPoint(position));
                if (bent)
                {
                    // A knot that works its own handles out would put them back: they are free from here on.
                    if (hasOut) knot.TangentOut = Tangent(to, knot, leaves);
                    if (hasIn) knot.TangentIn = Tangent(to, knot, comes);
                    if (spline.GetTangentMode(i) != TangentMode.Broken) spline.SetTangentModeNoNotify(i, TangentMode.Broken);
                }
                spline.SetKnot(i, knot);
            }
        }

        private Vector3 Direction(Transform from, in BezierKnot knot, float3 tangent) =>
            transform.InverseTransformVector(from.TransformVector(math.rotate(knot.Rotation, tangent)));

        private float3 Tangent(Transform to, in BezierKnot knot, Vector3 direction) =>
            math.rotate(math.inverse(knot.Rotation), to.InverseTransformVector(transform.TransformVector(direction)));
    }
}
