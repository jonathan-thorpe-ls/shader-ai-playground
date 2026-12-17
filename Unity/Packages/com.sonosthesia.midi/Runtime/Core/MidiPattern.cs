using System;
using System.Collections.Generic;

namespace Sonosthesia.Midi
{
    /// <summary>One step of a pattern: MIDI 1.0 bytes, running status allowed, at a time in seconds from the start of the pattern.</summary>
    [Serializable]
    public class MidiPatternStep
    {
        public float time;
        public byte[] bytes = Array.Empty<byte>();

        public MidiPatternStep() { }

        public MidiPatternStep(float time, params byte[] bytes)
        {
            this.time = time;
            this.bytes = bytes ?? Array.Empty<byte>();
        }
    }

    /// <summary>
    /// Writes the steps of a pattern in musical terms: notes with a length, bends, pressure,
    /// controllers, MPE expression on a channel. Channels are 0 to 15, values 0 to 1 and bends
    /// in semitones over a stated range. For builders and tests; allocates.
    /// </summary>
    public sealed class MidiPattern
    {
        private readonly List<MidiPatternStep> _steps = new();

        public IReadOnlyList<MidiPatternStep> Steps => _steps;

        /// <summary>The steps sorted by time, stable.</summary>
        public List<MidiPatternStep> ToList()
        {
            List<MidiPatternStep> sorted = new(_steps);
            SortByTime(sorted);
            return sorted;
        }

        public MidiPattern Bytes(float time, params byte[] bytes)
        {
            _steps.Add(new MidiPatternStep(time, bytes));
            return this;
        }

        public MidiPattern Message(float time, MidiMessage message)
        {
            Span<byte> buffer = stackalloc byte[MidiBytes.MaximumLength];
            int length = MidiBytes.Write(message, buffer);
            if (length > 0) _steps.Add(new MidiPatternStep(time, buffer.Slice(0, length).ToArray()));
            return this;
        }

        /// <summary>A note-on at <paramref name="time"/> and its note-off <paramref name="length"/> seconds later.</summary>
        public MidiPattern Note(float time, float length, int channel, int key, float velocity = 0.8f, float releaseVelocity = 0.5f)
        {
            Message(time, MidiMessage.NoteOn(channel, key, Math.Clamp((int)Math.Round(velocity * 127f), 1, 127)));
            return Message(time + length, MidiMessage.NoteOff(channel, key, MidiValues.UnitToSevenBit(releaseVelocity)));
        }

        public MidiPattern Bend(float time, int channel, float semitones, float range = 2f) =>
            Message(time, MidiMessage.PitchBendMessage(channel, MidiValues.UnitToBend(semitones / range)));

        /// <summary>A bend that moves from one value to another in <paramref name="steps"/> messages.</summary>
        public MidiPattern BendRamp(float start, float length, int channel, float from, float to, float range = 2f, int steps = 16)
        {
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                Bend(start + t * length, channel, from + (to - from) * t, range);
            }
            return this;
        }

        public MidiPattern Pressure(float time, int channel, float pressure) =>
            Message(time, MidiMessage.ChannelPressureMessage(channel, MidiValues.UnitToSevenBit(pressure)));

        public MidiPattern PressureRamp(float start, float length, int channel, float from, float to, int steps = 16)
        {
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                Pressure(start + t * length, channel, from + (to - from) * t);
            }
            return this;
        }

        public MidiPattern PolyPressure(float time, int channel, int key, float pressure) =>
            Message(time, MidiMessage.PolyPressure(channel, key, MidiValues.UnitToSevenBit(pressure)));

        public MidiPattern Control(float time, int channel, int controller, int value) =>
            Message(time, MidiMessage.ControlChange(channel, controller, value));

        public MidiPattern Slide(float time, int channel, float slide) =>
            Control(time, channel, 74, MidiValues.UnitToSevenBit(slide));

        public MidiPattern SlideRamp(float start, float length, int channel, float from, float to, int steps = 16)
        {
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                Slide(start + t * length, channel, from + (to - from) * t);
            }
            return this;
        }

        public MidiPattern ControlRamp(float start, float length, int channel, int controller, int from, int to, int steps = 16)
        {
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                Control(start + t * length, channel, controller, (int)Math.Round(from + (to - from) * t));
            }
            return this;
        }

        /// <summary>The MPE configuration message on a master channel (0 or 15): <paramref name="members"/> member channels.</summary>
        public MidiPattern MpeConfiguration(float time, int masterChannel, int members)
        {
            Control(time, masterChannel, 101, 0);
            Control(time, masterChannel, 100, 6);
            Control(time, masterChannel, 6, members);
            Control(time, masterChannel, 101, 127);
            return Control(time, masterChannel, 100, 127);
        }

        /// <summary>
        /// An MPE note on a member channel: its bend, slide and pressure first, then the note-on;
        /// while it lasts the bend glides to <paramref name="bendTo"/>, the pressure swells and
        /// falls, the slide moves to <paramref name="slideTo"/>; then the note-off.
        /// </summary>
        public MidiPattern MpeNote(float time, float length, int channel, int key, float velocity,
            float bendTo = 0f, float pressurePeak = 0.8f, float slideFrom = 0.2f, float slideTo = 0.8f,
            float bendRange = 48f, int steps = 12)
        {
            Bend(time, channel, 0f, bendRange);
            Slide(time, channel, slideFrom);
            Pressure(time, channel, 0f);
            Note(time, length, channel, key, velocity);
            float inner = length * 0.9f;
            BendRamp(time + length * 0.05f, inner * 0.9f, channel, 0f, bendTo, bendRange, steps);
            PressureRamp(time + length * 0.05f, inner * 0.45f, channel, 0f, pressurePeak, steps / 2);
            PressureRamp(time + length * 0.05f + inner * 0.5f, inner * 0.45f, channel, pressurePeak, 0.1f, steps / 2);
            return SlideRamp(time + length * 0.05f, inner * 0.9f, channel, slideFrom, slideTo, steps);
        }

        private static void SortByTime(List<MidiPatternStep> steps)
        {
            // Insertion sort: stable, and patterns are short.
            for (int i = 1; i < steps.Count; i++)
            {
                MidiPatternStep step = steps[i];
                int j = i - 1;
                while (j >= 0 && steps[j].time > step.time)
                {
                    steps[j + 1] = steps[j];
                    j--;
                }
                steps[j + 1] = step;
            }
        }
    }
}
