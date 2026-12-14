using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Xas;
using Sonosthesia.Xas;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.ControlSignals.SceneTests
{
    /// <summary>
    /// Scene checks for the Control Signals Phase 7 demo: an XAS version 2
    /// file played through requests. Expected values are computed with the
    /// reader (<see cref="Xas2Ops"/>, <see cref="Xas2Envelope"/>), not read
    /// back from the graph. The names and numbers mirror
    /// <c>ControlSignalsPhase7DemoBuilder</c>: change both together.
    /// </summary>
    public sealed class ControlSignalsPhase7SceneTests
    {
        private const string Folder = "Assets/TestScenes/ControlSignalsPhase7/";
        private const string ScenePath = Folder + "XasTimeAwareSignals.unity";
        private const string AnalysisPath = Folder + "Conformance.xas";

        private const string ColourOutput = "section.colour";
        private const string KickOutput = "kick.height";
        private const string BuildOutput = "drop.height";
        private const string StrobeOutput = "strobe.height";
        private const string StepsOutput = "strobe.steps";
        private const string PeakOutput = "peak.active";

        private static readonly Color[] SectionColours =
        {
            new(0.9f, 0.25f, 0.15f, 1f), new(0.15f, 0.5f, 0.9f, 1f), new(0.25f, 0.8f, 0.35f, 1f)
        };

        private static float Height(double response) => (float)(0.1 + 3.5 * response);

        private static Xas2File File()
        {
            var analysis = AssetDatabase.LoadAssetAtPath<Xas2Analysis>(AnalysisPath);
            if (analysis == null)
                Assert.Ignore($"{AnalysisPath} has not been generated; run Sonosthesia/Control Signals/Phase 7.");
            Assert.That(analysis.IsValid, Is.True, analysis.Error);
            return analysis.File;
        }

        private static Xas2EventView View(Xas2File file, string stream, string label = null)
        {
            Xas2EventStreamInfo info = file.GetEvents(stream).Info;
            Assert.That(Xas2EventFilter.TryCreate(info, null, label != null ? new[] { label } : null, null,
                out Xas2EventFilter filter, out string error), Is.True, error);
            return file.GetView(stream, filter);
        }

        private static Xas2Envelope KickEnvelope(Xas2File file)
        {
            Xas2EventView kicks = View(file, "drums.hits", "kick");
            Xas2EnvelopeSpec spec = Xas2EnvelopeSpec.Default;
            spec.Attack = new Xas2Duration(0.04);
            spec.Lead = new Xas2Duration(0.04);
            spec.Decay = new Xas2Duration(0.3);
            spec.DecayCurve = Xas2Curve.EaseOut;
            spec.ScaleAttribute = kicks.Events.Info.AttributeIndex("velocity");
            spec.Combine = Xas2Combine.Maximum;
            return new Xas2Envelope(file, kicks, spec);
        }

        private static Xas2Envelope BuildEnvelope(Xas2File file) =>
            new(file, View(file, "structure.drops"), Xas2EnvelopeSpec.Approach(
                // The release falls along the same curve as the build, as the XAS Approach node asks.
                new Xas2Duration(4, Xas2Unit.Bar), Xas2Curve.EaseIn, new Xas2Duration(1, Xas2Unit.Beat), Xas2Curve.EaseIn));

        /// <summary>The colour the demo shows at <paramref name="t"/>, or false at a section boundary and in the last section.</summary>
        private static bool TrySectionColour(Xas2File file, Xas2EventView sections, double t, out Color colour, out float amount)
        {
            colour = default;
            amount = 0f;
            int cluster = sections.Events.Info.AttributeIndex("cluster");
            int index = Xas2Ops.SegmentAt(sections, t);
            if (index < 0 || index + 1 >= sections.Count || t > sections.End(index) - 1e-3 || t < sections.Start(index) + 1e-3)
                return false;
            Color from = SectionColours[(int)sections.Attribute(index, cluster)];
            Color to = SectionColours[(int)sections.Attribute(index + 1, cluster)];
            double remaining = Xas2Ops.Distance(file, Xas2Unit.Bar, t, sections.End(index));
            amount = (float)ControlEase.RampTo(remaining, 2, ControlEaseCurve.Linear);
            colour = Color.Lerp(from, to, amount);
            return true;
        }

        [Test]
        public void Phase7_SectionColoursBlendIntoTheNextSectionTwoBarsEarly()
        {
            Xas2File file = File();
            using var scene = new ControlSignalsSceneDriver(ScenePath);
            Xas2EventView sections = View(file, "structure.sections");
            Assert.That(sections.Count, Is.EqualTo(5));

            int compared = 0, blending = 0, pure = 0;
            scene.PlayTo(file.Duration - 0.1, time =>
            {
                if (!TrySectionColour(file, sections, time, out Color expected, out float amount))
                    return;
                Color actual = scene.Output<Color>(ColourOutput);
                Assert.That(Vector4.Distance(actual, expected), Is.LessThan(2e-3f), $"at {time:0.000}: {actual} vs {expected}");
                compared++;
                if (amount > 0.05f && amount < 0.95f)
                    blending++;
                if (amount == 0f)
                    pure++;
            });
            Assert.That(compared, Is.GreaterThan(1500));
            Assert.That(blending, Is.GreaterThan(400), "four boundaries are each approached over two bars");
            Assert.That(pure, Is.GreaterThan(400), "away from a boundary a section shows its own colour");

            // The slot received the colour.
            var slot = scene.Find<UrpLitColorControlSlot>("Section Colour");
            Assert.That(Vector4.Distance(slot.LastColor, scene.Output<Color>(ColourOutput)), Is.LessThan(1e-3f),
                "the backdrop received the output");
        }

        [Test]
        public void Phase7_KickEnvelopePeaksOnTheHitAndBuildsLeadIntoDrops()
        {
            Xas2File file = File();
            using var scene = new ControlSignalsSceneDriver(ScenePath);
            Xas2Envelope kick = KickEnvelope(file);
            Xas2Envelope build = BuildEnvelope(file);

            float kickPeak = 0f, buildPeak = 0f;
            int rising = 0;
            scene.PlayTo(file.Duration - 0.1, time =>
            {
                Assert.That(scene.Float(KickOutput), Is.EqualTo(Height(kick.Evaluate(time))).Within(1e-3f), $"kick at {time:0.000}");
                Assert.That(scene.Float(BuildOutput), Is.EqualTo(Height(build.Evaluate(time))).Within(1e-3f), $"build at {time:0.000}");
                kickPeak = Math.Max(kickPeak, scene.Float(KickOutput));
                buildPeak = Math.Max(buildPeak, scene.Float(BuildOutput));
                double response = build.Evaluate(time);
                if (response > 0.05 && response < 0.95)
                    rising++;
            });
            Assert.That(kickPeak, Is.GreaterThan(Height(0.4)), "kicks punched");
            Assert.That(buildPeak, Is.GreaterThan(Height(0.95)), "a drop was reached");
            Assert.That(rising, Is.GreaterThan(120), "the build is a ramp of seconds, not a step");

            // On a hit the envelope is already at that hit's strength: it rose before the hit.
            Xas2EventView kicks = View(file, "drums.hits", "kick");
            int velocity = kicks.Events.Info.AttributeIndex("velocity");
            int checkedHits = 0;
            for (int index = 0; index < kicks.Count && checkedHits < 8; index += Math.Max(1, kicks.Count / 8))
            {
                double hit = kicks.Start(index);
                if (hit >= file.Duration - 0.1)
                    continue;
                scene.Seek(hit);
                Assert.That(scene.Float(KickOutput), Is.GreaterThanOrEqualTo(Height(kicks.Attribute(index, velocity)) - 1e-3f), $"kick {index} at {hit:0.000}");
                checkedHits++;
            }
            Assert.That(checkedHits, Is.GreaterThan(3));

            // The cube followed the output.
            Transform cube = scene.Find<Transform>("Kick Punch Cube");
            Assert.That(cube.localScale.y, Is.EqualTo(Mathf.Clamp(scene.Float(KickOutput), 0.1f, 5f)).Within(1e-3f));
        }

        [Test]
        public void Phase7_ResponsesAreTheSameWhenPlayedScrubbedAndSought()
        {
            Xas2File file = File();
            using var scene = new ControlSignalsSceneDriver(ScenePath);
            Xas2Envelope kick = KickEnvelope(file);
            Xas2Envelope build = BuildEnvelope(file);
            Xas2EventView sections = View(file, "structure.sections");

            void Check(double time, string how)
            {
                Assert.That(scene.Float(KickOutput), Is.EqualTo(Height(kick.Evaluate(time))).Within(1e-3f), $"kick, {how} at {time:0.000}");
                Assert.That(scene.Float(BuildOutput), Is.EqualTo(Height(build.Evaluate(time))).Within(1e-3f), $"build, {how} at {time:0.000}");
                if (TrySectionColour(file, sections, time, out Color expected, out _))
                    Assert.That(Vector4.Distance(scene.Output<Color>(ColourOutput), expected), Is.LessThan(2e-3f), $"colour, {how} at {time:0.000}");
            }

            // Seeks in no order, each landing in the middle of whatever is sounding.
            var random = new System.Random(7);
            for (int index = 0; index < 200; index++)
            {
                double time = random.NextDouble() * (file.Duration - 0.2);
                scene.Seek(time);
                Check(time, "sought");
            }

            // Backwards, frame by frame.
            scene.Seek(30);
            scene.PlayTo(22, time => Check(time, "reversed"));

            // And forwards again over the same stretch.
            scene.PlayTo(30, time => Check(time, "played"));
        }

        [Test]
        public void Phase7_SixteenthsStrobeOnlyInPeakSections()
        {
            Xas2File file = File();
            using var scene = new ControlSignalsSceneDriver(ScenePath);
            Xas2EventView peaks = View(file, "structure.roles", "peak");
            Assert.That(peaks.Count, Is.GreaterThan(0), "the fixture has a peak section");
            Xas2Component beat = file.GetPosition(Xas2Unit.Beat);
            Assert.That(beat, Is.Not.Null);

            int fired = 0, expected = 0, peakFrames = 0;
            float strobePeak = 0f;
            double previous = 0;
            var outside = new List<string>();
            scene.PlayTo(file.Duration - 0.1, time =>
            {
                bool inPeak = Xas2Ops.SegmentAt(peaks, time) >= 0;
                bool gate = scene.Float(PeakOutput) >= 0.5f;
                int steps = scene.OutputEvents(StepsOutput);
                if (steps > 0 && !gate)
                    outside.Add($"{time:0.000}");
                fired += steps;
                // The sixteenths the beat position crossed in this frame, when the frame ends inside a peak.
                if (inPeak)
                {
                    expected += (int)(Math.Floor(beat.SamplePosition(time) / 0.25) - Math.Floor(beat.SamplePosition(previous) / 0.25));
                    peakFrames++;
                }
                strobePeak = Math.Max(strobePeak, scene.Float(StrobeOutput));
                previous = time;
            });

            Assert.That(outside, Is.Empty, "steps outside the peaks at " + string.Join(", ", outside));
            Assert.That(peakFrames, Is.GreaterThan(60));
            Assert.That(expected, Is.GreaterThan(8));
            // A grid line on the frame where a peak starts or ends may fall on either side of the gate.
            Assert.That(fired, Is.InRange(expected - 2, expected + 2), "one step per sixteenth inside the peaks");
            Assert.That(strobePeak, Is.GreaterThan(Height(0.5)), "the strobe cube flashed");

            // Events follow the usual rule: none while playing backwards.
            int reverse = 0;
            scene.PlayTo(file.Duration * 0.5, _ => reverse += scene.OutputEvents(StepsOutput));
            Assert.That(reverse, Is.Zero);
        }
    }
}
