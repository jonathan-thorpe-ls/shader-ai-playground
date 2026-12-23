// SPDX-License-Identifier: MIT

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Unity.Burst;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.Probe.Tests
{
    /// <summary>
    /// POC 0 milestone M4: pipeline measurements. Each test logs one line starting "M4". Long runs are
    /// explicit; their length in seconds can be shortened with SONOSTHESIA_M4_SECONDS.
    /// </summary>
    public class ProbeMeasurementTests
    {
        const int ProjectBufferSize = 256;

        static int Seconds(int fallback) =>
            int.TryParse(Environment.GetEnvironmentVariable("SONOSTHESIA_M4_SECONDS"), out int s) ? s : fallback;

        public static string Foundation()
        {
            Object manager = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/AudioManager.asset")[0];
            int value = new SerializedObject(manager).FindProperty("m_AudioFoundation").intValue;
            return value == 1 ? "Enhanced" : value == 0 ? "Classic" : $"foundation{value}";
        }

        static string Context() =>
            $"[{Foundation()}, buffer {AudioSettings.GetConfiguration().dspBufferSize}, Burst {(BurstCompiler.IsEnabled ? "on" : "off")}, Editor]";

        static int SetBufferSize(int frames)
        {
            AudioConfiguration config = AudioSettings.GetConfiguration();
            if (config.dspBufferSize == frames) return frames;
            config.dspBufferSize = frames;
            AudioSettings.Reset(config);
            return AudioSettings.GetConfiguration().dspBufferSize;
        }

        [TearDown]
        public void RestoreBufferSize() => SetBufferSize(ProjectBufferSize);

        static void Cleanup(GameObject listener, ProbeGenerator probe)
        {
            if (probe != null) Object.Destroy(probe.gameObject);
            if (listener != null) Object.Destroy(listener);
        }

        [UnityTest]
        public IEnumerator PipeCapacity()
        {
            ProbeLiveTests.OpenEmptyScene();
            yield return new EnterPlayMode();
            var (listener, probe) = ProbeLiveTests.CreateProbe(440f, -12f, 0, 0);
            yield return ProbeLiveTests.WaitRealtime(0.5f);
            var lines = new List<string>();
            foreach (int n in new[] { 1, 10, 100, 1000, 10000 })
            {
                probe.TryQuery(out ProbeQuery before);
                var watch = Stopwatch.StartNew();
                for (int i = 0; i < n; i++)
                {
                    var tick = new ProbeTick { id = i };
                    probe.Send(ref tick);
                }
                watch.Stop();
                probe.TryQuery(out ProbeQuery sent);
                yield return ProbeLiveTests.WaitRealtime(0.5f);
                probe.TryQuery(out ProbeQuery after);
                lines.Add($"n={n}: refused={sent.pipeRefusals - before.pipeRefusals} " +
                          $"accepted={sent.messagesForwarded - before.messagesForwarded} " +
                          $"arrived={after.latest.eventsReceived - before.latest.eventsReceived} " +
                          $"sendTime={watch.Elapsed.TotalMilliseconds:F2}ms");
            }
            string context = Context();
            Cleanup(listener, probe);
            yield return new ExitPlayMode();
            Debug.Log($"M4 pipe capacity {context}: {string.Join("; ", lines)}");
        }

        static ProfilerRecorder Recorder(string name, ProfilerRecorderOptions options, int capacity)
        {
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            foreach (ProfilerRecorderHandle handle in handles)
            {
                if (ProfilerRecorderHandle.GetDescription(handle).Name == name)
                    return new ProfilerRecorder(handle, capacity, options | ProfilerRecorderOptions.StartImmediately);
            }
            throw new InconclusiveException($"no profiler recorder named {name}");
        }

        static (long count, long value) Sum(ProfilerRecorder recorder)
        {
            long count = 0, value = 0;
            for (int i = 0; i < recorder.Count; i++)
            {
                ProfilerRecorderSample sample = recorder.GetSample(i);
                count += sample.Count;
                value += sample.Value;
            }
            return (count, value);
        }

        [UnityTest, Explicit, Category("SoundPerformance"), Timeout(1800000)] // M4
        public IEnumerator ManagedAllocation([Values(false, true)] bool events)
        {
            int seconds = Seconds(60);
            ProbeLiveTests.OpenEmptyScene();
            yield return new EnterPlayMode();
            var (listener, probe) = ProbeLiveTests.CreateProbe(440f, -12f, 0, 0, p => p.captureDelays = 100000);
            yield return ProbeLiveTests.WaitRealtime(1f);

            int capacity = seconds * 400;
            const ProfilerRecorderOptions sum = ProfilerRecorderOptions.SumAllSamplesInFrame;
            ProfilerRecorder allThreads = Recorder("GC.Alloc", sum, capacity);
            ProfilerRecorder mainThread = Recorder("GC.Alloc", sum | ProfilerRecorderOptions.CollectOnlyOnCurrentThread, capacity);
            ProfilerRecorder bytesInFrame = Recorder("GC Allocated In Frame", sum, capacity);
            long mainBytesBefore = GC.GetAllocatedBytesForCurrentThread();
            probe.TryQuery(out ProbeQuery before);

            float start = Time.realtimeSinceStartup;
            int frames = 0;
            while (Time.realtimeSinceStartup - start < seconds)
            {
                if (events)
                {
                    var stamp = new ProbeStamp { ticks = ProfilerUnsafeUtility.Timestamp };
                    probe.Send(ref stamp);
                }
                frames++;
                yield return null;
            }

            long mainBytes = GC.GetAllocatedBytesForCurrentThread() - mainBytesBefore;
            var all = Sum(allThreads);
            var main = Sum(mainThread);
            var bytes = Sum(bytesInFrame);
            int recordedFrames = bytesInFrame.Count;
            allThreads.Dispose();
            mainThread.Dispose();
            bytesInFrame.Dispose();
            probe.TryQuery(out ProbeQuery after);
            string context = Context();
            Cleanup(listener, probe);
            yield return new ExitPlayMode();

            Debug.Log($"M4 managed allocation {context} events={events} seconds={seconds} frames={frames} " +
                      $"blocks={after.reportsReceived - before.reportsReceived} eventsArrived={after.latest.eventsReceived - before.latest.eventsReceived}: " +
                      $"GC.Alloc calls all threads={all.count}, main thread only={main.count}, other threads={all.count - main.count}; " +
                      $"'GC Allocated In Frame' total={bytes.value} B over {recordedFrames} frames; main thread GetAllocatedBytesForCurrentThread={mainBytes} B");
        }

        [UnityTest]
        public IEnumerator MessageToAudioDelay([Values(1024, 256, 128, 64)] int bufferSize)
        {
            const int events = 500;
            ProbeLiveTests.OpenEmptyScene();
            yield return new EnterPlayMode();
            int granted = SetBufferSize(bufferSize);
            yield return null;
            var (listener, probe) = ProbeLiveTests.CreateProbe(440f, -12f, 0, 0, p => p.captureDelays = events + 100);
            yield return ProbeLiveTests.WaitRealtime(0.5f);

            float start = Time.realtimeSinceStartup;
            for (int i = 0; i < events; i++)
            {
                var stamp = new ProbeStamp { ticks = ProfilerUnsafeUtility.Timestamp };
                probe.Send(ref stamp);
                yield return null;
            }
            float elapsed = Time.realtimeSinceStartup - start;
            yield return ProbeLiveTests.WaitRealtime(0.3f);

            probe.TryQuery(out ProbeQuery query);
            long[] delays = ProbeLiveTests.ReadDelays(query);
            string context = Context();
            Cleanup(listener, probe);
            yield return new ExitPlayMode();

            double[] ms = delays.Select(d => Stats.TicksToMicroseconds(d) / 1000.0).ToArray();
            Debug.Log($"M4 message-to-audio {context} requested={bufferSize} granted={granted} blockFrames={query.latest.frames} " +
                      $"fps={events / elapsed:F1} delay ms: {Stats.Summary(ms, "F2")}");
            Assert.That(delays.Length, Is.EqualTo(events));
        }

        [UnityTest, Explicit, Category("SoundPerformance"), Timeout(1800000)] // M4
        public IEnumerator BlockTiming([Values(256, 128, 64)] int bufferSize, [Values(false, true)] bool load)
        {
            int seconds = Seconds(300);
            ProbeLiveTests.OpenEmptyScene();
            yield return new EnterPlayMode();
            int granted = SetBufferSize(bufferSize);
            yield return null;
            int capacity = (int)(seconds * 48000L / granted * 1.3) + 4000;
            var (listener, probe) = ProbeLiveTests.CreateProbe(440f, -12f, 0, capacity);
            yield return ProbeLiveTests.WaitRealtime(0.5f);

            var busy = new Stopwatch();
            float start = Time.realtimeSinceStartup;
            int frames = 0;
            while (Time.realtimeSinceStartup - start < seconds)
            {
                if (load)
                {
                    busy.Restart();
                    while (busy.Elapsed.TotalMilliseconds < 10.0) { }
                }
                frames++;
                yield return null;
            }
            float elapsed = Time.realtimeSinceStartup - start;

            probe.TryQuery(out ProbeQuery query);
            var (_, blocks) = ProbeLiveTests.ReadCapture(query);
            string context = Context();
            Cleanup(listener, probe);
            yield return new ExitPlayMode();

            Debug.Log($"M4 block timing {context} requested={bufferSize} granted={granted} load={(load ? "10ms/frame" : "idle")} " +
                      $"seconds={elapsed:F0} fps={frames / elapsed:F1} {DescribeBlocks(blocks)}");
        }

        /// <summary>Intervals, durations and dspTime gaps over the recorded blocks (first two skipped as start-up).</summary>
        public static string DescribeBlocks(ProbeBlockRecord[] blocks)
        {
            const int skip = 2;
            var intervals = new List<double>();
            var durations = new List<double>();
            int gaps = 0, repeats = 0, sizeChanges = 0;
            long missingFrames = 0;
            var gapSamples = new List<string>();
            for (int i = skip; i < blocks.Length; i++)
            {
                durations.Add(Stats.TicksToMicroseconds(blocks[i].endTicks - blocks[i].startTicks));
                if (i == skip) continue;
                ProbeBlockRecord a = blocks[i - 1], b = blocks[i];
                intervals.Add(Stats.TicksToMicroseconds(b.startTicks - a.startTicks));
                if (a.frames != b.frames) sizeChanges++;
                long delta = (long)(b.dspTime - a.dspTime);
                if (delta == a.frames) continue;
                if (delta == 0) repeats++;
                else
                {
                    gaps++;
                    missingFrames += delta - a.frames;
                }
                if (gapSamples.Count < 5) gapSamples.Add($"#{i}:{delta}");
            }
            int earlyRepeats = 0;
            for (int i = 1; i < Math.Min(skip + 1, blocks.Length); i++)
                if (blocks[i].dspTime == blocks[i - 1].dspTime) earlyRepeats++;
            // dspTime gaps cannot show a clock that runs slow; frames rendered per second of wall clock can.
            int lastIndex = blocks.Length - 1;
            double spanSeconds = lastIndex > skip ? Stats.TicksToMicroseconds(blocks[lastIndex].startTicks - blocks[skip].startTicks) / 1e6 : 0;
            double framesPerSecond = spanSeconds > 0 ? (blocks[lastIndex].dspTime - blocks[skip].dspTime) / spanSeconds : 0;
            return $"blocks={blocks.Length} framesPerSecond={framesPerSecond:F0} interval us: {Stats.Summary(intervals.ToArray())}; duration us: {Stats.Summary(durations.ToArray(), "F2")}; " +
                   $"dspTime gaps={gaps} (missing frames {missingFrames}) repeats={repeats} startupRepeats={earlyRepeats} sizeChanges={sizeChanges} " +
                   $"anomalies=[{string.Join(",", gapSamples)}]";
        }

        [UnityTest]
        public IEnumerator Denormals()
        {
            ProbeLiveTests.OpenEmptyScene();
            yield return new EnterPlayMode();
            var (listener, probe) = ProbeLiveTests.CreateProbe(440f, -12f, 0, 4000);
            yield return ProbeLiveTests.WaitRealtime(0.5f);

            var phases = new (string name, bool active, float input)[]
            {
                ("bank off", false, 0f),
                ("bank normal (input 1e-3)", true, 1e-3f),
                ("bank denormal (input 0)", true, 0f),
                ("bank with 1e-20 offset", true, 1e-20f),
            };
            var ranges = new List<(int from, int to)>();
            foreach (var phase in phases)
            {
                var message = new ProbeDenormal { active = phase.active, input = phase.input };
                probe.Send(ref message);
                yield return ProbeLiveTests.WaitRealtime(0.1f);
                probe.TryQuery(out ProbeQuery q0);
                int from = ProbeLiveTests.BlocksWritten(q0);
                yield return ProbeLiveTests.WaitRealtime(1.5f);
                probe.TryQuery(out ProbeQuery q1);
                ranges.Add((from, ProbeLiveTests.BlocksWritten(q1)));
            }
            probe.TryQuery(out ProbeQuery query);
            var (_, blocks) = ProbeLiveTests.ReadCapture(query);
            string context = Context();
            Cleanup(listener, probe);
            yield return new ExitPlayMode();

            var parts = new List<string>();
            for (int p = 0; p < phases.Length; p++)
            {
                var (from, to) = ranges[p];
                double[] us = blocks.Skip(from).Take(to - from)
                    .Select(b => Stats.TicksToMicroseconds(b.endTicks - b.startTicks)).ToArray();
                parts.Add($"{phases[p].name}: {Stats.Summary(us, "F1")}");
            }
            uint mxcsr = blocks.Length > 0 ? blocks[^1].mxcsr : 0;
            Debug.Log($"M4 denormals {context} bank={ProbeRealtime.BankSize} one-poles, a={ProbeRealtime.BankCoefficient}; " +
                      $"audio thread MXCSR=0x{mxcsr:X4} FTZ={(mxcsr & 0x8000) != 0} DAZ={(mxcsr & 0x40) != 0}; block duration us: {string.Join("; ", parts)}");
        }

        [Test]
        public unsafe void ChannelBufferIndexerCost()
        {
            const int blockSize = 1024, frames = 48000 * 10;
            var parts = new List<string>();
            foreach (ProbeWriteMode mode in Enum.GetValues(typeof(ProbeWriteMode)))
            {
                ProbeBlockRecord[] blocks = null;
                OfflineProbe.Render(440f, -12f, 48000, frames, blockSize,
                    p =>
                    {
                        p.captureBlocks = frames / blockSize + 8;
                        p.scratchFrames = blockSize;
                        p.writeMode = mode;
                    },
                    (context, instance) =>
                    {
                        var query = new ProbeQuery();
                        context.SendMessage(instance, ref query);
                        blocks = ProbeLiveTests.ReadCapture(query).blocks;
                    });
                double[] nsPerFrame = blocks.Skip(10)
                    .Select(b => Stats.TicksToMicroseconds(b.endTicks - b.startTicks) * 1000.0 / blockSize).ToArray();
                parts.Add($"{mode}: {Stats.Summary(nsPerFrame, "F2")}");
            }
            Debug.Log($"M4 ChannelBuffer indexer (offline, manual context, mono, {blockSize}-frame blocks, ns per frame) " +
                      $"Burst {(BurstCompiler.IsEnabled ? "on" : "off")}: {string.Join("; ", parts)}");
        }

        [UnityTest]
        public IEnumerator Reconfiguration()
        {
            ProbeLiveTests.OpenEmptyScene();
            yield return new EnterPlayMode();
            var (listener, probe) = ProbeLiveTests.CreateProbe(440f, -12f, 0, 20000);
            yield return ProbeLiveTests.WaitRealtime(1f);
            probe.TryQuery(out ProbeQuery before);
            ProcessorInstance handle = probe.Source.generatorInstance;
            int blocksBefore = ProbeLiveTests.BlocksWritten(before);

            long freesBefore = ProbeAllocationCounter.Frees;
            AudioConfiguration config = AudioSettings.GetConfiguration();
            config.dspBufferSize = 512;
            bool reset = AudioSettings.Reset(config);
            int granted = AudioSettings.GetConfiguration().dspBufferSize;
            yield return ProbeLiveTests.WaitRealtime(1f);
            long freedByReset = ProbeAllocationCounter.Frees - freesBefore;

            bool exists = ControlContext.builtIn.Exists(handle);
            bool sameHandle = probe.Source.generatorInstance == handle;
            bool playing = probe.Source.isPlaying;
            bool queried = probe.TryQuery(out ProbeQuery after);
            string afterState = queried
                ? $"configures={after.configureCount} bufferFrameCount={after.bufferFrameCount} blockFrames={after.latest.frames} " +
                  $"blocksSinceReset={ProbeLiveTests.BlocksWritten(after) - blocksBefore}"
                : "no instance";

            string replay = "not needed";
            if (!playing || !queried)
            {
                probe.Source.Play();
                yield return ProbeLiveTests.WaitRealtime(1f);
                bool queriedAgain = probe.TryQuery(out ProbeQuery again);
                replay = $"after Play(): playing={probe.Source.isPlaying} newHandle={probe.Source.generatorInstance != handle} " +
                         (queriedAgain ? $"configures={again.configureCount} blockFrames={again.latest.frames} reports={again.reportsReceived}" : "no instance");
            }
            Cleanup(listener, probe);
            yield return new ExitPlayMode();

            Debug.Log($"M4 reconfiguration [{Foundation()}]: before configures={before.configureCount} bufferFrameCount={before.bufferFrameCount}; " +
                      $"Reset(512) returned {reset}, granted {granted}; native buffers freed by the reset={freedByReset}; after: instanceExists={exists} " +
                      $"sameHandle={sameHandle} sourcePlaying={playing} {afterState}; {replay}");
        }

        [UnityTest]
        public IEnumerator PlayModeExitFreesNativeMemory()
        {
            long allocBefore = ProbeAllocationCounter.Allocations, freeBefore = ProbeAllocationCounter.Frees;
            long mainBefore = ProbeAllocationCounter.Get("DISPOSE_MAIN"), otherBefore = ProbeAllocationCounter.Get("DISPOSE_OTHER");
            ProbeLiveTests.OpenEmptyScene();
            yield return new EnterPlayMode();
            ProbeLiveTests.CreateProbe(440f, -12f, 48000, 1000, p => { p.captureDelays = 100; p.scratchFrames = 256; });
            yield return ProbeLiveTests.WaitRealtime(1f);
            long allocated = ProbeAllocationCounter.Allocations - allocBefore;
            long freedWhilePlaying = ProbeAllocationCounter.Frees - freeBefore;
            // Exit without destroying the objects: Unity tears the scene down.
            yield return new ExitPlayMode();
            // The control part's Dispose runs some time after the exit; poll for it.
            long allocatedTotal = ProbeAllocationCounter.Allocations - allocBefore;
            var watch = Stopwatch.StartNew();
            int updates = 0;
            while (ProbeAllocationCounter.Frees - freeBefore < allocatedTotal && watch.Elapsed.TotalSeconds < 10)
            {
                updates++;
                yield return null;
            }
            long freed = ProbeAllocationCounter.Frees - freeBefore;
            Debug.Log($"M4 play mode exit: allocated={allocatedTotal} freedWhilePlaying={freedWhilePlaying} freedAfterExit={freed} " +
                      $"after {watch.Elapsed.TotalMilliseconds:F0} ms and {updates} editor updates " +
                      $"disposeOnMainThread={ProbeAllocationCounter.Get("DISPOSE_MAIN") - mainBefore} " +
                      $"disposeOnOtherThread={ProbeAllocationCounter.Get("DISPOSE_OTHER") - otherBefore}");
            Assert.That(allocated, Is.GreaterThan(0));
            Assert.That(freed, Is.EqualTo(allocatedTotal));
        }
    }
}
