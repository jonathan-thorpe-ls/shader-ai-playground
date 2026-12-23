using System;

namespace Sonosthesia.Link
{
    /// <summary>Where a hub listens: what a typed address or discovery gives.</summary>
    public readonly struct LinkHubAddress : IEquatable<LinkHubAddress>
    {
        public readonly string Host;
        public readonly int Port;
        public readonly string Path;

        public LinkHubAddress(string host, int port = LinkProtocol.DefaultPort, string path = LinkProtocol.WebSocketPath)
        {
            Host = host ?? "127.0.0.1";
            Port = port;
            Path = string.IsNullOrEmpty(path) ? LinkProtocol.WebSocketPath : path;
        }

        public bool IsValid => !string.IsNullOrEmpty(Host) && Port > 0 && Port < 65536;

        /// <summary>Reads <c>host</c>, <c>host:port</c> or <c>ws://host:port/path</c>.</summary>
        public static bool TryParse(string text, out LinkHubAddress address)
        {
            address = default;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string s = text.Trim();
            if (s.StartsWith("ws://", StringComparison.OrdinalIgnoreCase)) s = s.Substring(5);
            string path = LinkProtocol.WebSocketPath;
            int slash = s.IndexOf('/');
            if (slash >= 0)
            {
                path = s.Substring(slash);
                s = s.Substring(0, slash);
            }
            int port = LinkProtocol.DefaultPort;
            int colon = s.LastIndexOf(':');
            if (colon > 0 && s.IndexOf(':') == colon)
            {
                if (!int.TryParse(s.Substring(colon + 1), out port)) return false;
                s = s.Substring(0, colon);
            }
            if (s.Length == 0) return false;
            address = new LinkHubAddress(s, port, path);
            return address.IsValid;
        }

        public bool Equals(LinkHubAddress o) => Host == o.Host && Port == o.Port && Path == o.Path;
        public override bool Equals(object obj) => obj is LinkHubAddress a && Equals(a);
        public override int GetHashCode() => (Host?.GetHashCode() ?? 0) ^ Port;
        public override string ToString() => $"ws://{Host}:{Port}{Path}";
    }

    /// <summary>
    /// What a transport tells its user. <see cref="OnFrame"/> and <see cref="OnClosed"/> come on
    /// the transport's receiving thread (or, for a transport in memory, on the thread that
    /// pumps it); the span lives only for the call.
    /// </summary>
    public interface ILinkTransportHandler
    {
        void OnOpen();
        void OnFrame(ReadOnlySpan<byte> frame);
        /// <summary>Called once, whether the connection failed, was closed by the other side, or by <see cref="ILinkTransport.Close"/>.</summary>
        void OnClosed(string reason);
    }

    /// <summary>
    /// Carries frames to and from a hub (Design §13.1). One object per connection: once closed,
    /// it is not opened again.
    /// </summary>
    public interface ILinkTransport : IDisposable
    {
        /// <summary>Starts connecting; the handler learns the outcome. Returns at once.</summary>
        void Open(ILinkTransportHandler handler);

        /// <summary>Sends one frame. Thread-safe. False when the connection is not open.</summary>
        bool Send(ReadOnlySpan<byte> frame);

        bool IsOpen { get; }

        void Close();
    }

    /// <summary>Makes the transport for a connection attempt.</summary>
    public interface ILinkTransportFactory
    {
        ILinkTransport Create(LinkHubAddress address);
    }

    /// <summary>
    /// Transports that move nothing by themselves: whoever uses them calls <see cref="Pump"/>. A
    /// hub in memory is one (the tests' <c>ScriptedHub</c>).
    /// </summary>
    public interface ILinkPumpedTransports : ILinkTransportFactory
    {
        /// <summary>Delivers what waits in both directions.</summary>
        void Pump();
    }

    /// <summary>The package's own WebSocket client over a socket (D14).</summary>
    public sealed class WebSocketTransportFactory : ILinkTransportFactory
    {
        public int ConnectTimeoutMilliseconds = 3000;
        public ILinkTransport Create(LinkHubAddress address) => new WebSocketTransport(address, ConnectTimeoutMilliseconds);
    }
}
