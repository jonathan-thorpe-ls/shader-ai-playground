using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Testing;
using Sonosthesia.Signals.Xas.Editor;
using Sonosthesia.Xas;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Sonosthesia.Signals.Xas.Tests
{
    /// <summary>
    /// Cost of the XAS version 2 reader and source on a real track (Phase 7
    /// section 16 and spikes S3, S4 and S7). Explicit: it needs analysis
    /// files that are not in the repository. It reads the largest
    /// <c>.xas</c> version 2 file under the folder named by the environment
    /// variable <c>XAS2_MEASUREMENT_FOLDER</c>, or under <c>../../music</c>
    /// beside the repository, and logs one line per measurement starting
    /// with "XAS v2 cost:". Run with <c>--include-explicit true</c>.
    /// </summary>
    [Explicit, Category("SignalsPerformance")]
    public sealed class Xas2CostMeasurements
    {
        private const string TemporaryAsset = TestAssets.Folder + "/Xas2CostMeasurement.xas";

        private static string FindLargestFile()
        {
            string folder = Environment.GetEnvironmentVariable("XAS2_MEASUREMENT_FOLDER");
            if (string.IsNullOrEmpty(folder))
                folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../music"));
            if (!Directory.Exists(folder))
                Assert.Ignore($"No measurement folder at '{folder}'. Set XAS2_MEASUREMENT_FOLDER.");
            string best = null;
            long bestSize = 0;
            foreach (string path in Directory.GetFiles(folder, "*.xas", SearchOption.AllDirectories))
            {
                long size = new FileInfo(path).Length;
                if (size > bestSize && Xas2File.Probe(path) == Xas2Probe.Version2)
                {
                    best = path;
                    bestSize = size;
                }
            }
            if (best == null)
                Assert.Ignore($"No XAS version 2 file under '{folder}'.");
            return best;
        }

        private static double Median(List<double> values)
        {
            values.Sort();
            return values[values.Count / 2];
        }

        private static double MedianMilliseconds(int runs, Action action)
        {
            var times = new List<double>();
            for (int run = 0; run < runs; run++)
            {
                var watch = Stopwatch.StartNew();
                action();
                watch.Stop();
                times.Add(watch.Elapsed.TotalMilliseconds);
            }
            return Median(times);
        }

        private static void Log(string text) => Debug.Log("XAS v2 cost: " + text);

        /// <summary>32 requests the file can answer: 8 values, 4 windows, 4 envelopes and 16 over its densest event streams.</summary>
        private static List<Xas2Request> Requests(Xas2File file)
        {
            Xas2Catalogue catalogue = file.Catalogue;
            List<Xas2ComponentInfo> scalars = catalogue.Components
                .Where(component => component.Dimension == 1 && !component.Baked && !component.Monotonic)
                .ToList();
            List<Xas2EventStreamInfo> points = catalogue.EventStreams
                .Where(stream => stream.Semantics == Xas2Semantics.Point && stream.Count > 0)
                .OrderByDescending(stream => stream.Count)
                .ToList();
            Assert.That(scalars.Count, Is.GreaterThan(0), "the file has scalar signals");
            Assert.That(points.Count, Is.GreaterThan(0), "the file has point event streams");
            bool bars = catalogue.SupportsUnit(Xas2Unit.Bar);
            bool beats = catalogue.SupportsUnit(Xas2Unit.Beat);

            var requests = new List<Xas2Request>();
            for (int index = 0; index < 8; index++)
            {
                Xas2ComponentInfo component = scalars[index % scalars.Count];
                requests.Add(new Xas2Request
                {
                    Signal = component.Name,
                    Mode = component.HasRange ? Xas2ValueMode.Normalised : Xas2ValueMode.Raw,
                    // Past the first round of signals: the same signals a little ahead, so every request is distinct.
                    Offset = new Xas2Duration(0.25 * (index / scalars.Count))
                });
            }
            for (int index = 0; index < 4; index++)
            {
                requests.Add(new Xas2Request
                {
                    Signal = scalars[index % scalars.Count].Name,
                    Op = Xas2RequestOp.Window,
                    Width = index == 3 && bars ? new Xas2Duration(1, Xas2Unit.Bar) : new Xas2Duration(0.2 * (index + 1)),
                    Alignment = Xas2Alignment.Centred,
                    Shape = index % 2 == 0 ? Xas2Shape.Gaussian : Xas2Shape.Box
                });
            }
            for (int index = 0; index < 4; index++)
            {
                requests.Add(new Xas2Request
                {
                    Signal = points[index % points.Count].Name,
                    Op = Xas2RequestOp.Envelope,
                    Attack = new Xas2Duration(0.04),
                    Decay = index % 2 == 1 && beats ? new Xas2Duration(0.5, Xas2Unit.Beat) : new Xas2Duration(0.3 + 0.1 * index),
                    LeadIsAttack = true,
                    Fall = Xas2Curve.EaseOut
                });
            }
            Xas2RequestOp[] perStream = { Xas2RequestOp.Trigger, Xas2RequestOp.Since, Xas2RequestOp.Until };
            for (int index = 0; index < 12; index++)
            {
                requests.Add(new Xas2Request
                {
                    Signal = points[(index / 3) % points.Count].Name,
                    Op = perStream[index % 3],
                    // Past the first round of streams: the same measures in beats (or with a lead for triggers).
                    Unit = index / 3 >= points.Count && beats && index % 3 != 0 ? Xas2Unit.Beat : Xas2Unit.Seconds,
                    Lead = index / 3 >= points.Count && index % 3 == 0 ? new Xas2Duration(0.02 * (index / 3)) : default
                });
            }
            for (int index = 0; index < 2; index++)
            {
                requests.Add(new Xas2Request
                {
                    Signal = points[index % points.Count].Name,
                    Op = Xas2RequestOp.Approach,
                    Length = bars ? new Xas2Duration(index + 1, Xas2Unit.Bar) : new Xas2Duration(2.0 * (index + 1)),
                    Curve = Xas2Curve.EaseIn
                });
                requests.Add(new Xas2Request
                {
                    Signal = points[index % points.Count].Name,
                    Op = Xas2RequestOp.Rate,
                    Width = new Xas2Duration(1.0 + index),
                    Alignment = Xas2Alignment.Centred
                });
            }
            return requests;
        }

        private static Xas2RequestSet RequestSet(List<Xas2Request> requests)
        {
            var inputs = new List<RigInput>();
            var seen = new HashSet<string>();
            foreach (Xas2Request request in requests)
                if (seen.Add(request.ToName()))
                    inputs.Add(request);
            CompiledControlGraph graph = Xas2Rig.BuildGraph(inputs);
            var set = new Xas2RequestSet();
            var problems = new List<string>();
            set.AddGraph(graph, problems);
            UnityEngine.Object.DestroyImmediate(graph);
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            return set;
        }

        [Test]
        public void MeasureTheLargestFile()
        {
            string path = FindLargestFile();
            byte[] bytes = File.ReadAllBytes(path);
            double megabytes = bytes.Length / (1024.0 * 1024.0);
            Xas2File file = Xas2File.Open(bytes);
            Xas2Catalogue catalogue = file.Catalogue;
            Log($"file of {megabytes:0.00} MB, {file.Duration:0.0} s, {catalogue.Components.Count} components, " +
                $"{catalogue.EventStreams.Count} event streams, {file.ChunkCount} chunks.");

            // Open: header, descriptor, index (budget 5 ms).
            Xas2File.Open(bytes, false);
            double open = MedianMilliseconds(15, () => Xas2File.Open(bytes, false));
            double openChecked = MedianMilliseconds(15, () => Xas2File.Open(bytes));
            Log($"open {open:0.00} ms without checksums, {openChecked:0.00} ms with them (budget 5 ms).");

            // S3: the descriptor alone, through the bundled JSON reader (budget 5 ms).
            int descriptorOffset = (int)BitConverter.ToUInt32(bytes, 24);
            int descriptorSize = (int)BitConverter.ToUInt32(bytes, 28);
            double parse = MedianMilliseconds(15, () => Xas2JsonValue.Parse(bytes, descriptorOffset, descriptorSize));
            Log($"descriptor of {descriptorSize / 1024.0:0.0} KB parsed in {parse:0.00} ms (S3 gate 5 ms); " +
                $"metadata keys: {catalogue.Metadata.Count}, baked recipes: {catalogue.Components.Count(c => c.Baked && c.Recipe != null)}.");

            // Decode each stream once on a fresh file (budget 2 ms for one bound stream).
            // Once before on another copy, so that the figures are not the first run of the decoding code.
            Xas2File rehearsal = Xas2File.Open(bytes, false);
            foreach (Xas2ComponentInfo component in catalogue.Components)
                rehearsal.GetComponent(component.Name);
            foreach (Xas2EventStreamInfo stream in catalogue.EventStreams)
                rehearsal.GetEvents(stream.Name);
            var decodeTimes = new List<double>();
            string slowest = null;
            double slowestTime = 0;
            Xas2File fresh = Xas2File.Open(bytes, false);
            var decoded = new HashSet<int>();
            foreach (Xas2ComponentInfo component in catalogue.Components)
            {
                if (!decoded.Add(component.StreamId))
                    continue;
                var watch = Stopwatch.StartNew();
                fresh.GetComponent(component.Name);
                watch.Stop();
                decodeTimes.Add(watch.Elapsed.TotalMilliseconds);
                if (watch.Elapsed.TotalMilliseconds > slowestTime)
                {
                    slowestTime = watch.Elapsed.TotalMilliseconds;
                    slowest = $"{component.StreamName} ({component.FrameCount} frames of " +
                              $"{catalogue.Components.Count(other => other.StreamId == component.StreamId)} components)";
                }
            }
            foreach (Xas2EventStreamInfo stream in catalogue.EventStreams)
            {
                if (!decoded.Add(stream.StreamId))
                    continue;
                var watch = Stopwatch.StartNew();
                fresh.GetEvents(stream.Name);
                watch.Stop();
                decodeTimes.Add(watch.Elapsed.TotalMilliseconds);
                if (watch.Elapsed.TotalMilliseconds > slowestTime)
                {
                    slowestTime = watch.Elapsed.TotalMilliseconds;
                    slowest = $"{stream.Name} ({stream.Count} records)";
                }
            }
            double decodeTotal = decodeTimes.Sum();
            Log($"decode of {decodeTimes.Count} streams: median {Median(decodeTimes):0.000} ms, slowest {slowestTime:0.00} ms " +
                $"for {slowest}, all streams {decodeTotal:0.0} ms (budget 2 ms for one bound stream). " +
                $"Every stream decoded takes {fresh.DecodedBytes / (1024.0 * 1024.0):0.00} MB beside the {megabytes:0.00} MB file.");

            // Resolve 32 requests (budget 10 ms once per clip).
            List<Xas2Request> requests = Requests(file);
            Xas2RequestSet set = RequestSet(requests);
            Assert.That(set.Count, Is.EqualTo(32), "32 distinct requests");
            var problems = new List<string>();
            Xas2File cold = Xas2File.Open(bytes, false);
            var coldWatch = Stopwatch.StartNew();
            Xas2Sampler[] samplers = set.Bind(cold, Xas2ClipRange.Whole(cold), problems);
            coldWatch.Stop();
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            double warm = MedianMilliseconds(9, () => set.Bind(cold, Xas2ClipRange.Whole(cold), null));
            Log($"resolve {set.Count} requests: {coldWatch.Elapsed.TotalMilliseconds:0.00} ms the first time " +
                $"(decoding {cold.DecodedStreams} streams and building views and trigger tables), {warm:0.00} ms once decoded (budget 10 ms).");

            // Memory once bound (budget: under twice the file).
            double decodedMegabytes = cold.DecodedBytes / (1024.0 * 1024.0);
            Log($"memory with {set.Count} requests bound: file {megabytes:0.00} MB + decoded {decodedMegabytes:0.00} MB " +
                $"= {(megabytes + decodedMegabytes) / megabytes:0.00} x the file (budget 2 x).");

            // Per frame: every continuous request evaluated and every trigger searched (budget 0.1 ms, 0 bytes).
            Span<float> value = stackalloc float[ControlValueType.MaximumWidth];
            const double step = 1.0 / 60;
            int frames = Math.Min((int)(cold.Duration / step) - 1, 6000);
            double sink = 0;
            for (int frame = 0; frame < 120; frame++)
                sink += EvaluateFrame(samplers, frame * step, step, value);
            using AllocationMeter meter = AllocationMeter.Start();
            var frameWatch = Stopwatch.StartNew();
            for (int frame = 1; frame <= frames; frame++)
                sink += EvaluateFrame(samplers, frame * step, step, value);
            frameWatch.Stop();
            long allocated = meter.Bytes;
            double perFrame = frameWatch.Elapsed.TotalMilliseconds / frames;
            Log($"per frame, {set.Count} requests including 4 envelopes and 4 windows: {perFrame * 1000:0.0} us " +
                $"over {frames} frames at 60 Hz, {allocated} bytes allocated (budget 100 us, 0 bytes).");
            Assert.That(allocated, Is.EqualTo(0));

            // Each kind of request on its own.
            var byOp = new SortedDictionary<string, (double Time, int Count)>();
            for (int index = 0; index < samplers.Length; index++)
            {
                Xas2Sampler sampler = samplers[index];
                if (sampler.IsEvent)
                    continue;
                var watch = Stopwatch.StartNew();
                for (int frame = 1; frame <= frames; frame++)
                {
                    sampler.Evaluate(frame * step, value);
                    sink += value[0];
                }
                watch.Stop();
                string op = sampler.Request.Op.ToString();
                byOp.TryGetValue(op, out (double Time, int Count) entry);
                byOp[op] = (entry.Time + watch.Elapsed.TotalMilliseconds * 1000 / frames, entry.Count + 1);
            }
            Log("per request: " + string.Join(", ", byOp.Select(pair => $"{pair.Key} {pair.Value.Time / pair.Value.Count:0.00} us")) + ".");

            // A window 8 bars wide (budget 0.02 ms per request).
            bool bars = catalogue.SupportsUnit(Xas2Unit.Bar);
            var wide = new Xas2Request
            {
                Signal = requests[0].Signal,
                Op = Xas2RequestOp.Window,
                Width = bars ? new Xas2Duration(8, Xas2Unit.Bar) : new Xas2Duration(16.0),
                Alignment = Xas2Alignment.Centred,
                Shape = Xas2Shape.Gaussian
            };
            Xas2Sampler wideSampler = Xas2Sampler.Create(wide, ControlValueType.Float, cold, Xas2ClipRange.Whole(cold), out string problem);
            Assert.That(wideSampler, Is.Not.Null, problem);
            for (int frame = 0; frame < 120; frame++)
                wideSampler.Evaluate(frame * step, value);
            var wideWatch = Stopwatch.StartNew();
            for (int frame = 1; frame <= frames; frame++)
            {
                wideSampler.Evaluate(frame * step, value);
                sink += value[0];
            }
            wideWatch.Stop();
            Log($"window of {(bars ? "8 bars" : "16 s")} over '{wide.Signal}' (Gaussian, centred): " +
                $"{wideWatch.Elapsed.TotalMilliseconds * 1000 / frames:0.0} us per request (budget 20 us).");
            Assert.That(double.IsNaN(sink), Is.False);

            // Clip preview from the data an import prepares (budget 0.2 ms per visible clip).
            Xas2Analysis analysis = Xas2Analysis.CreateFromBytes(bytes, "Measurement");
            try
            {
                Xas2PreviewData preview = analysis.Preview;
                const int columns = 1200;
                var low = new float[columns];
                var high = new float[columns];
                double duration = analysis.Duration;
                for (int warmUp = 0; warmUp < 50; warmUp++)
                    Xas2PreviewRenderer.ComputeCurve(preview, duration, 0, duration, columns, low, high);
                const int iterations = 2000;
                var previewWatch = Stopwatch.StartNew();
                for (int iteration = 0; iteration < iterations; iteration++)
                {
                    double start = duration * 0.1 * (iteration % 5);
                    double end = start + duration * (iteration % 2 == 0 ? 0.5 : 0.05);
                    Xas2PreviewRenderer.ComputeCurve(preview, duration, start, end, columns, low, high);
                    Xas2PreviewRenderer.VisibleSections(preview, start, end, out _, out _);
                    Xas2PreviewRenderer.VisibleBars(preview, start, end, out _, out _);
                }
                previewWatch.Stop();
                Log($"clip preview: {previewWatch.Elapsed.TotalMilliseconds * 1000 / iterations:0.0} us per clip at {columns} px, " +
                    $"{preview.SectionStarts.Length} sections, {preview.BarTimes.Length} bars, {preview.CurveBuckets} curve buckets (budget 200 us).");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(analysis);
            }
        }

        private static double EvaluateFrame(Xas2Sampler[] samplers, double t, double step, Span<float> value)
        {
            double sink = 0;
            for (int index = 0; index < samplers.Length; index++)
            {
                Xas2Sampler sampler = samplers[index];
                if (sampler.IsEvent)
                {
                    // What the mixer does for a trigger, without the event buffer: the records in (t - step, t].
                    ReadOnlySpan<double> times = sampler.FireTimes;
                    int low = 0, high = times.Length;
                    while (low < high)
                    {
                        int middle = (low + high) / 2;
                        if (times[middle] <= t - step) low = middle + 1;
                        else high = middle;
                    }
                    while (low < times.Length && times[low] <= t)
                    {
                        sink += times[low];
                        low++;
                    }
                    continue;
                }
                sampler.Evaluate(t, value);
                sink += value[0];
            }
            return sink;
        }

        /// <summary>Spike S4: importing the file as an asset (budget 0.5 s). Copies it into Assets and removes it again.</summary>
        [Test]
        public void MeasureTheImport()
        {
            string path = FindLargestFile();
            try
            {
                TestAssets.Begin();
                File.Copy(path, TemporaryAsset, true);
                var watch = Stopwatch.StartNew();
                AssetDatabase.ImportAsset(TemporaryAsset, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                watch.Stop();
                var analysis = AssetDatabase.LoadAssetAtPath<Xas2Analysis>(TemporaryAsset);
                Assert.That(analysis, Is.Not.Null);
                Assert.That(analysis.IsValid, Is.True, analysis.Error);
                double first = watch.Elapsed.TotalMilliseconds;
                watch.Restart();
                AssetDatabase.ImportAsset(TemporaryAsset, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                watch.Stop();
                string artifact = AssetDatabase.GUIDFromAssetPath(TemporaryAsset).ToString();
                Log($"import of {new FileInfo(path).Length / (1024.0 * 1024.0):0.00} MB: {first:0} ms the first time, " +
                    $"{watch.Elapsed.TotalMilliseconds:0} ms again (validation with checksums, preview data, asset write; S4 gate 500 ms). Asset {artifact}.");
            }
            finally
            {
                TestAssets.Clear();
            }
        }
    }
}
