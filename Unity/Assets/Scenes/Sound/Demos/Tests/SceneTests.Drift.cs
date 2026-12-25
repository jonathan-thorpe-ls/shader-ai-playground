// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.14, M17: the Drift environment's checks).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.PlayTests;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.Demos.Tests
{
    public partial class SceneTests
    {
        /// <summary>
        /// The mix as the listener hears it, from <c>OnAudioFilterRead</c> on the listener's object,
        /// into buffers made before recording starts (phase 5 plan §5.14, M17: the descriptors of the
        /// scene's mix).
        /// </summary>
        public sealed class MixTap : MonoBehaviour
        {
            public float[] left = new float[0], right = new float[0];
            volatile int _written;
            volatile bool _recording;
            double _firstTime;

            public int Written => _written;
            public bool Full => _written >= left.Length;

            public void Begin(int frames)
            {
                _recording = false;
                left = new float[frames];
                right = new float[frames];
                _written = 0;
                _recording = true;
            }

            void OnAudioFilterRead(float[] data, int channels)
            {
                if (!_recording || channels <= 0) return;
                int frames = data.Length / channels, w = _written;
                if (w == 0) _firstTime = AudioSettings.dspTime;
                int n = Math.Min(frames, left.Length - w);
                for (int i = 0; i < n; i++)
                {
                    left[w + i] = data[i * channels];
                    right[w + i] = channels > 1 ? data[i * channels + 1] : data[i * channels];
                }
                _written = w + n;
                if (_written >= left.Length) _recording = false;
            }

            /// <summary>
            /// Adds what the scene's bus gave over the same time (phase 8, M17). A bus is a root output:
            /// nothing on the listener hears it, so it records itself (<see cref="CaptureBuses"/>).
            /// </summary>
            public void AddBuses()
            {
                foreach (SoundBus bus in Object.FindObjectsByType<SoundBus>())
                {
                    long offset = BlockClockOffset(bus);
                    Assert.That(bus.TryQuery(out SynthQuery q), Is.True, "the bus has no instance");
                    var (l, r) = LiveSynth.ReadStereo(q);
                    long from = (long)Math.Round(_firstTime * AudioSettings.outputSampleRate) + offset - (long)LiveSynth.ReadBlocks(q)[0].dspTime;
                    Assert.That(from >= 0 && from + left.Length <= l.Length, Is.True, "the bus's recording does not hold the tap's");
                    for (int i = 0; i < left.Length; i++)
                    {
                        left[i] += l[from + i];
                        right[i] += r[from + i];
                    }
                }
            }
        }

        /// <summary>
        /// The frames from <c>AudioSettings.dspTime</c> to the time a block carries. They are two
        /// clocks: the same rate, and apart by a constant that differs from one Play to the next
        /// (4.85 s once; found at phase 8, M17). To a block, which is as finely as it can be read from here.
        /// </summary>
        static unsafe long BlockClockOffset(SynthHostBase host)
        {
            long least = long.MaxValue;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 25)
            {
                Assert.That(host.TryQuery(out SynthQuery q) && q.capture != null, Is.True, host.name + " records no blocks");
                int n = System.Threading.Volatile.Read(ref q.capture->blocksWritten);
                if (n == 0) continue;
                long now = (long)Math.Round(AudioSettings.dspTime * AudioSettings.outputSampleRate);
                least = Math.Min(least, (long)q.capture->blocks[n - 1].dspTime - now);
            }
            Assert.That(least, Is.Not.EqualTo(long.MaxValue), host.name + " rendered no block");
            return least;
        }

        /// <summary>Has the open scene's buses record themselves for the six windows of a mood measurement. The scene is not saved.</summary>
        static void CaptureBuses()
        {
            foreach (SoundBus bus in Object.FindObjectsByType<SoundBus>())
            {
                bus.captureFrames = 48000 * 330;
                bus.captureBlocks = 100000;
            }
        }

        static Drift FindDrift()
        {
            var drift = Object.FindAnyObjectByType<Drift>();
            Assert.That(drift, Is.Not.Null, "no Drift");
            Assert.That(drift.director, Is.Not.Null, "Drift has no director");
            return drift;
        }

        static bool StruckAt(ChimeRod rod, long frame)
        {
            int held = Math.Min(rod.Flashes, ChimeRod.StruckHeld);
            for (int back = 0; back < held; back++)
                if (rod.StruckFrame(back) == frame) return true;
            return false;
        }

        static ResonatorGenerator Resonator(ChimeRod rod) => rod.emitter != null ? rod.emitter.generator as ResonatorGenerator : null;

        static IEnumerator CheckDrift()
        {
            Drift drift = FindDrift();
            List<SoundEmitter> emitters = drift.director.emitters;
            Assert.That(emitters.Count(e => e.generator is WavetableSynthGenerator), Is.EqualTo(5), "five lanterns");
            Assert.That(emitters.Count(e => e.generator is ResonatorGenerator), Is.EqualTo(6), "six rods");
            Assert.That(drift.director.Problems, Is.Empty, "the moods' problems");

            // The kit's checks (§5.13). A rod sounds only when struck: the one captured is pressed.
            yield return EnvironmentChecks.EmittersReportBlocks(emitters, "Drift");
            List<SoundEmitter> chosen = EnvironmentChecks.OnePerInstrument(emitters);
            yield return EnvironmentChecks.StartCapture(chosen.Select(e => e.generator).ToList(), new Behaviour[] { drift }, 10f);
            yield return LiveSynth.WaitRealtime(2f);
            ChimeRod pressed = drift.rods.First(r => chosen.Contains(r.emitter));
            Assert.That(drift.PressRod(pressed, 0.6f), Is.True, "the captured rod could not be pressed");
            yield return LiveSynth.WaitRealtime(8f);
            foreach (SoundEmitter e in chosen) EnvironmentChecks.AssertLiveEqualsOffline(e.generator, "Drift " + e.name, 9f);
            EnvironmentChecks.NothingLateOrNonFinite(emitters, "Drift");

            // A lantern's Position offset is the mapping of its height, every frame.
            int readings = 0, mismatches = 0;
            float lowest = float.PositiveInfinity, highest = float.NegativeInfinity, worst = 0f;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 4f)
            {
                yield return null;
                foreach (DriftLantern l in drift.lanterns)
                {
                    if (l.VoiceId <= 0 || !l.Synth.TryGetVoiceOffset(l.VoiceId, WavetableDestination.Position, out float offset)) continue;
                    float expected = drift.mapping.Position(l.Height);
                    readings++;
                    worst = Mathf.Max(worst, Mathf.Abs(offset - expected));
                    if (offset != expected) mismatches++;
                    lowest = Mathf.Min(lowest, l.Height);
                    highest = Mathf.Max(highest, l.Height);
                }
            }
            Debug.Log(Inv($"P5M17 Drift position: {readings} readings, heights {lowest:F3} to {highest:F3} m, offsets {drift.mapping.Position(lowest):F3} to {drift.mapping.Position(highest):F3}, {mismatches} differ (worst {worst:E1})"));
            Assert.That(readings, Is.GreaterThan(100), "too few readings of the lanterns' offsets");
            Assert.That(mismatches, Is.EqualTo(0), "a lantern's Position offset differs from the mapping of its height");
            Assert.That(highest - lowest, Is.GreaterThan(0.05f), "the lanterns barely moved on the swell");

            // Two strikes stamped with steps of the next frame land the steps' spacing apart.
            ChimeRod timed = drift.rods[1];
            ResonatorGenerator target = Resonator(timed);
            double now = Time.timeAsDouble;
            int sentBefore = (int)drift.Strikes.Sent;
            drift.Strikes.AddAt(target, timed.index, 0.5f, 0.3f, 0f, now + 0.002);
            drift.Strikes.AddAt(target, timed.index, 0.5f, 0.3f, 0f, now + 0.008);
            yield return null;
            Assert.That(drift.Strikes.Sent - sentBefore, Is.EqualTo(2), "the two stamped strikes were not sent");
            StepStrikes.Record second = drift.Strikes.Latest(0), first = drift.Strikes.Latest(1);
            yield return LiveSynth.WaitRealtime(0.5f);
            double expectedSpacing = 0.006 * target.SampleRate;
            Debug.Log(Inv($"P5M17 Drift stamped strikes: offsets {first.offset * 1000:F2} and {second.offset * 1000:F2} ms, frames {first.frame} and {second.frame} ({second.frame - first.frame} apart, {expectedSpacing:F1} expected); struck {StruckAt(timed, first.frame)} {StruckAt(timed, second.frame)}"));
            Assert.That((double)(second.frame - first.frame), Is.EqualTo(expectedSpacing).Within(1.0), "the strikes are not the steps' spacing apart");
            Assert.That(StruckAt(timed, first.frame) && StruckAt(timed, second.frame), Is.True, "the engine did not strike at the frames sent");

            // A minute at energy 0.8: the wind strikes the chime, each strike at the frame of its step.
            // (At 0.5 it strikes two or three times a minute, and once none: too few to test on.)
            drift.director.energy = 0.8f;
            long naturalBefore = drift.Strikes.Sent, droppedBefore = drift.Strikes.Dropped;
            yield return LiveSynth.WaitRealtime(60f);
            long natural = drift.Strikes.Sent - naturalBefore;
            yield return LiveSynth.WaitRealtime(0.5f);
            // Those sent during the wait may not have sounded yet: only the minute's are checked.
            int since = (int)(drift.Strikes.Sent - naturalBefore - natural);
            int checkedStrikes = 0, missed = 0, outside = 0;
            double maxOffset = 0;
            for (int back = since; back < Math.Min(since + natural, StepStrikes.RecordCount); back++)
            {
                StepStrikes.Record r = drift.Strikes.Latest(back);
                if (r.frame < 0) continue;
                checkedStrikes++;
                maxOffset = Math.Max(maxOffset, r.offset);
                if (r.offset <= 0 || r.offset > Time.maximumDeltaTime) outside++;
                if (!StruckAt(drift.rods[r.source], r.frame)) missed++;
            }
            string perRod = string.Join(" ", drift.rods.Select(r => r.Impacts.ToString()));
            Debug.Log(Inv($"P5M17 Drift minute at energy 0.8: {natural} strikes sent, {drift.Strikes.Dropped - droppedBefore} dropped, impacts per rod {perRod}; {checkedStrikes} checked, {missed} not struck at their frame, {outside} offsets outside the frame (largest {maxOffset * 1000:F1} ms)"));
            Assert.That(natural, Is.GreaterThanOrEqualTo(1), "the chime was not struck in a minute at energy 0.8");
            Assert.That(drift.Strikes.Dropped - droppedBefore, Is.EqualTo(0), "strikes dropped");
            Assert.That(missed, Is.EqualTo(0), "a strike was not struck at the frame sent");
            Assert.That(outside, Is.EqualTo(0), "a strike's offset is outside its frame");
            EnvironmentChecks.NothingLateOrNonFinite(emitters, "Drift");
        }

        /// <summary>
        /// Phase 5, M17: <c>Drift</c> plays: the kit's checks (every emitter reports; one lantern and
        /// one rod sound live as offline), a lantern's Position offset is the mapping of its height,
        /// strikes land at their physics steps, and the wind strikes the chime at energy 0.8.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(300000)] // Phase 5, M17
        public IEnumerator DriftWorks()
        {
            Open("Drift");
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            yield return Check(CheckDrift);
            yield return new ExitPlayMode();
            Close("Drift");
        }

        /// <summary>
        /// The band of <c>Drift</c>'s mix (phase 7, D8). The Calm band was made for one patch on one
        /// phrase; eleven emitters together are brighter and rougher, and the owner is satisfied with
        /// how the scene sounds.
        /// </summary>
        const double DriftMaxCentroidHz = 3600, DriftMaxRoughness = 0.10;

        static IEnumerator MeasureDriftMoods()
        {
            Drift drift = FindDrift();
            var listener = Object.FindAnyObjectByType<AudioListener>();
            Assert.That(listener, Is.Not.Null, "no listener");
            MixTap tap = listener.gameObject.AddComponent<MixTap>();
            int sampleRate = AudioSettings.outputSampleRate;
            const float Seconds = 30f;
            var lines = new List<string>();
            var failures = new List<string>();
            for (int mood = 0; mood < drift.director.moods.Count; mood++)
            {
                foreach (float energy in new[] { 0f, 1f })
                {
                    drift.director.SetMood(mood);
                    drift.director.energy = energy;
                    // The ease, and every lantern's note replaced after the mood change (at most 8.5 s).
                    yield return LiveSynth.WaitRealtime(10f);
                    long strikesBefore = drift.Strikes.Sent;
                    tap.Begin((int)(sampleRate * Seconds));
                    float start = Time.realtimeSinceStartup;
                    while (!tap.Full && Time.realtimeSinceStartup - start < Seconds + 5f) yield return null;
                    Assert.That(tap.Full, Is.True, "the mix was not captured");
                    tap.AddBuses();
                    SoundDescription d = SoundDescriptors.Describe(tap.left, tap.right, null, sampleRate);
                    bool calm = d.roughness < FactoryPatchTests.CalmRoughness && d.centroidHz <= FactoryPatchTests.CalmMaxCentroidHz;
                    bool inBand = d.roughness <= DriftMaxRoughness && d.centroidHz <= DriftMaxCentroidHz;
                    string line = Inv($"{drift.director.Mood.name} at energy {energy:F0}: {d}; strikes {drift.Strikes.Sent - strikesBefore}; calm {calm}");
                    lines.Add(line);
                    Debug.Log("P5M17 Drift mix: " + line);
                    if (!inBand) failures.Add(line);
                    if (d.nonFinite > 0) failures.Add(line + " (non-finite)");
                }
            }
            Object.Destroy(tap);
            System.IO.Directory.CreateDirectory("Temp/P5M17");
            System.IO.File.WriteAllLines("Temp/P5M17/drift-descriptors.txt", lines);
            Assert.That(failures, Is.Empty, "outside the scene's band");
        }

        /// <summary>
        /// Phase 5, M17: thirty seconds of <c>Drift</c>'s mix in each mood at energy 0 and 1, described
        /// and held to the scene's own band. About four minutes; written to
        /// <c>Temp/P5M17/drift-descriptors.txt</c>.
        /// </summary>
        [UnityTest, Explicit, Category("SoundLong"), Timeout(600000)] // Phase 5, M17
        public IEnumerator DriftMoodsStayInTheirBand()
        {
            Open("Drift");
            CaptureBuses();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            yield return Check(MeasureDriftMoods);
            yield return new ExitPlayMode();
            Close("Drift");
        }
    }
}
