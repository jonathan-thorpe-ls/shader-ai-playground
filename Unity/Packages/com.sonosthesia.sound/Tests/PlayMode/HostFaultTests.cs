// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 7 plan §7.1, M2).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using Sonosthesia.Testing;
using UnityEngine;
using UnityEngine.TestTools;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// What the host remembers of notes and contacts (sound phase 7, M2): the streams of a note
    /// whose release is longer than the patch's, contacts held across an audio reset, and no
    /// allocation in the calls of phase 6. Live tests enter Play Mode themselves.
    /// </summary>
    public class HostFaultTests
    {
        const int Sr = 48000;
        const int Release = (int)ModDestination.AmpRelease, Cutoff = (int)ModDestination.Cutoff, Pan = (int)ModDestination.Pan;

        // ================================================================== a whole patch at once

        /// <summary>
        /// The audio thread can take all a ring holds in one block, and a whole wavetable patch fits.
        /// </summary>
        [Test]
        public unsafe void ABlockTakesAWholeRing()
        {
            Assert.That(SubtractiveSynthRealtime.DrainCapacity, Is.EqualTo(SynthDirectLink.RingCapacity), "a block takes less than a ring holds");
            Assert.That(SynthDirectLink.RingCapacity, Is.GreaterThan(2 * WavetableParameters.Count), "a patch does not fit with room to spare");
            Assert.That(EventQueue.Capacity, Is.GreaterThanOrEqualTo(SynthDirectLink.RingCapacity), "the engine's queue holds less than a ring");
        }

        /// <summary>
        /// An event sent some way into a frame is on time, though the frame's shared time was worked out
        /// earlier: a frame that pauses for 5 ms between its first stream and its last note. Until the
        /// close of phase 7 the note kept the first time and could arrive after its block.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(120000)]
        public IEnumerator ANoteSentAfterAPauseInItsFrameIsNotLate()
        {
            const int notes = 60, pauseMs = 5;
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, _) = LiveSynth.Create(false, null);
            yield return LiveSynth.WaitRealtime(0.5f);
            int moved = 0, movedAtOnce = 0, back = 0;
            for (int k = 0; k < notes; k++)
            {
                long first = synth.StreamFrame, again = synth.StreamFrame;
                System.Threading.Thread.Sleep(pauseMs);
                long later = synth.StreamFrame;
                if (again != first) movedAtOnce++;
                if (later > first) moved++;
                if (later < first) back++;
                int id = synth.NoteOnAt(60, 0.5f, later);
                yield return null;
                synth.NoteOff(id);
                yield return null;
            }
            yield return LiveSynth.WaitRealtime(0.1f);
            bool found = synth.TryQuery(out SynthQuery q);
            long late = q.latest.eventsLate, dropped = q.latest.eventsDropped;
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();
            Debug.Log(Inv($"P7M9 a {pauseMs} ms pause inside a frame, {notes} notes: late {late}, dropped {dropped}; the shared time moved after the pause {moved} times, at once {movedAtOnce}, back {back}"));
            Assert.That(found, Is.True, "no generator instance");
            Assert.That(late, Is.EqualTo(0), "late");
            Assert.That(dropped, Is.EqualTo(0), "dropped");
            Assert.That(back, Is.EqualTo(0), "the shared time went back");
            Assert.That(moved, Is.EqualTo(notes), "the shared time did not follow the pause");
        }

        /// <summary>
        /// A wavetable patch is some 370 events of one moment, and none is late when it is applied live.
        /// With 256 events a block (until phase 7) the rest waited for the next block: 122 events late
        /// here, and <c>Orbits</c> failing on late events when its mood changed.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(120000)]
        public IEnumerator APatchAppliedLiveIsNotLate()
        {
            const int patches = 12;
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, _) = WavetableHostTests.Create(s => s.captureMargins = 16384);
            yield return LiveSynth.WaitRealtime(0.5f);
            SynthPatch patch = synth.CapturePatch("All");
            var counts = new List<int>();
            long least = long.MaxValue;
            int read = synth.TryQuery(out SynthQuery q) ? LiveSynth.ReadMargins(q).Length : 0;
            for (int k = 0; k < patches; k++)
            {
                synth.ApplyPatch(patch);
                yield return LiveSynth.WaitRealtime(0.1f);
                if (!synth.TryQuery(out q)) break;
                long[] margins = LiveSynth.ReadMargins(q).Skip(read).ToArray();
                read += margins.Length;
                counts.Add(margins.Length);
                if (margins.Length > 0) least = Math.Min(least, margins.Min());
            }
            long late = q.latest.eventsLate, dropped = q.latest.eventsDropped;
            WavetableHostTests.Destroy(listener, synth);
            yield return new ExitPlayMode();
            Debug.Log("P7M2 patches at once: events " + string.Join(" ", counts) + Inv($"; least margin {least} frames, late {late}, dropped {dropped}"));
            Assert.That(counts.Count, Is.EqualTo(patches));
            Assert.That(counts.Min(), Is.GreaterThan(300), "a patch's events");
            Assert.That(late, Is.EqualTo(0), "late events");
            Assert.That(dropped, Is.EqualTo(0), "dropped events");
        }

        // ================================================================== the memory of streams

        static SynthStreams Released(long at)
        {
            var streams = new SynthStreams();
            streams.NoteStarted(1, 0);
            streams.VoiceStream(1, Cutoff, 1f, 100, Sr);
            streams.NoteReleased(1, at);
            return streams;
        }

        [Test]
        public void AReleasedNoteIsRememberedWhileASlotCarriesIt()
        {
            SynthStreams streams = Released(1000);
            var held = new int[0];
            var sounding = new[] { new VoiceState { voiceId = -1 }, new VoiceState { voiceId = 1 } };
            var free = new[] { new VoiceState { voiceId = -1 }, new VoiceState { voiceId = 2 } };

            Assert.That(streams.AnyReleaseDue(1500, 4800), Is.False);
            Assert.That(streams.AnyReleaseDue(10000, 4800), Is.True);
            streams.Sweep(10000, 4800, Sr, held, sounding, 9000);
            Assert.That(streams.Count, Is.EqualTo(1), "its voice still sounds");
            streams.Sweep(10000, 4800, Sr, held, free, 900);
            Assert.That(streams.Count, Is.EqualTo(1), "the voices were read before its release");
            streams.Sweep(5000, 4800, Sr, held, free, 4500);
            Assert.That(streams.Count, Is.EqualTo(1), "the patch's release has not had time to end");
            streams.Sweep(10000, 4800, Sr, held, free, 9000);
            Assert.That(streams.Count, Is.EqualTo(0), "its voice ended");
        }

        [Test]
        public void WithoutVoicesTheTimeDecides()
        {
            SynthStreams streams = Released(1000);
            streams.Sweep(10000, 4800, Sr, new int[0]);
            Assert.That(streams.Count, Is.EqualTo(0));
        }

        [Test]
        public void ANewInstanceForgetsWhatIsNotHeld()
        {
            SynthStreams streams = Released(1000);
            streams.NoteStarted(2, 0);
            streams.ForgetAllBut(new[] { 2 });
            Assert.That(streams.TryGet(1, out _), Is.False);
            Assert.That(streams.TryGet(2, out _), Is.True);
        }

        /// <summary>
        /// Backlog item 37: a note released with a release factor of 16 on a patch that releases in
        /// 0.1 s keeps its streams' memory while it sounds, 0.2 s after which the host used to forget
        /// it, and loses it once its voice has ended.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(120000)]
        public IEnumerator StreamsOfALongReleaseAreRememberedUntilTheVoiceEnds()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, _) = LiveSynth.Create(false, s =>
            {
                s.initialPatch.Set(SubtractiveParam.AmpRelease, 0.1f);
                s.initialPatch.Set(SubtractiveParam.AmpSustain, 0.8f);
            });
            yield return LiveSynth.WaitRealtime(0.5f);
            int note = synth.NoteOn(57f, 0.8f), plain = synth.NoteOn(64f, 0.8f);
            for (int f = 0; f < 10; f++)
            {
                synth.StreamVoiceParameter(note, Cutoff, 1f);
                synth.StreamVoiceParameter(plain, Cutoff, 1f);
                yield return null;
            }
            synth.NoteOff(note, new[] { new VoiceOffset(Release, 4f) });
            synth.NoteOff(plain);
            yield return LiveSynth.WaitRealtime(0.6f);

            var voices = new VoiceState[synth.SlotCount];
            synth.ReadVoices(voices);
            bool sounds = voices.Any(v => v.voiceId == note);
            bool remembered = synth.TryGetVoiceOffset(note, Cutoff, out float value);
            bool plainRemembered = synth.TryGetVoiceOffset(plain, Cutoff, out _);
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 5f && synth.StreamedNoteCount > 0) yield return null;
            float forgottenAfter = Time.realtimeSinceStartup - start + 0.6f;
            synth.ReadVoices(voices);
            bool soundsAtEnd = voices.Any(v => v.voiceId == note);
            int left = synth.StreamedNoteCount;
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            Debug.Log(Inv($"P7 M2 a release 16 times the patch's: 0.6 s after the note-off it sounds {sounds}, remembered {remembered} (cutoff {value}); the note with the patch's release remembered {plainRemembered}; forgotten after {forgottenAfter:F2} s"));
            Assert.That(sounds, Is.True, "the long release ended early: the test shows nothing");
            Assert.That(remembered, Is.True, "a sounding note's streams were forgotten");
            Assert.That(value, Is.EqualTo(1f));
            Assert.That(plainRemembered, Is.False, "a note with the patch's release is forgotten as before");
            Assert.That(left, Is.EqualTo(0), "never forgotten");
            Assert.That(soundsAtEnd, Is.False, "forgotten before its voice ended");
        }

        // ================================================================== contacts across a reset

        /// <summary>
        /// Backlog F34: two contacts held on the resonator while the audio settings are reset begin
        /// again on the new instance with their identifiers and latest values; one ended during the
        /// reset does not, and the releases end the others.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(120000)]
        public IEnumerator HeldContactsContinueAcrossAnAudioReset()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var listener = new GameObject("Listener", typeof(AudioListener));
            var go = new GameObject("Resonator");
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var resonator = go.AddComponent<ResonatorGenerator>();
            go.SetActive(true);
            yield return LiveSynth.WaitRealtime(0.5f);
            var ended = new List<int>();
            int begun = 0;
            resonator.ContactEnded += id => ended.Add(id);
            resonator.ContactStarted += (_, _, _) => begun++;
            int a = resonator.ContactOn(0.2f, 0.7f), b = resonator.ContactOn(0.5f, 0.6f), lifted = resonator.ContactOn(0.8f, 0.5f);
            for (int f = 0; f < 10; f++)
            {
                resonator.StreamContact(a, ContactParam.Speed, 0.6f);
                resonator.StreamContact(b, ContactParam.Position, 0.4f);
                yield return null;
            }

            AudioSettings.Reset(AudioSettings.GetConfiguration());
            resonator.ContactOff(lifted);
            resonator.StreamContact(a, ContactParam.Pressure, 0.9f);
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 5f && resonator.RestartedContacts < 2) yield return null;
            yield return LiveSynth.WaitRealtime(0.3f);
            var slots = new ContactState[ScrapedResonator.ContactSlots];
            int n = resonator.ReadContacts(slots, out _);
            ContactState[] touching = slots.Take(n).Where(c => c.touching).ToArray();
            resonator.ContactOff(a);
            resonator.ContactOff(b);
            yield return LiveSynth.WaitRealtime(0.5f);
            n = resonator.ReadContacts(slots, out _);
            int touchingAtEnd = slots.Take(n).Count(c => c.touching);
            long restarted = resonator.RestartedContacts;
            int heldAtEnd = resonator.ContactCount;
            Object.Destroy(go);
            Object.Destroy(listener);
            yield return new ExitPlayMode();

            Debug.Log(Inv($"P7 M2 contacts across a reset: {restarted} begun again, touching {string.Join("; ", touching.Select(c => Inv($"{c.contactId} position {c.position:F2} pressure {c.pressure:F2} speed {c.speed:F2}")))}; at the end {touchingAtEnd}"));
            Assert.That(restarted, Is.EqualTo(2));
            Assert.That(touching.Select(c => c.contactId).OrderBy(id => id), Is.EqualTo(new[] { a, b }.OrderBy(id => id)));
            ContactState ca = touching.First(c => c.contactId == a), cb = touching.First(c => c.contactId == b);
            Assert.That(ca.speed, Is.EqualTo(0.6f).Within(1e-3f));
            Assert.That(ca.pressure, Is.EqualTo(0.9f).Within(1e-3f), "a value streamed during the reset");
            Assert.That(ca.position, Is.EqualTo(0.2f).Within(1e-3f));
            Assert.That(cb.position, Is.EqualTo(0.4f).Within(1e-3f));
            Assert.That(begun, Is.EqualTo(3), "ContactStarted was raised again for a contact that never ended");
            Assert.That(ended, Is.EquivalentTo(new[] { lifted, a, b }));
            Assert.That(touchingAtEnd, Is.EqualTo(0));
            Assert.That(heldAtEnd, Is.EqualTo(0));
        }

        // ================================================================== allocation

        /// <summary>
        /// Backlog F3: a note sent with its shape, a note-off with its release, an absolute value set
        /// and cleared, and a predicted stream allocate nothing on the main thread, once the pool of
        /// notes has been filled.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(120000)]
        public IEnumerator TheCallsOfPhase6AllocateNothing()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, _) = LiveSynth.Create(false, s => s.initialPatch.Set(SubtractiveParam.AmpRelease, 0.02f));
            yield return LiveSynth.WaitRealtime(0.5f);
            Action window = () =>
            {
                ReadOnlySpan<VoiceOffset> shape = stackalloc VoiceOffset[] { new VoiceOffset((int)ModDestination.AmpAttack, 1f), new VoiceOffset(Pan, 0.2f) };
                ReadOnlySpan<VoiceOffset> release = stackalloc VoiceOffset[] { new VoiceOffset(Release, 0.5f) };
                for (int k = 0; k < 8; k++)
                {
                    int id = synth.NoteOn(48 + k, 0.5f, shape);
                    synth.SetVoiceValue(id, Cutoff, 1000f);
                    synth.StreamVoiceParameter(id, Pan, 0.3f, StreamMode.Predict);
                    synth.ClearVoiceValue(id, Cutoff);
                    synth.NoteOff(id, release);
                }
            };
            // Fills the pool with more notes than the three measured windows use.
            for (int k = 0; k < 6; k++) window();
            yield return LiveSynth.WaitRealtime(1.5f);
            int remembered = synth.StreamedNoteCount;
            window();
            yield return LiveSynth.WaitRealtime(0.5f);
            long bytes = AllocationProbe.SteadyAllocation(window);
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            Debug.Log(Inv($"P7 M2 allocation of eight shaped notes: {bytes} bytes; notes remembered before {remembered}"));
            Assert.That(remembered, Is.EqualTo(0), "the pool was not filled");
            Assert.That(bytes, Is.EqualTo(0));
        }
    }
}
