// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.6, M13): extracted from SubtractiveSynthGenerator.cs,
// unchanged in behaviour, so the subtractive synth and the scraped resonator share their host.

using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Audio;
using static UnityEngine.Audio.ProcessorInstance;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// The part of a generator's real-time struct every instrument shares (phase 4 plan §5.6,
    /// M13): the stamps of the measured message delay, the margins and late events, the direct
    /// path's drain, the safety stage, the capture, the monitor's sample and block writes, the
    /// band meter and the counters of the report. The instrument's struct holds one and calls it
    /// around its own engine.
    /// </summary>
    internal unsafe struct SynthRealtimeCore
    {
        public const int ScratchFrames = 1024;
        /// <summary>
        /// All that a ring can hold: a wavetable patch is some 370 events of one moment, and with 256 a
        /// block (until phase 7) the rest waited for the next block and could be late.
        /// </summary>
        public const int DrainCapacity = SynthDirectLink.RingCapacity;
        const int MaxPendingStamps = 64;

        internal float* scratch;
        internal float* scratchRight;
        internal SynthCapture* capture;
        internal SynthMonitor* monitor;
        /// <summary>The direct path (phase 3 plan §5.4): the shared clock and rings, this instance's generation, a drain buffer.</summary>
        internal SynthDirectLink* link;
        internal int generation;
        internal double framesPerTick;
        internal SynthRingEntry* drain;
        /// <summary>Band energies of the output (phase 4, M7), measured while <see cref="bandsOn"/>.</summary>
        internal BandEnergyMeter* meter;
        internal bool bandsOn;

        internal long blocks;
        internal long late;
        internal long clamped;
        internal long resets;
        fixed long _stamps[MaxPendingStamps];
        int _stampCount;

        public bool Ready => scratch != null && scratchRight != null;

        /// <summary>An event's margin before the engine frame it reaches (time 0 is "at once" and not counted).</summary>
        public void Arrive(long time, long engineFrame)
        {
            if (time == 0) return;
            long margin = time - engineFrame;
            if (margin < 0) late++;
            if (capture != null) capture->WriteMargin(margin);
        }

        public void Stamp(long ticks)
        {
            if (_stampCount < MaxPendingStamps) _stamps[_stampCount++] = ticks;
        }

        public void BandRequest(int on)
        {
            bool value = on != 0;
            if (value && !bandsOn && meter != null) meter->Reset();
            bandsOn = value;
        }

        /// <summary>The block starts at <paramref name="start"/> (Profiler ticks): the pending stamps' delays are written.</summary>
        public void BeginBlock(long start)
        {
            if (capture != null)
                for (int i = 0; i < _stampCount; i++) capture->WriteDelay(start - _stamps[i]);
            _stampCount = 0;
        }

        public bool Direct => link != null && drain != null;

        public void Publish(long engineFrame, long start) => link->Publish(generation, engineFrame, start, framesPerTick);

        /// <summary>
        /// Takes a ring's entries into <see cref="drain"/>, writing the delay of each stamp and
        /// keeping only the events, in order. Returns how many events are in <see cref="drain"/>: at most
        /// <paramref name="room"/>, what the engine's queue can still take, so that it drops none; what
        /// does not fit stays in the ring.
        /// </summary>
        public int Drain(int ring, long start, int room)
        {
            int n = link->Drain(ring, generation, drain, math.clamp(room, 0, DrainCapacity));
            int events = 0;
            for (int i = 0; i < n; i++)
            {
                SynthRingEntry entry = drain[i];
                if ((entry.flags & 1) != 0)
                {
                    if (capture != null) capture->WriteDelay(start - entry.sentTicks);
                    continue;
                }
                drain[events++] = entry;
            }
            return events;
        }

        /// <summary>Safety stage (plan §6.6): a non-finite sample becomes 0 and asks for a reset; a hard clamp to [-1, 1].</summary>
        public float Safe(float s, ref bool nonFinite)
        {
            if (!math.isfinite(s)) { nonFinite = true; return 0f; }
            if (s > 1f) { clamped++; return 1f; }
            if (s < -1f) { clamped++; return -1f; }
            return s;
        }

        /// <summary>
        /// The scratch's <paramref name="n"/> frames through the safety stage into the buffer at
        /// <paramref name="done"/>, the capture and the monitor; then the band meter on the mid signal.
        /// </summary>
        public void Output(ref ChannelBuffer buffer, int done, int n, ref float peakLeft, ref float peakRight, ref bool nonFinite)
        {
            int channels = buffer.channelCount;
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
                // The scratch is read: it now holds the safe mid signal for the band meter.
                scratch[i] = 0.5f * (l + r);
            }
            if (bandsOn && meter != null) meter->Process(scratch, n);
        }

        /// <summary>The band energies of the block into the monitor, when they are measured.</summary>
        public void WriteBands()
        {
            if (monitor == null || !bandsOn || meter == null) return;
            float* means = stackalloc float[BandEnergyMeter.Bands];
            meter->Take(means);
            monitor->WriteBands(means, blocks);
        }

        public void WriteBlockRecord(long engineFrame, ulong dspTime, int frames, int voices, long start, long end)
        {
            if (capture == null) return;
            capture->WriteBlock(new SynthBlockRecord
            {
                engineFrame = engineFrame, dspTime = dspTime, frames = frames, voicesActive = voices,
                startTicks = start, endTicks = end
            });
        }
    }

    /// <summary>
    /// The part of a generator's control struct every instrument shares (phase 4 plan §5.6, M13):
    /// the scratch, the monitor, the meter and the drain it allocates, the reports it keeps, the
    /// messages it forwards and the query it answers.
    /// </summary>
    internal unsafe struct SynthControlCore
    {
        internal SynthCapture* capture;
        /// <summary>One reference to the generator's link, taken in <c>CreateInstance</c> and dropped in <see cref="Dispose"/>.</summary>
        internal SynthDirectLink* link;
        internal int generation;
        /// <summary>Band energies asked for when the instance was created (phase 4, M7).</summary>
        internal bool bandsOn;

        SynthRingEntry* _drain;
        BandEnergyMeter* _meter;
        int _meterRate;
        float* _scratch;
        float* _scratchRight;
        SynthMonitor* _monitor;
        SynthReport _latest;
        long _reports;
        long _refusals;
        int _sampleRate;
        int _bufferFrameCount;
        int _configures;

        /// <summary>Counts the configuration; true when the engine must be made again (none yet, or a new sample rate).</summary>
        public bool BeginConfigure(in AudioFormat format, bool hasEngine)
        {
            _configures++;
            _bufferFrameCount = format.bufferFrameCount;
            return !hasEngine || _sampleRate != format.sampleRate;
        }

        /// <summary>Allocates what is missing and hands it to the real-time core.</summary>
        public void EndConfigure(in AudioFormat format, ref SynthRealtimeCore realtime)
        {
            if (_scratch == null)
                _scratch = (float*)UnsafeUtility.Malloc(sizeof(float) * SynthRealtimeCore.ScratchFrames, 16, Allocator.Persistent);
            if (_scratchRight == null)
                _scratchRight = (float*)UnsafeUtility.Malloc(sizeof(float) * SynthRealtimeCore.ScratchFrames, 16, Allocator.Persistent);
            if (_monitor == null) _monitor = SynthMonitor.Create();
            if (_meter == null)
                _meter = (BandEnergyMeter*)UnsafeUtility.Malloc(sizeof(BandEnergyMeter), 16, Allocator.Persistent);
            if (_meterRate != format.sampleRate)
            {
                _meter->Init(format.sampleRate);
                _meterRate = format.sampleRate;
            }
            if (_drain == null)
                _drain = (SynthRingEntry*)UnsafeUtility.Malloc(sizeof(SynthRingEntry) * SynthRealtimeCore.DrainCapacity, 16, Allocator.Persistent);
            _sampleRate = format.sampleRate;
            realtime.link = link;
            realtime.generation = generation;
            realtime.framesPerTick = SynthDirectLink.FramesPerTickAt(format.sampleRate);
            realtime.drain = _drain;
            realtime.scratch = _scratch;
            realtime.scratchRight = _scratchRight;
            realtime.capture = capture;
            realtime.monitor = _monitor;
            realtime.meter = _meter;
            realtime.bandsOn = bandsOn;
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

        /// <summary>For an effect, whose reports come through the monitor and not the pipe (phase 8, M5).</summary>
        public void TakeReport()
        {
            if (_monitor == null || !_monitor->ReadReport(out SynthReport report)) return;
            _latest = report;
            _reports = report.blockCounter + 1;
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
            if (message.Is<SynthBandRequest>())
            {
                bandsOn = message.Get<SynthBandRequest>().on != 0;
                Forward<SynthBandRequest>(context, pipe, message);
                return Response.Handled;
            }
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

        /// <summary>Frees what the core allocated and ends the instance on the link; the caller destroys its engine.</summary>
        public void Dispose(ref SynthRealtimeCore realtime)
        {
            realtime.scratch = null;
            realtime.scratchRight = null;
            realtime.capture = null;
            realtime.monitor = null;
            realtime.meter = null;
            realtime.link = null;
            realtime.drain = null;
            if (_meter != null) UnsafeUtility.Free(_meter, Allocator.Persistent);
            _meter = null;
            _meterRate = 0;
            if (link != null)
            {
                link->EndInstance(generation);
                SynthDirectLink.Release(link);
                link = null;
            }
            if (_drain != null) UnsafeUtility.Free(_drain, Allocator.Persistent);
            _drain = null;
            if (_scratch != null) UnsafeUtility.Free(_scratch, Allocator.Persistent);
            _scratch = null;
            if (_scratchRight != null) UnsafeUtility.Free(_scratchRight, Allocator.Persistent);
            _scratchRight = null;
            SynthCapture.Destroy(capture);
            capture = null;
            SynthMonitor.Destroy(_monitor);
            _monitor = null;
        }
    }
}
