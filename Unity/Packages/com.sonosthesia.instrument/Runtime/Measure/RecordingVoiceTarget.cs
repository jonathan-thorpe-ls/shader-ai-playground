using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Instrument
{
    /// <summary>
    /// A stand-in for the wavetable instrument (plan §5.6): it records the events
    /// a <see cref="VoicePlayer"/> would send, as the sound engine's events at exact frames, so
    /// that a test can check them and render them offline (<see cref="GestureRender"/>). A begin
    /// or an end is placed at the sample of its time (time × rate, plus a constant lead); a
    /// changing value at the sample of its step, ramped or predicted as the host does
    /// (<see cref="SynthStreams"/>). Offsets are clamped to the wavetable instrument's limits.
    /// </summary>
    public sealed class RecordingVoiceTarget : IVoiceTarget
    {
        /// <summary>A note as it was played.</summary>
        public sealed class Note
        {
            public int Id;
            public float Pitch, Velocity;
            public long Start = -1, End = -1;
            public double BeginTime, EndTime = double.NaN;
            public readonly Dictionary<int, float> Shape = new();
            public readonly Dictionary<int, float> Release = new();
            /// <summary>The values streamed, per destination, in order.</summary>
            public readonly Dictionary<int, List<float>> Streamed = new();
        }

        private readonly SynthStreams _streams = new(WavetableParameters.DestinationCount - 1, WavetableParameters.Count);
        private readonly Queue<int> _lost = new();
        private int _nextId;
        private long _stepFrame;

        public RecordingVoiceTarget(int sampleRate = 48000, long leadFrames = 0)
        {
            SampleRate = sampleRate;
            LeadFrames = leadFrames;
        }

        public int SampleRate { get; }
        public long LeadFrames { get; }
        public StreamMode Mode { get; set; } = StreamMode.Ramp;

        /// <summary>The engine's events, in the order sent.</summary>
        public List<SynthEvent> Events { get; } = new();

        /// <summary>Every note, by identifier, in the order played.</summary>
        public List<Note> Notes { get; } = new();

        public bool IsReady => true;

        /// <summary>The frame of a time on the hub's clock.</summary>
        public long FrameOf(double time) => (long)Math.Round(time * SampleRate) + LeadFrames;

        public void BeginStep(double previousStepTime, double stepTime) => _stepFrame = FrameOf(stepTime);

        public int NoteOn(double time, float pitch, float velocity, ReadOnlySpan<VoiceOffset> shape)
        {
            int id = ++_nextId;
            long frame = FrameOf(time);
            Note note = new() { Id = id, Pitch = pitch, Velocity = velocity, Start = frame, BeginTime = time };
            Notes.Add(note);
            Events.Add(SynthEvent.NoteOn(frame, id, pitch, velocity));
            _streams.NoteStarted(id, frame);
            foreach (VoiceOffset offset in shape)
            {
                float value = Clamp(offset.destination, offset.value);
                note.Shape[offset.destination] = value;
                _streams.VoiceSet(id, offset.destination, value, frame);
                Events.Add(WavetableEvents.Voice(frame, id, (WavetableDestination)offset.destination, value, 0));
            }
            return id;
        }

        public void Stream(int voice, int destination, float value)
        {
            Note note = Find(voice);
            if (note == null) return;
            value = Clamp(destination, value);
            if (!note.Streamed.TryGetValue(destination, out List<float> list)) note.Streamed[destination] = list = new List<float>();
            list.Add(value);
            int ramp = _streams.VoiceStream(voice, destination, value, _stepFrame, SampleRate, Mode, out float send);
            Events.Add(WavetableEvents.Voice(_stepFrame, voice, (WavetableDestination)destination,
                Mode == StreamMode.Predict ? Clamp(destination, send) : value, ramp));
        }

        public void NoteOff(double time, int voice, ReadOnlySpan<VoiceOffset> release)
        {
            long frame = FrameOf(time);
            Note note = Find(voice);
            foreach (VoiceOffset offset in release)
            {
                float value = Clamp(offset.destination, offset.value);
                if (note != null) note.Release[offset.destination] = value;
                _streams.VoiceSet(voice, offset.destination, value, frame);
                Events.Add(WavetableEvents.Voice(frame, voice, (WavetableDestination)offset.destination, value, 0));
            }
            Events.Add(SynthEvent.NoteOff(frame, voice));
            _streams.NoteReleased(voice, frame);
            if (note != null)
            {
                note.End = frame;
                note.EndTime = time;
            }
        }

        /// <summary>Makes the next <see cref="TryTakeLost"/> report a voice, as if the instrument had stolen it.</summary>
        public void Lose(int voice) => _lost.Enqueue(voice);

        public bool TryTakeLost(out int voice)
        {
            if (_lost.Count > 0)
            {
                voice = _lost.Dequeue();
                return true;
            }
            voice = -1;
            return false;
        }

        public Note Find(int voice)
        {
            for (int i = Notes.Count - 1; i >= 0; i--)
                if (Notes[i].Id == voice)
                    return Notes[i];
            return null;
        }

        /// <summary>The notes as a phrase for the sound section's descriptors; a note not ended ends at <paramref name="frames"/>.</summary>
        public List<PhraseNote> Phrase(long frames)
        {
            List<PhraseNote> list = new(Notes.Count);
            foreach (Note n in Notes) list.Add(new PhraseNote(n.Id, n.Start, n.End >= 0 ? n.End : frames, n.Pitch, n.Velocity));
            return list;
        }

        private static float Clamp(int destination, float value)
        {
            if (destination <= 0 || destination >= WavetableParameters.DestinationCount) return value;
            WavetableModulation.OffsetLimits((WavetableDestination)destination, out float min, out float max);
            return Mathf.Clamp(value, min, max);
        }
    }
}
