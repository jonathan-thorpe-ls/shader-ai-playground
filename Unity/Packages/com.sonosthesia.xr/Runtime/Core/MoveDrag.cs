using System;
using UnityEngine;

namespace Sonosthesia.XR
{
    /// <summary>How a movable object may turn.</summary>
    public enum MoveTurn
    {
        /// <summary>With the hand, every way.</summary>
        Free,
        /// <summary>About the vertical only.</summary>
        Upright,
        /// <summary>Not at all.</summary>
        None,
    }

    /// <summary>Where a movable object may go.</summary>
    public enum MovePath
    {
        Anywhere,
        /// <summary>Along a line: its axis, through where it was when it was taken.</summary>
        Line,
        /// <summary>In a plane: its axis is the normal.</summary>
        Plane,
    }

    /// <summary>What a movable object keeps to while it is held.</summary>
    [Serializable]
    public struct MoveRules
    {
        [Tooltip("Free: turns with the hand. Upright: about the vertical only. None: keeps its rotation.")]
        public MoveTurn turn;
        [Tooltip("Anywhere, along a line, or in a plane.")]
        public MovePath path;
        [Tooltip("The line's direction or the plane's normal, in the object's parent.")]
        public Vector3 axis;
        [Tooltip("Snaps the position in its parent to multiples of this many metres; 0 is off.")]
        [Min(0f)] public float snapDistance;
        [Tooltip("Snaps the rotation in its parent to multiples of this many degrees; 0 is off.")]
        [Min(0f)] public float snapAngle;

        public static MoveRules Default => new() { axis = Vector3.right };
    }

    /// <summary>
    /// The mathematics of an object held by one hand or two (Design §6). Each pose is worked out
    /// from those at the grab, never from the last one, so a hold that comes back to where it
    /// began brings the object back too. When a hand joins or leaves, press again.
    /// </summary>
    public struct MoveDrag
    {
        private Pose _object, _a, _b;
        private bool _two;
        private float _yaw;
        private Vector3 _line, _sideA, _sideB;

        public readonly bool TwoHands => _two;

        public static MoveDrag Press(Pose target, Pose hand) => new() { _object = target, _a = hand };

        public static MoveDrag Press(Pose target, Pose a, Pose b)
        {
            MoveDrag drag = new() { _object = target, _a = a, _b = b, _two = true, _line = b.position - a.position };
            // A direction across the line, kept by each hand: what tells a roll about the line.
            Vector3 side = Across(drag._line, a.rotation * Vector3.up);
            drag._sideA = Quaternion.Inverse(a.rotation) * side;
            drag._sideB = Quaternion.Inverse(b.rotation) * side;
            return drag;
        }

        /// <summary>The object's pose for the hand, or hands, now. The second is not read when one holds.</summary>
        public Pose At(Pose a, Pose b, in MoveRules rules, Transform parent = null)
        {
            Quaternion turn = _two ? TurnOfLine(a, b, rules.turn) : TurnOfHand(a, rules.turn);
            Vector3 from = _two ? (_a.position + _b.position) * 0.5f : _a.position;
            Vector3 to = _two ? (a.position + b.position) * 0.5f : a.position;
            Pose pose = new(to + turn * (_object.position - from), turn * _object.rotation);
            return Keep(pose, rules, parent);
        }

        private Quaternion TurnOfHand(Pose hand, MoveTurn turn)
        {
            if (turn == MoveTurn.None) return Quaternion.identity;
            Quaternion moved = hand.rotation * Quaternion.Inverse(_a.rotation);
            return turn == MoveTurn.Free ? moved : Upright(moved);
        }

        private Quaternion TurnOfLine(Pose a, Pose b, MoveTurn turn)
        {
            if (turn == MoveTurn.None) return Quaternion.identity;
            Vector3 line = b.position - a.position;
            if (turn == MoveTurn.Upright)
            {
                Vector3 was = new(_line.x, 0f, _line.z), now = new(line.x, 0f, line.z);
                // One hand above the other says nothing about the vertical turn: it stays as it was.
                if (was.sqrMagnitude > 1e-6f && now.sqrMagnitude > 1e-6f) _yaw = Vector3.SignedAngle(was, now, Vector3.up);
                return Quaternion.AngleAxis(_yaw, Vector3.up);
            }
            if (_line.sqrMagnitude < 1e-8f || line.sqrMagnitude < 1e-8f) return Quaternion.identity;
            Vector3 sideWas = Across(_line, _a.rotation * _sideA);
            Vector3 sideNow = Across(line, a.rotation * _sideA + b.rotation * _sideB);
            return Quaternion.LookRotation(line, sideNow) * Quaternion.Inverse(Quaternion.LookRotation(_line, sideWas));
        }

        /// <summary>The part of a rotation about the vertical; what it last was where that is not defined (turned right over).</summary>
        private Quaternion Upright(Quaternion q)
        {
            if (q.y * q.y + q.w * q.w > 1e-4f) _yaw = 2f * Mathf.Atan2(q.y, q.w) * Mathf.Rad2Deg;
            return Quaternion.AngleAxis(_yaw, Vector3.up);
        }

        private readonly Pose Keep(Pose pose, in MoveRules rules, Transform parent)
        {
            Quaternion frame = parent != null ? parent.rotation : Quaternion.identity;
            if (rules.path != MovePath.Anywhere && rules.axis.sqrMagnitude > 1e-12f)
            {
                Vector3 axis = (frame * rules.axis).normalized;
                Vector3 moved = pose.position - _object.position;
                Vector3 along = axis * Vector3.Dot(moved, axis);
                pose.position = _object.position + (rules.path == MovePath.Line ? along : moved - along);
            }
            if (rules.snapDistance > 0f)
            {
                Vector3 local = parent != null ? parent.InverseTransformPoint(pose.position) : pose.position;
                local = new Vector3(Snap(local.x, rules.snapDistance), Snap(local.y, rules.snapDistance), Snap(local.z, rules.snapDistance));
                pose.position = parent != null ? parent.TransformPoint(local) : local;
            }
            if (rules.snapAngle > 0f && rules.turn != MoveTurn.None)
            {
                Vector3 angles = (Quaternion.Inverse(frame) * pose.rotation).eulerAngles;
                float x = rules.turn == MoveTurn.Free ? Snap(angles.x, rules.snapAngle) : angles.x;
                float z = rules.turn == MoveTurn.Free ? Snap(angles.z, rules.snapAngle) : angles.z;
                pose.rotation = frame * Quaternion.Euler(x, Snap(angles.y, rules.snapAngle), z);
            }
            return pose;
        }

        private static float Snap(float value, float step) => Mathf.Round(value / step) * step;

        /// <summary>A unit vector across a line, as near as it can be to a direction.</summary>
        private static Vector3 Across(Vector3 line, Vector3 towards)
        {
            Vector3 across = Vector3.ProjectOnPlane(towards, line);
            if (across.sqrMagnitude < 1e-8f) across = Vector3.ProjectOnPlane(Mathf.Abs(line.normalized.y) < 0.9f ? Vector3.up : Vector3.forward, line);
            return across.normalized;
        }
    }
}
