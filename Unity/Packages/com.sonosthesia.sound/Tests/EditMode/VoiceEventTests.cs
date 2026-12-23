// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.4, M6).

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Unity.Scripting.LifecycleManagement;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;
using K = Sonosthesia.Sound.Engine.VoiceEventKind;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// The engine's account of each note (phase 4 plan §5.4, M6): what it records, at which frame,
    /// and that the list is the same for every host block size.
    /// </summary>
    [NoAutoStaticsCleanup]
    public unsafe class VoiceEventTests
    {
        const int Sr = 48000;
        static readonly int Fade = (int)Math.Round(SubtractiveSynth.StealFadeSeconds * Sr);

        static SynthEvent Set(P p, float v) => SynthEvent.SetParameter(0, p, v);

        static List<VoiceEvent> Events(List<SynthEvent> events, int frames, int hostBlock = 256)
        {
            var list = new List<VoiceEvent>();
            OfflineRenderer.RenderStereo(events, frames, hostBlock, voiceEvents: list);
            return list;
        }

        static string Show(IEnumerable<VoiceEvent> list) => string.Join("\n", list.Select(e => e.ToString()));

        /// <summary>A short release, so notes end inside the render.</summary>
        static List<SynthEvent> Patch(params SynthEvent[] more)
        {
            var e = new List<SynthEvent> { Set(P.AmpAttack, 0.001f), Set(P.AmpRelease, 0.02f) };
            e.AddRange(more);
            return e;
        }

        [Test] // Phase 4, M6
        public void StartedAndReleasedAtTheirFramesThenEnded()
        {
            List<VoiceEvent> list = Events(Patch(SynthEvent.NoteOn(1001, 7, 62f, 0.75f), SynthEvent.NoteOff(5007, 7)), 9600);
            TestContext.WriteLine(Show(list));
            Assert.That(list.Select(e => e.kind), Is.EqualTo(new[] { K.Started, K.Released, K.Ended }));
            Assert.That(list.All(e => e.voiceId == 7 && e.slot == 0), Is.True);
            Assert.That(list[0].frame, Is.EqualTo(1001L));
            Assert.That((list[0].value0, list[0].value1), Is.EqualTo((62f, 0.75f)));
            Assert.That(list[1].frame, Is.EqualTo(5007L));
            // The end is found at one of the note's own control updates, which count from its start.
            Assert.That((list[2].frame - 1001) % SubtractiveSynth.ControlBlockFrames, Is.Zero, "at a control update of the note");
            Assert.That(list[2].frame, Is.GreaterThan(5007 + (long)(0.02 * Sr) - 64), "after its release");
            Assert.That(list[2].frame, Is.LessThan(5007 + (long)(0.02 * Sr) + 256));
        }

        /// <summary>A busy list (overlapping notes, steals, a note waiting, releases) is equal at host blocks of 37, 64, 256 and 1024.</summary>
        [Test] // Phase 4, M6
        public void TheListIsTheSameForEveryHostBlock()
        {
            var events = Patch(Set(P.AmpRelease, 0.05f));
            var random = new Random(3);
            for (int k = 0; k < 60; k++)
            {
                long on = 37 * k + random.Next(0, 300);
                events.Add(SynthEvent.NoteOn(on, k + 1, 40 + random.Next(0, 40), 0.3f + 0.7f * (float)random.NextDouble()));
                events.Add(SynthEvent.NoteOff(on + 200 + random.Next(0, 3000), k + 1));
            }
            List<VoiceEvent> reference = Events(events, 12000, 256);
            UnityEngine.Debug.Log($"P4 M6 busy list: {reference.Count} events, {reference.Count(e => e.kind == K.Started)} started, {reference.Count(e => e.kind == K.Stolen)} stolen, {reference.Count(e => e.kind == K.Ended)} ended");
            Assert.That(reference.Count(e => e.kind == K.Stolen), Is.GreaterThan(5), "the case has steals");
            Assert.That(reference.Count(e => e.kind == K.Ended), Is.GreaterThan(30));
            foreach (int block in new[] { 37, 64, 1024 })
                Assert.That(Show(Events(events, 12000, block)), Is.EqualTo(Show(reference)), $"host block {block}");
            for (int i = 1; i < reference.Count; i++)
                Assert.That(reference[i].frame, Is.GreaterThanOrEqualTo(reference[i - 1].frame), "in frame order");
        }

        /// <summary>
        /// Nine notes: the ninth takes the spare slot and the oldest is stolen; a tenth during that
        /// fade has no slot free and waits for a second steal's fade.
        /// </summary>
        [TestCase(256), TestCase(37)] // Phase 4, M6
        public void StealsNameTheNoteThatTookTheSlot(int hostBlock)
        {
            var events = Patch();
            for (int k = 0; k < SubtractiveSynth.MaxVoices; k++) events.Add(SynthEvent.NoteOn(10 * k + 1, k + 1, 48 + k, 1f));
            events.Add(SynthEvent.NoteOn(500, 100, 70f, 1f));
            events.Add(SynthEvent.NoteOn(600, 101, 72f, 1f));
            List<VoiceEvent> list = Events(events, 4800, hostBlock);
            TestContext.WriteLine(Show(list));
            var stolen = list.Where(e => e.kind == K.Stolen).ToList();
            Assert.That(stolen.Select(e => (e.frame, e.voiceId, e.otherVoiceId)), Is.EqualTo(new[] { (500L, 1, 100), (600L, 2, 101) }));
            Assert.That(list.Where(e => e.kind == K.Ended).Select(e => (e.frame, e.voiceId)), Is.EqualTo(new[] { (500L + Fade, 1), (600L + Fade, 2) }));
            VoiceEvent started100 = list.Single(e => e.kind == K.Started && e.voiceId == 100);
            VoiceEvent started101 = list.Single(e => e.kind == K.Started && e.voiceId == 101);
            Assert.That(started100.frame, Is.EqualTo(500L), "a spare slot: at once");
            Assert.That(started101.frame, Is.EqualTo(600L + Fade), "waited for the fade, in the stolen note's slot");
            Assert.That(started101.slot, Is.EqualTo(stolen[1].slot));
            Assert.That(started100.slot, Is.EqualTo(SubtractiveSynth.MaxVoices), "the spare slot");
        }

        [Test] // Phase 4, M6
        public void ANoteCancelledWhileWaitingNeverStarts()
        {
            var events = Patch();
            for (int k = 0; k < SubtractiveSynth.MaxVoices; k++) events.Add(SynthEvent.NoteOn(10 * k + 1, k + 1, 48 + k, 1f));
            events.Add(SynthEvent.NoteOn(500, 100, 70f, 1f));
            events.Add(SynthEvent.NoteOn(600, 101, 72f, 1f));
            events.Add(SynthEvent.NoteOff(700, 101)); // before 600 + 240
            List<VoiceEvent> list = Events(events, 4800);
            TestContext.WriteLine(Show(list));
            Assert.That(list.Where(e => e.voiceId == 101), Is.Empty, "neither started nor released");
            Assert.That(list.Count(e => e.kind == K.Stolen), Is.EqualTo(2), "the second steal still happened");
        }

        [Test] // Phase 4, M6
        public void AllNotesOffReleasesOnlyThoseSoundingUnreleased()
        {
            var events = Patch(Set(P.AmpRelease, 1f),
                SynthEvent.NoteOn(100, 1, 60f, 1f), SynthEvent.NoteOn(200, 2, 64f, 1f), SynthEvent.NoteOn(300, 3, 67f, 1f),
                SynthEvent.NoteOff(1000, 2), SynthEvent.NoteOff(1100, 2), SynthEvent.AllNotesOff(2000));
            List<VoiceEvent> list = Events(events, 4800);
            Assert.That(list.Where(e => e.kind == K.Released).Select(e => (e.frame, e.voiceId)),
                Is.EqualTo(new[] { (1000L, 2), (2000L, 1), (2000L, 3) }), "a second note-off and the all-off add nothing for note 2");
        }

        [Test] // Phase 4, M6
        public void AResetEndsEveryNoteAtItsFrame()
        {
            SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
            try
            {
                var list = new List<VoiceEvent>();
                var l = new float[1000];
                var r = new float[1000];
                fixed (float* pl = l)
                fixed (float* pr = r)
                {
                    OfflineRenderer.RenderStereo(synth, Patch(SynthEvent.NoteOn(10, 1, 60f, 1f), SynthEvent.NoteOn(20, 2, 62f, 1f)), pl, pr, 1000, 256, list);
                    synth->Reset();
                    OfflineRenderer.RenderStereo(synth, new List<SynthEvent>(), pl, pr, 256, 256, list);
                }
                Assert.That(list.Where(e => e.kind == K.Ended).Select(e => (e.frame, e.voiceId)), Is.EqualTo(new[] { (1000L, 1), (1000L, 2) }));
            }
            finally { SubtractiveSynth.Destroy(synth); }
        }

        [Test] // Phase 4, M6
        public void EventsNobodyTakesAreDroppedAndCounted()
        {
            SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
            try
            {
                synth->Initialise(P.AmpRelease, 0.001f);
                var l = new float[300];
                var r = new float[300];
                fixed (float* pl = l)
                fixed (float* pr = r)
                {
                    // A short note every 300 frames (started, released, ended), rendered without taking the events.
                    for (int k = 0; k < 300; k++)
                    {
                        synth->Enqueue(SynthEvent.NoteOn(synth->Frame, k + 1, 60f, 1f));
                        synth->Enqueue(SynthEvent.NoteOff(synth->Frame + 10, k + 1));
                        SubtractiveSynthBurst.RenderStereo(synth, pl, pr, 300);
                    }
                }
                Assert.That(synth->PendingVoiceEvents, Is.EqualTo(VoiceEventSink.Capacity));
                Assert.That(synth->VoiceEventsDropped + synth->PendingVoiceEvents, Is.EqualTo(900), "each note started, was released and ended");
            }
            finally { SubtractiveSynth.Destroy(synth); }
        }

        /// <summary>The ordering of a block's events: by frame, then slot, keeping the recorded order within one; events of the next frame stay.</summary>
        [Test] // Phase 4, M6
        public void ReadyEventsAreOrderedByFrameThenSlot()
        {
            var items = new VoiceEvent[VoiceEventSink.Capacity];
            fixed (VoiceEvent* p = items)
            {
                var sink = new VoiceEventSink { items = p };
                sink.Add(VoiceEvent.Make(K.Ended, 10, 1, 3));
                sink.Add(VoiceEvent.Make(K.Started, 12, 2, 0));
                sink.Add(VoiceEvent.Make(K.Ended, 10, 3, 1));
                sink.Add(VoiceEvent.Make(K.Ended, 20, 4, 0)); // the frame about to render
                sink.Add(VoiceEvent.Make(K.Started, 10, 5, 3)); // same frame and slot as the first: after it
                int ready = sink.SortReady(20);
                Assert.That(ready, Is.EqualTo(4));
                Assert.That(Enumerable.Range(0, ready).Select(i => items[i].voiceId), Is.EqualTo(new[] { 3, 1, 5, 2 }));
                sink.Consume(ready);
                Assert.That((sink.Count, items[0].voiceId), Is.EqualTo((1, 4)));
            }
        }
    }
}
