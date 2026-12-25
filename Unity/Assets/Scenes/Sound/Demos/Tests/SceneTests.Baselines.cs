// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §6, M0 and M17: the environments before and after
// their reverbs become one).

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Editor;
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
        /// <summary>Names the run's folder: M0 is the state phase 8 started from, M17 the environments on the bus.</summary>
        const string BaselineLabel = "P8M17";
        const float BaselineSeconds = 30f, BaselineSettle = 10f;

        static string BaselineFolder => Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Builds", "Audition", "Environments", BaselineLabel);

        /// <summary>
        /// Every mood at energy 0 and 1: what the listener hears for thirty seconds, written as a WAV
        /// file, described, and what the generators cost together in those blocks. Thirty seconds, in
        /// real time: the scenes play themselves, and a shorter part of one does not repeat its level
        /// within the 1 dB the comparison asks for.
        /// </summary>
        static IEnumerator MeasureBaseline(string scene)
        {
            var director = Object.FindAnyObjectByType<EnvironmentDirector>();
            var listener = Object.FindAnyObjectByType<AudioListener>();
            Assert.That(director, Is.Not.Null, "no director");
            Assert.That(listener, Is.Not.Null, "no listener");
            // The bus with them: what the scene's sound costs is theirs and its own.
            SynthHostBase[] generators = Object.FindObjectsByType<SynthHostBase>();
            MixTap tap = listener.gameObject.AddComponent<MixTap>();
            int sampleRate = AudioSettings.outputSampleRate;
            AudioSettings.GetDSPBufferSize(out int bufferFrames, out _);
            double periodUs = bufferFrames * 1e6 / sampleRate;
            var lines = new List<string>();
            var windows = new List<(string name, double from, double to)>();
            Directory.CreateDirectory(BaselineFolder);
            for (int mood = 0; mood < director.moods.Count; mood++)
            {
                foreach (float energy in new[] { 0f, 1f })
                {
                    director.SetMood(mood);
                    director.energy = energy;
                    yield return LiveSynth.WaitRealtime(BaselineSettle);
                    double offset = BlockClockOffset(generators[0]), from = AudioSettings.dspTime * sampleRate + offset;
                    tap.Begin((int)(sampleRate * BaselineSeconds));
                    float start = Time.realtimeSinceStartup;
                    while (!tap.Full && Time.realtimeSinceStartup - start < BaselineSeconds + 5f) yield return null;
                    Assert.That(tap.Full, Is.True, "the mix was not captured");
                    tap.AddBuses();
                    windows.Add((Inv($"{director.Mood.name} at energy {energy:F0}"), from, AudioSettings.dspTime * sampleRate + offset));
                    SoundDescription d = SoundDescriptors.Describe(tap.left, tap.right, null, sampleRate);
                    lines.Add(d.ToString());
                    WavWriter.WriteStereoFloat(Path.Combine(BaselineFolder, Inv($"{scene}-{director.Mood.name}-{energy:F0}.wav")), tap.left, tap.right, sampleRate);
                }
            }
            Object.Destroy(tap);

            // The cost, from the block histories, once every window is over.
            var sums = new Dictionary<ulong, (double us, int count)>();
            long late = 0;
            foreach (SynthHostBase g in generators)
            {
                Assert.That(g.TryQuery(out SynthQuery q), Is.True, g.name + ": no instance");
                late += q.latest.eventsLate;
                foreach (SynthBlockRecord r in LiveSynth.ReadBlocks(q))
                {
                    sums.TryGetValue(r.dspTime, out var sum);
                    sums[r.dspTime] = (sum.us + LiveSynth.TicksToMicroseconds(r.endTicks - r.startTicks), sum.count + 1);
                }
            }
            for (int w = 0; w < windows.Count; w++)
            {
                List<double> costs = sums.Where(kv => kv.Key >= windows[w].from && kv.Key < windows[w].to && kv.Value.count == generators.Length).Select(kv => kv.Value.us).ToList();
                Assert.That(costs, Is.Not.Empty, windows[w].name + ": no block in which every generator rendered");
                double median = LiveSynth.Percentile(costs, 50), p99 = LiveSynth.Percentile(costs, 99);
                lines[w] = Inv($"{scene} {windows[w].name}: {median:F0} us a block ({100 * median / periodUs:F1} %), p99 {p99:F0} us ({100 * p99 / periodUs:F1} %), {costs.Count} blocks; ") + lines[w];
            }
            lines.Add(Inv($"{scene}: {generators.Length} generators and buses, blocks of {bufferFrames} at {sampleRate} Hz ({periodUs:F0} us), late {late}"));
            File.WriteAllLines(Path.Combine(BaselineFolder, scene + ".txt"), lines);
            foreach (string line in lines) Debug.Log(BaselineLabel + " " + line);
        }

        /// <summary>The time each block of a window took, of some hosts together; a block that one of them lacks is left out.</summary>
        static List<double> CostsTogether(IReadOnlyList<SynthHostBase> hosts, double from, double to)
        {
            var sums = new Dictionary<ulong, (double us, int count)>();
            foreach (SynthHostBase g in hosts)
            {
                Assert.That(g.TryQuery(out SynthQuery q), Is.True, g.name + ": no instance");
                foreach (SynthBlockRecord r in LiveSynth.ReadBlocks(q))
                {
                    if (r.dspTime < from || r.dspTime >= to) continue;
                    sums.TryGetValue(r.dspTime, out var sum);
                    sums[r.dspTime] = (sum.us + LiveSynth.TicksToMicroseconds(r.endTicks - r.startTicks), sum.count + 1);
                }
            }
            return sums.Values.Where(v => v.count == hosts.Count).Select(v => v.us).ToList();
        }

        /// <summary>
        /// One mood's cost with the shared reverb and with each patch's own, in short turns under
        /// the same notes: a patch is exchanged for its dry copy while they sound, the mood is not
        /// changed again. A scene plays itself, and how much sounds moves its cost by far more than
        /// a reverb does: each turn is compared with the ones beside it.
        /// </summary>
        static IEnumerator MeasureSharedReverb(string scene)
        {
            const int Pairs = 8;
            const float Settle = 0.3f, Window = 1.2f;
            var director = Object.FindAnyObjectByType<EnvironmentDirector>();
            SoundBus bus = director.bus;
            SynthGeneratorBase[] generators = director.emitters.Select(e => e.generator).ToArray();
            var withBus = generators.Cast<SynthHostBase>().Append(bus).ToList();
            var lines = new List<string>();
            director.energy = 1f;
            for (int mood = 0; mood < director.moods.Count; mood++)
            {
                director.SetMood(mood);
                yield return LiveSynth.WaitRealtime(6f);
                SynthPatch[] own = director.emitters.Select(e => SynthPatch.FromJson(director.Mood.PatchFor(e.role).text)).ToArray();
                SynthPatch[] dry = own.Select(p => EnvironmentReverb.TakeFrom(p).patch).ToArray();
                var cost = new double[2 * Pairs + 1];
                var alone = new List<double>();
                for (int turn = 0; turn < cost.Length; turn++)
                {
                    bool shared = turn % 2 == 0;
                    bus.enabled = shared;
                    for (int i = 0; i < generators.Length; i++) generators[i].ApplyPatch(shared ? dry[i] : own[i]);
                    yield return LiveSynth.WaitRealtime(Settle);
                    double offset = BlockClockOffset(generators[0]), from = AudioSettings.dspTime * AudioSettings.outputSampleRate + offset;
                    yield return LiveSynth.WaitRealtime(Window);
                    double to = AudioSettings.dspTime * AudioSettings.outputSampleRate + offset;
                    cost[turn] = LiveSynth.Percentile(shared ? CostsTogether(withBus, from, to) : CostsTogether(generators, from, to), 50);
                    if (shared) alone.AddRange(CostsTogether(new SynthHostBase[] { bus }, from, to));
                }
                // Each turn of the patches' own reverbs against the mean of the two shared ones round it.
                var saved = new List<double>();
                for (int turn = 1; turn < cost.Length; turn += 2) saved.Add(cost[turn] - 0.5 * (cost[turn - 1] + cost[turn + 1]));
                int reverbs = dry.Count(p => p != null) - own.Count(p => EnvironmentReverb.TakeFrom(p).trimDb == 0f);
                lines.Add(Inv($"P8M17 {scene} {director.Mood.name}: the bus with {generators.Length} senders {LiveSynth.Percentile(alone, 50):F1} us a block, in place of {reverbs} reverbs; it saves {LiveSynth.Percentile(saved, 50):F0} us (the middle of {Pairs}, from {saved.Min():F0} to {saved.Max():F0}) of {cost.Where((_, k) => k % 2 == 1).Average():F0}"));
                Debug.Log(lines[lines.Count - 1]);
            }
            Directory.CreateDirectory(BaselineFolder);
            File.WriteAllLines(Path.Combine(BaselineFolder, scene + "-cost.log"), lines);
        }

        /// <summary>About a hundred seconds a scene; written beside the baselines.</summary>
        [UnityTest, Explicit, Category("SoundPerformance"), Timeout(300000)] // Phase 8, M17
        public IEnumerator TheSharedReverbAndEachItsOwn([Values("Drift", "Orbits", "Storm")] string scene)
        {
            Open(scene);
            foreach (SynthHostBase g in Object.FindObjectsByType<SynthHostBase>()) g.captureBlocks = 60000;
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            yield return Check(() => MeasureSharedReverb(scene));
            yield return new ExitPlayMode();
            Close(scene);
        }

        /// <summary>
        /// One mood's level with the shared reverb against each patch's own, in turns under the same
        /// notes, as <see cref="MeasureSharedReverb"/> does for the cost: thirty seconds of a scene that
        /// plays itself does not repeat its level when little sounds in it.
        /// </summary>
        static IEnumerator MeasureSharedLevel(string scene, float energy)
        {
            const int Pairs = 4;
            const float Settle = 1.5f, Window = 2f;
            var director = Object.FindAnyObjectByType<EnvironmentDirector>();
            var listener = Object.FindAnyObjectByType<AudioListener>();
            SoundBus bus = director.bus;
            MixTap tap = listener.gameObject.AddComponent<MixTap>();
            var lines = new List<string>();
            director.energy = energy;
            for (int mood = 0; mood < director.moods.Count; mood++)
            {
                director.SetMood(mood);
                yield return LiveSynth.WaitRealtime(6f);
                SynthPatch[] own = director.emitters.Select(e => SynthPatch.FromJson(director.Mood.PatchFor(e.role).text)).ToArray();
                SynthPatch[] dry = own.Select(p => EnvironmentReverb.TakeFrom(p).patch).ToArray();
                var level = new double[2 * Pairs + 1];
                for (int turn = 0; turn < level.Length; turn++)
                {
                    bool shared = turn % 2 == 0;
                    // A new instance for each shared turn: it records from its start, and both begin with no tail.
                    bus.enabled = false;
                    if (shared)
                    {
                        yield return null;
                        bus.enabled = true;
                    }
                    for (int i = 0; i < own.Length; i++) director.emitters[i].generator.ApplyPatch(shared ? dry[i] : own[i]);
                    yield return LiveSynth.WaitRealtime(Settle);
                    tap.Begin((int)(AudioSettings.outputSampleRate * Window));
                    float start = Time.realtimeSinceStartup;
                    while (!tap.Full && Time.realtimeSinceStartup - start < Window + 5f) yield return null;
                    Assert.That(tap.Full, Is.True, "the mix was not captured");
                    if (shared)
                    {
                        // The listener's blocks and the bus's are compared by clocks read to a block or two.
                        yield return LiveSynth.WaitRealtime(0.25f);
                        tap.AddBuses();
                    }
                    double power = 0;
                    for (int i = 0; i < tap.left.Length; i++) power += tap.left[i] * tap.left[i] + tap.right[i] * tap.right[i];
                    level[turn] = 10 * Math.Log10(power / (2 * tap.left.Length) + 1e-12);
                }
                var change = new List<double>();
                for (int turn = 1; turn < level.Length; turn += 2) change.Add(0.5 * (level[turn - 1] + level[turn + 1]) - level[turn]);
                lines.Add(Inv($"P8M17 {scene} {director.Mood.name} at energy {energy:F0}: {level.Where((_, k) => k % 2 == 1).Average():F1} dB with each its own; shared {LiveSynth.Percentile(change, 50):+0.0;-0.0} dB (the middle of {Pairs}, from {change.Min():+0.0;-0.0} to {change.Max():+0.0;-0.0})"));
                Debug.Log(lines[lines.Count - 1]);
            }
            Object.Destroy(tap);
            Directory.CreateDirectory(BaselineFolder);
            File.WriteAllLines(Path.Combine(BaselineFolder, Inv($"{scene}-level-{energy:F0}.log")), lines);
        }

        /// <summary>About two minutes each; written beside the baselines.</summary>
        [UnityTest, Explicit, Category("SoundLong"), Timeout(300000)] // Phase 8, M17
        public IEnumerator TheSharedReverbKeepsTheLevel([Values("Drift", "Orbits", "Storm")] string scene, [Values(0f, 1f)] float energy)
        {
            Open(scene);
            foreach (SoundBus b in Object.FindObjectsByType<SoundBus>())
            {
                b.captureFrames = 48000 * 8;
                b.captureBlocks = 4096;
            }
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            yield return Check(() => MeasureSharedLevel(scene, energy));
            yield return new ExitPlayMode();
            Close(scene);
        }

        /// <summary>Four minutes a scene, each to be run alone; written to <c>Builds/Audition/Environments</c>.</summary>
        [UnityTest, Explicit, Category("SoundLong"), Timeout(600000)] // Phase 8, M0
        public IEnumerator EnvironmentBaseline([Values("Drift", "Orbits", "Storm")] string scene)
        {
            Open(scene);
            CaptureBuses();
            // A block history from the first instance on, so that nothing restarts. The scene is not saved.
            foreach (SynthGeneratorBase g in Object.FindObjectsByType<SynthGeneratorBase>()) g.captureBlocks = 100000;
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            yield return Check(() => MeasureBaseline(scene));
            yield return new ExitPlayMode();
            Close(scene);
        }
    }
}
