using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Instrument.Layout.Editor;
using Sonosthesia.Instrument.Layout.Splines.Editor;
using Sonosthesia.Instrument.Layout.Tests;
using Sonosthesia.Testing;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.SceneManagement;
using UnityEditor.Splines;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.TestTools;

namespace Sonosthesia.Instrument.Layout.Splines.Tests
{
    /// <summary>
    /// Layouts on Unity's splines (Phase 3 §5.10): the objects are on them whatever the knots and
    /// wherever the objects stand; a layout follows a spline changed by Unity's own tool, and one
    /// undo brings both back; an object pulled pulls its splines.
    /// </summary>
    public sealed class LayoutSplinesTests
    {
        private PitchedLayout _layout;
        private LayoutSplines _splines;

        [SetUp]
        public void Empty() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        [TearDown]
        public void Close()
        {
            ToolManager.SetActiveContext<GameObjectToolContext>();
            Selection.activeObject = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        private PitchedLayout Make(ArrangementKind kind, int count = 9)
        {
            GameObject root = new("Layout");
            root.transform.SetPositionAndRotation(new Vector3(1f, 0.3f, -0.4f), Quaternion.Euler(0f, 25f, 0f));
            _layout = root.AddComponent<PitchedLayout>();
            _layout.Configure(ArrangementTests.Definition(kind, "ionian", 0, count), ArrangementTests.Library);
            _layout.Rebuild(LayoutEditorHooks.Factory);
            return _layout;
        }

        private static SplineContainer Draw(string name, TangentMode mode, bool closed, params float3[] knots)
        {
            SplineContainer container = new GameObject(name).AddComponent<SplineContainer>();
            container.Spline = new Spline(knots, mode, closed);
            return container;
        }

        private static readonly float3[] Low = { new(-0.6f, 0f, 0f), new(-0.2f, 0.1f, 0.15f), new(0.1f, 0f, -0.1f), new(0.6f, 0.05f, 0.1f) };
        private static readonly float3[] High = { new(-0.5f, 0.8f, 0f), new(0f, 0.5f, 0.1f), new(0.6f, 0.4f, 0.05f) };

        private void Between(TangentMode mode, bool closed = false)
        {
            Make(ArrangementKind.TwoCurves);
            _splines = _layout.gameObject.AddComponent<LayoutSplines>();
            _splines.SplineA = new SplineChoice(Draw("Low", mode, closed, Low));
            _splines.SplineB = new SplineChoice(Draw("High", mode, closed, High));
            LayoutCurveFollower.FollowNow();
        }

        private Vector3[] Places() => _layout.Slots.Select(s => _layout.ElementOf(s.Id).transform.position).ToArray();

        private static float Away(SplineContainer container, Vector3 world)
        {
            float least = float.MaxValue;
            for (int i = 0; i <= 4000; i++) least = Mathf.Min(least, Vector3.Distance(world, container.EvaluatePosition(i / 4000f)));
            return least;
        }

        /// <summary>The end faces of every object, read from its Transform, on the two splines, as Unity evaluates them.</summary>
        private void AssertOnTheSplines(float within = 5e-4f)
        {
            int axis = (int)_layout.Definition.twoCurves.longAxis;
            foreach (LayoutSlot slot in _layout.Slots)
            {
                Transform t = _layout.ElementOf(slot.Id).transform;
                Vector3 half = Vector3.zero;
                half[axis] = 0.5f;
                Assert.That(Away(_splines.SplineA.container, t.TransformPoint(-half)), Is.LessThan(within), $"slot {slot.Id} on a");
                Assert.That(Away(_splines.SplineB.container, t.TransformPoint(half)), Is.LessThan(within), $"slot {slot.Id} on b");
            }
            Assert.That(_layout.CountBehind(), Is.Zero);
        }

        // ------------------------------------------------------------------ following

        [Test]
        public void TheObjectsReachFromOneSplineToTheOther([Values] TangentMode mode, [Values] bool closed)
        {
            Between(mode, closed);
            Assert.That(_layout.Definition.twoCurves.a.segments.Count, Is.EqualTo(closed ? 4 : 3));
            AssertOnTheSplines();
            Vector3[] places = Places();
            Assert.That(Vector3.Distance(places[0], places[places.Length - 1]), Is.GreaterThan(0.05f), "the last does not fall on the first");
            List<ControlPoint> points = new();
            Arrangements.ControlPoints(_layout.Definition, points);
            Assert.That(points, Is.Empty, "the handles are the splines'");
        }

        [Test]
        public void AKnotMovedAddedOrTakenAwayIsFollowed()
        {
            Between(TangentMode.AutoSmooth);
            Spline spline = _splines.SplineB.container.Spline;
            BezierKnot knot = spline[1];
            knot.Position += new float3(0f, 0.3f, 0f);
            spline.SetKnot(1, knot);
            Assert.That(LayoutCurveFollower.FollowNow(), Is.EqualTo(1));
            AssertOnTheSplines();
            spline.Insert(1, new float3(-0.2f, 0.2f, 0f));
            LayoutCurveFollower.FollowNow();
            AssertOnTheSplines();
            spline.RemoveAt(2);
            LayoutCurveFollower.FollowNow();
            AssertOnTheSplines();
            Assert.That(LayoutCurveFollower.FollowNow(), Is.Zero, "nothing more to follow");
        }

        [Test]
        public void TheLayoutOrASplineMovedTheObjectsStayOnThem()
        {
            Between(TangentMode.AutoSmooth);
            Transform a = _splines.SplineA.container.transform;
            a.SetPositionAndRotation(new Vector3(0.2f, -0.3f, 0.1f), Quaternion.Euler(10f, 40f, -15f));
            a.localScale = new Vector3(1.5f, 0.7f, 1.2f);
            LayoutCurveFollower.FollowNow();
            AssertOnTheSplines();
            _layout.transform.SetPositionAndRotation(new Vector3(3f, 1f, 2f), Quaternion.Euler(5f, -70f, 0f));
            LayoutCurveFollower.FollowNow();
            AssertOnTheSplines();
        }

        [Test]
        public void MovedAllTogetherNothingIsMadeAgain()
        {
            Between(TangentMode.AutoSmooth);
            Transform all = new GameObject("All").transform;
            foreach (Transform t in new[] { _layout.transform, _splines.SplineA.container.transform, _splines.SplineB.container.transform }) t.SetParent(all, true);
            LayoutCurveFollower.FollowNow();
            for (int i = 1; i < 20; i++)
            {
                all.SetPositionAndRotation(new Vector3(i, 0.37f * i, -0.21f * i) * 0.3f, Quaternion.Euler(3f * i, 17f * i, 5f * i));
                Assert.That(LayoutCurveFollower.FollowNow(), Is.Zero, $"move {i}");
            }
        }

        [Test]
        public void ASavedSceneOpensClean()
        {
            TestAssets.Begin();
            try
            {
                Between(TangentMode.Mirrored);
                string path = $"{TestAssets.Folder}/Splines.unity";
                EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), path);
                UnityEngine.SceneManagement.Scene scene = EditorSceneManager.OpenScene(path);
                Assert.That(LayoutCurveSource.Enabled.Count, Is.EqualTo(1));
                Assert.That(LayoutCurveFollower.FollowNow(), Is.Zero);
                Assert.That(scene.isDirty, Is.False);
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                TestAssets.Clear();
            }
        }

        [Test]
        public void ALineOfObjectsFollowsOneSpline()
        {
            Make(ArrangementKind.Curve);
            _splines = _layout.gameObject.AddComponent<LayoutSplines>();
            _splines.SplineA = new SplineChoice(Draw("One", TangentMode.AutoSmooth, false, Low));
            LayoutCurveFollower.FollowNow();
            foreach (Vector3 place in Places()) Assert.That(Away(_splines.SplineA.container, place), Is.LessThan(5e-4f));
        }

        // ------------------------------------------------------------------ to and from the layout's own curves

        [Test]
        public void MadeSplinesTheCurvesAreTheSame([Values(ArrangementKind.Curve, ArrangementKind.TwoCurves)] ArrangementKind kind)
        {
            Make(kind);
            Vector3[] before = Places();
            Undo.IncrementCurrentGroup();
            _splines = LayoutSplinesTools.UseSplines(_layout);
            Vector3[] after = Places();
            for (int i = 0; i < before.Length; i++) Assert.That(Vector3.Distance(before[i], after[i]), Is.LessThan(1e-4f), $"{i}");
            Assert.That(_layout.GetComponentsInChildren<SplineContainer>().Length, Is.EqualTo(kind == ArrangementKind.Curve ? 1 : 2));
            Assert.That(LayoutCurveFollower.FollowNow(), Is.Zero);
            Undo.PerformUndo();
            LayoutCurveFollower.FollowNow();
            Assert.That(_layout.GetComponent<LayoutSplines>() == null && _layout.GetComponentsInChildren<SplineContainer>().Length == 0, "one undo");
            List<ControlPoint> points = new();
            Arrangements.ControlPoints(_layout.Definition, points);
            Assert.That(points, Is.Not.Empty, "the layout's own handles are back");
        }

        [Test]
        public void ASplineTakenAwayLeavesACurveOfTheLayoutsOwn()
        {
            Between(TangentMode.AutoSmooth);
            Vector3 first = Places()[0];
            _splines.SplineB = default;
            LayoutCurveFollower.FollowNow();
            Assert.That(_layout.Definition.twoCurves.b.HasSegments, Is.False);
            Assert.That(_layout.Definition.twoCurves.a.HasSegments, Is.True);
            Assert.That(Vector3.Distance(Places()[0], first), Is.LessThan(1e-3f), "its ends stay");
            // One still being drawn, with a single knot, leaves the curve as it was.
            _splines.SplineA.container.Spline = new Spline(new[] { Low[0] });
            Assert.That(LayoutCurveFollower.FollowNow(), Is.Zero);
            Assert.That(_splines.Problem(0), Does.Contain("two knots"));
        }

        [Test]
        public void ALayoutIsMadeOnTheSplinesSelected([Values] bool opposed, [Values] bool inOneContainer)
        {
            float3[] high = opposed ? High.Reverse().ToArray() : High;
            SplineContainer low = Draw("Low", TangentMode.AutoSmooth, false, Low), other = null;
            if (inOneContainer) low.AddSpline(new Spline(high));
            else other = Draw("High", TangentMode.AutoSmooth, false, high);
            Selection.objects = other != null ? new Object[] { low.gameObject, other.gameObject } : new Object[] { low.gameObject };
            _layout = LayoutSplinesTools.Make(LayoutSplinesTools.SelectedSplines());
            _splines = _layout.GetComponent<LayoutSplines>();
            Assert.That(_layout.Definition.arrangement, Is.EqualTo(ArrangementKind.TwoCurves));
            Assert.That(_layout.Problems, Is.Empty, "they do not cross");
            Assert.That(_splines.SplineB.reversed || _splines.SplineA.reversed, Is.EqualTo(opposed));
            LayoutEditorHooks.ReverseCurveB(_layout);
            Assert.That(_layout.Problems, Is.Not.Empty);
            Assert.That(LayoutCurveFollower.FollowNow(), Is.Zero, "reversed for good");
            LayoutEditorHooks.ReverseCurveB(_layout);
            Assert.That(_layout.Problems, Is.Empty);
        }

        // ------------------------------------------------------------------ an object pulled

        [Test]
        public void AnObjectPulledPullsItsSplines([Values] TangentMode mode, [Values(0, 3, 4, 8)] int at, [Values] bool reversed)
        {
            Between(mode);
            if (reversed)
            {
                _splines.SplineA = new SplineChoice(_splines.SplineA.container, 0, true);
                _splines.SplineB = new SplineChoice(_splines.SplineB.container, 0, true);
                LayoutCurveFollower.FollowNow();
            }
            Undo.IncrementCurrentGroup();
            Vector3[] before = Places();
            string low = EditorJsonUtility.ToJson(_splines.SplineA.container);
            PitchedElement element = _layout.ElementOf(_layout.Slots[at].Id);
            Vector3 by = _layout.transform.TransformDirection(new Vector3(0f, 0f, 0.06f));
            Undo.RecordObject(element.transform, "Move");
            element.transform.position += by;
            LayoutEditorHooks.MoveElement(_layout, element, false);
            Assert.That(_layout.Definition.overrides, Is.Empty);
            AssertOnTheSplines();
            Vector3[] after = Places();
            Assert.That(Vector3.Dot(after[at] - before[at], by.normalized), Is.GreaterThan(0.03f), "it went where it was pulled");
            Assert.That(after.Where((p, i) => i != at && Vector3.Distance(p, before[i]) > 1e-3f).Count(), Is.GreaterThan(0), "others went with it");
            Assert.That(EditorJsonUtility.ToJson(_splines.SplineA.container), Is.Not.EqualTo(low));
            Assert.That(Enumerable.Range(0, _splines.SplineA.container.Spline.Count).All(i => _splines.SplineA.container.Spline.GetTangentMode(i) == mode), "its knots keep their mode");
            Assert.That(LayoutCurveFollower.FollowNow(), Is.Zero);
            Undo.PerformUndo();
            LayoutEditorHooks.Flush();
            LayoutCurveFollower.FollowNow();
            Vector3[] undone = Places();
            for (int i = 0; i < before.Length; i++) Assert.That(Vector3.Distance(undone[i], before[i]), Is.LessThan(1e-4f), $"one undo: {i}");
        }

        [Test]
        public void ASplineOfTwoKnotsIsBentByItsHandles([Values] TangentMode mode)
        {
            Make(ArrangementKind.Curve);
            _splines = _layout.gameObject.AddComponent<LayoutSplines>();
            _splines.SplineA = new SplineChoice(Draw("One", mode, false, Low[0], Low[3]));
            LayoutCurveFollower.FollowNow();
            Vector3[] before = Places();
            PitchedElement element = _layout.ElementOf(_layout.Slots[4].Id);
            element.transform.localPosition += Vector3.up * 0.1f;
            LayoutEditorHooks.MoveElement(_layout, element, false);
            Vector3[] after = Places();
            Assert.That(after[4].y - before[4].y, Is.GreaterThan(0.08f));
            Assert.That(Vector3.Distance(after[0], before[0]) + Vector3.Distance(after[8], before[8]), Is.LessThan(1e-3f), "its ends stay");
        }

        // ------------------------------------------------------------------ Unity's own tool, and Play Mode

        [UnityTest]
        public IEnumerator AKnotDraggedWithUnitysToolIsFollowedAndUndoneInOneStep()
        {
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null) Assert.Ignore("No Scene view is open.");
            Between(TangentMode.AutoSmooth);
            bool panels = view.overlayCanvas.overlaysEnabled;
            view.overlayCanvas.overlaysEnabled = false;
            view.in2DMode = false;
            view.LookAt(new Vector3(0f, 0.4f, 0f), Quaternion.Euler(20f, 0f, 0f), 0.8f, false, true);
            SplineContainer high = _splines.SplineB.container;
            LayoutSplinesTools.Edit(_splines, 1);
            for (int i = 0; i < 12; i++) { view.Repaint(); yield return null; }
            Assert.That(ToolManager.activeContextType, Is.EqualTo(typeof(SplineToolContext)), "Unity's spline tool is up");
            Vector3 knot = high.transform.TransformPoint(high.Spline[1].Position);
            Vector2 At(Vector3 world)
            {
                Vector3 p = view.camera.WorldToScreenPoint(world);
                return new Vector2(p.x, view.camera.pixelHeight - p.y) / EditorGUIUtility.pixelsPerPoint;
            }
            Vector3[] before = Places();
            float3 was = high.Spline[1].Position;
            Undo.IncrementCurrentGroup();
            SceneViewMouse.Drag(view, At(knot), At(knot + Vector3.right * 0.25f) - At(knot));
            for (int i = 0; i < 6; i++) { view.Repaint(); yield return null; }
            view.overlayCanvas.overlaysEnabled = panels;
            Assert.That(math.distance(high.Spline[1].Position, was), Is.GreaterThan(0.1f), "the knot was dragged");
            // Nothing is called here: the Editor's own update followed it.
            AssertOnTheSplines();
            Undo.PerformUndo();
            for (int i = 0; i < 4; i++) yield return null;
            Assert.That(math.distance(high.Spline[1].Position, was), Is.LessThan(1e-4f), "one undo puts the knot back");
            Vector3[] undone = Places();
            for (int i = 0; i < before.Length; i++) Assert.That(Vector3.Distance(undone[i], before[i]), Is.LessThan(1e-4f), $"and the objects: {i}");
            Undo.PerformRedo();
            for (int i = 0; i < 4; i++) yield return null;
            Assert.That(math.distance(high.Spline[1].Position, was), Is.GreaterThan(0.1f), "and a redo moves it again");
            AssertOnTheSplines();
        }

        [UnityTest]
        public IEnumerator WhileTheScenePlaysASplineMovedIsFollowed()
        {
            Between(TangentMode.AutoSmooth);
            yield return new EnterPlayMode();
            _splines = Object.FindAnyObjectByType<LayoutSplines>();
            _layout = _splines.Layout;
            GameObject[] objects = _layout.Slots.Count == 0 ? null : _layout.Slots.Select(s => _layout.ElementOf(s.Id).gameObject).ToArray();
            Spline spline = _splines.SplineB.container.Spline;
            BezierKnot knot = spline[1];
            knot.Position += new float3(0f, 0.3f, 0f);
            spline.SetKnot(1, knot);
            for (int i = 0; i < 4; i++) yield return null;
            AssertOnTheSplines();
            if (objects != null) Assert.That(objects.All(o => o != null), "the same objects, moved");
            yield return new ExitPlayMode();
        }
    }
}
