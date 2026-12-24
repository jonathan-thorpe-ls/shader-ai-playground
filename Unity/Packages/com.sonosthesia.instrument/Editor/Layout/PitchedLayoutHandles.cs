using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout.Editor
{
    /// <summary>
    /// The handles of a layout in the Scene view (Phase 3 §5.2, §5.3): one at each control point of
    /// its arrangement, and one at each face of one object, for its size. What each point is and
    /// what a drag writes is the runtime's (<see cref="Arrangements.ControlPoints"/>,
    /// <see cref="ElementSizes"/>); here they are only drawn and dragged. The whole drag is one
    /// undo step.
    /// </summary>
    [InitializeOnLoad]
    [NoAutoStaticsCleanup]
    public static class PitchedLayoutHandles
    {
        private const string ShownKey = "Sonosthesia.PitchedLayout.Handles";
        private const string ThisOnlyKey = "Sonosthesia.PitchedLayout.ThisOneOnly";
        private static readonly Color PointColor = new(0.35f, 0.9f, 1f, 1f);
        /// <summary>The second of two curves, and its points.</summary>
        private static readonly Color SecondColor = new(1f, 0.55f, 0.95f, 1f);
        private static readonly Color SizeColor = new(1f, 0.62f, 0.25f, 1f);
        private static readonly int PointHint = "PitchedLayoutPoint".GetHashCode();
        private static readonly int SizeHint = "PitchedLayoutSize".GetHashCode();
        private static readonly List<ControlPoint> Points = new();
        private static readonly List<SizePoint> Faces = new();
        private static readonly List<int> Controls = new();
        private static readonly List<CurveShape> Curves = new();
        private static GUIStyle _value;

        /// <summary>The point last clicked, which shows its three axes.</summary>
        private static (PitchedLayout layout, string id) _clicked;
        /// <summary>The element last selected, which shows the size handles when its layout is selected after it.</summary>
        private static (PitchedLayout layout, int id) _chosen = (null, -1);

        // The drag in progress: what is kept from its press until its release.
        private static int _held;
        private static Vector3 _heldDirection;
        private static Vector3 _heldOffset;
        private static LayoutSlot _heldSlot;
        private static string _heldLimit;

        // The element Unity's Move tool may be moving, and where it was when last seen.
        private static PitchedElement _moving;
        private static Vector3 _movedTo;
        private static bool _dragged;

        static PitchedLayoutHandles()
        {
            Selection.selectionChanged += Choose;
            // An undo puts back the definition and the objects; the slots are worked out from them.
            Undo.undoRedoPerformed += () =>
            {
                PitchedLayout layout = PitchedLayoutSceneView.Selected();
                if (layout != null) layout.Solve();
            };
        }

        private static void Choose()
        {
            GameObject chosen = Selection.activeGameObject;
            if (chosen != null && chosen.TryGetComponent(out PitchedElement element) && element.Layout != null)
                _chosen = (element.Layout, element.Id);
        }

        /// <summary>Whether a selected layout shows its handles with any tool; the layout's own tool always does.</summary>
        public static bool Shown
        {
            get => EditorPrefs.GetBool(ShownKey, true);
            set
            {
                EditorPrefs.SetBool(ShownKey, value);
                SceneView.RepaintAll();
            }
        }

        /// <summary>Whether a size dragged or a shape chosen changes the shown object alone, as an override, or every object of its template.</summary>
        public static bool ThisOneOnly
        {
            get => SessionState.GetBool(ThisOnlyKey, false);
            set
            {
                SessionState.SetBool(ThisOnlyKey, value);
                SceneView.RepaintAll();
            }
        }

        /// <summary>The slot whose object shows the size handles: the element selected, else the one selected last, else the middle of the range.</summary>
        public static bool TryShown(PitchedLayout layout, out LayoutSlot slot)
        {
            slot = default;
            if (layout == null) return false;
            if (layout.Slots.Count == 0) layout.Solve();
            IReadOnlyList<LayoutSlot> slots = layout.Slots;
            int id = _chosen.layout == layout ? _chosen.id : -1;
            GameObject selected = Selection.activeGameObject;
            if (selected != null && selected.TryGetComponent(out PitchedElement element) && element.Layout == layout)
            {
                id = element.Id;
                _chosen = (layout, id);
            }
            if (id >= 0)
                foreach (LayoutSlot one in slots)
                    if (one.Id == id)
                    {
                        slot = one;
                        return true;
                    }
            int middle = ElementSizes.Middle(layout.Definition, slots);
            if (middle < 0) return false;
            slot = slots[middle];
            return true;
        }

        /// <summary>Gives the shown object's template another shape, or with <see cref="ThisOneOnly"/> that object alone.</summary>
        public static void SetShape(PitchedLayout layout, TemplateShape shape)
        {
            if (!TryShown(layout, out LayoutSlot slot)) return;
            ElementTemplate template = layout.Definition.Template(slot.Template);
            if (template == null || template.IsPrefab || template.shape == shape) return;
            bool thisOnly = ThisOneOnly;
            LayoutEditorHooks.Change(layout, $"Shape {shape}", d => ElementSizes.SetShape(d, slot, shape, thisOnly));
        }

        /// <summary>
        /// Lets the arrangement go with an element that Unity's Move tool is moving: called for
        /// every event of the Scene view, whether the handles show or not. Only what moves while
        /// a control of the view is held counts, so that selecting an element moves nothing.
        /// </summary>
        public static void FollowMoveTool(PitchedLayout layout)
        {
            GameObject selected = Selection.activeGameObject;
            if (Selection.count != 1 || Tools.current is not (Tool.Move or Tool.Transform) || selected == null ||
                !selected.TryGetComponent(out PitchedElement element) || element.Layout != layout)
            {
                _moving = null;
                return;
            }
            Vector3 at = element.transform.localPosition;
            bool dragged = GUIUtility.hotControl != 0 && GUIUtility.hotControl != _held;
            if (_moving == element && (dragged || _dragged) && at != _movedTo)
            {
                LayoutEditorHooks.MoveElement(layout, element, ThisOneOnly);
                at = element.transform.localPosition;
            }
            _moving = element;
            _movedTo = at;
            _dragged = dragged;
        }

        /// <summary>Draws the handles of a layout and answers the mouse: called for every event of the Scene view.</summary>
        public static void Draw(PitchedLayout layout)
        {
            if (layout == null || layout.Definition == null) return;
            if (GUIUtility.hotControl != _held) _held = 0;
            _value ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 13, normal = { textColor = Color.white } };
            Matrix4x4 before = Handles.matrix;
            Handles.matrix = Matrix4x4.identity;
            // The controls are all asked for before anything is drawn: the axes of the point last
            // clicked have controls of their own, and move to another point at a press.
            Controls.Clear();
            Points.Clear();
            Arrangements.ControlPoints(layout.Definition, Points);
            for (int i = 0; i < Points.Count; i++) Controls.Add(GUIUtility.GetControlID(PointHint, FocusType.Passive));
            for (int i = 0; i < 6; i++) Controls.Add(GUIUtility.GetControlID(SizeHint, FocusType.Passive));
            if (Event.current.type == EventType.Repaint) DrawCurves(layout);
            DrawPoints(layout);
            DrawFaces(layout, Points.Count);
            Handles.matrix = before;
        }

        // ------------------------------------------------------------------ the arrangement

        private static void DrawCurves(PitchedLayout layout)
        {
            Transform frame = layout.transform;
            Arrangements.Curves(layout.Definition, Curves);
            for (int i = 0; i < Curves.Count; i++)
            {
                CurveShape c = Curves[i];
                if (c.HasSegments)
                {
                    foreach (CurveSegment s in c.segments)
                        Handles.DrawBezier(frame.TransformPoint(s.p0), frame.TransformPoint(s.p3), frame.TransformPoint(s.p1), frame.TransformPoint(s.p2), ColorOf(i), null, 3f);
                    continue;
                }
                Handles.DrawBezier(frame.TransformPoint(c.start), frame.TransformPoint(c.end), frame.TransformPoint(c.start + c.startHandle),
                    frame.TransformPoint(c.end + c.endHandle), ColorOf(i), null, 3f);
            }
        }

        private static Color ColorOf(int group) => group == 0 ? PointColor : SecondColor;

        private static void DrawPoints(PitchedLayout layout)
        {
            Transform frame = layout.transform;
            for (int i = 0; i < Points.Count; i++)
            {
                ControlPoint point = Points[i];
                int control = Controls[i];
                bool held = _held == control;
                Vector3 world = frame.TransformPoint(point.Position);
                float size = HandleUtility.GetHandleSize(world);
                Vector3 offset = held ? _heldOffset : BesideTheGizmo(world, size);
                // On an element that Unity's Move tool holds: the tool's own gizmo moves the point.
                if (!held && offset != Vector3.zero && _moving != null) continue;
                bool free = point.Kind == ControlKind.Move;
                Vector3 axis = point.Axis.sqrMagnitude > 0f ? point.Axis : free ? Vector3.up : Vector3.right;
                Vector3 direction = held ? _heldDirection : frame.TransformDirection(axis).normalized;

                Handles.color = ColorOf(point.Group);
                if (Event.current.type == EventType.Repaint)
                {
                    if (point.HasLine) Handles.DrawAAPolyLine(2f, frame.TransformPoint(point.From), world);
                    if (offset != Vector3.zero) Handles.DrawDottedLine(world, world + offset, 2f);
                }

                EditorGUI.BeginChangeCheck();
                Vector3 moved = world;
                if (free)
                {
                    // Before the dot, so that at the crossing of the axes the dot is the one pressed.
                    if (_clicked.layout == layout && _clicked.id == point.Id && !held)
                        moved = Handles.PositionHandle(world + offset, frame.rotation) - offset;
                    bool byAxes = EditorGUI.EndChangeCheck();
                    EditorGUI.BeginChangeCheck();
                    Handles.color = ColorOf(point.Group);
                    Vector3 dragged = Slide2D(control, world, offset, direction, frame, size * 0.06f);
                    if (EditorGUI.EndChangeCheck()) moved = dragged;
                    else if (!byAxes) moved = world;
                    Pressed(control, direction, offset, default, () => _clicked = (layout, point.Id));
                    if (moved != world) Move(layout, frame, point, moved);
                }
                else
                {
                    moved = Handles.Slider(control, world, offset, direction, size * 0.12f, Sphere, 0f);
                    bool changed = EditorGUI.EndChangeCheck();
                    Pressed(control, direction, offset, default, () => _clicked = default);
                    if (changed) Move(layout, frame, point, moved);
                }

                if (Event.current.type != EventType.Repaint) continue;
                Vector3 beside = world + offset + Vector3.up * size * 0.2f;
                if (_held == control) Handles.Label(beside, Arrangements.DescribeControlPoint(layout.Definition, point.Id), _value);
                // A piece placed by hand already shows its name as its element's label.
                else if (!point.Id.StartsWith("free.", System.StringComparison.Ordinal))
                    Handles.Label(beside, point.Label, EditorStyles.miniBoldLabel);
            }
        }

        private static void Move(PitchedLayout layout, Transform frame, ControlPoint point, Vector3 world)
        {
            Vector3 local = frame.InverseTransformPoint(world);
            LayoutEditorHooks.Change(layout, $"Move {point.Label}", d => Arrangements.ApplyControlPoint(d, point.Id, local), newGroup: false);
        }

        /// <summary>A dot dragged in the plane of a normal, which is the layout's own unless the point says otherwise.</summary>
        private static Vector3 Slide2D(int control, Vector3 world, Vector3 offset, Vector3 normal, Transform frame, float size)
        {
            Vector3 first = Vector3.ProjectOnPlane(frame.right, normal);
            if (first.sqrMagnitude < 0.01f) first = Vector3.ProjectOnPlane(frame.forward, normal);
            first.Normalize();
            return Handles.Slider2D(control, world, offset, normal, first, Vector3.Cross(normal, first), size, Dot, Vector2.zero);
        }

        // ------------------------------------------------------------------ the size of an object

        private static void DrawFaces(PitchedLayout layout, int first)
        {
            if (!TryShown(layout, out LayoutSlot slot)) return;
            bool thisOnly = ThisOneOnly;
            ElementSizes.Points(layout.Definition, slot, thisOnly, Faces);
            Transform frame = layout.transform;
            Vector3 centre = frame.TransformPoint(slot.Position);
            float size = HandleUtility.GetHandleSize(centre);
            bool atGizmo = TryGizmo(out Vector3 gizmo, out Quaternion turned) && (gizmo - centre).magnitude < size * 0.5f;
            // An object that is small on the screen has its dots around it, joined by a line, and not on top of each other.
            float least = size * (atGizmo ? 0.4f : 0.22f);
            for (int i = 0; i < Faces.Count; i++)
            {
                SizePoint face = Faces[i];
                int control = Controls[first + face.Axis * 2 + (face.Side > 0 ? 0 : 1)];
                bool held = _held == control;
                // The two sides do the same: beside Unity's gizmo only the one away from its arms.
                if (atGizmo && !held && _held == 0 && OnAnArm(face, frame, turned)) continue;
                Vector3 world = frame.TransformPoint(face.Position);
                Vector3 direction = held ? _heldDirection : frame.TransformDirection(face.Direction).normalized;
                Vector3 offset = held ? _heldOffset : direction * Mathf.Max(0f, least - (world - centre).magnitude);
                Handles.color = SizeColor;
                if (Event.current.type == EventType.Repaint && offset != Vector3.zero) Handles.DrawAAPolyLine(1.5f, world, world + offset);
                EditorGUI.BeginChangeCheck();
                Vector3 moved = Handles.Slider(control, world, offset, direction, size * 0.045f, Dot, 0f);
                bool changed = EditorGUI.EndChangeCheck();
                Pressed(control, direction, offset, slot, null);
                if (changed)
                {
                    LayoutSlot pressed = _heldSlot;
                    Vector3 local = frame.InverseTransformPoint(moved);
                    LayoutEditorHooks.Change(layout, "Size Pitched Element",
                        d => ElementSizes.Apply(d, pressed, face.Axis, face.Side, local, thisOnly, out _heldLimit), newGroup: false);
                }
                if (Event.current.type != EventType.Repaint || _held != control) continue;
                string text = ElementSizes.Describe(layout.Definition, slot, face.Axis);
                Handles.Label(world + offset + Vector3.up * size * 0.2f, _heldLimit != null ? $"{text}, {_heldLimit}" : text, _value);
            }
        }

        /// <summary>Whether a face lies on the side of its axis where the gizmo has an arm.</summary>
        private static bool OnAnArm(SizePoint face, Transform frame, Quaternion gizmo)
        {
            bool across = false;
            foreach (SizePoint other in Faces) across |= other.Axis == face.Axis && other.Side != face.Side;
            if (!across) return false;
            Vector3 d = Quaternion.Inverse(gizmo) * frame.TransformDirection(face.Direction);
            float towards = Mathf.Max(d.x, Mathf.Max(d.y, d.z)), away = Mathf.Max(-d.x, Mathf.Max(-d.y, -d.z));
            return towards > away + 1e-4f || Mathf.Abs(towards - away) <= 1e-4f && face.Side > 0;
        }

        // ------------------------------------------------------------------ presses, and Unity's gizmo

        private static void Dot(int control, Vector3 at, Quaternion rotation, float size, EventType type)
        {
            if (!Picked(control, at, size, type)) Handles.DotHandleCap(control, at, rotation, size, type);
        }

        private static void Sphere(int control, Vector3 at, Quaternion rotation, float size, EventType type)
        {
            if (!Picked(control, at, size * 0.5f, type)) Handles.SphereHandleCap(control, at, rotation, size, type);
        }

        /// <summary>
        /// Says how near the mouse is to a handle. On it the handle is nearer than anything can be:
        /// an arm of Unity's gizmo that passes behind it, which is drawn after it and would win
        /// the draw, would move the whole layout.
        /// </summary>
        private static bool Picked(int control, Vector3 at, float radius, EventType type)
        {
            if (type is not (EventType.Layout or EventType.MouseMove)) return false;
            float distance = HandleUtility.DistanceToCircle(at, radius);
            HandleUtility.AddControl(control, distance <= 0f ? -1f : distance);
            return true;
        }

        /// <summary>Keeps what a drag needs from its press, when a control has just been pressed: a new undo step begins.</summary>
        private static void Pressed(int control, Vector3 direction, Vector3 offset, LayoutSlot slot, System.Action then)
        {
            if (GUIUtility.hotControl != control || _held == control) return;
            _held = control;
            _heldDirection = direction;
            _heldOffset = offset;
            _heldSlot = slot;
            _heldLimit = null;
            Undo.IncrementCurrentGroup();
            then?.Invoke();
        }

        /// <summary>Where Unity draws a gizmo for the selection, if it does.</summary>
        private static bool TryGizmo(out Vector3 at, out Quaternion rotation)
        {
            at = default;
            rotation = Quaternion.identity;
            if (Tools.hidden || Selection.activeTransform == null) return false;
            if (ToolManager.activeToolType == typeof(PitchedElementTool))
            {
                at = Selection.activeTransform.position;
                rotation = Selection.activeTransform.rotation;
                return true;
            }
            if (Tools.current is not (Tool.Move or Tool.Rotate or Tool.Scale or Tool.Transform)) return false;
            at = Tools.handlePosition;
            rotation = Tools.handleRotation;
            return true;
        }

        /// <summary>How far from its place a point is drawn: aside, away from the arms, when it falls on the middle of Unity's gizmo; else not at all.</summary>
        private static Vector3 BesideTheGizmo(Vector3 world, float size)
        {
            if (!TryGizmo(out Vector3 at, out Quaternion rotation) || (world - at).magnitude > size * 0.25f) return Vector3.zero;
            return rotation * new Vector3(-1f, 0f, -1f).normalized * (size * 0.45f);
        }
    }
}
