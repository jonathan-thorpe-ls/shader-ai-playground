// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan M4: the first and third "Done when" criteria offline).

using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.Demos.Tests
{
    /// <summary>
    /// Six voices, each with pitch, cutoff, level and pan streamed every 800 frames from
    /// <see cref="VoiceSwarmTrajectory"/>, rendered offline (phase 4, M4); and notes stamped
    /// through <see cref="SubtractiveSynthGenerator.FrameAfter(long, double, int, int)"/>.
    /// </summary>
    public unsafe class VoiceSwarmOfflineTests
    {
        const int Sr = 48000;
        const int Frames = 4 * Sr;
        const int Interval = 800;

        static SynthEvent Set(P p, float v) => SynthEvent.SetParameter(0, p, v);

        /// <summary>The swarm's patch: a saw and a pulse through the state variable low-pass, flat envelope.</summary>
        public static List<SynthEvent> Patch() => new List<SynthEvent>
        {
            Set(P.AmpAttack, 0f), Set(P.AmpSustain, 1f), Set(P.AmpDecay, 0f), Set(P.AmpRelease, 0.3f),
            Set(P.Osc1Shape, (float)Dsp.OscillatorShape.Saw), Set(P.Osc2Shape, (float)Dsp.OscillatorShape.Pulse), Set(P.Osc2Level, 0.4f),
            Set(P.CutoffHz, 1500f), Set(P.Resonance, 0.3f), Set(P.MasterGainDb, -12f),
        };

        /// <summary>
        /// The swarm's events: each voice's note at frame 0, then its four offsets every
        /// <see cref="Interval"/> frames, with the ramps <see cref="SynthStreams"/> gives the
        /// generator (0 for the first, since each note starts at the same frame, then the interval).
        /// </summary>
        public static List<SynthEvent> Swarm(int frames, out List<int> ramps)
        {
            var events = Patch();
            var streams = new SynthStreams();
            ramps = new List<int>();
            for (int v = 0; v < VoiceSwarmTrajectory.Voices; v++)
            {
                events.Add(SynthEvent.NoteOn(0, v + 1, VoiceSwarmTrajectory.BaseNote(v), 0.8f));
                streams.NoteStarted(v + 1, 0);
            }
            for (long t = 0; t < frames; t += Interval)
            {
                for (int v = 0; v < VoiceSwarmTrajectory.Voices; v++)
                {
                    SwarmOffsets o = VoiceSwarmTrajectory.Offsets(v, t / (double)Sr);
                    for (int k = 0; k < VoiceSwarmTrajectory.Destinations.Length; k++)
                    {
                        ModDestination d = VoiceSwarmTrajectory.Destinations[k];
                        float value = VoiceSwarmTrajectory.Value(o, k);
                        int ramp = streams.VoiceStream(v + 1, d, value, t, Sr);
                        ramps.Add(ramp);
                        events.Add(SynthEvent.VoiceParameter(t, v + 1, d, value, ramp));
                    }
                }
            }
            return events;
        }

        static float[] Tap(List<SynthEvent> events, int slot, int frames)
        {
            SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
            try
            {
                var tap = new float[frames];
                var l = new float[frames];
                var r = new float[frames];
                fixed (float* t = tap)
                fixed (float* pl = l)
                fixed (float* pr = r)
                {
                    synth->tapSlot = slot;
                    synth->tap = t;
                    synth->tapLength = frames;
                    OfflineRenderer.RenderStereo(synth, events, pl, pr, frames, 256);
                    synth->tap = null;
                }
                return tap;
            }
            finally { SubtractiveSynth.Destroy(synth); }
        }

        /// <summary>
        /// The first criterion offline: six voices streamed at once, each voice's own output (its
        /// slot's tap) equals that voice rendered alone with its own streams, bit for bit; the
        /// ramps are 0 for the first send and the interval after.
        /// </summary>
        [Test, Category("P4M4")]
        public void SixStreamedVoicesAreIndependent()
        {
            List<SynthEvent> all = Swarm(Frames, out List<int> ramps);
            int perSend = VoiceSwarmTrajectory.Voices * VoiceSwarmTrajectory.Destinations.Length;
            for (int i = 0; i < ramps.Count; i++)
                Assert.That(ramps[i], Is.EqualTo(i < perSend ? 0 : Interval), $"ramp {i}");
            for (int v = 0; v < VoiceSwarmTrajectory.Voices; v++)
            {
                int id = v + 1;
                List<SynthEvent> alone = all.FindAll(e =>
                    (e.kind != SynthEventKind.NoteOn && e.kind != SynthEventKind.VoiceParameter) || e.voiceId == id);
                float[] together = Tap(all, v, Frames);
                float[] single = Tap(alone, 0, Frames);
                Assert.That(Sonosthesia.Sound.Tests.SignalAnalysis.Rms(together), Is.GreaterThan(0.01), $"voice {id} sounds");
                Assert.That(together, Is.EqualTo(single), $"voice {id}");
            }
            Debug.Log(FormattableString.Invariant($"P4 swarm offline: six voices, four offsets each every {Interval} frames for {Frames / Sr} s, {all.Count} events; each voice's tap equals the voice alone"));
        }

        /// <summary>
        /// The third criterion offline: a note-on stamped through <c>FrameAfter</c> with offsets of
        /// 0, 1 ms, -3 ms and 7.3 ms starts on the expected sample (nothing before it, the note's
        /// signal from it, equal to the same note started earlier and moved), at host blocks of 37 and 256.
        /// </summary>
        [Test, Category("P4M4")]
        public void NotesStampedWithTimeOffsetsStartOnTheirSample([Values(37, 256)] int hostBlock)
        {
            const long streamFrame = 4000;
            const int lead = 384;
            float[] Render(long frame)
            {
                var events = Patch();
                events.Add(SynthEvent.NoteOn(frame, 1, 60f, 1f));
                return OfflineRenderer.Render(events, 12000, hostBlock);
            }
            // The reference starts at frame 3000, after the patch's own glides (at most 50 ms) are over.
            const long referenceFrame = 3000;
            float[] reference = Render(referenceFrame);
            foreach (double offset in new[] { 0.0, 0.001, -0.003, 0.0073 })
            {
                long frame = SubtractiveSynthGenerator.FrameAfter(streamFrame, offset, Sr, lead);
                long expected = streamFrame + (long)Math.Round(offset * Sr);
                Assert.That(frame, Is.EqualTo(expected), $"offset {offset}");
                float[] s = Render(frame);
                for (long i = 0; i < frame; i++) Assert.That(s[i], Is.EqualTo(0f), $"offset {offset}: silent before frame {frame}");
                double largest = 0;
                bool sounds = false;
                for (int i = 0; i < 4000; i++)
                {
                    largest = Math.Max(largest, Math.Abs(s[frame + i] - reference[referenceFrame + i]));
                    sounds |= s[frame + i] != 0f && i < 64;
                }
                Assert.That(sounds, Is.True, $"offset {offset}: sounds from frame {frame}");
                Assert.That(largest, Is.LessThan(1e-6), $"offset {offset}: the note started at frame {referenceFrame}, moved to {frame}");
            }
            Assert.That(SubtractiveSynthGenerator.FrameAfter(streamFrame, -0.01, Sr, lead), Is.EqualTo(streamFrame - lead / 2),
                "an offset earlier than half the lead is held at half the lead");
        }

        /// <summary>The memory of streams: a first send without its note-on ramps over 10 ms; a pause caps the ramp at 50 ms; one block at least.</summary>
        [Test, Category("P4M4")]
        public void StreamRamps()
        {
            var streams = new SynthStreams();
            streams.NoteStarted(7, 1000);
            Assert.That(streams.VoiceStream(7, ModDestination.Cutoff, 1f, 1000, Sr), Is.EqualTo(0), "with its note-on");
            Assert.That(streams.VoiceStream(7, ModDestination.Pitch, 1f, 1800, Sr), Is.EqualTo(480), "first send after the note-on: 10 ms");
            Assert.That(streams.VoiceStream(7, ModDestination.Cutoff, 1f, 1010, Sr), Is.EqualTo(32), "at least one block");
            Assert.That(streams.VoiceStream(7, ModDestination.Cutoff, 1f, 1810, Sr), Is.EqualTo(800));
            Assert.That(streams.VoiceStream(7, ModDestination.Cutoff, 1f, 20000, Sr), Is.EqualTo(2400), "a pause: 50 ms");
            Assert.That(streams.GlobalStream(P.CutoffHz, 500, Sr), Is.EqualTo(480), "a global stream's first send: 10 ms");
            Assert.That(streams.GlobalStream(P.CutoffHz, 1300, Sr), Is.EqualTo(800));
            streams.NoteReleased(7, 30000);
            streams.Sweep(30000 + 14000, 14400, Sr, new HashSet<int>());
            Assert.That(streams.Count, Is.EqualTo(1), "kept while its release may sound");
            streams.Sweep(30000 + 14401, 14400, Sr, new HashSet<int>());
            Assert.That(streams.Count, Is.EqualTo(0), "forgotten after its release");
        }
    }
}
