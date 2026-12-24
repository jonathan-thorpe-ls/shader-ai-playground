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
        /// <summary>How much smaller its object is made on every side, so that no two show faces in one plane (<see cref="FaceFighting"/>): a fraction of a millimetre, or 0.</summary>
        public float Inset;
        /// <summary>The size its object is made at.</summary>
        public Vector3 MadeSize => Size - Vector3.one * (2f * Inset);
        /// <summary>With size by pitch: the length its pitch gives for a length of 1 at the lowest, before the least and greatest; else 0.</summary>
        public float LengthFactor;
        /// <summary>How far along a line or a curve its place is, from 0 to 1.</summary>
        public float Place;
        /// <summary>Between two curves with <see cref="SpanWidth.Fill"/>: the room to its nearer neighbour at the narrower end, of which it leaves a part empty; else 0.</summary>
        public float Room;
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
        /// <summary>The axis a point tied to one slides along; for a point moved anywhere, the normal of the plane it is dragged in, or zero for the layout's own (y up).</summary>
        public readonly Vector3 Axis;
        /// <summary>Where the line drawn to the point starts, when <see cref="HasLine"/>: the centre a radius is counted from.</summary>
        public readonly Vector3 From;
        public readonly bool HasLine;
        /// <summary>Which of the arrangement's curves it belongs to, by <see cref="Arrangements.Curves"/>; 0 for any other.</summary>
        public readonly int Group;

        public ControlPoint(string id, string label, ControlKind kind, Vector3 position, Vector3 axis, Vector3? from = null, int group = 0)
        {
            Group = group;
            Id = id;
            Label = label;
            Kind = kind;
            Position = position;
            Axis = axis;
            From = from ?? position;
            HasLine = from.HasValue;
        }
    }
}
