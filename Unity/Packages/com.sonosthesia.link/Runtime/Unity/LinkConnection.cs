using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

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

        [Serializable]
        public struct AboutPair
        {
            public string key;
            public string value;
        }

        [Tooltip("Pairs of the scene's own, added to what the client says of itself (Channels.md §2): for example xr = Quest 3. A key the engine already gives is replaced.")]
        [SerializeField] private List<AboutPair> about = new();

        private LinkClient _client;
        private DnsSdBrowser _browser;
        private ScriptedHub _scriptedHub;
        private readonly List<KeyValuePair<string, string>> _description = new();
        private Scene _describedScene;
        private bool _describedPlaying;
        private bool _descriptionDirty = true;

        /// <summary>The client; made at the first use, kept until the component is destroyed.</summary>
        public LinkClient Client
        {
            get
            {
                if (_client == null)
                {
                    string name = string.IsNullOrEmpty(clientName) ? Application.productName : clientName;
                    _client = new LinkClient(new LinkClientSettings { Name = name, Application = "Unity " + Application.unityVersion }, null, LocalClock);
                    if (_scriptedHub != null) _client.Transports = _scriptedHub;
                }
                return _client;
            }
        }

        /// <summary>
        /// The clock the client reads; the system's when null. For tests. A client made before it
        /// was given (a scene's components ask for the client as the scene opens) is disconnected
        /// and reads it from its next connection on (<see cref="Restart"/>): else the hub times
        /// it stamps would follow the system's clock while the hub follows the test's (Link
        /// Phase 4 M10). The client stays the same object, so what holds it keeps it.
        /// </summary>
        public Sonosthesia.Midi.IMidiClock LocalClock
        {
            get => _localClock;
            set
            {
                if (ReferenceEquals(_localClock, value)) return;
                _localClock = value;
                if (_client == null) return;
                _client.Disconnect();
                _client.UseLocalClock(value);
            }
        }

        private Sonosthesia.Midi.IMidiClock _localClock;

        /// <summary>The name the hub shows for this client; the product name when empty. Read when the client is made, at its first use.</summary>
        public string ClientName
        {
            get => clientName;
            set => clientName = value ?? "";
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

        /// <summary>What the client says of itself (Protocol §2.4, D34): the engine's pairs, then the scene's own.</summary>
        public IReadOnlyList<KeyValuePair<string, string>> Description => _description;

        /// <summary>Sets a pair of the scene's own, sent with the next frame; an empty value takes it away.</summary>
        public void SetAbout(string key, string value)
        {
            if (string.IsNullOrEmpty(key)) return;
            int at = about.FindIndex(p => p.key == key);
            if (string.IsNullOrEmpty(value))
            {
                if (at < 0) return;
                about.RemoveAt(at);
            }
            else if (at >= 0)
            {
                if (about[at].value == value) return;
                about[at] = new AboutPair { key = key, value = value };
            }
            else about.Add(new AboutPair { key = key, value = value });
            _descriptionDirty = true;
        }

        private void OnValidate() => _descriptionDirty = true;

        /// <summary>Writes the description again when the scene, the mode or a pair changed. Two comparisons when nothing did.</summary>
        private void Describe()
        {
            // The scene this connection is in; the active one for a connection kept across loads.
            Scene scene = gameObject.scene;
            if (!scene.IsValid() || scene.buildIndex == -1 && scene.name == "DontDestroyOnLoad") scene = SceneManager.GetActiveScene();
            bool playing = Application.isPlaying;
            if (!_descriptionDirty && scene == _describedScene && playing == _describedPlaying) return;
            _descriptionDirty = false;
            _describedScene = scene;
            _describedPlaying = playing;
            _description.Clear();
            void Put(string key, string value)
            {
                if (string.IsNullOrEmpty(value)) return;
                int at = _description.FindIndex(p => p.Key == key);
                if (at >= 0) _description[at] = new KeyValuePair<string, string>(key, value);
                else _description.Add(new KeyValuePair<string, string>(key, value));
            }
            Put("engine", "Unity");
            Put("engine.version", Application.unityVersion);
            Put("mode", Application.isEditor ? (playing ? "play mode" : "editor") : "build");
            if (!Application.isEditor) Put("build", Debug.isDebugBuild ? "development" : "release");
            Put("platform", Application.platform.ToString());
            Put("os", SystemInfo.operatingSystem);
            Put("device", SystemInfo.deviceModel);
            Put("product", Application.productName);
            Put("product.version", Application.version);
            Put("scene", scene.name);
            Put("host", Environment.MachineName);
            Put("client", "com.sonosthesia.link " + LinkProtocol.Major + "." + LinkProtocol.Minor);
            foreach (AboutPair p in about)
                if (!string.IsNullOrEmpty(p.key))
                    Put(p.key, p.value);
            Client.SetDescription(_description);
        }

        /// <summary>Pumps the scripted hub, if any, and moves the client on. Edit Mode tests call it.</summary>
        public void Tick()
        {
            if (_client == null) return;
            Describe();
            _scriptedHub?.Pump();
            _client.Update();
            _scriptedHub?.Pump();
        }

        /// <summary>Connects as the fields say. Called on enable; call it after changing them.</summary>
        public void Connect()
        {
            LinkClient client = Client;
            Describe();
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
