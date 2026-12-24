using System;
using System.Collections.Generic;
using Sonosthesia.Instrument.Pitch;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout
{
    /// <summary>
    /// A pitch as it was typed and the note number it resolved to (plan §5.3, D3): every pitch
    /// field of a layout holds one. A text that resolves to nothing leaves the number as it was.
    /// </summary>
    [Serializable]
    public class TypedPitch
    {
        [Tooltip("The pitch as typed: 61.5, A#3, C4 +14c, 440Hz, 3/2, +702c, @5, Sa, Ga', Snare.")]
        public string text = "60";
        [Tooltip("The note number it resolved to (69 is A4); kept when the text resolves to nothing.")]
        public float note = 60f;

        public TypedPitch() { }

        public TypedPitch(string text, float note)
        {
            this.text = text;
            this.note = note;
        }

        public TypedPitch Clone() => new(text, note);

        /// <summary>Reads the text again in a context: the number is updated when it resolves; the problem, or null, is returned.</summary>
        public string Resolve(in PitchContext context, out PitchForm form)
        {
            ResolvedPitch resolved = PitchNotation.Resolve(text, context);
            form = resolved.Form;
            if (!resolved.IsValid) return resolved.Problem;
            note = (float)resolved.Note;
            return null;
        }

        public override string ToString() => text;
    }

    public enum RangeMode
    {
        /// <summary>A first step and a count.</summary>
        Steps,
        /// <summary>A lowest and a highest pitch, which give the steps between them.</summary>
        Pitches,
    }

    /// <summary>The pitches of a layout (plan §5.4): a tuning, a scale, a root, a reference, a range.</summary>
    [Serializable]
    public class PitchSetDefinition
    {
        [Tooltip("The tuning's identifier in the pitch library (its file name): 12-edo, shruti-22, slendro-kanyut-mesem.")]
        public string tuning = "12-edo";
        [Tooltip("The scale's identifier in the pitch library, or empty for every degree of the tuning: ionian, raga-yaman, melakarta-29.")]
        public string scale = "ionian";
        [Tooltip("The root: where the tuning's degree 0 lies. Any notation that needs no root.")]
        public TypedPitch root = new("C4", 60f);
        [Tooltip("The frequency of A4 (D5). It moves note names and what is counted from a root written as one; not a pitch typed in hertz or as a number.")]
        public float referenceA4 = 440f;
        [Tooltip("The octave number of note 60: 4 shows it as C4, 3 as C3 (as Ableton Live does).")]
        public int middleCOctave = 4;
        public RangeMode rangeMode = RangeMode.Steps;
        [Tooltip("The first step of the range: 0 is the root.")]
        public int firstStep;
        [Tooltip("How many steps the range has.")]
        [Min(0)] public int stepCount = 8;
        [Tooltip("The lowest pitch, for a range given by pitches.")]
        public TypedPitch lowest = new("C4", 60f);
        [Tooltip("The highest pitch, for a range given by pitches.")]
        public TypedPitch highest = new("C5", 72f);
    }

    /// <summary>The arrangements (plan §5.7, D12; the two on curves since Phase 3). Saved by number: a new one goes at the end.</summary>
    public enum ArrangementKind { Line, Keyboard, Grid, Ring, Spiral, Dome, Free, Curve, TwoCurves }

    public enum LineSpacing
    {
        /// <summary>The same distance between neighbours.</summary>
        Even,
        /// <summary>Distances in proportion to the interval between neighbours.</summary>
        ByInterval,
    }

    /// <summary>
    /// A line, or with a bend an arc (plan §5.7): bars, a harp, a row of pads. The arc bows away
    /// from a player on the near side (−z), its ends towards them.
    /// </summary>
    [Serializable]
    public class LineParameters
    {
        public Vector3 start = new(-0.5f, 0f, 0f);
        public Vector3 end = new(0.5f, 0f, 0f);
        [Tooltip("The angle the arc spans, in degrees: 0 is straight, 180 a half circle.")]
        [Range(0f, 300f)] public float bend;
        public LineSpacing spacing = LineSpacing.Even;
    }

    public enum GhostMode
    {
        /// <summary>The degrees the scale leaves out are made, and write no channel.</summary>
        Ghosts,
        /// <summary>They are left out.</summary>
        Omit,
    }

    /// <summary>
    /// A keyboard (plan §5.7): two rows. The rows are decided by a scale of their own (the major
    /// scale by default: on 12 equal steps on C, the piano); the keys the pitch set's scale leaves
    /// out are ghosts, or are left out.
    /// </summary>
    [Serializable]
    public class KeyboardParameters
    {
        [Tooltip("Width, height and length of a key of the lower row, in metres.")]
        public Vector3 keySize = new(0.022f, 0.02f, 0.14f);
        [Min(0f)] public float gap = 0.002f;
        [Tooltip("Width and length of an upper key, as fractions of a lower one.")]
        public Vector2 upperScale = new(0.6f, 0.62f);
        [Tooltip("How much higher the upper row sits.")]
        public float upperRaise = 0.012f;
        [Tooltip("The scale whose degrees make the lower row; the rest of the tuning is the upper row. Empty: every key in the lower row.")]
        public string rows = "ionian";
        public GhostMode ghosts = GhostMode.Ghosts;
    }

    /// <summary>A grid (plan §5.7): the slot at column c and row r takes step first + c × a + r × b.</summary>
    [Serializable]
    public class GridParameters
    {
        [Min(1)] public int columns = 8;
        [Min(1)] public int rows = 4;
        [Tooltip("Steps from one column to the next (a).")]
        public int columnStep = 1;
        [Tooltip("Steps from one row to the next (b): 5 is a fourth on 12 equal steps.")]
        public int rowStep = 5;
        [Tooltip("The cell, in metres: across and along.")]
        public Vector2 cell = new(0.07f, 0.07f);
        [Tooltip("Hexagonal cells: odd rows shifted by half a cell.")]
        public bool hexagonal;
    }

    /// <summary>A ring (plan §5.7): a handpan, with the first step at the centre or not.</summary>
    [Serializable]
    public class RingParameters
    {
        [Min(0f)] public float radius = 0.25f;
        [Tooltip("The first step of the order at the centre, the others around it.")]
        public bool centre = true;
        [Tooltip("Where the ring starts, in degrees: 0 is towards the player (−z).")]
        public float startAngle;
        public bool clockwise = true;
    }

    /// <summary>A spiral (plan §5.7): the degree is the angle and the period the turn, so one degree lies on one spoke.</summary>
    [Serializable]
    public class SpiralParameters
    {
        [Min(0f)] public float radius = 0.15f;
        [Tooltip("Radius added per period.")]
        public float growthPerPeriod = 0.08f;
        [Tooltip("Height added per period: with it, a helix.")]
        public float risePerPeriod;
    }

    /// <summary>A dome (plan §5.7): an even spread on a cap of a sphere, by a Fibonacci lattice.</summary>
    [Serializable]
    public class DomeParameters
    {
        [Tooltip("The sphere's radius; facing in, a reach.")]
        [Min(0.01f)] public float radius = 0.9f;
        [Tooltip("The angle the cap spans, in degrees: 360 is the whole sphere.")]
        [Range(1f, 360f)] public float capAngle = 140f;
        [Tooltip("The cap's centre, as a direction from the layout's origin.")]
        public Vector3 axis = new(0f, 0.35f, 1f);
        [Tooltip("Elements face the centre (a player inside), or away from it.")]
        public bool facingIn = true;
    }

    /// <summary>A slot placed by hand (plan §5.6), with a pitch of its own.</summary>
    [Serializable]
    public class FreeSlot
    {
        [Tooltip("Stable: kept when slots are added or removed.")]
        public int id;
        public string name = "";
        public Vector3 position;
        public Vector3 rotation;
        public TypedPitch pitch = new("60", 60f);
        [Tooltip("A small number the templates and the colours may use.")]
        public int classIndex;
        [Tooltip("A template by name; empty for the class's or the default.")]
        public string template = "";
    }

    [Serializable]
    public class FreeParameters
    {
        public List<FreeSlot> slots = new();

        /// <summary>An identifier no slot has: one above the largest.</summary>
        public int NextId()
        {
            int next = 1;
            foreach (FreeSlot slot in slots) next = Math.Max(next, slot.id + 1);
            return next;
        }
    }

    /// <summary>
    /// A cubic Bézier curve (Phase 3 §5.5): two ends, and a tangent handle at each, kept as an
    /// offset from its end so that moving the end takes the handle along.
    /// </summary>
    [Serializable]
    public class CurveShape
    {
        public Vector3 start = new(-0.5f, 0f, 0f);
        public Vector3 end = new(0.5f, 0f, 0f);
        [Tooltip("From the start: the way the curve leaves it, and how far it goes on that way.")]
        public Vector3 startHandle = new(0.25f, 0f, 0.25f);
        [Tooltip("From the end: the way back along the curve, and how far it goes on that way.")]
        public Vector3 endHandle = new(-0.25f, 0f, 0.25f);

        public CurveShape() { }

        public CurveShape(Vector3 start, Vector3 startHandle, Vector3 end, Vector3 endHandle)
        {
            this.start = start;
            this.startHandle = startHandle;
            this.end = end;
            this.endHandle = endHandle;
        }

        /// <summary>
        /// A curve of several segments, taken from elsewhere (a spline of the scene, by a
        /// <see cref="LayoutCurveSource"/>). When there are any they are the curve, and the ends and
        /// handles above are not read.
        /// </summary>
        [HideInInspector] public List<CurveSegment> segments = new();
        /// <summary>Whether the last segment ends where the first begins, so that the last object must not fall on the first.</summary>
        [HideInInspector] public bool closed;

        public bool HasSegments => segments != null && segments.Count > 0;

        /// <summary>Makes a curve of several segments one of the layout's own: the same ends and directions there, as one segment.</summary>
        public void Simplify()
        {
            if (!HasSegments) return;
            CurveSegment first = segments[0], last = segments[segments.Count - 1];
            float third = new CurvePath(this).Length / 3f;
            start = first.p0;
            end = last.p3;
            startHandle = segments.Count == 1 ? first.p1 - first.p0 : (first.p1 - first.p0).normalized * third;
            endHandle = segments.Count == 1 ? last.p2 - last.p3 : (last.p2 - last.p3).normalized * third;
            segments.Clear();
            closed = false;
        }

        /// <summary>The same curve, run the other way.</summary>
        public void Reverse()
        {
            if (HasSegments)
            {
                segments.Reverse();
                for (int i = 0; i < segments.Count; i++)
                {
                    CurveSegment s = segments[i];
                    segments[i] = new CurveSegment(s.p3, s.p2, s.p1, s.p0);
                }
            }
            (start, end) = (end, start);
            (startHandle, endHandle) = (endHandle, startHandle);
        }
    }

    /// <summary>One cubic Bézier segment of a longer curve: its ends, and the two points that bend it.</summary>
    [Serializable]
    public struct CurveSegment
    {
        public Vector3 p0, p1, p2, p3;

        public CurveSegment(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3)
        {
            this.p0 = p0;
            this.p1 = p1;
            this.p2 = p2;
            this.p3 = p3;
        }

        /// <summary>Whether every point is within a distance of another segment's.</summary>
        public bool IsNear(in CurveSegment other, float distance)
        {
            float most = distance * distance;
            return (p0 - other.p0).sqrMagnitude <= most && (p1 - other.p1).sqrMagnitude <= most && (p2 - other.p2).sqrMagnitude <= most && (p3 - other.p3).sqrMagnitude <= most;
        }
    }

    public enum CurveTurn
    {
        /// <summary>The objects follow the curve's direction, up and down too, as upright as it lets them be.</summary>
        Follow,
        /// <summary>They stay level, and turn with the curve as it is seen from above.</summary>
        Level,
    }

    /// <summary>Objects along a curve (Phase 3 §5.5), at distances measured along it.</summary>
    [Serializable]
    public class CurveParameters : CurveShape
    {
        public LineSpacing spacing = LineSpacing.Even;
        public CurveTurn turn = CurveTurn.Follow;
        [Tooltip("Degrees about the curve's direction, for every object.")]
        public float roll;
    }

    public enum SpanWidth
    {
        /// <summary>The template's width.</summary>
        Template,
        /// <summary>The room between neighbours at the narrower end, less a gap.</summary>
        Fill,
    }

    /// <summary>
    /// Objects between two curves (Phase 3 §5.6): each reaches from its place on curve a to the
    /// same place on curve b, so that the curves decide its length.
    /// </summary>
    [Serializable]
    public class TwoCurvesParameters
    {
        public CurveShape a = new(new Vector3(-0.4f, 0f, -0.12f), new Vector3(0.2f, 0f, 0f), new Vector3(0.4f, 0f, -0.12f), new Vector3(-0.2f, 0f, 0f));
        public CurveShape b = new(new Vector3(-0.4f, 0f, 0.2f), new Vector3(0.2f, 0f, 0f), new Vector3(0.4f, 0f, 0.08f), new Vector3(-0.2f, 0f, 0f));
        public LineSpacing spacing = LineSpacing.Even;
        [Tooltip("The object's axis that runs from curve a to curve b: Z for a bar, Y for a string.")]
        public LayoutAxis longAxis = LayoutAxis.Z;
        [Tooltip("How far each object stays back from curve a, in metres. Below 0 it reaches past it.")]
        public float marginA;
        [Tooltip("How far each object stays back from curve b, in metres. Below 0 it reaches past it.")]
        public float marginB;
        [Tooltip("Template: the template's width. Fill: the room between neighbours at the narrower end.")]
        public SpanWidth width = SpanWidth.Template;
        [Tooltip("With Fill, the part of the room between neighbours that is left empty.")]
        [Range(0f, Arrangements.MostGap)] public float fillGap = 0.1f;
        [Tooltip("Degrees about the line from curve a to curve b, for every object.")]
        public float roll;
    }

    public enum OrderMode
    {
        /// <summary>Lowest first.</summary>
        Rising,
        /// <summary>The lowest in the middle, then alternately right and left, as on a kalimba.</summary>
        Alternating,
        /// <summary>Each next place is g steps further (7 of 12 gives the circle of fifths).</summary>
        Generator,
        /// <summary>A list written by hand: for each place, the index of its step in the range.</summary>
        Manual,
    }

    /// <summary>Which step goes to which place, for the arrangements that take their steps from the range (plan §5.7).</summary>
    [Serializable]
    public class OrderSettings
    {
        public OrderMode mode = OrderMode.Rising;
        [Tooltip("For the generator: steps from one place to the next.")]
        public int generator = 7;
        [Tooltip("For the manual order: for each place, the index of its step in the range.")]
        public List<int> manual = new();
    }

    public enum SizeMode
    {
        None,
        /// <summary>Length in proportion to 1 / f, as a string.</summary>
        String,
        /// <summary>Length in proportion to 1 / √f, as a bar.</summary>
        Bar,
        /// <summary>Length at the lowest pitch times a curve of the place of the pitch in the range.</summary>
        Curve,
    }

    public enum LayoutAxis { X, Y, Z }

    /// <summary>Lengths that follow the pitch (plan §5.7).</summary>
    [Serializable]
    public class SizeByPitch
    {
        public SizeMode mode = SizeMode.None;
        [Tooltip("The length of the lowest pitch, in metres.")]
        [Min(0.001f)] public float lengthAtLowest = 0.4f;
        [Min(0.001f)] public float least = 0.05f;
        [Min(0.001f)] public float greatest = 2f;
        [Tooltip("The axis of the element that takes the length.")]
        public LayoutAxis axis = LayoutAxis.Z;
        [Tooltip("For the curve: the factor of the length at the lowest pitch, across the range from 0 to 1.")]
        public AnimationCurve curve = AnimationCurve.Linear(0f, 1f, 1f, 0.5f);
    }

    public enum ContactKind
    {
        /// <summary>A touch volume (a Touch Source): actors and hands enter it.</summary>
        Touch,
        /// <summary>A body that collides (a Collision Channel Source): strikers hit it.</summary>
        Collision,
    }

    public enum TemplateShape { Cube, Cylinder, Sphere, Capsule }

    /// <summary>
    /// What each object is (plan §5.9, D15): a description the layout builds from a primitive, or
    /// a prefab with its own endpoint and source.
    /// </summary>
    [Serializable]
    public class ElementTemplate
    {
        [Tooltip("The name classes and overrides use.")]
        public string name = "key";
        [Tooltip("A prefab with an endpoint and a source; empty to build from the description below.")]
        public GameObject prefab;
        [Tooltip("The prefab's own size, which the slot's size is divided by.")]
        public Vector3 prefabSize = Vector3.one;
        public TemplateShape shape = TemplateShape.Cube;
        [Tooltip("The size of an element, in metres, before the arrangement or the pitch changes it.")]
        public Vector3 size = new(0.04f, 0.03f, 0.2f);
        public ContactKind contact = ContactKind.Touch;
        [Range(0f, 1f)] public float sharpness = 0.5f;
        [Range(0f, 1f)] public float hardness = 0.6f;
        [Tooltip("The material; the colour is set per element.")]
        public Material material;

        public bool IsPrefab => prefab != null;

        public ElementTemplate Clone() => (ElementTemplate)MemberwiseClone();
    }

    /// <summary>The channels a layout's elements write (plan §5.9, D16): one per kind of contact, of its pitched schema.</summary>
    [Serializable]
    public class LayoutChannels
    {
        [Tooltip("The channel of touch elements: a row of schema pitchedTouch.")]
        public string touch = "layout-touch";
        [Tooltip("The channel of collision elements: a row of schema pitchedCollision.")]
        public string collision = "layout-strike";
    }

    /// <summary>How elements are coloured (plan §5.10, D17): by their place in the period, the root marked.</summary>
    [Serializable]
    public class LayoutColors
    {
        public bool byDegree = true;
        [Range(0f, 1f)] public float saturation = 0.55f;
        [Range(0f, 1f)] public float value = 0.85f;
        public Color root = new(1f, 0.93f, 0.8f);
        public Color ghost = new(0.25f, 0.25f, 0.27f);
        [Tooltip("The colour of every element when not by degree.")]
        public Color plain = new(0.6f, 0.6f, 0.65f);
    }

    [Flags]
    public enum OverrideParts
    {
        None = 0,
        Pose = 1,
        Size = 2,
        Pitch = 4,
        Template = 8,
        Muted = 16,
    }

    /// <summary>
    /// What a hand changed on one slot (plan §5.8): its pose (which pins it), its size, its pitch,
    /// its template, or that it is muted. Kept by the slot's identifier when the slot goes, and
    /// acting again if it returns.
    /// </summary>
    [Serializable]
    public class SlotOverride
    {
        public int id;
        public OverrideParts parts;
        public Vector3 position;
        public Quaternion rotation = Quaternion.identity;
        public Vector3 size = Vector3.one;
        public TypedPitch pitch = new("60", 60f);
        public string template = "";

        public bool Has(OverrideParts part) => (parts & part) != 0;
    }

    /// <summary>A template chosen for a class of slots (a keyboard's upper row, a dome's ring).</summary>
    [Serializable]
    public class ClassTemplate
    {
        public int classIndex;
        public string template = "";
    }

    /// <summary>
    /// The whole of a layout (plan §5.8): its pitches, its arrangement and the arrangement's
    /// settings, its templates, channels, colours and overrides. Plain data, read and written as
    /// JSON, so that a layout made while a scene runs can be kept; references to assets (prefabs,
    /// materials) are kept by the instance only.
    /// </summary>
    [Serializable]
    public class LayoutDefinition
    {
        public PitchSetDefinition pitches = new();
        public ArrangementKind arrangement = ArrangementKind.Line;
        public LineParameters line = new();
        public KeyboardParameters keyboard = new();
        public GridParameters grid = new();
        public RingParameters ring = new();
        public SpiralParameters spiral = new();
        public DomeParameters dome = new();
        public FreeParameters free = new();
        public CurveParameters curve = new();
        public TwoCurvesParameters twoCurves = new();
        public OrderSettings order = new();
        public SizeByPitch sizeByPitch = new();
        public List<ElementTemplate> templates = new() { new ElementTemplate() };
        [Tooltip("The template every slot takes unless its class or an override names another.")]
        public string defaultTemplate = "key";
        public List<ClassTemplate> classTemplates = new();
        public LayoutChannels channels = new();
        public LayoutColors colors = new();
        public List<SlotOverride> overrides = new();

        /// <summary>The parameters of the arrangement in use; the other blocks change nothing until the kind changes.</summary>
        public object BlockInUse => arrangement switch
        {
            ArrangementKind.Line => line,
            ArrangementKind.Keyboard => keyboard,
            ArrangementKind.Grid => grid,
            ArrangementKind.Ring => ring,
            ArrangementKind.Spiral => spiral,
            ArrangementKind.Dome => dome,
            ArrangementKind.Curve => curve,
            ArrangementKind.TwoCurves => twoCurves,
            _ => free,
        };

        public string ToJson(bool pretty = true) => JsonUtility.ToJson(this, pretty);

        public static LayoutDefinition FromJson(string json)
        {
            LayoutDefinition made = new();
            JsonUtility.FromJsonOverwrite(json, made);
            return made;
        }

        public LayoutDefinition Clone() => FromJson(ToJson(false));

        public ElementTemplate Template(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (ElementTemplate template in templates)
                if (template != null && template.name == name) return template;
            return null;
        }

        /// <summary>The template of a slot: its override's, its class's, or the default; null if none is found.</summary>
        public ElementTemplate TemplateOf(int classIndex, string overrideName)
        {
            ElementTemplate found = Template(overrideName);
            if (found != null) return found;
            foreach (ClassTemplate entry in classTemplates)
                if (entry != null && entry.classIndex == classIndex && (found = Template(entry.template)) != null) return found;
            return Template(defaultTemplate) ?? (templates.Count > 0 ? templates[0] : null);
        }

        public SlotOverride Override(int id)
        {
            foreach (SlotOverride entry in overrides)
                if (entry != null && entry.id == id) return entry;
            return null;
        }

        /// <summary>The override of a slot, made if it has none.</summary>
        public SlotOverride OverrideOrNew(int id)
        {
            SlotOverride found = Override(id);
            if (found != null) return found;
            found = new SlotOverride { id = id };
            overrides.Add(found);
            return found;
        }

        /// <summary>Takes parts away from a slot's override, and the override when nothing is left.</summary>
        public bool ClearOverride(int id, OverrideParts parts = (OverrideParts)~0)
        {
            SlotOverride found = Override(id);
            if (found == null) return false;
            found.parts &= ~parts;
            if (found.parts == OverrideParts.None) overrides.Remove(found);
            return true;
        }
    }
}
