using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Testing;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Channels.Tests
{
    /// <summary>
    /// Time measurements for the channels tests and their report. Allocation is measured with
    /// <see cref="AllocationProbe"/>.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ChannelsProbe
    {
        public const string Category = "ChannelsPerformance";
        public const string Folder = "Temp/ChannelsPerformance";

        /// <summary>Milliseconds: the median of the runs and their range.</summary>
        public readonly struct Timing
        {
            public readonly double Median;
            public readonly double Minimum;
            public readonly double Maximum;
            public readonly int Runs;

            public Timing(IEnumerable<double> perRun)
            {
                double[] sorted = perRun.OrderBy(x => x).ToArray();
                Runs = sorted.Length;
                Minimum = sorted[0];
                Maximum = sorted[^1];
                Median = sorted.Length % 2 == 1
                    ? sorted[sorted.Length / 2]
                    : 0.5 * (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]);
            }

            public override string ToString() => $"{Median:0.0000} ms ({Minimum:0.0000}..{Maximum:0.0000}, {Runs} runs)";
        }

        /// <summary>Milliseconds per call of <paramref name="operation"/>, over <paramref name="runs"/> runs of <paramref name="calls"/> calls each, after a warm-up.</summary>
        public static Timing PerCall(Action operation, int calls, int runs = 7, int warmUp = 100)
        {
            for (int i = 0; i < warmUp; i++)
                operation();
            double[] perRun = new double[runs];
            for (int run = 0; run < runs; run++)
            {
                Stopwatch watch = Stopwatch.StartNew();
                for (int i = 0; i < calls; i++)
                    operation();
                perRun[run] = watch.Elapsed.TotalMilliseconds / calls;
            }
            return new Timing(perRun);
        }

        /// <summary>The conditions of a measurement (plan rule 6).</summary>
        public static string Conditions =>
            $"{SystemInfo.processorType.Trim()}, Unity {Application.unityVersion}, " +
            $"{(Application.isBatchMode ? "batch mode" : "windowed")}, " +
            $"{(Application.isFocused ? "focused" : "not focused")}, " +
            $"{UnityEditor.Compilation.CompilationPipeline.codeOptimization} code, commit {RepositoryPaths.Commit()}";

        /// <summary>Writes a report line to the log, the test output and <c>Temp/ChannelsPerformance/&lt;test&gt;.txt</c>.</summary>
        public static string Report(string body)
        {
            string test = TestContext.CurrentContext.Test.Name;
            string line = $"[Channels performance] {test}: {body}; {Conditions}";
            Debug.Log(line);
            TestContext.WriteLine(line);
            try
            {
                Directory.CreateDirectory(Folder);
                File.AppendAllText(Path.Combine(Folder, Sanitise(test) + ".txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}\n");
            }
            catch (IOException)
            {
                // The line is still in the log.
            }
            return line;
        }

        private static string Sanitise(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            return new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        }

    }

    /// <summary>Records every listener callback as text, in order.</summary>
    public sealed class RecordingListener : IChannelListener
    {
        public readonly List<string> Calls = new();

        public void OnCapacityChanged(ControlChannel channel, int capacity) => Calls.Add($"capacity {capacity}");
        public void OnBegin(ControlChannel channel, int strand) => Calls.Add($"begin {strand} {channel.Strands[strand].Id}");
        public void OnEnd(ControlChannel channel, int strand, StreamEndReason reason) => Calls.Add($"end {strand} {channel.Strands[strand].Id} {reason}");
        public void OnFree(ControlChannel channel, int strand) => Calls.Add($"free {strand}");
        public void OnStepped(ControlChannel channel) => Calls.Add("stepped");

        public void Clear() => Calls.Clear();
    }

    /// <summary>A listener that counts and allocates nothing.</summary>
    public sealed class CountingListener : IChannelListener
    {
        public int Begins, Ends, Frees, Steps, CapacityChanges;

        public void OnCapacityChanged(ControlChannel channel, int capacity) => CapacityChanges++;
        public void OnBegin(ControlChannel channel, int strand) => Begins++;
        public void OnEnd(ControlChannel channel, int strand, StreamEndReason reason) => Ends++;
        public void OnFree(ControlChannel channel, int strand) => Frees++;
        public void OnStepped(ControlChannel channel) => Steps++;
    }
}
