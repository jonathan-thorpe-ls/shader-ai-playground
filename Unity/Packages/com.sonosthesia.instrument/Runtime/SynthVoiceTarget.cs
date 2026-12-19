using System;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;

namespace Sonosthesia.Instrument
{
    /// <summary>
    /// Plays gesture notes on a note instrument of the sound engine (Design §8, §9). A begin or an
    /// end is sent at <c>FrameAfter(its time − the previous step's time)</c>: a strike found in a
    /// physics step is heard one frame and the engine's lead later, and the spacing of strikes
    /// within a frame is kept in samples, as the sound section's physics scenes send theirs.
    /// The synth's published voice events tell it which voices the synth stole or ended.
    /// Allocates nothing per note once made.
    /// </summary>
    public sealed class SynthVoiceTarget : IGestureVoiceTarget
    {
        private const int EventBuffer = 64;

        private readonly NoteSynthGeneratorBase _synth;
        private readonly VoiceEvent[] _events = new VoiceEvent[EventBuffer];
        private readonly int[] _lost = new int[EventBuffer];
        private int _lostCount;
        private long _cursor = -1;
        private double _previous;
        private double _step;

        public SynthVoiceTarget(NoteSynthGeneratorBase synth) => _synth = synth;

        public NoteSynthGeneratorBase Synth => _synth;

        /// <summary>How changing values are streamed: ramped (one frame late) or predicted (Sound Design §10.25).</summary>
        public StreamMode Mode { get; set; } = StreamMode.Ramp;

        /// <summary>Begins and ends sent, and those that found no audio instance (not sent).</summary>
        public long Sent { get; private set; }
        public long NotSent { get; private set; }

        /// <summary>The offset (seconds) the last begin or end was sent at, after the previous step's time; for measurements.</summary>
        public double LastOffset { get; private set; }

        /// <summary>The engine frame the last begin or end was sent for; for measurements.</summary>
        public long LastFrame { get; private set; } = -1;

        public bool IsReady => _synth != null && _synth.isActiveAndEnabled && _synth.StreamFrame >= 0;

        public void BeginStep(double previousStepTime, double stepTime)
        {
            _previous = previousStepTime;
            _step = stepTime;
            ReadLost();
        }

        private long FrameOf(double time)
        {
            LastOffset = time - _previous;
            LastFrame = _synth != null ? _synth.FrameAfter(LastOffset) : -1;
            return LastFrame;
        }

        public int NoteOn(double time, float pitch, float velocity, ReadOnlySpan<VoiceOffset> shape)
        {
            long frame = FrameOf(time);
            if (frame < 0)
            {
                NotSent++;
                return -1;
            }
            int id = _synth.NoteOnAt(pitch, velocity, frame, shape);
            if (id < 0) NotSent++;
            else Sent++;
            return id;
        }

        public void Stream(int voice, int destination, float value) =>
            _synth.StreamVoiceParameter(voice, destination, value, Mode);

        public void NoteOff(double time, int voice, ReadOnlySpan<VoiceOffset> release)
        {
            long frame = FrameOf(time);
            if (frame < 0)
            {
                // No instance: the note is only forgotten.
                _synth.NoteOff(voice);
                NotSent++;
                return;
            }
            _synth.NoteOffAt(voice, frame, release);
            Sent++;
        }

        public bool TryTakeLost(out int voice)
        {
            if (_lostCount == 0)
            {
                voice = -1;
                return false;
            }
            voice = _lost[--_lostCount];
            return true;
        }

        private void ReadLost()
        {
            if (_synth == null) return;
            if (_cursor < 0)
            {
                // Start from what is written now: the history before this target is not its own.
                long written = _synth.VoiceEventsWritten;
                if (written < 0) return;
                _cursor = written;
            }
            int read;
            do
            {
                read = _synth.ReadVoiceEvents(ref _cursor, _events, out _, out _);
                for (int i = 0; i < read; i++)
                {
                    VoiceEventKind kind = _events[i].kind;
                    if ((kind == VoiceEventKind.Stolen || kind == VoiceEventKind.Ended) && _lostCount < _lost.Length)
                        _lost[_lostCount++] = _events[i].voiceId;
                }
            } while (read == _events.Length);
        }
    }
}
