using System;
using System.Collections.Generic;
using Sonosthesia.Midi;
using UnityEngine;

namespace Sonosthesia.Link
{
    /// <summary>
    /// The events of a hub's feeds as an input of the MIDI section (Design §13.4): a name such as
    /// <c>midi/in/Keystation</c>, or a pattern such as <c>midi/in/*</c>, whose feeds are merged.
    /// Times are on the hub clock. Components of the MIDI section (the note source of its bridge,
    /// for one) find it on their object or above.
    /// Receivers added with <see cref="AddReceiver"/> are called on the client's receiving thread.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Link/Link MIDI Input")]
    public sealed class LinkMidiInput : MidiInputComponent, IMidiThreadInput
    {
        [Tooltip("The connection; the first above this object when empty.")]
        [SerializeField] private LinkConnection connection;

        [Tooltip("A feed name or pattern: midi/in/<port>, midi/in/*")]
        [SerializeField] private string feed = "midi/in/*";

        [Tooltip("Messages held between two frames before the latest are dropped.")]
        [Min(16)] [SerializeField] private int capacity = 1024;

        private LinkEventsFeed _sink;
        private LinkConnection _connection;
        private long _resubscribed;
        private readonly StopwatchMidiClock _fallback = new();
        private readonly List<IMidiReceiver> _receivers = new();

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

        public LinkConnection Connection => _connection;
        public LinkEventsFeed Sink => _sink;

        public override string InputName => feed;
        public override IMidiClock Clock => _sink != null ? _sink.Clock : _fallback;
        public override bool IsAvailable => base.IsAvailable && _sink != null && _sink.IsBound;

        /// <summary>Main thread. The receiver stays through a change of the feed or of the connection.</summary>
        public void AddReceiver(IMidiReceiver receiver)
        {
            _receivers.Add(receiver);
            _sink?.AddReceiver(receiver);
        }

        /// <summary>Main thread. A message already on its way may still reach the receiver once.</summary>
        public void RemoveReceiver(IMidiReceiver receiver)
        {
            _receivers.Remove(receiver);
            _sink?.RemoveReceiver(receiver);
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            Resubscribe();
        }

        protected override void OnDisable()
        {
            Unsubscribe();
            base.OnDisable();
        }

        private void Resubscribe()
        {
            Unsubscribe();
            _connection = LinkConnection.Find(this, connection);
            if (_connection == null || string.IsNullOrEmpty(feed)) return;
            _sink = _connection.Client.SubscribeEvents(feed, capacity);
            foreach (IMidiReceiver receiver in _receivers) _sink.AddReceiver(receiver);
            _resubscribed++;
        }

        private void Unsubscribe()
        {
            _sink?.Dispose();
            _sink = null;
        }

        protected override int ReadNew(Span<TimedMidiMessage> destination) => _sink?.Read(destination) ?? 0;

        // A new subscription counts as an interruption: what the old one held is gone.
        protected override long SourceInterruptions => (_sink?.Interruptions ?? 0) + _resubscribed;
    }
}
