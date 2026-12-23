using System;
using Sonosthesia.Midi;
using UnityEngine;

namespace Sonosthesia.Link.Channels.Editor
{
    /// <summary>
    /// The Link window's own connection to a hub (plan of Phase 5, D10): a peer of kind <c>tool</c>
    /// that reads <c>hub/state</c> and shares nothing, in Edit Mode and Play Mode. It never touches
    /// the scene's <see cref="LinkConnection"/>: it only reads where that one connects, to go to
    /// the same hub.
    /// </summary>
    public sealed class LinkHubWatch : IDisposable
    {
        private readonly ILinkPumpedTransports _pumped;
        private DnsSdBrowser _browser;
        private string _target;
        private string _why = "";

        public LinkClient Client { get; }
        public LinkHubView View { get; }

        /// <param name="pumped">A hub in memory in place of a real one, for tests.</param>
        public LinkHubWatch(ILinkPumpedTransports pumped = null, IMidiClock clock = null)
        {
            _pumped = pumped;
            Client = new LinkClient(new LinkClientSettings
            {
                Name = $"Unity Editor ({Application.productName})",
                Application = "Unity Editor " + Application.unityVersion,
                PeerKind = LinkPeerKind.Tool
            }, pumped, clock);
            View = new LinkHubView(Client);
        }

        public bool IsConnected => Client.IsConnected;

        /// <summary>
        /// Goes where the window should look: a typed address, else the hub this window started, else
        /// where the scene's connection goes, else the first hub found. Does nothing when that has not changed.
        /// </summary>
        public void Follow(string typed, string started, LinkConnection scene)
        {
            string target;
            string why;
            if (!string.IsNullOrWhiteSpace(typed)) (target, why) = ("a:" + typed.Trim(), "the address typed here");
            else if (!string.IsNullOrEmpty(started)) (target, why) = ("a:" + started, "the hub this window started");
            else if (scene != null && scene.Hub == LinkConnection.HubChoice.Address) (target, why) = ("a:" + scene.Address?.Trim(), $"the address of the scene's connection, '{scene.name}'");
            else if (scene != null && scene.Hub == LinkConnection.HubChoice.ByName) (target, why) = ("n:" + scene.HubName, $"the name given by the scene's connection, '{scene.name}'");
            else (target, why) = ("f:", "");
            _why = why;
            if (target == _target) return;
            _target = target;
            string rest = target.Substring(2);
            if (_pumped != null) Client.ConnectTo(new LinkHubAddress("memory"));
            else if (target[0] == 'a')
            {
                if (LinkHubAddress.TryParse(rest, out LinkHubAddress a)) Client.ConnectTo(a);
                else Client.Disconnect();
            }
            else Client.ConnectToHub(rest, _browser ??= new DnsSdBrowser());
        }

        /// <summary>Moves the connection on; each update of the Editor, hidden or not, so that the hub keeps it.</summary>
        public void Tick()
        {
            _pumped?.Pump();
            Client.Update();
            _pumped?.Pump();
        }

        /// <summary>The address connected to or tried, <c>host:port</c>; empty before there is one.</summary>
        public string Address => Client.CurrentAddress is LinkHubAddress a ? $"{a.Host}:{a.Port}" : "";

        /// <summary>One line: the hub, its address, version and session; or that there is none, and what was tried.</summary>
        public string Headline
        {
            get
            {
                if (IsConnected)
                {
                    string session = string.IsNullOrEmpty(View.Session) ? "" : $" · session '{View.Session}'";
                    string version = string.IsNullOrEmpty(View.Version) ? "" : $" · protocol {View.Version}";
                    return $"{Client.HubName} · {Address}{version}{session}";
                }
                if (_target != null && _target[0] == 'a' && !LinkHubAddress.TryParse(_target.Substring(2), out _)) return $"No hub: '{_target.Substring(2)}' is not an address.";
                return Client.TakesFirstFound ? "No hub found." : $"No hub at {(_target != null && _target[0] == 'n' ? $"the name '{_target.Substring(2)}'" : Address)}.";
            }
        }

        /// <summary>Which hub was taken and why; or what was tried and what came of it.</summary>
        public string Reason => IsConnected
            ? Client.Found switch
            {
                LinkHubFound.OnThisMachine => "Taken because it answers on this machine, before any was found on the network.",
                LinkHubFound.OnTheNetwork => "Taken as the first hub found on the network.",
                LinkHubFound.ByName => $"Taken: {_why}.",
                _ => string.IsNullOrEmpty(_why) ? "" : $"Taken: {_why}."
            }
            : (string.IsNullOrEmpty(_why) ? "" : $"Tried {_why}. ") + Client.LastProblem;

        public void Dispose()
        {
            View.Dispose();
            Client.Dispose();
            _browser?.Dispose();
            _browser = null;
        }

        /// <summary>True when a peer's version, <c>major.minor</c>, is before the hub's: it works, and may leave out what later versions tell.</summary>
        public static bool IsOlder(string peer, string hub)
        {
            if (!System.Version.TryParse(peer, out Version p) || !System.Version.TryParse(hub, out Version h)) return false;
            return p < h;
        }
    }
}
