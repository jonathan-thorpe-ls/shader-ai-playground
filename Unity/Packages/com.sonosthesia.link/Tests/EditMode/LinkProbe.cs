using System;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Link.Tests
{
    /// <summary>
    /// Measures allocation and time, as the MIDI section's <c>MidiProbe</c> does (copied: plan
    /// rule 3 keeps this package from referring to that test assembly). Allocation is read from
    /// the profiler's <c>GC Allocated In Frame</c>, which counts every thread, the receiving
    /// thread included; the Editor's own threads allocate now and then, so the smallest of a few
    /// runs is taken.
    /// </summary>
    public static class LinkProbe
    {
        public const string Category = "LinkPerformance";
        public const string Folder = "Temp/LinkPerformance";

        public static long AllocatedBytes(Action action)
        {
            using ProfilerRecorder recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
            long start = recorder.CurrentValue;
            action();
            return recorder.CurrentValue - start;
        }

        public static long SteadyAllocation(Action window, int attempts = 3)
        {
            long smallest = long.MaxValue;
            for (int attempt = 0; attempt < attempts && smallest > 0; attempt++)
                smallest = Math.Min(smallest, AllocatedBytes(window));
            return smallest;
        }

        public static string Report(string body)
        {
            string test = TestContext.CurrentContext.Test.Name;
            string line = $"[Link performance] {test}: {body}; {SystemInfo.processorType.Trim()}, Unity {Application.unityVersion}, " +
                          $"{UnityEditor.Compilation.CompilationPipeline.codeOptimization} code";
            Debug.Log(line);
            TestContext.WriteLine(line);
            try
            {
                Directory.CreateDirectory(Folder);
                File.AppendAllText(Path.Combine(Folder, TestContext.CurrentContext.Test.MethodName + ".txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}\n");
            }
            catch (IOException)
            {
                // The line is still in the log.
            }
            return line;
        }

        /// <summary>Median, 99th percentile and worst of samples in microseconds, as text.</summary>
        public static string Describe(long[] samples, int count)
        {
            long[] s = new long[count];
            Array.Copy(samples, s, count);
            Array.Sort(s);
            if (count == 0) return "no sample";
            long Rank(double p) => s[Math.Min(count - 1, Math.Max(1, (int)Math.Ceiling(p * count)) - 1)];
            return FormattableString.Invariant(
                $"median {Rank(0.5) / 1000.0:0.000} ms, p99 {Rank(0.99) / 1000.0:0.000} ms, worst {s[count - 1] / 1000.0:0.000} ms over {count}");
        }

        public static long Now() => (long)(Stopwatch.GetTimestamp() * (1e6 / Stopwatch.Frequency));
    }
}
