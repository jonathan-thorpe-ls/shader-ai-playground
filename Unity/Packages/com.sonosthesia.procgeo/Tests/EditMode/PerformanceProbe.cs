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

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// The one harness for wall-clock measurements (Docs/ReactiveGeometry/Design.md section 13):
    /// a warm-up, several runs, the median and the spread, and one report line with the
    /// conditions of the measurement, written to the log and to
    /// <c>Temp/ProcGeoPerformance/&lt;test&gt;.txt</c>.
    /// <para>
    /// Time budgets are asserted only in tests marked <c>[Explicit, Category(ProcGeoPerformance)]</c>,
    /// run on purpose apart from the regression run:
    /// <c>unity command test run --filter ProcGeoPerformance --filter-type Category --include-explicit true</c>.
    /// (Not "Performance": the sound probe's throughput tests already use that category.)
    /// </para>
    /// </summary>
    [NoAutoStaticsCleanup]
    internal static class PerformanceProbe
    {
        public const string Category = "ProcGeoPerformance";
        public const int DefaultRuns = 5;
        public const int DefaultUpdates = 240;
        public const string Folder = "Temp/ProcGeoPerformance";

        /// <summary>Milliseconds per operation: the median of the runs and their range.</summary>
        public readonly struct Timing
        {
            public readonly double Median;
            public readonly double Minimum;
            public readonly double Maximum;
            public readonly int Runs;
            public readonly int Operations;

            public Timing(double[] perRun, int operations)
            {
                double[] sorted = perRun.OrderBy(x => x).ToArray();
                Runs = sorted.Length;
                Operations = operations;
                Minimum = sorted[0];
                Maximum = sorted[^1];
                Median = sorted.Length % 2 == 1
                    ? sorted[sorted.Length / 2]
                    : 0.5 * (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]);
            }

            /// <summary>"0.312 ms (0.298..0.344, 5 x 240)".</summary>
            public override string ToString() =>
                $"{Format(Median)} ms ({Format(Minimum)}..{Format(Maximum)}, {Runs} x {Operations})";

            private static string Format(double value) =>
                value < 10.0 ? value.ToString("F3") : value.ToString("F1");
        }

        /// <summary>
        /// Times <paramref name="updates"/> calls of <paramref name="update"/>, closed by one call
        /// of <paramref name="synchronise"/> (a synchronous readback) so the time covers CPU
        /// recording, submission and GPU execution; <paramref name="runs"/> times, after a
        /// warm-up of the same shape. <paramref name="update"/> receives a running frame index.
        /// </summary>
        public static Timing Updates(Action<int> update, Action synchronise,
            int runs = DefaultRuns, int updates = DefaultUpdates, int warmUp = 30)
        {
            int frame = 0;
            for (int i = 0; i < warmUp; i++)
                update(frame++);
            synchronise();
            double[] perRun = new double[runs];
            for (int run = 0; run < runs; run++)
            {
                Stopwatch watch = Stopwatch.StartNew();
                for (int i = 0; i < updates; i++)
                    update(frame++);
                synchronise();
                perRun[run] = watch.Elapsed.TotalMilliseconds / updates;
            }
            return new Timing(perRun, updates);
        }

        /// <summary>
        /// Times <paramref name="operation"/> once per run after <paramref name="warmUp"/>
        /// untimed calls. The operation must finish its own GPU work (a readback) and release
        /// what it creates.
        /// </summary>
        public static Timing Once(Action operation, int runs = DefaultRuns, int warmUp = 1)
        {
            for (int i = 0; i < warmUp; i++)
                operation();
            double[] perRun = new double[runs];
            for (int run = 0; run < runs; run++)
            {
                Stopwatch watch = Stopwatch.StartNew();
                operation();
                perRun[run] = watch.Elapsed.TotalMilliseconds;
            }
            return new Timing(perRun, 1);
        }

        /// <summary>
        /// The conditions of a measurement (Phase 7, rule 8). The code optimization matters for
        /// CPU work: in Debug code, Vector3 operators are calls (Phase 7 M3).
        /// </summary>
        public static string Conditions =>
            $"{SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}), " +
            $"Unity {Application.unityVersion}, " +
            $"{(Application.isBatchMode ? "batch mode" : "windowed")}, " +
            $"{(Application.isFocused ? "focused" : "not focused")}, " +
            $"{UnityEditor.Compilation.CompilationPipeline.codeOptimization} code, " +
            $"commit {RepositoryPaths.Commit()}";

        /// <summary>
        /// Writes one report line for the current test to the log, the test output and
        /// <c>Temp/ProcGeoPerformance/&lt;test&gt;.txt</c>, followed by the conditions.
        /// </summary>
        public static string Report(string body)
        {
            string test = TestContext.CurrentContext.Test.Name;
            string line = $"[ProcGeo performance] {test}: {body}; {Conditions}";
            Debug.Log(line);
            TestContext.WriteLine(line);
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(Path.Combine(Folder, Sanitise(test) + ".txt"),
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}\n");
            }
            catch (IOException)
            {
                // The report is still in the log.
            }
            return line;
        }

        /// <summary>Bytes held by the GPU buffers the registry owns.</summary>
        public static long RegisteredBytes() =>
            GpuBufferRegistry.Snapshot.Where(b => b.OwnsBuffer).Sum(b => b.Bytes);

        private static string Sanitise(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            return new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        }

        /// <summary>D13: twice the baseline median, rounded up to two significant figures.</summary>
        public static double BudgetFrom(double median)
        {
            double value = 2.0 * median;
            if (value <= 0.0) return 0.0;
            double scale = Math.Pow(10.0, Math.Floor(Math.Log10(value)) - 1.0);
            return Math.Ceiling(value / scale) * scale;
        }
    }
}

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>The allocation counter counts: without this, a zero-allocation test can pass on a broken counter.</summary>
    [NoAutoStaticsCleanup]
    public sealed class PerformanceProbeTests
    {
        private static object _kept;

        [Test]
        public void AllocatedBytesCountsAnAllocation()
        {
            Action allocate = () => _kept = new int[1000];
            long bytes = AllocationProbe.AllocatedBytes(allocate);
            Assert.That(bytes, Is.GreaterThanOrEqualTo(4000), "The allocation counter missed a 4 KB array.");
        }

        [Test]
        public void AllocatedBytesIsZeroWithoutAllocation()
        {
            int sum = 0;
            Action add = () => { for (int i = 0; i < 1000; i++) sum += i; };
            Assert.That(AllocationProbe.AllocatedBytes(add), Is.Zero);
            Assert.That(sum, Is.Positive);
        }
    }
}
