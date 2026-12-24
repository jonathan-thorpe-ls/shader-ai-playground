using System;
using UnityEngine;

namespace Sonosthesia.XR
{
    /// <summary>Where a handle may go while it is pulled.</summary>
    public enum HandleConstraint
    {
        /// <summary>Anywhere.</summary>
        Free,
        /// <summary>In the plane through its place at the press, whose normal is its axis; anywhere when asked to leave it.</summary>
        Plane,
        /// <summary>Along the line through its place at the press, whose direction is its axis.</summary>
        Axis,
    }

    /// <summary>
    /// The mathematics of a handle pulled by a hand (Design §6), in the frame of what it changes.
    /// It keeps its distance from the hand at the press, so nothing jumps, and it is worked out from
    /// the press each time, so nothing drifts.
    /// </summary>
    [Serializable]
    public struct HandleDrag
    {
        private Vector3 _start, _offset, _axis;
        private HandleConstraint _constraint;

        /// <summary>Where the handle was at the press.</summary>
        public readonly Vector3 Start => _start;

        public static HandleDrag Press(Vector3 hand, Vector3 handle, HandleConstraint constraint, Vector3 axis)
        {
            bool directed = axis.sqrMagnitude > 1e-12f;
            return new HandleDrag
            {
                _start = handle,
                _offset = handle - hand,
                _axis = directed ? axis.normalized : Vector3.up,
                // An axis of no length constrains nothing to a line; a plane then lies flat.
                _constraint = constraint == HandleConstraint.Axis && !directed ? HandleConstraint.Free : constraint,
            };
        }

        /// <summary>The handle's place for a hand, on its line or in its plane. <paramref name="lift"/> lets it leave a plane.</summary>
        public readonly Vector3 At(Vector3 hand, bool lift = false)
        {
            Vector3 place = hand + _offset;
            Vector3 moved = place - _start;
            return _constraint switch
            {
                HandleConstraint.Axis => _start + _axis * Vector3.Dot(moved, _axis),
                HandleConstraint.Plane when !lift => place - _axis * Vector3.Dot(moved, _axis),
                _ => place,
            };
        }
    }

    /// <summary>
    /// How often a pull is worth acting on: when it went far enough since it last did, and not
    /// sooner than an interval. The last of a pull is always acted on, by its caller.
    /// </summary>
    public struct PullGate
    {
        private bool _any;
        private Vector3 _last;
        private double _time;

        public void Reset() => _any = false;

        public bool Passes(Vector3 place, double time, float distance, float interval)
        {
            if (_any && ((place - _last).sqrMagnitude < distance * distance || time - _time < interval - 1e-6)) return false;
            _any = true;
            _last = place;
            _time = time;
            return true;
        }
    }
}
