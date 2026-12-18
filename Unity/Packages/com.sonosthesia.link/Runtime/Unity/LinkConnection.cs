using System;
using UnityEngine;

namespace Sonosthesia.Link
{
    /// <summary>
    /// The connection of a scene to a hub (Design §13.6), on a root object: the hub to use (the
    /// first found, one by name, or a typed address), and the client. Feed components below it
    /// find it in their parents. It moves the client on early in each frame, before the scripts
    /// that read feeds. It connects in Play Mode, and in Edit Mode only when told.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(-1000)]
    [AddComponentMenu("Sonosthesia/Link/Link Connection")]
    public sealed class LinkConnection : MonoBehaviour
    {
        public enum HubChoice
        {
            FirstFound,
            ByName,
            Address
        }

        [Tooltip("Which hub to connect to: the first found on the network, the one of a name, or a typed address (which skips discovery).")]
        [SerializeField] private HubChoice hub = HubChoice.FirstFound;

        [Tooltip("The hub's name, as its application shows it (By Name).")]
        [SerializeField] private string hubName = "";

        [Tooltip("host, host:port or ws://host:port/link (Address).")]
        [SerializeField] private string address = "127.0.0.1:47400";

        [Tooltip("The name the hub shows for this client; the product name when empty.")]
        [SerializeField] private string clientName = "";

        [Tooltip("Connect in Edit Mode too. Off: the connection is made in Play Mode only.")]
        [SerializeField] private bool connectInEditMode;

        private LinkClient _client;
        private DnsSdBrowser _browser;
        private ScriptedHub _scriptedHub;

        /// <summary>The client; made at the first use, kept until the component is destroyed.</summary>
        public LinkClient Client
        {
            get
            {
                if (_client == null)
                {
                    string name = string.IsNullOrEmpty(clientName) ? Application.productName : clientName;
                    _client = new LinkClient(new LinkClientSettings { Name = name, Application = "Unity " + Application.unityVersion });
                    if (_scriptedHub != null) _client.Transports = _scriptedHub;
                }
                return _client;
            }
        }

        public HubChoice Hub
        {
            get => hub;
            set => hub = value;
        }

        public string HubName
        {
            get => hubName;
            set => hubName = value;
        }

        public string Address
        {
            get => address;
            set => address = value;
        }

        public bool ConnectInEditMode
        {
            get => connectInEditMode;
            set => connectInEditMode = value;
        }

        /// <summary>
        /// A hub in memory in place of a real one: the connection uses it, by address, and pumps
        /// it each frame. For tests and for scenes shown with no hub. Set it before enabling, or
        /// call <see cref="Restart"/>.
        /// </summary>
        public ScriptedHub ScriptedHub
        {
            get => _scriptedHub;
            set
            {
                _scriptedHub = value;
                if (_client != null) _client.Transports = value != null ? value : new WebSocketTransportFactory();
            }
        }

        /// <summary>The browser used when the hub is found by discovery; one of the component's own when not set.</summary>
        public ILinkHubBrowser BrowserOverride { get; set; }

        /// <summary>Adds the hubs that the browser in use has found; none when the hub is typed or scripted.</summary>
        public void CopyHubs(System.Collections.Generic.List<LinkHubInfo> into)
        {
            if (_scriptedHub != null || hub == HubChoice.Address) return;
            (BrowserOverride ?? _browser)?.CopyHubs(into);
        }

        private bool ShouldRun => Application.isPlaying || connectInEditMode;

        private void OnEnable()
        {
            if (ShouldRun) Connect();
        }

        private void OnDisable()
        {
            _client?.Disconnect();
        }

        private void OnDestroy()
        {
            _client?.Dispose();
            _client = null;
            _browser?.Dispose();
            _browser = null;
        }

        private void Update() => Tick();

        /// <summary>Pumps the scripted hub, if any, and moves the client on. Edit Mode tests call it.</summary>
        public void Tick()
        {
            if (_client == null) return;
            _scriptedHub?.Pump();
            _client.Update();
            _scriptedHub?.Pump();
        }

        /// <summary>Connects as the fields say. Called on enable; call it after changing them.</summary>
        public void Connect()
        {
            LinkClient client = Client;
            if (_scriptedHub != null)
            {
                client.ConnectTo(new LinkHubAddress("scripted", LinkProtocol.DefaultPort));
                return;
            }
            switch (hub)
            {
                case HubChoice.Address:
                    if (LinkHubAddress.TryParse(address, out LinkHubAddress a)) client.ConnectTo(a);
                    else Debug.LogWarning($"Link: '{address}' is not an address.", this);
                    break;
                default:
                    ILinkHubBrowser browser = BrowserOverride ?? (_browser ??= new DnsSdBrowser());
                    client.ConnectToHub(hub == HubChoice.ByName ? hubName : string.Empty, browser);
                    break;
            }
        }

        public void Restart()
        {
            _client?.Disconnect();
            if (isActiveAndEnabled && ShouldRun) Connect();
        }

        /// <summary>The connection a component uses: the one given, or else the first on its object or above it.</summary>
        public static LinkConnection Find(Component owner, LinkConnection assigned)
        {
            if (assigned != null) return assigned;
            return owner != null ? owner.GetComponentInParent<LinkConnection>() : null;
        }
    }
}
