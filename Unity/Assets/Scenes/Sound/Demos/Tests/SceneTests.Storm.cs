// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.14, M19: the Storm environment's checks).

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
        /// The mix's peak and its non-finite samples, from <c>OnAudioFilterRead</c> on the listener's
        /// object, with no buffer: for runs of minutes (phase 5 plan §5.14, M19: rule 6 in <c>Storm</c>).
        /// </summary>
        public sealed class MixMeter : MonoBehaviour
        {
            float _peak;
            long _frames, _nonFinite, _overFull;

            public float Peak => _peak;
            public long Frames => _frames;
            public long NonFinite => _nonFinite;
            /// <summary>Samples at or past full scale (1).</summary>
            public long OverFull => _overFull;

            public void Restart()
            {
                _peak = 0f;
                _frames = 0;
                _nonFinite = 0;
                _overFull = 0;
            }

            void OnAudioFilterRead(float[] data, int channels)
            {
                if (channels <= 0) return;
                float peak = _peak;
                for (int i = 0; i < data.Length; i++)
                {
                    float x = data[i];
                    if (!float.IsFinite(x)) { _nonFinite++; continue; }
                    float a = Math.Abs(x);
                    if (a > peak) peak = a;
                    if (a >= 1f) _overFull++;
                }
                _peak = peak;
                _frames += data.Length / channels;
            }
        }

        static Storm FindStorm()
        {
            var storm = Object.FindAnyObjectByType<Storm>();
            Assert.That(storm, Is.Not.Null, "no Storm");
            Assert.That(storm.director, Is.Not.Null, "Storm has no director");
            return storm;
        }

        /// <summary>Waits until no arc is playing and none waits (with the automatic discharges off).</summary>
        static IEnumerator QuietArcs(Storm storm, float timeout = 5f)
        {
            float start = Time.realtimeSinceStartup;
            while ((storm.arcs.Any(a => a.Active) || storm.Waiting > 0) && Time.realtimeSinceStartup - start < timeout) yield return null;
            Assert.That(storm.arcs.Any(a => a.Active), Is.False, "an arc is still playing");
            Assert.That(storm.Waiting, Is.EqualTo(0), "a discharge still waits");
        }

        static IEnumerator CheckStorm()
        {
            Storm storm = FindStorm();
            List<SoundEmitter> emitters = storm.director.emitters;
            Assert.That(emitters.Count(e => e.generator is WavetableSynthGenerator), Is.EqualTo(5), "four arc emitters and the hum");
            Assert.That(emitters.Count(e => e.generator is ResonatorGenerator), Is.EqualTo(4), "three hanging plates and the floor");
            Assert.That(storm.arcs.Count, Is.EqualTo(4), "four arcs");
            Assert.That(storm.electrodes.Length, Is.EqualTo(6), "six electrodes");
            Assert.That(storm.balls.Count, Is.EqualTo(12), "twelve balls");
            Assert.That(storm.director.Problems, Is.Empty, "the moods' problems");
            storm.director.SetMood(0);
            storm.director.energy = 1f;
            yield return LiveSynth.WaitRealtime(3f);

            // The kit's checks (§5.13), at energy 1 so the arcs play; the plate captured is struck directly as well.
            yield return EnvironmentChecks.EmittersReportBlocks(emitters, "Storm");
            List<SoundEmitter> chosen = EnvironmentChecks.OnePerInstrument(emitters);
            yield return EnvironmentChecks.StartCapture(chosen.Select(e => e.generator).ToList(), new Behaviour[] { storm }, 10f);
            yield return LiveSynth.WaitRealtime(2f);
            foreach (SoundEmitter e in chosen)
                if (e.generator is ResonatorGenerator r) r.Strike(0.5f, 0.6f);
            yield return LiveSynth.WaitRealtime(8f);
            foreach (SoundEmitter e in chosen) EnvironmentChecks.AssertLiveEqualsOffline(e.generator, "Storm " + e.name, 9f);
            EnvironmentChecks.NothingLateOrNonFinite(emitters, "Storm");

            // Static (free pitch) at energy 1: each arc's offsets are the mapping of its length,
            // jitter and current, every frame; the hum's cutoff that of the total charge.
            int readings = 0, mismatches = 0, humReadings = 0, humMismatches = 0;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 4f)
            {
                yield return null;
                foreach (StormArc a in storm.arcs)
                {
                    if (!a.Active || a.VoiceId <= 0) continue;
                    if (!a.Synth.TryGetVoiceOffset(a.VoiceId, WavetableDestination.Pitch, out float pitch)) continue;
                    if (!a.Synth.TryGetVoiceOffset(a.VoiceId, WavetableDestination.Level, out float level)) continue;
                    if (!a.Synth.TryGetVoiceOffset(a.VoiceId, WavetableDestination.Position, out float position)) continue;
                    readings++;
                    StormArc.Offsets s = a.Sent;
                    if (pitch != s.pitch || pitch != storm.mapping.Pitch(a.Length)) mismatches++;
                    if (level != s.level || level != storm.mapping.Level(a.Current)) mismatches++;
                    if (position != s.position || position != storm.mapping.Position(a.Jitter)) mismatches++;
                }
                if (storm.HumVoice > 0 && storm.HumSynth.TryGetVoiceOffset(storm.HumVoice, WavetableDestination.Cutoff, out float cutoff))
                {
                    humReadings++;
                    if (cutoff != storm.HumCutoffSent) humMismatches++;
                }
            }
            Debug.Log(Inv($"P5M19 Storm offsets in Static at energy 1: {readings} arc readings, {mismatches} differ from the mapping; {humReadings} hum readings, {humMismatches} differ"));
            Assert.That(readings, Is.GreaterThan(100), "too few readings of the arcs' offsets");
            Assert.That(mismatches, Is.EqualTo(0), "an arc's offset differs from the mapping");
            Assert.That(humReadings, Is.GreaterThan(100), "too few readings of the hum's cutoff");
            Assert.That(humMismatches, Is.EqualTo(0), "the hum's cutoff differs from what was sent");

            // An arc's note starts on the frame of its discharge and ends with it: the instrument
            // published the start at the frame the arc started its note, and the release at the frame it ended.
            storm.autoDischarge = false;
            yield return QuietArcs(storm);
            Assert.That(storm.Discharge(0, 1, 0.5f), Is.True, "the discharge was refused");
            StormArc arc = null;
            start = Time.realtimeSinceStartup;
            while (arc == null && Time.realtimeSinceStartup - start < 2f)
            {
                yield return null;
                arc = storm.arcs.FirstOrDefault(a => a.Active && a.A == 0 && a.B == 1);
            }
            Assert.That(arc, Is.Not.Null, "the discharge did not start an arc");
            int voice = arc.VoiceId;
            long startFrame = arc.StartFrame;
            while (arc.Active && Time.realtimeSinceStartup - start < 4f) yield return null;
            Assert.That(arc.Active, Is.False, "the arc did not end");
            long endFrame = arc.EndFrame;
            yield return LiveSynth.WaitRealtime(0.5f);
            bool started = arc.TryPublished(voice, false, out long publishedStart);
            bool released = arc.TryPublished(voice, true, out long publishedRelease);
            Debug.Log(Inv($"P5M19 Storm arc note: voice {voice}, started at frame {startFrame} (published {publishedStart}), ended at {endFrame} (published {publishedRelease}), {(endFrame - startFrame) / (double)arc.Synth.SampleRate:F3} s for a duration of {arc.Duration:F2} s"));
            Assert.That(started && publishedStart == startFrame, Is.True, "the note did not start at the frame of the discharge");
            Assert.That(released && publishedRelease == endFrame, Is.True, "the note did not end with the arc");

            // Four arcs at once use the four emitters, and a fifth waits until one is free.
            yield return QuietArcs(storm);
            var pairs = new[] { (0, 1), (2, 3), (4, 5), (0, 3), (1, 4) };
            foreach (var (a, b) in pairs) Assert.That(storm.Discharge(a, b, 1f), Is.True, Inv($"the discharge {a}-{b} was refused"));
            yield return null;
            yield return null;
            List<StormArc> active = storm.arcs.Where(a => a.Active).ToList();
            int emittersUsed = active.Select(a => a.emitter).Distinct().Count();
            int waitingThen = storm.Waiting;
            Debug.Log(Inv($"P5M19 Storm pool: {active.Count} arcs active on {emittersUsed} emitters, {waitingThen} waiting"));
            Assert.That(active.Count, Is.EqualTo(4), "four arcs are not playing");
            Assert.That(emittersUsed, Is.EqualTo(4), "the four arcs do not use the four emitters");
            Assert.That(active.All(a => a.VoiceId > 0), Is.True, "an arc has no note");
            Assert.That(waitingThen, Is.EqualTo(1), "the fifth discharge is not waiting");
            StormArc fifth = null;
            start = Time.realtimeSinceStartup;
            while (fifth == null && Time.realtimeSinceStartup - start < 4f)
            {
                yield return null;
                fifth = storm.arcs.FirstOrDefault(a => a.Active && a.A == 1 && a.B == 4);
            }
            Assert.That(fifth, Is.Not.Null, "the fifth discharge did not start when an emitter was free");
            Assert.That(storm.Waiting, Is.EqualTo(0), "a discharge still waits");

            // Holding an electrode charges it; letting go discharges it to the nearest of opposite polarity.
            yield return QuietArcs(storm);
            StormElectrode held = storm.electrodes[2];
            Vector3 eye = held.Tip + new Vector3(0f, 3f, -4f);
            float before = held.Charge;
            Assert.That(storm.TouchDown(5, new Ray(eye, held.Tip - eye)), Is.True, "a press on electrode 2 did not take it");
            Assert.That(held.Held, Is.True, "electrode 2 is not held");
            yield return LiveSynth.WaitRealtime(0.5f);
            float charged = held.Charge;
            int nearest = storm.NearestOpposite(2);
            long arcsBefore = storm.ArcsStarted;
            storm.TouchUp(5);
            yield return null;
            yield return null;
            StormArc touched = storm.arcs.FirstOrDefault(a => a.Active && a.A == 2 && a.B == nearest);
            Debug.Log(Inv($"P5M19 Storm touch: electrode 2 charged from {before:F2} to {charged:F2} in 0.5 s; let go, arc to electrode {nearest}: {touched != null}, current {(touched != null ? touched.StartCurrent : 0f):F2}"));
            Assert.That(charged - before, Is.GreaterThan(0.5f * storm.holdRate * 0.5f), "the held electrode did not charge");
            Assert.That(storm.ArcsStarted, Is.GreaterThan(arcsBefore), "letting go did not discharge");
            Assert.That(touched, Is.Not.Null, "the arc does not join the electrode let go and its nearest of opposite polarity");

            // Debris at energy 1: the balls strike the plates, each strike at the frame of its physics step.
            storm.autoDischarge = true;
            int hangingBefore = storm.plates.Where(p => !p.floor).Sum(p => p.Strikes);
            long sentBefore = storm.Strikes.Sent, droppedBefore = storm.Strikes.Dropped, contactsBefore = storm.ContactsStarted, arcsAtStart = storm.ArcsStarted;
            yield return LiveSynth.WaitRealtime(20f);
            storm.autoDischarge = false;
            yield return QuietArcs(storm);
            yield return LiveSynth.WaitRealtime(0.5f);
            long sent = storm.Strikes.Sent - sentBefore;
            int hanging = storm.plates.Where(p => !p.floor).Sum(p => p.Strikes) - hangingBefore;
            // A ball may still be settling: a strike of the last 20 ms has not sounded yet, so the strikes sent by now are checked a moment later.
            yield return LiveSynth.WaitRealtime(0.25f);
            int since = (int)(storm.Strikes.Sent - sentBefore - sent);
            // The floor is struck many times a second and holds its last 64 Struck events: check the latest strikes only.
            int checkedStrikes = 0, missed = 0, outside = 0;
            double maxOffset = 0;
            for (int back = since; back < since + Math.Min(sent, 40); back++)
            {
                StepStrikes.Record r = storm.Strikes.Latest(back);
                if (r.frame < 0) continue;
                checkedStrikes++;
                maxOffset = Math.Max(maxOffset, r.offset);
                if (r.offset <= 0 || r.offset > Time.maximumDeltaTime) outside++;
                if (!storm.plates[r.source].StruckAt(r.frame)) missed++;
            }
            long late = storm.plates.Sum(p => p.Resonator.TryQuery(out SynthQuery q) ? q.latest.eventsLate : 0);
            Debug.Log(Inv($"P5M19 Storm debris, 20 s at energy 1: {storm.ArcsStarted - arcsAtStart} arcs, {sent} strikes sent ({hanging} on the hanging plates), {storm.Strikes.Dropped - droppedBefore} dropped, {storm.ContactsStarted - contactsBefore} floor contacts started; {checkedStrikes} checked, {missed} not struck at their frame, {outside} offsets outside the frame (largest {maxOffset * 1000:F1} ms); late on the plates {late}"));
            Assert.That(late, Is.EqualTo(0), "events late on the plates");
            Assert.That(sent, Is.GreaterThan(20), "the debris barely struck in 20 s at energy 1");
            Assert.That(hanging, Is.GreaterThan(0), "the balls never struck a hanging plate");
            Assert.That(storm.ContactsStarted - contactsBefore, Is.GreaterThan(0), "no ball scraped the floor");
            Assert.That(storm.Strikes.Dropped - droppedBefore, Is.EqualTo(0), "strikes were dropped");
            Assert.That(checkedStrikes, Is.GreaterThan(10), "too few strikes to check");
            Assert.That(missed, Is.EqualTo(0), "a plate was not struck at the frame sent");
            Assert.That(outside, Is.EqualTo(0), "a strike's offset is outside its frame");

            // Coil: the arcs' pitches are notes of the scale, and the arc emitters share the tempo.
            storm.director.SetMood(1);
            storm.autoDischarge = true;
            yield return LiveSynth.WaitRealtime(2.5f);
            Assert.That(storm.director.Mood.TryValue(Storm.TempoValue, 0f, out float tempo) && tempo > 0f, Is.True, "Coil has no tempo");
            foreach (StormArc a in storm.arcs)
            {
                Assert.That(a.Synth.GetParameterTarget(WavetableParam.Tempo), Is.EqualTo(tempo), a.name + ": tempo");
                Assert.That(a.Synth.GetParameterTarget(WavetableParam.Modulator1Sync), Is.EqualTo(1f), a.name + ": modulator sync");
            }
            int stepped = 0, offScale = 0;
            start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 4f)
            {
                yield return null;
                foreach (StormArc a in storm.arcs)
                {
                    if (!a.Active || a.VoiceId <= 0 || !a.Synth.TryGetVoiceOffset(a.VoiceId, WavetableDestination.Pitch, out float offset)) continue;
                    float note = a.BaseNote + offset;
                    stepped++;
                    if (Mathf.Abs(note - Mathf.Round(note)) > 1e-3f || storm.NearestScaleNote(note) != Mathf.Round(note)) offScale++;
                }
            }
            Debug.Log(Inv($"P5M19 Storm Coil: {stepped} readings, {offScale} off the scale; tempo {tempo:F0}"));
            Assert.That(stepped, Is.GreaterThan(100), "too few readings in Coil");
            Assert.That(offScale, Is.EqualTo(0), "an arc sounds a note off the scale in Coil");
            EnvironmentChecks.NothingLateOrNonFinite(emitters, "Storm");
        }

        /// <summary>
        /// Phase 5, M19: <c>Storm</c> plays: the kit's checks (every emitter reports; an arc emitter
        /// and a plate sound live as offline), the arcs' offsets are the mapping of their length,
        /// jitter and current, an arc's note starts at the frame of its discharge and ends with it,
        /// four arcs use the four emitters and a fifth waits, a held electrode charges and discharges
        /// when let go, the debris strikes the plates at the frames of its steps, and Coil keeps the
        /// arcs on its scale.
        /// </summary>
        [UnityTest, Category("SoundLive"), Timeout(300000)] // Phase 5, M19
        public IEnumerator StormWorks()
        {
            Open("Storm");
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            yield return Check(CheckStorm);
            yield return new ExitPlayMode();
            Close("Storm");
        }

        static IEnumerator MeasureStormAtFull()
        {
            Storm storm = FindStorm();
            List<SoundEmitter> emitters = storm.director.emitters;
            var listener = Object.FindAnyObjectByType<AudioListener>();
            Assert.That(listener, Is.Not.Null, "no listener");
            MixMeter meter = listener.gameObject.AddComponent<MixMeter>();
            const float Minutes = 5f;
            var lines = new List<string>();
            var failures = new List<string>();
            for (int mood = 0; mood < storm.director.moods.Count; mood++)
            {
                storm.director.SetMood(mood);
                storm.director.energy = 1f;
                yield return LiveSynth.WaitRealtime(5f);
                long[] limitedBefore = emitters.Select(e => e.generator.LatestReport.limitedFrames).ToArray();
                long[] nonFiniteBefore = emitters.Select(e => e.generator.LatestReport.nonFiniteResets).ToArray();
                float[] peaks = new float[emitters.Count];
                long arcsBefore = storm.ArcsStarted, strikesBefore = storm.Strikes.Sent;
                int mostActive = 0;
                float worstFrame = 0f, frameSum = 0f;
                int frames = 0;
                meter.Restart();
                float start = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - start < Minutes * 60f)
                {
                    yield return null;
                    frames++;
                    frameSum += Time.unscaledDeltaTime;
                    worstFrame = Mathf.Max(worstFrame, Time.unscaledDeltaTime);
                    mostActive = Mathf.Max(mostActive, storm.arcs.Count(a => a.Active));
                    for (int i = 0; i < emitters.Count; i++) peaks[i] = Mathf.Max(peaks[i], emitters[i].generator.LatestReport.peak);
                }
                int sampleRate = AudioSettings.outputSampleRate;
                var perEmitter = new List<string>();
                for (int i = 0; i < emitters.Count; i++)
                {
                    SynthReport r = emitters[i].generator.LatestReport;
                    long limited = r.limitedFrames - limitedBefore[i], nonFinite = r.nonFiniteResets - nonFiniteBefore[i];
                    perEmitter.Add(Inv($"{emitters[i].name} peak {peaks[i]:F3}, limited {limited / (double)sampleRate:F2} s"));
                    if (nonFinite > 0) failures.Add(Inv($"{storm.director.Mood.name}: {emitters[i].name} had {nonFinite} non-finite resets"));
                }
                string line = Inv($"{storm.director.Mood.name} at energy 1 for {Minutes:F0} min: {storm.ArcsStarted - arcsBefore} arcs (at most {mostActive} at once), {storm.Strikes.Sent - strikesBefore} strikes; mix peak {meter.Peak:F3} ({20f * Mathf.Log10(Mathf.Max(meter.Peak, 1e-9f)):F1} dBFS), {meter.OverFull} samples at or past full scale, {meter.NonFinite} non-finite in {meter.Frames} frames; frames mean {frameSum / Mathf.Max(frames, 1) * 1000f:F1} ms, worst {worstFrame * 1000f:F1} ms; ") + string.Join("; ", perEmitter);
                lines.Add(line);
                Debug.Log("P5M19 Storm rule 6: " + line);
                if (meter.NonFinite > 0) failures.Add(storm.director.Mood.name + ": the mix had non-finite samples");
            }
            Object.Destroy(meter);
            EnvironmentChecks.NothingLateOrNonFinite(emitters, "Storm");
            System.IO.Directory.CreateDirectory("Temp/P5M19");
            System.IO.File.WriteAllLines("Temp/P5M19/storm-rule6.txt", lines);
            Assert.That(failures, Is.Empty, "non-finite samples at energy 1");
        }

        /// <summary>
        /// Phase 5, M19, rule 6: five minutes of <c>Storm</c> at energy 1 in each mood: no non-finite
        /// sample in the mix or any emitter; the mix's peak, the samples at full scale, each emitter's
        /// peak and the time its limiter acted reported (the depth of the limiter's reduction is not
        /// in the live report). About sixteen minutes; written to <c>Temp/P5M19/storm-rule6.txt</c>.
        /// </summary>
        [UnityTest, Explicit, Category("SoundLong"), Timeout(1500000)] // Phase 5, M19
        public IEnumerator StormAtFullEnergyStaysFinite()
        {
            Open("Storm");
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            yield return Check(MeasureStormAtFull);
            yield return new ExitPlayMode();
            Close("Storm");
        }

        static IEnumerator MeasureStormMoods()
        {
            Storm storm = FindStorm();
            var listener = Object.FindAnyObjectByType<AudioListener>();
            Assert.That(listener, Is.Not.Null, "no listener");
            MixTap tap = listener.gameObject.AddComponent<MixTap>();
            int sampleRate = AudioSettings.outputSampleRate;
            const float Seconds = 30f;
            // M19's check: every mood's mix against the Charged band at energy 1, Static's too (its
            // patches are Flowing, §5.14; the scene they make at full energy is charged: centroid
            // 3988 Hz at M21). At energy 0 the mix is mostly the hum: described and reported, not
            // held to the band.
            string[] expected = { "Charged", "Charged", "Charged" };
            var lines = new List<string>();
            var failures = new List<string>();
            for (int mood = 0; mood < storm.director.moods.Count; mood++)
            {
                foreach (float energy in new[] { 0f, 1f })
                {
                    storm.director.SetMood(mood);
                    storm.director.energy = energy;
                    yield return LiveSynth.WaitRealtime(10f);
                    long arcsBefore = storm.ArcsStarted, strikesBefore = storm.Strikes.Sent;
                    tap.Begin((int)(sampleRate * Seconds));
                    float start = Time.realtimeSinceStartup;
                    while (!tap.Full && Time.realtimeSinceStartup - start < Seconds + 5f) yield return null;
                    Assert.That(tap.Full, Is.True, "the mix was not captured");
                    tap.AddBuses();
                    SoundDescription d = SoundDescriptors.Describe(tap.left, tap.right, null, sampleRate);
                    bool calm = d.roughness < FactoryPatchTests.CalmRoughness && d.centroidHz <= FactoryPatchTests.CalmMaxCentroidHz;
                    bool charged = d.roughness >= FactoryPatchTests.ChargedRoughness || d.centroidHz >= FactoryPatchTests.ChargedMinCentroidHz;
                    string band = calm ? "Calm" : charged ? "Charged" : "Flowing";
                    bool held = energy >= 1f && mood < expected.Length;
                    string want = held ? expected[mood] : band;
                    string line = Inv($"{storm.director.Mood.name} at energy {energy:F0}: {d}; arcs {storm.ArcsStarted - arcsBefore}, strikes {storm.Strikes.Sent - strikesBefore}; {band}") + (held ? " (" + want + " expected)" : " (reported)");
                    lines.Add(line);
                    Debug.Log("P5M19 Storm mix: " + line);
                    if (band != want) failures.Add(line);
                    if (d.nonFinite > 0) failures.Add(line + " (non-finite)");
                }
            }
            Object.Destroy(tap);
            System.IO.Directory.CreateDirectory("Temp/P5M19");
            System.IO.File.WriteAllLines("Temp/P5M19/storm-descriptors.txt", lines);
            Assert.That(failures, Is.Empty, "outside the expected band");
        }

        /// <summary>
        /// Phase 5, M19: thirty seconds of <c>Storm</c>'s mix in each mood at energy 0 and 1, described;
        /// at energy 1 held to the Charged band in every mood (M19's check; FactoryPatchTests). About
        /// four minutes; written to <c>Temp/P5M19/storm-descriptors.txt</c>.
        /// </summary>
        [UnityTest, Explicit, Category("SoundLong"), Timeout(600000)] // Phase 5, M19
        public IEnumerator StormMoodsHoldTheirBands()
        {
            Open("Storm");
            CaptureBuses();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            yield return Check(MeasureStormMoods);
            yield return new ExitPlayMode();
            Close("Storm");
        }
    }
}
