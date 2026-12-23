using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Testing;
using Sonosthesia.Signals.Xas.Editor;
using Sonosthesia.Xas;
using TMPro;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Sonosthesia.Signals.Xas.Text.Tests
{
    /// <summary>
    /// Phase 9 M2: XAS Label Text and XAS Metadata Text on a TextMesh Pro
    /// text, played by an XAS 2 track on the conformance fixture.
    /// </summary>
    public sealed class Xas2TextComponentTests
    {
        private const string FixturePath = "Packages/com.sonosthesia.xas/Tests/EditMode/Fixtures/conformance.xas";

        private readonly List<Object> _objects = new();
        private Xas2Analysis _analysis;
        private TimelineAsset _timeline;
        private Xas2Track _track;
        private ControlSignalTarget _target;
        private PlayableDirector _director;

        private T Keep<T>(T value) where T : Object
        {
            _objects.Add(value);
            return value;
        }

        [SetUp]
        public void SetUp()
        {
            _analysis = Keep(Xas2Analysis.CreateFromBytes(File.ReadAllBytes(Path.GetFullPath(FixturePath)), "Conformance"));
            Assert.That(_analysis.IsValid, Is.True, _analysis.Error);
            _timeline = Keep(ScriptableObject.CreateInstance<TimelineAsset>());
            _track = _timeline.CreateTrack<Xas2Track>(null, "XAS");
            // A target with no graph: text needs none.
            _target = Keep(new GameObject("Target")).AddComponent<ControlSignalTarget>();
            _director = Keep(new GameObject("Director")).AddComponent<PlayableDirector>();
            _director.playableAsset = _timeline;
            _director.SetGenericBinding(_track, _target);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object value in _objects)
                if (value != null)
                    Object.DestroyImmediate(value);
            _objects.Clear();
        }

        private void AddClip(double start = 0, double clipIn = 0)
        {
            TimelineClip clip = _track.CreateClip<Xas2Clip>();
            ((Xas2Clip)clip.asset).Analysis = _analysis;
            clip.start = start;
            clip.clipIn = clipIn;
            clip.duration = _analysis.Duration - clipIn;
            _director.RebuildGraph();
        }

        private T Text<T>(string name) where T : Xas2TextBehaviour
        {
            var go = Keep(new GameObject(name));
            go.AddComponent<TextMeshPro>();
            return go.AddComponent<T>();
        }

        private void Step(double time, params Xas2TextBehaviour[] texts)
        {
            _director.time = time;
            _director.Evaluate();
            _target.Evaluate();
            foreach (Xas2TextBehaviour text in texts)
                text.Refresh();
        }

        private Xas2EventView Sections => _analysis.File.GetView("structure.sections", Xas2EventFilter.None);

        [Test]
        public void LabelText_ShowsTheSectionAtEachTime()
        {
            AddClip();
            Xas2LabelText label = Text<Xas2LabelText>("Section");
            label.Configure(_target, "structure.sections", "Section {label} · {bars:0} bars");
            Xas2LabelText next = Text<Xas2LabelText>("Next");
            next.Configure(_target, "structure.sections", "next: {label}", Xas2TextWhich.Next);
            next.EmptyText = "the end";
            Xas2EventView view = Sections;
            Xas2EventStreamInfo info = view.Events.Info;
            int bars = info.AttributeIndex("bars");
            for (int index = 0; index < view.Count; index++)
            {
                double t = (view.Start(index) + view.End(index)) / 2;
                Step(t, label, next);
                string expected = $"Section {info.Labels[view.Label(index)]} · {view.Attribute(index, bars):0} bars";
                Assert.That(label.Shown, Is.EqualTo(expected), $"at {t}");
                Assert.That(label.GetComponent<TMP_Text>().text, Is.EqualTo(expected));
                Assert.That(next.Shown, Is.EqualTo(index + 1 < view.Count ? "next: " + info.Labels[view.Label(index + 1)] : "the end"));
            }
            Assert.That(label.Problem, Is.Null);
            Assert.That(_target.Problems, Is.Empty);
        }

        [Test]
        public void NoClipPlaying_ShowsTheEmptyText()
        {
            AddClip(start: 5);
            Xas2LabelText label = Text<Xas2LabelText>("Section");
            label.Configure(_target, "structure.sections", "{label}");
            label.EmptyText = "—";
            Step(1, label);
            Assert.That(label.Shown, Is.EqualTo("—"));
            Step(6, label);
            Assert.That(label.Shown, Is.Not.EqualTo("—"));

            Xas2LabelText unbound = Text<Xas2LabelText>("Unbound");
            unbound.EmptyText = "none";
            unbound.Refresh();
            Assert.That(unbound.Shown, Is.EqualTo("none"), "no target");
        }

        [Test]
        public void StreamTheFileLacks_IsReportedOnce()
        {
            AddClip();
            Xas2LabelText label = Text<Xas2LabelText>("Lyrics");
            label.Configure(_target, "vocals.lines", "{label}");
            for (int frame = 0; frame < 10; frame++)
                Step(frame * 0.5, label);
            Assert.That(label.Problem, Is.EqualTo("the file has no event stream 'vocals.lines'."));
            Assert.That(_target.Problems.Count(p => p.Contains("vocals.lines")), Is.EqualTo(1));
            Assert.That(_target.Problems, Has.Member("XAS Label Text 'Lyrics': the file has no event stream 'vocals.lines'."));
            Assert.That(label.Shown, Is.Empty);
        }

        [Test]
        public void TextIsSetOnlyWhenTheRecordChanges_AndAllocatesNothingInBetween()
        {
            AddClip();
            Xas2LabelText label = Text<Xas2LabelText>("Section");
            label.Configure(_target, "structure.sections", "{label} {number}");
            Xas2EventView view = Sections;
            const double step = 1.0 / 60;
            int sets = 0;
            string last = null;
            for (double t = 0; t < _analysis.Duration; t += step)
            {
                Step(t, label);
                if (label.Shown != last)
                {
                    sets++;
                    last = label.Shown;
                }
            }
            Assert.That(label.SetCount, Is.EqualTo(sets));
            Assert.That(sets, Is.LessThanOrEqualTo(view.Count + 2), "once per section, and the gaps around them");

            // Inside one section, frames allocate nothing.
            double start = view.Start(1) + 0.1, end = view.End(1) - 0.1;
            Step(start, label);
            Step(start + step, label);
            Xas2TextBehaviour[] texts = { label }; // made once: Step takes params, an array a call
            int frames = 0;
            long allocated = AllocationProbe.SteadyAllocation(() =>
            {
                frames = 0;
                for (double t = start + 2 * step; t < end; t += step, frames++)
                    Step(t, texts);
            });
            Assert.That(allocated, Is.EqualTo(0), $"over {frames} frames");
        }

        [Test]
        public void MetadataText_ReadsAPath_AndExplainsWhatItCannot()
        {
            AddClip();
            Xas2JsonValue metadata = _analysis.File.Catalogue.Metadata;
            List<string> paths = Xas2TextBehaviourEditor.Choices(_analysis.File, streams: false);
            Assert.That(paths, Is.Not.Empty, "the fixture has metadata");
            string path = paths.First(p => metadata.Path(p).IsString || metadata.Path(p).IsNumber);
            Xas2JsonValue value = metadata.Path(path);

            Xas2MetadataText text = Text<Xas2MetadataText>("Meta");
            text.Configure(_target, path, "[{0}]");
            Step(3, text);
            string expected = value.IsString
                ? "[" + value.AsString() + "]"
                : string.Format(System.Globalization.CultureInfo.InvariantCulture, "[{0}]", value.AsDouble());
            Assert.That(text.Shown, Is.EqualTo(expected));
            int sets = text.SetCount;
            Step(9, text);
            Assert.That(text.SetCount, Is.EqualTo(sets), "constant for a file");

            Assert.That(Xas2MetadataText.TryText(metadata, "no.such.path", "{0}", out _, out string missing), Is.False);
            Assert.That(missing, Is.EqualTo("the file's metadata has nothing at 'no.such.path'."));
            int dot = path.IndexOf('.');
            if (dot > 0)
            {
                Assert.That(Xas2MetadataText.TryText(metadata, path.Substring(0, dot), "{0}", out _, out string obj), Is.False);
                Assert.That(obj, Does.Contain("is an object"));
            }
            Assert.That(Xas2MetadataText.TryText(metadata, path, "{0", out _, out string format), Is.False);
            Assert.That(format, Does.Contain("is not a .NET composite format"));
        }

        [Test]
        public void Inspector_ShowsTheTextTheProblemAndTheStreams()
        {
            AddClip();
            Xas2LabelText label = Text<Xas2LabelText>("Section");
            label.Configure(_target, "structure.sections", "{label}");
            Step(1, label);

            var editor = (Xas2TextBehaviourEditor)UnityEditor.Editor.CreateEditor(label);
            try
            {
                VisualElement root = editor.CreateInspectorGUI();
                editor.Refresh();
                Assert.That(root.Q<Label>(Xas2TextBehaviourEditor.ShownName).text, Does.Contain(label.Shown));
                Assert.That(root.Q<HelpBox>(Xas2TextBehaviourEditor.ProblemName).style.display.value, Is.EqualTo(DisplayStyle.None));
                Assert.That(root.Q<Button>(Xas2TextBehaviourEditor.ChooseName), Is.Not.Null);
                string details = root.Q<Label>(Xas2TextBehaviourEditor.DetailsName).text;
                Assert.That(details, Does.StartWith("Segments"));
                Assert.That(details, Does.Contain("{intensity}"));

                label.Stream = "vocals.lines";
                Step(2, label);
                editor.Refresh();
                HelpBox problem = root.Q<HelpBox>(Xas2TextBehaviourEditor.ProblemName);
                Assert.That(problem.style.display.value, Is.EqualTo(DisplayStyle.Flex));
                Assert.That(problem.text, Does.Contain("vocals.lines"));
            }
            finally
            {
                Object.DestroyImmediate(editor);
            }

            List<string> streams = Xas2TextBehaviourEditor.Choices(_analysis.File, streams: true);
            Assert.That(streams, Does.Contain("structure.sections"));
            Assert.That(streams, Does.Contain("harmony.chords"));
        }
    }
}
