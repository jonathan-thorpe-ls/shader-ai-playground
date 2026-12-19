using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// A command to its effect (Phase 2 scene 4): every <see cref="Interval"/> seconds it sets a
    /// bool node of a state mirror to the opposite of its value (a track's mute, by default), and
    /// takes the time from the command sent to the frame that brings the new value. That covers
    /// the way to the hub, the source carrying it out in Live, Live's change told back, and the
    /// way to the client, measured where the frame is applied, once a frame, as the client's own
    /// command delay is (Design §7). Allocates nothing once made.
    /// </summary>
    [DefaultExecutionOrder(50)]
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Effect Probe")]
    public sealed class LinkEffectProbe : MonoBehaviour
    {
        [SerializeField] private LinkStateMirror mirror;
        [Tooltip("A bool node that takes a set: a track's mute, on a track that may be muted.")]
        [SerializeField] private string path = "tracks/0/mute";
        [SerializeField] private float interval = 1f;
        [Tooltip("Off: nothing is sent.")]
        [SerializeField] private bool probing = true;

        private readonly LinkDelaySamples _samples = new(256);
        private LinkStateNode _node;
        private LinkStateFeed _bound;
        private bool _waiting;
        private bool _expected;
        private long _sentAt;
        private float _wait;

        public string Path
        {
            get => path;
            set
            {
                path = value;
                _node = null;
            }
        }

        public bool Probing
        {
            get => probing;
            set => probing = value;
        }

        public float Interval => interval;
        public long Sent { get; private set; }
        public long Seen { get; private set; }
        public long Refused { get; private set; }
        public bool HasNode => _node != null;

        public LinkDelaySummary Summary() => _samples.Summarise(false);

        public void Configure(LinkStateMirror state, string node, float seconds = 1f)
        {
            mirror = state;
            path = node;
            interval = seconds;
        }

        private void Update() => Tick(Time.unscaledDeltaTime);

        /// <summary>Takes the effect if it came, then sends a set when one is due (tests call it).</summary>
        public void Tick(float deltaTime)
        {
            LinkStateFeed state = mirror != null ? mirror.State : null;
            if (state != _bound)
            {
                _bound = state;
                _node = null;
                _waiting = false;
            }
            if (_bound == null) return;
            // Found again each frame: a lookup, and the tree may have been made again.
            _node = _bound.Find(path);
            if (_node == null) return;
            long now = _bound.Client.HubClock.Now;
            if (_waiting && _node.Value.AsBool == _expected)
            {
                _waiting = false;
                _samples.Add(now - _sentAt);
                Seen++;
            }
            _wait -= deltaTime;
            if (_wait > 0f || !probing) return;
            _wait = interval;
            // A set whose effect never came is given up for the next one.
            _expected = !_node.Value.AsBool;
            if (!mirror.Set(path, LinkValue.Of(_expected), OnResult)) return;
            _sentAt = now;
            _waiting = true;
            Sent++;
        }

        private void OnResult(LinkCommandResult r)
        {
            if (r.Status == LinkCommandStatus.Refused)
            {
                Refused++;
                _waiting = false;
            }
        }
    }
}
