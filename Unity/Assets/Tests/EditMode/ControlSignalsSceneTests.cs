using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Signals.Timeline;
using Sonosthesia.Signals.Timeline.Editor;
using Sonosthesia.Xas;
using UnityEditor;
using UnityEngine;
using UnityEngine.Timeline;

namespace Sonosthesia.ControlSignals.SceneTests
{
    /// <summary>Scene checks for the Control Signals Phase 1-5 demo scenes (Phase 5 plan, scene table).</summary>
    public sealed class ControlSignalsSceneTests
    {
        private const string Root = "Assets/Scenes/ControlSignals/";

        private readonly struct Peak
        {
            public readonly double Time;
            public readonly float Strength, Magnitude;

            public Peak(double time, float strength, float magnitude)
            {
                Time = time;
                Strength = strength;
                Magnitude = magnitude;
            }
        }

        /// <summary>The peaks of the main channel of a scene's analysis that start from one time to another.</summary>
        private static Peak[] MainPeaks(string analysisPath, double from, double to)
        {
            Xas2File file = XasFixtureTests.Load(analysisPath);
            Xas2EventStreamInfo info = file.GetEvents("mix.peaks").Info;
            Assert.That(Xas2EventFilter.TryCreate(info, new[] { "main" }, null, null, out Xas2EventFilter filter, out string error), Is.True, error);
            Xas2EventView view = file.GetView("mix.peaks", filter);
            int strength = info.AttributeIndex("strength"), magnitude = info.AttributeIndex("magnitude");
            return Enumerable.Range(0, view.Count)
                .Select(index => new Peak(view.Start(index), view.Attribute(index, strength), view.Attribute(index, magnitude)))
                .Where(peak => peak.Time >= from && peak.Time <= to)
                .ToArray();
        }

        // ---- Phase 1 ------------------------------------------------------------------

        [Test]
        public void Phase1_EachPeakFiresOneImpulseAndReverseFiresNone()
        {
            using var scene = new ControlSignalsSceneDriver(Root + "Phase1/XasProceduralMesh.unity");
            const string impulse = "procgeo.impulse.trigger";
            int fired = scene.OutputEvents(impulse);
            var firedAt = new List<string>();
            if (fired > 0)
                firedAt.Add($"0.000 x{fired}");
            var stiffness = new List<float>();

            // End between events: an event exactly on the last frame may land one
            // frame later through clip-time rounding (its sub-frame offset keeps the timing).
            scene.PlayTo(1.45, time =>
            {
                int count = scene.OutputEvents(impulse);
                fired += count;
                if (count > 0)
                    firedAt.Add($"{time:0.000} x{count}");
                stiffness.Add(scene.Float("procgeo.simulation.stiffness"));
            });

            Peak[] peaks = MainPeaks(XasFixtureTests.SyntheticPath, 0, 1.45);
            Assert.That(fired, Is.EqualTo(peaks.Length), () =>
                $"peaks at {string.Join(", ", peaks.Select(peak => peak.Time.ToString("0.000")))}; fired at {string.Join(", ", firedAt)}");
            Assert.That(stiffness.Max() - stiffness.Min(), Is.GreaterThan(1f), "stiffness follows the lows");

            int reverse = 0;
            scene.PlayTo(0.5, _ => reverse += scene.OutputEvents(impulse));
            Assert.That(reverse, Is.Zero, "scrubbing backwards never fires impulses");
        }

        // ---- Phase 2 ------------------------------------------------------------------

        [Test]
        public void Phase2_OverlappingClipsBlendAndMutedTrackIsUnavailable()
        {
            using var scene = new ControlSignalsSceneDriver(Root + "Phase2/HybridTypedControls.unity");
            var timeline = (TimelineAsset)scene.Director.playableAsset;
            ControlCurveTrack track = timeline.GetOutputTracks().OfType<ControlCurveTrack>().Single();
            TimelineClip[] clips = track.GetClips().OrderBy(clip => clip.start).ToArray();
            const string radius = "manual.radius";

            float Local(TimelineClip clip, double time) =>
                ControlCurveClipUtility.GetCurve(clip, radius, 0).Evaluate((float)(time - clip.start));

            double before = clips[1].start * 0.5;
            scene.PlayTo(before);
            Assert.That(scene.Target.TryGetInputValue(radius, out float alone), Is.True);
            Assert.That(alone, Is.EqualTo(Local(clips[0], before)).Within(1e-3f));

            double overlap = (clips[1].start + clips[0].end) * 0.5;
            scene.PlayTo(overlap);
            scene.Target.TryGetInputValue(radius, out float blended);
            float a = Local(clips[0], overlap), b = Local(clips[1], overlap);
            Assert.That(blended, Is.InRange(Math.Min(a, b) + 1e-3f, Math.Max(a, b) - 1e-3f), "the overlap blends both clips");

            Vector2 position2 = scene.Output<Vector2>("hybrid.position2");
            Assert.That(position2.magnitude, Is.GreaterThan(0.1f));
            Color color = scene.Output<Color>("material.color");
            Assert.That(color.a, Is.EqualTo(1f).Within(1e-4f));

            track.muted = true;
            try
            {
                scene.Director.RebuildGraph();
                scene.Seek(overlap);
                scene.Seek(overlap + ControlSignalsSceneDriver.FrameTime);
                Assert.That(scene.InputAvailable(radius), Is.False, "a muted curve track leaves its inputs unavailable");
                Assert.That(scene.InputAvailable("xas:mix.rms"), Is.True);
            }
            finally
            {
                track.muted = false;
            }
        }

        // ---- Phase 3 ------------------------------------------------------------------

        [Test]
        public void Phase3_CubesFollowCurvesAndInspectorInputs()
        {
            using var scene = new ControlSignalsSceneDriver(Root + "Phase3/CurveCubeHeights.unity");
            var timeline = (TimelineAsset)scene.Director.playableAsset;
            TimelineClip[] clips = timeline.GetOutputTracks().OfType<ControlCurveTrack>().Single()
                .GetClips().OrderBy(clip => clip.start).ToArray();
            TimelineClip main = clips[0];

            float Height(float curveValue) => 0.2f + 3.8f * curveValue;
            float Curve(TimelineClip clip, string channel, double time) =>
                ControlCurveClipUtility.GetCurve(clip, channel, 0).Evaluate((float)(time - clip.start));

            scene.PlayTo(1.0);
            foreach (string channel in new[] { "cube.a", "cube.b", "cube.c", "cube.d" })
                Assert.That(scene.Float("height." + channel.Substring(5)),
                    Is.EqualTo(Height(Curve(main, channel, 1.0))).Within(1e-3f), channel);

            scene.PlayTo(7.0);
            Assert.That(scene.Float("height.c"), Is.EqualTo(Height(Curve(main, "cube.c", 7.0))).Within(1e-3f),
                "a channel only one overlapping clip writes is not attenuated");
            float a = scene.Float("height.a");
            Assert.That(a, Is.InRange(Height(Curve(main, "cube.a", 7.0)) + 1e-3f, Height(1f) - 1e-3f), "cube.a blends with the accent clip");

            var inputs = scene.Find<ControlInputs>();
            float rest = scene.Float("height.e");
            Assert.That(rest, Is.EqualTo(Height(0.5f)).Within(0.05f), "the Inspector value drives the fifth cube");
            inputs.Set(inputs.Resolve("cube.e"), 1f);
            scene.PlayTo(8.0);
            Assert.That(scene.Float("height.e"), Is.EqualTo(Height(1f)).Within(0.05f));
            inputs.Set(inputs.Resolve("cube.e"), 0.5f);
        }

        // ---- Phase 4 ------------------------------------------------------------------

        [Test]
        public void Phase4_EnvelopesMatchReferenceCurves()
        {
            using var scene = new ControlSignalsSceneDriver(Root + "Phase4/PulseEnvelopeCube.unity");
            var shape = AssetDatabase.LoadAssetAtPath<PulseEnvelopeShape>(Root + "Phase4/PulseEnvelopeShape.asset");
            Peak[] peaks = MainPeaks(XasFixtureTests.PulsePath, 0, 8);
            Assert.That(peaks.Length, Is.EqualTo(12));

            float Reference(double time, bool add, bool magnitude)
            {
                float value = 0f;
                foreach (Peak peak in peaks)
                {
                    double elapsed = time - peak.Time;
                    if (elapsed < 0 || elapsed >= 0.8)
                        continue;
                    float voice = shape.Curve.Evaluate((float)(elapsed / 0.8)) * (magnitude ? peak.Magnitude : peak.Strength);
                    value = add ? value + voice : Mathf.Max(value, voice);
                }
                return 0.1f + 3.5f * value;
            }

            double[] times = { 0.05, 0.6, 2.6, 2.8, 3.5, 3.7, 5.2, 7.3 };
            var errors = new List<string>();
            int next = 0;
            scene.PlayTo(7.5, time =>
            {
                if (next >= times.Length || Math.Abs(time - times[next]) > 1e-6)
                    return;
                void Check(string output, bool add, bool magnitude)
                {
                    float expected = Reference(time, add, magnitude), actual = scene.Float(output);
                    if (Math.Abs(expected - actual) > 0.08f)
                        errors.Add($"{output} at {time:0.00}: expected {expected:0.000}, was {actual:0.000}");
                }
                Check("height.max", false, false);
                Check("height.add", true, false);
                Check("height.magnitude", false, true);
                next++;
            });
            Assert.That(next, Is.EqualTo(times.Length), "every check time is a frame time");
            Assert.That(errors, Is.Empty, () => string.Join("\n", errors));
            Assert.That(Reference(3.7, true, false), Is.GreaterThan(Reference(3.7, false, false) + 0.2f), "the fixture overlaps pulses");
        }

        [Test]
        public void Phase4_RmsThresholdCrossingTriggersEnvelope()
        {
            using var scene = new ControlSignalsSceneDriver(Root + "Phase4/PulseEnvelopeCube.unity");

            scene.PlayTo(3.9);
            Assert.That(scene.Float("height.threshold"), Is.EqualTo(0.1f).Within(0.02f), "idle before the rising crossing at t = 4");
            scene.PlayTo(4.4);
            Assert.That(scene.Float("height.threshold"), Is.EqualTo(0.1f + 3.5f * 0.6f).Within(0.1f), "sustaining after the crossing");
        }

        // ---- Phase 5 ------------------------------------------------------------------

        private const string ShowcasePath = Root + "Phase5/TypedEventsShowcase.unity";

        [Test]
        public void Phase5_ShowcaseConversionsAndDispatch()
        {
            using var scene = new ControlSignalsSceneDriver(ShowcasePath);
            var dispatchPeaks = new float[4];
            var colors = new HashSet<Color>();
            var blinks = new HashSet<float>();

            scene.PlayTo(7.5, _ =>
            {
                for (int index = 0; index < 4; index++)
                    dispatchPeaks[index] = Math.Max(dispatchPeaks[index], scene.Float($"showcase.height.{index}"));
                colors.Add(scene.Output<Color>("showcase.color"));
                blinks.Add((float)Math.Round(scene.Float("showcase.blink"), 3));
            });

            Assert.That(dispatchPeaks, Has.All.GreaterThan(1f), "round-robin dispatch reaches all four envelopes");
            Assert.That(colors.Count, Is.GreaterThanOrEqualTo(3), "RMS crossings step through the palette");
            Assert.That(blinks, Is.EquivalentTo(new[] { 0.4f, 1f }), "the clock toggles the scale");

            scene.Seek(4.0);
            Quaternion rotation = scene.Output<Quaternion>("showcase.rotation");
            float norm = Mathf.Sqrt(rotation.x * rotation.x + rotation.y * rotation.y + rotation.z * rotation.z + rotation.w * rotation.w);
            Assert.That(norm, Is.EqualTo(1f).Within(1e-3f), "blended rotation stays normalised");
        }

        [Test]
        public void Phase5_Vector3EventNudgesPosition()
        {
            Vector3 PositionAfter(bool nudge)
            {
                using var scene = new ControlSignalsSceneDriver(ShowcasePath);
                scene.PlayTo(2.0);
                if (nudge)
                    scene.Find<ControlInputs>().TriggerEntry(0);
                scene.PlayTo(3.9);
                return scene.Output<Vector3>("showcase.position");
            }

            Vector3 delta = PositionAfter(true) - PositionAfter(false);

            Assert.That(delta.x, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(delta.y, Is.EqualTo(1.5f).Within(1e-2f));
        }
    }
}
