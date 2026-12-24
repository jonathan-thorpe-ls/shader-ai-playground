using System.Collections.Generic;
using System.Linq;
using Sonosthesia.Instrument.Layout.Editor;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.Splines;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.UIElements;

namespace Sonosthesia.Instrument.Layout.Splines.Editor
{
    /// <summary>The Inspector of <see cref="LayoutSplines"/>: which splines, a button to shape each, and what keeps one from being used.</summary>
    [CustomEditor(typeof(LayoutSplines))]
    public sealed class LayoutSplinesEditor : UnityEditor.Editor
    {
        private readonly Button[] _edit = new Button[2];
        private HelpBox _problems;

        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            root.Add(new PropertyField(serializedObject.FindProperty("splineA")));
            root.Add(new PropertyField(serializedObject.FindProperty("splineB")));
            VisualElement row = new() { style = { flexDirection = FlexDirection.Row, marginTop = 2 } };
            for (int i = 0; i < 2; i++)
            {
                int curve = i;
                _edit[i] = new Button(() => LayoutSplinesTools.Edit((LayoutSplines)target, curve))
                {
                    text = $"Edit Spline {(i == 0 ? "A" : "B")}", name = $"edit-spline-{(i == 0 ? "a" : "b")}", style = { flexGrow = 1 },
                    tooltip = "Select it, with Unity's spline tool",
                };
                row.Add(_edit[i]);
            }
            root.Add(row);
            _problems = new HelpBox("", HelpBoxMessageType.Warning);
            root.Add(_problems);
            root.TrackSerializedObjectValue(serializedObject, _ => Refresh());
            root.schedule.Execute(Refresh).Every(500);
            Refresh();
            return root;
        }

        private void Refresh()
        {
            LayoutSplines splines = target as LayoutSplines;
            if (splines == null || splines.Layout == null) return;
            ArrangementKind kind = splines.Layout.Definition.arrangement;
            List<string> problems = new();
            if (kind is not (ArrangementKind.Curve or ArrangementKind.TwoCurves))
                problems.Add($"The arrangement is {kind}, which has no curve: choose Curve or Two Curves.");
            for (int i = 0; i < 2; i++)
            {
                _edit[i].SetEnabled(splines.Choice(i).container != null);
                string problem = splines.Problem(i);
                if (problem != null) problems.Add(problem);
            }
            _problems.text = string.Join("\n", problems);
            _problems.style.display = problems.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }

    /// <summary>Makes the curves of layouts splines of the scene, and layouts from splines.</summary>
    [InitializeOnLoad]
    [NoAutoStaticsCleanup]
    public static class LayoutSplinesTools
    {
        private const string MenuPath = "Sonosthesia/Virtual Instrument/Pitched Layouts/Make On The Selected Splines";

        static LayoutSplinesTools() => PitchedLayoutEditor.MakeSplines = layout => UseSplines(layout);

        /// <summary>
        /// Makes each curve of a layout a spline of the scene, of the same shape, in an object
        /// under the layout, and lets the layout follow them: one undo step.
        /// </summary>
        public static LayoutSplines UseSplines(PitchedLayout layout)
        {
            List<CurveShape> curves = new();
            Arrangements.Curves(layout.Definition, curves);
            if (curves.Count == 0) return null;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            SplineChoice[] choices = new SplineChoice[2];
            for (int i = 0; i < curves.Count; i++)
                choices[i] = new SplineChoice(MakeSpline(layout, curves[i], curves.Count == 1 ? "Curve" : i == 0 ? "Curve A" : "Curve B"));
            LayoutSplines made = Follow(layout, choices[0], choices[1]);
            Undo.SetCurrentGroupName("Use Unity Splines");
            Undo.CollapseUndoOperations(group);
            return made;
        }

        private static LayoutSplines Follow(PitchedLayout layout, SplineChoice a, SplineChoice b)
        {
            LayoutSplines splines = layout.TryGetComponent(out LayoutSplines found) ? found : Undo.AddComponent<LayoutSplines>(layout.gameObject);
            Undo.RecordObject(splines, "Layout Splines");
            splines.SplineA = a;
            splines.SplineB = b;
            EditorUtility.SetDirty(splines);
            LayoutEditorHooks.Change(layout, "Layout Splines", splines.Read, newGroup: false);
            return splines;
        }

        private static SplineContainer MakeSpline(PitchedLayout layout, CurveShape c, string name)
        {
            GameObject made = new(name);
            Undo.RegisterCreatedObjectUndo(made, "Use Unity Splines");
            made.transform.SetParent(layout.transform, false);
            SplineContainer container = made.AddComponent<SplineContainer>();
            Spline spline = new();
            // Knots whose handles are free, so that the curve is the same to a rounding.
            spline.Add(new BezierKnot(c.start, float3.zero, c.startHandle, quaternion.identity), TangentMode.Broken);
            spline.Add(new BezierKnot(c.end, c.endHandle, float3.zero, quaternion.identity), TangentMode.Broken);
            container.Spline = spline;
            return container;
        }

        /// <summary>Selects a spline and takes up Unity's spline tool.</summary>
        public static void Edit(LayoutSplines splines, int curve)
        {
            SplineContainer container = splines.Choice(curve).container;
            if (container == null) return;
            Selection.activeGameObject = container.gameObject;
            // Unity offers the tool once the Inspector has an editor for the spline, a few updates
            // after the selection; a locked Inspector never has, and then it is only selected.
            int left = 60;
            void Wait()
            {
                bool chosen = container != null && Selection.activeGameObject == container.gameObject;
                if (chosen && !TakeUpTheTool() && --left > 0) return;
                EditorApplication.update -= Wait;
            }
            EditorApplication.update += Wait;
        }

        private static bool TakeUpTheTool()
        {
            ActiveEditorTracker tracker = ActiveEditorTracker.sharedTracker;
            tracker.RebuildIfNecessary();
            if (!tracker.activeEditors.Any(e => e != null && e.target is SplineContainer)) return false;
            ToolManager.SetActiveContext<SplineToolContext>();
            ToolManager.SetActiveTool<SplineMoveTool>();
            return true;
        }

        // ------------------------------------------------------------------ from the selection

        /// <summary>The splines of the selected objects that can be curves, the active object's first: at most two.</summary>
        public static List<SplineChoice> SelectedSplines()
        {
            IEnumerable<SplineContainer> containers = Selection.gameObjects
                .OrderBy(o => o == Selection.activeGameObject ? 0 : 1).ThenBy(o => o.transform.GetSiblingIndex())
                .Where(o => !EditorUtility.IsPersistent(o)).Select(o => o.GetComponent<SplineContainer>()).Where(c => c != null);
            return containers.SelectMany(c => Enumerable.Range(0, c.Splines.Count).Select(i => new SplineChoice(c, i))).Where(c => c.Find() != null).Take(2).ToList();
        }

        [MenuItem(MenuPath, true)]
        private static bool CanMake() => SelectedSplines().Count > 0;

        [MenuItem(MenuPath, priority = 1)]
        private static void MakeFromMenu() => Make(SelectedSplines());

        /// <summary>
        /// Makes a layout on splines already drawn: strings between two, bars along one, from the
        /// package's presets, with curve b taken so that the objects do not cross. One undo step.
        /// </summary>
        public static PitchedLayout Make(IReadOnlyList<SplineChoice> on)
        {
            if (on == null || on.Count == 0) return null;
            bool two = on.Count > 1;
            LayoutPreset preset = AssetDatabase.LoadAssetAtPath<LayoutPreset>(LayoutPresetWriter.PathOf(two ? LayoutPresets.CurvedHarp : LayoutPresets.CurvedBars));
            if (preset == null) return null;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            PitchedLayout layout = LayoutPresetWriter.Make(preset, on[0].container.transform.parent, on[0].container.transform.position);
            SplineChoice a = on[0], b = two ? on[1] : default;
            LayoutSplines splines = Follow(layout, a, b);
            if (two && Arrangements.Opposed(layout.Definition.twoCurves))
            {
                b.reversed = true;
                Follow(layout, a, b);
            }
            Selection.activeGameObject = splines.gameObject;
            Undo.SetCurrentGroupName("Make Layout On Splines");
            Undo.CollapseUndoOperations(group);
            return layout;
        }
    }
}
