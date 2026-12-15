using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Signals.Xas.Editor;
using Sonosthesia.Xas;
using UnityEditor;
using UnityEngine;
using UnityEngine.Timeline;
using UnityEngine.UIElements;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Sonosthesia.Signals.Xas.Tests
{
    /// <summary>
    /// The editor side of XAS version 2: the <c>.xas</c> importer, the
    /// catalogue Inspector, the clip's request report and the clip preview.
    /// </summary>
    public sealed class Xas2EditorTests
    {
        private const string Version1Path = "Assets/StreamingAssets/ControlSignalsPhase4/PulseEnvelopes.xas";
        // Files under StreamingAssets keep Unity's default importer, so the version 1 file is copied out to meet ours.
        private const string Version1Copy = "Assets/Scenes/ControlSignals/Xas2Version1Fixture.xas";

        private readonly List<Object> _objects = new();

        [TearDown]
        public void TearDown()
        {
            if (System.IO.File.Exists(Version1Copy))
                AssetDatabase.DeleteAsset(Version1Copy);
            foreach (Object value in _objects)
                if (value != null)
                    Object.DestroyImmediate(value);
            _objects.Clear();
        }

        private T Keep<T>(T value) where T : Object
        {
            _objects.Add(value);
            return value;
        }

        private static Xas2Analysis ImportVersion1()
        {
            if (!System.IO.File.Exists(Version1Path))
                Assert.Ignore($"{Version1Path} is missing; run the Phase 4 demo builder.");
            System.IO.File.Copy(Version1Path, Version1Copy, true);
            AssetDatabase.ImportAsset(Version1Copy, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<Xas2Analysis>(Version1Copy);
        }

        private static Xas2Analysis Imported()
        {
            var analysis = AssetDatabase.LoadAssetAtPath<Xas2Analysis>(Xas2Rig.FixturePath);
            Assert.That(analysis, Is.Not.Null, $"{Xas2Rig.FixturePath} did not import as an Xas2Analysis");
            return analysis;
        }

        // ---- importer -------------------------------------------------------------

        [Test]
        public void Importer_ProducesAValidAnalysisFromAVersion2File()
        {
            Xas2Analysis analysis = Imported();

            Assert.That(analysis.IsValid, Is.True, analysis.Error);
            Assert.That(AssetDatabase.IsMainAsset(analysis), Is.True);
            Assert.That(analysis.name, Is.EqualTo("conformance"));
            Assert.That(analysis.FormatVersion, Is.EqualTo(2));
            Assert.That(analysis.Duration, Is.EqualTo(41.5).Within(1e-9));
            Assert.That(analysis.SampleRate, Is.EqualTo(48000));
            Assert.That(analysis.ByteCount, Is.EqualTo(new System.IO.FileInfo(Xas2Rig.FixturePath).Length));
            Xas2File file = analysis.File;
            Assert.That(file, Is.Not.Null);
            Assert.That(analysis.ComponentCount, Is.EqualTo(file.Catalogue.Components.Count));
            Assert.That(analysis.EventStreamCount, Is.EqualTo(file.Catalogue.EventStreams.Count));
            Assert.That(AssetImporter.GetAtPath(Xas2Rig.FixturePath), Is.InstanceOf<Xas2Importer>());
        }

        [Test]
        public void Importer_PreparesWhatClipsDraw()
        {
            Xas2PreviewData preview = Imported().Preview;

            Assert.That(preview.Duration, Is.EqualTo(41.5).Within(1e-9));
            Assert.That(preview.SectionStarts, Is.EqualTo(new[] { 0f, 8.5f, 16.5f, 28.5f, 36.5f }).Within(1e-4f));
            Assert.That(preview.SectionEnds[4], Is.EqualTo(41.5f).Within(1e-3f));
            Assert.That(preview.SectionLabels, Is.EqualTo(new[] { "A", "B", "C", "B", "A" }));
            Assert.That(preview.SectionColours, Is.EqualTo(new[] { 0, 1, 2, 1, 0 }), "one colour per repetition letter");
            Assert.That(preview.BarTimes.Length, Is.EqualTo(24));
            Assert.That(preview.BarTimes[0], Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(preview.BarTimes[8], Is.EqualTo(16.5f).Within(1e-4f));
            Assert.That(preview.BarTimes[9], Is.EqualTo(17.7f).Within(1e-4f), "the metre change");
            Assert.That(preview.CurveSignal, Is.EqualTo("mix.loudness"));
            Assert.That(preview.CurveBuckets, Is.GreaterThan(1000));
            Assert.That(preview.CurveLevels, Is.GreaterThan(3));
            int total = 0;
            for (int level = 0; level < preview.CurveLevels; level++)
                total += preview.LevelBuckets(level);
            Assert.That(preview.CurveMinimum.Length, Is.EqualTo(total));
            for (int index = 0; index < total; index++)
            {
                Assert.That(preview.CurveMinimum[index], Is.InRange(0f, 1f));
                Assert.That(preview.CurveMaximum[index], Is.GreaterThanOrEqualTo(preview.CurveMinimum[index]));
            }
        }

        [Test]
        public void Importer_LeavesVersion1FilesInert()
        {
            Xas2Analysis analysis = ImportVersion1();

            Assert.That(analysis, Is.Not.Null, "a version 1 file still imports");
            Assert.That(analysis.IsVersion1, Is.True);
            Assert.That(analysis.IsValid, Is.False);
            Assert.That(analysis.ByteCount, Is.EqualTo(0), "none of the file is copied into the asset");
            Assert.That(analysis.Error, Does.Contain("version 1"));
            Assert.That(analysis.File, Is.Null);
            Assert.That(Xas2ClipEditor.ErrorText(analysis), Does.Contain("version 1"));

            // Where version 1 files live, nothing changes: StreamingAssets is not imported.
            Assert.That(AssetDatabase.GetMainAssetTypeAtPath(Version1Path), Is.EqualTo(typeof(DefaultAsset)));
            Assert.That(AssetImporter.GetAtPath(Version1Path), Is.Not.InstanceOf<Xas2Importer>());
        }

        [Test]
        public void Importer_IsFastEnough()
        {
            // Spike S4: the budget is 0.5 s per file.
            var watch = Stopwatch.StartNew();
            AssetDatabase.ImportAsset(Xas2Rig.FixturePath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            watch.Stop();
            Debug.Log($"XAS v2 import: {watch.Elapsed.TotalMilliseconds:0.0} ms for " +
                      $"{new System.IO.FileInfo(Xas2Rig.FixturePath).Length / 1024.0:0} KB (validation, preview data, asset write)");
            Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(0.5));
            Assert.That(Imported().IsValid, Is.True);
        }

        [Test]
        public void BrokenFile_IsAnErrorOnTheAssetNotAnException()
        {
            byte[] bytes = Xas2Rig.FixtureBytes();
            Array.Resize(ref bytes, bytes.Length / 2);
            Xas2Analysis truncated = Keep(Xas2Analysis.CreateFromBytes(bytes, "Truncated"));
            Assert.That(truncated.IsValid, Is.False);
            Assert.That(truncated.Error, Is.Not.Empty);
            Assert.That(Xas2ClipEditor.ErrorText(truncated), Does.Contain("cannot be played"));

            Xas2Analysis notXas = Keep(Xas2Analysis.CreateFromBytes(new byte[256], "Zeros"));
            Assert.That(notXas.IsValid, Is.False);
            Assert.That(notXas.FormatVersion, Is.EqualTo(0));
            Assert.That(Xas2ClipEditor.ErrorText(null), Does.Contain("No XAS analysis"));
            Assert.That(Xas2ClipEditor.ErrorText(Imported()), Is.Empty);
        }

        // ---- catalogue Inspector -----------------------------------------------------

        [Test]
        public void CatalogueView_ListsEverySignalWithACopyButton()
        {
            Xas2Analysis analysis = Imported();
            Xas2Catalogue catalogue = analysis.File.Catalogue;
            VisualElement root = Xas2CatalogueView.Build(analysis);

            List<VisualElement> rows = root.Query<VisualElement>(className: Xas2CatalogueView.RowClass).ToList();
            int baked = catalogue.Components.Count(component => component.Baked);
            Assert.That(rows.Count, Is.EqualTo(catalogue.Components.Count - baked + catalogue.EventStreams.Count));
            Assert.That(rows.Select(row => (string)row.userData), Has.Member("mix.loudness").And.Member("drums.hits"));
            foreach (VisualElement row in rows)
                Assert.That(row.Q<Button>(), Is.Not.Null, $"{row.userData} has a copy button");

            List<VisualElement> bakedRows = root.Query<VisualElement>(className: Xas2CatalogueView.BakedRowClass).ToList();
            Assert.That(bakedRows.Count, Is.EqualTo(baked));
            Assert.That(baked, Is.EqualTo(28));
            Assert.That(bakedRows.All(row => row.tooltip.Contains("recipe")), Is.True, "each baked response shows its recipe");

            VisualElement hits = rows.First(row => (string)row.userData == "drums.hits");
            Assert.That(hits.tooltip, Does.Contain("labels: kick, snare, hat").And.Contain("attributes: velocity, weight"));
            VisualElement spectrum = rows.First(row => (string)row.userData == "mix.spectrum");
            Assert.That(spectrum.tooltip, Does.Contain("8 elements"));

            List<string> text = root.Query<Label>().ToList().Select(label => label.text).ToList();
            Assert.That(text, Has.Some.Contains("41.5 s"));
            Assert.That(text, Has.Some.Contains("48000 Hz"));
            Assert.That(text, Has.Member("metre.tempo"), "metadata is listed by the path an XAS Metadata node takes");
        }

        [Test]
        public void CatalogueView_SearchFiltersRows()
        {
            VisualElement root = Xas2CatalogueView.Build(Imported());
            List<VisualElement> rows = root.Query<VisualElement>(className: Xas2CatalogueView.RowClass).ToList();
            Assert.That(root.Q(Xas2CatalogueView.SearchName), Is.Not.Null);

            Xas2CatalogueView.Filter(rows, "kick");
            string[] visible = rows.Where(row => row.style.display != DisplayStyle.None).Select(row => (string)row.userData).ToArray();
            Assert.That(visible, Has.Member("drums.hits"), "found by a label");
            Assert.That(visible, Has.No.Member("mix.loudness"));

            Xas2CatalogueView.Filter(rows, "segment sections");
            visible = rows.Where(row => row.style.display != DisplayStyle.None).Select(row => (string)row.userData).ToArray();
            Assert.That(visible, Is.EqualTo(new[] { "structure.sections" }), "every word must match");

            Xas2CatalogueView.Filter(rows, "");
            Assert.That(rows.All(row => row.style.display != DisplayStyle.None), Is.True);
        }

        [Test]
        public void CatalogueView_ExplainsFilesItCannotBrowse()
        {
            Xas2Analysis broken = Keep(Xas2Analysis.CreateFromBytes(new byte[256], "Zeros"));
            VisualElement root = Xas2CatalogueView.Build(broken);
            var status = root.Q<HelpBox>(Xas2CatalogueView.StatusName);
            Assert.That(status, Is.Not.Null);
            Assert.That(status.messageType, Is.EqualTo(HelpBoxMessageType.Error));
            Assert.That(root.Query<VisualElement>(className: Xas2CatalogueView.RowClass).ToList(), Is.Empty);

            Assert.That(Xas2CatalogueView.Build(null).Q<HelpBox>(Xas2CatalogueView.StatusName), Is.Not.Null);

            if (System.IO.File.Exists(Version1Path))
            {
                Xas2Analysis version1 = ImportVersion1();
                var info = Xas2CatalogueView.Build(version1).Q<HelpBox>(Xas2CatalogueView.StatusName);
                Assert.That(info.messageType, Is.EqualTo(HelpBoxMessageType.Info), "version 1 is not an error");
            }
        }

        [Test]
        public void ImporterInspector_BuildsFromCode()
        {
            AssetImporter importer = AssetImporter.GetAtPath(Xas2Rig.FixturePath);
            UnityEditor.Editor editor = Keep(UnityEditor.Editor.CreateEditor(importer));
            Assert.That(editor, Is.InstanceOf<Xas2ImporterEditor>());
            VisualElement root = editor.CreateInspectorGUI();
            Assert.That(root, Is.Not.Null);
            Assert.That(root.Query<IMGUIContainer>().ToList(), Is.Not.Empty, "Apply and Revert are hosted");
        }

        // ---- clip request report -------------------------------------------------------

        [Test]
        public void ClipReport_SaysWhichRequestsTheFileAnswers()
        {
            RigInput[] inputs =
            {
                "xas:mix.loudness",
                RigInput.Event("xas:drums.hits;label=kick;op=trigger"),
                "xas:drums.hits;label=kick;op=until;unit=beat",
                "xas:mix.nothing",
                "xas:drums.hits;label=cowbell;op=envelope",
                "xas:drums.hits;op=nonsense",
                "other:mix.loudness",
                "plain.input"
            };
            CompiledControlGraph graph = Keep(Xas2Rig.BuildGraph(inputs));

            List<Xas2ClipReportRow> rows = Xas2ClipReport.Build(Imported(), graph, "xas");

            Assert.That(rows.Select(row => row.Request), Is.EqualTo(inputs.Take(6).Select(input => input.Name)),
                "inputs of other namespaces are not this track's");
            Assert.That(rows.Select(row => row.Resolved), Is.EqualTo(new[] { true, true, true, false, false, false }));
            Assert.That(rows[0].Detail, Is.Empty);
            Assert.That(rows[3].Detail, Does.Contain("no continuous signal 'mix.nothing'"));
            Assert.That(rows[4].Detail, Does.Contain("no label 'cowbell'").And.Contain("kick, snare, hat"));
            Assert.That(rows[5].Detail, Does.Contain("nonsense"));

            // Another namespace sees its own requests only.
            Assert.That(Xas2ClipReport.Build(Imported(), graph, "other").Select(row => row.Request),
                Is.EqualTo(new[] { "other:mix.loudness" }));
            // Without a playable file every request is unanswered, with the reason.
            List<Xas2ClipReportRow> none = Xas2ClipReport.Build(null, graph, "xas");
            Assert.That(none.All(row => !row.Resolved), Is.True);
            Assert.That(none[0].Detail, Does.Contain("no analysis"));
        }

        [Test]
        public void ClipReport_FindsTheClipsTrackAndTarget()
        {
            using var rig = new Xas2Rig("xas:mix.loudness", "xas:director.tension;offset=2bar", "xas:mix.nothing");
            TimelineClip clip = rig.AddClip(0, 10, 3, 1.5);
            rig.Build();
            var asset = (Xas2Clip)clip.asset;

            List<Xas2ClipReportRow> rows = Xas2ClipReport.Build(asset, rig.Timeline, rig.Director, out string summary);

            Assert.That(rows.Count, Is.EqualTo(3));
            Assert.That(rows.Count(row => row.Resolved), Is.EqualTo(2));
            Assert.That(summary, Does.Contain("cannot answer 1 of the 3 requests"));
            Assert.That(Xas2ClipReport.TryFindContext(asset, rig.Timeline, rig.Director,
                out TimelineClip found, out Xas2Track track, out ControlSignalTarget target), Is.True);
            Assert.That(found, Is.SameAs(clip));
            Assert.That(track, Is.SameAs(rig.Track));
            Assert.That(target, Is.SameAs(rig.Target));
            Xas2ClipRange range = Xas2ClipReport.RangeOf(clip, rig.File);
            Assert.That(range.Start, Is.EqualTo(3.0));
            Assert.That(range.End, Is.EqualTo(18.0), "10 s of Timeline at speed 1.5 from 3 s");
            Assert.That(range.Speed, Is.EqualTo(1.5));

            // The problems the Inspector lists are the ones the target reports when the clip plays.
            rig.Step(1);
            Assert.That(rig.Target.Problems, Has.Some.Contains("mix.nothing"));

            // A clip that is not in the Timeline being inspected.
            Xas2Clip stray = Keep(ScriptableObject.CreateInstance<Xas2Clip>());
            Assert.That(Xas2ClipReport.Build(stray, rig.Timeline, rig.Director, out summary), Is.Empty);
            Assert.That(summary, Does.Contain("Open the Timeline"));
        }

        [Test]
        public void ClipInspector_BuildsFromCodeAndListsRows()
        {
            using var rig = new Xas2Rig("xas:mix.loudness", "xas:mix.nothing");
            TimelineClip clip = rig.AddClip();
            rig.Build();

            UnityEditor.Editor editor = Keep(UnityEditor.Editor.CreateEditor(clip.asset));
            Assert.That(editor, Is.InstanceOf<Xas2ClipInspector>());
            VisualElement root = editor.CreateInspectorGUI();
            Assert.That(root.Q<Label>(Xas2ClipInspector.SummaryName), Is.Not.Null);

            var parent = new VisualElement();
            Xas2ClipInspector.Fill(parent, Xas2ClipReport.Build(rig.Analysis, rig.Graph, "xas"));
            List<VisualElement> rows = parent.Query<VisualElement>(className: Xas2ClipInspector.RowClass).ToList();
            Assert.That(rows.Count, Is.EqualTo(2));
            Assert.That(((Xas2ClipReportRow)rows[1].userData).Resolved, Is.False);
            Assert.That(rows[1].Query<Label>().ToList().Select(label => label.text), Has.Some.Contains("no continuous signal"));
        }

        // ---- clip preview ----------------------------------------------------------------

        [Test]
        public void Preview_CurveFollowsTheVisibleRange()
        {
            Xas2Analysis analysis = Imported();
            Xas2PreviewData preview = analysis.Preview;
            Xas2Component loudness = analysis.File.GetComponent("mix.loudness");
            const int columns = 400;
            var low = new float[columns];
            var high = new float[columns];

            // The whole file: every column has data, and brackets the signal at its centre.
            Xas2PreviewRenderer.ComputeCurve(preview, analysis.Duration, 0, analysis.Duration, columns, low, high);
            for (int column = 0; column < columns; column++)
            {
                Assert.That(low[column], Is.InRange(0f, 1f));
                Assert.That(high[column], Is.GreaterThanOrEqualTo(low[column]));
                double centre = (column + 0.5) * analysis.Duration / columns;
                float value = (float)loudness.Normalise(loudness.Sample(centre));
                Assert.That(value, Is.InRange(low[column] - 0.02f, high[column] + 0.02f), $"column {column}");
            }

            // Zoomed in to two seconds: still bracketing, from a finer level.
            Xas2PreviewRenderer.ComputeCurve(preview, analysis.Duration, 10, 12, columns, low, high);
            for (int column = 0; column < columns; column += 7)
            {
                float value = (float)loudness.Normalise(loudness.Sample(10 + (column + 0.5) * 2.0 / columns));
                Assert.That(value, Is.InRange(low[column] - 0.02f, high[column] + 0.02f), $"zoomed column {column}");
            }

            // A clip extended past the end of the file draws nothing there.
            Xas2PreviewRenderer.ComputeCurve(preview, analysis.Duration, 40, 50, columns, low, high);
            Assert.That(float.IsNaN(low[0]), Is.False);
            Assert.That(float.IsNaN(low[columns - 1]), Is.True);
            Xas2PreviewRenderer.ComputeCurve(preview, analysis.Duration, -5, 5, columns, low, high);
            Assert.That(float.IsNaN(low[0]), Is.True, "before the file starts");
            Assert.That(float.IsNaN(low[columns - 1]), Is.False);
        }

        [Test]
        public void Preview_FindsVisibleSectionsAndBars()
        {
            Xas2PreviewData preview = Imported().Preview;

            Xas2PreviewRenderer.VisibleSections(preview, 0, 41.5, out int first, out int last);
            Assert.That((first, last), Is.EqualTo((0, 5)));
            Xas2PreviewRenderer.VisibleSections(preview, 9, 20, out first, out last);
            Assert.That((first, last), Is.EqualTo((1, 3)), "B and C");
            Xas2PreviewRenderer.VisibleSections(preview, 8.5, 16.5, out first, out last);
            Assert.That((first, last), Is.EqualTo((1, 2)), "a section ending at the start is not visible");
            Xas2PreviewRenderer.VisibleSections(preview, 50, 60, out first, out last);
            Assert.That(last - first, Is.EqualTo(0));

            Xas2PreviewRenderer.VisibleBars(preview, 0, 41.5, out first, out last);
            Assert.That(last - first, Is.EqualTo(24));
            Xas2PreviewRenderer.VisibleBars(preview, 0.5, 4.5, out first, out last);
            Assert.That((first, last), Is.EqualTo((0, 3)), "bars at 0.5, 2.5 and 4.5");
            Xas2PreviewRenderer.VisibleBars(preview, 1, 2, out first, out last);
            Assert.That(last - first, Is.EqualTo(0));

            // Bar lines only when there is room: 24 bars in 100 px are too dense, in 400 px they fit.
            Assert.That(Xas2PreviewRenderer.BarsFit(24, 100f), Is.False);
            Assert.That(Xas2PreviewRenderer.BarsFit(24, 400f), Is.True);
            Assert.That(Xas2PreviewRenderer.BarsFit(0, 400f), Is.False);

            Assert.That(Xas2PreviewRenderer.SectionColor(0), Is.EqualTo(Xas2PreviewRenderer.SectionColor(8)), "letters cycle");
            Assert.That(Xas2PreviewRenderer.SectionColor(0), Is.Not.EqualTo(Xas2PreviewRenderer.SectionColor(1)));
        }

        [Test]
        public void Preview_IsWithinTheBudget()
        {
            // Phase 7 section 16: 0.2 ms per visible clip. Measured without the GL calls, as Phase 6 did.
            Xas2Analysis analysis = Imported();
            Xas2PreviewData preview = analysis.Preview;
            const int columns = 1200;
            var low = new float[columns];
            var high = new float[columns];
            double duration = analysis.Duration;
            (double Start, double End)[] ranges = { (0, duration), (10, 12), (5, 35), (20, 20.5) };

            for (int warm = 0; warm < 50; warm++)
                Xas2PreviewRenderer.ComputeCurve(preview, duration, 0, duration, columns, low, high);
            const int iterations = 2000;
            long before = GC.GetAllocatedBytesForCurrentThread();
            var watch = Stopwatch.StartNew();
            for (int iteration = 0; iteration < iterations; iteration++)
            {
                (double start, double end) = ranges[iteration % ranges.Length];
                Xas2PreviewRenderer.ComputeCurve(preview, duration, start, end, columns, low, high);
                Xas2PreviewRenderer.VisibleSections(preview, start, end, out _, out _);
                Xas2PreviewRenderer.VisibleBars(preview, start, end, out _, out _);
            }
            watch.Stop();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            double milliseconds = watch.Elapsed.TotalMilliseconds / iterations;
            Debug.Log($"XAS v2 clip preview: {milliseconds * 1000.0:0.0} us per clip at {columns} px (budget 200 us)");
            Assert.That(milliseconds, Is.LessThan(0.2));
            Assert.That(allocated, Is.EqualTo(0));
        }
    }
}
