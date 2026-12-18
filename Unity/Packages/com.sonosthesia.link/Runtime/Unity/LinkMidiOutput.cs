using Sonosthesia.Midi;
using UnityEngine;

namespace Sonosthesia.Link
{
    /// <summary>
    /// A hub's MIDI output (<c>midi/out/&lt;port&gt;</c>, a feed with the flag Writable) as an
    /// output of the MIDI section (Design §13.4). A pattern takes the matching output of lowest
    /// id: <c>midi/out/*</c>, the default, is the hub's first. Times are on the hub clock; the hub
    /// of version 0.1 plays every message at once. Messages sent while the feed is missing,
    /// switched off or the connection is down are not sent, and counted.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Link/Link MIDI Output")]
    public sealed class LinkMidiOutput : MidiOutputComponent
    {
        [Tooltip("The connection; the first above this object when empty.")]
        [SerializeField] private LinkConnection connection;

        [Tooltip("The feed: midi/out/<port>, or a pattern such as midi/out/* for the hub's first output.")]
        [SerializeField] private string feed = "midi/out/*";

        private LinkEventsOutput _output;
        private readonly StopwatchMidiClock _fallback = new();

        public string Feed
        {
            get => feed;
            set
            {
                if (feed == value) return;
                feed = value;
                if (isActiveAndEnabled) Open();
            }
        }

        public LinkEventsOutput Output => _output;
        public override string OutputName => feed;
        public override IMidiClock Clock => _output != null ? _output.Clock : _fallback;

        private void OnEnable() => Open();

        private void OnDisable()
        {
            _output?.Silence();
            _output = null;
        }

        private void Open()
        {
            _output?.Silence();
            _output = null;
            LinkConnection c = LinkConnection.Find(this, connection);
            if (c == null || string.IsNullOrEmpty(feed)) return;
            _output = c.Client.OpenOutput(feed);
        }

        public override void Send(in TimedMidiMessage message) => _output?.Send(in message);

        public override void Silence() => _output?.Silence();
    }
}
