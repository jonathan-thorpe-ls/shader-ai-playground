// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan M10: the touch surface's checks).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.UI;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// <see cref="SynthTouchSurface"/> and its mapping (phase 4, M10): the mapping offline, then
    /// touches made on a pad (through its model's entry points, as its pointer handlers call them)
    /// playing a live synth, read back from the voices' state; and five seconds of three moving
    /// touches live against offline. The pointer route itself is checked by the UI tests
    /// (<c>TouchPadTests</c>) and the scene test. Run the live ones with the machine unlocked.
    /// </summary>
    public class SynthTouchSurfaceTests
    {
        static string Inv(FormattableString s) => FormattableString.Invariant(s);

        const float PadWidth = 800f, PadHeight = 400f;
        static Vector2 Local(float x, float y) => new Vector2(x * PadWidth, (1f - y) * PadHeight);

        [Test, Category("P4M10")]
        public void TheStartIsSnappedAndTheBendIsContinuousFromIt()
        {
            SynthTouchMapping m = SynthTouchMapping.Default;
            var start = new Vector2(0.31f, 0.5f);
            Assert.That(m.StartNote(start), Is.EqualTo(55f), "48 + 24 x 0.31 = 55.44, snapped to 55");
            Assert.That(m.Map(start, start, 0f).pitch, Is.EqualTo(0f), "no offset at the start");
            Assert.That(m.Map(start, new Vector2(0.35f, 0.5f), 0f).pitch, Is.EqualTo(0.96f).Within(1e-5f), "24 x 0.04 semitones from the start");
            Assert.That(m.Map(start, new Vector2(0.3101f, 0.5f), 0f).pitch, Is.EqualTo(0.0024f).Within(1e-5f), "continuous: a tiny move is a tiny bend");
            m.snap = false;
            Assert.That(m.StartNote(start), Is.EqualTo(55.44f).Within(1e-4f), "unsnapped");
        }

        [Test, Category("P4M10")]
        public void CutoffLevelAndPanFollowTheMapping()
        {
            SynthTouchMapping m = SynthTouchMapping.Default;
            Vector2 s = Vector2.zero;
            Assert.That(m.Map(s, new Vector2(0.5f, 1f), 0f).cutoff, Is.EqualTo(3f), "top: +3 octaves");
            Assert.That(m.Map(s, new Vector2(0.5f, 0f), 0f).cutoff, Is.EqualTo(-3f), "bottom: -3 octaves");
            Assert.That(m.Map(s, new Vector2(0.5f, 0.5f), 0f).cutoff, Is.EqualTo(0f), "middle: the patch's");
            Assert.That(m.Map(s, s, 0f).level, Is.EqualTo(-0.5f), "still: half gain");
            Assert.That(m.Map(s, s, 0.75f).level, Is.EqualTo(-0.25f).Within(1e-6f), "half of full speed");
            Assert.That(m.Map(s, s, 1.5f).level, Is.EqualTo(0f), "full speed: full gain");
            Assert.That(m.Map(s, s, 9f).level, Is.EqualTo(0f), "beyond");
            Assert.That(m.Map(s, new Vector2(0f, 0.5f), 0f).pan, Is.EqualTo(-0.7f).Within(1e-6f));
            Assert.That(m.Map(s, new Vector2(1f, 0.5f), 0f).pan, Is.EqualTo(0.7f).Within(1e-6f));
        }

        /// <summary>Calls the surface's update once per frame, after an optional step of the test's own.</summary>
        sealed class SurfaceDriver : MonoBehaviour
        {
            public SynthTouchSurface surface;
            public Action beforeUpdate;

            void Update()
            {
                beforeUpdate?.Invoke();
                surface?.Update();
            }
        }

        static void PlainPatch(SubtractiveSynthGenerator s)
        {
            s.initialPatch.Set(SubtractiveParam.AmpAttack, 0f);
            s.initialPatch.Set(SubtractiveParam.AmpDecay, 0f);
            s.initialPatch.Set(SubtractiveParam.AmpSustain, 1f);
            s.initialPatch.Set(SubtractiveParam.AmpRelease, 0.05f);
            s.initialPatch.Set(SubtractiveParam.CutoffHz, 1000f);
            s.initialPatch.Set(SubtractiveParam.MasterGainDb, -24f);
        }

        static (SynthTouchSurface surface, TouchPad pad, SurfaceDriver driver) MakeSurface(SubtractiveSynthGenerator synth)
        {
            var pad = new TouchPad();
            // Not in a panel: the size is given here, as the pad's layout would.
            pad.Model.Width = PadWidth;
            pad.Model.Height = PadHeight;
            var surface = new SynthTouchSurface(synth, pad, SynthTouchMapping.Default);
            var driver = synth.gameObject.AddComponent<SurfaceDriver>();
            driver.surface = surface;
            return (surface, pad, driver);
        }

        static bool Voice(VoiceState[] voices, int n, int id, out VoiceState v)
        {
            for (int i = 0; i < n; i++)
                if (voices[i].voiceId == id) { v = voices[i]; return true; }
            v = default;
            return false;
        }

        /// <summary>
        /// Three touches give three voices with the pitches, cutoffs, levels and pans the mapping
        /// says; moving one changes only its voice, with the bend continuous from the snapped
        /// start; lifting one ends only its voice; two touches at one place are two voices.
        /// </summary>
        [UnityTest, Category("P4M10"), Timeout(120000)]
        public IEnumerator TouchesAreVoicesThatFollowTheMapping()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, _) = LiveSynth.Create(false, PlainPatch);
            yield return LiveSynth.WaitRealtime(0.5f);
            var (surface, pad, _) = MakeSurface(synth);
            SynthTouchMapping m = surface.Mapping;
            Vector2[] places = { new Vector2(0.31f, 0.25f), new Vector2(0.6f, 0.75f), new Vector2(0.9f, 0.5f) };
            for (int i = 0; i < places.Length; i++) pad.Press(i + 1, Local(places[i].x, places[i].y));
            yield return LiveSynth.WaitRealtime(0.4f);

            var voices = new VoiceState[SubtractiveSynth.SlotCount];
            int n = synth.ReadVoices(voices);
            int[] ids = Enumerable.Range(1, 3).Select(p => surface.VoiceIds.TryGetValue(p, out int id) ? id : -1).ToArray();
            var first = new VoiceState[3];
            var report = new List<string>();
            int active = 0;
            for (int i = 0; i < 3; i++)
            {
                Assert.That(ids[i], Is.GreaterThan(0), $"touch {i + 1} has no voice");
                Assert.That(Voice(voices, n, ids[i], out first[i]), Is.True, $"touch {i + 1}'s voice {ids[i]} is not published");
                if (first[i].stage != EnvelopeStage.Idle) active++;
                TouchOffsets o = m.Map(places[i], places[i], 0f);
                float note = m.StartNote(places[i]);
                float cutoff = 1000f * Mathf.Pow(2f, o.cutoff);
                Assert.That(first[i].soundingPitch, Is.EqualTo(note).Within(0.01f), $"touch {i + 1}: pitch");
                Assert.That(first[i].pan, Is.EqualTo(o.pan).Within(0.01f), $"touch {i + 1}: pan");
                Assert.That(first[i].cutoffHz, Is.EqualTo(cutoff).Within(cutoff * 0.02f), $"touch {i + 1}: cutoff");
                Assert.That(synth.TryGetVoiceOffset(ids[i], ModDestination.Level, out float level), Is.True);
                Assert.That(level, Is.EqualTo(-0.5f).Within(0.01f), $"touch {i + 1}: a still touch at half gain");
                report.Add(Inv($"touch {i + 1}: note {note}, pitch {first[i].soundingPitch:F3}, pan {first[i].pan:F3} ({o.pan:F3}), cutoff {first[i].cutoffHz:F0} Hz ({cutoff:F0}), level offset {level:F3}"));
            }
            Assert.That(active, Is.EqualTo(3));
            Assert.That(ids.Distinct().Count(), Is.EqualTo(3));

            // Touch 2 moves 0.05 of the width to the right: 1.2 semitones from its snapped start.
            Vector2 moved = places[1] + new Vector2(0.05f, 0f);
            pad.Move(2, Local(moved.x, moved.y));
            yield return LiveSynth.WaitRealtime(0.5f);
            n = synth.ReadVoices(voices);
            var after = new VoiceState[3];
            for (int i = 0; i < 3; i++) Assert.That(Voice(voices, n, ids[i], out after[i]), Is.True);
            float bent = m.StartNote(places[1]) + 24f * 0.05f;
            Assert.That(after[1].soundingPitch, Is.EqualTo(bent).Within(0.02f), "touch 2 bent from its start");
            Assert.That(after[1].pan, Is.EqualTo(m.Map(places[1], moved, 0f).pan).Within(0.01f), "touch 2's pan");
            foreach (int i in new[] { 0, 2 })
            {
                Assert.That(after[i].soundingPitch, Is.EqualTo(first[i].soundingPitch).Within(1e-4f), $"touch {i + 1} kept its pitch");
                Assert.That(after[i].pan, Is.EqualTo(first[i].pan).Within(1e-4f), $"touch {i + 1} kept its pan");
                Assert.That(after[i].cutoffHz, Is.EqualTo(first[i].cutoffHz).Within(first[i].cutoffHz * 1e-4f), $"touch {i + 1} kept its cutoff");
            }

            // Touch 1 lifts: only its voice ends.
            pad.Release(1);
            yield return LiveSynth.WaitRealtime(0.3f);
            n = synth.ReadVoices(voices);
            bool firstGone = !Voice(voices, n, ids[0], out VoiceState v0) || v0.stage == EnvelopeStage.Idle || v0.stage == EnvelopeStage.Release;
            Assert.That(firstGone, Is.True, "touch 1's voice ended");
            for (int i = 1; i < 3; i++)
            {
                Assert.That(Voice(voices, n, ids[i], out VoiceState v), Is.True);
                Assert.That(v.stage, Is.EqualTo(EnvelopeStage.Sustain), $"touch {i + 1} still sounds");
            }

            // Two touches at one place are two voices.
            pad.Press(4, Local(0.5f, 0.5f));
            pad.Press(5, Local(0.5f, 0.5f));
            yield return LiveSynth.WaitRealtime(0.3f);
            n = synth.ReadVoices(voices);
            int id4 = surface.VoiceIds[4], id5 = surface.VoiceIds[5];
            bool both = Voice(voices, n, id4, out VoiceState v4) && Voice(voices, n, id5, out VoiceState v5) &&
                        v4.stage == EnvelopeStage.Sustain && v5.stage == EnvelopeStage.Sustain;
            int touchesBefore = pad.Model.Touches.Count;
            pad.ReleaseAll();
            yield return null;
            int left = surface.VoiceIds.Count;
            surface.Dispose();
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            Debug.Log(Inv($"P4 touch surface: {string.Join("; ", report)}; touch 2 moved: pitch {after[1].soundingPitch:F3} (expected {bent:F3}); touch 1 lifted, the others in sustain; two touches at one place: voices {id4} and {id5}"));
            Assert.That(id4, Is.Not.EqualTo(id5));
            Assert.That(both, Is.True, "two touches at one place sound as two voices");
            Assert.That(touchesBefore, Is.EqualTo(4));
            Assert.That(left, Is.EqualTo(0), "every voice forgotten when its touch ends");
        }

        static int FirstDifference(float[] a, float[] b)
        {
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return i;
            return -1;
        }

        /// <summary>Five seconds of three touches moving every frame, live, equal their offline render on both channels; nothing late.</summary>
        [UnityTest, Category("P4M10"), Timeout(180000)]
        public IEnumerator ThreeMovingTouchesLiveEqualOffline()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, _) = LiveSynth.Create(false, s =>
            {
                s.captureFrames = 48000 * 7;
                s.recordEvents = true;
                PlainPatch(s);
            });
            yield return LiveSynth.WaitRealtime(0.5f);
            var (surface, pad, driver) = MakeSurface(synth);
            float t0 = Time.realtimeSinceStartup;
            bool pressed = false;
            int frames = 0;
            driver.beforeUpdate = () =>
            {
                float t = Time.realtimeSinceStartup - t0;
                for (int k = 0; k < 3; k++)
                {
                    float x = 0.5f + 0.35f * Mathf.Sin(0.7f * t + 2.1f * k);
                    float y = 0.5f + 0.4f * Mathf.Sin(1.1f * t + 1.3f * k);
                    if (!pressed) pad.Press(k + 1, Local(x, y));
                    else pad.Move(k + 1, Local(x, y));
                }
                pressed = true;
                frames++;
            };
            yield return LiveSynth.WaitRealtime(5f);
            driver.beforeUpdate = null;
            pad.ReleaseAll();
            yield return LiveSynth.WaitRealtime(0.3f);

            Assert.That(synth.TryQuery(out SynthQuery query), Is.True, "no generator instance");
            var (liveLeft, liveRight) = LiveSynth.ReadStereo(query);
            var events = new List<SynthEvent>(synth.RecordedEvents);
            long late = query.latest.eventsLate, dropped = query.latest.eventsDropped;
            SynthRingCounters ring = synth.ReadRingCounters(SynthDirectLink.MainRing);
            long refused = ring.full + ring.noInstance + query.pipeRefusals;
            int sampleRate = query.sampleRate;
            var (left, right) = SynthHostTests.RenderOfflineStereo(synth, events.Where(e => e.time < liveLeft.Length).ToList(), liveLeft.Length, sampleRate);
            surface.Dispose();
            LiveSynth.Destroy(listener, synth);
            yield return new ExitPlayMode();

            int firstLeft = FirstDifference(liveLeft, left), firstRight = FirstDifference(liveRight, right);
            int notes = events.Count(e => e.kind == SynthEventKind.NoteOn), offs = events.Count(e => e.kind == SynthEventKind.NoteOff);
            int offsets = events.Count(e => e.kind == SynthEventKind.VoiceParameter);
            Debug.Log(Inv($"P4 touch surface live against offline: {liveLeft.Length} frames, {frames} frames of moves, {events.Count} events ({notes} note-ons, {offs} note-offs, {offsets} offsets); late {late}, dropped {dropped}, refused {refused}; first difference left {firstLeft}, right {firstRight}; RMS {Sonosthesia.Sound.Tests.SignalAnalysis.Rms(liveLeft):F4}"));
            Assert.That(notes, Is.EqualTo(3));
            Assert.That(offs, Is.EqualTo(3));
            Assert.That(offsets, Is.GreaterThan(3 * 4 * 200));
            Assert.That(late, Is.EqualTo(0), "late");
            Assert.That(dropped, Is.EqualTo(0), "dropped");
            Assert.That(refused, Is.EqualTo(0), "refused");
            Assert.That(Sonosthesia.Sound.Tests.SignalAnalysis.Rms(liveLeft), Is.GreaterThan(0.002));
            Assert.That(firstLeft, Is.EqualTo(-1), $"left differs from offline from frame {firstLeft}");
            Assert.That(firstRight, Is.EqualTo(-1), $"right differs from offline from frame {firstRight}");
        }
    }
}
