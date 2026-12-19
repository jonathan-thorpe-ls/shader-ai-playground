using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Link.UI
{
    /// <summary>
    /// The hub as a table (plan §5.5): the hub and the delays this client measures, a row for
    /// each peer with its kind, what it runs on and its channels, the routes with their ends and
    /// errors, the note outputs. One document (<c>LinkHubPanel.uxml</c>) and one style sheet,
    /// shown by a <see cref="PanelRenderer"/> on the screen or in world space. Read-only, so it
    /// needs no pointer. The rows are made again when the directory changes, and the delays when
    /// a figure changes, never every frame.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(PanelRenderer))]
    [AddComponentMenu("Sonosthesia/Link/Link Hub Panel")]
    public sealed class LinkHubPanel : MonoBehaviour
    {
        [Tooltip("The directory it shows; the first on this object or above it when empty.")]
        [SerializeField] private LinkHubDirectory directory;

        private PanelRenderer _renderer;
        private VisualElement _root;
        private Label _name, _detail, _delays;
        private VisualElement _peers, _routes, _notes;
        private Label _notesTitle;
        private LinkHubDirectory _bound;
        private int _shownRevision = -1;
        private int _shownState = -1;
        private long _rtt = long.MinValue, _arrival = long.MinValue, _application = long.MinValue;

        public LinkHubDirectory Directory => directory != null ? directory : GetComponentInParent<LinkHubDirectory>();

        /// <summary>The root it fills; null until the document is loaded.</summary>
        public VisualElement Root => _root;

        /// <summary>Times the rows were made again.</summary>
        public int Rebuilds { get; private set; }

        public void Configure(LinkHubDirectory hubDirectory) => directory = hubDirectory;

        private void Awake()
        {
            _renderer = GetComponent<PanelRenderer>();
            _renderer.RegisterUIReloadCallback(OnReload);
        }

        private void OnDestroy()
        {
            if (_renderer != null) _renderer.UnregisterUIReloadCallback(OnReload);
            Unhook();
        }

        private void OnReload(PanelRenderer renderer, VisualElement root, int version) => Bind(root);

        /// <summary>Fills a root made from <c>LinkHubPanel.uxml</c>. The renderer calls it; a test may too.</summary>
        public void Bind(VisualElement root)
        {
            _root = root;
            _name = root.Q<Label>("hub-name");
            _detail = root.Q<Label>("hub-detail");
            _delays = root.Q<Label>("delays");
            _peers = root.Q("peers");
            _routes = root.Q("routes");
            _notes = root.Q("notes");
            _notesTitle = root.Q<Label>("notes-title");
            // On the screen it keeps to a column at the right, over the scene; in the world it fills its quad.
            bool screen = _renderer != null && _renderer.panelSettings != null && _renderer.panelSettings.renderMode == PanelRenderMode.ScreenSpaceOverlay;
            root.Q("panel")?.EnableInClassList("link-panel--screen", screen);
            _shownRevision = -1;
            _shownState = -1;
            _rtt = _arrival = _application = long.MinValue;
            Refresh();
        }

        private void Update() => Refresh();

        /// <summary>Shows what changed since the last call; nothing when nothing did.</summary>
        public void Refresh()
        {
            if (_root == null) return;
            LinkHubDirectory d = Directory;
            if (d != _bound)
            {
                Unhook();
                _bound = d;
                if (_bound != null) _bound.Changed += OnChanged;
                _shownRevision = -1;
            }
            LinkClient client = d != null && d.Connection != null ? d.Connection.Client : null;
            int state = client == null ? -1 : (int)client.State;
            if (state != _shownState)
            {
                _shownState = state;
                _shownRevision = -1;
            }
            if (d != null && d.Revision != _shownRevision) Rows(d, client);
            else if (d == null && _shownRevision != -2) Rows(null, client);
            if (client != null) Delays(client);
        }

        private void OnChanged(LinkHubDirectory d) => Refresh();

        private void Unhook()
        {
            if (_bound != null) _bound.Changed -= OnChanged;
            _bound = null;
        }

        private void Delays(LinkClient client)
        {
            if (_delays == null) return;
            LinkDelaySummary rtt = client.LastRoundTrip, arrival = client.LastArrival, application = client.LastApplication;
            long a = rtt.Median, b = arrival.Median, c = application.Median;
            if (a == _rtt && b == _arrival && c == _application) return;
            _rtt = a;
            _arrival = b;
            _application = c;
            _delays.text = client.IsConnected
                ? $"Round trip {Ms(a)}, arrival {Ms(b)}, application {Ms(c)} (medians of the last second)"
                : string.Empty;
        }

        private static string Ms(long microseconds) => (microseconds / 1000f).ToString("0.0") + " ms";

        private void Rows(LinkHubDirectory d, LinkClient client)
        {
            Rebuilds++;
            LinkHubView view = d != null ? d.View : null;
            _shownRevision = d != null ? d.Revision : -2;
            if (view == null || client == null || !client.IsConnected || !view.IsCurrent)
            {
                _name.text = client == null ? "No connection" : client.IsConnected ? "Connected, reading the hub" : $"Looking for a hub ({client.State})";
                _detail.text = client != null && !string.IsNullOrEmpty(client.LastProblem) ? client.LastProblem : string.Empty;
                _peers.Clear();
                _routes.Clear();
                _notes.Clear();
                return;
            }
            _name.text = string.IsNullOrEmpty(view.HubName) ? "Hub" : view.HubName;
            _detail.text = $"{view.Address}  ·  protocol {view.Version}  ·  session {Or(view.Session, "none")}  ·  {view.Peers.Count} peer{(view.Peers.Count == 1 ? "" : "s")}";

            _peers.Clear();
            foreach (LinkPeerInfo p in view.Peers) _peers.Add(PeerRow(p));
            if (view.HubChannels.Count > 0) _peers.Add(HubRow(view.HubChannels));
            if (view.Peers.Count == 0) _peers.Add(Empty("No peer"));

            _routes.Clear();
            foreach (LinkRouteInfo r in view.Routes) _routes.Add(RouteRow(r));
            if (view.Routes.Count == 0) _routes.Add(Empty("No route: make one in the hub's window, or load a hub session"));

            _notes.Clear();
            foreach (LinkNoteOutputInfo n in view.NoteOutputs) _notes.Add(NoteRow(n));
            bool notes = view.NoteOutputs.Count > 0;
            _notes.style.display = notes ? DisplayStyle.Flex : DisplayStyle.None;
            _notesTitle.style.display = notes ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private static string Or(string value, string otherwise) => string.IsNullOrEmpty(value) ? otherwise : value;

        private static Label Empty(string text)
        {
            Label l = new(text);
            l.AddToClassList("link-panel__empty");
            return l;
        }

        private static VisualElement Line(VisualElement parent)
        {
            VisualElement line = new();
            line.AddToClassList("link-row__line");
            parent.Add(line);
            return line;
        }

        private static Label Add(VisualElement parent, string text, string className)
        {
            Label l = new(text);
            l.AddToClassList(className);
            parent.Add(l);
            return l;
        }

        private static VisualElement Dot(VisualElement parent, string className)
        {
            VisualElement dot = new();
            dot.AddToClassList("link-row__dot");
            dot.AddToClassList(className);
            parent.Add(dot);
            return dot;
        }

        private static VisualElement PeerRow(LinkPeerInfo p)
        {
            VisualElement row = new();
            row.AddToClassList("link-row");
            if (p.IsSelf) row.AddToClassList("link-row--self");
            VisualElement head = Line(row);
            Dot(head, "link-kind--" + p.Kind);
            Add(head, Or(p.Name, "(no name)"), "link-row__name");
            Add(head, p.Kind, "link-row__tag");
            if (p.IsSelf) Add(head, "this scene", "link-row__tag");
            string summary = p.Summary;
            if (!string.IsNullOrEmpty(summary)) Add(row, summary, "link-row__text");
            if (p.Channels.Count > 0) Channels(row, p.Channels);
            return row;
        }

        private static VisualElement HubRow(IReadOnlyList<LinkChannelInfo> channels)
        {
            VisualElement row = new();
            row.AddToClassList("link-row");
            VisualElement head = Line(row);
            Dot(head, "link-kind--other");
            Add(head, "The hub's own channels", "link-row__name");
            Channels(row, channels);
            return row;
        }

        private static void Channels(VisualElement row, IReadOnlyList<LinkChannelInfo> channels)
        {
            VisualElement list = new();
            list.AddToClassList("link-row__channels");
            foreach (LinkChannelInfo c in channels)
            {
                string text = $"{c.Name} · {c.Access} · {c.Schema}";
                if (c.Readable && c.Owner != 0) text += c.Wanted ? $" · wanted {c.Rate}/s" : " · not wanted";
                if (c.Streams > 0) text += $" · {c.Streams} stream{(c.Streams == 1 ? "" : "s")}";
                Label l = Add(list, text, "link-channel");
                if (c.Wanted) l.AddToClassList("link-channel--wanted");
                if (!c.On) l.AddToClassList("link-channel--off");
            }
            row.Add(list);
        }

        private static VisualElement RouteRow(LinkRouteInfo r)
        {
            VisualElement row = new();
            row.AddToClassList("link-row");
            VisualElement head = Line(row);
            Dot(head, !r.On ? "link-route--off" : r.Bound ? "link-route--bound" : "link-route--unbound");
            Add(head, r.Name, "link-row__name");
            Add(head, !r.On ? "off" : r.Bound ? "bound" : "not bound", "link-row__tag");
            if (r.Streams > 0) Add(head, $"{r.Streams} stream{(r.Streams == 1 ? "" : "s")}", "link-row__tag");
            Add(row, $"{r.From}  →  {r.To}", "link-row__text");
            if (!string.IsNullOrEmpty(r.Errors)) Add(row, r.Errors, "link-row__error");
            return row;
        }

        private static VisualElement NoteRow(LinkNoteOutputInfo n)
        {
            VisualElement row = new();
            row.AddToClassList("link-row");
            VisualElement head = Line(row);
            Dot(head, n.Bound ? "link-route--bound" : "link-route--unbound");
            Add(head, n.Name, "link-row__name");
            Add(head, n.Mode, "link-row__tag");
            string keys = n.Keys.Length == 0 ? string.Empty : ": " + string.Join(" ", System.Array.ConvertAll(n.Keys, LinkNoteOutputInfo.KeyName));
            Add(row, $"on {Or(n.Port, "no port")}, {n.Sounding} sounding{keys}", "link-row__text");
            if (!string.IsNullOrEmpty(n.Errors)) Add(row, n.Errors, "link-row__error");
            return row;
        }
    }
}
