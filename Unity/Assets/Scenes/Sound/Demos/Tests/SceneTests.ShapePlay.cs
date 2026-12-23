// SPDX-License-Identifier: MIT
// Origin: written for this project (sound phase 6 plan D11, M8: the ShapePlay scene's checks).

using System.Collections;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.PlayTests;
using Sonosthesia.Sound.UI;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.Demos.Tests
{
    public partial class SceneTests
    {
        [Test] // Phase 6, M8
        public void ShapePlayMappings()
        {
            Assert.That(ShapePlayMapping.Attack(0f), Is.EqualTo(-3f), "the top of a key: short");
            Assert.That(ShapePlayMapping.Attack(1f), Is.EqualTo(3f), "its foot: long");
            Assert.That(ShapePlayMapping.Attack(0.5f), Is.EqualTo(0f), "the middle: the patch's");
            Assert.That(ShapePlayMapping.Release(0f), Is.EqualTo(1f), "a still lift: long");
            Assert.That(ShapePlayMapping.Release(-8f), Is.EqualTo(-3f), "a fast lift, either way: short");
            Assert.That(ShapePlayMapping.SweepValue(StageFactor.Attack, 0), Is.EqualTo(-3f));
            Assert.That(ShapePlayMapping.SweepValue(StageFactor.Attack, 5), Is.EqualTo(0f).Within(1e-6f), "the sixth note is the patch's");
            Assert.That(ShapePlayMapping.SweepValue(StageFactor.ReleaseCurve, 10), Is.EqualTo(1f));
            Assert.That(ShapePlayMapping.SweepValue(StageFactor.Peak, 0), Is.EqualTo(-0.8f), "never silent");
            Assert.That(ShapePlayMapping.AtRelease(StageFactor.Release) && ShapePlayMapping.AtRelease(StageFactor.ReleaseCurve), Is.True);
            Assert.That(ShapePlayMapping.AtRelease(StageFactor.Decay), Is.False);
            // The stages as the engine cuts the factory envelope 4 (four points, sustain at point 2).
            Assert.That(ShapePlayMapping.StageOf(1, 2, -1, -1), Is.EqualTo(EnvelopeSegmentStage.Attack));
            Assert.That(ShapePlayMapping.StageOf(2, 2, -1, -1), Is.EqualTo(EnvelopeSegmentStage.Decay));
            Assert.That(ShapePlayMapping.StageOf(3, 2, -1, -1), Is.EqualTo(EnvelopeSegmentStage.Release));
            Assert.That(ShapePlayMapping.StageOf(2, -1, -1, -1), Is.EqualTo(EnvelopeSegmentStage.Decay), "a one-shot has no release");
        }

        [UnityTest, Category("SoundLive"), Timeout(180000)] // Phase 6, M8
        public IEnumerator ShapePlayWorks()
        {
            Open("ShapePlay");
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            yield return Check(CheckShapePlay);
            yield return new ExitPlayMode();
            Close("ShapePlay");
        }

        static IEnumerator CheckShapePlay()
        {
            var shapePlay = Object.FindAnyObjectByType<ShapePlay>();
            Assert.That(shapePlay, Is.Not.Null, "no ShapePlay");
            WavetableSynthGenerator synth = shapePlay.synth;
            Assert.That(synth, Is.Not.Null, "ShapePlay has no synth");
            VisualElement root = shapePlay.Root;
            Assert.That(root, Is.Not.Null, "no panel");
            Assert.That(root.Q<BreakpointEditor>("patchGraph"), Is.Not.Null, "no graph of the patch");
            var noteGraph = root.Q<BreakpointEditor>("noteGraph");
            Assert.That(noteGraph, Is.Not.Null, "no graph of the last note");
            Assert.That(root.Query(className: "shape-play__key").ToList().Count, Is.EqualTo(shapePlay.highestNote - shapePlay.lowestNote + 1), "the keys");

            // The patch is the scene's copy, with its route from velocity to envelope 4's attack.
            float[] values = synth.initialPatch.ResolveWavetable();
            bool routed = Enumerable.Range(0, WavetableParameters.Routes).Any(r =>
                (int)values[(int)WavetableParameters.RouteSource(r)] == (int)WavetableSource.Velocity &&
                (int)values[(int)WavetableParameters.RouteSource(r) + 2] == (int)WavetableParameters.StageDestination(3, StageFactor.Attack));
            Assert.That(routed, Is.True, "no route from velocity to the attack");

            // The sweep of the release (offsets sent with each note-off), live against offline.
            float seconds = ShapePlayMapping.SweepNotes * ShapePlayMapping.SweepPeriod + 2f;
            yield return EnvironmentChecks.StartCapture(new SynthGeneratorBase[] { synth }, new Behaviour[] { shapePlay }, seconds);
            shapePlay.sweepFactor = StageFactor.Release;
            Assert.That(shapePlay.StartSweep(), Is.True, "the sweep did not start");
            yield return LiveSynth.WaitRealtime(seconds);
            Assert.That(shapePlay.SweepSent, Is.EqualTo(ShapePlayMapping.SweepNotes), "notes of the sweep sent");
            Assert.That(shapePlay.Sweeping, Is.False);
            int releases = synth.RecordedEvents.Count(e => e.kind == SynthEventKind.VoiceParameter);
            Debug.Log("P6M8 ShapePlay: " + EnvironmentChecks.AssertLiveEqualsOffline(synth, "ShapePlay sweep of the release", seconds - 1f) +
                      Inv($"; {releases} release shapes sent"));
            Assert.That(releases, Is.EqualTo(ShapePlayMapping.SweepNotes), "one release shape per note");

            // The last note's graph: its release three octaves longer than the patch's.
            yield return null;
            yield return null;
            int count = (int)synth.GetParameterTarget(WavetableParameters.EnvelopeBase(3));
            float patchRelease = synth.GetParameterTarget(WavetableParameters.PointTime(3, count - 1));
            Assert.That(shapePlay.LastFactors[(int)StageFactor.Release], Is.EqualTo(3f));
            Assert.That(noteGraph.Model.TimeOf(count - 1), Is.EqualTo(patchRelease * 8f).Within(1e-4f), "the graph's release");
        }
    }
}
