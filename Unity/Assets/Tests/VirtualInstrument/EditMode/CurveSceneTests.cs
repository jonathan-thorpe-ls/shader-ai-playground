using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.Instrument.Layout.Editor;
using Sonosthesia.Instrument.Layout.Splines;
using Sonosthesia.Instrument.Layout.Splines.Editor;
using Sonosthesia.VirtualInstrument.Demos;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;
using UnityEngine.TestTools;
using B = Sonosthesia.VirtualInstrument.Demos.Editor.VirtualInstrumentPhase3Builder;
using P2 = Sonosthesia.VirtualInstrument.Demos.Editor.VirtualInstrumentPhase2Builder;
using T = Sonosthesia.VirtualInstrument.SceneTests.PitchedLayoutSceneTests;

namespace Sonosthesia.VirtualInstrument.SceneTests
{
    /// <summary>
    /// The scenes of Phase 3 (its plan §5.7, §5.8): what the builder made; the second stepped on a
    /// manual clock; each played for ten seconds and more, the first while its curve, its bars'
    /// shape and their width change; and both captured, in the Game view and the Scene view.
    /// </summary>
    public sealed class CurveSceneTests
    {
        private static Scene Open(string scene)
        {
            if (!File.Exists(B.ScenePath(scene))) Assert.Ignore($"{scene} is not built: run Sonosthesia > Virtual Instrument > Phase 3 > Create All.");
            return T.OpenSingle(B.ScenePath(scene));
        }

        private static void AssertAsMade(Scene scene, PitchedLayout layout, string channel, string schema)
        {
            ControlChannelHub hub = T.All<ControlChannelHub>(scene).Single();
            Assert.That(hub.Declarations.Single(d => d.name == channel).schema, Is.EqualTo(schema), "added by the layout");
            Assert.That(layout.NeedsRebuild, Is.False, layout.name);
            layout.Solve();
            Assert.That(layout.Problems, Is.Empty, layout.name);
            Assert.That(layout.CountBehind(), Is.Zero, layout.name);
            List<string> problems = new();
            layout.CheckChannels(hub, problems);
            Assert.That(problems, Is.Empty, layout.name);
        }

        [Test]
        public void TheBarsAreBuiltAsTheBuilderSays()
        {
            Scene scene = Open(B.BarsScene);
            PitchedLayout bars = T.Layout(scene, B.BarsLayout);
            AssertAsMade(scene, bars, P2.Strikes, ChannelSchemas.PitchedCollisionName);
            Assert.That(bars.Definition.arrangement, Is.EqualTo(ArrangementKind.Curve));
            Assert.That(bars.Slots.Count, Is.EqualTo(15));
            Assert.That(FaceFighting.CountOverlaps(bars.Definition, bars.Slots), Is.Zero);
            // Whatever curve and width it turns to: no bar lies in another, so that a mallet strikes one.
            foreach (LayoutShaper.CurveChoice choice in B.BarCurves())
            {
                LayoutDefinition d = bars.Definition.Clone();
                (d.curve.start, d.curve.startHandle, d.curve.end, d.curve.endHandle) = (choice.curve.start, choice.curve.startHandle, choice.curve.end, choice.curve.endHandle);
                foreach (float width in B.BarWidths)
                {
                    d.templates[0].size.x = width;
                    List<LayoutSlot> slots = new();
                    List<string> problems = new();
                    LayoutSolver.Solve(d, bars.Library, slots, problems);
                    Assert.That((FaceFighting.CountOverlaps(d, slots), problems.Count), Is.EqualTo((0, 0)), $"{choice.title}, {width}");
                }
            }
            Assert.That(scene.isDirty, Is.False, "and still clean");
        }

        [Test]
        public void TheHarpAndTheFanAreBuiltAsTheBuilderSays()
        {
            Scene scene = Open(B.BetweenScene);
            PitchedLayout harp = T.Layout(scene, B.HarpLayout), fan = T.Layout(scene, B.FanLayout);
            foreach (PitchedLayout layout in new[] { harp, fan })
            {
                AssertAsMade(scene, layout, P2.Touches, ChannelSchemas.PitchedTouchName);
                TwoCurvesParameters p = layout.Definition.twoCurves;
                CurvePath a = new(p.a), b = new(p.b);
                foreach (LayoutSlot slot in layout.Slots)
                {
                    // From the object in the scene: the middles of its two end faces, in the layout's frame.
                    Transform t = layout.ElementOf(slot.Id).transform;
                    Bounds mesh = t.GetComponent<MeshFilter>().sharedMesh.bounds;
                    Vector3 axis = p.longAxis == LayoutAxis.Y ? Vector3.up * mesh.extents.y : Vector3.forward * mesh.extents.z;
                    Vector3 low = layout.transform.InverseTransformPoint(t.TransformPoint(-axis)), high = layout.transform.InverseTransformPoint(t.TransformPoint(axis));
                    Assert.That((low - a.At(slot.Place)).magnitude, Is.LessThan(1e-4f + slot.Inset), $"{layout.name} {slot.Id}: on curve a");
                    Assert.That((high - b.At(slot.Place)).magnitude, Is.LessThan(1e-4f + slot.Inset), $"{layout.name} {slot.Id}: on curve b");
                }
            }
            Assert.That(FaceFighting.CountOverlaps(harp.Definition, harp.Slots), Is.Zero);
            Assert.That(FaceFighting.CountOverlaps(fan.Definition, fan.Slots), Is.GreaterThan(10), "the fan's narrow end");
            Assert.That(fan.Slots.Select(s => s.Inset).Distinct().Count(), Is.GreaterThan(1), "no two of its faces in one plane");
            Assert.That(scene.isDirty, Is.False);
        }

        [Test]
        public void SteppedThePlectrumPlaysTheHarpAndThenTheFanInRisingPitch()
        {
            Scene scene = Open(B.BetweenScene);
            PitchedLayout harp = T.Layout(scene, B.HarpLayout), fan = T.Layout(scene, B.FanLayout);
            harp.Solve();
            fan.Solve();
            var (touches, gestures) = T.Step(scene, 8f);
            float[] expected = harp.Slots.Select(s => s.Pitch).OrderBy(p => p).Concat(fan.Slots.Select(s => s.Pitch).OrderBy(p => p)).ToArray();
            Assert.That(touches.Take(expected.Length), Is.EqualTo(expected), "every string and every bar once, each with its pitch");
            Assert.That(gestures.Take(expected.Length), Is.EqualTo(expected));
        }

        [Test]
        public void TheWaveHarpIsBuiltOnItsSplines()
        {
            Scene scene = Open(B.SplinesScene);
            PitchedLayout harp = T.Layout(scene, B.WaveLayout);
            AssertAsMade(scene, harp, P2.Touches, ChannelSchemas.PitchedTouchName);
            LayoutSplines splines = harp.GetComponent<LayoutSplines>();
            Assert.That((splines.SplineA.container.name, splines.SplineB.container.name), Is.EqualTo((B.LowSpline, B.HighSpline)));
            Assert.That(harp.Slots.Count, Is.EqualTo(B.WaveStrings));
            Assert.That((harp.Definition.twoCurves.a.segments.Count, harp.Definition.twoCurves.b.segments.Count), Is.EqualTo((B.LowKnots.Length - 1, B.HighKnots.Length - 1)));
            Assert.That(LayoutCurveFollower.FollowNow(), Is.Zero, "it was saved as its splines are");
            Assert.That(FaceFighting.CountOverlaps(harp.Definition, harp.Slots), Is.Zero);
            Assert.That(scene.isDirty, Is.False);
            float[] expected = harp.Slots.Select(s => s.Pitch).OrderBy(p => p).ToArray();
            var (touches, _) = T.Step(scene, 6f);
            Assert.That(touches.Take(expected.Length), Is.EqualTo(expected), "every string once, in rising pitch");
        }

        // ------------------------------------------------------------------ played

        private static IEnumerator Capture(string name)
        {
            Directory.CreateDirectory(T.Folder);
            string path = $"{T.Folder}/P3 {name}.png";
            if (File.Exists(path)) File.Delete(path);
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(path));
            for (int f = 0; f < 60 && !File.Exists(path); f++) yield return null;
            Assert.That(File.Exists(path), Is.True, path);
        }

        private static IEnumerator For(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) yield return null;
        }

        private static void Report(string scene, string text)
        {
            File.WriteAllText($"{T.Folder}/P3 {scene}.txt", text);
            TestContext.WriteLine(text);
        }

        [UnityTest]
        public IEnumerator TheBarsPlayWhileTheirCurveShapeAndWidthChange()
        {
            Open(B.BarsScene);
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            LayoutDropper dropper = Object.FindAnyObjectByType<LayoutDropper>();
            LayoutShaper shaper = Object.FindAnyObjectByType<LayoutShaper>();
            PitchedLayout bars = shaper.Layout;
            VoicePlayer voices = Object.FindAnyObjectByType<VoicePlayer>();
            GestureMap map = Object.FindAnyObjectByType<GestureMap>();
            yield return For(2.5f);
            yield return Capture(B.BarsScene);
            // In the middle of a run: what the keys Space, W and C do.
            long before = voices.VoicesBegun;
            int drops = dropper.Drops;
            shaper.Automatic = false;
            shaper.NextCurve();
            shaper.NextWidth();
            shaper.NextShape();
            yield return For(2f);
            Assert.That(shaper.Gliding, Is.False, "arrived");
            Assert.That(shaper.Curve.title, Is.EqualTo("a stair"));
            Vector3 end = bars.Definition.curve.end;
            string mesh = bars.ElementOf(bars.Slots[0].Id).GetComponent<MeshFilter>().sharedMesh.name;
            float width = bars.ElementOf(bars.Slots[0].Id).transform.localScale.x;
            int objects = bars.transform.childCount, behind = bars.CountBehind();
            long notes = voices.VoicesBegun - before;
            drops = dropper.Drops - drops;
            yield return Capture($"{B.BarsScene} - a stair");
            shaper.NextShape();
            shaper.NextCurve();
            yield return For(1.2f);
            string last = shaper.Curve.title;
            yield return Capture($"{B.BarsScene} - around");
            // Left to itself, the curve changes when the run ends.
            shaper.Automatic = true;
            int changes = shaper.Changes, runs = dropper.Runs;
            for (float until = Time.realtimeSinceStartup + 12f; Time.realtimeSinceStartup < until && dropper.Runs == runs;) yield return null;
            changes = shaper.Changes - changes;
            long notPlayed = voices.VoicesNotPlayed;
            int problems = map.Problems.Count() + voices.Problems.Count();
            long all = voices.VoicesBegun;
            int dropped = dropper.Drops;
            yield return new ExitPlayMode();
            Report(B.BarsScene, $"{B.BarsScene}, played until its second run: {dropped} drops, {all} notes, {notPlayed} not played; {drops} drops and {notes} notes in the 2 s after the curve, the width and the shape were changed");
            Assert.That((last, changes), Is.EqualTo(("around the player", 1)));
            Assert.That(end, Is.EqualTo(B.BarCurves()[1].curve.end));
            Assert.That((mesh, objects, behind), Is.EqualTo(("Cylinder", 15, 0)));
            Assert.That(width, Is.EqualTo(B.BarWidths[1]).Within(0.002f));
            Assert.That((notPlayed, problems), Is.EqualTo((0L, 0)));
            Assert.That(drops, Is.GreaterThan(4), "the run went on");
            Assert.That(notes, Is.GreaterThanOrEqualTo(drops - 2), "and each drop was heard");
        }

        [UnityTest]
        public IEnumerator TheHarpAndTheFanPlayForTwelveSeconds()
        {
            Open(B.BetweenScene);
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            LayoutPlayer player = Object.FindAnyObjectByType<LayoutPlayer>();
            LayoutShaper shaper = Object.FindAnyObjectByType<LayoutShaper>();
            VoicePlayer voices = Object.FindAnyObjectByType<VoicePlayer>();
            GestureMap map = Object.FindAnyObjectByType<GestureMap>();
            yield return For(3f);
            yield return Capture(B.BetweenScene);
            yield return For(4f);
            shaper.ToggleFill();
            yield return null;
            SpanWidth filled = shaper.Layout.Definition.twoCurves.width;
            int overlaps = FaceFighting.CountOverlaps(shaper.Layout.Definition, shaper.Layout.Slots);
            yield return Capture($"{B.BetweenScene} - filled");
            yield return For(5f);
            long notes = voices.VoicesBegun, notPlayed = voices.VoicesNotPlayed;
            int presses = player.Presses, problems = map.Problems.Count() + voices.Problems.Count();
            yield return new ExitPlayMode();
            Report(B.BetweenScene, $"{B.BetweenScene}, played 12 s: {presses} elements swept, {notes} notes, {notPlayed} not played; {overlaps} overlaps in the fan once filled");
            Assert.That((filled, overlaps), Is.EqualTo((SpanWidth.Fill, 0)));
            Assert.That((notPlayed, problems), Is.EqualTo((0L, 0)));
            Assert.That(notes, Is.GreaterThanOrEqualTo(presses - 1).And.GreaterThan(20));
        }

        [UnityTest]
        public IEnumerator TheWaveHarpPlaysWhileASplineIsShaped()
        {
            Open(B.SplinesScene);
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            LayoutPlayer player = Object.FindAnyObjectByType<LayoutPlayer>();
            LayoutSplines splines = Object.FindAnyObjectByType<LayoutSplines>();
            VoicePlayer voices = Object.FindAnyObjectByType<VoicePlayer>();
            yield return For(3f);
            yield return Capture(B.SplinesScene);
            Spline high = splines.SplineB.container.Spline;
            BezierKnot knot = high[2];
            int version = splines.Layout.Version;
            for (int i = 0; i < 60; i++)
            {
                knot.Position.y -= 0.005f;
                high.SetKnot(2, knot);
                yield return null;
            }
            yield return null;
            int made = splines.Layout.Version - version, behind = splines.Layout.CountBehind();
            bool followed = splines.IsFollowed;
            yield return Capture($"{B.SplinesScene} - shaped");
            yield return For(4f);
            long notes = voices.VoicesBegun, notPlayed = voices.VoicesNotPlayed;
            int presses = player.Presses;
            yield return new ExitPlayMode();
            Report(B.SplinesScene, $"{B.SplinesScene}: {presses} strings swept, {notes} notes, {notPlayed} not played; made again {made} times while a knot moved for 60 frames");
            Assert.That((followed, behind), Is.EqualTo((true, 0)));
            Assert.That(made, Is.GreaterThan(30));
            Assert.That(notPlayed, Is.Zero);
            Assert.That(notes, Is.GreaterThan(15));
        }

        // ------------------------------------------------------------------ the Scene view

        [UnityTest]
        public IEnumerator ASplineBeingShapedIsCaptured()
        {
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null) Assert.Ignore("No Scene view is open.");
            Directory.CreateDirectory(T.Folder);
            Scene opened = Open(B.SplinesScene);
            PitchedLayout harp = T.Layout(opened, B.WaveLayout);
            view.Focus();
            T.FrameNow(view, harp.gameObject);
            LayoutSplinesTools.Edit(harp.GetComponent<LayoutSplines>(), 1);
            yield return T.Repaint(view, 20);
            yield return T.CaptureSceneView(view, harp, $"{T.Folder}/P3 Wave Harp - Scene view.png");
            Assert.That(opened.isDirty, Is.False);
            UnityEditor.EditorTools.ToolManager.SetActiveContext<UnityEditor.EditorTools.GameObjectToolContext>();
            Selection.activeObject = null;
        }

        [UnityTest]
        public IEnumerator TheCurvesAndTheirHandlesAreCaptured()
        {
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null) Assert.Ignore("No Scene view is open.");
            Directory.CreateDirectory(T.Folder);
            foreach ((string scene, string layout) in new[] { (B.BarsScene, B.BarsLayout), (B.BetweenScene, B.HarpLayout), (B.BetweenScene, B.FanLayout) })
            {
                Scene opened = Open(scene);
                PitchedLayout chosen = T.Layout(opened, layout);
                Selection.activeGameObject = chosen.gameObject;
                Tools.current = Tool.Move;
                view.Focus();
                T.FrameNow(view, chosen.gameObject);
                yield return T.Repaint(view, 10);
                yield return T.CaptureSceneView(view, chosen, $"{T.Folder}/P3 {layout} - Scene view.png");
                Assert.That(opened.isDirty, Is.False, $"{scene}: selecting leaves it clean");
            }
            Selection.activeObject = null;
        }
    }
}
