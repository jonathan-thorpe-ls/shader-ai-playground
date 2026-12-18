// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan §5.4, M7 and M8).

using System;
using Sonosthesia.Sound.Engine;
using Unity.Mathematics;
using Unity.Profiling.LowLevel.Unsafe;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// Plays a <see cref="NoteSynthGeneratorBase"/> from one thread other than the main thread
    /// (the MIDI callback, phase 3 plan §5.4): events go straight to the generator's
    /// <see cref="SynthDirectLink.ThreadRing"/>, stamped by the shared clock at their arrival plus
    /// <see cref="LatencyFrames"/>. Created on the main thread by
    /// <see cref="SynthGeneratorBase.CreateThreadInput"/>; then used from one thread at a
    /// time. It calls no Unity API and allocates nothing per event. It holds a reference to the
    /// link, so the memory stays valid until <see cref="Dispose"/>, whatever happens to the
    /// generator; with no live instance, events are counted and dropped.
    /// </summary>
    public sealed unsafe class SynthThreadInput : IDisposable
    {
        SynthDirectLink* _link;
        long _lastFrame;
        int _lastGeneration;

        /// <summary>Frames added to the clock's frame at arrival. Set from the generator when created.</summary>
        public int LatencyFrames { get; set; }
        /// <summary>Frames after now an event is never scheduled before (the generator's <c>directMarginFrames</c>).</summary>
        public int MarginFrames { get; set; }

        internal SynthThreadInput(SynthDirectLink* link, int latencyFrames, int marginFrames)
        {
            _link = link;
            LatencyFrames = latencyFrames;
            MarginFrames = marginFrames;
        }

        /// <summary>
        /// The instance the last event sent was for (its link generation), read by the producing
        /// thread after a call; the generator keeps notes across a reset by it (M12).
        /// </summary>
        public int LastGeneration { get; private set; }

        /// <summary>Whether an instance is live to receive events.</summary>
        public bool IsLive => _link != null && _link->LiveGeneration != 0;

        /// <summary>The ring's counters (written, full, no instance; applied, stale).</summary>
        public SynthRingCounters Counters => _link != null ? _link->ReadCounters(SynthDirectLink.ThreadRing) : default;

        /// <summary>
        /// The frame an event arriving at <paramref name="arrivalTicks"/> (a Profiler timestamp; 0
        /// for now) is scheduled at, and the instance it is for. Never earlier than the previous
        /// one for the same instance. False without a live instance or before its first block.
        /// </summary>
        public bool TrySchedule(long arrivalTicks, out long frame, out int generation)
        {
            frame = 0;
            generation = 0;
            if (_link == null) return false;
            if (arrivalTicks == 0) arrivalTicks = ProfilerUnsafeUtility.Timestamp;
            if (!_link->TryFrameAt(arrivalTicks, out long at, out generation)) return false;
            at = SynthDirectLink.Lead(_link, at, LatencyFrames, MarginFrames);
            if (generation == _lastGeneration) at = math.max(at, _lastFrame);
            _lastGeneration = generation;
            _lastFrame = at;
            frame = at;
            return true;
        }

        bool Send(SynthEvent e, long arrivalTicks)
        {
            if (_link == null) return false;
            if (!TrySchedule(arrivalTicks, out long frame, out int generation))
            {
                // Before the first block of a live instance: as soon as possible.
                generation = _link->LiveGeneration;
                frame = 0;
            }
            e.time = frame;
            LastGeneration = generation;
            return _link->Write(SynthDirectLink.ThreadRing, e, generation, ProfilerUnsafeUtility.Timestamp);
        }

        /// <summary>A note-on with a new voice identifier (unique across threads); -1 when it was not sent.</summary>
        public int NoteOn(float pitch, float velocity, long arrivalTicks = 0)
        {
            if (_link == null) return -1;
            int id = _link->NextVoiceId();
            return Send(SynthEvent.NoteOn(0, id, pitch, velocity), arrivalTicks) ? id : -1;
        }

        public bool NoteOff(int voiceId, long arrivalTicks = 0) => Send(SynthEvent.NoteOff(0, voiceId), arrivalTicks);

        public bool AllNotesOff(long arrivalTicks = 0) => Send(SynthEvent.AllNotesOff(0), arrivalTicks);

        /// <summary>Sets a parameter's target, clamped. The generator's own copy of the target is not updated here: the caller hands that to the main thread.</summary>
        public bool SetParameter(SubtractiveParam parameter, float value, long arrivalTicks = 0) =>
            Send(SynthEvent.SetParameter(0, parameter, SubtractiveParameters.Spec(parameter).Clamp(value)), arrivalTicks);

        /// <summary>Sets a parameter of any instrument by its index; the value must already be clamped (<see cref="NoteSynthGeneratorBase.MapPerformance"/> does it). Phase 5, M10.</summary>
        public bool SetParameterIndex(int parameter, float value, long arrivalTicks = 0) =>
            Send(new SynthEvent { kind = SynthEventKind.SetParameter, parameter = parameter, value0 = value }, arrivalTicks);

        public bool SetNoteExpression(int voiceId, NoteExpression expression, float value, long arrivalTicks = 0) =>
            Send(SynthEvent.Expression(0, voiceId, expression, math.clamp(value, -1f, 1f)), arrivalTicks);

        /// <summary>Gives the thread ring back and drops the reference. Call after the producing thread has stopped.</summary>
        public void Dispose()
        {
            if (_link == null) return;
            _link->ReleaseThreadRing();
            SynthDirectLink.Release(_link);
            _link = null;
        }
    }
}
