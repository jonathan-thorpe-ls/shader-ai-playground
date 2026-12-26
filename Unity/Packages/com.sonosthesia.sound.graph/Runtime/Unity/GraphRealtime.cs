// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M6 and M7), on the pattern of SemiModularSynthGenerator.cs and EffectHostCore.cs.

using System;
using System.Runtime.InteropServices;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using Unity.Mathematics;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Audio;
using static UnityEngine.Audio.ProcessorInstance;

namespace Sonosthesia.Sound.Graph.Unity
{
    /// <summary>The audio thread's part of a host that runs a graph, as a source or as an effect: it takes the events and tells of the block.</summary>
    unsafe struct GraphRealtimeCore
    {
        internal GraphPlayer* player;
        internal SynthRealtimeCore core;

        long _engineFrame, _start;
        internal float peakLeft, peakRight;
        internal bool nonFinite;

        public bool Ready => player != null && core.Ready;

        void Take(in SynthEvent e)
        {
            core.Arrive(e.time, player->Frame);
            player->Enqueue(e);
        }

        public void Update(UpdatedDataContext context, Pipe pipe)
        {
            foreach (var element in pipe.GetAvailableData(context))
            {
                if (element.TryGetData(out SynthEvent e))
                {
                    if (player != null) Take(e);
                }
                else if (element.TryGetData(out SynthStamp s)) core.Stamp(s.ticks);
                else if (element.TryGetData(out SynthBandRequest b)) core.BandRequest(b.on);
            }
        }

        public void Begin(long start)
        {
            _start = start;
            if (core.Direct)
            {
                core.Publish(player->Frame, start);
                Drain(SynthDirectLink.MainRing);
                Drain(SynthDirectLink.ThreadRing);
            }
            _engineFrame = player->Frame;
            peakLeft = peakRight = 0f;
            nonFinite = false;
        }

        void Drain(int ring)
        {
            int n = core.Drain(ring, _start, EventQueue.Capacity - player->QueuedEvents);
            for (int i = 0; i < n; i++) Take(core.drain[i].e);
        }

        public SynthReport End(ulong dspTime, int frames)
        {
            if (nonFinite)
            {
                player->Reset();
                core.resets++;
            }
            int voices = player->ActiveVoices;
            if (core.monitor != null)
            {
                core.WriteBands();
                VoiceState* notes = stackalloc VoiceState[EngineLimits.SlotCount];
                for (int v = 0; v < EngineLimits.SlotCount; v++) notes[v] = player->TakeVoiceState(v);
                core.monitor->WriteSlots(notes, player->Frame);
                core.monitor->EndBlock(peakLeft, peakRight, core.clamped);
                core.monitor->TakeEvents(player->VoiceEvents, player->Frame);
            }
            else player->ConsumeVoiceEvents(player->SortReadyVoiceEvents());
            core.WriteBlockRecord(_engineFrame, dspTime, frames, voices, _start, ProfilerUnsafeUtility.Timestamp);
            return new SynthReport
            {
                blockCounter = core.blocks++,
                engineFrame = _engineFrame,
                dspTime = dspTime,
                frames = frames,
                voicesActive = voices,
                eventsDropped = player->EventsDropped,
                eventsLate = core.late,
                peak = math.max(peakLeft, peakRight),
                clampedSamples = core.clamped,
                nonFiniteResets = core.resets,
                limitedFrames = player->LimitedFrames,
                voiceEventsUnmatched = player->VoiceEventsUnmatched,
                voiceEventsDropped = player->VoiceEventsDropped
            };
        }
    }

    /// <summary>The control part's: it makes the player when the format is known, and lets go of it at the end. Main thread.</summary>
    struct GraphControlCore
    {
        internal SynthControlCore core;
        /// <summary>The <see cref="GraphInstance"/>, since this struct can hold no reference.</summary>
        internal GCHandle instance;

        GraphInstance Instance => (GraphInstance)instance.Target;

        public static GraphControlCore Create(SynthControlCore core, GraphInstance instance) => new GraphControlCore { core = core, instance = GCHandle.Alloc(instance) };

        public unsafe void Configure(ref GraphRealtimeCore realtime, in AudioFormat format)
        {
            GraphInstance i = Instance;
            if (core.BeginConfigure(format, i.Player != null)) i.Configure(format.sampleRate);
            core.EndConfigure(format, ref realtime.core);
            realtime.player = i.Player;
        }

        public unsafe void Dispose(ref GraphRealtimeCore realtime)
        {
            realtime.player = null;
            core.Dispose(ref realtime.core);
            if (!instance.IsAllocated) return;
            Instance.Dispose();
            instance.Free();
        }
    }
}
