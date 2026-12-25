// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8, M13), on the pattern of WavetableHostTests.cs.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Tests;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using Unity.Scripting.LifecycleManagement;
using static Sonosthesia.Sound.Tests.SoundChecks;
using Object = UnityEngine.Object;
using P = Sonosthesia.Sound.Engine.SemiModularParameters;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// The semi-modular instrument on its live host (phase 8, M13): live equals offline on both
    /// input paths with modules, envelopes and a patch changed while notes sound; no allocation on the
    /// audio thread; the safety stage; held notes across a reset; and how it is stored.
    /// </summary>
    [NoAutoStaticsCleanup]
    public unsafe class SemiModularHostTests
    {
        static readonly string[] Tables = { "Basics", "Vowels", "Bell", "Fold" };

        static SampleSet Samples()
        {
            var set = ScriptableObject.CreateInstance<SampleSet>();
            set.samples = new[]
            {
                SampleAsset.Create("Sine", SampleTestBank.Looped(SampleTestBank.Tone(100, h => h == 1 ? 0.8 : 0))),
                SampleAsset.Create("Rich", SampleTestBank.Looped(SampleTestBank.Tone(100, h => h <= 8 ? 0.8 / h : 0))),
            };
            return set;
        }

        static (GameObject listener, SemiModularSynthGenerator synth, NoteSynthState state) Create(Action<SemiModularSynthGenerator> configure = null)
        {
            var listener = new GameObject("Listener", typeof(AudioListener));
            var go = new GameObject("Semi-Modular");
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var synth = go.AddComponent<SemiModularSynthGenerator>();
            synth.tables = WavetableHostTests.FactorySet(Tables);
            synth.samples = Samples();
            var state = go.AddComponent<NoteSynthState>();
            configure?.Invoke(synth);
            go.SetActive(true);
            return (listener, synth, state);
        }

        static void Destroy(GameObject listener, SemiModularSynthGenerator synth)
        {
            if (synth != null) Object.Destroy(synth.gameObject);
            if (listener != null) Object.Destroy(listener);
        }

        static void Set(SemiModularSynthGenerator s, string id, float value) => Assert.That(s.TrySetParameter(id, value), Is.True, id);
        static int Slot(string name) => SemiModularPatches.SlotNamed(name);

        static void Configure(SemiModularSynthGenerator s)
        {
            s.SetModule(Slot("B"), ModuleType.Sample);
            s.SetModule(Slot("A1"), ModuleType.Filter);
            s.SetModule(Slot("N1"), ModuleType.InsertPhaser);
            s.SetModule(Slot("O3"), ModuleType.Reverb);
            Set(s, "A.Position", 0.4f);
            Set(s, "B.Sample", 1);
            Set(s, "LevelB", 0.5f);
            Set(s, "A1.Cutoff", 1500f);
            Set(s, "O3.Mix", 0.2f);
            Set(s, "MasterGainDb", -18f);
            Set(s, "Route1Source", (float)SemiModularSource.Macro1);
            Set(s, "Route1Destination", (float)SemiModularDestination.A1Cell1);
            Set(s, "Route1Amount", 0.3f);
        }

        static SynthPatch Another()
        {
            var values = SemiModularPatches.Defaults();
            SemiModularPatches.SetModule(values, Slot("A"), ModuleType.Fm);
            SemiModularPatches.SetModule(values, Slot("A1"), ModuleType.Ladder);
            SemiModularPatches.SetModule(values, Slot("O1"), ModuleType.Chorus);
            values[P.MasterGainDb] = -20f;
            ParamTable table = SemiModularPatches.Table(SemiModularPatches.ModulesIn(values));
            Assert.That(table.TryFind("A.Table", out int p), Is.True);
            values[p] = 3f;
            var envelopes = SemiModularPatches.ResolveEnvelopes(new SynthPatch());
            envelopes[0].SetPoint(1, 0.3f, 1f);
            return SemiModularPatches.Capture(values, table, envelopes, WavetableHostTests.FactorySet(Tables), null, "Another");
        }

        [UnityTest, Category("SoundLive")]
        public IEnumerator LiveNotesModulesEnvelopesAndAPatchEqualOffline([Values] SynthInputPath path)
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, state) = Create(s =>
            {
                s.captureFrames = 48000 * 8;
                s.captureBlocks = 4096;
                s.recordEvents = true;
                s.latencyFrames *= 2;
                s.directLatencyFrames *= 2;
                s.inputPath = path;
                Configure(s);
            });
            int started = 0;
            state.VoiceStarted += _ => started++;
            yield return LiveSynth.WaitRealtime(0.3f);
            float[] initial = Enumerable.Range(0, P.Count).Select(synth.GetParameterTarget).ToArray();
            EnvelopeShape[] initialShapes = Enumerable.Range(0, P.Envelopes).Select(synth.GetEnvelope).ToArray();
            // The shapes in the order they are sent, which is the order of their cells: fewer than there are cells.
            var sent = new List<EnvelopeShape>();
            synth.EnvelopeChanged += k => { if (synth.RecordedEvents.Count(e => e.kind == SynthEventKind.EnvelopeShape) > sent.Count) sent.Add(synth.GetEnvelope(k)); };

            float[] noteTimes = { 0.2f, 0.9f, 1.6f, 2.4f, 3.1f, 4f };
            var ids = Enumerable.Repeat(-1, noteTimes.Length).ToArray();
            int step = 0;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 6f)
            {
                yield return null;
                float t = Time.realtimeSinceStartup - start;
                for (int i = 0; i < ids.Length; i++)
                {
                    if (ids[i] < 0 && t >= noteTimes[i]) ids[i] = synth.NoteOn(45 + 5 * i, 0.7f);
                    if (ids[i] > 0 && t >= noteTimes[i] + 1.5f)
                    {
                        synth.NoteOff(ids[i]);
                        ids[i] = 0;
                    }
                    if (ids[i] > 0) synth.StreamVoiceParameter(ids[i], SemiModularDestination.A1Cell1, Mathf.Sin(3f * t + i));
                }
                synth.StreamParameter(P.Macro1, 0.5f + 0.5f * Mathf.Sin(t));
                if (step == 0 && t >= 1f)
                {
                    step++;
                    synth.SetModule(Slot("A1"), ModuleType.LoopFilter);
                    Set(synth, "A.Table", 2); // not chosen before
                }
                if (step == 1 && t >= 1.8f)
                {
                    step++;
                    synth.SetModule(Slot("C"), ModuleType.Grains);
                    EnvelopeShape shape = synth.GetEnvelope(2);
                    shape.SetPoint(1, 0.4f, 0.7f);
                    synth.SetEnvelope(2, shape);
                }
                if (step == 2 && t >= 2.8f)
                {
                    step++;
                    Assert.That(synth.ApplyPatch(Another()), Is.True);
                    // A patch sends every envelope that differs before it tells of any.
                    sent.Clear();
                    sent.Add(default);
                }
            }
            Assert.That(synth.TryQuery(out SynthQuery query), Is.True, "no generator instance");
            Assert.That(synth.DirectActive, Is.EqualTo(path == SynthInputPath.Direct));
            var (liveLeft, liveRight) = LiveSynth.ReadStereo(query);
            var events = new List<SynthEvent>(synth.RecordedEvents);
            long late = query.latest.eventsLate, dropped = query.latest.eventsDropped;
            Assert.That(synth.CurrentPatch.name, Is.EqualTo("Another"));

            // What was sent, in the order of the cells: envelope 3 at 1.8 s, then the patch's two.
            EnvelopeShape third = initialShapes[2];
            third.SetPoint(1, 0.4f, 0.7f);
            List<SynthEvent> shapeEvents = events.Where(e => e.kind == SynthEventKind.EnvelopeShape).ToList();
            Assert.That(shapeEvents.Select(e => ((int)e.parameter, (int)e.value0)), Is.EqualTo(new[] { (2, 0), (0, 1), (2, 2) }));
            var shapes = new[] { third, synth.GetEnvelope(0), synth.GetEnvelope(2) };

            var left = new float[liveLeft.Length];
            var right = new float[liveLeft.Length];
            Offline(synth, query.sampleRate, initial, initialShapes, shapes, events, left, right);
            Destroy(listener, synth);
            yield return new ExitPlayMode();

            int firstLeft = FirstDifference(liveLeft, left), firstRight = FirstDifference(liveRight, right);
            Debug.Log(Inv($"P8M13 semi-modular live against offline ({path}): {liveLeft.Length} frames, {events.Count} events, late {late}, dropped {dropped}; ") +
                      Inv($"first difference left {firstLeft}, right {firstRight}; RMS {SignalAnalysis.Rms(liveLeft):E3}; started {started}"));
            Assert.That(late, Is.Zero, "events arrived after their time");
            Assert.That(dropped, Is.Zero);
            Assert.That(SignalAnalysis.Rms(liveLeft), Is.GreaterThan(1e-3));
            Assert.That(firstLeft, Is.EqualTo(-1), $"left differs from offline from frame {firstLeft}");
            Assert.That(firstRight, Is.EqualTo(-1), $"right differs from offline from frame {firstRight}");
            Assert.That(started, Is.EqualTo(noteTimes.Length), "the state saw every note start");
        }

        static void Offline(SemiModularSynthGenerator synth, float sampleRate, float[] initial, EnvelopeShape[] initialShapes, EnvelopeShape[] shapes, List<SynthEvent> events, float[] left, float[] right)
        {
            var bank = new WavetableDescriptor[Tables.Length];
            var samples = new SampleDescriptor[2];
            for (int i = 0; i < bank.Length; i++) WavetableStore.Acquire(synth.tables.tables[i], out bank[i]);
            for (int i = 0; i < samples.Length; i++) SampleStore.Acquire(synth.samples.samples[i], out samples[i]);
            SemiModularSynth* offline = SemiModularSynth.Create(sampleRate, synth.seed);
            fixed (WavetableDescriptor* t = bank)
            fixed (SampleDescriptor* s = samples)
            fixed (EnvelopeShape* cells = shapes)
            {
                offline->limiterOn = true;
                offline->SetBank(t, bank.Length);
                offline->SetSamples(s, samples.Length);
                offline->SetShapeBank(cells, shapes.Length);
                for (int p = 0; p < P.Count; p++) offline->Initialise(p, initial[p]);
                for (int k = 0; k < P.Envelopes; k++) offline->InitialiseShape(k, initialShapes[k]);
                OfflineEvents(offline, events, left, right);
                SemiModularSynth.Destroy(offline);
            }
            foreach (WavetableAsset a in synth.tables.tables) WavetableStore.Release(a);
            foreach (SampleAsset a in synth.samples.samples) SampleStore.Release(a);
        }

        /// <summary>Events given to an engine as its blocks come, since a whole recording is more than its queue holds; clamped as the safety stage does.</summary>
        static void OfflineEvents(SemiModularSynth* synth, List<SynthEvent> events, float[] left, float[] right)
        {
            List<SynthEvent> inOrder = events.OrderBy(e => e.time).ToList();
            int next = 0;
            fixed (float* l = left, r = right)
                for (int done = 0; done < left.Length;)
                {
                    int n = Math.Min(256, left.Length - done);
                    while (next < inOrder.Count && inOrder[next].time < done + n) Assert.That(synth->Enqueue(inOrder[next++]), Is.True);
                    SemiModularSynthBurst.RenderStereo(synth, l + done, r + done, n);
                    done += n;
                }
            for (int i = 0; i < left.Length; i++)
            {
                left[i] = Math.Max(-1f, Math.Min(1f, left[i]));
                right[i] = Math.Max(-1f, Math.Min(1f, right[i]));
            }
        }

        [UnityTest, Category("SoundLive")]
        public IEnumerator NonFiniteSampleResetsIt()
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
            int id = synth.NoteOn(57f, 0.8f);
            yield return LiveSynth.WaitRealtime(1f);
            Assert.That(synth.TryQuery(out SynthQuery q), Is.True);
            var (left, right) = LiveSynth.ReadStereo(q);
            long resets = q.latest.nonFiniteResets;
            synth.NoteOff(id);
            Destroy(listener, synth);
            yield return new ExitPlayMode();

            Assert.That(resets, Is.EqualTo(1));
            Assert.That(left.Concat(right).All(float.IsFinite), Is.True);
            Assert.That(SignalAnalysis.Rms(left.Skip(Math.Max(0, left.Length - 24000)).ToArray()), Is.GreaterThan(1e-4), "no sound after the reset");
        }

        /// <summary>Two notes held through a reset of the audio play again, with the modules, the envelope and the sample they had; the old bank goes.</summary>
        [UnityTest, Category("SoundLive")]
        public IEnumerator HeldNotesModulesAndEnvelopesSurviveAnAudioReset()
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
            synth.SetVoiceParameter(a, SemiModularDestination.A1Cell1, 1f);
            synth.SetModule(Slot("A2"), ModuleType.Shaper);
            // The module moves away from under the note's offset, which is then not the next one's.
            synth.SetModule(Slot("A1"), ModuleType.Comb);
            bool forgotten = !synth.TryGetVoiceOffset(a, (int)SemiModularDestination.A1Cell1, out _);
            EnvelopeShape held = EnvelopeShape.Default();
            held.SetPoint(2, 0.1f, 0.5f);
            synth.SetEnvelope(0, held);
            synth.SetParameter(P.ModWheel, 0.25f);
            yield return LiveSynth.WaitRealtime(0.5f);
            SampleAsset rich = synth.samples.samples[1];
            int before = SampleStore.References(rich);
            AudioSettings.Reset(AudioSettings.GetConfiguration());
            yield return LiveSynth.WaitRealtime(1.5f);
            Assert.That(synth.TryQuery(out SynthQuery q), Is.True, "no instance after the reset");
            var (left, _) = LiveSynth.ReadStereo(q);
            long restarted = synth.RestartedNotes;
            int sounding = state.Voices.Count(v => v.voiceId == a || v.voiceId == b), after = SampleStore.References(rich), retired = SemiModularSynthGenerator.RetiredBanks;
            ModuleType a1 = synth.ModuleIn(Slot("A1")), a2 = synth.ModuleIn(Slot("A2"));
            float wheel = synth.GetParameterTarget(P.ModWheel);
            Destroy(listener, synth);
            yield return LiveSynth.WaitRealtime(0.3f);
            int atEnd = SampleStore.References(rich), retiredAtEnd = SemiModularSynthGenerator.RetiredBanks;
            yield return new ExitPlayMode();

            Assert.That(forgotten, Is.True);
            Assert.That(restarted, Is.EqualTo(2));
            Assert.That(sounding, Is.EqualTo(2));
            Assert.That((a1, a2, wheel), Is.EqualTo((ModuleType.Comb, ModuleType.Shaper, 0.25f)));
            Assert.That(SignalAnalysis.Rms(left.Skip(Math.Max(0, left.Length - 24000)).ToArray()), Is.GreaterThan(1e-4));
            Assert.That((before, after, atEnd), Is.EqualTo((1, 1, 0)), "references to a sample");
            Assert.That((retired, retiredAtEnd), Is.EqualTo((0, 0)), "banks kept for an instance that is gone");
        }

        /// <summary>An envelope drawn by hand sends a shape every frame, far more than there are cells: each is taken, and the last is the one that stays.</summary>
        [UnityTest, Category("SoundLive")]
        public IEnumerator AnEnvelopeDrawnEveryFrameReachesTheSound()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            var (listener, synth, _) = Create(s => s.captureFrames = 48000 * 8);
            yield return LiveSynth.WaitRealtime(0.3f);
            synth.NoteOn(57f, 1f);
            yield return LiveSynth.WaitRealtime(0.3f);
            EnvelopeShape shape = EnvelopeShape.Default();
            for (int i = 0; i < 40; i++)
            {
                // Three in one frame, 120 in all.
                for (int k = 0; k < 3; k++)
                {
                    shape.SetPoint(2, 0.02f, 0.2f + 0.6f * Mathf.Abs(Mathf.Sin(i + k)));
                    synth.SetEnvelope(0, shape);
                }
                yield return null;
            }
            // And forty at once, which is more than there are cells.
            for (int i = 0; i < 40; i++)
            {
                shape.SetPoint(2, 0.02f, i == 39 ? 0f : 0.9f);
                synth.SetEnvelope(0, shape);
            }
            yield return LiveSynth.WaitRealtime(0.6f);
            Assert.That(synth.TryQuery(out SynthQuery q), Is.True);
            var (left, _) = LiveSynth.ReadStereo(q);
            Destroy(listener, synth);
            yield return new ExitPlayMode();
            Assert.That(left.Skip(left.Length - 4800).Max(Mathf.Abs), Is.LessThan(1e-5f), "the last shape waits at zero");
        }

        [UnityTest, Category("SoundPerformance")]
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
            var counter = new AllocationCounter("SemiModularRealtime");
            counter.Start();
            int[] ids = new[] { 48f, 55f, 60f, 64f }.Select(p => synth.NoteOn(p, 0.6f)).ToArray();
            float start = Time.realtimeSinceStartup, lastCollect = 0f, lastChange = 0f;
            int changes = 0;
            while (Time.realtimeSinceStartup - start < 8f)
            {
                yield return null;
                float t = Time.realtimeSinceStartup - start;
                for (int c = 0; c < ids.Length; c++) synth.StreamVoiceParameter(ids[c], SemiModularDestination.ACell1, 0.4f * Mathf.Sin(t + c));
                synth.StreamParameter(P.Macro1 + 1, 0.5f + 0.5f * Mathf.Sin(t));
                if (t - lastChange > 0.5f)
                {
                    lastChange = t;
                    synth.SetModule(Slot("A2"), changes++ % 2 == 0 ? ModuleType.Ladder : ModuleType.TableShaper);
                }
                if (t - lastCollect <= 2f) continue;
                lastCollect = t;
                counter.Collect();
            }
            counter.Stop();
            Assert.That(synth.TryQuery(out SynthQuery q), Is.True);
            SynthBlockRecord[] blocks = LiveSynth.ReadBlocks(q);
            double blockMicroseconds = 1e6 * q.bufferFrameCount / q.sampleRate;
            Destroy(listener, synth);
            yield return new ExitPlayMode();

            var costs = blocks.Where(b => b.voicesActive > 0).Select(b => LiveSynth.TicksToMicroseconds(b.endTicks - b.startTicks)).ToList();
            double median = LiveSynth.Percentile(costs, 50), p99 = LiveSynth.Percentile(costs, 99);
            Debug.Log(Inv($"P8M13 semi-modular live: allocations {counter.OnSynthThread} in {counter.FramesWithSynth} of {counter.Frames} profiled frames; ") +
                      Inv($"four notes, {costs.Count} blocks: median {median:F1} µs, 99th percentile {p99:F1} µs of {blockMicroseconds:F0}"));
            Assert.That(counter.FramesWithSynth, Is.GreaterThan(0), "its Process was not found in the Profiler frames");
            Assert.That(counter.OnSynthThread, Is.Zero, "allocation on the audio thread");
            Assert.That(p99, Is.LessThan(blockMicroseconds / 4));
        }
    }
}
