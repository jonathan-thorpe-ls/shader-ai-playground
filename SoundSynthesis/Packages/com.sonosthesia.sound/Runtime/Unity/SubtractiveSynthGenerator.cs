// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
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
    }

    /// <summary>Carries its send time (Stopwatch ticks); the delay to the next block start is captured (measurement only).</summary>
    public struct SynthStamp { public long ticks; }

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

    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct SubtractiveSynthRealtime : GeneratorInstance.IRealtime
    {
        public const int ScratchFrames = 1024;
        const int MaxPendingStamps = 64;

        internal SubtractiveSynth* synth;
        internal float* scratch;
        internal float* scratchRight;
        internal SynthCapture* capture;
        internal SynthMonitor* monitor;

        long _blocks;
        long _late;
        long _clamped;
        long _resets;
        fixed long _stamps[MaxPendingStamps];
        int _stampCount;

        public bool isFinite => false;
        public bool isRealtime => true;
        public DiscreteTime? length => null;

        public void Update(UpdatedDataContext context, Pipe pipe)
        {
            foreach (var element in pipe.GetAvailableData(context))
            {
                if (element.TryGetData(out SynthEvent e))
                {
                    if (synth == null) continue;
                    if (e.time != 0)
                    {
                        long margin = e.time - synth->Frame;
                        if (margin < 0) _late++;
                        if (capture != null) capture->WriteMargin(margin);
                    }
                    synth->Enqueue(e);
                }
                else if (element.TryGetData(out SynthStamp s))
                {
                    if (_stampCount < MaxPendingStamps) _stamps[_stampCount++] = s.ticks;
                }
            }
        }

        public GeneratorInstance.Result Process(in RealtimeContext context, Pipe pipe,
            ChannelBuffer buffer, GeneratorInstance.Arguments args)
        {
            long start = ProfilerUnsafeUtility.Timestamp;
            if (capture != null)
                for (int i = 0; i < _stampCount; i++) capture->WriteDelay(start - _stamps[i]);
            _stampCount = 0;

            int frames = buffer.frameCount;
            int channels = buffer.channelCount;
            if (synth == null || scratch == null || scratchRight == null)
            {
                buffer.Clear();
                return frames;
            }

            long engineFrame = synth->Frame;
            float peakLeft = 0f, peakRight = 0f;
            bool nonFinite = false;
            for (int done = 0; done < frames;)
            {
                int n = math.min(ScratchFrames, frames - done);
                synth->Render(scratch, scratchRight, n);
                // Safety stage (plan §6.6): non-finite samples become 0 and reset the engine; hard clamp to [-1, 1].
                for (int i = 0; i < n; i++)
                {
                    float l = Safe(scratch[i], ref nonFinite);
                    float r = Safe(scratchRight[i], ref nonFinite);
                    peakLeft = math.max(peakLeft, math.abs(l));
                    peakRight = math.max(peakRight, math.abs(r));
                    if (channels == 1) buffer[0, done + i] = 0.5f * (l + r);
                    else
                    {
                        buffer[0, done + i] = l;
                        buffer[1, done + i] = r;
                        for (int ch = 2; ch < channels; ch++) buffer[ch, done + i] = 0f;
                    }
                    if (capture != null) capture->WriteFrame(l, r);
                    if (monitor != null) monitor->WriteSample(0.5f * (l + r));
                }
                done += n;
            }
            if (nonFinite)
            {
                synth->Reset();
                _resets++;
            }

            int voices = synth->ActiveVoices;
            if (monitor != null) monitor->EndBlock(peakLeft, peakRight, _clamped, synth);
            if (capture != null)
            {
                capture->WriteBlock(new SynthBlockRecord
                {
                    engineFrame = engineFrame, dspTime = context.dspTime, frames = frames, voicesActive = voices,
                    startTicks = start, endTicks = ProfilerUnsafeUtility.Timestamp
                });
            }

            pipe.SendData(context, new SynthReport
            {
                blockCounter = _blocks++,
                engineFrame = engineFrame,
                dspTime = context.dspTime,
                frames = frames,
                voicesActive = voices,
                eventsDropped = synth->EventsDropped,
                eventsLate = _late,
                peak = math.max(peakLeft, peakRight),
                clampedSamples = _clamped,
                nonFiniteResets = _resets
            });
            return frames;
        }

        float Safe(float s, ref bool nonFinite)
        {
            if (!math.isfinite(s)) { nonFinite = true; return 0f; }
            if (s > 1f) { _clamped++; return 1f; }
            if (s < -1f) { _clamped++; return -1f; }
            return s;
        }
    }

    public unsafe struct SubtractiveSynthControl : GeneratorInstance.IControl<SubtractiveSynthRealtime>
    {
        internal fixed float initial[SubtractiveParameters.Count];
        internal uint seed;
        internal SynthCapture* capture;

        SubtractiveSynth* _synth;
        float* _scratch;
        float* _scratchRight;
        SynthMonitor* _monitor;
        SynthReport _latest;
        long _reports;
        long _refusals;
        int _sampleRate;
        int _bufferFrameCount;
        int _configures;

        public void Configure(ControlContext context, ref SubtractiveSynthRealtime realtime, in AudioFormat format,
            out GeneratorInstance.Setup setup, ref GeneratorInstance.Properties properties)
        {
            _configures++;
            _bufferFrameCount = format.bufferFrameCount;
            if (_synth == null || _sampleRate != format.sampleRate)
            {
                SubtractiveSynth.Destroy(_synth);
                _synth = SubtractiveSynth.Create(format.sampleRate, seed);
                for (int p = 0; p < SubtractiveParameters.Count; p++) _synth->Initialise((SubtractiveParam)p, initial[p]);
            }
            if (_scratch == null)
                _scratch = (float*)UnsafeUtility.Malloc(
                    sizeof(float) * SubtractiveSynthRealtime.ScratchFrames, 16, Allocator.Persistent);
            if (_scratchRight == null)
                _scratchRight = (float*)UnsafeUtility.Malloc(
                    sizeof(float) * SubtractiveSynthRealtime.ScratchFrames, 16, Allocator.Persistent);
            if (_monitor == null) _monitor = SynthMonitor.Create();
            _sampleRate = format.sampleRate;
            realtime.synth = _synth;
            realtime.scratch = _scratch;
            realtime.scratchRight = _scratchRight;
            realtime.capture = capture;
            realtime.monitor = _monitor;
            setup = new GeneratorInstance.Setup(AudioSpeakerMode.Stereo, format.sampleRate);
        }

        public void Update(ControlContext context, Pipe pipe)
        {
            foreach (var element in pipe.GetAvailableData(context))
            {
                if (element.TryGetData(out SynthReport report))
                {
                    _latest = report;
                    _reports++;
                }
            }
        }

        bool Forward<T>(ControlContext context, Pipe pipe, Message message) where T : unmanaged
        {
            if (!message.Is<T>()) return false;
            if (!pipe.SendData(context, message.Get<T>())) _refusals++;
            return true;
        }

        public Response OnMessage(ControlContext context, Pipe pipe, Message message)
        {
            if (Forward<SynthEvent>(context, pipe, message) || Forward<SynthStamp>(context, pipe, message))
                return Response.Handled;
            if (message.Is<SynthQuery>())
            {
                ref SynthQuery query = ref message.Get<SynthQuery>();
                query.latest = _latest;
                query.reportsReceived = _reports;
                query.pipeRefusals = _refusals;
                query.sampleRate = _sampleRate;
                query.bufferFrameCount = _bufferFrameCount;
                query.configureCount = _configures;
                query.capture = capture;
                query.monitor = _monitor;
                return Response.Handled;
            }
            return Response.Unhandled;
        }

        public void Dispose(ControlContext context, ref SubtractiveSynthRealtime realtime)
        {
            realtime.synth = null;
            realtime.scratch = null;
            realtime.scratchRight = null;
            realtime.capture = null;
            realtime.monitor = null;
            SubtractiveSynth.Destroy(_synth);
            _synth = null;
            if (_scratch != null)
                UnsafeUtility.Free(_scratch, Allocator.Persistent);
            _scratch = null;
            if (_scratchRight != null)
                UnsafeUtility.Free(_scratchRight, Allocator.Persistent);
            _scratchRight = null;
            SynthCapture.Destroy(capture);
            capture = null;
            SynthMonitor.Destroy(_monitor);
            _monitor = null;
        }
    }

    /// <summary>
    /// The subtractive synthesizer on an <see cref="AudioSource"/> (plan §6.7, phase 2 plan §7.2).
    /// <see cref="initialPatch"/> holds the parameter values an instance starts with;
    /// <see cref="SetParameter"/> and <see cref="ApplyPatch"/> write it, and also send to the
    /// engine when an instance exists. Events are scheduled at <see cref="EstimatedEngineFrame"/>
    /// plus <see cref="latencyFrames"/>. Every method is safe to call without a generator
    /// instance: it sends nothing and returns -1 where a value is expected. The C# events are
    /// raised on the main thread by every call that changes state, whichever input made it.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class SubtractiveSynthGenerator : MonoBehaviour, IAudioGenerator
    {
        [Tooltip("Parameter values the synthesizer starts with. SetParameter and ApplyPatch write it.")]
        public SynthPatch initialPatch = SynthPatch.CreateDefault();

        [Header("Timing")]
        [Tooltip("Frames between the estimated current engine frame and the frame events are scheduled at. " +
                 "Default: one 256-frame block plus one 60 Hz frame at 48 kHz.")]
        public int latencyFrames = 1056;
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
        readonly float[] _targets = new float[SubtractiveParameters.Count];
        readonly bool[] _persist = new bool[SubtractiveParameters.Count];
        readonly float[] _initial = new float[SubtractiveParameters.Count];
        bool _targetsReady;
        int _nextVoiceId;

        /// <summary>A note was started: voice identifier, pitch, velocity.</summary>
        public event Action<int, float, float> NoteStarted;
        /// <summary>A note-off was sent for this voice identifier.</summary>
        public event Action<int> NoteEnded;
        /// <summary>An all-notes-off was sent.</summary>
        public event Action AllNotesEnded;
        /// <summary>A parameter's target changed: parameter, new target (clamped).</summary>
        public event Action<SubtractiveParam, float> ParameterChanged;

        public bool isFinite => false;
        public bool isRealtime => true;
        public DiscreteTime? length => null;

        public AudioSource Source => _source != null ? _source : _source = GetComponent<AudioSource>();

        /// <summary>Events sent since the instance was created, when <see cref="recordEvents"/> is set.</summary>
        public List<SynthEvent> RecordedEvents { get; } = new List<SynthEvent>();

        /// <summary>Parameter values the current instance was created with.</summary>
        public IReadOnlyList<float> InitialValues => _initial;

        /// <summary>Targets start as the initial patch's values (performance parameters at their defaults).</summary>
        void EnsureTargets()
        {
            if (_targetsReady) return;
            _targetsReady = true;
            for (int p = 0; p < SubtractiveParameters.Count; p++)
            {
                _persist[p] = SubtractiveParameters.Info((SubtractiveParam)p).persist;
                _targets[p] = SubtractiveParameters.Spec((SubtractiveParam)p).defaultValue;
            }
            SyncPersistedTargets();
        }

        /// <summary>Persisted parameters' targets take the initial patch's values, which a script may have written directly.</summary>
        void SyncPersistedTargets()
        {
            initialPatch ??= SynthPatch.CreateDefault();
            float[] values = initialPatch.Resolve();
            for (int p = 0; p < SubtractiveParameters.Count; p++)
                if (_persist[p]) _targets[p] = values[p];
        }

        public unsafe GeneratorInstance CreateInstance(ControlContext context, AudioFormat? nestedFormat,
            GeneratorInstance.CreationParameters creationParameters)
        {
            EnsureTargets();
            SyncPersistedTargets();
            var control = new SubtractiveSynthControl { seed = seed };
            for (int p = 0; p < SubtractiveParameters.Count; p++)
            {
                float v = _targets[p];
                control.initial[p] = v;
                _initial[p] = v;
            }
            if (captureFrames > 0 || captureBlocks > 0 || captureDelays > 0 || captureMargins > 0)
                control.capture = SynthCapture.Create(captureFrames, captureBlocks, captureDelays, captureMargins);
            RecordedEvents.Clear();
            return context.AllocateGenerator(new SubtractiveSynthRealtime(), control, nestedFormat, creationParameters);
        }

        void OnEnable()
        {
            AudioSettings.OnAudioConfigurationChanged += OnAudioConfigurationChanged;
            if (!playOnEnable) return;
            Source.generator = this;
            Source.Play();
        }

        void OnDisable()
        {
            AudioSettings.OnAudioConfigurationChanged -= OnAudioConfigurationChanged;
        }

        /// <summary>A reset of the audio settings disposes the instance and stops the source (plan M4); play again.</summary>
        void OnAudioConfigurationChanged(bool deviceWasChanged)
        {
            if (isActiveAndEnabled && Source.generator == (IAudioGenerator)this) Source.Play();
        }

        /// <summary>
        /// The initial patch was edited (Inspector, undo, a script): each persisted parameter whose
        /// value differs from its target becomes the new target, is sent when an instance exists,
        /// and raises <see cref="ParameterChanged"/>.
        /// </summary>
        void OnValidate()
        {
            if (!_targetsReady)
            {
                EnsureTargets();
                return;
            }
            initialPatch ??= SynthPatch.CreateDefault();
            float[] values = initialPatch.Resolve();
            for (int p = 0; p < SubtractiveParameters.Count; p++)
            {
                if (!_persist[p] || values[p] == _targets[p]) continue;
                SetParameter((SubtractiveParam)p, values[p]);
            }
        }

        /// <summary>Sets every persisted parameter to the patch's value (its default where the patch has no entry). Notes keep sounding.</summary>
        public void ApplyPatch(SynthPatch patch)
        {
            if (patch == null) return;
            float[] values = patch.Resolve();
            string patchName = patch.name;
            EnsureTargets();
            for (int p = 0; p < SubtractiveParameters.Count; p++)
                if (_persist[p]) SetParameter((SubtractiveParam)p, values[p]);
            initialPatch.name = patchName;
        }

        /// <summary>A patch of the current targets of every persisted parameter.</summary>
        public SynthPatch CapturePatch(string patchName)
        {
            EnsureTargets();
            var patch = new SynthPatch { name = patchName };
            for (int p = 0; p < SubtractiveParameters.Count; p++)
                if (_persist[p]) patch.entries.Add(new PatchEntry(((SubtractiveParam)p).ToString(), _targets[p]));
            return patch;
        }

        bool HasInstance => ControlContext.builtIn.Exists(Source.generatorInstance);

        bool Send<T>(ref T message) where T : unmanaged
        {
            ProcessorInstance instance = Source.generatorInstance;
            if (!ControlContext.builtIn.Exists(instance)) return false;
            return ControlContext.builtIn.SendMessage(instance, ref message) == Response.Handled;
        }

        bool Send(SynthEvent e)
        {
            if (!Send(ref e)) return false;
            if (recordEvents) RecordedEvents.Add(e);
            return true;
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
        public bool SendStamp()
        {
            var stamp = new SynthStamp { ticks = ProfilerUnsafeUtility.Timestamp };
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

        /// <summary>Copies the state of every note slot as of the latest block. Returns the count; 0 without an instance.</summary>
        public unsafe int ReadVoices(VoiceState[] destination)
        {
            if (destination == null || !TryQuery(out SynthQuery q) || q.monitor == null) return 0;
            return q.monitor->CopySlots(destination);
        }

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

        long ScheduleFrame()
        {
            long estimate = EstimatedEngineFrame;
            return estimate < 0 ? 0 : estimate + latencyFrames;
        }

        public int NoteOn(float pitch, float velocity) => HasInstance ? NoteOnAt(pitch, velocity, ScheduleFrame()) : -1;

        public int NoteOnAt(float pitch, float velocity, long engineFrame)
        {
            int id = ++_nextVoiceId;
            if (!Send(SynthEvent.NoteOn(engineFrame, id, pitch, velocity))) return -1;
            NoteStarted?.Invoke(id, pitch, velocity);
            return id;
        }

        public void NoteOff(int voiceId)
        {
            if (HasInstance) NoteOffAt(voiceId, ScheduleFrame());
        }

        public void NoteOffAt(int voiceId, long engineFrame)
        {
            if (Send(SynthEvent.NoteOff(engineFrame, voiceId))) NoteEnded?.Invoke(voiceId);
        }

        /// <summary>Sets an expression of one note, -1..1 (phase 2 plan §7.8); it reaches the value over 20 ms.</summary>
        public void SetNoteExpression(int voiceId, NoteExpression expression, float value)
        {
            if (HasInstance) SetNoteExpressionAt(voiceId, expression, value, ScheduleFrame());
        }

        public void SetNoteExpressionAt(int voiceId, NoteExpression expression, float value, long engineFrame) =>
            Send(SynthEvent.Expression(engineFrame, voiceId, expression, math.clamp(value, -1f, 1f)));

        public void AllNotesOff()
        {
            if (HasInstance && Send(SynthEvent.AllNotesOff(ScheduleFrame()))) AllNotesEnded?.Invoke();
        }

        public void SetParameter(SubtractiveParam parameter, float value) => SetParameterAt(parameter, value, -1);

        /// <summary>
        /// Sets a parameter's target (clamped) at an engine frame; a negative frame means now plus
        /// the latency. A persisted parameter is also written to <see cref="initialPatch"/>.
        /// Raises <see cref="ParameterChanged"/> once.
        /// </summary>
        public void SetParameterAt(SubtractiveParam parameter, float value, long engineFrame)
        {
            int p = (int)parameter;
            if (p < 0 || p >= SubtractiveParameters.Count) return;
            EnsureTargets();
            float v = SubtractiveParameters.Spec(parameter).Clamp(value);
            _targets[p] = v;
            if (_persist[p]) initialPatch.Set(parameter, v);
            if (HasInstance) Send(SynthEvent.SetParameter(engineFrame < 0 ? ScheduleFrame() : engineFrame, parameter, v));
            ParameterChanged?.Invoke(parameter, v);
        }

        public float GetParameterTarget(SubtractiveParam parameter)
        {
            int p = (int)parameter;
            if (p < 0 || p >= SubtractiveParameters.Count) return -1f;
            EnsureTargets();
            if (_persist[p] && !HasInstance) SyncPersistedTargets();
            return _targets[p];
        }
    }
}
