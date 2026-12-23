using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using Sonosthesia.Pitch;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Xas;
using Sonosthesia.Xas;
using TMPro;
using UnityEditor;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ControlSignals.SceneTests
{
    /// <summary>
    /// Scene checks for the Control Signals Phase 9 display scenes. D0 (on
    /// the conformance fixture) is checked exactly against the reader; the
    /// scenes on the demo track (D1 to D8, P1 to P7) are checked generically
    /// and ignored when the track or the scene is missing. Names, colours and
    /// sizes mirror <c>Phase9DisplayScenes</c> and <c>Phase9DemoKit</c>:
    /// change both together.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class ControlSignalsPhase9SceneTests
    {
        private const string Root = "Assets/Scenes/ControlSignals/Phase9/";
        private const string FixtureScene = Root + "Display/00_FixtureShowcase.unity";
        private const string FixturePath = "Assets/Scenes/ControlSignals/Phase7/Conformance.xas";
        private const string TrackPath = Root + "Track/DemoTrack.xas";
        private const string Empty = "—";
        private const string MemorySuffix = ".mem";

        private static readonly Color[] Clusters =
        {
            new(0.9f, 0.3f, 0.2f), new(0.2f, 0.5f, 0.95f), new(0.3f, 0.8f, 0.4f),
            new(0.95f, 0.75f, 0.2f), new(0.7f, 0.35f, 0.9f), new(0.2f, 0.85f, 0.85f)
        };

        private static readonly Color[] Roles =
        {
            new(0.35f, 0.55f, 0.95f), new(0.85f, 0.85f, 0.85f), new(0.95f, 0.25f, 0.3f),
            new(0.3f, 0.3f, 0.35f), new(0.95f, 0.6f, 0.2f), new(0.4f, 0.75f, 0.5f)
        };

        private static readonly Dictionary<string, int> RoleMap = new() { { "intro", 0 }, { "peak", 1 }, { "break", 2 }, { "outro", 3 } };

        // ---- The fixture and what D0 shows ----------------------------------

        private static Xas2File Fixture()
        {
            var analysis = AssetDatabase.LoadAssetAtPath<Xas2Analysis>(FixturePath);
            if (analysis == null)
                Assert.Ignore($"{FixturePath} has not been generated; run Sonosthesia/Control Signals/Phase 7.");
            Assert.That(analysis.IsValid, Is.True, analysis.Error);
            return analysis.File;
        }

        private static Xas2EventView View(Xas2File file, string stream)
        {
            Xas2EventStreamInfo info = file.GetEvents(stream).Info;
            Assert.That(Xas2EventFilter.TryCreate(info, null, null, null, out Xas2EventFilter filter, out string error), Is.True, error);
            return file.GetView(stream, filter);
        }

        private static string LabelOf(Xas2EventView view, int index) => view.Events.Info.Labels[view.Label(index)];

        private static float[] Values(Xas2EventView view, string attribute)
        {
            int a = view.Events.Info.AttributeIndex(attribute);
            var values = new float[view.Count];
            for (int i = 0; i < view.Count; i++)
                values[i] = view.Attribute(i, a);
            return values;
        }

        private static Xas2Glide Glide(Xas2File file, Xas2EventView view, string attribute, Xas2Duration length, float wrap = 0f) =>
            new(file, view, 0, view.Count, Values(view, attribute), length, Xas2Curve.EaseInOut, Xas2GlidePlacement.Before, wrap);

        private static int Previous(Xas2EventView view, double t) => view.CountAtOrBefore(t) - 1;

        /// <summary>What D0 shows at a time, computed from the reader.</summary>
        private sealed class Expected
        {
            private readonly Xas2File _file;
            private readonly Xas2EventView _sections, _chords, _roles, _bars, _beats, _bass, _kicks;
            private readonly Xas2Glide _sectionGlide, _chordGlide;
            private readonly Xas2Envelope _kick;
            private readonly Xas2Component _spectrum, _timbre;

            public Expected(Xas2File file)
            {
                _file = file;
                _sections = View(file, "structure.sections");
                _chords = View(file, "harmony.chords");
                _roles = View(file, "structure.roles");
                _bars = View(file, "bar.bars");
                _beats = View(file, "beat.beats");
                _bass = View(file, "bass.notes");
                _sectionGlide = Glide(file, _sections, "cluster", new Xas2Duration(2, Xas2Unit.Bar));
                _chordGlide = Glide(file, _chords, "root", new Xas2Duration(1, Xas2Unit.Beat), 12f);
                _spectrum = file.GetComponent("mix.spectrum");
                _timbre = file.GetComponent("timbre.position");

                Xas2EventStreamInfo hits = file.GetEvents("drums.hits").Info;
                Assert.That(Xas2EventFilter.TryCreate(hits, null, new[] { "kick" }, null, out Xas2EventFilter kick, out string error), Is.True, error);
                _kicks = file.GetView("drums.hits", kick);
                Xas2EnvelopeSpec spec = Xas2EnvelopeSpec.Default;
                spec.Attack = new Xas2Duration(0.03);
                spec.Decay = new Xas2Duration(0.3);
                spec.DecayCurve = Xas2Curve.EaseOut;
                spec.LeadIsAttack = true;
                spec.ScaleAttribute = hits.AttributeIndex("velocity");
                _kick = new Xas2Envelope(file, _kicks, spec);
            }

            public Xas2EventView Sections => _sections;
            public Xas2EventView Chords => _chords;
            public Xas2Glide SectionGlide => _sectionGlide;
            public Xas2Glide ChordGlide => _chordGlide;

            public string Section(double t)
            {
                int i = Xas2Ops.SegmentAt(_sections, t);
                if (i < 0)
                    return Empty;
                float bars = _sections.Attribute(i, _sections.Events.Info.AttributeIndex("bars"));
                return $"Section {LabelOf(_sections, i)} · {bars.ToString("0", CultureInfo.InvariantCulture)} bars";
            }

            public string NextSection(double t)
            {
                int next = _sections.CountAtOrBefore(t);
                return next < _sections.Count ? "next: " + LabelOf(_sections, next) : Empty;
            }

            public string Chord(double t)
            {
                int i = Xas2Ops.SegmentAt(_chords, t);
                return i < 0 ? Empty : LabelOf(_chords, i);
            }

            public string BarAndBeat(double t)
            {
                int bar = Xas2Ops.SegmentAt(_bars, t);
                int beat = Previous(_beats, t);
                float number = bar < 0 ? 0f : _bars.Attribute(bar, _bars.Events.Info.AttributeIndex("number"));
                float index = beat < 0 ? 0f : _beats.Attribute(beat, _beats.Events.Info.AttributeIndex("index"));
                return $"bar {Mathf.FloorToInt(number)} · beat {Mathf.FloorToInt(index + 1)}";
            }

            public string BassNote(double t)
            {
                int note = Previous(_bass, t);
                float pitch = note < 0 ? 0f : _bass.Attribute(note, _bass.Events.Info.AttributeIndex("pitch"));
                return "bass " + NoteNames.Of(Mathf.FloorToInt(pitch + 0.5f));
            }

            public Color SectionColour(double t)
            {
                _sectionGlide.Evaluate(t, out double from, out double to, out double mix);
                return Color.LerpUnclamped(Clusters[(int)from], Clusters[(int)to], (float)mix);
            }

            public float ChordHue(double t) => (float)(_chordGlide.Value(t) / 12.0);

            public Color ChordColour(double t)
            {
                Color colour = Color.HSVToRGB(Mathf.Repeat(ChordHue(t), 1f), 0.75f, 1f, true);
                colour.a = 1f;
                return colour;
            }

            public Color RoleColour(double t)
            {
                int i = Xas2Ops.SegmentAt(_roles, t);
                return Roles[i < 0 ? 0 : RoleMap[LabelOf(_roles, i)]];
            }

            public float BarHeight(double t, int element) =>
                0.05f + (3f - 0.05f) * Mathf.Clamp01((float)_spectrum.Normalise(_spectrum.Sample(t, element)));

            public Vector3 TimbreOffset(double t) => 2f * new Vector3(
                (float)_timbre.Normalise(_timbre.Sample(t, 0)),
                (float)_timbre.Normalise(_timbre.Sample(t, 1)),
                (float)_timbre.Normalise(_timbre.Sample(t, 2)));

            public float Kick(double t) => (float)_kick.Evaluate(t);
        }

        private static void RefreshText(ControlSignalsSceneDriver scene)
        {
            foreach (Xas2TextBehaviour text in UnityEngine.Object.FindObjectsByType<Xas2TextBehaviour>())
                text.Refresh();
            foreach (TextValueControlSlot slot in UnityEngine.Object.FindObjectsByType<TextValueControlSlot>())
                slot.Flush();
        }

        private static string Text(ControlSignalsSceneDriver scene, string name) => scene.Find<TMP_Text>(name).text;

        private static void CheckText(ControlSignalsSceneDriver scene, Expected expected, double t, string how)
        {
            RefreshText(scene);
            Assert.That(Text(scene, "Section Label"), Is.EqualTo(expected.Section(t)), $"section, {how} at {t:0.000}");
            Assert.That(Text(scene, "Next Section Label"), Is.EqualTo(expected.NextSection(t)), $"next section, {how} at {t:0.000}");
            Assert.That(Text(scene, "Chord Label"), Is.EqualTo(expected.Chord(t)), $"chord, {how} at {t:0.000}");
            Assert.That(Text(scene, "Bar And Beat"), Is.EqualTo(expected.BarAndBeat(t)), $"bar and beat, {how} at {t:0.000}");
            Assert.That(Text(scene, "Bass Note"), Is.EqualTo(expected.BassNote(t)), $"bass note, {how} at {t:0.000}");
        }

        private static void CheckValues(ControlSignalsSceneDriver scene, Expected expected, double t, string how)
        {
            Assert.That(Vector4.Distance(scene.Output<Color>("section.block.color"), expected.SectionColour(t)), Is.LessThan(2e-3f),
                $"section colour, {how} at {t:0.000}");
            Assert.That(Vector4.Distance(scene.Output<Color>("chord.sphere.color"), expected.ChordColour(t)), Is.LessThan(3e-3f),
                $"chord colour, {how} at {t:0.000}");
            Assert.That(Vector4.Distance(scene.Output<Color>("role.block.color"), expected.RoleColour(t)), Is.LessThan(1e-4f),
                $"role colour, {how} at {t:0.000}");
            for (int i = 0; i < 8; i++)
                Assert.That(scene.Output<Vector3>($"spectrum.{i}.height").y, Is.EqualTo(expected.BarHeight(t, i)).Within(1e-3f),
                    $"bar {i}, {how} at {t:0.000}");
            Assert.That(Vector3.Distance(scene.Output<Vector3>("timbre.point.position"), expected.TimbreOffset(t)), Is.LessThan(1e-3f),
                $"timbre, {how} at {t:0.000}");
            Assert.That(scene.Float("kick.light.intensity"), Is.EqualTo(expected.Kick(t)).Within(1e-3f), $"kick, {how} at {t:0.000}");
        }

        // ---- D0 ---------------------------------------------------------------

        [Test]
        public void D0_LabelsShowEachSectionAndChordOfTheFile()
        {
            Xas2File file = Fixture();
            var expected = new Expected(file);
            using var scene = new ControlSignalsSceneDriver(FixtureScene);

            Xas2EventView sections = expected.Sections;
            Assert.That(sections.Count, Is.EqualTo(5));
            var seen = new HashSet<string>();
            for (int i = 0; i < sections.Count; i++)
            {
                double t = (sections.Start(i) + sections.End(i)) * 0.5;
                scene.Seek(t);
                CheckText(scene, expected, t, $"section {i}");
                seen.Add(Text(scene, "Section Label"));
            }
            Assert.That(seen, Has.Count.GreaterThanOrEqualTo(3), "A, B and C (the form is A B C B A)");
            Assert.That(seen, Has.Some.StartsWith("Section C"));

            Xas2EventView chords = expected.Chords;
            Assert.That(chords.Count, Is.EqualTo(24));
            for (int i = 0; i < chords.Count; i++)
            {
                double t = (chords.Start(i) + chords.End(i)) * 0.5;
                scene.Seek(t);
                RefreshText(scene);
                Assert.That(Text(scene, "Chord Label"), Is.EqualTo(LabelOf(chords, i)), $"chord {i}");
            }

            // The last section has no next one: the empty text.
            scene.Seek(sections.Start(sections.Count - 1) + 0.5);
            RefreshText(scene);
            Assert.That(Text(scene, "Next Section Label"), Is.EqualTo(Empty));

            // The metadata title, with its escapes and non-ASCII characters.
            Assert.That(Text(scene, "Title Label"), Is.EqualTo("Café ♪ \"quoted\" \\ slash"));
        }

        [Test]
        public void D0_SectionBlockGlidesBetweenClusterColoursTwoBarsBeforeEachSection()
        {
            Xas2File file = Fixture();
            var expected = new Expected(file);
            using var scene = new ControlSignalsSceneDriver(FixtureScene);

            int before = 0, during = 0, after = 0;
            Xas2Glide glide = expected.SectionGlide;
            scene.PlayTo(file.Duration - 0.05, t =>
            {
                CheckValues(scene, expected, t, "played");
                glide.Evaluate(t, out double from, out double to, out double mix);
                if (from != to && mix > 0.05 && mix < 0.95)
                    during++;
                else if (from == to && mix == 0)
                    after++;
                else
                    before++;
            });
            Assert.That(during, Is.GreaterThan(300), "four glides of two bars each");
            Assert.That(after, Is.GreaterThan(800), "away from a boundary a section shows its own colour");

            // The slot received the colour.
            var slot = scene.Find<MaterialPropertyControlSlot>("Section Block");
            Assert.That(slot.TryReadBlock(MaterialPropertyControlSlot.Prefix + "color", out Vector4 block), Is.True);
            Color shown = scene.Output<Color>("section.block.color");
            Assert.That(Vector4.Distance(block, shown.linear), Is.LessThan(2e-3f), "the block shows the output");
        }

        [Test]
        public void D0_ChordHueGoesTheShortWayRoundAcrossTheWrap()
        {
            Xas2File file = Fixture();
            var expected = new Expected(file);
            using var scene = new ControlSignalsSceneDriver(FixtureScene);

            // Find a change between roots more than six apart: C (0) and A minor (9) are three apart going down through 11.
            Xas2EventView chords = expected.Chords;
            int root = chords.Events.Info.AttributeIndex("root");
            int wrapped = -1;
            for (int i = 1; i < chords.Count && wrapped < 0; i++)
                if (Math.Abs(chords.Attribute(i, root) - chords.Attribute(i - 1, root)) > 6)
                    wrapped = i;
            Assert.That(wrapped, Is.GreaterThan(0), "the fixture has a change across the wrap");
            double start = expected.ChordGlide.GlideStart(wrapped), end = expected.ChordGlide.GlideEnd(wrapped);
            Assert.That(end, Is.GreaterThan(start));

            float low = chords.Attribute(wrapped - 1, root), high = chords.Attribute(wrapped, root);
            int across = 0;
            scene.Seek(start - 0.1);
            scene.PlayTo(end + 0.1, t =>
            {
                CheckValues(scene, expected, t, "played");
                double value = expected.ChordGlide.Value(t);
                // Between the two roots the short way, never through the middle of the long way.
                double middle = (low + high) * 0.5;
                Assert.That(Math.Abs(value - middle), Is.GreaterThan(1.0), $"value {value:0.00} at {t:0.000} goes the long way");
                if (value > Math.Max(low, high) || value < Math.Min(low, high))
                    across++;
            });
            Assert.That(across, Is.GreaterThan(5), "the glide passes through the wrap");
        }

        [Test]
        public void D0_RolesBarsTimbreAndKickFollowTheFile()
        {
            Xas2File file = Fixture();
            var expected = new Expected(file);
            using var scene = new ControlSignalsSceneDriver(FixtureScene);

            var colours = new HashSet<Color>();
            for (double t = 0.25; t < file.Duration - 0.1; t += 0.5)
            {
                scene.Seek(t);
                CheckValues(scene, expected, t, "sought");
                colours.Add(scene.Output<Color>("role.block.color"));
            }
            Assert.That(colours, Has.Count.EqualTo(4), "four roles, four colours");

            // The light follows the kick envelope from its rest intensity.
            var light = scene.Find<Light>("Kick Light");
            Xas2EventView kicks = View(file, "drums.hits");
            double hit = -1;
            int label = kicks.Events.Info.LabelIndex("kick");
            for (int i = 0; i < kicks.Count && hit < 0; i++)
                if (kicks.Label(i) == label && kicks.Start(i) > 2)
                    hit = kicks.Start(i);
            scene.Seek(hit + 0.05);
            Assert.That(scene.Float("kick.light.intensity"), Is.GreaterThan(0.2f));
            Assert.That(light.intensity, Is.EqualTo(8f * scene.Float("kick.light.intensity")).Within(1e-3f));
        }

        [Test]
        public void D0_TextAndValuesAreTheSameWhenPlayedScrubbedAndSought()
        {
            Xas2File file = Fixture();
            var expected = new Expected(file);
            using var scene = new ControlSignalsSceneDriver(FixtureScene);

            var random = new System.Random(9);
            for (int index = 0; index < 120; index++)
            {
                double t = random.NextDouble() * (file.Duration - 0.2);
                scene.Seek(t);
                CheckText(scene, expected, t, "sought");
                CheckValues(scene, expected, t, "sought");
            }
            scene.Seek(24);
            scene.PlayTo(18, t =>
            {
                CheckText(scene, expected, t, "reversed");
                CheckValues(scene, expected, t, "reversed");
            });
            scene.PlayTo(24, t =>
            {
                CheckText(scene, expected, t, "played");
                CheckValues(scene, expected, t, "played");
            });
        }

        // ---- Scenes on the demo track -------------------------------------------

        private static IEnumerable<string> TrackScenes()
        {
            yield return "Display/01_Structure";
            yield return "Display/02_MusicalTime";
            yield return "Display/03_Harmony";
            yield return "Display/04_MoodAndDirection";
            yield return "Display/05_StemsAndLayers";
            yield return "Display/06_Drums";
            yield return "Display/07_Spectrum";
            yield return "Display/08_Notes";
            yield return "Physics/01_KickShockwave";
            yield return "Physics/02_Wind";
            yield return "Physics/03_GravityAndStructure";
            yield return "Physics/04_Attractor";
            yield return "Physics/05_ParticleFountains";
            yield return "Physics/06_Springs";
            yield return "Physics/07_ProcGeoMembrane";
        }

        [TestCaseSource(nameof(TrackScenes))]
        public void Track_SceneResolvesAndPlaysTheSameAsScrubbed(string scene)
        {
            var analysis = AssetDatabase.LoadAssetAtPath<Xas2Analysis>(TrackPath);
            if (analysis == null)
                Assert.Ignore("No demo track: run Sonosthesia/Control Signals/Phase 9/Import Demo Track.");
            string path = Root + scene + ".unity";
            if (!File.Exists(path))
                Assert.Ignore($"{path} has not been generated; run Sonosthesia/Control Signals/Phase 9/Create All.");
            Xas2File file = analysis.File;
            using var driver = new ControlSignalsSceneDriver(path);
            CompiledControlGraph graph = driver.Target.Graph;

            // Every output is finite at 20 times across the track.
            for (int step = 0; step < 20; step++)
            {
                double t = (step + 0.5) * file.Duration / 20;
                driver.Seek(t);
                for (int o = 0; o < graph.OutputCount; o++)
                {
                    ControlGraphOutput output = graph.GetOutput(o);
                    if (output.Kind != ControlSignalKind.Continuous)
                        continue;
                    ReadOnlySpan<float> value = driver.Target.Executor.GetOutputValue(o);
                    for (int c = 0; c < value.Length; c++)
                        Assert.That(float.IsFinite(value[c]), Is.True, $"{output.Name}[{c}] at {t:0.0}");
                }
            }
            Assert.That(driver.Target.Problems, Is.Empty, () => string.Join("\n", driver.Target.Problems));

            // Every text label is filled inside the first section (or ten seconds in).
            double inside = 10;
            if (file.TryGetEvents("structure.sections", out Xas2Events sections) && sections.Count > 0)
                inside = (sections.Start[0] + sections.End(0)) * 0.5;
            driver.Seek(inside);
            RefreshText(driver);
            foreach (Xas2TextBehaviour text in UnityEngine.Object.FindObjectsByType<Xas2TextBehaviour>())
            {
                Assert.That(text.Problem, Is.Null.Or.Empty, $"{text.name}: {text.Problem}");
                // A label of a stream may be empty where its stream has nothing (drum fills, a blast).
                if (text is Xas2MetadataText)
                    Assert.That(text.Shown, Is.Not.Empty.And.Not.EqualTo(Empty), text.name);
            }

            // Played and sought give the same values, except outputs with memory.
            var played = new Dictionary<int, float[]>();
            double from = inside, to = inside + 2;
            driver.Seek(from);
            driver.PlayTo(to);
            for (int o = 0; o < graph.OutputCount; o++)
                if (graph.GetOutput(o).Kind == ControlSignalKind.Continuous && !graph.GetOutput(o).Name.EndsWith(MemorySuffix, StringComparison.Ordinal))
                    played[o] = driver.Target.Executor.GetOutputValue(o).ToArray();
            driver.Seek(to);
            foreach (KeyValuePair<int, float[]> entry in played)
            {
                ReadOnlySpan<float> sought = driver.Target.Executor.GetOutputValue(entry.Key);
                for (int c = 0; c < sought.Length; c++)
                    Assert.That(sought[c], Is.EqualTo(entry.Value[c]).Within(2e-3f), $"{graph.GetOutput(entry.Key).Name}[{c}] played vs sought");
            }
        }
    }
}
