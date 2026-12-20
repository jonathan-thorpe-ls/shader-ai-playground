using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unity.Collections;
using Unity.Profiling;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Spike S1 of Reactive Geometry Phase 9 (plan §6, M2), kept as a record: a buffer of 256 x 80
    /// bytes written by a kernel each frame with the frame's number, requested each frame into a
    /// ring of four native arrays (or, as a fall-back, by the plain request), and read without
    /// waiting. Measures (a) that it works on this API, (b) the managed bytes a frame allocates,
    /// (c) the order of arrival, (d) the age at arrival in frames and milliseconds, (e) the CPU
    /// cost of a request, (f) where in the frame the callback runs. Writes
    /// <c>Temp/ProcGeoSpikes/S1_&lt;variant&gt;_&lt;fps&gt;.txt</c>. Explicit.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class TouchReadbackSpike
    {
        public const string Category = "ProcGeoSpike";
        private const string ShaderPath = "Packages/com.sonosthesia.procgeo/Tests/PlayMode/Spikes/TouchReadbackSpike.compute";
        private const int Records = 256;
        private const int Words = 20;
        private const int Ring = 4;
        private const int ControlFrames = 240;

        public enum Variant
        {
            IntoNativeArray,
            Plain
        }

        private static IEnumerable<TestCaseData> Cases()
        {
            foreach (Variant variant in new[] { Variant.IntoNativeArray, Variant.Plain })
            foreach (int fps in new[] { 60, 120 })
                yield return new TestCaseData(variant, fps).SetName($"S1_{variant}_{fps}fps").Returns(null);
        }

        /// <summary>Where the frame is, set by <see cref="SpikeEarly"/> and <see cref="SpikeLate"/>.</summary>
        internal static string Phase = "";
        internal static int PhaseFrame;

        private ComputeShader _shader;
        private GraphicsBuffer _buffer;
        private NativeArray<uint>[] _ring;
        private readonly bool[] _inFlight = new bool[Ring];
        private readonly int[] _requestFrame = new int[Ring];
        private readonly double[] _requestTime = new double[Ring];
        private Action<AsyncGPUReadbackRequest> _callback;
        private readonly List<int> _ageFrames = new();
        private readonly List<double> _ageMs = new();
        private readonly Dictionary<string, int> _phases = new();
        private int _lastArrived = -1;
        private int _outOfOrder, _errors, _skipped, _received, _wrongData;

        [UnityTest, Explicit, Category(Category), TestCaseSource(nameof(Cases))]
        public IEnumerator ReadsASmallBufferBackWithoutWaiting(Variant variant, int fps)
        {
#if UNITY_EDITOR
            Assume.That(SystemInfo.supportsComputeShaders && SystemInfo.supportsAsyncGPUReadback);
            // NUnit keeps one instance for every case.
            _ageFrames.Clear();
            _ageMs.Clear();
            _phases.Clear();
            Array.Clear(_inFlight, 0, Ring);
            _lastArrived = -1;
            _outOfOrder = _errors = _skipped = _received = _wrongData = 0;
            _shader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(ShaderPath);
            Assert.That(_shader, Is.Not.Null, ShaderPath);
            int kernel = _shader.FindKernel("SpikeWrite");
            _buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Records * Words, 4);
            _ring = new NativeArray<uint>[Ring];
            for (int i = 0; i < Ring; i++) _ring[i] = new NativeArray<uint>(Records * Words, Allocator.Persistent);
            _callback = variant == Variant.IntoNativeArray ? OnIntoArray : OnPlain;
            GameObject markers = new("S1 markers");
            markers.AddComponent<SpikeEarly>();
            markers.AddComponent<SpikeLate>();
            int previousRate = Application.targetFrameRate, previousSync = QualitySettings.vSyncCount;
            Application.targetFrameRate = fps;
            QualitySettings.vSyncCount = 0;
            using ProfilerRecorder allocated = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            List<double> requestMs = new();
            long controlBytes = 0, measuredBytes = 0;
            int controlFramesAllocating = 0, measuredFramesAllocating = 0;
            int measureFrames = fps * 10;
            double start = 0;
            try
            {
                // Settle.
                for (int i = 0; i < 60; i++)
                {
                    Write(kernel);
                    yield return null;
                }
                // Control: the kernel alone.
                for (int i = 0; i < ControlFrames; i++)
                {
                    Write(kernel);
                    yield return null;
                    long bytes = allocated.LastValue;
                    controlBytes += bytes;
                    if (bytes > 0) controlFramesAllocating++;
                }
                // Measured: the kernel and a request each frame.
                start = Time.realtimeSinceStartupAsDouble;
                int startFrame = Time.frameCount;
                for (int i = 0; i < measureFrames; i++)
                {
                    Write(kernel);
                    long before = Stopwatch.GetTimestamp();
                    Request(variant);
                    requestMs.Add((Stopwatch.GetTimestamp() - before) * 1000.0 / Stopwatch.Frequency);
                    yield return null;
                    // Skip the first second: the first requests warm the path.
                    if (i < fps) continue;
                    long bytes = allocated.LastValue;
                    measuredBytes += bytes;
                    if (bytes > 0) measuredFramesAllocating++;
                }
                double seconds = Time.realtimeSinceStartupAsDouble - start;
                int frames = Time.frameCount - startFrame;
                // Let the last ones arrive.
                for (int i = 0; i < 10; i++) yield return null;

                double[] ages = _ageFrames.Select(a => (double)a).OrderBy(a => a).ToArray();
                double[] ms = _ageMs.OrderBy(a => a).ToArray();
                double[] cost = requestMs.Skip(fps).OrderBy(a => a).ToArray();
                double P(double[] sorted, double q) => sorted.Length == 0 ? double.NaN : sorted[Math.Min(sorted.Length - 1, (int)Math.Floor(q * sorted.Length))];
                string phases = string.Join(", ", _phases.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}"));
                string line = string.Format(CultureInfo.InvariantCulture,
                    "S1 {0} at {1} fps asked: {2:0.0} fps measured over {3} frames; received {4}, skipped {5}, errors {6}, " +
                    "wrong data {7}, out of order {8}; age in frames median {9}, p99 {10}, max {11}; age in ms median {12:0.00}, p99 {13:0.00}, " +
                    "max {14:0.00}; request CPU ms median {15:0.0000}, p99 {16:0.0000}; allocation: control {17} B in {18} of {19} frames, " +
                    "measured {20} B in {21} of {22} frames; callback runs: {23}; {24}, {25}, {26}, {27}",
                    variant, fps, frames / seconds, frames, _received, _skipped, _errors, _wrongData, _outOfOrder,
                    P(ages, 0.5), P(ages, 0.99), ages.LastOrDefault(), P(ms, 0.5), P(ms, 0.99), ms.LastOrDefault(),
                    P(cost, 0.5), P(cost, 0.99), controlBytes, controlFramesAllocating, ControlFrames,
                    measuredBytes, measuredFramesAllocating, measureFrames - fps, phases,
                    SystemInfo.graphicsDeviceName, SystemInfo.graphicsDeviceType, Application.unityVersion,
                    Application.isFocused ? "focused" : "not focused");
                Debug.Log(line);
                TestContext.WriteLine(line);
                Directory.CreateDirectory("Temp/ProcGeoSpikes");
                File.WriteAllText($"Temp/ProcGeoSpikes/S1_{variant}_{fps}.txt", line + "\n");

                Assert.That(_errors, Is.Zero, "(a) requests that failed");
                Assert.That(_wrongData, Is.Zero, "(a) snapshots whose data was not the frame's");
                Assert.That(_received, Is.GreaterThan(measureFrames / 2), "(a) snapshots received");
                Assert.That(_outOfOrder, Is.Zero, "(c) snapshots out of order");
            }
            finally
            {
                Application.targetFrameRate = previousRate;
                QualitySettings.vSyncCount = previousSync;
                Object.Destroy(markers);
                AsyncGPUReadback.WaitAllRequests();
                for (int i = 0; i < Ring; i++) if (_ring[i].IsCreated) _ring[i].Dispose();
                _buffer.Release();
            }
#else
            Assert.Ignore("Needs the Editor to load the spike's kernel.");
            yield break;
#endif
        }

        private void Write(int kernel)
        {
            _shader.SetInt("_Frame", Time.frameCount);
            _shader.SetInt("_RecordCount", Records);
            _shader.SetBuffer(kernel, "_Records", _buffer);
            _shader.Dispatch(kernel, (Records + 63) / 64, 1, 1);
        }

        private void Request(Variant variant)
        {
            int slot = -1;
            for (int i = 0; i < Ring; i++)
                if (!_inFlight[i]) { slot = i; break; }
            if (slot < 0)
            {
                _skipped++;
                return;
            }
            _inFlight[slot] = true;
            _requestFrame[slot] = Time.frameCount;
            _requestTime[slot] = Time.realtimeSinceStartupAsDouble;
            if (variant == Variant.IntoNativeArray)
                AsyncGPUReadback.RequestIntoNativeArray(ref _ring[slot], _buffer, _callback);
            else
                AsyncGPUReadback.Request(_buffer, _callback);
        }

        private void OnIntoArray(AsyncGPUReadbackRequest request) => Arrived(request, true);
        private void OnPlain(AsyncGPUReadbackRequest request) => Arrived(request, false);

        private void Arrived(AsyncGPUReadbackRequest request, bool intoArray)
        {
            if (request.hasError)
            {
                _errors++;
                // Which slot failed is unknown: free the oldest.
                FreeOldest();
                return;
            }
            NativeArray<uint> data = request.GetData<uint>();
            int frame = (int)data[0];
            int slot = -1;
            for (int i = 0; i < Ring; i++)
                if (_inFlight[i] && _requestFrame[i] == frame) { slot = i; break; }
            if (slot < 0)
            {
                _wrongData++;
                FreeOldest();
                return;
            }
            if (data[Words] != (uint)frame || data[Words + 1] != 1u) _wrongData++;
            if (frame <= _lastArrived) _outOfOrder++;
            _lastArrived = frame;
            _received++;
            _ageFrames.Add(Time.frameCount - frame);
            _ageMs.Add((Time.realtimeSinceStartupAsDouble - _requestTime[slot]) * 1000.0);
            string where = PhaseFrame == Time.frameCount ? $"after {Phase}" : $"before Update (last: {Phase} of frame -{Time.frameCount - PhaseFrame})";
            _phases[where] = _phases.TryGetValue(where, out int n) ? n + 1 : 1;
            _inFlight[slot] = false;
        }

        private void FreeOldest()
        {
            int oldest = -1;
            for (int i = 0; i < Ring; i++)
                if (_inFlight[i] && (oldest < 0 || _requestFrame[i] < _requestFrame[oldest])) oldest = i;
            if (oldest >= 0) _inFlight[oldest] = false;
        }
    }

    /// <summary>Marks the start of Update for the spike.</summary>
    [DefaultExecutionOrder(-10000)]
    internal sealed class SpikeEarly : MonoBehaviour
    {
        private void Update()
        {
            TouchReadbackSpike.Phase = "Update (first)";
            TouchReadbackSpike.PhaseFrame = Time.frameCount;
        }

        private void LateUpdate()
        {
            TouchReadbackSpike.Phase = "LateUpdate (first)";
            TouchReadbackSpike.PhaseFrame = Time.frameCount;
        }
    }

    /// <summary>Marks the end of LateUpdate (after the channel hub's step at 900).</summary>
    [DefaultExecutionOrder(10000)]
    internal sealed class SpikeLate : MonoBehaviour
    {
        private void LateUpdate()
        {
            TouchReadbackSpike.Phase = "LateUpdate (last, after the hub's step)";
            TouchReadbackSpike.PhaseFrame = Time.frameCount;
        }
    }
}
