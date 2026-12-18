using System;
using UnityEngine;

namespace Sonosthesia.Link
{
    /// <summary>
    /// Musical time from a time feed (Design §13.5): for the current frame, the beat, the bar,
    /// the position in the bar, the tempo and the signature, and the next segment already
    /// announced. Read once per frame, early, on the hub clock as the client knows it.
    /// Corrections (segments without the jump flag) are applied as they come, not eased.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(-900)]
    [AddComponentMenu("Sonosthesia/Link/Link Clock")]
    public sealed class LinkClock : MonoBehaviour
    {
        [Tooltip("The connection; the first above this object when empty.")]
        [SerializeField] private LinkConnection connection;

        [Tooltip("The time feed: live/time, time/midi-clock/<port>")]
        [SerializeField] private string feed = "live/time";

        private LinkTimeFeed _sink;
        private LinkConnection _connection;
        private long _lastBar = long.MinValue;
        private long _lastBeat = long.MinValue;

        public string Feed
        {
            get => feed;
            set
            {
                if (feed == value) return;
                feed = value;
                if (isActiveAndEnabled) Resubscribe();
            }
        }

        public LinkTimeFeed Sink => _sink;

        /// <summary>True when a segment is known.</summary>
        public bool HasTime { get; private set; }
        public bool IsCurrent => _sink != null && _sink.IsCurrent;
        public long HubTime { get; private set; }
        public LinkSegment Segment { get; private set; }
        public double Beat { get; private set; }
        public double Tempo => Segment.Tempo;
        public bool Playing => Segment.Playing;
        public int Numerator => Segment.Numerator;
        public int Denominator => Segment.Denominator;

        /// <summary>The bar, from 0, and the position in it in quarter notes.</summary>
        public long Bar { get; private set; }
        public double PositionInBar { get; private set; }

        /// <summary>The beat within the bar in the signature's units, from 0.</summary>
        public int BeatInBar { get; private set; }

        /// <summary>A segment announced for later, and when it starts on the hub clock.</summary>
        public bool HasNext { get; private set; }
        public LinkSegment Next { get; private set; }

        /// <summary>Raised in the frame a bar or a beat (in the signature's units) begins.</summary>
        public event Action<LinkClock> BarStarted;
        public event Action<LinkClock> BeatStarted;

        private void OnEnable() => Resubscribe();

        private void OnDisable()
        {
            _sink?.Dispose();
            _sink = null;
        }

        private void Resubscribe()
        {
            _sink?.Dispose();
            _sink = null;
            _connection = LinkConnection.Find(this, connection);
            if (_connection == null || string.IsNullOrEmpty(feed)) return;
            _sink = _connection.Client.SubscribeTime(feed);
        }

        private void Update() => Evaluate();

        /// <summary>Reads the time of now. Called each frame; Edit Mode tests call it.</summary>
        public void Evaluate()
        {
            if (_sink == null) return;
            Evaluate(_sink.Client.HubClock.Now);
        }

        /// <summary>Reads the time at a hub time.</summary>
        public void Evaluate(long hubTime)
        {
            HubTime = hubTime;
            if (_sink == null || !_sink.TryGetSegment(hubTime, out LinkSegment s))
            {
                HasTime = false;
                return;
            }
            HasTime = true;
            Segment = s;
            Beat = s.BeatAt(hubTime);
            Bar = s.BarAt(Beat);
            PositionInBar = s.PositionInBar(Beat);
            double unit = s.Denominator == 0 ? 1.0 : 4.0 / s.Denominator;
            BeatInBar = (int)Math.Floor(PositionInBar / unit + 1e-9);
            HasNext = _sink.TryGetNext(hubTime, out LinkSegment next);
            Next = next;
            long beatIndex = (long)Math.Floor((Beat - s.BarOrigin) / unit + 1e-9);
            if (Bar != _lastBar)
            {
                _lastBar = Bar;
                if (s.Playing) BarStarted?.Invoke(this);
            }
            if (beatIndex != _lastBeat)
            {
                _lastBeat = beatIndex;
                if (s.Playing) BeatStarted?.Invoke(this);
            }
        }

        /// <summary>The hub time at which a beat comes, from the segments known now; <see cref="long.MaxValue"/> when stopped.</summary>
        public long HubTimeOfBeat(double beat)
        {
            if (_sink == null || !_sink.TryGetSegment(HubTime, out LinkSegment s)) return long.MaxValue;
            long t = s.TimeOf(beat);
            // A segment announced before that time takes over from it.
            if (HasNext && t >= Next.Time) t = Next.TimeOf(beat);
            return t;
        }

        /// <summary>Seconds from now until a beat, on this machine's clock.</summary>
        public double SecondsUntilBeat(double beat)
        {
            long t = HubTimeOfBeat(beat);
            return t == long.MaxValue ? double.PositiveInfinity : (t - HubTime) * 1e-6;
        }
    }
}
