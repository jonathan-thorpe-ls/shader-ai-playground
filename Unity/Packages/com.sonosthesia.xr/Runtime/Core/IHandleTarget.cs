using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.XR
{
    /// <summary>
    /// A point that changes one parameter of an object when it is pulled (Design §1): its place and
    /// axis in the object's frame, and how it may go.
    /// </summary>
    public readonly struct HandlePoint
    {
        public readonly string Id, Label;
        public readonly Vector3 Position;
        public readonly HandleConstraint Constraint;
        public readonly Vector3 Axis;
        /// <summary>Where the line drawn to the point starts, when <see cref="HasLine"/>.</summary>
        public readonly Vector3 From;
        public readonly bool HasLine;
        /// <summary>Points of one group are drawn in one colour.</summary>
        public readonly int Group;
        /// <summary>Where it is drawn and taken: its place, or beside it when that is inside something. It keeps this distance while it is pulled.</summary>
        public readonly Vector3 Stand;

        public HandlePoint(string id, string label, Vector3 position, HandleConstraint constraint, Vector3 axis, Vector3? from = null, int group = 0, Vector3? stand = null)
        {
            Id = id;
            Label = label;
            Position = position;
            Constraint = constraint;
            Axis = axis;
            From = from ?? position;
            HasLine = from.HasValue;
            Group = group;
            Stand = stand ?? position;
        }
    }

    /// <summary>
    /// An object with handles. It says where they are and does what a pull asks; it knows no hand
    /// and no toolkit, so a test pulls its handles with three calls. Places are in
    /// <see cref="Frame"/>.
    /// </summary>
    public interface IHandleTarget
    {
        Transform Frame { get; }

        /// <summary>Raised when the handles may be elsewhere or others.</summary>
        event Action HandlesChanged;

        /// <summary>Fills the list with the handles now, in an order that stays while one is pulled.</summary>
        void CollectHandles(List<HandlePoint> handles);

        /// <summary>Whether a pull has begun and not ended: there is one at a time.</summary>
        bool IsPulled { get; }

        /// <summary>Begins a pull; false when the handle is not there or another pull has not ended.</summary>
        bool PressHandle(string id);

        /// <summary>Takes the handle pressed to a place. Called at each frame: it decides how often to act.</summary>
        void PullHandle(Vector3 place, double time);

        /// <summary>Ends the pull where the handle was last taken. A change is one step of the history.</summary>
        void ReleaseHandle();

        /// <summary>The value a handle stands for, as text: "bend 70°".</summary>
        string DescribeHandle(string id);
    }
}
