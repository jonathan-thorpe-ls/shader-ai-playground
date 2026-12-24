using System;
using System.Collections.Generic;
using System.Globalization;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.XR.Toolkit;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.XR.Instrument
{
    /// <summary>
    /// Makes an instrument something hands can arrange (Design §6): selectable, moved whole by a
    /// grip, and reshaped by the points of its arrangement or by any of its objects. Add it beside a
    /// <see cref="PitchedLayout"/>; it brings the rest.
    /// <para>
    /// It says where the handles are and does what a pull asks. It knows no hand, so a test pulls
    /// with three calls. A pull is worked out from the arrangement as it was at the press, never from
    /// the last result, so nothing drifts, and it goes through <see cref="PitchedLayout.Change"/>.
    /// </para>
    /// </summary>
    [NoAutoStaticsCleanup]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PitchedLayout), typeof(Selectable), typeof(LayoutHold))]
    [RequireComponent(typeof(HandleSet), typeof(LayoutGrip), typeof(HoldMarks))]
    [AddComponentMenu("Sonosthesia/XR/Layout Editing")]
    public sealed class LayoutEditing : MonoBehaviour, IHandleTarget
    {
        /// <summary>How far a point goes before the instrument is made again, in metres, and how long at the least between two times, in seconds.</summary>
        public const float PullDistance = 0.0005f, PullInterval = 1f / 30f;

        /// <summary>The space between an object and a handle that stands beside it, in metres.</summary>
        public const float Clearance = 0.025f;

        private const string ObjectPrefix = "object.";

        /// <summary>Where a handle would rather stand: above an object, or before it as the player sees it.</summary>
        private static readonly Vector3 Preferred = new(0f, 0.8f, -0.6f);

        private readonly List<ControlPoint> _controls = new();
        [NonSerialized] private PitchedLayout _layout;
        [NonSerialized] private LayoutCurveSource _source;
        [NonSerialized] private Selectable _selectable;
        [NonSerialized] private HoldMarks _marks;
        [NonSerialized] private XRHistory _history;
        [NonSerialized] private Action<LayoutDefinition> _apply;

        // The pull that goes on.
        [NonSerialized] private string _pulled, _before;
        [NonSerialized] private ArrangementKind _kind;
        [NonSerialized] private bool _isObject, _moved;
        [NonSerialized] private LayoutSlot _slot;
        [NonSerialized] private Vector3 _place, _applied;
        [NonSerialized] private PullGate _gate;

        public event Action HandlesChanged;

        public PitchedLayout Layout => _layout != null ? _layout : _layout = GetComponent<PitchedLayout>();

        public Transform Frame => transform;

        public bool IsPulled => _pulled != null;

        /// <summary>Where a pull is recorded: the scene's workspace, unless a test gives another.</summary>
        public XRHistory History
        {
            get
            {
                if (_history != null) return _history;
                XRWorkspace workspace = XRWorkspace.Of(gameObject.scene);
                return workspace != null ? workspace.History : null;
            }
            set => _history = value;
        }

        /// <summary>Its curves come from Unity's splines, which are shaped there: it has a grip and nothing to pull.</summary>
        public bool IsOnSplines
        {
            get
            {
                if (Layout.Definition.arrangement is not (ArrangementKind.Curve or ArrangementKind.TwoCurves)) return false;
                if (_source == null) _source = GetComponent<LayoutCurveSource>();
                return _source != null && _source.isActiveAndEnabled && (_source.Gives(0) || Layout.Definition.arrangement == ArrangementKind.TwoCurves && _source.Gives(1));
            }
        }

        /// <summary>For builders: the name the panel shows, and the unlit material of the handles, the grip and the brackets.</summary>
        public void Configure(string title, Material marks)
        {
            GetComponent<Selectable>().Configure(title);
            GetComponent<HandleSet>().Configure(marks);
            GetComponent<LayoutGrip>().Configure(marks);
            HoldMarks brackets = GetComponent<HoldMarks>();
            brackets.Configure(marks);
            brackets.InPerform = false;
        }

        private void OnEnable()
        {
            _selectable = GetComponent<Selectable>();
            _marks = GetComponent<HoldMarks>();
            // It is played in Perform: brackets there would flash at each note.
            _marks.InPerform = false;
            Solve();
            Layout.Rebuilt += OnRebuilt;
            // Added in code, the parts it requires were switched on before it was there.
            GetComponent<HandleSet>().Follow(this);
        }

        private void OnDisable()
        {
            ReleaseHandle();
            Layout.Rebuilt -= OnRebuilt;
        }

        /// <summary>The slots are not saved with a scene.</summary>
        private void Solve()
        {
            if (Layout.Slots.Count == 0) Layout.Solve();
        }

        private void OnRebuilt(PitchedLayout layout)
        {
            // Measured again when a pull ends: they are hidden until then.
            if (!IsPulled) _marks.Refresh();
            HandlesChanged?.Invoke();
        }

        // ------------------------------------------------------------------ the handles

        public void CollectHandles(List<HandlePoint> handles)
        {
            handles.Clear();
            if (IsOnSplines) return;
            Solve();
            Arrangements.ControlPoints(Layout.Definition, _controls);
            foreach (ControlPoint c in _controls)
                handles.Add(new HandlePoint(c.Id, c.Label, c.Position, c.Kind == ControlKind.Move ? HandleConstraint.Plane : HandleConstraint.Axis, c.Axis,
                    c.HasLine ? c.From : null, c.Group, StandOf(c.Position)));
        }

        /// <summary>The identifier of one of its objects, as a handle.</summary>
        public static string ObjectHandle(int slot) => ObjectPrefix + slot.ToString(CultureInfo.InvariantCulture);

        /// <summary>One of its objects as a handle: where it is, and how it may be pulled. False when pulling it changes nothing.</summary>
        public bool TryObject(int slot, out HandlePoint point)
        {
            point = default;
            if (Refusal(slot) != null || !TrySlot(slot, out LayoutSlot found)) return false;
            // On a dome what counts is the distance from its middle, whichever way.
            HandleConstraint constraint = Layout.Definition.arrangement == ArrangementKind.Dome ? HandleConstraint.Free : HandleConstraint.Plane;
            Vector3 plane = Vector3.zero;
            Arrangements.ControlPoints(Layout.Definition, _controls);
            foreach (ControlPoint c in _controls)
                if (c.Kind == ControlKind.Move)
                {
                    plane = c.Axis;
                    break;
                }
            point = new HandlePoint(ObjectHandle(slot), found.Label, found.Position, constraint, plane);
            return true;
        }

        /// <summary>Why pulling an object would change nothing, in a few words, or null when it would.</summary>
        public string Refusal(int slot)
        {
            Solve();
            if (!TrySlot(slot, out LayoutSlot found)) return "not a part of it";
            if (IsOnSplines) return "shaped by its splines";
            if (found.Pinned) return "placed by hand";
            return Layout.Definition.arrangement switch
            {
                ArrangementKind.Keyboard => "a key keeps its place",
                ArrangementKind.Ring when new Vector2(found.Position.x, found.Position.z).magnitude < 1e-4f => "the middle keeps its place",
                _ => null,
            };
        }

        private bool TrySlot(int id, out LayoutSlot slot)
        {
            foreach (LayoutSlot one in Layout.Slots)
                if (one.Id == id)
                {
                    slot = one;
                    return true;
                }
            slot = default;
            return false;
        }

        /// <summary>
        /// Where a handle is drawn for a place: the place, or when an object is there, which would
        /// hide it, just outside the object by its nearest side, above or before it where it can.
        /// </summary>
        public Vector3 StandOf(Vector3 place)
        {
            Vector3 stand = place;
            // Out of one object it may be in another: a few times.
            for (int round = 0; round < 4; round++)
            {
                bool inside = false;
                foreach (LayoutSlot slot in Layout.Slots)
                {
                    Vector3 local = Quaternion.Inverse(slot.Rotation) * (stand - slot.Position), half = slot.Size * 0.5f;
                    if (Mathf.Abs(local.x) > half.x + HandleHold.Radius || Mathf.Abs(local.y) > half.y + HandleHold.Radius || Mathf.Abs(local.z) > half.z + HandleHold.Radius) continue;
                    float least = float.MaxValue, far = 0f;
                    Vector3 way = Vector3.up;
                    for (int i = 0; i < 6; i++)
                    {
                        int axis = i >> 1;
                        Vector3 side = Vector3.zero;
                        side[axis] = (i & 1) == 0 ? 1f : -1f;
                        float distance = half[axis] - side[axis] * local[axis];
                        side = slot.Rotation * side;
                        float cost = distance - 0.02f * Vector3.Dot(side, Preferred);
                        if (cost >= least) continue;
                        least = cost;
                        far = distance;
                        way = side;
                    }
                    stand += way * (far + Clearance);
                    inside = true;
                    break;
                }
                if (!inside) break;
            }
            return stand;
        }

        // ------------------------------------------------------------------ a pull

        public bool PressHandle(string id)
        {
            if (IsPulled || id == null) return false;
            Solve();
            _isObject = false;
            if (id.StartsWith(ObjectPrefix, StringComparison.Ordinal))
            {
                if (!int.TryParse(id.Substring(ObjectPrefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out int slot) ||
                    Refusal(slot) != null || !TrySlot(slot, out _slot)) return false;
                _isObject = true;
                _place = _slot.Position;
            }
            else
            {
                if (IsOnSplines) return false;
                Arrangements.ControlPoints(Layout.Definition, _controls);
                int at = _controls.FindIndex(c => c.Id == id);
                if (at < 0) return false;
                _place = _controls[at].Position;
            }
            _pulled = id;
            _kind = Layout.Definition.arrangement;
            _before = ArrangementStep.Read(Layout.Definition);
            _applied = _place;
            _moved = false;
            _gate.Reset();
            // The place at the press counts as acted on: a hold that does not move makes nothing again.
            _gate.Passes(_place, double.NegativeInfinity, PullDistance, PullInterval);
            if (_marks != null && Application.isPlaying) _marks.enabled = false;
            // Nothing moved, but the handles look otherwise during a pull.
            HandlesChanged?.Invoke();
            return true;
        }

        public void PullHandle(Vector3 place, double time)
        {
            if (!IsPulled) return;
            _place = place;
            if (_gate.Passes(place, time, PullDistance, PullInterval)) Apply();
        }

        private void Apply()
        {
            // Another arrangement was chosen meanwhile: the pull has nothing to act on.
            if (Layout.Definition.arrangement != _kind) return;
            _applied = _place;
            _moved = true;
            _apply ??= Reshape;
            Layout.Change(_apply);
        }

        private void Reshape(LayoutDefinition d)
        {
            ArrangementStep.Write(d, _before);
            if (_isObject) Arrangements.MoveSlot(d, _slot, _place);
            else Arrangements.ApplyControlPoint(d, _pulled, _place);
        }

        public void ReleaseHandle()
        {
            if (!IsPulled) return;
            if (_place != _applied) Apply();
            string name = StepName();
            string after = _moved && Layout.Definition.arrangement == _kind ? ArrangementStep.Read(Layout.Definition) : _before;
            _pulled = null;
            if (after != _before) History?.Record(new ArrangementStep(name, Layout, _kind, _before, after));
            if (_marks != null && Application.isPlaying)
            {
                _marks.enabled = isActiveAndEnabled;
                _marks.Refresh();
            }
            HandlesChanged?.Invoke();
        }

        private string StepName()
        {
            string title = _selectable != null ? _selectable.Title : name;
            string value = null;
            foreach (ControlPoint c in _controls)
                if (c.Id == _pulled && c.Kind == ControlKind.Move && c.Id != "grid.cell")
                    value = "move " + c.Label;
            value ??= DescribeHandle(_pulled);
            return value.Length > 0 ? $"{title}: {value}" : "Reshape " + title;
        }

        public string DescribeHandle(string id)
        {
            if (id == null) return "";
            if (id.StartsWith(ObjectPrefix, StringComparison.Ordinal)) return DescribeObject();
            return Arrangements.DescribeControlPoint(Layout.Definition, id);
        }

        /// <summary>What pulling an object changes: the value of the arrangement it stands for.</summary>
        private string DescribeObject()
        {
            LayoutDefinition d = Layout.Definition;
            bool first = _slot.Place < 1e-4f, last = _slot.Place > 1f - 1e-4f;
            return d.arrangement switch
            {
                ArrangementKind.Line => first ? "start" : last ? "end" : Arrangements.DescribeControlPoint(d, "line.bend"),
                ArrangementKind.Curve => first ? "start" : last ? "end" : "curve",
                ArrangementKind.TwoCurves => "both curves",
                ArrangementKind.Ring => Arrangements.DescribeControlPoint(d, "ring.radius"),
                ArrangementKind.Spiral => Arrangements.DescribeControlPoint(d, "spiral.radius"),
                ArrangementKind.Dome => Arrangements.DescribeControlPoint(d, "dome.radius"),
                ArrangementKind.Grid => Arrangements.DescribeControlPoint(d, "grid.cell"),
                _ => _slot.Label,
            };
        }
    }
}
