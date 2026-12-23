using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Instrument.Layout.Editor;
using Sonosthesia.Testing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Instrument.Layout.Tests
{
    /// <summary>
    /// Plan M13 (D24): what it costs to make a layout of 128 elements again, measured and
    /// reported with no budget. A dome of 128 touch pads: made the first time, made again with
    /// nothing changed, with another scale, another arrangement, a narrower and a wider range;
    /// through the Editor's factory (with undo) and the run-time factory. Explicit; the report is
    /// <c>Temp/VirtualInstrument/P2-M13.txt</c>.
    /// </summary>
    [Explicit]
    [Category("InstrumentPerformance")]
    public sealed class LayoutCostTests
    {
        private const string Folder = "Temp/VirtualInstrument";
        private const int Count = 128, Runs = 7;

        [SetUp]
        public void SetUp() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        [TearDown]
        public void TearDown() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        private static LayoutDefinition Dome()
        {
            LayoutDefinition d = new() { arrangement = ArrangementKind.Dome };
            d.pitches.tuning = "12-edo";
            d.pitches.scale = "";
            d.pitches.firstStep = -60;
            d.pitches.stepCount = Count;
            d.templates[0].size = new Vector3(0.05f, 0.02f, 0.05f);
            d.dome.radius = 0.8f;
            d.grid.columns = 16;
            d.grid.rows = 8;
            return d;
        }

        private static PitchedLayout New(LayoutDefinition d)
        {
            GameObject root = new("Layout");
            PitchedLayout layout = root.AddComponent<PitchedLayout>();
            layout.Configure(d, ArrangementTests.Library);
            return layout;
        }

        private static double Median(List<double> values)
        {
            values.Sort();
            return values[values.Count / 2];
        }

        /// <summary>The median time of a change and its allocation, each run from the state <paramref name="prepare"/> leaves.</summary>
        private static (double ms, long bytes) Measure(Action prepare, Action change)
        {
            List<double> times = new();
            long bytes = long.MaxValue;
            for (int run = 0; run < Runs; run++)
            {
                prepare();
                Stopwatch watch = Stopwatch.StartNew();
                change();
                watch.Stop();
                times.Add(watch.Elapsed.TotalMilliseconds);
                prepare();
                bytes = Math.Min(bytes, AllocationProbe.AllocatedBytes(change));
            }
            return (Median(times), bytes);
        }

        [Test]
        public void M13_TheCostOfMakingALayoutOf128ElementsAgain()
        {
            StringBuilder report = new();
            report.AppendLine($"M13: making a dome of {Count} touch pads again (Edit Mode; median of {Runs} runs; allocation the least of the runs, GC Allocated In Frame)");
            report.AppendLine("change                                   factory    ms        KB allocated");
            foreach ((string name, IElementFactory factory) in new (string, IElementFactory)[]
                     {
                         ("Editor", LayoutEditorHooks.Factory),
                         ("run-time", RuntimeElementFactory.Instance),
                     })
            {
                PitchedLayout layout = null;
                void Line(string what, (double ms, long bytes) m) =>
                    report.AppendLine($"{what,-40} {name,-9} {m.ms,7:0.00}   {m.bytes / 1024.0,9:0.0}");

                Line("made the first time", Measure(
                    () =>
                    {
                        if (layout != null) Object.DestroyImmediate(layout.gameObject);
                        layout = New(Dome());
                    },
                    () => layout.Rebuild(factory)));
                Assert.That(layout.transform.childCount, Is.EqualTo(Count));

                Line("nothing changed", Measure(() => { }, () => layout.Rebuild(factory)));

                Line("another scale (retuned, ghosts)", Measure(
                    () => layout.Change(d => d.pitches.scale = "", factory),
                    () => layout.Change(d => d.pitches.scale = "ionian", factory)));

                Line("another tuning (every pitch)", Measure(
                    () => layout.Change(d => { d.pitches.scale = ""; d.pitches.tuning = "12-edo"; }, factory),
                    () => layout.Change(d => d.pitches.tuning = "24-edo", factory)));

                Line("another arrangement (dome to grid)", Measure(
                    () => layout.Change(d => { d.pitches.tuning = "12-edo"; d.arrangement = ArrangementKind.Dome; }, factory),
                    () => layout.Change(d => d.arrangement = ArrangementKind.Grid, factory)));

                Line("a narrower range (128 to 100)", Measure(
                    () => layout.Change(d => { d.arrangement = ArrangementKind.Dome; d.pitches.stepCount = Count; }, factory),
                    () => layout.Change(d => d.pitches.stepCount = 100, factory)));

                Line("a wider range (100 to 128)", Measure(
                    () => layout.Change(d => d.pitches.stepCount = 100, factory),
                    () => layout.Change(d => d.pitches.stepCount = Count, factory)));
                Assert.That(layout.transform.childCount, Is.EqualTo(Count));
                Assert.That(layout.Problems, Is.Empty);

                Line("solved only (no object touched)", Measure(() => { }, () => layout.Solve()));
                Object.DestroyImmediate(layout.gameObject);
            }

            Directory.CreateDirectory(Folder);
            File.WriteAllText($"{Folder}/P2-M13.txt", report.ToString());
            TestContext.WriteLine(report.ToString());
        }
    }
}
