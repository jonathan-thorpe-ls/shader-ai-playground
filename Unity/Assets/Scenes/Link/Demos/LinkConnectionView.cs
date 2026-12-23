using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// The connection seen (scene 1): an orb for the hub that lights when connected, a marker
    /// for each feed of the hub (coloured by kind, bright when subscribed, dim when off), and the
    /// hubs that discovery found. Refreshed four times a second; text allocates when it changes.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Connection View")]
    public sealed class LinkConnectionView : MonoBehaviour
    {
        [SerializeField] private LinkConnection connection;
        [SerializeField] private Renderer orb;
        [SerializeField] private Renderer[] markers = System.Array.Empty<Renderer>();
        [SerializeField] private TextMesh[] labels = System.Array.Empty<TextMesh>();
        [SerializeField] private TextMesh hubs;
        [SerializeField] private Color dark = new(0.08f, 0.08f, 0.1f);
        [SerializeField] private Color hubColour = new(0.9f, 0.9f, 1f);
        [SerializeField] private Color eventsColour = new(0.3f, 0.75f, 1f);
        [SerializeField] private Color timeColour = new(0.4f, 1f, 0.5f);
        [SerializeField] private Color stateColour = new(1f, 0.6f, 0.25f);
        [SerializeField] private float interval = 0.25f;

        private readonly List<LinkFeedEntry> _feeds = new();
        private readonly List<LinkHubInfo> _found = new();
        private readonly StringBuilder _builder = new();
        private MaterialPropertyBlock _block;
        private float _next;
        private float[] _levels = System.Array.Empty<float>();

        /// <summary>The feeds shown, and the level of each marker: for tests.</summary>
        public int Shown { get; private set; }
        public float OrbLevel { get; private set; }
        public float LevelOf(int marker) => marker >= 0 && marker < _levels.Length ? _levels[marker] : 0f;
        public string LabelOf(int marker) => marker >= 0 && marker < labels.Length && labels[marker] != null ? labels[marker].text : string.Empty;
        public string HubsText => hubs != null ? hubs.text : string.Empty;

        public void Configure(LinkConnection link, Renderer hubOrb, Renderer[] feedMarkers, TextMesh[] feedLabels, TextMesh found)
        {
            connection = link;
            orb = hubOrb;
            markers = feedMarkers;
            labels = feedLabels;
            hubs = found;
        }

        private void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + interval;
            Refresh();
        }

        /// <summary>Shows the connection now (tests call it).</summary>
        public void Refresh()
        {
            _block ??= new MaterialPropertyBlock();
            if (_levels.Length != markers.Length) _levels = new float[markers.Length];
            LinkConnection link = LinkConnection.Find(this, connection);
            if (link == null) return;
            LinkClient client = link.Client;
            OrbLevel = client.IsConnected ? 1f : client.State == LinkConnectionState.Idle ? 0.05f : 0.3f;
            if (orb != null) LinkDemoGlow.Set(orb, _block, dark, hubColour, OrbLevel);

            _feeds.Clear();
            client.CopyFeeds(_feeds);
            _feeds.RemoveAll(f => (f.Flags & LinkFeedFlags.Removed) != 0);
            _feeds.Sort((a, b) => a.Id.CompareTo(b.Id));
            Shown = Mathf.Min(_feeds.Count, markers.Length);
            for (int i = 0; i < markers.Length; i++)
            {
                bool shown = i < Shown;
                if (markers[i] != null) markers[i].gameObject.SetActive(shown);
                if (!shown)
                {
                    _levels[i] = 0f;
                    continue;
                }
                LinkFeedEntry f = _feeds[i];
                bool on = (f.Flags & LinkFeedFlags.On) != 0;
                bool subscribed = (f.Flags & LinkFeedFlags.Subscribed) != 0;
                _levels[i] = !on ? 0.06f : subscribed ? 1f : 0.35f;
                Color colour = f.Kind switch
                {
                    LinkFeedKind.Time => timeColour,
                    LinkFeedKind.State => stateColour,
                    _ => eventsColour
                };
                LinkDemoGlow.Set(markers[i], _block, dark, colour, _levels[i]);
                if (i < labels.Length && labels[i] != null)
                {
                    _builder.Clear();
                    _builder.Append(f.Name).Append('\n').Append(f.Kind.ToString().ToLowerInvariant());
                    if (!on) _builder.Append(", off");
                    if (subscribed) _builder.Append(", subscribed");
                    if ((f.Flags & LinkFeedFlags.Writable) != 0) _builder.Append(", writable");
                    if ((f.Flags & LinkFeedFlags.TakesCommands) != 0) _builder.Append((f.Flags & LinkFeedFlags.CommandsOn) != 0 ? ", commands" : ", commands off");
                    SetText(labels[i], _builder.ToString());
                }
            }

            if (hubs == null) return;
            _builder.Clear();
            if (link.PumpedTransports != null) _builder.Append("A hub in memory (the scene's tests).");
            else if (link.Hub == LinkConnection.HubChoice.Address) _builder.Append("Discovery is off: the hub is typed, ").Append(link.Address).Append('.');
            else
            {
                _found.Clear();
                link.CopyHubs(_found);
                _builder.Append("Hubs found on the network: ").Append(_found.Count);
                foreach (LinkHubInfo h in _found)
                    _builder.Append("\n  ").Append(h.Name).Append(" at ").Append(h.Address.ToString()).Append(", protocol ").Append(h.Version);
                if (_found.Count == 0) _builder.Append(" (a hub run with --local-only announces nothing: set Hub to Address)");
            }
            if (client.IsConnected)
                _builder.Append("\nConnected ").Append(client.Connections.ToString(CultureInfo.InvariantCulture)).Append(client.Connections == 1 ? " time" : " times");
            SetText(hubs, _builder.ToString());
        }

        private static void SetText(TextMesh mesh, string text)
        {
            if (mesh.text != text) mesh.text = text;
        }
    }
}
