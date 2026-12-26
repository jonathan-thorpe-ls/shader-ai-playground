// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M6 and M7), on the pattern of SemiModularHostTests.cs.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Graph.Tests;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Sound.PlayTests;
using Sonosthesia.Sound.Tests;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.Graph.PlayTests
{
    /// <summary>A graph on its live host: live equals offline, one graph replaced by another under held notes, a reset of the audio, the safety stage, and a graph as an effect.</summary>
    public unsafe class GraphHostTests
    {
        static GameObject Listener() => new GameObject("Listener", typeof(AudioListener));

        static float LargestStep(float[] x, int from, int to)
        {
            float step = 0f;
            for (int i = Math.Max(1, from); i < Math.Min(to, x.Length); i++) step = Math.Max(step, Math.Abs(x[i] - x[i - 1]));
            return step;
        }

        [UnityTest, Category("SoundLive")]
        public IEnumerator LiveEqualsOffline([Values] SynthInputPath path)
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            GameObject listener = Listener();
            GraphSynthGenerator synth = HostGraphs.Make(SoundGraphAsset.Create(HostGraphs.Instrument()), s =>
            {
                s.captureFrames = 48000 * 5;
                s.recordEvents = true;
                s.inputPath = path;
                LiveSynth.WideMargin(s);
            });
            var state = synth.GetComponent<NoteSynthState>();
            int started = 0, seen = 0;
            state.VoiceStarted += _ => started++;
            yield return LiveSynth.WaitRealtime(0.3f);
            var allocations = new AllocationCounter("GraphSynthRealtime");
            allocations.Start();
            GraphHost host = synth.Host;
            var setting = new GraphSetting
            {
                program = host.Program, serial = Serial(synth),
                values = Enumerable.Range(0, host.Program.cells.Length).Select(host.Target).ToArray(), shapes = new[] { host.Envelope(0) }
            };
            int cutoff = synth.FindDestination("Cutoff"), loudness = synth.Find("Loudness");
            var ids = new int[5];
            EnvelopeShape shape = host.Envelope(0);
            shape.SetPoint(1, 0.1f, 0.5f);
            bool shaped = false;
            float start = Time.realtimeSinceStartup;
            for (float t = 0f; t < 3.5f; t = Time.realtimeSinceStartup - start)
            {
                yield return null;
                for (int i = 0; i < ids.Length; i++)
                {
                    if (ids[i] == 0 && t >= 0.5f * i) ids[i] = synth.NoteOn(45 + 5 * i, 0.7f);
                    if (ids[i] > 0 && t >= 0.5f * i + 0.8f)
                    {
                        synth.NoteOff(ids[i]);
                        ids[i] = -1;
                    }
                    if (ids[i] > 0) synth.StreamVoiceParameter(ids[i], cutoff, Mathf.Sin(3f * t + i));
                }
                synth.StreamParameter(loudness, 0.3f + 0.2f * Mathf.Sin(2f * t));
                seen = Math.Max(seen, state.Voices.Count(v => v.voiceId >= 0));
                if (!shaped && t > 1.2f)
                {
                    shaped = true;
                    host.SetEnvelope(0, shape);
                    synth.TrySetParameter("Cutoff", 4000f);
                }
                allocations.Collect();
            }
            allocations.Stop();
            Assert.That(synth.TryQuery(out SynthQuery query), Is.True, "no generator instance");
            Assert.That(synth.DirectActive, Is.EqualTo(path == SynthInputPath.Direct));
            var (liveLeft, liveRight) = LiveSynth.ReadStereo(query);
            var events = new List<SynthEvent>(synth.RecordedEvents);
            long late = query.latest.eventsLate, dropped = query.latest.eventsDropped;

            var left = new float[liveLeft.Length];
            var right = new float[liveLeft.Length];
            Twin(setting, synth.seed, query.sampleRate, host.Envelope(0), events, left, right);
            Object.Destroy(synth.gameObject);
            Object.Destroy(listener);
            yield return new ExitPlayMode();

            Debug.Log($"P9M6 graph live against offline ({path}): {left.Length} frames, {events.Count} events, late {late}, dropped {dropped}, RMS {SignalAnalysis.Rms(liveLeft):E3}, " +
                      $"started {started}, sounding at once {seen}; allocations {allocations.OnSynthThread} in {allocations.FramesWithSynth} frames");
            Assert.That((late, dropped), Is.EqualTo((0L, 0L)));
            Assert.That(SignalAnalysis.Rms(liveLeft), Is.GreaterThan(1e-3));
            Assert.That(SoundChecks.FirstDifference(liveLeft, left), Is.EqualTo(-1), "left");
            Assert.That(SoundChecks.FirstDifference(liveRight, right), Is.EqualTo(-1), "right");
            Assert.That(started, Is.EqualTo(ids.Length), "the state saw every note start");
            Assert.That(seen, Is.GreaterThanOrEqualTo(2), "the state sees the notes that sound");
            Assert.That(allocations.FramesWithSynth, Is.GreaterThan(30));
            Assert.That(allocations.OnSynthThread, Is.Zero);
        }

        static int Serial(GraphSynthGenerator s) => s.Host.Instance.Player->Serial;
        /// <summary>What the audio thread has for a parameter.</summary>
        static float Playing(GraphSynthGenerator s, string id) => s.Host.Instance.Player->Engine->Value(s.Find(id));

        static void Twin(GraphSetting setting, uint seed, float rate, EnvelopeShape shape, List<SynthEvent> events, float[] left, float[] right)
        {
            var twin = new GraphInstance(setting, seed, false);
            twin.Configure(rate);
            Assert.That(twin.Bank.Write(shape), Is.Zero);
            Render(twin.Player, events, left, right);
            twin.Dispose();
        }

        static void Render(GraphPlayer* player, List<SynthEvent> events, float[] left, float[] right)
        {
            List<SynthEvent> inOrder = events.OrderBy(e => e.time).ToList();
            int next = 0;
            fixed (float* l = left, r = right)
                for (int done = 0; done < left.Length;)
                {
                    int n = Math.Min(256, left.Length - done);
                    while (next < inOrder.Count && inOrder[next].time < done + n) Assert.That(player->Enqueue(inOrder[next++]), Is.True);
                    GraphPlayerBurst.Render(player, l + done, r + done, n);
                    done += n;
                }
            for (int i = 0; i < left.Length; i++)
            {
                left[i] = Math.Max(-1f, Math.Min(1f, left[i]));
                right[i] = Math.Max(-1f, Math.Min(1f, right[i]));
            }
        }

        /// <summary>Plan §5.6 on the host: three edits a second under two held notes, with values and an envelope set between them.</summary>
        [UnityTest, Category("SoundLive")]
        public IEnumerator AGraphIsReplacedUnderHeldNotes([Values] SynthInputPath path)
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            GameObject listener = Listener();
            SoundGraphModel Sine(int k)
            {
                SoundGraphModel m = HostGraphs.Instrument(3f, 8000f);
                // Each other graph has one parameter more, before the others: every number moves.
                if (k % 2 == 0) return m;
                m.nodes.Insert(0, new SoundGraphNode { id = "New", type = "Parameter" }.Set("Name", "Aaa").Set("PerNote", 1f));
                return m.Connect(m.Find("New")["Out"], m.Find("Oscillator")["Width"]);
            }
            SoundGraphAsset asset = SoundGraphAsset.Create(Sine(0));
            GraphSynthGenerator synth = HostGraphs.Make(asset, s =>
            {
                s.captureFrames = 48000 * 7;
                s.inputPath = path;
                LiveSynth.WideMargin(s);
            });
            var state = synth.GetComponent<NoteSynthState>();
            var ended = new List<int>();
            state.VoiceEnded += v => ended.Add(v.voiceId);
            yield return LiveSynth.WaitRealtime(0.4f);
            int a = synth.NoteOn(48f, 0.8f), b = synth.NoteOn(55f, 0.8f);
            synth.SetVoiceParameter(a, synth.FindDestination("Loudness"), 0.2f);
            yield return LiveSynth.WaitRealtime(1f);
            Assert.That(synth.TryQuery(out SynthQuery q), Is.True);
            float[] still = LiveSynth.ReadStereo(q).left;
            float stillStep = LargestStep(still, still.Length - 24000, still.Length);
            int edits = 0;
            float next = 0f, start = Time.realtimeSinceStartup;
            for (float t = 0f; t < 3f; t = Time.realtimeSinceStartup - start)
            {
                yield return null;
                if (t < next) continue;
                next += 0.1f;
                if (edits < 30) asset.Preview(Sine(++edits));
                synth.TrySetParameter("Cutoff", 8000f - 10f * edits);
            }
            yield return LiveSynth.WaitRealtime(0.5f);
            Assert.That(synth.TryQuery(out q), Is.True);
            float[] left = LiveSynth.ReadStereo(q).left;
            float step = LargestStep(left, still.Length, left.Length);
            long swaps = synth.Host.Swaps, late = q.latest.eventsLate, dropped = q.latest.eventsDropped;
            float cutoff = Playing(synth, "Cutoff"), target = synth.GetParameterTarget(synth.Find("Cutoff"));
            int sounding = state.Voices.Count(v => v.voiceId == a || v.voiceId == b);
            bool changing = synth.Host.IsChanging;
            int endedBefore = ended.Count;
            synth.NoteOff(a);
            synth.NoteOff(b);
            yield return LiveSynth.WaitRealtime(0.5f);
            int endedAfter = ended.Count;
            Object.Destroy(synth.gameObject);
            Object.Destroy(listener);
            yield return new ExitPlayMode();

            Debug.Log($"P9M6 {swaps} swaps of {edits} edits ({path}): largest step {step:F4}, without a swap {stillStep:F4}; late {late}");
            Assert.That((late, dropped), Is.EqualTo((0L, 0L)));
            Assert.That(swaps, Is.GreaterThan(20));
            Assert.That(changing, Is.False);
            Assert.That(step, Is.LessThan(1.5f * stillStep), "a swap is heard");
            Assert.That(SignalAnalysis.Rms(left.Skip(left.Length - 4800).ToArray()), Is.EqualTo(SignalAnalysis.Rms(still.Skip(still.Length - 4800).ToArray())).Within(10).Percent);
            Assert.That(target, Is.EqualTo(8000f - 10f * edits));
            Assert.That(cutoff, Is.EqualTo(target).Within(1f), "the engine has what was set last");
            Assert.That((sounding, endedBefore, endedAfter), Is.EqualTo((2, 0, 2)));
        }

        [UnityTest, Category("SoundLive")]
        public IEnumerator HeldNotesValuesAndTablesSurviveAnAudioReset()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            GameObject listener = Listener();
            SoundGraphModel m = HostGraphs.Instrument();
            m.Connect(m.Add("Wave").Set("Table", "Vowels")["Out"], m.Find("PlainFilter")["In"]).Connect(m.Find("Wheel")["Out"], m.Find("PlainFilter")["Resonance"]);
            WavetableSet set = WavetableHostTests.FactorySet("Basics", "Vowels");
            GraphSynthGenerator synth = HostGraphs.Make(SoundGraphAsset.Create(m), s =>
            {
                s.captureFrames = 48000 * 3;
                s.tables = set;
            });
            yield return LiveSynth.WaitRealtime(0.4f);
            int a = synth.NoteOn(52f, 0.7f), b = synth.NoteOn(59f, 0.7f);
            int cutoff = synth.FindDestination("Cutoff");
            synth.SetVoiceParameter(a, cutoff, 1f);
            synth.TrySetParameter("Cutoff", 900f);
            synth.SetPerformance(PerformanceControl.ModWheel, 0.25f);
            yield return LiveSynth.WaitRealtime(0.4f);
            int before = WavetableStore.References(set.tables[1]);
            AudioSettings.Reset(AudioSettings.GetConfiguration());
            yield return LiveSynth.WaitRealtime(1.2f);
            Assert.That(synth.TryQuery(out SynthQuery q), Is.True, "no instance after the reset");
            float[] left = LiveSynth.ReadStereo(q).left;
            long restarted = synth.RestartedNotes;
            string[] voices = synth.GetComponent<NoteSynthState>().Voices.Select(v => v.voiceId + ":" + v.stage).ToArray();
            int after = WavetableStore.References(set.tables[1]), sounding = synth.GetComponent<NoteSynthState>().Voices.Count(v => v.voiceId == a || v.voiceId == b);
            float value = Playing(synth, "Cutoff"), wheel = Playing(synth, "ModWheel");
            bool remembered = synth.TryGetVoiceOffset(a, cutoff, out float offset);
            Object.Destroy(synth.gameObject);
            Object.Destroy(listener);
            yield return LiveSynth.WaitRealtime(0.3f);
            int atEnd = WavetableStore.References(set.tables[1]);
            yield return new ExitPlayMode();

            Debug.Log($"P9M6 reset: {string.Join("; ", voices)}; notes {a} {b}; active {q.latest.voicesActive}, events unmatched {q.latest.voiceEventsUnmatched}, late {q.latest.eventsLate}, resets {q.latest.nonFiniteResets}, RMS {SignalAnalysis.Rms(left):E3}");
            Assert.That((restarted, sounding), Is.EqualTo((2L, 2)));
            Assert.That((value, wheel), Is.EqualTo((900f, 0.25f)));
            Assert.That((remembered, offset), Is.EqualTo((true, 1f)));
            Assert.That(SignalAnalysis.Rms(left.Skip(Math.Max(0, left.Length - 24000)).ToArray()), Is.GreaterThan(1e-4));
            Assert.That((before, after, atEnd), Is.EqualTo((1, 1, 0)), "references to a table");
        }

        [UnityTest, Category("SoundLive")]
        public IEnumerator NonFiniteSampleResetsIt()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            GameObject listener = Listener();
            GraphSynthGenerator synth = HostGraphs.Make(SoundGraphAsset.Create(HostGraphs.Instrument()), s =>
            {
                s.captureFrames = 48000 * 3;
                s.PoisonNextInstance = true;
            });
            yield return LiveSynth.WaitRealtime(0.4f);
            synth.NoteOn(57f, 0.8f);
            yield return LiveSynth.WaitRealtime(0.8f);
            Assert.That(synth.TryQuery(out SynthQuery q), Is.True);
            var (left, right) = LiveSynth.ReadStereo(q);
            long resets = q.latest.nonFiniteResets;
            Object.Destroy(synth.gameObject);
            Object.Destroy(listener);
            yield return new ExitPlayMode();
            Assert.That(resets, Is.EqualTo(1));
            Assert.That(left.Concat(right).All(float.IsFinite), Is.True);
            Assert.That(SignalAnalysis.Rms(left.Skip(Math.Max(0, left.Length - 12000)).ToArray()), Is.GreaterThan(1e-4), "no sound after the reset");
        }

        /// <summary>M7: a graph with an Audio In beside a graph that plays, its values and its graph changed while it runs.</summary>
        [UnityTest, Category("SoundLive")]
        public IEnumerator AnEffectChangesWhatItsSourcePlays()
        {
            LiveSynth.OpenEmptyScene();
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            GameObject listener = Listener();
            SoundGraphEffect effect = null;
            SoundGraphAsset gain = SoundGraphAsset.Create(HostGraphs.Gain(1f));
            GraphSynthGenerator synth = HostGraphs.Make(SoundGraphAsset.Create(Graphs.Drone()), s =>
            {
                effect = s.gameObject.AddComponent<SoundGraphEffect>();
                effect.graph = gain;
                effect.captureFrames = 48000 * 5;
                LiveSynth.WideMargin(s);
            });
            float Level()
            {
                Assert.That(effect.TryQuery(out SynthQuery q), Is.True, "no effect instance");
                float[] x = LiveSynth.ReadStereo(q).left;
                return (float)SignalAnalysis.Rms(x.Skip(Math.Max(0, x.Length - 9600)).ToArray());
            }
            yield return LiveSynth.WaitRealtime(0.7f);
            float whole = Level();
            effect.TrySetParameter("Amount", 0.5f);
            yield return LiveSynth.WaitRealtime(0.5f);
            float half = Level();
            // An edit of the graph: what was set stays.
            SoundGraphModel twice = HostGraphs.Gain(1f);
            gain.Preview(twice.Connect(twice.Find("L")["Out"], twice.Find("Output")["Right"]));
            yield return LiveSynth.WaitRealtime(0.5f);
            float edited = Level();
            long swaps = effect.Host.Swaps;
            // The source stands still for a while: the events that follow are on time.
            synth.Source.Pause();
            yield return LiveSynth.WaitRealtime(0.3f);
            synth.Source.UnPause();
            yield return LiveSynth.WaitRealtime(0.3f);
            effect.TrySetParameter("Amount", 0.25f);
            yield return LiveSynth.WaitRealtime(0.5f);
            float quarter = Level();
            effect.SetGraph(null);
            yield return LiveSynth.WaitRealtime(0.4f);
            float through = Level();
            Assert.That(effect.TryQuery(out SynthQuery last), Is.True);
            SynthReport report = last.latest;
            Object.Destroy(synth.gameObject);
            Object.Destroy(listener);
            yield return new ExitPlayMode();

            Debug.Log($"P9M7 effect: {whole:F4}, half {half:F4}, edited {edited:F4}, quarter {quarter:F4}, through {through:F4}; late {report.eventsLate}, blocks {report.blockCounter}");
            Assert.That(whole, Is.GreaterThan(0.01f));
            Assert.That(half / whole, Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(edited / whole, Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(quarter / whole, Is.EqualTo(0.25f).Within(0.01f));
            Assert.That(through / whole, Is.EqualTo(1f).Within(0.01f));
            Assert.That(swaps, Is.EqualTo(1));
            Assert.That((report.eventsLate, report.eventsDropped), Is.EqualTo((0L, 0L)));
            Assert.That(report.blockCounter, Is.GreaterThan(100));
        }
    }
}
