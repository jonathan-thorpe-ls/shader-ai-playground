using System.Collections.Generic;
using System.Diagnostics;
using Sonosthesia.Instrument.Pitch;
using Sonosthesia.Pitch;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.Overlays;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Instrument.Layout.Editor
{
    /// <summary>How the Scene view labels each element of a layout (plan §5.10).</summary>
    public enum LayoutLabelMode
    {
        /// <summary>The degree name for a step, else what was typed (a drum name, a note name).</summary>
        Degree,
        /// <summary>The pitch as typed, or the step.</summary>
        Typed,
        NoteName,
        Number,
        Frequency,
        None,
    }

    /// <summary>
    /// What the Scene view draws for the layout that is selected, or whose element is (plan
    /// §5.10): a label on each element in the chosen mode, a ring on the roots, a dot on the
    /// pinned, and a line through the elements in rising pitch. It draws, and changes nothing.
    /// </summary>
    [InitializeOnLoad]
    [NoAutoStaticsCleanup]
    public static class PitchedLayoutSceneView
    {
        private const string ModeKey = "Sonosthesia.PitchedLayout.LabelMode";
        private static readonly Color LineColor = new(1f, 0.85f, 0.35f, 0.7f);
        private static readonly Color RootColor = new(1f, 0.95f, 0.75f, 1f);
        private static readonly Color PinColor = new(1f, 0.45f, 0.2f, 1f);
        private static readonly List<PitchedElement> Elements = new();
        private static readonly List<Vector3> Line = new();
        private static readonly Stopwatch Watch = new();
        private static GUIStyle _style;

        /// <summary>For spike S4: the time spent drawing, and the number of draws.</summary>
        public static double DrawMilliseconds { get; private set; }
        public static int Draws { get; private set; }

        static PitchedLayoutSceneView() => SceneView.duringSceneGui += Draw;

        public static LayoutLabelMode Mode
        {
            get => (LayoutLabelMode)EditorPrefs.GetInt(ModeKey, (int)LayoutLabelMode.Degree);
            set
            {
                EditorPrefs.SetInt(ModeKey, (int)value);
                SceneView.RepaintAll();
            }
        }

        public static void ResetMeasure()
        {
            DrawMilliseconds = 0;
            Draws = 0;
        }

        /// <summary>The layout of the selection: the selected object's, or that of the element selected.</summary>
        public static PitchedLayout Selected()
        {
            GameObject chosen = Selection.activeGameObject;
            if (chosen == null) return null;
            if (chosen.TryGetComponent(out PitchedLayout layout)) return layout;
            return chosen.TryGetComponent(out PitchedElement element) ? element.Layout : null;
        }

        public static string LabelOf(PitchedElement e, PitchSetDefinition p, LayoutLabelMode mode) => mode switch
        {
            // A ghost is not in the scale: it has no degree.
            LayoutLabelMode.Degree => e.Ghost ? null : e.Label,
            LayoutLabelMode.Typed => e.PitchText,
            LayoutLabelMode.NoteName => PitchNotation.NoteName(e.Pitch, p.middleCOctave, p.referenceA4),
            LayoutLabelMode.Number => PitchNotation.FormatNumber(e.Pitch),
            LayoutLabelMode.Frequency => PitchNotation.FormatFrequency(NoteFrequency.OfNote(e.Pitch)),
            _ => null,
        };

        private static void Draw(SceneView view)
        {
            if (Event.current.type != EventType.Repaint) return;
            PitchedLayout layout = Selected();
            if (layout == null || layout.Definition == null) return;
            Watch.Restart();
            _style ??= new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.LowerCenter,
                fontSize = 11,
                normal = { textColor = Color.white },
            };
            layout.GetElements(Elements);
            LayoutLabelMode mode = Mode;
            PitchSetDefinition p = layout.Definition.pitches;
            Camera camera = view.camera;

            // The line in rising pitch, through the elements that play.
            Elements.Sort((a, b) => a.Pitch.CompareTo(b.Pitch));
            Line.Clear();
            foreach (PitchedElement e in Elements)
                if (e.gameObject.activeSelf && e.WritesChannel)
                    Line.Add(e.transform.position);
            if (Line.Count > 1)
            {
                Handles.color = LineColor;
                Handles.DrawAAPolyLine(2.5f, Line.ToArray());
            }

            foreach (PitchedElement e in Elements)
            {
                if (!e.gameObject.activeSelf) continue;
                Transform t = e.transform;
                Vector3 at = t.position;
                float size = HandleUtility.GetHandleSize(at);
                if (e.IsRoot)
                {
                    Handles.color = RootColor;
                    Handles.DrawWireDisc(at, camera.transform.forward, size * 0.12f, 2f);
                }
                if (e.Pinned)
                {
                    Handles.color = PinColor;
                    Handles.DotHandleCap(0, at + camera.transform.up * size * 0.1f, Quaternion.identity, size * 0.025f, EventType.Repaint);
                }
                if (mode == LayoutLabelMode.None) continue;
                string text = LabelOf(e, p, mode);
                if (string.IsNullOrEmpty(text)) continue;
                _style.normal.textColor = e.Ghost || e.Muted ? new Color(0.65f, 0.65f, 0.68f) : e.IsRoot ? RootColor : Color.white;
                // At the element's top front edge, so that neighbours in two rows (a keyboard) do not share a place.
                Handles.Label(t.TransformPoint(new Vector3(0f, 0.5f, -0.5f)) + camera.transform.up * size * 0.05f, text, _style);
            }
            Watch.Stop();
            DrawMilliseconds += Watch.Elapsed.TotalMilliseconds;
            Draws++;
        }
    }

    /// <summary>
    /// The Editor tool of a layout (plan §5.10, §5.11): a handle at each control point of its
    /// arrangement. Dragging one changes the definition and makes the layout again; the whole
    /// drag is one undo step.
    /// </summary>
    [EditorTool("Pitched Layout", typeof(PitchedLayout))]
    public sealed class PitchedLayoutTool : EditorTool
    {
        private static readonly Color HandleColor = new(0.35f, 0.9f, 1f, 1f);
        private readonly List<ControlPoint> _points = new();
        private GUIContent _icon;

        public override GUIContent toolbarIcon => _icon ??= new GUIContent(EditorGUIUtility.IconContent("AvatarPivot").image, "Pitched Layout: the arrangement's handles");

        public override void OnToolGUI(EditorWindow window)
        {
            foreach (Object chosen in targets)
                if (chosen is PitchedLayout layout)
                    DrawControlPoints(layout, _points);
        }

        /// <summary>The handles of a layout's control points; a handle moved changes the definition and makes the layout again.</summary>
        public static void DrawControlPoints(PitchedLayout layout, List<ControlPoint> points)
        {
            if (layout == null || layout.Definition == null) return;
            Arrangements.ControlPoints(layout.Definition, points);
            Transform frame = layout.transform;
            foreach (ControlPoint point in points)
            {
                Vector3 world = frame.TransformPoint(point.Position);
                float size = HandleUtility.GetHandleSize(world);
                Handles.color = HandleColor;
                // A piece placed by hand already shows its name as its element's label.
                if (!point.Id.StartsWith("free.", System.StringComparison.Ordinal))
                    Handles.Label(world + Vector3.up * size * 0.2f, point.Label, EditorStyles.miniBoldLabel);
                EditorGUI.BeginChangeCheck();
                Vector3 moved;
                if (point.Kind == ControlKind.Move)
                    moved = Handles.PositionHandle(world, frame.rotation);
                else
                    moved = Handles.Slider(world, frame.TransformDirection(point.Axis.sqrMagnitude > 0f ? point.Axis : Vector3.right),
                        size * 0.12f, Handles.SphereHandleCap, 0f);
                if (!EditorGUI.EndChangeCheck()) continue;
                Vector3 local = frame.InverseTransformPoint(moved);
                string id = point.Id;
                LayoutEditorHooks.Change(layout, $"Move {point.Label}", d => Arrangements.ApplyControlPoint(d, id, local), newGroup: false);
            }
        }
    }

    /// <summary>The tool of an element: moving or turning it pins it where it is put (plan §5.10).</summary>
    [EditorTool("Pin Pitched Element", typeof(PitchedElement))]
    public sealed class PitchedElementTool : EditorTool
    {
        private GUIContent _icon;

        public override GUIContent toolbarIcon => _icon ??= new GUIContent(EditorGUIUtility.IconContent("MoveTool").image, "Pin Pitched Element: move or turn it, and it keeps that pose");

        public override void OnToolGUI(EditorWindow window)
        {
            foreach (Object chosen in targets)
            {
                if (chosen is not PitchedElement element || element.Layout == null) continue;
                Transform t = element.transform;
                Vector3 position = t.position;
                Quaternion rotation = t.rotation;
                EditorGUI.BeginChangeCheck();
                Handles.TransformHandle(ref position, ref rotation);
                if (!EditorGUI.EndChangeCheck()) continue;
                Transform frame = element.Layout.transform;
                LayoutEditorHooks.SetPose(element.Layout, element.Id, frame.InverseTransformPoint(position),
                    Quaternion.Inverse(frame.rotation) * rotation, newGroup: false);
            }
        }
    }

    /// <summary>
    /// The overlay of a layout in the Scene view (plan §5.10): the label mode, a quick choice of
    /// scale among those of the tuning's size, the root, and the commands to clear overrides and
    /// to detach. Shown while a layout or one of its elements is selected.
    /// </summary>
    [Overlay(typeof(SceneView), Identifier, "Pitched Layout", true)]
    public sealed class PitchedLayoutOverlay : Overlay, ITransientOverlay
    {
        public const string Identifier = "sonosthesia-pitched-layout";
        private readonly List<LibraryEntry> _entries = new();
        private readonly List<string> _scaleIds = new();
        private PitchedLayout _layout;
        private Label _title;
        private DropdownField _scale;
        private TextField _root;
        private Label _rootReading;

        public bool visible => PitchedLayoutSceneView.Selected() != null;

        public override VisualElement CreatePanelContent()
        {
            VisualElement root = new() { style = { minWidth = 240 } };
            _title = new Label { style = { unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 3 } };
            root.Add(_title);
            EnumField mode = new("Labels", PitchedLayoutSceneView.Mode);
            mode.RegisterValueChangedCallback(e => PitchedLayoutSceneView.Mode = (LayoutLabelMode)e.newValue);
            root.Add(mode);
            _scale = new DropdownField("Scale");
            _scale.RegisterValueChangedCallback(e =>
            {
                int index = _scale.index;
                if (_layout == null || index < 0 || index >= _scaleIds.Count) return;
                string id = _scaleIds[index];
                if (_layout.Definition.pitches.scale != id)
                    LayoutEditorHooks.Change(_layout, "Scale", d => d.pitches.scale = id);
            });
            root.Add(_scale);
            _root = new TextField("Root") { isDelayed = true, tooltip = TypedPitchDrawer.Hint };
            _root.RegisterValueChangedCallback(e =>
            {
                if (_layout == null) return;
                string text = e.newValue;
                LayoutEditorHooks.Change(_layout, "Root", d =>
                {
                    TypedPitch root = new(text, d.pitches.root.note);
                    root.Resolve(LayoutSolver.Context(d.pitches, null), out _);
                    d.pitches.root = root;
                });
                Refresh();
            });
            root.Add(_root);
            _rootReading = new Label { style = { unityFontStyleAndWeight = FontStyle.Italic, marginLeft = 3 } };
            root.Add(_rootReading);
            VisualElement buttons = new() { style = { flexDirection = FlexDirection.Row, marginTop = 3 } };
            buttons.Add(new Button(() =>
            {
                if (_layout != null) LayoutEditorHooks.ClearOverrides(_layout);
            }) { text = "Clear Overrides" });
            buttons.Add(new Button(() =>
            {
                if (_layout != null && EditorUtility.DisplayDialog("Detach the layout", $"Keep the objects of '{_layout.name}' as they are and remove the layout that manages them? Undo brings it back.", "Detach", "Cancel"))
                    LayoutEditorHooks.Detach(_layout);
            }) { text = "Detach" });
            root.Add(buttons);
            root.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                Selection.selectionChanged += Refresh;
                Undo.undoRedoPerformed += Refresh;
                EditorApplication.hierarchyChanged += Refresh;
                Refresh();
            });
            root.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                Selection.selectionChanged -= Refresh;
                Undo.undoRedoPerformed -= Refresh;
                EditorApplication.hierarchyChanged -= Refresh;
            });
            return root;
        }

        private void Refresh()
        {
            _layout = PitchedLayoutSceneView.Selected();
            if (_layout == null || _title == null) return;
            PitchSet set = _layout.PitchSet ?? _layout.Solve();
            _title.text = $"{_layout.name}: {set.Tuning.Name}";
            _scaleIds.Clear();
            List<string> names = new();
            _scaleIds.Add("");
            names.Add("None: every degree");
            if (_layout.Library != null)
            {
                _layout.Library.ScaleEntries(_entries);
                foreach (LibraryEntry entry in _entries)
                {
                    if (entry.Size != set.Tuning.Size) continue;
                    _scaleIds.Add(entry.Id);
                    names.Add(entry.Name);
                }
            }
            _scale.choices = names;
            int at = _scaleIds.IndexOf(_layout.Definition.pitches.scale ?? "");
            _scale.SetValueWithoutNotify(at >= 0 ? names[at] : _layout.Definition.pitches.scale);
            PitchSetDefinition p = _layout.Definition.pitches;
            _root.SetValueWithoutNotify(p.root.text);
            ResolvedPitch r = PitchNotation.Resolve(p.root.text, LayoutSolver.Context(p, null));
            _rootReading.text = r.IsValid ? PitchNotation.Describe(r.Note, p.middleCOctave, p.referenceA4) : r.Problem;
        }
    }
}
