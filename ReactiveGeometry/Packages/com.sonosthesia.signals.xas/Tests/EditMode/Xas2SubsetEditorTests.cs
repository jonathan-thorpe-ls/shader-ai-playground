using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Signals.Xas.Editor;
using Sonosthesia.Xas;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Sonosthesia.Signals.Xas.Tests
{
    /// <summary>
    /// Control Signals Phase 8: a subset as an asset, what the Inspectors and
    /// the track say about a signal it left out, and the selection written
    /// from the graphs.
    /// </summary>
    public sealed class Xas2SubsetEditorTests
    {
        private const string SubsetPath = "Packages/com.sonosthesia.xas/Tests/EditMode/Fixtures/export/subset.xas";

        private readonly List<Object> _objects = new();
        private readonly List<string> _files = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object value in _objects)
                if (value != null)
                    Object.DestroyImmediate(value);
            _objects.Clear();
            foreach (string file in _files)
                if (File.Exists(file))
                    File.Delete(file);
            _files.Clear();
        }

        private T Keep<T>(T value) where T : Object
        {
            _objects.Add(value);
            return value;
        }

        private static Xas2Analysis ImportedSubset()
        {
            var analysis = AssetDatabase.LoadAssetAtPath<Xas2Analysis>(SubsetPath);
            Assert.That(analysis, Is.Not.Null, $"{SubsetPath} did not import as an Xas2Analysis");
            Assert.That(analysis.IsValid, Is.True, analysis.Error);
            return analysis;
        }

        private Xas2Analysis SubsetAnalysis() =>
            Keep(Xas2Analysis.CreateFromBytes(File.ReadAllBytes(Path.GetFullPath(SubsetPath)), "Subset"));

        // ---- asset ---------------------------------------------------------------------

        [Test]
        public void Importer_RecordsWhatTheFileIsASubsetOf()
        {
            Xas2Analysis subset = ImportedSubset();
            Assert.That(subset.IsSubset, Is.True);
            Assert.That(subset.SubsetOf, Is.EqualTo("conformance.xas"));
            Assert.That(subset.SubsetSummary, Is.EqualTo("17 of 60 signals of conformance.xas"));
            Assert.That(subset.ComponentCount + subset.EventStreamCount, Is.EqualTo(17));
            Assert.That(subset.Duration, Is.EqualTo(41.5).Within(1e-9), "the track is the source's");
            Assert.That(subset.Preview.SectionStarts.Length, Is.EqualTo(5), "sections were kept, so clips draw them");
            Assert.That(subset.Preview.CurveSignal, Is.EqualTo("mix.loudness"));

            Xas2Analysis full = Keep(Xas2Rig.FixtureAnalysis());
            Assert.That(full.IsSubset, Is.False);
            Assert.That(full.SubsetOf, Is.Empty);
            Assert.That(full.SubsetSummary, Is.Empty);
        }

        [Test]
        public void CatalogueView_SaysItIsASubsetAndShowsTheSelection()
        {
            Xas2Analysis subset = ImportedSubset();
            VisualElement root = Xas2CatalogueView.Build(subset);

            VisualElement row = root.Q(Xas2CatalogueView.SubsetName);
            Assert.That(row, Is.Not.Null);
            List<string> rowText = row.Query<Label>().ToList().Select(label => label.text).ToList();
            Assert.That(rowText, Is.EqualTo(new[] { "Subset", "17 of 60 signals of conformance.xas" }));

            var selection = root.Q<Foldout>(Xas2CatalogueView.SelectionName);
            Assert.That(selection, Is.Not.Null);
            List<string> text = selection.Query<Label>().ToList().Select(label => label.text).ToList();
            Assert.That(text, Has.Some.Contains("test.*").And.Some.Contains("structure.s*"));
            Assert.That(text, Has.Some.Contains("test.colour"), "the drop patterns");
            Assert.That(text, Has.Member("kept"), "musical time");
            Assert.That(text, Has.Some.Contains("sonosthesia_audio_pipeline"));

            // The signals listed are those the file holds.
            List<VisualElement> rows = root.Query<VisualElement>(className: Xas2CatalogueView.RowClass).ToList();
            Assert.That(rows.Select(r => (string)r.userData), Has.Member("drums.hits").And.No.Member("mix.peak"));

            VisualElement fullRoot = Xas2CatalogueView.Build(Keep(Xas2Rig.FixtureAnalysis()));
            Assert.That(fullRoot.Q(Xas2CatalogueView.SubsetName), Is.Null);
            Assert.That(fullRoot.Q(Xas2CatalogueView.SelectionName), Is.Null);
        }

        // ---- requests on a subset ----------------------------------------------------------

        [Test]
        public void ClipReport_SaysASignalIsNotInTheSubset()
        {
            RigInput[] inputs =
            {
                "xas:mix.loudness",
                "xas:mix.peak",
                RigInput.Event("xas:drums.hits;label=kick;op=trigger"),
                "xas:drums.hits;label=kick;op=until;unit=beat",
                "xas:baked.crest",
                "xas:director.tension;offset=2bar"
            };
            CompiledControlGraph graph = Keep(Xas2Rig.BuildGraph(inputs));
            Xas2Analysis subset = SubsetAnalysis();

            List<Xas2ClipReportRow> rows = Xas2ClipReport.Build(subset, graph, "xas");

            Assert.That(rows.Select(row => row.Resolved), Is.EqualTo(new[] { true, false, true, true, true, false }));
            Assert.That(rows[1].Detail, Does.Contain("'mix.peak' is not in this subset")
                .And.Contain("17 of 60 signals of conformance.xas"));
            Assert.That(rows[5].Detail, Does.Contain("'director.tension' is not in this subset"));
            Assert.That(Xas2ClipInspector.OffersSelection(subset, rows), Is.True);

            // The full analysis answers both, and a name it lacks keeps the old reason.
            Xas2Analysis full = Keep(Xas2Rig.FixtureAnalysis());
            List<Xas2ClipReportRow> fullRows = Xas2ClipReport.Build(full, graph, "xas");
            Assert.That(fullRows.All(row => row.Resolved), Is.True);
            Assert.That(Xas2ClipInspector.OffersSelection(full, fullRows), Is.False, "a full analysis cannot be fixed by a selection");

            CompiledControlGraph missing = Keep(Xas2Rig.BuildGraph(new RigInput[] { "xas:mix.nothing" }));
            Assert.That(Xas2ClipReport.Build(full, missing, "xas")[0].Detail, Does.Contain("no continuous signal 'mix.nothing'"));
            Assert.That(Xas2ClipReport.Build(subset, missing, "xas")[0].Detail, Does.Contain("not in this subset"));

            List<Xas2ClipReportRow> answered = Xas2ClipReport.Build(subset, Keep(Xas2Rig.BuildGraph(inputs.Take(1).ToArray())), "xas");
            Assert.That(Xas2ClipInspector.OffersSelection(subset, answered), Is.False, "nothing to fix");
        }

        [Test]
        public void Track_ReportsTheSubsetWhenAClipPlays()
        {
            using var rig = new Xas2Rig("xas:mix.loudness", "xas:mix.peak");
            Xas2Analysis subset = SubsetAnalysis();
            rig.AddClip(analysis: subset);
            rig.Build();

            rig.Step(5);

            Assert.That(rig.Available(0), Is.True);
            Assert.That(rig.Available(1), Is.False, "a dropped signal leaves its input unavailable");
            Assert.That(rig.Target.Problems, Has.Some.Contains("'mix.peak' is not in this subset"));
            Xas2Component loudness = rig.File.GetComponent("mix.loudness");
            Assert.That(rig.Value(0), Is.EqualTo((float)loudness.Sample(5)).Within(1e-6f), "same value as the full file");
        }

        [Test]
        public void ClipInspector_HasAHiddenWriteSelectionButton()
        {
            using var rig = new Xas2Rig("xas:mix.loudness");
            TimelineClip clip = rig.AddClip();
            rig.Build();
            UnityEditor.Editor editor = Keep(UnityEditor.Editor.CreateEditor(clip.asset));
            VisualElement root = editor.CreateInspectorGUI();
            var button = root.Q<Button>(Xas2ClipInspector.WriteSelectionName);
            Assert.That(button, Is.Not.Null);
            Assert.That(button.style.display.value, Is.EqualTo(DisplayStyle.None), "not a subset");
        }

        // ---- signals of a request ------------------------------------------------------------

        private static string[] Signals(string name)
        {
            Assert.That(Xas2Request.TryParse(name, out Xas2Request request, out string error), Is.True, error);
            var names = new List<string>();
            request.CollectSignals(names);
            return names.ToArray();
        }

        [Test]
        public void Request_NamesItsSignalAndThePositionsOfItsUnits()
        {
            Assert.That(Signals("xas:mix.loudness"), Is.EqualTo(new[] { "mix.loudness" }));
            Assert.That(Signals("xas:director.tension;offset=2bar"), Is.EqualTo(new[] { "director.tension", "bar.position" }));
            Assert.That(Signals("xas:mix.loudness;offset=-0.5s"), Is.EqualTo(new[] { "mix.loudness" }));
            Assert.That(Signals("xas:mix.loudness;op=window;width=1beat"), Is.EqualTo(new[] { "mix.loudness", "beat.position" }));
            Assert.That(Signals("xas:drums.hits;label=kick;op=until;unit=section"),
                Is.EqualTo(new[] { "drums.hits", "section.position" }));
            Assert.That(Signals("xas:drums.hits;op=trigger;lead=1pulse"), Is.EqualTo(new[] { "drums.hits", "pulse.position" }));
            Assert.That(Signals("xas:drums.hits;op=envelope;attack=1beat;decay=2beat"),
                Is.EqualTo(new[] { "drums.hits", "beat.position" }), "one position per unit");
            Assert.That(Signals("xas:drums.hits;op=envelope;lead=attack;decay=1bar"), Is.EqualTo(new[] { "drums.hits", "bar.position" }));
            Assert.That(Signals("xas:structure.drops;op=approach"), Is.EqualTo(new[] { "structure.drops", "bar.position" }),
                "the default length is one bar");
            Assert.That(Signals("xas:structure.drops;op=approach;length=8s;release=1phrase"),
                Is.EqualTo(new[] { "structure.drops", "phrase.position" }));
            Assert.That(Signals("xas:drums.hits;op=rate;width=2bar"), Is.EqualTo(new[] { "drums.hits", "bar.position" }));
            Assert.That(Signals("xas:metre.tempo;op=metadata"), Is.Empty, "metadata is not a signal");
        }

        // ---- selection -----------------------------------------------------------------------

        [Test]
        public void Selection_CollectsTheRequestsOfEveryBoundTrack()
        {
            using var rig = new Xas2Rig(
                "xas:mix.loudness",
                RigInput.Event("xas:drums.hits;label=kick;op=trigger"),
                "xas:drums.hits;label=snare;op=envelope;decay=1beat",
                "xas:director.tension;offset=2bar",
                "xas:metre.tempo;op=metadata",
                "other:mix.rms",
                "xas:drums.hits;op=nonsense",
                "plain.input");
            rig.AddClip();
            // A second track in another namespace, bound to the same target.
            var other = rig.Timeline.CreateTrack<Xas2Track>(null, "Other");
            other.SignalNamespace = "other";
            rig.Director.SetGenericBinding(other, rig.Target);
            // A third track that nothing binds.
            rig.Timeline.CreateTrack<Xas2Track>(null, "Loose");
            rig.Build();

            Xas2SelectionResult result = Xas2SelectionWriter.Collect(new[] { rig.Timeline }, _ => new[] { rig.Director });

            Assert.That(result.Names, Is.EqualTo(new[]
            {
                "bar.position", "beat.position", "director.tension", "drums.hits", "mix.loudness", "mix.rms"
            }), "names without namespace, once each, in ordinal order");
            Assert.That(result.Tracks, Is.EqualTo(2));
            Assert.That(result.Skipped, Has.Count.EqualTo(1));
            Assert.That(result.Skipped[0], Does.Contain("'Loose'").And.Contain("not bound"));
            Assert.That(result.Problems, Has.Count.EqualTo(1));
            Assert.That(result.Problems[0], Does.Contain("nonsense"));

            // Without a director that plays the Timeline, every track is skipped and the file is still written.
            Xas2SelectionResult unbound = Xas2SelectionWriter.Collect(new[] { rig.Timeline }, _ => new PlayableDirector[0]);
            Assert.That(unbound.Names, Is.Empty);
            Assert.That(unbound.Skipped, Has.Count.EqualTo(3));
            Assert.That(unbound.Skipped, Has.All.Contains("no director in the open scenes"));
        }

        [Test]
        public void Selection_FindsDirectorsInTheLoadedScenes()
        {
            using var rig = new Xas2Rig("xas:mix.loudness");
            Assert.That(Xas2SelectionWriter.DirectorsInLoadedScenes(rig.Timeline), Is.EqualTo(new[] { rig.Director }));
            Xas2SelectionResult result = Xas2SelectionWriter.Collect(new[] { rig.Timeline });
            Assert.That(result.Names, Is.EqualTo(new[] { "mix.loudness" }));
        }

        [Test]
        public void Selection_SkipsATargetWithoutAGraph()
        {
            using var rig = new Xas2Rig();
            Xas2SelectionResult result = Xas2SelectionWriter.Collect(new[] { rig.Timeline }, _ => new[] { rig.Director });
            Assert.That(result.Names, Is.Empty);
            Assert.That(result.Tracks, Is.Zero);
            Assert.That(result.Skipped, Has.Count.EqualTo(1));
            Assert.That(result.Skipped[0], Does.Contain("no compiled graph"));
        }

        [Test]
        public void Selection_FileHasTheFormatOfThePipeline()
        {
            string json = Xas2SelectionWriter.ToJson(new[] { "mix.loudness", "beat.position", "drums.hits" },
                "Written by Unity from \"A\".playable");
            Xas2JsonValue file = Xas2JsonValue.Parse(json);
            Assert.That(file["format"].AsString(), Is.EqualTo("sonosthesia-xas-selection"));
            Assert.That(file["version"].AsInt(), Is.EqualTo(1));
            Assert.That(file["keep"].AsStringArray(), Is.EqualTo(new[] { "beat.position", "drums.hits", "mix.loudness" }));
            Assert.That(file["note"].AsString(), Is.EqualTo("Written by Unity from \"A\".playable"));
            Assert.That(file.Has("drop"), Is.False);
            Assert.That(file.Has("musicalTime"), Is.False, "musical time keeps its default");

            Xas2JsonValue empty = Xas2JsonValue.Parse(Xas2SelectionWriter.ToJson(new string[0], null));
            Assert.That(empty["keep"].IsArray, Is.True);
            Assert.That(empty["keep"].Count, Is.Zero);
            Assert.That(empty.Has("note"), Is.False);

            var result = new Xas2SelectionResult();
            result.Timelines.AddRange(new[] { "Intro", "Main" });
            Assert.That(Xas2SelectionWriter.Note(result), Is.EqualTo("Written by Unity from Intro.playable and Main.playable"));
            result.Timelines.Add("Outro");
            Assert.That(Xas2SelectionWriter.Note(result), Is.EqualTo("Written by Unity from Intro.playable, Main.playable and Outro.playable"));
        }

        [Test]
        public void Selection_WriteToWritesTheFile()
        {
            using var rig = new Xas2Rig("xas:mix.loudness", "xas:drums.hits;op=since;unit=bar");
            string path = Path.Combine(Path.GetTempPath(), "Xas2SubsetEditorTests.xsel.json");
            _files.Add(path);

            Xas2SelectionResult result = Xas2SelectionWriter.WriteTo(path, new[] { rig.Timeline }, _ => new[] { rig.Director });

            Xas2JsonValue file = Xas2JsonValue.Parse(File.ReadAllText(path));
            Assert.That(file["keep"].AsStringArray(), Is.EqualTo(new[] { "bar.position", "drums.hits", "mix.loudness" }));
            Assert.That(result.Names.Count, Is.EqualTo(3));
            Assert.That(File.ReadAllBytes(path)[0], Is.EqualTo((byte)'{'), "UTF-8 without a byte order mark");
        }
    }
}
