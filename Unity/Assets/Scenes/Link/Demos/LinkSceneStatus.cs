using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// The caption of a scene and, twice a second, the state of its connection: the hub, the
    /// feeds, the clock offset and the delays of Design §7 that the client measured over its
    /// last second, and whatever the scene adds (<see cref="Extra"/>). Allocates when its text
    /// changes, twice a second at most.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Scene Status")]
    public sealed class LinkSceneStatus : MonoBehaviour
    {
        [TextArea] [SerializeField] private string caption = "";
        [SerializeField] private TextMesh text;
        [SerializeField] private LinkConnection connection;
        [SerializeField] private LinkKeysDisplay keys;
        [Tooltip("An output whose feed and counts are shown.")]
        [SerializeField] private LinkMidiOutput output;
        [SerializeField] private float interval = 0.5f;

        private readonly StringBuilder _builder = new();
        private readonly List<LinkFeedEntry> _feeds = new();
        private float _next;

        public string Caption => caption;

        /// <summary>A line a scene adds under the connection's.</summary>
        public System.Func<string> Extra { get; set; }

        /// <summary>The text shown, for tests.</summary>
        public string Text => text != null ? text.text : string.Empty;

        public void Configure(string sceneCaption, TextMesh label, LinkConnection link, LinkKeysDisplay display, LinkMidiOutput sentTo = null)
        {
            caption = sceneCaption;
            text = label;
            connection = link;
            keys = display;
            output = sentTo;
            if (text != null) text.text = caption;
        }

        private float _aspect;

        private void Update()
        {
            if (text != null) Follow();
            if (text == null || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + interval;
            Refresh();
        }

        /// <summary>
        /// Keeps the text at the camera's top left whatever the view's shape: the builder places
        /// it for 16:9, and a Game view of another shape cut its left.
        /// </summary>
        private void Follow()
        {
            Transform t = text.transform;
            Camera camera = t.parent != null ? t.parent.GetComponent<Camera>() : null;
            if (camera == null || Mathf.Approximately(camera.aspect, _aspect)) return;
            _aspect = camera.aspect;
            float distance = t.localPosition.z;
            float halfHeight = distance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            t.localPosition = new Vector3(-halfHeight * _aspect * 0.96f, halfHeight * 0.95f, distance);
        }

        /// <summary>Writes the text now (tests call it).</summary>
        public void Refresh()
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            _builder.Clear();
            _feeds.Clear();
            _builder.Append(caption);
            LinkConnection link = LinkConnection.Find(this, connection);
            if (link != null)
            {
                LinkClient client = link.Client;
                _builder.Append("\nHub: ").Append(client.State);
                if (client.IsConnected)
                    _builder.Append(" to ").Append(client.HubName).Append(" at ").Append(client.CurrentAddress?.ToString() ?? "");
                else if (!string.IsNullOrEmpty(client.LastProblem))
                    _builder.Append(" (").Append(client.LastProblem).Append(')');
                if (link.PumpedTransports != null) _builder.Append(" [scripted hub]");
                _feeds.Clear();
                client.CopyFeeds(_feeds);
                if (_feeds.Count > 0)
                {
                    _builder.Append("\nFeeds:");
                    _feeds.Sort((a, b) => a.Id.CompareTo(b.Id));
                    foreach (LinkFeedEntry f in _feeds)
                    {
                        _builder.Append(' ').Append(f.Name);
                        if ((f.Flags & LinkFeedFlags.On) == 0) _builder.Append(" (off)");
                        if ((f.Flags & LinkFeedFlags.Subscribed) != 0) _builder.Append('*');
                    }
                }
                if (client.IsConnected)
                {
                    _builder.Append("\nOffset ").Append((client.Offset / 1000.0).ToString("0.000", c)).Append(" ms");
                    _builder.Append("\nRound trip ").Append(client.LastRoundTrip.ToString());
                    _builder.Append("\nAge at arrival ").Append(client.LastArrival.ToString());
                    _builder.Append("\nAge when read ").Append(client.LastApplication.ToString());
                    if (client.Gaps > 0) _builder.Append("\nGaps ").Append(client.Gaps);
                }
            }
            if (keys != null)
            {
                keys.Ages(out long median, out long worst, out int count);
                _builder.Append("\nKeys: ").Append(keys.Applied).Append(" messages applied");
                if (count > 0)
                    _builder.Append(", age when applied ").Append((median / 1000.0).ToString("0.0", c)).Append(" ms median, ")
                        .Append((worst / 1000.0).ToString("0.0", c)).Append(" ms worst (last ").Append(count).Append(')');
            }
            if (output != null && output.Output != null)
            {
                LinkEventsOutput o = output.Output;
                _builder.Append("\nOut: ").Append(o.Name);
                if (o.FeedId != 0)
                    foreach (LinkFeedEntry f in _feeds)
                        if (f.Id == o.FeedId)
                            _builder.Append(" = ").Append(f.Name);
                _builder.Append(", ").Append(o.Sent).Append(" sent, ").Append(o.Unsent).Append(" not sent (no feed, feed off, or no hub)");
            }
            string extra = Extra?.Invoke();
            if (!string.IsNullOrEmpty(extra)) _builder.Append('\n').Append(extra);
            string next = _builder.ToString();
            if (text != null && text.text != next) text.text = next;
        }
    }
}
