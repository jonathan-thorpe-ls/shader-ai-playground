using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Midi
{
    /// <summary>
    /// An input that plays an authored pattern of MIDI bytes, once or in a loop (Phase 1 §5.6):
    /// what a demo scene plays when no port is chosen. Each message carries the exact time of its
    /// step, so what is played does not depend on the frame rate. Starting and stopping count as
    /// interruptions, so a decoder ends the notes of a pattern that stopped. Steps should fall
    /// within the loop. Parses its bytes when it starts; allocates nothing while it plays.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/MIDI/MIDI Pattern Input")]
    public sealed class MidiPatternInput : MidiInputComponent, IMidiMessageSink
    {
        [SerializeField] private string patternName = "Pattern";
        [SerializeField] private List<MidiPatternStep> steps = new();

        [Tooltip("Seconds after which the pattern starts again; 0 plays it once.")]
        [Min(0)] [SerializeField] private float loopLength;

        [SerializeField] private bool playOnEnable = true;

        private IMidiClock _clock = new StopwatchMidiClock();
        private readonly MidiByteParser _parser = new();
        private MidiMessage[] _messages = Array.Empty<MidiMessage>();
        private long[] _times = Array.Empty<long>();
        private int _messageCount;
        private float _parsingTime;
        private bool _playing;
        private long _start;
        private int _cursor;
        private long _loop;
        private long _interruptions;

        public override string InputName => patternName;
        public override IMidiClock Clock => _clock;
        public override bool IsAvailable => base.IsAvailable && _messageCount > 0;
        protected override long SourceInterruptions => _interruptions;

        public IReadOnlyList<MidiPatternStep> Steps => steps;
        public float LoopLength => loopLength;
        public bool IsPlaying => _playing;
        public int MessageCount => _messageCount;
        /// <summary>Loops completed since the start.</summary>
        public long Loops => _loop;

        /// <summary>Sets the pattern; for builders and tests.</summary>
        public void Configure(string name, IEnumerable<MidiPatternStep> pattern, float loop, bool play = true)
        {
            Stop();
            patternName = name;
            steps = new List<MidiPatternStep>(pattern ?? Array.Empty<MidiPatternStep>());
            loopLength = loop;
            playOnEnable = play;
            Parse();
        }

        /// <summary>Plays against another clock; tests give a manual one. Restarts the pattern if it was playing.</summary>
        public void UseClock(IMidiClock clock)
        {
            _clock = clock ?? new StopwatchMidiClock();
            if (_playing) Play();
        }

        public void Play()
        {
            if (_messages.Length == 0 || _messageCount == 0) Parse();
            _interruptions++;
            _playing = true;
            _start = _clock.Now;
            _cursor = 0;
            _loop = 0;
        }

        public void Stop()
        {
            if (!_playing) return;
            _playing = false;
            _interruptions++;
        }

        protected override int ReadNew(Span<TimedMidiMessage> destination)
        {
            if (!_playing || _messageCount == 0) return 0;
            long now = _clock.Now;
            long loop = loopLength > 0f ? MidiTime.FromSeconds(loopLength) : 0;
            int written = 0;
            while (written < destination.Length)
            {
                if (_cursor == _messageCount)
                {
                    if (loop <= 0)
                    {
                        _playing = false;
                        break;
                    }
                    _cursor = 0;
                    _loop++;
                }
                long time = _start + _loop * loop + _times[_cursor];
                if (time > now) break;
                destination[written++] = new TimedMidiMessage(time, _messages[_cursor]);
                _cursor++;
            }
            return written;
        }

        private void Parse()
        {
            int capacity = 0;
            foreach (MidiPatternStep step in steps)
                capacity += step?.bytes?.Length ?? 0;
            if (_messages.Length < capacity)
            {
                _messages = new MidiMessage[capacity];
                _times = new long[capacity];
            }
            _messageCount = 0;
            _parser.Reset();
            foreach (MidiPatternStep step in StableSorted(steps))
            {
                _parsingTime = Mathf.Max(0f, step.time);
                _parser.Parse(step.bytes, this);
            }
        }

        private static List<MidiPatternStep> StableSorted(List<MidiPatternStep> source)
        {
            List<MidiPatternStep> sorted = new();
            foreach (MidiPatternStep step in source)
                if (step != null && step.bytes != null)
                    sorted.Add(step);
            for (int i = 1; i < sorted.Count; i++)
            {
                MidiPatternStep step = sorted[i];
                int j = i - 1;
                while (j >= 0 && sorted[j].time > step.time)
                {
                    sorted[j + 1] = sorted[j];
                    j--;
                }
                sorted[j + 1] = step;
            }
            return sorted;
        }

        void IMidiMessageSink.Write(in MidiMessage message)
        {
            if (_messageCount == _messages.Length) return;
            _messages[_messageCount] = message;
            _times[_messageCount] = MidiTime.FromSeconds(_parsingTime);
            _messageCount++;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            Parse();
            if (playOnEnable && Application.isPlaying)
                Play();
        }

        protected override void OnDisable()
        {
            Stop();
            base.OnDisable();
        }
    }
}
