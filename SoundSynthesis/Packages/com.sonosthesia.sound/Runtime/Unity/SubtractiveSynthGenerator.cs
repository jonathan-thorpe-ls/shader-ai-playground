// SPDX-License-Identifier: MIT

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
    }

    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct SubtractiveSynthRealtime : GeneratorInstance.IRealtime
    {
        public const int ScratchFrames = 1024;
        const int MaxPendingStamps = 64;

        internal SubtractiveSynth* synth;
        internal float* scratch;
        internal SynthCapture* capture;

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
            if (synth == null || scratch == null)
            {
                buffer.Clear();
                return frames;
            }

            long engineFrame = synth->Frame;
            float peak = 0f;
            bool nonFinite = false;
            for (int done = 0; done < frames;)
            {
                int n = math.min(ScratchFrames, frames - done);
                synth->Render(scratch, n);
                // Safety stage (plan §6.6): non-finite samples become 0 and reset the engine; hard clamp to [-1, 1].
                for (int i = 0; i < n; i++)
                {
                    float s = scratch[i];
                    if (!math.isfinite(s)) { s = 0f; nonFinite = true; }
                    else if (s > 1f) { s = 1f; _clamped++; }
                    else if (s < -1f) { s = -1f; _clamped++; }
                    peak = math.max(peak, math.abs(s));
                    for (int ch = 0; ch < channels; ch++) buffer[ch, done + i] = s;
                    if (capture != null) capture->WriteSample(s);
                }
                done += n;
            }
            if (nonFinite)
            {
                synth->Reset();
                _resets++;
            }

            int voices = synth->ActiveVoices;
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
                peak = peak,
                clampedSamples = _clamped,
                nonFiniteResets = _resets
            });
            return frames;
        }
    }

    public unsafe struct SubtractiveSynthControl : GeneratorInstance.IControl<SubtractiveSynthRealtime>
    {
        internal fixed float initial[SubtractiveParameters.Count];
        internal uint seed;
        internal SynthCapture* capture;

        SubtractiveSynth* _synth;
        float* _scratch;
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
            _sampleRate = format.sampleRate;
            realtime.synth = _synth;
            realtime.scratch = _scratch;
            realtime.capture = capture;
            setup = new GeneratorInstance.Setup(AudioSpeakerMode.Mono, format.sampleRate);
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
                return Response.Handled;
            }
            return Response.Unhandled;
        }

        public void Dispose(ControlContext context, ref SubtractiveSynthRealtime realtime)
        {
            realtime.synth = null;
            realtime.scratch = null;
            realtime.capture = null;
            SubtractiveSynth.Destroy(_synth);
            _synth = null;
            if (_scratch != null)
                UnsafeUtility.Free(_scratch, Allocator.Persistent);
            _scratch = null;
            SynthCapture.Destroy(capture);
            capture = null;
        }
    }

    /// <summary>
    /// The subtractive synthesizer on an <see cref="AudioSource"/> (plan §6.7). The serialized
    /// fields are the initial parameter values; changing them in the Inspector while playing
    /// sends them. Events are scheduled at <see cref="EstimatedEngineFrame"/> plus
    /// <see cref="latencyFrames"/>. Every method is safe to call without a generator instance:
    /// it does nothing and returns -1 where a value is expected.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class SubtractiveSynthGenerator : MonoBehaviour, IAudioGenerator
    {
        [Header("Oscillators")]
        public OscillatorShape osc1Shape = OscillatorShape.Saw;
        [Range(0f, 1f)] public float osc1Level = 1f;
        public OscillatorShape osc2Shape = OscillatorShape.Saw;
        [Range(0f, 1f)] public float osc2Level;
        [Range(-24f, 24f)] public float osc2Semitones;
        [Range(-100f, 100f)] public float osc2DetuneCents;
        [Range(0.01f, 0.99f)] public float pulseWidth = 0.5f;
        [Range(0f, 1f)] public float noiseLevel;

        [Header("Filter")]
        public SynthFilterType filterType = SynthFilterType.SvfLowPass;
        [Range(20f, 20000f)] public float cutoffHz = 4000f;
        [Range(0f, 1f)] public float resonance;
        [Range(-8f, 8f)] public float filterEnvOctaves;
        [Range(0f, 1f)] public float filterKeyTrack;

        [Header("Amplitude envelope (seconds)")]
        [Range(0f, 10f)] public float ampAttack = 0.005f;
        [Range(0f, 10f)] public float ampDecay = 0.2f;
        [Range(0f, 1f)] public float ampSustain = 0.8f;
        [Range(0f, 10f)] public float ampRelease = 0.2f;

        [Header("Filter envelope (seconds)")]
        [Range(0f, 10f)] public float filterAttack = 0.005f;
        [Range(0f, 10f)] public float filterDecay = 0.3f;
        [Range(0f, 1f)] public float filterSustain;
        [Range(0f, 10f)] public float filterRelease = 0.2f;

        [Header("Modulation")]
        [Range(0.01f, 50f)] public float lfoRateHz = 5f;
        [Range(0f, 12f)] public float lfoToPitchSemitones;
        [Range(0f, 8f)] public float lfoToCutoffOctaves;
        [Range(0f, 5f)] public float glideSeconds;
        [Range(-24f, 24f)] public float pitchBendSemitones;

        [Header("Output")]
        [Range(-96f, 0f)] public float masterGainDb = -12f;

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
        readonly float[] _sentFields = new float[SubtractiveParameters.Count];
        readonly float[] _initial = new float[SubtractiveParameters.Count];
        int _nextVoiceId;

        public bool isFinite => false;
        public bool isRealtime => true;
        public DiscreteTime? length => null;

        public AudioSource Source => _source != null ? _source : _source = GetComponent<AudioSource>();

        /// <summary>Events sent since the instance was created, when <see cref="recordEvents"/> is set.</summary>
        public List<SynthEvent> RecordedEvents { get; } = new List<SynthEvent>();

        /// <summary>Parameter values the current instance was created with.</summary>
        public IReadOnlyList<float> InitialValues => _initial;

        public float FieldValue(SubtractiveParam p)
        {
            switch (p)
            {
                case SubtractiveParam.Osc1Shape: return (float)osc1Shape;
                case SubtractiveParam.Osc1Level: return osc1Level;
                case SubtractiveParam.Osc2Shape: return (float)osc2Shape;
                case SubtractiveParam.Osc2Level: return osc2Level;
                case SubtractiveParam.Osc2Semitones: return osc2Semitones;
                case SubtractiveParam.Osc2DetuneCents: return osc2DetuneCents;
                case SubtractiveParam.PulseWidth: return pulseWidth;
                case SubtractiveParam.NoiseLevel: return noiseLevel;
                case SubtractiveParam.FilterType: return (float)filterType;
                case SubtractiveParam.CutoffHz: return cutoffHz;
                case SubtractiveParam.Resonance: return resonance;
                case SubtractiveParam.FilterEnvOctaves: return filterEnvOctaves;
                case SubtractiveParam.FilterKeyTrack: return filterKeyTrack;
                case SubtractiveParam.AmpAttack: return ampAttack;
                case SubtractiveParam.AmpDecay: return ampDecay;
                case SubtractiveParam.AmpSustain: return ampSustain;
                case SubtractiveParam.AmpRelease: return ampRelease;
                case SubtractiveParam.FilterAttack: return filterAttack;
                case SubtractiveParam.FilterDecay: return filterDecay;
                case SubtractiveParam.FilterSustain: return filterSustain;
                case SubtractiveParam.FilterRelease: return filterRelease;
                case SubtractiveParam.LfoRateHz: return lfoRateHz;
                case SubtractiveParam.LfoToPitchSemitones: return lfoToPitchSemitones;
                case SubtractiveParam.LfoToCutoffOctaves: return lfoToCutoffOctaves;
                case SubtractiveParam.GlideSeconds: return glideSeconds;
                case SubtractiveParam.PitchBendSemitones: return pitchBendSemitones;
                case SubtractiveParam.MasterGainDb: return masterGainDb;
                default: return 0f;
            }
        }

        public unsafe GeneratorInstance CreateInstance(ControlContext context, AudioFormat? nestedFormat,
            GeneratorInstance.CreationParameters creationParameters)
        {
            var control = new SubtractiveSynthControl { seed = seed };
            for (int p = 0; p < SubtractiveParameters.Count; p++)
            {
                float v = SubtractiveParameters.Spec((SubtractiveParam)p).Clamp(FieldValue((SubtractiveParam)p));
                control.initial[p] = v;
                _initial[p] = v;
                _targets[p] = v;
                _sentFields[p] = FieldValue((SubtractiveParam)p);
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

        void OnValidate()
        {
            if (!Application.isPlaying || !HasInstance) return;
            for (int p = 0; p < SubtractiveParameters.Count; p++)
            {
                float v = FieldValue((SubtractiveParam)p);
                if (v == _sentFields[p]) continue;
                _sentFields[p] = v;
                SetParameter((SubtractiveParam)p, v);
            }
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
            return Send(SynthEvent.NoteOn(engineFrame, id, pitch, velocity)) ? id : -1;
        }

        public void NoteOff(int voiceId)
        {
            if (HasInstance) NoteOffAt(voiceId, ScheduleFrame());
        }

        public void NoteOffAt(int voiceId, long engineFrame) => Send(SynthEvent.NoteOff(engineFrame, voiceId));

        public void AllNotesOff()
        {
            if (HasInstance) Send(SynthEvent.AllNotesOff(ScheduleFrame()));
        }

        public void SetParameter(SubtractiveParam parameter, float value) => SetParameterAt(parameter, value, -1);

        /// <summary>Sets a parameter at an engine frame; a negative frame means now plus the latency.</summary>
        public void SetParameterAt(SubtractiveParam parameter, float value, long engineFrame)
        {
            int p = (int)parameter;
            if (p < 0 || p >= SubtractiveParameters.Count) return;
            _targets[p] = SubtractiveParameters.Spec(parameter).Clamp(value);
            if (!HasInstance) return;
            Send(SynthEvent.SetParameter(engineFrame < 0 ? ScheduleFrame() : engineFrame, parameter, value));
        }

        public float GetParameterTarget(SubtractiveParam parameter)
        {
            int p = (int)parameter;
            if (p < 0 || p >= SubtractiveParameters.Count) return -1f;
            return HasInstance ? _targets[p] : SubtractiveParameters.Spec(parameter).Clamp(FieldValue(parameter));
        }
    }
}
