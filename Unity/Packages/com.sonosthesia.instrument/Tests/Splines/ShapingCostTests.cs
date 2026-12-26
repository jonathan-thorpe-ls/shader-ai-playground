using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Instrument.Layout.Editor;
using Sonosthesia.Instrument.Layout.Tests;
using Sonosthesia.Testing;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Sonosthesia.Instrument.Layout.Splines.Tests
{
    /// <summary>
    /// Phase 3 M10: what a layout on curves costs, measured and reported with no budget. A solve
    /// and a rebuild of 128 objects along one curve, between two, and on Unity's splines, with the
    /// share of the pass that keeps faces from flickering; a drag at 32 and 128; and the look the
    /// Editor takes at the splines in every update. Explicit; the reports are
    /// <c>Temp/VirtualInstrument/P3-M10-*.txt</c>.
    /// </summary>
    [Explicit]
    [Category("InstrumentPerformance")]
    public sealed class ShapingCostTests
    {
        private const string Folder = "Temp/VirtualInstrument";
        private const int Runs = 21, Steps = 40, Warm = 5;

        private delegate void Pass(LayoutDefinition d, List<LayoutSlot> slots, List<string> problems);

        /// <summary>The pass alone. It is internal to the solver, which has no switch for it: a solve without it is the solve less this.</summary>
        private static readonly Pass Settle = (Pass)typeof(FaceFighting)
            .GetMethod("Settle", BindingFlags.NonPublic | BindingFlags.Static)!.CreateDelegate(typeof(Pass));

        public enum Along
        {
            OneCurve,
            TwoCurves,
            TwoSplines,
        }

        private PitchedLayout _layout;
        private SplineContainer _low;

        [SetUp]
        public void SetUp() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        [TearDown]
        public void TearDown()
        {
            Selection.activeObject = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        private static SplineContainer Draw(string name, params float3[] knots)
        {
            SplineContainer container = new GameObject(name).AddComponent<SplineContainer>();
            container.Spline = new Spline(knots, TangentMode.AutoSmooth);
            return container;
        }

        private void Make(Along along, int count, float width)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            LayoutDefinition d = ArrangementTests.Definition(along == Along.OneCurve ? ArrangementKind.Curve : ArrangementKind.TwoCurves, "", -60, count);
            d.templates[0].size = new Vector3(width, 0.02f, 0.2f);
            _layout = new GameObject("Layout").AddComponent<PitchedLayout>();
            _layout.Configure(d, ArrangementTests.Library);
            _layout.Rebuild(LayoutEditorHooks.Factory);
            _low = null;
            if (along == Along.TwoSplines)
            {
                LayoutSplines splines = _layout.gameObject.AddComponent<LayoutSplines>();
                _low = Draw("Low", new(-0.5f, 0f, -0.1f), new(-0.2f, 0f, -0.14f), new(0.15f, 0f, -0.08f), new(0.5f, 0f, -0.12f));
                splines.SplineA = new SplineChoice(_low);
                splines.SplineB = new SplineChoice(Draw("High", new(-0.5f, 0f, 0.2f), new(-0.2f, 0f, 0.16f), new(0f, 0f, 0.22f), new(0.2f, 0f, 0.15f), new(0.5f, 0f, 0.1f)));
                LayoutCurveFollower.FollowNow();
            }
            Assert.That(_layout.transform.childCount, Is.EqualTo(count));
        }

        /// <summary>One step of a drag: a curve's end, its handle, or a spline's knot, moved a little.</summary>
        private void Move(Along along, float by, IElementFactory factory)
        {
            void Change(LayoutDefinition d)
            {
                if (along == Along.OneCurve) d.curve.startHandle = new Vector3(0.25f, 0f, 0.25f + by);
                else d.twoCurves.a.startHandle = new Vector3(0.2f, 0f, by);
            }
            if (along == Along.TwoSplines)
            {
                BezierKnot knot = _low.Spline[1];
                knot.Position = new float3(-0.2f, 0f, -0.14f + by);
                _low.Spline.SetKnot(1, knot);
                if (factory == LayoutEditorHooks.Factory) Assert.That(LayoutCurveFollower.FollowNow(), Is.EqualTo(1));
                else Assert.That(_layout.GetComponent<LayoutSplines>().Follow(factory), Is.True);
            }
            else if (factory == LayoutEditorHooks.Factory) LayoutEditorHooks.Change(_layout, "Drag", Change, newGroup: false);
            else _layout.Change(Change, factory);
        }

        private static double Time(Action action, int runs = Runs)
        {
            List<double> times = new();
            for (int run = 0; run < runs + 3; run++)
            {
                Stopwatch watch = Stopwatch.StartNew();
                action();
                if (run >= 3) times.Add(watch.Elapsed.TotalMilliseconds);
            }
            times.Sort();
            return times[runs / 2];
        }

        private static long Bytes(Action action)
        {
            long least = long.MaxValue;
            for (int run = 0; run < 5; run++) least = Math.Min(least, AllocationProbe.AllocatedBytes(action));
            return least;
        }

        private static void Write(string name, StringBuilder report)
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText($"{Folder}/{name}.txt", report.ToString());
            TestContext.WriteLine(report.ToString());
        }

        [Test]
        public void M10_TheCostOf128ObjectsOnCurves()
        {
            StringBuilder report = new();
            report.AppendLine($"M10: 128 bars (Edit Mode; median of {Runs}; allocation the least of 5, GC Allocated In Frame). 'made again' moves every bar.");
            report.AppendLine("along        width  overlapping  layers | solve ms  pass ms  without | made again: Editor ms  run-time ms | solve KB  run-time KB");
            foreach (Along along in Enum.GetValues(typeof(Along)))
            foreach (float width in new[] { 0.004f, 0.05f })
            {
                Make(along, 128, width);
                double solve = Time(() => _layout.Solve());
                List<LayoutSlot> slots = new(_layout.Slots);
                List<string> problems = new();
                double pass = Time(() =>
                {
                    problems.Clear();
                    Settle(_layout.Definition, slots, problems);
                });
                int step = 0;
                float Next() => 0.001f * (1 + step++ % 7);
                double editor = Time(() => Move(along, Next(), LayoutEditorHooks.Factory));
                double player = Time(() => Move(along, Next(), RuntimeElementFactory.Instance));
                long solved = Bytes(() => _layout.Solve()), made = Bytes(() => Move(along, Next(), RuntimeElementFactory.Instance));
                float inset = 0f;
                foreach (LayoutSlot slot in _layout.Slots) inset = Mathf.Max(inset, slot.Inset);
                report.AppendLine($"{along,-11} {width * 1000f,4:0} mm  {FaceFighting.CountOverlaps(_layout.Definition, _layout.Slots),7}  {inset / FaceFighting.Inset,8:0} | {solve,8:0.00} {pass,8:0.00} {solve - pass,8:0.00} | {editor,21:0.00} {player,12:0.00} | {solved / 1024.0,8:0} {made / 1024.0,12:0}");
            }
            Write("P3-M10-cost", report);
        }

        [UnityTest]
        public IEnumerator M10_ADragOnCurves()
        {
            StringBuilder report = new();
            report.AppendLine($"M10: a drag of a curve's handle or a spline's knot, a step a frame, the layout selected (median and worst of {Steps} steps; whole frame with the Scene view, its handles and the Inspector drawn)");
            SceneView view = SceneView.lastActiveSceneView;
            Assert.That(view, Is.Not.Null, "a Scene view is open");
            using HandlesInView handles = new(view);
            foreach (Along along in Enum.GetValues(typeof(Along)))
            foreach (int count in new[] { 32, 128 })
            foreach (float width in new[] { 0.004f, 0.05f })
            {
                Make(along, count, width);
                Selection.activeGameObject = _layout.gameObject;
                for (int i = 0; i < 10; i++) yield return null;
                List<double> steps = new(), frames = new();
                Undo.IncrementCurrentGroup();
                Stopwatch frame = Stopwatch.StartNew();
                for (int i = 0; i < Steps + Warm; i++)
                {
                    Stopwatch step = Stopwatch.StartNew();
                    Move(along, 0.001f * (i + 1), LayoutEditorHooks.Factory);
                    step.Stop();
                    view.Repaint();
                    yield return null;
                    if (i >= Warm)
                    {
                        steps.Add(step.Elapsed.TotalMilliseconds);
                        frames.Add(frame.Elapsed.TotalMilliseconds);
                    }
                    frame.Restart();
                }
                steps.Sort();
                frames.Sort();
                report.AppendLine($"{along,-11} {count,4} objects, {width * 1000f,2:0} mm wide: step {steps[Steps / 2],5:0.0} ms, worst {steps[^1],5:0.0}; whole frame {frames[Steps / 2],5:0.0} ms, worst {frames[^1],5:0.0}");
            }
            Write("P3-M10-drag", report);
        }

        /// <summary>What a layout on splines costs the Editor when nobody touches it, and one with its own curves.</summary>
        [Test]
        public void M10_TheLookAtSplinesThatDoNotMove()
        {
            StringBuilder report = new();
            report.AppendLine("M10: the Editor's look at the curves in an update, nothing moved (mean of 1000 looks, median of 21 batches)");
            foreach (Along along in new[] { Along.TwoCurves, Along.TwoSplines })
            {
                Make(along, 128, 0.004f);
                Assert.That(LayoutCurveFollower.FollowNow(), Is.Zero);
                double ms = Time(() =>
                {
                    for (int i = 0; i < 1000; i++) LayoutCurveFollower.FollowNow();
                });
                long bytes = Bytes(() =>
                {
                    for (int i = 0; i < 1000; i++) LayoutCurveFollower.FollowNow();
                });
                report.AppendLine($"{along,-11} {ms:0.000} us a look, {bytes / 1000.0:0.0} bytes a look");
            }
            Write("P3-M10-look", report);
        }
    }
}
