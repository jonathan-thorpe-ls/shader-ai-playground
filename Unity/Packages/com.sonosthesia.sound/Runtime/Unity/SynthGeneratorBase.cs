// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.6, M13): extracted from SubtractiveSynthGenerator.cs,
// unchanged in behaviour, so the subtractive synth and the scraped resonator share their host.

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.IntegerTime;
using Unity.Mathematics;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Audio;
using static UnityEngine.Audio.ProcessorInstance;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>Real-time to control, once per block.</summary>
    public struct SynthReport
    {
        public long blockCounter;
        /// <summary>Engine frame at the start of the block.</summary>
        public long engineFrame;
        public ulong dspTime;
        public int frames;
        public int voicesActive;
        public long eventsDropped;
        /// <summary>Events that arrived after their time (applied at the next block start instead).</summary>
        public long eventsLate;
        /// <summary>Peak absolute sample of the block, after the safety stage.</summary>
        public float peak;
        public long clampedSamples;
        public long nonFiniteResets;
        /// <summary>Frames the output limiter turned down since the instance started (phase 3, M10).</summary>
        public long limitedFrames;
        /// <summary>Per-voice events for a note that was neither sounding nor waiting, since the instance started (phase 4, M3).</summary>
        public long voiceEventsUnmatched;
        /// <summary>Voice events the engine's buffer could not hold (phase 4, M6); 0 while the host takes them every block.</summary>
        public long voiceEventsDropped;
    }

    /// <summary>Carries its send time (a Profiler timestamp, the clock <c>Process</c> reads); the delay to the next block start is captured (measurement only).</summary>
    public struct SynthStamp { public long ticks; }

    /// <summary>Asks the real-time part to measure band energies, or to stop (phase 4, M7).</summary>
    public struct SynthBandRequest { public int on; }

    /// <summary>Answered by the control part with its state.</summary>
    public unsafe struct SynthQuery
    {
        public SynthReport latest;
        public long reportsReceived;
        public long pipeRefusals;
        public int sampleRate;
        public int bufferFrameCount;
        public int configureCount;
        public SynthCapture* capture;
        /// <summary>Display feedback (phase 2 plan §7.4); valid while the instance exists.</summary>
        public SynthMonitor* monitor;
    }

    /// <summary>
    /// What every instrument's generator shares (phase 4 plan §5.6, M13), extracted from
    /// <see cref="SubtractiveSynthGenerator"/>: the <see cref="AudioSource"/>, the instance checks
    /// and <see cref="Send(SynthEvent)"/>, the direct path's link and the shared clock, the
    /// schedule and stream frames, the capture fields and the recorded events, the report and the
    /// query, the reads of the monitor (scope, peaks, voice events, band energies). An instrument
    /// derives from it, makes its control struct from the <see cref="SynthControlCore"/> it is
    /// given in <see cref="CreateInstance(ControlContext, AudioFormat?, GeneratorInstance.CreationParameters, SynthControlCore)"/>,
    /// and adds its own events and parameters. Every method is safe to call without a generator
    /// instance: it sends nothing and returns -1 where a value is expected.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public abstract class SynthGeneratorBase : MonoBehaviour, IAudioGenerator
    {
        [Header("Timing")]
        [Tooltip("Frames between the estimated current engine frame and the frame events are scheduled at. " +
                 "Default: one 256-frame block plus one 60 Hz frame at 48 kHz.")]
        public int latencyFrames = 1056;
        [Tooltip("How events reach the audio thread: through Unity's pipe, or through a ring the audio thread reads at the start of every block (phase 3, M7).")]
        public SynthInputPath inputPath = SynthInputPath.Direct;
        [Tooltip("Direct path: frames from an input's arrival (the shared clock's frame then) to the frame it is scheduled at. " +
                 "Default (phase 3, M9): 384, 8 ms at 48 kHz.")]
        public int directLatencyFrames = 384;
        [Tooltip("Direct path: an event is never scheduled less than this many frames after now, whatever its arrival, " +
                 "so an input handled late is played at once rather than late. Default (phase 3, M9): 384.")]
        public int directMarginFrames = 384;
        [Tooltip("Assigns this generator to the AudioSource and plays it on enable.")]
        public bool playOnEnable = true;
        public uint seed = 1;

        [Header("Measurement")]
        [Tooltip("Frames of output to record into native memory; 0 records nothing.")]
        public int captureFrames;
        public int captureBlocks;
        public int captureDelays;
        public int captureMargins;
        [Tooltip("Keep a copy of every event sent (for comparing with an offline render).")]
        public bool recordEvents;

        AudioSource _source;
        int _lastVoiceId;
        unsafe SynthDirectLink* _link;
        long _lastDirectFrame;
        int _lastDirectGeneration;
        long _streamFrame = -1;
        int _streamFrameCount = -1;
        /// <summary>The sample rate <see cref="StreamFrame"/> last read.</summary>
        protected int StreamSampleRate { get; private set; }
        /// <summary>The generation (on the link) of the current instance.</summary>
        protected int InstanceGeneration { get; private set; }
#if UNITY_EDITOR
        bool _reloadHooked;
#endif

        public bool isFinite => false;
        public bool isRealtime => true;
        public DiscreteTime? length => null;

        public AudioSource Source => _source != null ? _source : _source = GetComponent<AudioSource>();

        /// <summary>Events sent since the instance was created, when <see cref="recordEvents"/> is set.</summary>
        public List<SynthEvent> RecordedEvents { get; } = new List<SynthEvent>();

        /// <summary>The stream frame last worked out (-1 before one), without working out a new one.</summary>
        protected long LastStreamFrame => _streamFrame;

        // Patches (phase 4, M13): what SynthPresets needs, whichever the instrument.

        /// <summary>The <see cref="SynthPatch.instrument"/> of this generator's patches.</summary>
        public abstract string PatchInstrument { get; }
        /// <summary>The folder name, under <c>Application.persistentDataPath</c>, of this instrument's user patches.</summary>
        public abstract string UserPatchFolderName { get; }
        /// <summary>The patch an instance starts with, which the parameter setters write.</summary>
        public abstract SynthPatch CurrentPatch { get; }
        /// <summary>Every stored parameter to the patch's value. False, with a warning, for another instrument's patch.</summary>
        public abstract bool ApplyPatch(SynthPatch patch);
        /// <summary>A patch of the current targets of every stored parameter.</summary>
        public abstract SynthPatch CapturePatch(string patchName);
        /// <summary>The instrument's default patch, named "Init".</summary>
        public abstract SynthPatch CreateDefaultPatch();

        /// <summary>A parameter that patches store changed its target.</summary>
        public event Action StoredParameterChanged;

        protected void RaiseStoredParameterChanged() => StoredParameterChanged?.Invoke();

        /// <summary>Refuses another instrument's patch with a warning.</summary>
        protected bool AcceptsPatch(SynthPatch patch)
        {
            if (patch == null) return false;
            if ((patch.instrument ?? "") == PatchInstrument) return true;
            Debug.LogWarning($"{GetType().Name}: \"{patch.name}\" is a patch for the {SynthPatch.InstrumentLabel(patch.instrument)}, " +
                             $"not the {SynthPatch.InstrumentLabel(PatchInstrument)}; it was not applied.", this);
            return false;
        }

        public unsafe GeneratorInstance CreateInstance(ControlContext context, AudioFormat? nestedFormat,
            GeneratorInstance.CreationParameters creationParameters)
        {
            var core = new SynthControlCore { bandsOn = _bandRequests > 0 };
            SynthDirectLink* link = EnsureLink();
            SynthDirectLink.AddRef(link);
            core.link = link;
            core.generation = link->BeginInstance();
            InstanceGeneration = core.generation;
            // A new instance counts its frames from 0: the stream frame starts again with it.
            _streamFrame = -1;
            _streamFrameCount = -1;
            if (captureFrames > 0 || captureBlocks > 0 || captureDelays > 0 || captureMargins > 0)
                core.capture = SynthCapture.Create(captureFrames, captureBlocks, captureDelays, captureMargins);
            RecordedEvents.Clear();
            return CreateInstance(context, nestedFormat, creationParameters, core);
        }

        /// <summary>The instrument's instance, its control struct holding <paramref name="core"/> (the link's reference and the capture are now its own).</summary>
        private protected abstract GeneratorInstance CreateInstance(ControlContext context, AudioFormat? nestedFormat,
            GeneratorInstance.CreationParameters creationParameters, SynthControlCore core);

        /// <summary>The direct path's shared memory, made when first needed (phase 3 plan §5.4).</summary>
        unsafe SynthDirectLink* EnsureLink()
        {
            if (_link != null) return _link;
            _link = SynthDirectLink.Create();
            _link->SeedVoiceIds(_lastVoiceId);
            return _link;
        }

        protected virtual unsafe void OnEnable()
        {
            AudioSettings.OnAudioConfigurationChanged += OnAudioConfigurationChanged;
            EnsureLink();
#if UNITY_EDITOR
            if (!_reloadHooked)
            {
                UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += ReleaseLink;
                _reloadHooked = true;
            }
#endif
            if (!playOnEnable) return;
            Source.generator = this;
            Source.Play();
        }

        protected virtual void OnDisable()
        {
            AudioSettings.OnAudioConfigurationChanged -= OnAudioConfigurationChanged;
        }

        /// <summary>
        /// The link lives as long as the component, so a thread producer made from it keeps
        /// reaching new instances across a disable and enable. A live instance and a thread
        /// producer hold their own references.
        /// </summary>
        protected virtual void OnDestroy()
        {
#if UNITY_EDITOR
            if (_reloadHooked) UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= ReleaseLink;
            _reloadHooked = false;
#endif
            ReleaseLink();
        }

        /// <summary>Drops the generator's reference (also before a domain reload, which loses the pointer and disposes the instance).</summary>
        unsafe void ReleaseLink()
        {
            if (_link == null) return;
            _lastVoiceId = Math.Max(_lastVoiceId, _link->PeekVoiceId());
            SynthDirectLink.Release(_link);
            _link = null;
        }

        /// <summary>A reset of the audio settings disposes the instance and stops the source (plan M4); play again.</summary>
        void OnAudioConfigurationChanged(bool deviceWasChanged)
        {
            if (isActiveAndEnabled && Source.generator == (IAudioGenerator)this) Source.Play();
        }

        protected bool HasInstance => ControlContext.builtIn.Exists(Source.generatorInstance);

        protected bool Send<T>(ref T message) where T : unmanaged
        {
            ProcessorInstance instance = Source.generatorInstance;
            if (!ControlContext.builtIn.Exists(instance)) return false;
            return ControlContext.builtIn.SendMessage(instance, ref message) == Response.Handled;
        }

        /// <summary>Whether events go through the ring: the direct path is chosen and an instance of this link is live.</summary>
        public unsafe bool DirectActive => inputPath == SynthInputPath.Direct && _link != null && _link->LiveGeneration != 0 && HasInstance;

        protected unsafe bool Send(SynthEvent e)
        {
            if (DirectActive)
            {
                if (!_link->Write(SynthDirectLink.MainRing, e, _link->LiveGeneration, ProfilerUnsafeUtility.Timestamp)) return false;
            }
            else if (!Send(ref e)) return false;
            if (recordEvents) RecordedEvents.Add(e);
            return true;
        }

        /// <summary>
        /// The shared clock's frame for an arrival (Profiler timestamp; 0 for now), never earlier
        /// than the previous one for the same instance. False when the clock has no live instance yet.
        /// </summary>
        unsafe bool TryDirectFrame(long arrivalTicks, out long frame)
        {
            frame = 0;
            if (_link == null) return false;
            if (arrivalTicks == 0) arrivalTicks = ProfilerUnsafeUtility.Timestamp;
            if (!_link->TryFrameAt(arrivalTicks, out long at, out int generation)) return false;
            at = SynthDirectLink.Lead(_link, at, directLatencyFrames, directMarginFrames);
            if (generation == _lastDirectGeneration) at = math.max(at, _lastDirectFrame);
            _lastDirectGeneration = generation;
            _lastDirectFrame = at;
            frame = at;
            return true;
        }

        /// <summary>
        /// The frame an event sent now is scheduled at: on the direct path the shared clock plus
        /// <see cref="directLatencyFrames"/>, otherwise <see cref="EstimatedEngineFrame"/> plus
        /// <see cref="latencyFrames"/>. -1 without an instance or before its first report.
        /// </summary>
        public long NextScheduleFrame
        {
            get
            {
                if (!HasInstance) return -1;
                if (DirectActive && TryDirectFrame(0, out long frame)) return frame;
                long estimate = EstimatedEngineFrame;
                return estimate < 0 ? -1 : estimate + latencyFrames;
            }
        }

        /// <summary>
        /// A producer for one other thread, writing to the thread ring (phase 3 plan §5.4); null
        /// when another holds it. Main thread. The caller disposes it after its thread has stopped.
        /// </summary>
        public unsafe SynthThreadInput CreateThreadInput()
        {
            SynthDirectLink* link = EnsureLink();
            if (!link->ClaimThreadRing()) return null;
            SynthDirectLink.AddRef(link);
            return new SynthThreadInput(link, directLatencyFrames, directMarginFrames);
        }

        /// <summary>A ring's counters (direct path); zeros without a link.</summary>
        public unsafe SynthRingCounters ReadRingCounters(int ring) => _link != null ? _link->ReadCounters(ring) : default;

        /// <summary>
        /// The shared clock (direct path), for measurement: the frame it maps a Profiler timestamp
        /// to, without the latency, the blocks it has mapped, the largest rise of its offset and its
        /// histograms (null to skip). False before the live instance's first block.
        /// </summary>
        public unsafe bool TryReadClock(long ticks, out long frame, out long blocks, out double largestRise,
            int[] changeHistogram = null, int[] residualHistogram = null)
        {
            frame = blocks = 0;
            largestRise = 0;
            if (_link == null || !_link->TryFrameAt(ticks, out frame, out _)) return false;
            blocks = _link->ClockBlocks;
            largestRise = _link->LargestRise;
            _link->CopyChangeHistogram(changeHistogram);
            _link->CopyResidualHistogram(residualHistogram);
            return true;
        }

        /// <summary>Clears the clock's histograms (measurement).</summary>
        public unsafe void ClearClockHistograms()
        {
            if (_link != null) _link->ClearHistograms();
        }

        /// <summary>Reads the control part's state. False without an instance.</summary>
        public bool TryQuery(out SynthQuery query)
        {
            query = default;
            return Send(ref query);
        }

        /// <summary>
        /// Sends a stamp carrying the current Profiler timestamp, the clock <c>Process</c> reads
        /// (measurement of the message delay). Stopwatch counts at the same rate from another origin.
        /// </summary>
        public unsafe bool SendStamp()
        {
            long ticks = ProfilerUnsafeUtility.Timestamp;
            if (DirectActive) return _link->Write(SynthDirectLink.MainRing, default, _link->LiveGeneration, ticks, 1);
            var stamp = new SynthStamp { ticks = ticks };
            return Send(ref stamp);
        }

        public SynthReport LatestReport => TryQuery(out SynthQuery q) ? q.latest : default;

        // Monitor reads (phase 2 plan §7.4). Each checks the instance exists in the same call; the
        // monitor is freed on the main thread with the instance, so a read cannot outlive it.

        /// <summary>
        /// Copies the latest output samples (the mid of both channels, after the safety stage), oldest first. Returns
        /// how many were copied; 0, with <paramref name="samplesWritten"/> -1, without an instance.
        /// </summary>
        public unsafe int ReadScope(float[] destination, out long samplesWritten)
        {
            samplesWritten = -1;
            if (destination == null || !TryQuery(out SynthQuery q) || q.monitor == null) return 0;
            return q.monitor->CopyLatest(destination, out samplesWritten);
        }

        /// <summary>
        /// Peak of each channel since the reader's <paramref name="cursor"/> (start it at 0; each
        /// reader keeps its own) and the clamp count since the instance started. False without an instance.
        /// </summary>
        public unsafe bool ReadPeaks(ref long cursor, out float left, out float right, out long clampedSamples)
        {
            left = right = 0f;
            clampedSamples = 0;
            if (!TryQuery(out SynthQuery q) || q.monitor == null) return false;
            q.monitor->ReadPeaks(ref cursor, out left, out right);
            clampedSamples = q.monitor->ClampedSamples;
            return true;
        }

        /// <summary>
        /// Copies the voice events written since <paramref name="cursor"/> (phase 4, M6; see
        /// <see cref="SynthMonitor.ReadEvents"/>). Returns the count; 0 without an instance.
        /// <paramref name="monitorId"/> names the monitor read (a new instance has a new one), so a
        /// reader can start its cursor again; 0 without an instance.
        /// </summary>
        public unsafe int ReadVoiceEvents(ref long cursor, VoiceEvent[] destination, out long lost, out long monitorId)
        {
            lost = 0;
            monitorId = 0;
            if (destination == null || !TryQuery(out SynthQuery q) || q.monitor == null) return 0;
            monitorId = (long)q.monitor;
            return q.monitor->ReadEvents(ref cursor, destination, out lost);
        }

        // Band energies (phase 4, M7).

        int _bandRequests;

        /// <summary>Readers that asked for band energies and did not release them.</summary>
        public int BandRequests => _bandRequests;

        /// <summary>
        /// Asks for the output's band energies (phase 4 plan §5.4): the real-time part measures them
        /// while at least one reader asks. Each call needs a <see cref="ReleaseBands"/>. A new instance
        /// starts measuring if they are asked for.
        /// </summary>
        public void RequestBands()
        {
            if (++_bandRequests == 1) SendBandRequest(true);
        }

        public void ReleaseBands()
        {
            if (_bandRequests == 0) return;
            if (--_bandRequests == 0) SendBandRequest(false);
        }

        void SendBandRequest(bool on)
        {
            var request = new SynthBandRequest { on = on ? 1 : 0 };
            Send(ref request);
        }

        /// <summary>
        /// Copies the latest band energies, eight mean squares of one block of the output (see
        /// <see cref="BandEnergyMeter"/>), and the block's number. False, with
        /// <paramref name="block"/> -1, without an instance or before any were measured.
        /// </summary>
        public unsafe bool ReadBands(float[] destination, out long block)
        {
            block = -1;
            if (destination == null || !TryQuery(out SynthQuery q) || q.monitor == null) return false;
            return q.monitor->ReadBands(destination, out block);
        }

        /// <summary>Voice events written so far by the current instance's monitor; -1 without an instance.</summary>
        public unsafe long VoiceEventsWritten => TryQuery(out SynthQuery q) && q.monitor != null ? q.monitor->EventsWritten : -1;

        /// <summary>A block's peak as the monitor holds it (left channel), while the block is in its ring; false without an instance.</summary>
        public unsafe bool TryMonitorBlockPeak(long block, out float peak)
        {
            peak = 0f;
            return TryQuery(out SynthQuery q) && q.monitor != null && q.monitor->TryBlockPeak(block, 0, out peak);
        }

        /// <summary>Sample rate of the instance; -1 without one.</summary>
        public int SampleRate => TryQuery(out SynthQuery q) && q.sampleRate > 0 ? q.sampleRate : -1;

        /// <summary>
        /// Engine frame playing now, estimated from the latest block report and the audio clock:
        /// the report's engine frame plus the DSP frames elapsed since its block. -1 without an
        /// instance or before the first report.
        /// </summary>
        public long EstimatedEngineFrame
        {
            get
            {
                if (!TryQuery(out SynthQuery q) || q.reportsReceived == 0 || q.sampleRate <= 0) return -1;
                long now = (long)System.Math.Round(AudioSettings.dspTime * q.sampleRate);
                return q.latest.engineFrame + math.max(0L, now - (long)q.latest.dspTime);
            }
        }

        /// <param name="arrivalTicks">Direct path: when the input happened, as a Profiler timestamp (<see cref="SynthArrival"/>); 0 for now.</param>
        protected long ScheduleFrame(long arrivalTicks = 0)
        {
            if (DirectActive && TryDirectFrame(arrivalTicks, out long frame)) return frame;
            long estimate = EstimatedEngineFrame;
            return estimate < 0 ? 0 : estimate + latencyFrames;
        }

        /// <summary>A new voice (or contact) identifier, unique across instances and thread producers.</summary>
        protected unsafe int NextVoiceId()
        {
            int id = _link != null ? _link->NextVoiceId() : ++_lastVoiceId;
            _lastVoiceId = Math.Max(_lastVoiceId, id);
            return id;
        }

        /// <summary>
        /// The schedule frame of this rendered frame: worked out at its first use in a frame (the
        /// shared clock on the direct path, otherwise <see cref="EstimatedEngineFrame"/>, plus the
        /// latency) and reused until the next, so every stream of a frame shares one time and the
        /// ramps of successive frames join end to end. On the direct path it moves on when a quarter of
        /// the lead (2 ms by default) has passed since it was worked out: blocks leave as little as
        /// 2.7 ms, so an event sent after a pause within the frame would arrive late at the first time.
        /// Never goes backwards. -1 without an instance or before its first report.
        /// </summary>
        public long StreamFrame
        {
            get
            {
                int count = Time.frameCount;
                if (count == _streamFrameCount && _streamFrame >= 0)
                {
                    if (DirectActive && TryDirectFrame(0, out long now) && now - _streamFrame > directLatencyFrames / 4)
                        _streamFrame = now;
                    return _streamFrame;
                }
                long frame = NextScheduleFrame;
                if (frame < 0) return -1;
                int rate = SampleRate;
                if (rate <= 0) return -1;
                StreamSampleRate = rate;
                _streamFrame = math.max(frame, _streamFrame);
                _streamFrameCount = count;
                return _streamFrame;
            }
        }

        /// <summary>The frames between "now" and <see cref="StreamFrame"/> on the active path.</summary>
        protected int LeadFrames => DirectActive ? directLatencyFrames : latencyFrames;

        /// <summary>
        /// <see cref="StreamFrame"/> moved by a time offset, rounded to a frame, for the <c>...At</c>
        /// methods: a source that knows when within the frame something happened passes that offset.
        /// A negative offset is allowed down to half the lead (4 ms on the direct path by default),
        /// below which the event could arrive late. -1 without an instance.
        /// </summary>
        public long FrameAfter(double seconds)
        {
            long frame = StreamFrame;
            return frame < 0 ? -1 : FrameAfter(frame, seconds, StreamSampleRate, LeadFrames);
        }

        /// <summary><paramref name="streamFrame"/> plus the offset rounded to a frame, never earlier than half <paramref name="leadFrames"/> before it.</summary>
        public static long FrameAfter(long streamFrame, double seconds, int sampleRate, int leadFrames)
        {
            long offset = (long)Math.Round(seconds * sampleRate);
            return math.max(streamFrame + offset, streamFrame - leadFrames / 2);
        }
    }
}
