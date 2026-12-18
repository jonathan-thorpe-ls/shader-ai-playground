// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.9, M10), on the pattern of ResonatorHostTests.cs.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Tests;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using W = Sonosthesia.Sound.Engine.WavetableParam;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// The wavetable synthesizer on its live host, <see cref="WavetableSynthGenerator"/> (phase 5
    /// plan §5.9, M10): live equals offline on both input paths, no allocation on the audio thread,
    /// the safety stage, held notes across a reset, the inputs on the note base, the tables'
    /// memory, the block cost. Live tests enter Play Mode themselves; run them with the machine
    /// unlocked.
    /// </summary>
    public unsafe class WavetableHostTests
    {
        static string Inv(FormattableString s) => FormattableString.Invariant(s);

        /// <summary>The factory tables named, as imported, in a set made in memory.</summary>
        internal static WavetableSet FactorySet(params string[] names)
        {
            var set = ScriptableObject.CreateInstance<WavetableSet>();
            set.tables = names.Select(n => AssetDatabase.LoadAssetAtPath<WavetableAsset>($"Assets/Wavetables/{n}.wavetable")).ToArray();
            foreach (WavetableAsset a in set.tables) Assert.That(a != null && a.IsValid, Is.True, "a factory table is not imported");
            return set;
        }

        static readonly string[] Tables = { "Basics", "Vowels", "Bell", "Fold" };

        static (GameObject listener, WavetableSynthGenerator synth, SynthState state) Create(Action<WavetableSynthGenerator> configure = null)
        {
            var listener = new GameObject("Listener", typeof(AudioListener));
            var go = new GameObject("Wavetable");
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var synth = go.AddComponent<WavetableSynthGenerator>();
            synth.tables = FactorySet(Tables);
            var state = go.AddComponent<SynthState>();
            configure?.Invoke(synth);
            go.SetActive(true);
            return (listener, synth, state);
        }

        static void Destroy(GameObject listener, WavetableSynthGenerator synth)
        {
            if (synth != null) Object.Destroy(synth.gameObject);
            if (listener != null) Object.Destroy(listener);
        }

        /// <summary>The recorded events rendered offline with the instance's initial values, its tables and its limiter, clamped as the safety stage does.</summary>
        public static (float[] left, float[] right) RenderOffline(WavetableSynthGenerator synth, IReadOnlyList<SynthEvent> events, int frames, int sampleRate)
        {
            var bank = new WavetableDescriptor[synth.tables.Count];
            for (int i = 0; i < bank.Length; i++) WavetableStore.Acquire(synth.tables.tables[i], out bank[i]);
            try
            {
                var (left, right) = OfflineRenderer.RenderWavetable(events, frames, bank, 256, sampleRate, synth.seed, true, null, ptr =>
                {
                    var s = (WavetableSynth*)ptr;
                    for (int p = 0; p < WavetableParameters.Count; p++) s->Initialise((WavetableParam)p, synth.InitialValues[p]);
                });
                for (int i = 0; i < frames; i++)
                {
                    left[i] = Math.Max(-1f, Math.Min(1f, left[i]));
                    right[i] = Math.Max(-1f, Math.Min(1f, right[i]));
                }
                return (left, right);
            }
            finally
            {
                foreach (WavetableAsset a in synth.tables.tables) WavetableStore.Release(a);
            }
        }

        static int FirstDifference(float[] a, float[] b)
        {
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return i;
            return -1;
        }

        static void Capture(WavetableSynthGenerator s, float seconds)
        {
            s.captureFrames = (int)(48000 * seconds);
            s.captureBlocks = 4096;
            s.recordEvents = true;
            // Streams are sent "now" from the main thread; a margin as the other hosts' stream tests take.
            s.latencyFrames *= 2;
            s.directLatencyFrames *= 2;
        }

        /// <summary>A patch with two oscillators, a filter, an LFO on the position and some reverb: enough to hear every path.</summary>
        static void Configure(WavetableSynthGenerator s)
        {
            SynthPatch p = s.initialPatch;
            void Set(W parameter, float value) => p.SetEntry(parameter.ToString(), WavetableParameters.Spec(parameter).Clamp(value));
            Set(W.Osc1Table, 0f);
            Set(W.Osc1Position, 0.4f);
            Set(W.Osc2Table, 1f);
            Set(W.Osc2Level, 0.5f);
            Set(W.Osc2Pitch, 7f);
            Set(W.Filter1Type, (int)WavetableFilterType.LowPass24);
            Set(W.Filter1Cutoff, 2500f);
            Set(W.ReverbOn, 1f);
            Set(W.ReverbMix, 0.2f);
            Set(W.MasterGainDb, -18f);
        }

        /// <summary>
        /// Notes, expressions, a stream of one note's position, a stream of a macro, parameter
        /// moves and a table chosen while notes sound (from a table not chosen before): the live
        /// output equals the offline render of the recorded events on both channels, on both input
        /// paths, and <see cref="SynthState"/> saw the notes.
        /// </summary>
        [UnityTest, Category("P5M10")]
        public IEnumerator LiveNotesStreamsAndParametersEqualOffline([Values] SynthInputPath path)
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, state) = Create(s =>
            {
                Capture(s, 8f);
                s.inputPath = path;
                Configure(s);
            });
            int started = 0, maxVoices = 0;
            state.VoiceStarted += _ => started++;
            yield return LiveSynth.WaitRealtime(0.3f);

            float[] noteTimes = { 0.2f, 0.9f, 1.6f, 2.4f, 3.1f };
            float[] pitches = { 48f, 55f, 60f, 64f, 67f };
            var ids = new int[noteTimes.Length];
            for (int i = 0; i < ids.Length; i++) ids[i] = -1;
            bool tableChanged = false, cutoffMoved = false;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 5.5f)
            {
                yield return null;
                float t = Time.realtimeSinceStartup - start;
                for (int i = 0; i < ids.Length; i++)
                {
                    if (ids[i] < 0 && t >= noteTimes[i]) ids[i] = synth.NoteOn(pitches[i], 0.7f);
                    if (ids[i] > 0 && t >= noteTimes[i] + 1.5f)
                    {
                        synth.NoteOff(ids[i]);
                        ids[i] = 0;
                    }
                    if (ids[i] > 0)
                    {
                        synth.StreamVoiceParameter(ids[i], WavetableDestination.Position, 0.3f * Mathf.Sin(3f * t + i));
                        if (i == 1) synth.SetNoteExpression(ids[i], NoteExpression.X, Mathf.Sin(t));
                    }
                }
                synth.StreamParameter(W.Macro1, 0.5f + 0.5f * Mathf.Sin(t));
                if (!cutoffMoved && t >= 1.2f)
                {
                    synth.SetParameter(W.Filter1Cutoff, 900f);
                    cutoffMoved = true;
                }
                if (!tableChanged && t >= 2.0f)
                {
                    synth.SetParameter(W.Osc1Table, 2f);
                    tableChanged = true;
                }
                maxVoices = Math.Max(maxVoices, state.Voices.Count(v => v.voiceId > 0 && v.stage != EnvelopeStage.Idle));
            }

            Assert.That(synth.TryQuery(out SynthQuery query), Is.True, "no generator instance");
            Assert.That(synth.DirectActive, Is.EqualTo(path == SynthInputPath.Direct));
            var (liveLeft, liveRight) = LiveSynth.ReadStereo(query);
            var events = new List<SynthEvent>(synth.RecordedEvents);
            long late = query.latest.eventsLate;
            var (left, right) = RenderOffline(synth, events.Where(e => e.time < liveLeft.Length).ToList(), liveLeft.Length, query.sampleRate);
            Destroy(listener, synth);
            yield return new ExitPlayMode();

            int firstLeft = FirstDifference(liveLeft, left), firstRight = FirstDifference(liveRight, right);
            int streams = events.Count(e => e.kind == SynthEventKind.VoiceParameter);
            int ramps = events.Count(e => e.kind == SynthEventKind.RampParameter);
            Debug.Log(Inv($"P5M10 wavetable live against offline ({path}): {liveLeft.Length} frames, {events.Count} events ({streams} voice streams, {ramps} ramps), late {late}; ") +
                      Inv($"first difference left {firstLeft}, right {firstRight}; RMS {SignalAnalysis.Rms(liveLeft):E3}; started {started}, at most {maxVoices} voices"));
            Assert.That(late, Is.EqualTo(0), "events arrived after their time");
            Assert.That(streams, Is.GreaterThan(100));
            Assert.That(SignalAnalysis.Rms(liveLeft), Is.GreaterThan(1e-3));
            Assert.That(firstLeft, Is.EqualTo(-1), $"left differs from offline from frame {firstLeft}");
            Assert.That(firstRight, Is.EqualTo(-1), $"right differs from offline from frame {firstRight}");
            Assert.That(started, Is.EqualTo(noteTimes.Length), "the state saw every note start");
            Assert.That(maxVoices, Is.GreaterThanOrEqualTo(2));
        }

        /// <summary>A forced non-finite sample (a poisoned limiter) is caught by the safety stage: the engine resets and plays on.</summary>
        [UnityTest, Category("P5M10")]
        public IEnumerator NonFiniteSampleResetsTheWavetableSynth()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var (listener, synth, _) = Create(s =>
            {
                s.captureFrames = 48000 * 4;
                s.PoisonNextInstance = true;
                Configure(s);
            });
            yield return LiveSynth.WaitRealtime(0.5f);
            Assert.That(synth.TryQuery(out SynthQuery first), Is.True, "no generator instance");
            long resets = first.latest.nonFiniteResets;
            int id = synth.NoteOn(57f, 0.8f);
            yield return LiveSynth.WaitRealtime(1f);
            Assert.That(synth.TryQuery(out SynthQuery q), Is.True);
            var (left, right) = LiveSynth.ReadStereo(q);
            long resetsAfter = q.latest.nonFiniteResets;
            synth.NoteOff(id);
            Destroy(listener, synth);
            yield return new ExitPlayMode();

            int nonFinite = left.Count(v => !float.IsFinite(v)) + right.Count(v => !float.IsFinite(v));
            float[] tail = left.Skip(Math.Max(0, left.Length - 24000)).ToArray();
            Debug.Log(Inv($"P5M10 safety stage: resets {resets} before the note, {resetsAfter} at the end; non-finite samples in the capture {nonFinite}; ") +
                      Inv($"RMS of the last 0.5 s {SignalAnalysis.Rms(tail):E3}"));
            Assert.That(resets, Is.EqualTo(1), "the safety stage did not reset the poisoned engine once");
            Assert.That(resetsAfter, Is.EqualTo(resets), "it kept resetting after the first");
            Assert.That(nonFinite, Is.EqualTo(0));
            Assert.That(SignalAnalysis.Rms(tail), Is.GreaterThan(1e-4), "no sound after the reset");
        }

        /// <summary>
        /// Held notes continue across an audio reset (phase 3, M12, on the note base): two notes held
        /// through <c>AudioSettings.Reset</c> are played again on the new instance, and its tables
        /// are in the new bank; the old bank's tables are released once the old instance let go.
        /// </summary>
        [UnityTest, Category("P5M10")]
        public IEnumerator HeldNotesAndTablesSurviveAnAudioReset()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var (listener, synth, state) = Create(s =>
            {
                s.captureFrames = 48000 * 3;
                Configure(s);
            });
            yield return LiveSynth.WaitRealtime(0.4f);
            int a = synth.NoteOn(52f, 0.7f), b = synth.NoteOn(59f, 0.7f);
            yield return LiveSynth.WaitRealtime(0.5f);
            int referencesBefore = WavetableStore.References(synth.tables.tables[0]);
            AudioSettings.Reset(AudioSettings.GetConfiguration());
            yield return LiveSynth.WaitRealtime(1.5f);
            Assert.That(synth.TryQuery(out SynthQuery q), Is.True, "no instance after the reset");
            var (left, _) = LiveSynth.ReadStereo(q);
            long restarted = synth.RestartedNotes;
            int held = synth.HeldNoteCount, banks = synth.BanksHeld;
            int referencesAfter = WavetableStore.References(synth.tables.tables[0]);
            int sounding = state.Voices.Count(v => v.voiceId == a || v.voiceId == b);
            synth.NoteOff(a);
            synth.NoteOff(b);
            WavetableAsset first = synth.tables.tables[0];
            Destroy(listener, synth);
            yield return LiveSynth.WaitRealtime(0.3f);
            int referencesAtEnd = WavetableStore.References(first);
            yield return new ExitPlayMode();

            float[] tail = left.Skip(Math.Max(0, left.Length - 24000)).ToArray();
            Debug.Log(Inv($"P5M10 reset: restarted {restarted}, held {held}, sounding after {sounding}, banks held {banks}; ") +
                      Inv($"references to the first table before {referencesBefore}, after {referencesAfter}, after the component went {referencesAtEnd}; RMS after {SignalAnalysis.Rms(tail):E3}"));
            Assert.That(restarted, Is.EqualTo(2));
            Assert.That(held, Is.EqualTo(2));
            Assert.That(sounding, Is.EqualTo(2), "the state shows both notes on the new instance");
            Assert.That(SignalAnalysis.Rms(tail), Is.GreaterThan(1e-4));
            Assert.That(referencesBefore, Is.EqualTo(1));
            Assert.That(referencesAfter, Is.EqualTo(1), "the old bank's tables were released, the new bank holds them once");
            Assert.That(banks, Is.EqualTo(1));
            Assert.That(referencesAtEnd, Is.EqualTo(0), "the tables' memory was released with the component");
        }

        /// <summary>
        /// Ten seconds of four notes with streams, under the Profiler: no allocation on the thread
        /// that runs the wavetable synth's <c>Process</c>; and the live block cost from the block
        /// records (Process start to end), logged and bounded at a quarter of a block's duration.
        /// </summary>
        [UnityTest, Category("P5M10"), Category("P5Cost")]
        public IEnumerator AudioThreadDoesNotAllocateAndTheBlockCostIsSmall()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, state) = Create(s =>
            {
                s.captureBlocks = 4096;
                Configure(s);
            });
            state.bands = true;
            yield return LiveSynth.WaitRealtime(0.3f);
            var counter = new AllocationCounter("WavetableSynthRealtime");
            counter.Start();
            var ids = new List<int>();
            foreach (float p in new[] { 48f, 55f, 60f, 64f }) ids.Add(synth.NoteOn(p, 0.6f));
            float start = Time.realtimeSinceStartup, lastCollect = 0f;
            while (Time.realtimeSinceStartup - start < 10f)
            {
                yield return null;
                float t = Time.realtimeSinceStartup - start;
                for (int c = 0; c < ids.Count; c++)
                {
                    synth.StreamVoiceParameter(ids[c], WavetableDestination.Position, 0.4f * Mathf.Sin(t + c));
                    synth.StreamVoiceParameter(ids[c], WavetableDestination.Cutoff, Mathf.Sin(0.7f * t + c));
                }
                synth.StreamParameter(W.Macro2, 0.5f + 0.5f * Mathf.Sin(t));
                if (t - lastCollect > 2f)
                {
                    lastCollect = t;
                    counter.Collect();
                }
            }
            counter.Stop();
            foreach (int id in ids) synth.NoteOff(id);
            Assert.That(synth.TryQuery(out SynthQuery q), Is.True);
            SynthBlockRecord[] blocks = LiveSynth.ReadBlocks(q);
            int bufferFrames = q.bufferFrameCount;
            int sampleRate = q.sampleRate;
            Destroy(listener, synth);
            yield return new ExitPlayMode();

            var costs = blocks.Where(b => b.voicesActive > 0).Select(b => LiveSynth.TicksToMicroseconds(b.endTicks - b.startTicks)).ToList();
            double blockMicroseconds = 1e6 * bufferFrames / sampleRate;
            double median = LiveSynth.Percentile(costs, 50), p99 = LiveSynth.Percentile(costs, 99), max = costs.Count > 0 ? costs.Max() : 0;
            Debug.Log(Inv($"P5M10 wavetable live: allocations on {counter.SynthThread}: {counter.OnSynthThread} in {counter.FramesWithSynth} of {counter.Frames} profiled frames ") +
                      Inv($"(other audio threads {counter.OnAudioThreads}); block cost over {costs.Count} blocks of {bufferFrames} frames with four notes: median {median:F1} µs, ") +
                      Inv($"99th percentile {p99:F1} µs, largest {max:F1} µs; a block lasts {blockMicroseconds:F0} µs"));
            Assert.That(counter.FramesWithSynth, Is.GreaterThan(0), "the synth's Process was not found in the Profiler frames");
            Assert.That(counter.OnSynthThread, Is.EqualTo(0), "allocation on the audio thread");
            Assert.That(costs.Count, Is.GreaterThan(500));
            Assert.That(p99, Is.LessThan(blockMicroseconds / 4), "the synth takes more than a quarter of a block");
        }

        /// <summary>
        /// Each input plays the new instrument (phase 5, M10): a sequence and the MIDI input start
        /// notes on it, and the MIDI input's bend, wheel and volume reach its parameters.
        /// </summary>
        [UnityTest, Category("P5M10")]
        public IEnumerator SequenceAndMidiPlayTheWavetableSynth()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            var fake = new FakeMidiPortSource();
            fake.Add("Fake");
            SequenceSynthInput sequence = null;
            Sonosthesia.Sound.Midi.MidiSynthInput midi = null;
            int started = 0;
            var (listener, synth, _) = Create(s =>
            {
                Configure(s);
                sequence = s.gameObject.AddComponent<SequenceSynthInput>();
                sequence.synth = s;
                midi = s.gameObject.AddComponent<Sonosthesia.Sound.Midi.MidiSynthInput>();
                midi.PortSource = fake;
                midi.synth = s;
                s.NoteStarted += (_, _, _) => started++;
            });
            yield return LiveSynth.WaitRealtime(1.2f);
            int fromSequence = started;
            sequence.enabled = false;
            yield return LiveSynth.WaitRealtime(0.3f);
            float waited = 0f;
            while (!(midi.ThreadInput != null && midi.ThreadInput.IsLive && fake.IsOpen("Fake")) && waited < 5f)
            {
                yield return null;
                waited += Time.unscaledDeltaTime;
            }
            started = 0;
            fake.Send("Fake", new byte[] { 0x90, 60, 100 });
            fake.Send("Fake", new byte[] { 0xE0, 0x7F, 0x7F });
            fake.Send("Fake", new byte[] { 0xB0, 1, 127 });
            fake.Send("Fake", new byte[] { 0xB0, 7, 127 });
            yield return LiveSynth.WaitRealtime(0.3f);
            int fromMidi = started;
            float bend = synth.GetParameterTarget(W.PitchBend);
            float wheel = synth.GetParameterTarget(W.ModWheel);
            float gain = synth.GetParameterTarget(W.MasterGainDb);
            fake.Send("Fake", new byte[] { 0x80, 60, 0 });
            yield return LiveSynth.WaitRealtime(0.2f);
            int held = synth.HeldNoteCount;
            Object.Destroy(midi);
            Destroy(listener, synth);
            yield return new ExitPlayMode();

            Debug.Log(Inv($"P5M10 inputs: the sequence started {fromSequence} notes in 1.2 s; MIDI started {fromMidi}; bend {bend:F4}, wheel {wheel:F4}, gain {gain:F2} dB; held after the note-off {held}"));
            Assert.That(fromSequence, Is.GreaterThan(5));
            Assert.That(fromMidi, Is.EqualTo(1));
            Assert.That(bend, Is.EqualTo(1f).Within(1e-4f), "full bend is the patch's range");
            Assert.That(wheel, Is.EqualTo(1f));
            Assert.That(gain, Is.EqualTo(-12f).Within(1e-4f));
            Assert.That(held, Is.EqualTo(0));
        }

        /// <summary>The patch interface: the default patch is the wavetable synth's, a subtractive one is refused, capture and apply round trip.</summary>
        [Test, Category("P5M10")]
        public void PatchesAreTheWavetableSynths()
        {
            var go = new GameObject("Wavetable");
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var synth = go.AddComponent<WavetableSynthGenerator>();
            synth.playOnEnable = false;
            try
            {
                Assert.That(synth.PatchInstrument, Is.EqualTo(SynthPatch.WavetableInstrument));
                Assert.That(synth.CreateDefaultPatch().IsWavetable, Is.True);
                LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("subtractive synth"));
                Assert.That(synth.ApplyPatch(SynthPatch.CreateDefault()), Is.False);
                synth.SetParameter(W.Osc1Position, 0.65f);
                synth.SetParameter(W.Filter1Cutoff, 1234f);
                synth.SetParameter(W.PitchBend, 0.5f);
                SynthPatch captured = synth.CapturePatch("Captured");
                Assert.That(captured.IsWavetable, Is.True);
                synth.SetParameter(W.Osc1Position, 0.1f);
                Assert.That(synth.ApplyPatch(captured), Is.True);
                Assert.That(synth.GetParameterTarget(W.Osc1Position), Is.EqualTo(0.65f));
                Assert.That(synth.GetParameterTarget(W.Filter1Cutoff), Is.EqualTo(1234f));
                Assert.That(captured.entries.Any(e => e.id == nameof(W.PitchBend)), Is.False, "a performance parameter was stored");
            }
            finally { Object.DestroyImmediate(go); }
        }

        /// <summary>The performance controls on the note base map to each instrument's parameters.</summary>
        [Test, Category("P5M10")]
        public void PerformanceControlsMapToEachInstrument()
        {
            var go = new GameObject("Both");
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var wavetable = go.AddComponent<WavetableSynthGenerator>();
            var go2 = new GameObject("Subtractive");
            go2.SetActive(false);
            go2.AddComponent<AudioSource>().playOnAwake = false;
            var subtractive = go2.AddComponent<SubtractiveSynthGenerator>();
            try
            {
                var changed = new List<PerformanceControl>();
                wavetable.PerformanceChanged += changed.Add;
                wavetable.SetPerformance(PerformanceControl.Bend, -0.5f, 7f);
                subtractive.SetPerformance(PerformanceControl.Bend, -0.5f, 7f);
                wavetable.SetPerformance(PerformanceControl.ModWheel, 0.25f);
                wavetable.SetPerformance(PerformanceControl.GainDb, -20f);
                wavetable.SetPerformance(PerformanceControl.Brightness, 3000f);
                Assert.That(wavetable.GetParameterTarget(W.PitchBend), Is.EqualTo(-0.5f), "the wavetable synth bends by its own range");
                Assert.That(subtractive.GetParameterTarget(SubtractiveParam.PitchBendSemitones), Is.EqualTo(-3.5f), "the subtractive synth by the input's");
                Assert.That(wavetable.GetPerformance(PerformanceControl.Bend, 7f), Is.EqualTo(-0.5f));
                Assert.That(subtractive.GetPerformance(PerformanceControl.Bend, 7f), Is.EqualTo(-0.5f));
                Assert.That(wavetable.GetParameterTarget(W.ModWheel), Is.EqualTo(0.25f));
                Assert.That(wavetable.GetParameterTarget(W.MasterGainDb), Is.EqualTo(-20f));
                Assert.That(wavetable.GetParameterTarget(W.Filter1Cutoff), Is.EqualTo(3000f));
                Assert.That(changed, Is.EqualTo(new[] { PerformanceControl.Bend, PerformanceControl.ModWheel, PerformanceControl.GainDb, PerformanceControl.Brightness }));
                Assert.That(wavetable.VoiceDestination(ModDestination.Cutoff), Is.EqualTo((int)WavetableDestination.Cutoff));
                Assert.That(wavetable.VoiceDestination(ModDestination.Pan), Is.EqualTo((int)WavetableDestination.Pan));
                Assert.That(wavetable.VoiceDestination(ModDestination.PulseWidth), Is.EqualTo(0));
                Assert.That(subtractive.VoiceDestination(ModDestination.PulseWidth), Is.EqualTo((int)ModDestination.PulseWidth));
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(go2);
            }
        }

        /// <summary>A text field with the keyboard focus stops the computer keyboard from playing (phase 5, M10; Backlog §7).</summary>
        [Test, Category("P5M10")]
        public void TextInputsAreRecognised()
        {
            var field = new UnityEngine.UIElements.TextField();
            var inner = UnityEngine.UIElements.UQueryExtensions.Q(field, className: UnityEngine.UIElements.TextField.inputUssClassName);
            Assert.That(KeyboardSynthInput.IsTextInput(field), Is.True);
            Assert.That(inner, Is.Not.Null);
            Assert.That(KeyboardSynthInput.IsTextInput(inner), Is.True, "the element inside the field that takes the focus");
            Assert.That(KeyboardSynthInput.IsTextInput(new UnityEngine.UIElements.FloatField()), Is.True);
            Assert.That(KeyboardSynthInput.IsTextInput(new UnityEngine.UIElements.Button()), Is.False);
            Assert.That(KeyboardSynthInput.IsTextInput(null), Is.False);
        }
    }
}
