using System;
using UnityEngine;

namespace Sonosthesia.Midi
{
    /// <summary>
    /// An input in a scene for any <see cref="IMidiInput"/> given in code: a scripted input in a
    /// test, a feed of the Link hub. With none, it gives nothing.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/MIDI/MIDI Input Host")]
    public sealed class MidiInputHost : MidiInputComponent
    {
        private readonly StopwatchMidiClock _fallbackClock = new();

        public IMidiInput Source { get; set; }

        public override string InputName => Source?.Name ?? name;
        public override IMidiClock Clock => Source?.Clock ?? _fallbackClock;
        public override bool IsAvailable => base.IsAvailable && Source != null;

        protected override int ReadNew(Span<TimedMidiMessage> destination) => Source?.Read(destination) ?? 0;
        protected override long SourceInterruptions => Source?.Interruptions ?? 0;
    }
}
