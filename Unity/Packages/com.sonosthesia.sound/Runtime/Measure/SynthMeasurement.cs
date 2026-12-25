// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan, M6). The methods are those of the phase 1
// measurements (MessageToAudioDelay, LiveNoteMargin, LiveBlockDuration) and of phase 3's
// sequence runs (FrameRecorder), moved into the host so that a player can run them.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;

namespace Sonosthesia.Sound.Measure
{
    /// <summary>What one <see cref="SynthMeasurement"/> run found. Flat, for <c>JsonUtility</c>.</summary>
    [Serializable]
    public sealed class SynthMeasurementResult
    {
        public string label;
        public string startedUtc;
        public string failure;
        public string jsonPath;
        /// <summary>
        /// The length of every main-thread frame of the sequence part, one per line in
        /// milliseconds, written beside the JSON file (phase 4, M1: the jitter sequences of the
        /// zipper measure). Null when not written.
        /// </summary>
        public string framesPath;

        [Header("Where")]
        public string platform;
        public string deviceModel;
        public string operatingSystem;
        public bool isEditor;
        public bool batchMode;
        public bool focusedAtStart;
        public int screenWidth, screenHeight;
        public float screenDpi;
        public int targetFrameRate, vSyncCount;
        public float seconds;
        /// <summary>The generator's input path and how far ahead it schedules a live event, in frames (phase 3, M9).</summary>
        public string inputPath;
        public int latencyFrames;

        [Header("Audio configuration")]
        public int sampleRate;
        public int bufferFrames;
        public int dspBufferSize;
        public int numBuffers;
        public string speakerMode;
        public double measuredFramesPerSecond;

        [Header("Default sequence")]
        public float sequenceSeconds;
        public int sequenceBlocks;
        public int dspGaps;
        public int frames;
        public int unfocusedFrames;
        public double frameMedianMs, frameP99Ms, longestFrameMs;
        public int framesOver50Ms, framesOver100Ms;
        public int gcCollections;
        public int sequenceEvents;
        public long marginMin;
        public double marginMedian;
        public long lateEvents;
        public int lateClusters;
        public long latestLateFrames;
        public long lateAfterStalls;
        /// <summary>The longest stalls over 50 ms: start, length, GC, flags, late events in the next second.</summary>
        public string longestStalls;
        /// <summary>Stalls over 50 ms during which the Editor was compiling or refreshing assets (Editor only).</summary>
        public int stallsCompilingOrRefreshing;
        public long eventsDropped, clampedSamples, nonFiniteResets;
        public double blockMedianUs, blockP999Us, blockMaxUs;

        [Header("Live notes (one note-on and one note-off per frame)")]
        public int liveEvents;
        public long liveMarginMin;
        public double liveMarginP1, liveMarginMedian;
        public long liveMarginMax;
        public long liveLate;

        [Header("Message to audio delay")]
        public int stamps;
        public double delayMinMs, delayMedianMs, delayP95Ms, delayP99Ms, delayMaxMs;

        [Header("Block duration, eight ladder notes")]
        public double unison1MedianUs, unison1P99Us, unison1MaxUs, unison1Percent;
        public int unison1Active;
        public double unison4MedianUs, unison4P99Us, unison4MaxUs, unison4Percent;
        public int unison4Active;

        /// <summary>One line, invariant culture, starting with the label (phase 3 plan §5.2).</summary>
        public string Summary()
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append(label).Append(' ');
            if (!string.IsNullOrEmpty(failure)) sb.Append("FAILED: ").Append(failure).Append("; ");
            sb.AppendFormat(inv, "{0} {1}, {2}{3}, focused at start {4}, screen {5}x{6} at {7:F0} dpi; ",
                platform, deviceModel, isEditor ? "Editor" : "player", batchMode ? " (batch mode)" : "", focusedAtStart,
                screenWidth, screenHeight, screenDpi);
            sb.AppendFormat(inv, "input {0}, {1} frames ahead; ", inputPath, latencyFrames);
            sb.AppendFormat(inv, "audio {0} Hz, buffer {1} frames (DSP buffer {2} x {3}), {4:F0} frames/s; ",
                sampleRate, bufferFrames, dspBufferSize, numBuffers, measuredFramesPerSecond);
            sb.AppendFormat(inv, "sequence {0:F0} s: {1} frames, median {2:F2} ms, p99 {3:F2} ms, longest {4:F1} ms, {5} over 50 ms, {6} over 100 ms, unfocused {7}, GC {8}; ",
                sequenceSeconds, frames, frameMedianMs, frameP99Ms, longestFrameMs, framesOver50Ms, framesOver100Ms, unfocusedFrames, gcCollections);
            sb.AppendFormat(inv, "{0} events, margin min {1} median {2} frames, late {3} in {4} clusters (latest {5} frames, {6} within 1 s of a stall), dropped {7}, clamped {8}, resets {9}, dspTime gaps {10}; ",
                sequenceEvents, marginMin, marginMedian, lateEvents, lateClusters, latestLateFrames, lateAfterStalls, eventsDropped, clampedSamples, nonFiniteResets, dspGaps);
            sb.AppendFormat(inv, "block median {0:F1} us, p99.9 {1:F1}, max {2:F1}; ", blockMedianUs, blockP999Us, blockMaxUs);
            sb.AppendFormat(inv, "live notes: {0} events, margin min {1} p1 {2} median {3} max {4} frames, late {5}; ",
                liveEvents, liveMarginMin, liveMarginP1, liveMarginMedian, liveMarginMax, liveLate);
            sb.AppendFormat(inv, "message to audio: {0} stamps, min {1:F2} median {2:F2} p95 {3:F2} p99 {4:F2} max {5:F2} ms; ",
                stamps, delayMinMs, delayMedianMs, delayP95Ms, delayP99Ms, delayMaxMs);
            sb.AppendFormat(inv, "eight ladder notes, unison 1: median {0:F1} us ({1:F2} % of the block), p99 {2:F1}, max {3:F1}, {4} active; ",
                unison1MedianUs, unison1Percent, unison1P99Us, unison1MaxUs, unison1Active);
            sb.AppendFormat(inv, "unison 4: median {0:F1} us ({1:F2} %), p99 {2:F1}, max {3:F1}, {4} active",
                unison4MedianUs, unison4Percent, unison4P99Us, unison4MaxUs, unison4Active);
            if (!string.IsNullOrEmpty(longestStalls)) sb.Append("; stalls (").Append(stallsCompilingOrRefreshing.ToString(inv)).Append(" compiling or refreshing): ").Append(longestStalls);
            if (!string.IsNullOrEmpty(jsonPath)) sb.Append("; ").Append(jsonPath);
            return sb.ToString();
        }
    }

    /// <summary>
    /// Measures a synthesizer where it runs (phase 3 plan §5.2): the default sequence with its
    /// arrival margins, late events and main-thread frames; live notes at one note-on and one
    /// note-off per frame; the delay from a send to the block that applies it; block durations at
    /// eight ladder notes, unison 1 and 4; and the audio configuration granted. Writes one line
    /// starting with <see cref="label"/> to the log and a JSON file to
    /// <c>Application.persistentDataPath/Measurements</c>.
    /// <para>
    /// Started by <see cref="StartMeasurement"/> (the phone layout's Status tab, a test) or, in a
    /// player, by the command-line argument <c>-soundMeasure &lt;seconds&gt;</c>, which quits when
    /// done. Each part restarts the generator's instance (its capture is sized when the instance
    /// is created), so held notes stop. The patch, the frame rate and the capture sizes are put
    /// back at the end. The synth plays the default patch during the run, at -30 dB for the
    /// live notes and block parts. Main thread only.
    /// </para>
    /// </summary>
    [AddComponentMenu("Sonosthesia/Sound/Synth Measurement")]
    public sealed class SynthMeasurement : MonoBehaviour
    {
        public const string CommandLineArgument = "-soundMeasure";
        /// <summary>Optional with <see cref="CommandLineArgument"/>: <c>Pipe</c> or <c>Direct</c>.</summary>
        public const string PathArgument = "-soundPath";
        /// <summary>Optional: frames ahead for the chosen path.</summary>
        public const string LatencyArgument = "-soundLatency";
        /// <summary>Optional: the label (M6, M9).</summary>
        public const string LabelArgument = "-soundLabel";
        /// <summary>
        /// Optional (phase 5, M20): the scene to measure in. A scene other than
        /// <see cref="MeasuredScene"/> is measured by the demos' scene measurement, which loads it
        /// and measures every generator together; this measurement then does not run.
        /// </summary>
        public const string SceneArgument = "-soundScene";
        /// <summary>The scene this measurement is made in: the first scene of the players.</summary>
        public const string MeasuredScene = "SynthPlay";
        public const float MinSeconds = 30f;

        public SubtractiveSynthGenerator synth;
        [Tooltip("The first word of the log line and of the JSON file's name: the milestone (M6, M9).")]
        public string label = "M6";
        [Tooltip("The whole run; the sequence takes what the other parts leave.")]
        [Min(MinSeconds)] public float seconds = 300f;
        [Tooltip("Live events, one note-on and one note-off per frame (phase 1: 1000).")]
        [Min(2)] public int liveEvents = 1000;
        [Tooltip("Stamps, one per frame while the sequence plays (phase 1: 500).")]
        [Min(1)] public int stamps = 500;
        [Tooltip("Seconds of blocks measured at each unison count (phase 1: 5).")]
        [Min(0.5f)] public float blockSeconds = 5f;
        [Tooltip("Quit the application when done (the command line sets it).")]
        public bool quitWhenDone;

        [NonSerialized] SynthMeasurementResult _result;
        [NonSerialized] float[] _frameMilliseconds;
        [NonSerialized] SequenceSynthInput _sequence;
        [NonSerialized] SynthPatch _savedPatch;
        [NonSerialized] int _savedFrameRate;
        [NonSerialized] int _savedFrames, _savedBlocks, _savedDelays, _savedMargins;
        [NonSerialized] bool _running;
        [NonSerialized] string _part = "";
        [NonSerialized] float _partStart, _partSeconds;

        public bool IsRunning => _running;
        /// <summary>The last finished run; null before one.</summary>
        public SynthMeasurementResult Result => _result;
        /// <summary>The part running and its progress, for a status display; empty when idle.</summary>
        public string Progress => !_running ? "" : _partSeconds > 0f
            ? string.Format(CultureInfo.InvariantCulture, "{0}: {1:F0} of {2:F0} s", _part, Time.realtimeSinceStartup - _partStart, _partSeconds)
            : _part;
        /// <summary>Raised on the main thread when a run ends, with its result.</summary>
        public event Action<SynthMeasurementResult> Completed;

        /// <summary>Starts a run on <see cref="synth"/>. False when one is running or there is no synth.</summary>
        public bool StartMeasurement()
        {
            if (_running || synth == null || !isActiveAndEnabled) return false;
            StartCoroutine(Run());
            return true;
        }

        /// <summary>A run stops with its coroutine; what it changed is put back.</summary>
        void OnDisable()
        {
            if (!_running) return;
            Restore();
            _running = false;
        }

        IEnumerator Run()
        {
            _running = true;
            _result = new SynthMeasurementResult { label = label, startedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture), seconds = seconds };
            Describe(_result);
            _result.inputPath = synth.inputPath.ToString();
            _result.latencyFrames = synth.inputPath == SynthInputPath.Direct ? synth.directLatencyFrames : synth.latencyFrames;
            _savedPatch = synth.CapturePatch(synth.initialPatch != null ? synth.initialPatch.name : "");
            _savedFrameRate = Application.targetFrameRate;
            _savedFrames = synth.captureFrames;
            _savedBlocks = synth.captureBlocks;
            _savedDelays = synth.captureDelays;
            _savedMargins = synth.captureMargins;
            Application.targetFrameRate = 60;
            synth.ApplyPatch(SynthPatch.CreateDefault());

            int rate = Math.Max(8000, AudioSettings.outputSampleRate);
            int buffer = Math.Max(16, AudioSettings.GetConfiguration().dspBufferSize);
            float other = liveEvents / 2f / 60f + stamps / 60f + 2f * (blockSeconds + 1f) + 12f;
            float sequenceSeconds = Math.Max(10f, Math.Max(MinSeconds, seconds) - other);

            yield return Sequence(sequenceSeconds, rate, buffer);
            if (string.IsNullOrEmpty(_result.failure)) yield return LiveNotes();
            if (string.IsNullOrEmpty(_result.failure)) yield return Stamps();
            if (string.IsNullOrEmpty(_result.failure)) yield return Blocks(1, rate, buffer);
            if (string.IsNullOrEmpty(_result.failure)) yield return Blocks(4, rate, buffer);

            Restore();
            _running = false;
            Write(_result, _frameMilliseconds);
            _frameMilliseconds = null;
            Debug.Log(_result.Summary());
            Completed?.Invoke(_result);
            if (quitWhenDone) Application.Quit(string.IsNullOrEmpty(_result.failure) ? 0 : 1);
        }

        /// <summary>
        /// Focus, and in the Editor compiling and refreshing. In the Editor, <c>Application.isFocused</c>
        /// is the Game view's focus, so the application's own is read instead.
        /// </summary>
        static FrameFlags CurrentFlags()
        {
            FrameFlags flags = FrameFlags.None;
#if UNITY_EDITOR
            if (UnityEditorInternal.InternalEditorUtility.isApplicationActive) flags |= FrameFlags.Focused;
            if (UnityEditor.EditorApplication.isCompiling) flags |= FrameFlags.Compiling;
            if (UnityEditor.EditorApplication.isUpdating) flags |= FrameFlags.Updating;
#else
            if (Application.isFocused) flags |= FrameFlags.Focused;
#endif
            return flags;
        }

        static void Describe(SynthMeasurementResult r)
        {
            r.platform = Application.platform.ToString();
            r.deviceModel = SystemInfo.deviceModel;
            r.operatingSystem = SystemInfo.operatingSystem;
            r.isEditor = Application.isEditor;
            r.batchMode = Application.isBatchMode;
            r.focusedAtStart = (CurrentFlags() & FrameFlags.Focused) != 0;
            r.screenWidth = Screen.width;
            r.screenHeight = Screen.height;
            r.screenDpi = Screen.dpi;
            r.targetFrameRate = 60;
            r.vSyncCount = QualitySettings.vSyncCount;
            AudioConfiguration config = AudioSettings.GetConfiguration();
            AudioSettings.GetDSPBufferSize(out int length, out int count);
            r.dspBufferSize = length > 0 ? length : config.dspBufferSize;
            r.numBuffers = count;
            r.speakerMode = config.speakerMode.ToString();
        }

        void Begin(string part, float partSeconds)
        {
            _part = part;
            _partStart = Time.realtimeSinceStartup;
            _partSeconds = partSeconds;
        }

        /// <summary>A new instance with these capture sizes; waits for its first report (up to 5 s).</summary>
        IEnumerator Restart(int blocks, int delays, int margins)
        {
            synth.captureFrames = 0;
            synth.captureBlocks = blocks;
            synth.captureDelays = delays;
            synth.captureMargins = margins;
            AudioSource source = synth.Source;
            source.Stop();
            source.generator = synth;
            source.Play();
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 5f)
            {
                if (synth.TryQuery(out SynthQuery q) && q.reportsReceived > 0) yield break;
                yield return null;
            }
            Fail($"{_part}: no report within 5 s of restarting the instance");
        }

        static IEnumerator Wait(float seconds)
        {
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < seconds) yield return null;
        }

        void Fail(string message)
        {
            if (string.IsNullOrEmpty(_result.failure)) _result.failure = message;
        }

        IEnumerator Sequence(float sequenceSeconds, int rate, int buffer)
        {
            Begin("sequence", sequenceSeconds);
            int blocks = (int)(sequenceSeconds * rate / buffer * 1.5f) + 2000;
            yield return Restart(blocks, 0, (int)(sequenceSeconds * 20f) + 1000);
            if (!string.IsNullOrEmpty(_result.failure)) yield break;
            _sequence = gameObject.AddComponent<SequenceSynthInput>();
            _sequence.synth = synth;
            var frames = new FrameRecorder((int)(sequenceSeconds * 240f) + 1000);
            frames.Begin();
            float start = Time.realtimeSinceStartup;
            long late = 0;
            while (Time.realtimeSinceStartup - start < sequenceSeconds)
            {
                yield return null;
                if (synth.TryQuery(out SynthQuery now)) late = now.latest.eventsLate;
                frames.Tick(late, CurrentFlags());
            }
            bool queried = synth.TryQuery(out SynthQuery q);
            SynthBlockRecord[] blockRecords = queried ? ReadBlocks(q) : Array.Empty<SynthBlockRecord>();
            long[] margins = queried ? ReadMargins(q) : Array.Empty<long>();
            RemoveSequence();
            _frameMilliseconds = new float[frames.Count];
            for (int i = 0; i < frames.Count; i++) _frameMilliseconds[i] = frames[i].milliseconds;

            SynthMeasurementResult r = _result;
            r.sequenceSeconds = sequenceSeconds;
            r.frames = frames.Count;
            r.unfocusedFrames = frames.Count - frames.CountWith(FrameFlags.Focused);
            r.frameMedianMs = frames.Percentile(50);
            r.frameP99Ms = frames.Percentile(99);
            r.longestFrameMs = frames.Longest;
            r.framesOver50Ms = frames.CountOver(50);
            r.framesOver100Ms = frames.CountOver(100);
            int gc = 0;
            for (int i = 0; i < frames.Count; i++) gc += frames[i].gc0;
            r.gcCollections = gc;
            long afterStalls = 0;
            int busy = 0;
            List<StallRecord> stalls = frames.Stalls(50.0, 1.0);
            foreach (StallRecord s in stalls)
            {
                afterStalls += s.lateAfter;
                if ((s.flags & (FrameFlags.Compiling | FrameFlags.Updating)) != 0) busy++;
            }
            r.lateAfterStalls = afterStalls;
            r.stallsCompilingOrRefreshing = busy;
            r.longestStalls = stalls.Count > 0 ? FrameRecorder.Describe(stalls, 5) : "";
            if (!queried || blockRecords.Length < 3)
            {
                Fail("sequence: no instance or no blocks at the end");
                yield break;
            }
            r.sampleRate = q.sampleRate;
            r.bufferFrames = q.bufferFrameCount;
            r.sequenceBlocks = blockRecords.Length;
            r.dspGaps = DspGaps(blockRecords);
            double wall = TicksToMicroseconds(blockRecords[blockRecords.Length - 1].startTicks - blockRecords[0].startTicks) * 1e-6;
            r.measuredFramesPerSecond = wall > 0 ? (blockRecords[blockRecords.Length - 1].engineFrame - blockRecords[0].engineFrame) / wall : 0;
            var durations = BlockMicroseconds(blockRecords, 0);
            r.blockMedianUs = Percentile(durations, 50);
            r.blockP999Us = Percentile(durations, 99.9);
            r.blockMaxUs = Max(durations);
            r.sequenceEvents = margins.Length;
            var m = ToDoubles(margins);
            r.marginMin = margins.Length > 0 ? (long)Min(m) : 0;
            r.marginMedian = Percentile(m, 50);
            r.lateClusters = LateClusters(margins);
            r.latestLateFrames = margins.Length > 0 ? Math.Max(0, -(long)Min(m)) : 0;
            r.lateEvents = q.latest.eventsLate;
            r.eventsDropped = q.latest.eventsDropped;
            r.clampedSamples = q.latest.clampedSamples;
            r.nonFiniteResets = q.latest.nonFiniteResets;
        }

        IEnumerator LiveNotes()
        {
            Begin("live notes", liveEvents / 2f / 60f + 1.5f);
            synth.SetParameter(SubtractiveParam.MasterGainDb, -30f);
            yield return Restart(0, 0, liveEvents + 100);
            if (!string.IsNullOrEmpty(_result.failure)) yield break;
            yield return Wait(1f);
            int previous = -1;
            for (int i = 0; i < liveEvents / 2; i++)
            {
                if (previous >= 0) synth.NoteOff(previous);
                previous = synth.NoteOn(48 + i % 24, 0.5f);
                yield return null;
            }
            if (previous >= 0) synth.NoteOff(previous);
            yield return Wait(0.5f);
            if (!synth.TryQuery(out SynthQuery q))
            {
                Fail("live notes: no instance at the end");
                yield break;
            }
            long[] margins = ReadMargins(q);
            var m = ToDoubles(margins);
            SynthMeasurementResult r = _result;
            r.liveEvents = margins.Length;
            r.liveMarginMin = margins.Length > 0 ? (long)Min(m) : 0;
            r.liveMarginP1 = Percentile(m, 1);
            r.liveMarginMedian = Percentile(m, 50);
            r.liveMarginMax = margins.Length > 0 ? (long)Max(m) : 0;
            r.liveLate = q.latest.eventsLate;
        }

        IEnumerator Stamps()
        {
            Begin("message to audio delay", stamps / 60f + 1.5f);
            yield return Restart(0, stamps + 64, 0);
            if (!string.IsNullOrEmpty(_result.failure)) yield break;
            _sequence = gameObject.AddComponent<SequenceSynthInput>();
            _sequence.synth = synth;
            yield return Wait(1f);
            for (int i = 0; i < stamps; i++)
            {
                synth.SendStamp();
                yield return null;
            }
            yield return Wait(0.5f);
            bool queried = synth.TryQuery(out SynthQuery q);
            long[] delays = queried ? ReadDelays(q) : Array.Empty<long>();
            RemoveSequence();
            var ms = new List<double>(delays.Length);
            foreach (long d in delays) ms.Add(TicksToMicroseconds(d) / 1000.0);
            SynthMeasurementResult r = _result;
            r.stamps = ms.Count;
            r.delayMinMs = Min(ms);
            r.delayMedianMs = Percentile(ms, 50);
            r.delayP95Ms = Percentile(ms, 95);
            r.delayP99Ms = Percentile(ms, 99);
            r.delayMaxMs = Max(ms);
            if (!queried) Fail("message to audio delay: no instance at the end");
        }

        /// <summary>Eight held ladder notes (two oscillators and noise, as phase 1's LiveBlockDuration).</summary>
        IEnumerator Blocks(int unison, int rate, int buffer)
        {
            Begin($"blocks, unison {unison}", blockSeconds + 1f);
            synth.SetParameter(SubtractiveParam.Osc2Level, 0.7f);
            synth.SetParameter(SubtractiveParam.Osc2Shape, (float)OscillatorShape.Pulse);
            synth.SetParameter(SubtractiveParam.NoiseLevel, 0.1f);
            synth.SetParameter(SubtractiveParam.FilterType, (float)SynthFilterType.LadderLowPass);
            synth.SetParameter(SubtractiveParam.Resonance, 0.5f);
            synth.SetParameter(SubtractiveParam.AmpSustain, 1f);
            synth.SetParameter(SubtractiveParam.MasterGainDb, -30f);
            synth.SetParameter(SubtractiveParam.UnisonVoices, unison);
            yield return Restart((int)((blockSeconds + 2f) * rate / buffer * 1.5f) + 500, 0, 0);
            if (!string.IsNullOrEmpty(_result.failure)) yield break;
            yield return Wait(0.3f);
            for (int v = 0; v < 8; v++) synth.NoteOn(48 + 4 * v, 0.8f);
            yield return Wait(0.5f);
            int skip = synth.TryQuery(out SynthQuery before) ? ReadBlocks(before).Length : 0;
            yield return Wait(blockSeconds);
            bool queried = synth.TryQuery(out SynthQuery q);
            SynthBlockRecord[] records = queried ? ReadBlocks(q) : Array.Empty<SynthBlockRecord>();
            synth.AllNotesOff();
            if (!queried || records.Length <= skip)
            {
                Fail($"blocks, unison {unison}: no instance or no blocks");
                yield break;
            }
            var us = BlockMicroseconds(records, skip);
            double blockUs = q.bufferFrameCount * 1e6 / Math.Max(1, q.sampleRate);
            double median = Percentile(us, 50);
            int active = records[records.Length - 1].voicesActive;
            SynthMeasurementResult r = _result;
            if (unison == 1)
            {
                r.unison1MedianUs = median;
                r.unison1Percent = 100 * median / blockUs;
                r.unison1P99Us = Percentile(us, 99);
                r.unison1MaxUs = Max(us);
                r.unison1Active = active;
            }
            else
            {
                r.unison4MedianUs = median;
                r.unison4Percent = 100 * median / blockUs;
                r.unison4P99Us = Percentile(us, 99);
                r.unison4MaxUs = Max(us);
                r.unison4Active = active;
            }
        }

        void RemoveSequence()
        {
            if (_sequence == null) return;
            _sequence.enabled = false; // sends all notes off
            Destroy(_sequence);
            _sequence = null;
        }

        /// <summary>Puts back the patch, the frame rate and the capture sizes, and restarts the instance without a capture.</summary>
        void Restore()
        {
            RemoveSequence();
            if (synth != null)
            {
                synth.AllNotesOff();
                if (_savedPatch != null) synth.ApplyPatch(_savedPatch);
                synth.captureFrames = _savedFrames;
                synth.captureBlocks = _savedBlocks;
                synth.captureDelays = _savedDelays;
                synth.captureMargins = _savedMargins;
                AudioSource source = synth.Source;
                if (source != null && source.generator == (UnityEngine.Audio.IAudioGenerator)synth && synth.isActiveAndEnabled)
                {
                    source.Stop();
                    source.Play();
                }
            }
            Application.targetFrameRate = _savedFrameRate;
            _part = "";
            _partSeconds = 0f;
        }

        static void Write(SynthMeasurementResult r, float[] frameMilliseconds)
        {
            try
            {
                string folder = Path.Combine(Application.persistentDataPath, "Measurements");
                Directory.CreateDirectory(folder);
                // Local time, as the log and whoever looks for the file; the result holds the UTC time (phase 7, F23).
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                string path = Path.Combine(folder, $"{r.label}-{stamp}.json");
                r.jsonPath = path;
                if (frameMilliseconds != null && frameMilliseconds.Length > 0)
                {
                    var text = new StringBuilder(frameMilliseconds.Length * 8);
                    foreach (float ms in frameMilliseconds) text.Append(ms.ToString("F3", CultureInfo.InvariantCulture)).Append('\n');
                    r.framesPath = Path.Combine(folder, $"{r.label}-{stamp}-frames.txt");
                    File.WriteAllText(r.framesPath, text.ToString());
                }
                File.WriteAllText(path, JsonUtility.ToJson(r, true));
            }
            catch (Exception e)
            {
                r.jsonPath = null;
                Debug.LogWarning($"{r.label}: the JSON file was not written: {e.Message}");
            }
        }

        // The calculations, shared with the Editor tests (phase 3 plan §5.2).

        /// <summary>Profiler timestamp ticks (the clock <c>Process</c> and <c>SendStamp</c> read) to microseconds.</summary>
        public static double TicksToMicroseconds(long ticks)
        {
            var ratio = ProfilerUnsafeUtility.TimestampToNanosecondsConversionRatio;
            return ticks * (double)ratio.Numerator / ratio.Denominator / 1000.0;
        }

        /// <summary>Nearest-rank percentile of a sorted copy; NaN when empty.</summary>
        public static double Percentile(IReadOnlyList<double> values, double p)
        {
            var sorted = new List<double>(values);
            sorted.Sort();
            if (sorted.Count == 0) return double.NaN;
            int rank = (int)Math.Ceiling(p / 100.0 * sorted.Count);
            return sorted[Math.Max(0, Math.Min(sorted.Count - 1, rank - 1))];
        }

        /// <summary>Gaps in dspTime between successive blocks (a step other than the previous block's size).</summary>
        public static int DspGaps(SynthBlockRecord[] blocks)
        {
            int gaps = 0;
            for (int i = 2; i < blocks.Length; i++) // the first two blocks share a dspTime (phase 1 plan, M2)
                if (blocks[i].dspTime - blocks[i - 1].dspTime != (ulong)blocks[i - 1].frames) gaps++;
            return gaps;
        }

        /// <summary>Late events in arrival order: a cluster is a run of consecutive negative margins.</summary>
        public static int LateClusters(long[] margins)
        {
            int clusters = 0;
            for (int i = 0; i < margins.Length; i++)
                if (margins[i] < 0 && (i == 0 || margins[i - 1] >= 0)) clusters++;
            return clusters;
        }

        public static unsafe SynthBlockRecord[] ReadBlocks(in SynthQuery q)
        {
            if (q.capture == null) return Array.Empty<SynthBlockRecord>();
            int n = System.Threading.Volatile.Read(ref q.capture->blocksWritten);
            var b = new SynthBlockRecord[n];
            for (int i = 0; i < n; i++) b[i] = q.capture->blocks[i];
            return b;
        }

        public static unsafe long[] ReadMargins(in SynthQuery q)
        {
            if (q.capture == null) return Array.Empty<long>();
            int n = System.Threading.Volatile.Read(ref q.capture->marginsWritten);
            var m = new long[n];
            for (int i = 0; i < n; i++) m[i] = q.capture->margins[i];
            return m;
        }

        public static unsafe long[] ReadDelays(in SynthQuery q)
        {
            if (q.capture == null) return Array.Empty<long>();
            int n = System.Threading.Volatile.Read(ref q.capture->delaysWritten);
            var d = new long[n];
            for (int i = 0; i < n; i++) d[i] = q.capture->delays[i];
            return d;
        }

        static List<double> BlockMicroseconds(SynthBlockRecord[] blocks, int skip)
        {
            var us = new List<double>(Math.Max(0, blocks.Length - skip));
            for (int i = skip; i < blocks.Length; i++) us.Add(TicksToMicroseconds(blocks[i].endTicks - blocks[i].startTicks));
            return us;
        }

        static List<double> ToDoubles(long[] values)
        {
            var list = new List<double>(values.Length);
            foreach (long v in values) list.Add(v);
            return list;
        }

        static double Min(List<double> values)
        {
            if (values.Count == 0) return double.NaN;
            double m = values[0];
            foreach (double v in values) m = Math.Min(m, v);
            return m;
        }

        static double Max(List<double> values)
        {
            if (values.Count == 0) return double.NaN;
            double m = values[0];
            foreach (double v in values) m = Math.Max(m, v);
            return m;
        }

        /// <summary>In a player, <c>-soundMeasure &lt;seconds&gt;</c> measures the scene's synth and quits.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void FromCommandLine()
        {
            if (Application.isEditor) return;
            string[] args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, CommandLineArgument);
            if (at < 0) return;
            string scene = ArgumentAfter(args, SceneArgument);
            if (!string.IsNullOrEmpty(scene) && scene != MeasuredScene) return;
            float requested = 300f;
            if (at + 1 < args.Length && float.TryParse(args[at + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float s)) requested = s;
            var target = FindAnyObjectByType<SubtractiveSynthGenerator>();
            if (target == null)
            {
                Debug.LogError($"{CommandLineArgument}: no SubtractiveSynthGenerator in the scene");
                Application.Quit(1);
                return;
            }
            var go = new GameObject("Synth Measurement");
            var measurement = go.AddComponent<SynthMeasurement>();
            measurement.synth = target;
            string path = ArgumentAfter(args, PathArgument);
            if (path != null && Enum.TryParse(path, true, out SynthInputPath p)) target.inputPath = p;
            if (int.TryParse(ArgumentAfter(args, LatencyArgument), NumberStyles.Integer, CultureInfo.InvariantCulture, out int frames) && frames > 0)
            {
                if (target.inputPath == SynthInputPath.Direct) target.directLatencyFrames = frames;
                else target.latencyFrames = frames;
            }
            string label = ArgumentAfter(args, LabelArgument);
            if (!string.IsNullOrEmpty(label)) measurement.label = label;
            measurement.seconds = Math.Max(MinSeconds, requested);
            measurement.quitWhenDone = true;
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "{0} {1}: measuring for {2:F0} s", measurement.label, CommandLineArgument, measurement.seconds));
            measurement.StartMeasurement();
        }

        static string ArgumentAfter(string[] args, string name)
        {
            int at = Array.IndexOf(args, name);
            return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
        }
    }
}
