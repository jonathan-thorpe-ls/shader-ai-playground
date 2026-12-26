using System;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;

namespace Sonosthesia.Sound.Channels
{
    /// <summary>
    /// Plays a channel's voices on the resonator. The velocity is a strike at the voice's begin.
    /// Where the voice also carries a pressure or a speed, it is a contact as long as it lasts. The
    /// resonator has four contacts and takes the oldest one for a fifth.
    /// </summary>
    public sealed class ResonatorVoiceTarget : IVoiceTarget
    {
        /// <summary>The voice of a strike without a contact: there is nothing to follow and nothing to end.</summary>
        public const int StrikeOnly = int.MaxValue;
        /// <summary>Where a voice that says no position strikes: off the middle, where half of the modes are still.</summary>
        public const float DefaultPosition = 0.3f;

        private readonly ResonatorGenerator _resonator;
        private readonly LostVoices _lost;
        private double _previous;

        public ResonatorVoiceTarget(ResonatorGenerator resonator)
        {
            _resonator = resonator;
            _lost = new LostVoices(resonator);
        }

        /// <summary>The number a contact's value has here, from 1.</summary>
        public static int DestinationOf(ContactParam parameter) => (int)parameter + 1;

        public bool IsReady => _resonator != null && _resonator.isActiveAndEnabled && _resonator.StreamFrame >= 0;

        public void BeginStep(double previousStepTime, double stepTime)
        {
            _previous = previousStepTime;
            _lost.Read();
        }

        public int NoteOn(double time, float pitch, float velocity, ReadOnlySpan<VoiceOffset> shape)
        {
            long frame = _resonator != null ? _resonator.FrameAfter(time - _previous) : -1;
            if (frame < 0) return -1;
            float position = DefaultPosition, pressure = 0f, speed = 0f;
            bool contact = false;
            for (int i = 0; i < shape.Length; i++)
            {
                float value = shape[i].value;
                switch ((ContactParam)(shape[i].destination - 1))
                {
                    case ContactParam.Position: position = value; break;
                    case ContactParam.Pressure: pressure = value; contact = true; break;
                    case ContactParam.Speed: speed = value; contact = true; break;
                }
            }
            if (velocity > 0f) _resonator.StrikeAt(position, velocity, frame);
            if (!contact) return StrikeOnly;
            int id = _resonator.ContactOnAt(position, pressure, frame);
            if (id >= 0) _resonator.SetContactAt(id, ContactParam.Speed, speed, frame, 0);
            return id;
        }

        public void Stream(int voice, int destination, float value)
        {
            if (voice != StrikeOnly) _resonator.StreamContact(voice, (ContactParam)(destination - 1), value);
        }

        public void NoteOff(double time, int voice, ReadOnlySpan<VoiceOffset> release)
        {
            if (voice == StrikeOnly || _resonator == null) return;
            long frame = _resonator.FrameAfter(time - _previous);
            if (frame < 0) _resonator.ContactOff(voice);
            else _resonator.ContactOffAt(voice, frame);
        }

        public bool TryTakeLost(out int voice) => _lost.TryTake(out voice);
    }
}
