using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Channels
{
    /// <summary>One stream of a <see cref="ChannelSequencer"/>: when it begins, how long it lives, its values.</summary>
    [Serializable]
    public class SequencerStep
    {
        [Tooltip("Seconds from the start of the sequence (or of each loop).")]
        [Min(0)] public float start;

        [Tooltip("Seconds from the begin to the end.")]
        [Min(0)] public float length = 1f;

        [Tooltip("The stream's row of floats, in the order of the schema's fields (a Vector3 takes three).")]
        public float[] values = Array.Empty<float>();

        public SequencerStep() { }

        public SequencerStep(float start, float length, params float[] values)
        {
            this.start = start;
            this.length = length;
            this.values = values ?? Array.Empty<float>();
        }
    }

    /// <summary>
    /// A source that plays an authored list of streams, once or in a loop (Design §10.4, plan
    /// §5.5). Each begin and end is issued with the exact offset of its time within the frame, so
    /// the events do not depend on the frame rate. Disabling it ends its streams with
    /// <see cref="StreamEndReason.SourceLost"/>. It plays in Play Mode from <c>Update</c>; a test
    /// calls <see cref="Play"/> and <see cref="Tick"/> itself.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/Channels/Channel Sequencer")]
    public sealed class ChannelSequencer : ChannelSource
    {
        public ChannelSequencer() : base("channel") { }

        private struct Running
        {
            public StreamId Id;
            public double EndTime;
        }

        [SerializeField] private List<SequencerStep> steps = new();

        [Tooltip("Seconds after which the sequence starts again; 0 plays it once.")]
        [Min(0)] [SerializeField] private float loopLength;

        [SerializeField] private bool playOnEnable = true;

        [NonSerialized] private bool _playing;
        [NonSerialized] private bool _startPending;
        [NonSerialized] private double _startTime;
        [NonSerialized] private int[] _nextOccurrence = Array.Empty<int>();
        private Running[] _running = new Running[16];
        [NonSerialized] private int _runningCount;

        public IReadOnlyList<SequencerStep> Steps => steps;
        public float LoopLength => loopLength;
        public bool IsPlaying => _playing;
        public double StartTime => _startTime;
        public override string Status => _playing ? $"Playing; {_runningCount} streams live." : "Stopped.";

        /// <summary>Sets the sequence; for builders and tests. It has no reference to anything.</summary>
        public void Configure(string channel, IEnumerable<SequencerStep> sequence, float loop = 0f, bool play = true)
        {
            Stop(StreamEndReason.Released);
            SetChannel(channel);
            steps = new List<SequencerStep>(sequence ?? Array.Empty<SequencerStep>());
            loopLength = loop;
            playOnEnable = play;
        }

        /// <summary>Starts the sequence at the channel's current time (or at its first <see cref="Tick"/> if not yet bound).</summary>
        public void Play()
        {
            Stop(StreamEndReason.Released);
            _playing = true;
            if (Bind())
                _startTime = Channel.Now;
            else
                _startPending = true;
            if (_nextOccurrence.Length != steps.Count)
                _nextOccurrence = new int[steps.Count];
            Array.Clear(_nextOccurrence, 0, _nextOccurrence.Length);
        }

        /// <summary>Stops and ends the streams it began.</summary>
        public void Stop(StreamEndReason reason = StreamEndReason.Released)
        {
            Writer.EndAll(reason);
            _runningCount = 0;
            _playing = false;
            _startPending = false;
        }

        /// <summary>Issues every begin and end due by the channel's current time. Called from <c>Update</c> in Play Mode.</summary>
        public void Tick()
        {
            if (!Bind() || !_playing)
                return;
            ControlChannel channel = Channel;
            double now = channel.Now;
            if (_startPending)
            {
                _startTime = now;
                _startPending = false;
            }
            if (_nextOccurrence.Length != steps.Count)
                Array.Resize(ref _nextOccurrence, steps.Count);

            ChannelSchema schema = channel.Schema;
            bool finished = true;
            for (int i = 0; i < steps.Count; i++)
            {
                SequencerStep step = steps[i];
                if (step == null) continue;
                while (true)
                {
                    int occurrence = _nextOccurrence[i];
                    if (loopLength <= 0f && occurrence > 0)
                        break;
                    double begin = _startTime + step.start + (loopLength > 0f ? occurrence * (double)loopLength : 0.0);
                    if (begin > now)
                    {
                        finished = false;
                        break;
                    }
                    _nextOccurrence[i] = occurrence + 1;
                    StreamId id = Writer.Begin(begin - now);
                    ReadOnlySpan<float> row = step.values;
                    foreach (ChannelField field in schema.Fields)
                    {
                        if (field.Offset >= row.Length) break;
                        Writer.Set(id, field.Handle, row.Slice(field.Offset, Math.Min(field.Width, row.Length - field.Offset)));
                    }
                    AddRunning(id, begin + step.length);
                }
                if (loopLength > 0f) finished = false;
            }

            for (int i = 0; i < _runningCount;)
            {
                if (_running[i].EndTime <= now)
                {
                    Writer.End(_running[i].Id, StreamEndReason.Released, _running[i].EndTime - now);
                    _running[i] = _running[--_runningCount];
                }
                else
                {
                    i++;
                }
            }

            if (finished && _runningCount == 0)
                _playing = false;
        }

        private void AddRunning(StreamId id, double endTime)
        {
            if (_runningCount == _running.Length)
                Array.Resize(ref _running, _running.Length * 2);
            _running[_runningCount++] = new Running { Id = id, EndTime = endTime };
        }

        // On a new channel the sequence goes on.
        protected override void OnStreamsReleased(StreamEndReason reason) => _runningCount = 0;

        private void OnEnable()
        {
            if (playOnEnable)
                Play();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            Stop(StreamEndReason.SourceLost);
        }

        private void Update()
        {
            if (Application.isPlaying)
                Tick();
        }
    }
}
