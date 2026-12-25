// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.3 and §5.4, M5 and M6).

using Sonosthesia.Sound.Engine;
using Unity.Mathematics;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Audio;
using static UnityEngine.Audio.ProcessorInstance;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// The real-time part of a chain of effects, whoever hands it sound: an effect beside a source
    /// (<see cref="SoundEffects"/>) or a bus (<see cref="SoundBus"/>). It holds the chain and the
    /// host's core, takes the events, runs the chain over the core's scratch, and reports.
    /// </summary>
    internal unsafe struct EffectRealtimeCore
    {
        internal EffectChain* chain;
        internal SynthRealtimeCore core;

        // The clock of the block that should come next; 0 before the first.
        ulong _next;
        long _engineFrame, _start;
        ulong _dspTime;
        float _peakLeft, _peakRight;
        bool _nonFinite;

        public bool Ready => chain != null && core.Ready;

        public void Update(UpdatedDataContext context, Pipe pipe)
        {
            foreach (var element in pipe.GetAvailableData(context))
            {
                if (element.TryGetData(out SynthEvent e))
                {
                    if (chain == null) continue;
                    core.Arrive(e.time, chain->Frame);
                    chain->Enqueue(e);
                }
                else if (element.TryGetData(out SynthStamp s)) core.Stamp(s.ticks);
                else if (element.TryGetData(out SynthBandRequest b)) core.BandRequest(b.on);
            }
        }

        /// <summary>Starts a block: the clock is published and what arrived is queued.</summary>
        public void Begin(ulong dspTime, int frames)
        {
            _start = ProfilerUnsafeUtility.Timestamp;
            core.BeginBlock(_start);
            // An effect is not run while its source is stopped, and the clock the main thread schedules by goes
            // on: the frames that were missed are skipped, and what was left of a tail is not heard again.
            if (_next != 0 && dspTime > _next) chain->Skip((long)(dspTime - _next));
            _next = dspTime + (ulong)frames;
            _dspTime = dspTime;
            _engineFrame = chain->Frame;
            _peakLeft = _peakRight = 0f;
            _nonFinite = false;
            if (!core.Direct) return;
            core.Publish(chain->Frame, _start);
            Drain(SynthDirectLink.MainRing);
            Drain(SynthDirectLink.ThreadRing);
        }

        void Drain(int ring)
        {
            int n = core.Drain(ring, _start, EventQueue.Capacity - chain->QueuedEvents);
            for (int i = 0; i < n; i++)
            {
                SynthEvent e = core.drain[i].e;
                core.Arrive(e.time, chain->Frame);
                chain->Enqueue(e);
            }
        }

        /// <summary>
        /// The core's two scratch channels through the chain, in place: at most
        /// <see cref="SynthRealtimeCore.ScratchFrames"/>. A sound the chain does not touch comes out as it
        /// went in, even above full scale; any other passes the safety stage. True when it was touched.
        /// </summary>
        public bool Run(int n)
        {
            float* left = core.scratch;
            float* right = core.scratchRight;
            chain->Process(left, right, n);
            bool touched = chain->Touched;
            for (int i = 0; i < n; i++)
            {
                if (touched)
                {
                    left[i] = core.Safe(left[i], ref _nonFinite);
                    right[i] = core.Safe(right[i], ref _nonFinite);
                }
                _peakLeft = math.max(_peakLeft, math.abs(left[i]));
                _peakRight = math.max(_peakRight, math.abs(right[i]));
                if (core.capture != null) core.capture->WriteFrame(left[i], right[i]);
                if (core.monitor != null) core.monitor->WriteSample(0.5f * (left[i] + right[i]));
            }
            return touched;
        }

        /// <summary>The band meter hears what is in the left scratch channel: the mid of what was given out.</summary>
        public void Meter(int n)
        {
            if (core.bandsOn && core.meter != null) core.meter->Process(core.scratch, n);
        }

        /// <summary>Ends a block: the monitor, the capture and the report.</summary>
        public void End(int frames)
        {
            if (_nonFinite)
            {
                chain->Clear();
                core.resets++;
            }
            core.WriteBlockRecord(_engineFrame, _dspTime, frames, 0, _start, ProfilerUnsafeUtility.Timestamp);
            long block = core.blocks++;
            if (core.monitor == null) return;
            core.WriteBands();
            core.monitor->EndBlock(_peakLeft, _peakRight, core.clamped);
            core.monitor->WriteReport(new SynthReport
            {
                blockCounter = block,
                engineFrame = _engineFrame,
                dspTime = _dspTime,
                frames = frames,
                eventsDropped = chain->EventsDropped,
                eventsLate = core.late,
                peak = math.max(_peakLeft, _peakRight),
                clampedSamples = core.clamped,
                nonFiniteResets = core.resets,
                limitedFrames = chain->LimitedFrames,
            });
        }
    }

    /// <summary>The control part of a chain of effects, whoever hands it sound: it owns the chain and what the core allocates.</summary>
    internal unsafe struct EffectControlCore
    {
        internal fixed float initial[EffectChainParameters.Count];
        internal SynthControlCore core;

        EffectChain* _chain;

        public void Configure(ref EffectRealtimeCore realtime, in AudioFormat format)
        {
            if (core.BeginConfigure(format, _chain != null))
            {
                EffectChain.Destroy(_chain);
                _chain = EffectChain.Create(format.sampleRate);
                // In order: a slot's module comes before what it is set to.
                for (int p = 0; p < EffectChainParameters.Count; p++) _chain->Set(p, initial[p]);
            }
            core.EndConfigure(format, ref realtime.core);
            realtime.chain = _chain;
        }

        public void Update() => core.TakeReport();

        public Response OnMessage(ControlContext context, Pipe pipe, Message message)
        {
            if (message.Is<SynthQuery>()) core.TakeReport();
            return core.OnMessage(context, pipe, message);
        }

        public void Dispose(ref EffectRealtimeCore realtime)
        {
            realtime.chain = null;
            core.Dispose(ref realtime.core);
            EffectChain.Destroy(_chain);
            _chain = null;
        }
    }
}
