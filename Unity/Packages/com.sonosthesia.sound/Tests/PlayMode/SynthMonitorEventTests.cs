// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.4, M6).

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using Unity.Profiling;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>The monitor's ring of voice events and its readers (phase 4 plan §5.4, M6), offline.</summary>
    public unsafe class SynthMonitorEventTests
    {
        const int Sr = 48000;
        const int Block = 256;

        /// <summary>Short notes, two starting every block, so a few blocks write hundreds of events.</summary>
        static List<SynthEvent> Busy(int notes)
        {
            var events = new List<SynthEvent>
            {
                SynthEvent.SetParameter(0, SubtractiveParam.AmpAttack, 0.001f),
                SynthEvent.SetParameter(0, SubtractiveParam.AmpRelease, 0.001f),
            };
            for (int k = 0; k < notes; k++)
            {
                long on = 128L * k + 5;
                events.Add(SynthEvent.NoteOn(on, k + 1, 50 + k % 20, 1f));
                events.Add(SynthEvent.NoteOff(on + 40, k + 1));
            }
            return events;
        }

        /// <summary>Renders <paramref name="events"/> block by block as the host does, the monitor taking the events after each; <paramref name="afterBlock"/> runs after each.</summary>
        static void Run(List<SynthEvent> events, int frames, Action<IntPtr> afterBlock, List<long> takeBytes = null)
        {
            SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
            SynthMonitor* monitor = SynthMonitor.Create();
            try
            {
                SynthEvent[] sorted = events.OrderBy(e => e.time).ToArray();
                int next = 0;
                var l = new float[Block];
                var r = new float[Block];
                fixed (float* pl = l)
                fixed (float* pr = r)
                {
                    for (int offset = 0; offset < frames; offset += Block)
                    {
                        while (next < sorted.Length && sorted[next].time < offset + Block) synth->Enqueue(sorted[next++]);
                        SubtractiveSynthBurst.RenderStereo(synth, pl, pr, Block);
                        if (takeBytes == null)
                        {
                            monitor->EndBlock(0f, 0f, 0, synth);
                            monitor->TakeEvents(synth);
                        }
                        else
                        {
                            using (ProfilerRecorder recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1))
                            {
                                long before = recorder.CurrentValue;
                                monitor->EndBlock(0f, 0f, 0, synth);
                                monitor->TakeEvents(synth);
                                takeBytes.Add(recorder.CurrentValue - before);
                            }
                        }
                        afterBlock((IntPtr)monitor);
                    }
                }
            }
            finally
            {
                SynthMonitor.Destroy(monitor);
                SubtractiveSynth.Destroy(synth);
            }
        }

        static List<VoiceEvent> Offline(List<SynthEvent> events, int frames)
        {
            var list = new List<VoiceEvent>();
            OfflineRenderer.RenderStereo(events, frames, Block, voiceEvents: list);
            return list;
        }

        [Test, Category("P4M6")]
        public void AReaderEachBlockGetsTheWholeList()
        {
            const int frames = 64 * Block;
            List<SynthEvent> events = Busy(120);
            var read = new List<VoiceEvent>();
            var buffer = new VoiceEvent[SynthMonitor.EventRingLength];
            long cursor = 0, lost = 0;
            Run(events, frames, m =>
            {
                int n = ((SynthMonitor*)m)->ReadEvents(ref cursor, buffer, out long l);
                lost += l;
                read.AddRange(buffer.Take(n));
            });
            List<VoiceEvent> offline = Offline(events, frames);
            Assert.That(offline.Count, Is.GreaterThan(300));
            Assert.That(lost, Is.Zero);
            Assert.That(read.Select(e => e.ToString()), Is.EqualTo(offline.Select(e => e.ToString())));
        }

        [Test, Category("P4M6")]
        public void AReaderHeldBackPastTheRingGetsTheNumberLost()
        {
            const int frames = 64 * Block;
            List<SynthEvent> events = Busy(120);
            var buffer = new VoiceEvent[SynthMonitor.EventRingLength];
            long cursor = 0, lost = -1, written = 0;
            int n = 0;
            bool done = false;
            Run(events, frames, m =>
            {
                written = ((SynthMonitor*)m)->EventsWritten;
            });
            // Again, reading only once at the end.
            Run(events, frames, m =>
            {
                var monitor = (SynthMonitor*)m;
                if (done || monitor->EventsWritten != written) return;
                n = monitor->ReadEvents(ref cursor, buffer, out lost);
                done = true;
            });
            List<VoiceEvent> offline = Offline(events, frames);
            Assert.That(written, Is.EqualTo(offline.Count));
            Assert.That(lost, Is.EqualTo(written - SynthMonitor.EventRingLength));
            Assert.That(n, Is.EqualTo(SynthMonitor.EventRingLength));
            Assert.That(cursor, Is.EqualTo(written));
            Assert.That(buffer.Select(e => e.ToString()), Is.EqualTo(offline.Skip((int)lost).Select(e => e.ToString())), "the latest 256");
        }

        [Test, Category("P4M6")]
        public void ACursorFromAnotherMonitorStartsAgain()
        {
            SynthMonitor* monitor = SynthMonitor.Create();
            try
            {
                long cursor = 1000;
                int n = monitor->ReadEvents(ref cursor, new VoiceEvent[8], out long lost);
                Assert.That((n, cursor, lost), Is.EqualTo((0, 0L, 0L)));
            }
            finally { SynthMonitor.Destroy(monitor); }
        }

        /// <summary>
        /// Writing and reading the ring allocate nothing: 64 blocks of the busy case, the monitor
        /// taking the events and a reader reading them each block, counted around those calls (the
        /// counter counts every thread; one small object per block would show 1.5 KB). The smallest
        /// of three runs.
        /// </summary>
        [Test, Category("P4M6")]
        public void WritingAndReadingAllocateNothing()
        {
            List<SynthEvent> events = Busy(120);
            var buffer = new VoiceEvent[SynthMonitor.EventRingLength];
            long cursor = 0, allocated = long.MaxValue;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                cursor = 0;
                var take = new List<long>(64);
                long during = 0;
                Run(events, 64 * Block, m =>
                {
                    using (ProfilerRecorder recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1))
                    {
                        long before = recorder.CurrentValue;
                        var monitor = (SynthMonitor*)m;
                        monitor->ReadEvents(ref cursor, buffer, out _);
                        during += recorder.CurrentValue - before;
                    }
                }, take);
                allocated = Math.Min(allocated, during + take.Sum());
            }
            UnityEngine.Debug.Log(FormattableString.Invariant($"P4 M6 ring: {allocated} bytes over 64 blocks written and read"));
            Assert.That(allocated, Is.LessThan(64 * 24));
        }
    }
}
