using UnityEngine;

namespace Sonosthesia.Midi
{

    /// <summary>An output in a scene for any <see cref="IMidiOutput"/> given in code: a recording output in a test, a feed of the Link hub.</summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/MIDI/MIDI Output Host")]
    public sealed class MidiOutputHost : MidiOutputComponent
    {
        private readonly StopwatchMidiClock _fallbackClock = new();

        public IMidiOutput Target { get; set; }

        public override string OutputName => Target?.Name ?? name;
        public override IMidiClock Clock => Target?.Clock ?? _fallbackClock;
        public override void Send(in TimedMidiMessage message) => Target?.Send(message);
        public override void Silence() => Target?.Silence();
    }
}
