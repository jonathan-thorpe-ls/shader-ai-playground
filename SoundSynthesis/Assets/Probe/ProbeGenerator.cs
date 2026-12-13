// SPDX-License-Identifier: MIT

using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Probe.Kernels;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.IntegerTime;
using Unity.Mathematics;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Audio;
using static UnityEngine.Audio.ProcessorInstance;

namespace Sonosthesia.Sound.Probe
{
    // Control to real-time.
    public struct ProbeFrequency { public float hz; }
    public struct ProbeGain { public float linear; }
    /// <summary>Counted on arrival; carries nothing else (pipe capacity).</summary>
    public struct ProbeTick { public int id; }
    /// <summary>Carries its send time; the delay to the block that applies it is recorded.</summary>
    public struct ProbeStamp { public long ticks; }
    /// <summary>
    /// Starts or stops the one-pole bank used for the denormal measurement. On start every state
    /// is set to 1, then decays by <see cref="ProbeRealtime.BankCoefficient"/> per sample with
    /// <see cref="input"/> added each sample.
    /// </summary>
    public struct ProbeDenormal { public bool active; public float input; }

    public enum ProbeWriteMode
    {
        /// <summary>Sine computed and written through the <c>ChannelBuffer</c> indexer in one loop.</summary>
        Indexer = 0,
        /// <summary>Sine computed into a scratch buffer, then copied through the indexer.</summary>
        ScratchThenCopy = 1,
        /// <summary>A constant written through the indexer, no sine.</summary>
        IndexerOnly = 2,
        /// <summary>Sine computed into the scratch buffer only; the output is left silent.</summary>
        ScratchOnly = 3,
    }

    public struct ProbeWriteModeMessage { public ProbeWriteMode mode; }

    /// <summary>Real-time to control, once per block.</summary>
    public struct ProbeBlockReport
    {
        public long blockCounter;
        public ulong dspTime;
        public int frames;
        public int channels;
        public bool burst;
        public uint mxcsr;
        public long eventsReceived;
    }

    /// <summary>Message answered by the control part with its current state.</summary>
    public unsafe struct ProbeQuery
    {
        public ProbeBlockReport latest;
        public long reportsReceived;
        public long pipeRefusals;
        public long messagesForwarded;
        public int configureCount;
        public int sampleRate;
        public int bufferFrameCount;
        public ProbeCapture* capture;
    }

    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct ProbeRealtime : GeneratorInstance.IRealtime
    {
        public const int BankSize = 64;
        public const float BankCoefficient = 0.9f;
        const int MaxPendingStamps = 64;

        internal SineOscillator oscillator;
        internal float frequency;
        internal float gain;
        internal long blockCounter;
        internal ProbeCapture* capture;
        internal ProbeWriteMode writeMode;

        long _eventsReceived;
        fixed long _pendingStamps[MaxPendingStamps];
        int _pendingCount;
        bool _bankActive;
        float _bankInput;
        fixed float _bank[BankSize];
        ProbeKernelMessage _kernel;

        public bool isFinite => false;
        public bool isRealtime => true;
        public DiscreteTime? length => null;

        public void Update(UpdatedDataContext context, Pipe pipe)
        {
            foreach (var element in pipe.GetAvailableData(context))
            {
                if (element.TryGetData(out ProbeStamp stamp))
                {
                    _eventsReceived++;
                    if (_pendingCount < MaxPendingStamps) _pendingStamps[_pendingCount++] = stamp.ticks;
                }
                else if (element.TryGetData(out ProbeTick _))
                {
                    _eventsReceived++;
                }
                else if (element.TryGetData(out ProbeFrequency f))
                {
                    frequency = f.hz;
                    oscillator.SetFrequency(frequency);
                }
                else if (element.TryGetData(out ProbeGain g))
                {
                    gain = g.linear;
                }
                else if (element.TryGetData(out ProbeDenormal d))
                {
                    _bankActive = d.active;
                    _bankInput = d.input;
                    for (int i = 0; i < BankSize; i++) _bank[i] = 1f;
                }
                else if (element.TryGetData(out ProbeWriteModeMessage w))
                {
                    writeMode = w.mode;
                }
                else if (element.TryGetData(out ProbeKernelMessage k))
                {
                    _kernel = k;
                }
            }
        }

        public GeneratorInstance.Result Process(in RealtimeContext context, Pipe pipe,
            ChannelBuffer buffer, GeneratorInstance.Arguments args)
        {
            long start = ProfilerUnsafeUtility.Timestamp;
            // Burst needs SSE2 to read MXCSR; on ARM (Android) the guard is false and the read is compiled out.
            uint mxcsr = X86.Sse2.IsSse2Supported ? (uint)X86.MXCSR : 0u;

            if (capture != null)
            {
                for (int i = 0; i < _pendingCount; i++) capture->WriteDelay(start - _pendingStamps[i]);
            }
            _pendingCount = 0;

            int frames = buffer.frameCount;
            int channels = buffer.channelCount;
            switch (writeMode)
            {
                case ProbeWriteMode.ScratchThenCopy when capture != null && capture->scratchCapacity >= frames:
                {
                    float* scratch = capture->scratch;
                    for (int i = 0; i < frames; i++) scratch[i] = oscillator.Next() * gain;
                    for (int i = 0; i < frames; i++)
                        for (int ch = 0; ch < channels; ch++)
                            buffer[ch, i] = scratch[i];
                    break;
                }
                case ProbeWriteMode.IndexerOnly:
                {
                    for (int i = 0; i < frames; i++)
                        for (int ch = 0; ch < channels; ch++)
                            buffer[ch, i] = gain;
                    break;
                }
                case ProbeWriteMode.ScratchOnly when capture != null && capture->scratchCapacity >= frames:
                {
                    float* scratch = capture->scratch;
                    for (int i = 0; i < frames; i++) scratch[i] = oscillator.Next() * gain;
                    buffer.Clear();
                    break;
                }
                default:
                {
                    for (int i = 0; i < frames; i++)
                    {
                        float s = oscillator.Next() * gain;
                        for (int ch = 0; ch < channels; ch++)
                            buffer[ch, i] = s;
                    }
                    break;
                }
            }

            if (capture != null && capture->samplesWritten < capture->sampleCapacity)
            {
                for (int i = 0; i < frames; i++) capture->WriteSample(buffer[0, i]);
            }

            if (_bankActive) RunBank(frames);

            if (_kernel.state != null && capture != null && capture->scratchCapacity >= frames)
            {
                if (_kernel.native != System.IntPtr.Zero)
                    NativeKernels.Run(_kernel.native, _kernel.state, _kernel.input, capture->scratch, frames);
                else
                    KernelCode.Run(_kernel.kernel, _kernel.state, _kernel.input, capture->scratch, frames);
            }

            long end = ProfilerUnsafeUtility.Timestamp;
            if (capture != null)
            {
                capture->WriteBlock(new ProbeBlockRecord
                {
                    dspTime = context.dspTime, frames = frames, mxcsr = mxcsr, startTicks = start, endTicks = end
                });
            }

            var report = new ProbeBlockReport
            {
                blockCounter = blockCounter++,
                dspTime = context.dspTime,
                frames = frames,
                channels = channels,
                burst = IsBurst(),
                mxcsr = mxcsr,
                eventsReceived = _eventsReceived
            };
            pipe.SendData(context, report);
            return frames;
        }

        void RunBank(int frames)
        {
            float input = _bankInput;
            for (int n = 0; n < frames; n++)
                for (int i = 0; i < BankSize; i++)
                    _bank[i] = BankCoefficient * _bank[i] + input;
        }

        static bool IsBurst()
        {
            bool burst = true;
            ClearIfManaged(ref burst);
            return burst;
        }

        [BurstDiscard]
        static void ClearIfManaged(ref bool burst) => burst = false;
    }

    public unsafe struct ProbeControl : GeneratorInstance.IControl<ProbeRealtime>
    {
        internal ProbeCapture* capture;
        internal int mainThreadId;
        ProbeBlockReport _latest;
        long _reportsReceived;
        long _pipeRefusals;
        long _messagesForwarded;
        int _configureCount;
        int _sampleRate;
        int _bufferFrameCount;

        public void Configure(ControlContext context, ref ProbeRealtime realtime, in AudioFormat format,
            out GeneratorInstance.Setup setup, ref GeneratorInstance.Properties properties)
        {
            _configureCount++;
            _sampleRate = format.sampleRate;
            _bufferFrameCount = format.bufferFrameCount;
            realtime.oscillator.Init(format.sampleRate);
            realtime.oscillator.SetFrequency(realtime.frequency);
            setup = new GeneratorInstance.Setup(AudioSpeakerMode.Mono, format.sampleRate);
        }

        public void Update(ControlContext context, Pipe pipe)
        {
            foreach (var element in pipe.GetAvailableData(context))
            {
                if (element.TryGetData(out ProbeBlockReport report))
                {
                    _latest = report;
                    _reportsReceived++;
                }
            }
        }

        bool Forward<T>(ControlContext context, Pipe pipe, Message message) where T : unmanaged
        {
            if (!message.Is<T>()) return false;
            if (pipe.SendData(context, message.Get<T>())) _messagesForwarded++;
            else _pipeRefusals++;
            return true;
        }

        public Response OnMessage(ControlContext context, Pipe pipe, Message message)
        {
            if (Forward<ProbeTick>(context, pipe, message) ||
                Forward<ProbeStamp>(context, pipe, message) ||
                Forward<ProbeFrequency>(context, pipe, message) ||
                Forward<ProbeGain>(context, pipe, message) ||
                Forward<ProbeDenormal>(context, pipe, message) ||
                Forward<ProbeWriteModeMessage>(context, pipe, message) ||
                Forward<ProbeKernelMessage>(context, pipe, message))
                return Response.Handled;

            if (message.Is<ProbeQuery>())
            {
                ref ProbeQuery query = ref message.Get<ProbeQuery>();
                query.latest = _latest;
                query.reportsReceived = _reportsReceived;
                query.pipeRefusals = _pipeRefusals;
                query.messagesForwarded = _messagesForwarded;
                query.configureCount = _configureCount;
                query.sampleRate = _sampleRate;
                query.bufferFrameCount = _bufferFrameCount;
                query.capture = capture;
                return Response.Handled;
            }
            return Response.Unhandled;
        }

        public void Dispose(ControlContext context, ref ProbeRealtime realtime)
        {
            bool main = System.Threading.Thread.CurrentThread.ManagedThreadId == mainThreadId;
            ProbeAllocationCounter.Add(main ? "DISPOSE_MAIN" : "DISPOSE_OTHER", 1);
            ProbeCapture.Destroy(capture);
            capture = null;
            realtime.capture = null;
        }
    }

    /// <summary>
    /// POC 0 probe: a sine generator on an <see cref="AudioSource"/>, with frequency and gain
    /// messages, a per-block report, an optional native capture, and the instruments of the M4
    /// measurements.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class ProbeGenerator : MonoBehaviour, IAudioGenerator
    {
        public float frequency = 440f;
        public float gainDb = -12f;
        [Tooltip("Frames of output to record into native memory; 0 records nothing.")]
        public int captureFrames;
        [Tooltip("Blocks to record into native memory; 0 records nothing.")]
        public int captureBlocks;
        [Tooltip("Message delays to record into native memory; 0 records nothing.")]
        public int captureDelays;
        [Tooltip("Scratch buffer frames for the write-mode measurement; 0 allocates none.")]
        public int scratchFrames;
        public ProbeWriteMode writeMode;
        [Tooltip("Applied on enable when above zero.")]
        public int targetFrameRate = 60;

        AudioSource _source;
        float _sentFrequency;
        float _sentGainDb;

        public bool isFinite => false;
        public bool isRealtime => true;
        public DiscreteTime? length => null;

        public AudioSource Source => _source != null ? _source : _source = GetComponent<AudioSource>();

        public static float DbToGain(float db) => math.pow(10f, db / 20f);

        public unsafe GeneratorInstance CreateInstance(ControlContext context, AudioFormat? nestedFormat,
            GeneratorInstance.CreationParameters creationParameters)
        {
            ProbeCapture* capture = captureFrames > 0 || captureBlocks > 0 || captureDelays > 0 || scratchFrames > 0
                ? ProbeCapture.Create(captureFrames, captureBlocks, captureDelays, scratchFrames)
                : null;
            var realtime = new ProbeRealtime
            {
                frequency = frequency, gain = DbToGain(gainDb), capture = capture, writeMode = writeMode
            };
            var control = new ProbeControl
            {
                capture = capture, mainThreadId = System.Threading.Thread.CurrentThread.ManagedThreadId
            };
            _sentFrequency = frequency;
            _sentGainDb = gainDb;
            return context.AllocateGenerator(realtime, control, nestedFormat, creationParameters);
        }

        void OnEnable()
        {
            if (targetFrameRate > 0) Application.targetFrameRate = targetFrameRate;
        }

        void Update()
        {
            if (frequency != _sentFrequency)
            {
                var message = new ProbeFrequency { hz = frequency };
                if (Send(ref message)) _sentFrequency = frequency;
            }
            if (gainDb != _sentGainDb)
            {
                var message = new ProbeGain { linear = DbToGain(gainDb) };
                if (Send(ref message)) _sentGainDb = gainDb;
            }
        }

        /// <summary>Sends a message to the control part. False when no instance exists or it was not handled.</summary>
        public bool Send<T>(ref T message) where T : unmanaged
        {
            ProcessorInstance instance = Source.generatorInstance;
            if (!ControlContext.builtIn.Exists(instance)) return false;
            return ControlContext.builtIn.SendMessage(instance, ref message) == Response.Handled;
        }

        /// <summary>Reads the control part's state. False when no instance exists.</summary>
        public bool TryQuery(out ProbeQuery query)
        {
            query = default;
            return Send(ref query);
        }
    }
}
