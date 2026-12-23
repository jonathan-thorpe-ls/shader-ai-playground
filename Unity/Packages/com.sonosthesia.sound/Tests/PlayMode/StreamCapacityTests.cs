// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.1, M1).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// How many per-voice events a frame the path to the audio thread carries (phase 4 plan §5.1,
    /// M1): eight notes held, N events sent from a component's <c>Update</c> every frame, on the
    /// default path. Refusals by the ring, drops by the engine's queue, late events, the smallest
    /// arrival margin, the main-thread time of the sends and the audio block's p99, per N.
    /// Required: 64 a frame with no refusal, no drop and no late event.
    /// </summary>
    public class StreamCapacityTests
    {
        /// <summary>Sends <see cref="perFrame"/> per-voice events every frame to the held notes, timing the sends.</summary>
        public sealed class CapacitySender : MonoBehaviour
        {
            public SubtractiveSynthGenerator synth;
            public int[] voices;
            public int perFrame;
            /// <summary>Sends one event: voice identifier, index of the event in the frame, value. Defaults to a note expression.</summary>
            public Action<SubtractiveSynthGenerator, int, int, float> send =
                (s, id, i, v) => s.SetNoteExpression(id, (i & 1) == 0 ? NoteExpression.X : NoteExpression.Y, v);
            public readonly List<double> sendMicroseconds = new List<double>(4096);
            readonly Stopwatch _watch = new Stopwatch();
            int _frame;

            void Update()
            {
                if (perFrame <= 0 || voices == null) return;
                float v = Mathf.Sin(_frame++ * 0.1f);
                _watch.Restart();
                for (int i = 0; i < perFrame; i++) send(synth, voices[i % voices.Length], i / voices.Length, v);
                _watch.Stop();
                sendMicroseconds.Add(_watch.Elapsed.TotalMilliseconds * 1000.0);
            }
        }

        public struct Level
        {
            public int perFrame;
            public int frames;
            public long refused, dropped, late, events;
            public long marginMin;
            public double sendMedianUs, sendMaxUs, blockP99Us, blockMaxUs;

            public override string ToString() => FormattableString.Invariant(
                $"{perFrame} a frame: {frames} frames, {events} events, refused {refused}, dropped {dropped}, late {late}, smallest margin {marginMin} frames, sends median {sendMedianUs:F0} us max {sendMaxUs:F0} us a frame, block p99 {blockP99Us:F0} us max {blockMaxUs:F0} us");
        }

        /// <summary>Runs each level for <paramref name="seconds"/>; <paramref name="configure"/> swaps the send. Call in Play Mode (the test enters it itself).</summary>
        public static IEnumerator Run(int[] levels, float seconds, List<Level> results, Action<CapacitySender> configure = null)
        {
            Application.targetFrameRate = 60;
            var (listener, synth, _) = LiveSynth.Create(false, s =>
            {
                s.captureMargins = 400000;
                s.captureBlocks = 40000;
                s.initialPatch.Set(SubtractiveParam.MasterGainDb, -30f);
            });
            yield return LiveSynth.WaitRealtime(1f);
            var voices = new int[8];
            for (int k = 0; k < 8; k++) voices[k] = synth.NoteOn(48 + 3 * k, 0.6f);
            yield return LiveSynth.WaitRealtime(0.5f);
            var sender = synth.gameObject.AddComponent<CapacitySender>();
            sender.synth = synth;
            sender.voices = voices;
            configure?.Invoke(sender);
            foreach (int n in levels)
            {
                synth.TryQuery(out SynthQuery before);
                SynthRingCounters ringBefore = synth.ReadRingCounters(SynthDirectLink.MainRing);
                int marginsBefore = MarginsWritten(before), blocksBefore = BlocksWritten(before);
                sender.sendMicroseconds.Clear();
                sender.perFrame = n;
                yield return LiveSynth.WaitRealtime(seconds);
                sender.perFrame = 0;
                yield return LiveSynth.WaitRealtime(0.3f);
                synth.TryQuery(out SynthQuery after);
                SynthRingCounters ringAfter = synth.ReadRingCounters(SynthDirectLink.MainRing);
                long[] margins = LiveSynth.ReadMargins(after);
                SynthBlockRecord[] blocks = LiveSynth.ReadBlocks(after);
                var m = margins.Skip(marginsBefore).ToArray();
                var durations = blocks.Skip(blocksBefore).Select(b => LiveSynth.TicksToMicroseconds(b.endTicks - b.startTicks)).ToList();
                var sends = sender.sendMicroseconds.ToList();
                results.Add(new Level
                {
                    perFrame = n,
                    frames = sends.Count,
                    events = m.Length,
                    refused = ringAfter.full - ringBefore.full + ringAfter.noInstance - ringBefore.noInstance + after.pipeRefusals - before.pipeRefusals,
                    dropped = after.latest.eventsDropped - before.latest.eventsDropped,
                    late = after.latest.eventsLate - before.latest.eventsLate,
                    marginMin = m.Length > 0 ? m.Min() : 0,
                    sendMedianUs = sends.Count > 0 ? LiveSynth.Percentile(sends, 50) : 0,
                    sendMaxUs = sends.Count > 0 ? sends.Max() : 0,
                    blockP99Us = durations.Count > 0 ? LiveSynth.Percentile(durations, 99) : 0,
                    blockMaxUs = durations.Count > 0 ? durations.Max() : 0,
                });
                Debug.Log("P4 capacity: " + results[results.Count - 1] + Inv($" (path {synth.inputPath})"));
            }
            LiveSynth.Destroy(listener, synth);
            yield return null;
        }

        static unsafe int MarginsWritten(in SynthQuery q) => q.capture != null ? System.Threading.Volatile.Read(ref q.capture->marginsWritten) : 0;
        static unsafe int BlocksWritten(in SynthQuery q) => q.capture != null ? System.Threading.Volatile.Read(ref q.capture->blocksWritten) : 0;

        /// <summary>The plan's sweep: 16 to 256 a frame for 10 s each. About a minute.</summary>
        [UnityTest, Explicit, Category("SoundPerformance"), Timeout(600000)]
        public IEnumerator Sweep()
        {
            var results = new List<Level>();
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            yield return Run(new[] { 16, 32, 64, 128, 256 }, 10f, results);
            yield return new ExitPlayMode();
            Level at64 = results.First(r => r.perFrame == 64);
            Assert.That(at64.refused + at64.dropped + at64.late, Is.EqualTo(0), at64.ToString());
        }

        /// <summary>The requirement: 64 per-voice events a frame for 5 s, no refusal, no drop, no late event.</summary>
        [UnityTest, Category("SoundLive"), Timeout(300000)] // Phase 4, M1
        public IEnumerator SixtyFourAFrame()
        {
            var results = new List<Level>();
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            yield return Run(new[] { 64 }, 5f, results);
            yield return new ExitPlayMode();
            Level r = results[0];
            Assert.That(r.events, Is.GreaterThan(64 * 200), r.ToString());
            Assert.That(r.refused, Is.EqualTo(0), r.ToString());
            Assert.That(r.dropped, Is.EqualTo(0), r.ToString());
            Assert.That(r.late, Is.EqualTo(0), r.ToString());
        }

        /// <summary>
        /// The same through the generator's streams (phase 4, M4): 64 <c>StreamVoiceParameter</c>
        /// calls a frame, eight notes by the ten destinations, sharing one <c>StreamFrame</c>.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(300000)] // Phase 4, M4
        public IEnumerator SixtyFourStreamsAFrame()
        {
            var results = new List<Level>();
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            yield return Run(new[] { 64 }, 5f, results, sender => sender.send =
                (s, id, i, v) => s.StreamVoiceParameter(id, (ModDestination)(1 + i % SubtractiveVoice.OffsetCount), 0.2f * v));
            yield return new ExitPlayMode();
            Level r = results[0];
            Debug.Log("P4 capacity through streams: " + r);
            Assert.That(r.events, Is.GreaterThan(64 * 200), r.ToString());
            Assert.That(r.refused, Is.EqualTo(0), r.ToString());
            Assert.That(r.dropped, Is.EqualTo(0), r.ToString());
            Assert.That(r.late, Is.EqualTo(0), r.ToString());
        }
    }
}
