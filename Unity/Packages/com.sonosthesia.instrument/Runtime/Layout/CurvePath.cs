using System;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout
{
    /// <summary>
    /// A Bézier curve, of one cubic segment or of a chain of them, measured along its length (Phase 3 §5.5): places are parts of the
    /// length from 0 to 1, so that what is spread on it does not bunch where the curve's own
    /// parameter runs slowly; and at each place a direction and an up. A curve with a handle of no
    /// length, a cusp, or no length at all gives a direction everywhere: that of the nearest place
    /// that has one. Pure; made for a solve and dropped after it.
    /// </summary>
    public sealed class CurvePath
    {
        /// <summary>The steps a curve of one segment is measured in, and those of each segment of a long chain.</summary>
        private const int Steps = 128, StepsEach = 32;
        /// <summary>A curve shorter than this, in metres, has no length.</summary>
        public const float LeastLength = 1e-4f;

        private readonly CurveSegment[] _segments;
        /// <summary>The number of steps, a multiple of the segments', so that a corner between two is a sample.</summary>
        private readonly int _steps;
        private readonly float[] _along;
        private Vector3[] _directions, _headings, _ups;

        public CurvePath(CurveShape shape)
        {
            _segments = shape.HasSegments ? shape.segments.ToArray()
                : new[] { new CurveSegment(shape.start, shape.start + shape.startHandle, shape.end + shape.endHandle, shape.end) };
            _steps = _segments.Length * Mathf.Max(StepsEach, Mathf.CeilToInt(Steps / (float)_segments.Length));
            _along = new float[_steps + 1];
            Vector3 before = _segments[0].p0;
            for (int i = 1; i <= _steps; i++)
            {
                Vector3 at = Point(i / (float)_steps);
                _along[i] = _along[i - 1] + (at - before).magnitude;
                before = at;
            }
        }

        public float Length => _along[_steps];
        public bool HasLength => Length > LeastLength;

        /// <summary>The segment a parameter of the whole curve falls in, and the parameter within it.</summary>
        internal int Segment(float u, out float within)
        {
            float at = u * _segments.Length;
            int i = Mathf.Clamp(Mathf.FloorToInt(at), 0, _segments.Length - 1);
            within = at - i;
            return i;
        }

        /// <summary>The curve at its own parameter, which does not run evenly along it.</summary>
        public Vector3 Point(float u)
        {
            CurveSegment s = _segments[Segment(u, out u)];
            float v = 1f - u;
            return v * v * v * s.p0 + 3f * v * v * u * s.p1 + 3f * v * u * u * s.p2 + u * u * u * s.p3;
        }

        private Vector3 Derivative(float u)
        {
            CurveSegment s = _segments[Segment(u, out u)];
            float v = 1f - u;
            return _segments.Length * (3f * v * v * (s.p1 - s.p0) + 6f * v * u * (s.p2 - s.p1) + 3f * u * u * (s.p3 - s.p2));
        }

        /// <summary>The curve's own parameter at a part of its length.</summary>
        public float Parameter(float place)
        {
            place = Mathf.Clamp01(place);
            if (place <= 0f) return 0f;
            if (place >= 1f) return 1f;
            if (!HasLength) return place;
            float along = place * Length;
            int found = Array.BinarySearch(_along, along);
            int next = Mathf.Clamp(found >= 0 ? found : ~found, 1, _steps);
            float span = _along[next] - _along[next - 1];
            return (next - 1 + (span > 0f ? (along - _along[next - 1]) / span : 0f)) / _steps;
        }

        /// <summary>The point at a part of the curve's length.</summary>
        public Vector3 At(float place) => Point(Parameter(place));

        /// <summary>The direction the curve runs in at a part of its length: never zero.</summary>
        public Vector3 Direction(float place)
        {
            float u = Parameter(place);
            Vector3 d = Derivative(u);
            if (IsDirection(d)) return d.normalized;
            _directions ??= Fill(Derivative, IsDirection, Vector3.right);
            return _directions[Mathf.RoundToInt(u * _steps)];
        }

        /// <summary>The direction seen from above: level, and never zero.</summary>
        public Vector3 Heading(float place)
        {
            Vector3 flat = Flat(Direction(place));
            if (IsHeading(flat)) return flat.normalized;
            _headings ??= Fill(u => Flat(Derivative(u).normalized), IsHeading, Vector3.right);
            return _headings[Mathf.RoundToInt(Parameter(place) * _steps)];
        }

        /// <summary>
        /// Up at a part of the length, at right angles to the direction: carried along the curve
        /// with the least turning, so that it never flips, and turned as a whole to be as upright
        /// as the curve allows. Along a curve that only climbs it is towards the player (−z).
        /// </summary>
        public Vector3 Up(float place)
        {
            _ups ??= Carry();
            float at = Parameter(place) * _steps;
            int i = Mathf.Clamp(Mathf.FloorToInt(at), 0, _steps - 1);
            Vector3 direction = Direction(place), up = Across(Vector3.Lerp(_ups[i], _ups[i + 1], at - i), direction);
            return up != Vector3.zero ? up : Any(direction);
        }

        private bool IsDirection(Vector3 d) => d.magnitude > Mathf.Max(1e-3f * Length, 1e-6f);
        private static bool IsHeading(Vector3 d) => d.sqrMagnitude > 1e-6f;
        private static Vector3 Flat(Vector3 d) => new(d.x, 0f, d.z);

        /// <summary>A vector's part at right angles to a direction, of length 1; zero when it has none.</summary>
        internal static Vector3 Across(Vector3 v, Vector3 direction)
        {
            Vector3 across = v - Vector3.Dot(v, direction) * direction;
            return across.sqrMagnitude > 1e-8f ? across.normalized : Vector3.zero;
        }

        /// <summary>A direction at right angles to another: up if it can be, else towards the player.</summary>
        internal static Vector3 Any(Vector3 direction)
        {
            Vector3 up = Across(Vector3.up, direction);
            return up != Vector3.zero ? up : Across(Vector3.back, direction);
        }

        /// <summary>A direction at every sample: its own, or that of the nearest sample that has one, the earlier of two.</summary>
        private Vector3[] Fill(Func<float, Vector3> of, Func<Vector3, bool> valid, Vector3 none)
        {
            Vector3[] own = new Vector3[_steps + 1], filled = new Vector3[_steps + 1];
            for (int i = 0; i <= _steps; i++) own[i] = of(i / (float)_steps);
            for (int i = 0; i <= _steps; i++)
            {
                filled[i] = none;
                for (int away = 0; away <= _steps; away++)
                {
                    int found = i - away >= 0 && valid(own[i - away]) ? i - away : i + away <= _steps && valid(own[i + away]) ? i + away : -1;
                    if (found < 0) continue;
                    filled[i] = own[found].normalized;
                    break;
                }
            }
            return filled;
        }

        private Vector3[] Carry()
        {
            _directions ??= Fill(Derivative, IsDirection, Vector3.right);
            // Two directions at right angles, both carried: at a cusp the curve turns back, and they stay.
            Vector3[] ups = new Vector3[_steps + 1], sides = new Vector3[_steps + 1];
            ups[0] = Any(_directions[0]);
            sides[0] = Vector3.Cross(_directions[0], ups[0]);
            for (int i = 1; i <= _steps; i++)
            {
                Vector3 up = Across(ups[i - 1], _directions[i]);
                ups[i] = up != Vector3.zero ? up : Any(_directions[i]);
                Vector3 side = Vector3.Cross(_directions[i], ups[i]);
                sides[i] = Vector3.Dot(side, sides[i - 1]) < 0f ? -side : side;
            }
            // One turn for the whole curve, that brings them all together nearest to upright.
            if (!Turn(ups, sides, Vector3.up)) Turn(ups, sides, Vector3.back);
            return ups;
        }

        private bool Turn(Vector3[] ups, Vector3[] sides, Vector3 towards)
        {
            float up = 0f, side = 0f;
            for (int i = 0; i <= _steps; i++)
            {
                float weight = _along[Mathf.Min(i + 1, _steps)] - _along[Mathf.Max(i - 1, 0)];
                up += weight * Vector3.Dot(ups[i], towards);
                side += weight * Vector3.Dot(sides[i], towards);
            }
            float all = Mathf.Sqrt(up * up + side * side);
            if (all <= 0.02f * Length) return false;
            for (int i = 0; i <= _steps; i++) ups[i] = (ups[i] * up + sides[i] * side) / all;
            return true;
        }
    }
}
