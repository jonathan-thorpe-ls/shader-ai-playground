using UnityEngine;

namespace Sonosthesia.Instrument.Layout
{
    /// <summary>
    /// One place of a layout, as the solver gives it (plan §5.6): a stable identifier, a step and
    /// the pitch it takes, a pose and a size in the layout's frame, a class, and what an override
    /// changed. Element frames: x along the arrangement, y up (the face that is played), z away
    /// from the player.
    /// </summary>
    public struct LayoutSlot
    {
        public int Id;
        /// <summary>Whether the slot's pitch is a step of the pitch set; false for a free slot's own pitch or a ghost.</summary>
        public bool HasStep;
        public int Step;
        /// <summary>The note number, fractions allowed.</summary>
        public float Pitch;
        /// <summary>The pitch as typed, for a free slot or an override; else the note number as text.</summary>
        public string PitchText;
        /// <summary>The degree's name with its marks of period (Ga'), or the note name.</summary>
        public string Label;
        /// <summary>Where the pitch lies in its period, from 0 (the root) to just under 1: the colour.</summary>
        public float PlaceInPeriod;
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Size;
        public int Class;
        /// <summary>A degree of the tuning the scale leaves out: made, and writes no channel.</summary>
        public bool Ghost;
        public bool Muted;
        /// <summary>Its pose was set by hand.</summary>
        public bool Pinned;
        public OverrideParts Overridden;
        /// <summary>The template's name.</summary>
        public string Template;

        public bool IsRoot => Mathf.Abs(PlaceInPeriod) < 1e-4f || Mathf.Abs(PlaceInPeriod - 1f) < 1e-4f;
        public bool WritesChannel => !Ghost && !Muted;
    }

    public enum ControlKind
    {
        /// <summary>A point moved anywhere.</summary>
        Move,
        /// <summary>A distance along an axis from a centre.</summary>
        Radius,
        /// <summary>An angle, set by a point moved along an axis.</summary>
        Angle,
        /// <summary>A whole number, set by a point moved along an axis.</summary>
        Count,
    }

    /// <summary>
    /// A point that changes an arrangement's parameters (plan §5.11, D19): its position and axis
    /// in the layout's frame, its kind, and what it changes, by <see cref="Id"/>. The Editor
    /// draws each as a handle; a VR tool could draw the same list as things to grab.
    /// </summary>
    public readonly struct ControlPoint
    {
        public readonly string Id;
        public readonly string Label;
        public readonly ControlKind Kind;
        public readonly Vector3 Position;
        public readonly Vector3 Axis;

        public ControlPoint(string id, string label, ControlKind kind, Vector3 position, Vector3 axis)
        {
            Id = id;
            Label = label;
            Kind = kind;
            Position = position;
            Axis = axis;
        }
    }
}
