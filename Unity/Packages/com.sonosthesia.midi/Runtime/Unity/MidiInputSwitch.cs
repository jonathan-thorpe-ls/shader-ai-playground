using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Midi
{
    /// <summary>
    /// Gives the messages of the first of its inputs that is available (Phase 1 §5.6): a local
    /// port when one is chosen and open, else a pattern. Every input is gathered each frame, so
    /// one that is not chosen does not pile up old messages. A change of the input chosen, or an
    /// interruption of the chosen one, counts as an interruption.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/MIDI/MIDI Input Switch")]
    public sealed class MidiInputSwitch : MidiInputComponent
    {
        [Tooltip("The inputs in order of preference: the first available is used.")]
        [SerializeField] private List<MidiInputComponent> inputs = new();

        private readonly StopwatchMidiClock _fallbackClock = new();
        private MidiInputComponent _chosen;
        private long _chosenInterruptions;
        private long _interruptions;
        private int _copied;

        public IReadOnlyList<MidiInputComponent> Inputs => inputs;

        /// <summary>The input this frame uses, or null.</summary>
        public MidiInputComponent Chosen
        {
            get
            {
                EnsureGathered();
                return _chosen;
            }
        }

        public override string InputName => _chosen != null ? _chosen.InputName : name;
        public override IMidiClock Clock => _chosen != null ? _chosen.Clock : _fallbackClock;
        protected override long SourceInterruptions => _interruptions;

        public override bool IsAvailable
        {
            get
            {
                if (!base.IsAvailable) return false;
                foreach (MidiInputComponent input in inputs)
                    if (input != null && input != this && input.IsAvailable)
                        return true;
                return false;
            }
        }

        public void Configure(params MidiInputComponent[] preference)
        {
            inputs = new List<MidiInputComponent>(preference ?? Array.Empty<MidiInputComponent>());
            inputs.RemoveAll(input => input == this);
        }

        protected override void OnGatherBegin()
        {
            MidiInputComponent chosen = null;
            foreach (MidiInputComponent input in inputs)
            {
                if (input == null || input == this) continue;
                input.EnsureGathered();
                if (chosen == null && input.IsAvailable)
                    chosen = input;
            }
            if (chosen != _chosen)
            {
                _chosen = chosen;
                _interruptions++;
                _chosenInterruptions = chosen != null ? chosen.Interruptions : 0;
            }
            else if (chosen != null && chosen.Interruptions != _chosenInterruptions)
            {
                _chosenInterruptions = chosen.Interruptions;
                _interruptions++;
            }
            _copied = 0;
        }

        protected override int ReadNew(Span<TimedMidiMessage> destination)
        {
            if (_chosen == null) return 0;
            ReadOnlySpan<TimedMidiMessage> messages = _chosen.Messages;
            int count = Math.Min(destination.Length, messages.Length - _copied);
            if (count <= 0) return 0;
            messages.Slice(_copied, count).CopyTo(destination);
            _copied += count;
            return count;
        }
    }
}
