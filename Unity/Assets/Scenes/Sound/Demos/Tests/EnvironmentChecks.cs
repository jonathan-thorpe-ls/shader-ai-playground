// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.13, M16: the environments' test helper).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.PlayTests;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.UIElements;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Demos.Tests
{
    /// <summary>
    /// The checks every environment's scene test makes (phase 5 plan §5.13): every emitter reports
    /// audio blocks and keeps reporting; no event arrives late or is dropped; one emitter of each
    /// instrument, restarted to capture and record, sounds live exactly as the offline render of
    /// the events it was sent, on both channels. The scene's own cost is measured in the Windows
    /// player (M20), not here.
    /// </summary>
    public static class EnvironmentChecks
    {
        /// <summary>
        /// The buttons of a laid-out document whose text is wider than the room inside them (M16:
        /// the layout checks measure a target's box, not its words, and a 34-unit Scenes button
        /// passed them with its word cut off).
        /// </summary>
        public static List<string> TextOverflows(UnityEngine.UIElements.VisualElement root)
        {
            var problems = new List<string>();
            root.Query<UnityEngine.UIElements.Button>().ForEach(b =>
            {
                if (string.IsNullOrEmpty(b.text) || b.resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.None || b.worldBound.width <= 0f) return;
                Vector2 text = b.MeasureTextSize(b.text, 0f, UnityEngine.UIElements.VisualElement.MeasureMode.Undefined, 0f, UnityEngine.UIElements.VisualElement.MeasureMode.Undefined);
                float room = b.contentRect.width;
                if (text.x > room + 0.5f) problems.Add(Inv($"text \"{b.text}\" {text.x:F1} units in a button {room:F1} wide ({b.name})"));
            });
            return problems;
        }

        /// <summary>Every emitter's generator reports blocks within five seconds, and still does a quarter of a second later.</summary>
        public static IEnumerator EmittersReportBlocks(IReadOnlyList<SoundEmitter> emitters, string scene)
        {
            Assert.That(emitters, Is.Not.Empty, scene + " has no emitter");
            Assert.That(emitters.All(e => e != null && e.generator != null), Is.True, scene + ": an emitter has no generator");
            // These checks are about the scene's sound, not the margin (phase 7, M3).
            LiveSynth.LongestFrameMs = 0f;
            foreach (SoundEmitter e in emitters) LiveSynth.WideMargin(e.generator);
            float start = Time.realtimeSinceStartup;
            while (emitters.Any(e => e.generator.LatestReport.blockCounter <= 0) && Time.realtimeSinceStartup - start < 5f) yield return null;
            long[] first = emitters.Select(e => e.generator.LatestReport.blockCounter).ToArray();
            for (int i = 0; i < first.Length; i++)
                Assert.That(first[i], Is.GreaterThan(0), scene + ": " + emitters[i].name + " reported no block in 5 s");
            yield return LiveSynth.WaitRealtime(0.25f);
            for (int i = 0; i < first.Length; i++)
                Assert.That(emitters[i].generator.LatestReport.blockCounter, Is.GreaterThan(first[i]), scene + ": " + emitters[i].name + " stopped reporting blocks");
        }

        /// <summary>No emitter's instance has had an event late or dropped, or a non-finite sample.</summary>
        public static void NothingLateOrNonFinite(IReadOnlyList<SoundEmitter> emitters, string scene)
        {
            foreach (SoundEmitter e in emitters)
            {
                SynthReport r = e.generator.LatestReport;
                Assert.That(r.eventsLate, Is.EqualTo(0), scene + ": " + e.name + Inv($" had events late; longest frame {LiveSynth.LongestFrameMs:F0} ms"));
                Assert.That(r.eventsDropped, Is.EqualTo(0), scene + ": " + e.name + " dropped events");
                Assert.That(r.nonFiniteResets, Is.EqualTo(0), scene + ": " + e.name + " had a non-finite sample");
            }
            // The reverb the scene shares (phase 8, M17): every emitter in it, and nothing late there either.
            foreach (SoundBus bus in UnityEngine.Object.FindObjectsByType<SoundBus>())
            {
                SynthReport r = bus.LatestReport;
                Assert.That(r.eventsLate + r.eventsDropped + r.nonFiniteResets, Is.EqualTo(0), scene + ": the bus had an event late or dropped, or a non-finite sample");
                foreach (SoundEmitter e in emitters)
                    if (e.Send != null) Assert.That(e.Send.Sending, Is.True, scene + ": " + e.name + " does not reach the bus");
            }
        }

        /// <summary>The first emitter of each instrument (subtractive synth, wavetable instrument, resonator), in the list's order.</summary>
        public static List<SoundEmitter> OnePerInstrument(IReadOnlyList<SoundEmitter> emitters)
        {
            var chosen = new List<SoundEmitter>();
            var kinds = new HashSet<Type>();
            foreach (SoundEmitter e in emitters)
                if (e != null && e.generator != null && kinds.Add(e.generator.GetType())) chosen.Add(e);
            return chosen;
        }

        /// <summary>
        /// Gives each generator a new instance that captures <paramref name="seconds"/> (and a
        /// little more) and records the events it is sent: the scene's scripts are disabled first
        /// (they end their notes), the sources restarted, and the scripts enabled again once every
        /// new instance has a stream frame, so the recorded events start from the new instances'
        /// start. Twice the usual margin, as phase 4's live tests: the test is about equality.
        /// </summary>
        public static IEnumerator StartCapture(IReadOnlyList<SynthGeneratorBase> generators, IReadOnlyList<Behaviour> sceneScripts, float seconds)
        {
            foreach (Behaviour b in sceneScripts) if (b != null) b.enabled = false;
            yield return null;
            foreach (SynthGeneratorBase g in generators)
            {
                g.captureFrames = (int)(48000 * (seconds + 1f));
                g.captureMargins = 16384;
                g.recordEvents = true;
                LiveSynth.WideMargin(g);
                g.Source.Stop();
                g.Source.Play();
            }
            // The old instances' stream frames must not be taken for the new ones'.
            yield return null;
            yield return null;
            float start = Time.realtimeSinceStartup;
            while (generators.Any(g => g.StreamFrame < 0) && Time.realtimeSinceStartup - start < 5f) yield return null;
            foreach (SynthGeneratorBase g in generators)
                Assert.That(g.StreamFrame, Is.GreaterThanOrEqualTo(0), g.name + ": the new instance did not start");
            foreach (Behaviour b in sceneScripts) if (b != null) b.enabled = true;
        }

        /// <summary>The recorded events rendered offline with the generator's own offline renderer.</summary>
        public static (float[] left, float[] right) RenderOffline(SynthGeneratorBase generator, List<SynthEvent> events, int frames, int sampleRate)
        {
            switch (generator)
            {
                case SubtractiveSynthGenerator s: return SynthHostTests.RenderOfflineStereo(s, events, frames, sampleRate);
                case WavetableSynthGenerator w: return WavetableHostTests.RenderOffline(w, events, frames, sampleRate);
                case ResonatorGenerator r: return ResonatorHostTests.RenderOffline(r, events, frames, sampleRate);
                default: throw new ArgumentException("no offline renderer for " + generator.GetType().Name);
            }
        }

        /// <summary>
        /// The generator's capture equals the offline render of the events it recorded, on both
        /// channels; at least <paramref name="minSeconds"/> captured; nothing late, dropped or
        /// refused; not silent. Turns recording off. Returns a line for the log.
        /// </summary>
        public static string AssertLiveEqualsOffline(SynthGeneratorBase generator, string what, float minSeconds)
        {
            Assert.That(generator.TryQuery(out SynthQuery query), Is.True, what + ": no generator instance");
            var (liveLeft, liveRight) = LiveSynth.ReadStereo(query);
            var events = generator.RecordedEvents.Where(e => e.time < liveLeft.Length).ToList();
            generator.recordEvents = false;
            long late = query.latest.eventsLate, dropped = query.latest.eventsDropped;
            SynthRingCounters ring = generator.ReadRingCounters(SynthDirectLink.MainRing);
            long refused = ring.full + ring.noInstance + query.pipeRefusals;
            int sampleRate = query.sampleRate;
            var (left, right) = RenderOffline(generator, events, liveLeft.Length, sampleRate);
            int firstLeft = FirstDifference(liveLeft, left), firstRight = FirstDifference(liveRight, right);
            double rms = Sonosthesia.Sound.Tests.SignalAnalysis.Rms(liveLeft);
            string line = Inv($"{what} ({generator.GetType().Name}) live against offline: {liveLeft.Length} frames ({liveLeft.Length / (double)sampleRate:F2} s), {events.Count} events; late {late}, dropped {dropped}, refused {refused}; first difference left {firstLeft}, right {firstRight}; RMS left {rms:F4}");
            Debug.Log("P5 environment check: " + line);
            Assert.That(liveLeft.Length, Is.GreaterThanOrEqualTo((int)(sampleRate * minSeconds)), what + ": less than " + minSeconds + " s captured");
            Assert.That(late, Is.EqualTo(0), what + ": late");
            Assert.That(dropped, Is.EqualTo(0), what + ": dropped");
            Assert.That(refused, Is.EqualTo(0), what + ": refused");
            Assert.That(rms, Is.GreaterThan(1e-4), what + ": silent");
            Assert.That(firstLeft, Is.EqualTo(-1), what + $": left differs from offline from frame {firstLeft}");
            Assert.That(firstRight, Is.EqualTo(-1), what + $": right differs from offline from frame {firstRight}");
            return line;
        }

        /// <summary>
        /// The whole check of plan §5.13 on a running scene: every emitter reports blocks; one
        /// emitter of each instrument restarted to capture (the scene's scripts disabled and enabled
        /// round it); <paramref name="seconds"/> of the scene; each capture equal to its offline
        /// render; nothing late or non-finite on any emitter.
        /// </summary>
        public static IEnumerator SceneSoundsAsOffline(IReadOnlyList<SoundEmitter> emitters, IReadOnlyList<Behaviour> sceneScripts, string scene, float seconds = 10f)
        {
            yield return EmittersReportBlocks(emitters, scene);
            List<SoundEmitter> chosen = OnePerInstrument(emitters);
            yield return StartCapture(chosen.Select(e => e.generator).ToList(), sceneScripts, seconds);
            yield return LiveSynth.WaitRealtime(seconds);
            foreach (SoundEmitter e in chosen) AssertLiveEqualsOffline(e.generator, scene + " " + e.name, seconds - 1f);
            NothingLateOrNonFinite(emitters, scene);
        }
    }
}
