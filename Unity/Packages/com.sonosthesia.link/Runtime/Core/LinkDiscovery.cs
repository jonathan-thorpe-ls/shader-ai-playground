using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Sonosthesia.Link
{
    /// <summary>A hub that discovery found (Protocol §13).</summary>
    public struct LinkHubInfo
    {
        /// <summary>The service's instance name: the hub's name.</summary>
        public string Name;
        public LinkHubAddress Address;
        /// <summary>The text record's <c>v</c> and <c>id</c>.</summary>
        public string Version;
        public string Id;
        /// <summary>When it was last heard, on the browser's clock, in microseconds.</summary>
        public long SeenAt;

        public override string ToString() => $"{Name} at {Address} (v {Version}, id {Id})";
    }

    /// <summary>Finds hubs (Design §11).</summary>
    public interface ILinkHubBrowser
    {
        void Start();
        void Stop();
        /// <summary>Adds the hubs found and not expired to the list.</summary>
        void CopyHubs(List<LinkHubInfo> into);
    }

    /// <summary>A browser whose hubs are set by hand: for tests, and for a typed list.</summary>
    public sealed class FixedHubBrowser : ILinkHubBrowser
    {
        public readonly List<LinkHubInfo> Hubs = new();
        public bool Started { get; private set; }
        public void Start() => Started = true;
        public void Stop() => Started = false;

        public void CopyHubs(List<LinkHubInfo> into)
        {
            if (Started) into.AddRange(Hubs);
        }
    }

    /// <summary>
    /// Browses DNS-SD for <c>_sonosthesia._tcp.local</c> with a small multicast DNS client of its
    /// own (Design §11): a PTR query sent from an ephemeral port, which a responder answers by
    /// unicast to that port (RFC 6762 §6.7, a "legacy" query). Using another port than 5353 is
    /// what lets it work beside the system's resolver, which holds 5353 on Windows (spike S2).
    /// It reads the PTR, SRV, TXT and A records of the answers, and connects to the address the
    /// answer came from. Runs on a thread of its own; nothing here is on the message path.
    /// </summary>
    public sealed class DnsSdBrowser : ILinkHubBrowser, IDisposable
    {
        private const ushort TypeA = 1, TypePtr = 12, TypeTxt = 16, TypeSrv = 33;
        private readonly IPEndPoint _group = new(IPAddress.Parse("224.0.0.251"), 5353);

        private sealed class Instance
        {
            public string Name, Target;
            public int Port;
            public string Version = string.Empty, Id = string.Empty, Path = LinkProtocol.WebSocketPath;
            public IPAddress From;
            public long SeenAt;
            public bool HasSrv;
        }

        private readonly object _lock = new();
        private readonly Dictionary<string, Instance> _instances = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, IPAddress> _hosts = new(StringComparer.OrdinalIgnoreCase);
        private readonly string _service;
        private readonly List<string> _expired = new();
        private Search _search;

        /// <summary>One start of the browser: its socket, and whether it was stopped. The thread
        /// of a stopped search never sees the socket of the next.</summary>
        private sealed class Search
        {
            public Socket Socket;
            public volatile bool Stopped;
        }

        /// <param name="service">The service type, without the trailing dot.</param>
        public DnsSdBrowser(string service = LinkProtocol.ServiceType)
        {
            _service = service.TrimEnd('.');
        }

        /// <summary>Seconds between queries once something was found; the first come faster.</summary>
        public double QueryInterval = 3.0;

        /// <summary>A hub not heard for this long is dropped.</summary>
        public double Expiry = 12.0;

        /// <summary>Queries sent and answers read; the last problem, for a person.</summary>
        public int Queries { get; private set; }
        public int Answers { get; private set; }
        public string LastProblem { get; private set; } = string.Empty;

        public bool IsRunning => _search != null;

        public void Start()
        {
            if (_search != null) return;
            Search search = new();
            try
            {
                Socket s = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                s.Bind(new IPEndPoint(IPAddress.Any, 0));
                s.MulticastLoopback = true;
                s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 255);
                s.ReceiveTimeout = 200;
                search.Socket = s;
            }
            catch (Exception e)
            {
                LastProblem = e.Message;
                return;
            }
            _search = search;
            new Thread(() => Run(search)) { IsBackground = true, Name = "Link discovery" }.Start();
        }

        public void Stop()
        {
            Search search = _search;
            if (search == null) return;
            _search = null;
            search.Stopped = true;
            try { search.Socket.Close(); }
            catch (Exception) { /* closed */ }
        }

        public void Dispose() => Stop();

        public void CopyHubs(List<LinkHubInfo> into)
        {
            long now = Now();
            lock (_lock)
            {
                _expired.Clear();
                foreach (KeyValuePair<string, Instance> entry in _instances)
                {
                    Instance i = entry.Value;
                    if (now - i.SeenAt > (long)(Expiry * 1e6))
                    {
                        _expired.Add(entry.Key);
                        continue;
                    }
                    if (!i.HasSrv) continue;
                    IPAddress ip = i.From;
                    if (ip == null && i.Target != null) _hosts.TryGetValue(i.Target, out ip);
                    if (ip == null) continue;
                    into.Add(new LinkHubInfo
                    {
                        Name = i.Name,
                        Address = new LinkHubAddress(ip.ToString(), i.Port, i.Path),
                        Version = i.Version,
                        Id = i.Id,
                        SeenAt = i.SeenAt
                    });
                }
                foreach (string name in _expired) _instances.Remove(name);
            }
        }

        private static long Now() => Sonosthesia.Midi.MidiTime.Now();

        private static readonly byte[] Loopback = IPAddress.Loopback.GetAddressBytes();
        private static readonly byte[] AnyInterface = IPAddress.Any.GetAddressBytes();
        private readonly IPEndPoint _here = new(IPAddress.Loopback, 5353);

        /// <summary>Sends the query, on the interface given for a multicast one; a failure is kept
        /// as the last problem and does not stop the other ways.</summary>
        private bool Send(Socket s, byte[] query, IPEndPoint to, byte[] multicastInterface)
        {
            try
            {
                if (multicastInterface != null)
                    s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, multicastInterface);
                s.SendTo(query, to);
                return true;
            }
            catch (Exception e)
            {
                LastProblem = $"{to}: {e.Message}";
                return false;
            }
        }

        private void Run(Search search)
        {
            Socket s = search.Socket;
            byte[] query = Query(_service);
            byte[] buffer = new byte[9000];
            long next = 0;
            int sent = 0;
            while (!search.Stopped)
            {
                long now = Now();
                if (now >= next)
                {
                    // Three ways, each tried whatever became of the others (Design §11): to the
                    // group on the loopback interface, which reaches every responder of this
                    // machine, even one that macOS keeps off the network (a hub started from a
                    // terminal without the Local Network permission); to the group on the
                    // network; and to this machine's port 5353, which on macOS only one of the
                    // sockets sharing it receives, often the system's own responder.
                    bool any = false;
                    any |= Send(s, query, _group, Loopback);
                    any |= Send(s, query, _group, AnyInterface);
                    any |= Send(s, query, _here, null);
                    if (any) Queries++;
                    sent++;
                    next = now + (long)((sent < 4 ? 0.5 : QueryInterval) * 1e6);
                }
                try
                {
                    EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                    int n = s.ReceiveFrom(buffer, ref from);
                    if (n > 0)
                    {
                        Answers++;
                        Parse(buffer, n, ((IPEndPoint)from).Address);
                    }
                }
                catch (SocketException e) when (e.SocketErrorCode == SocketError.TimedOut || e.SocketErrorCode == SocketError.WouldBlock)
                {
                }
                catch (Exception e)
                {
                    if (!search.Stopped) LastProblem = e.Message;
                }
            }
        }

        /// <summary>A PTR query for the service (RFC 1035 §4.1), id 0, one question, class IN.</summary>
        public static byte[] Query(string service)
        {
            List<byte> b = new() { 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
            foreach (string label in service.Split('.'))
            {
                byte[] l = Encoding.UTF8.GetBytes(label);
                b.Add((byte)l.Length);
                b.AddRange(l);
            }
            b.Add(0);
            b.Add(0);
            b.Add((byte)TypePtr);
            b.Add(0);
            b.Add(1);
            return b.ToArray();
        }

        /// <summary>Reads the records of an answer. Public for tests.</summary>
        public void Parse(byte[] m, int length, IPAddress from)
        {
            if (length < 12) return;
            int flags = (m[2] << 8) | m[3];
            if ((flags & 0x8000) == 0) return; // a query, not a response
            int qd = (m[4] << 8) | m[5];
            int records = ((m[6] << 8) | m[7]) + ((m[8] << 8) | m[9]) + ((m[10] << 8) | m[11]);
            int at = 12;
            for (int i = 0; i < qd; i++)
            {
                if (!ReadName(m, length, ref at, out _)) return;
                at += 4;
            }
            long now = Now();
            string serviceSuffix = "." + _service;
            lock (_lock)
            {
                for (int i = 0; i < records && at < length; i++)
                {
                    if (!ReadName(m, length, ref at, out string name)) return;
                    if (at + 10 > length) return;
                    int type = (m[at] << 8) | m[at + 1];
                    uint ttl = (uint)((m[at + 4] << 24) | (m[at + 5] << 16) | (m[at + 6] << 8) | m[at + 7]);
                    int rdLength = (m[at + 8] << 8) | m[at + 9];
                    at += 10;
                    int rd = at;
                    if (rd + rdLength > length) return;
                    at += rdLength;
                    switch (type)
                    {
                        case TypePtr when string.Equals(name, _service, StringComparison.OrdinalIgnoreCase):
                        {
                            int p = rd;
                            if (!ReadName(m, length, ref p, out string instance)) break;
                            if (ttl == 0)
                            {
                                _instances.Remove(instance);
                                break;
                            }
                            Get(instance, serviceSuffix).SeenAt = now;
                            break;
                        }
                        case TypeSrv when name.EndsWith(serviceSuffix, StringComparison.OrdinalIgnoreCase):
                        {
                            if (rdLength < 7) break;
                            Instance inst = Get(name, serviceSuffix);
                            inst.Port = (m[rd + 4] << 8) | m[rd + 5];
                            int p = rd + 6;
                            if (ReadName(m, length, ref p, out string target)) inst.Target = target;
                            inst.HasSrv = true;
                            inst.From = from;
                            inst.SeenAt = now;
                            break;
                        }
                        case TypeTxt when name.EndsWith(serviceSuffix, StringComparison.OrdinalIgnoreCase):
                        {
                            Instance inst = Get(name, serviceSuffix);
                            int p = rd;
                            while (p < rd + rdLength)
                            {
                                int len = m[p++];
                                if (p + len > rd + rdLength) break;
                                string kv = Encoding.UTF8.GetString(m, p, len);
                                p += len;
                                int eq = kv.IndexOf('=');
                                if (eq <= 0) continue;
                                string key = kv.Substring(0, eq), value = kv.Substring(eq + 1);
                                if (key == "v") inst.Version = value;
                                else if (key == "id") inst.Id = value;
                                else if (key == "path" && value.StartsWith("/")) inst.Path = value;
                            }
                            break;
                        }
                        case TypeA when rdLength == 4:
                            _hosts[name] = new IPAddress(new[] { m[rd], m[rd + 1], m[rd + 2], m[rd + 3] });
                            break;
                    }
                }
            }
        }

        private Instance Get(string fullName, string serviceSuffix)
        {
            if (!_instances.TryGetValue(fullName, out Instance i))
            {
                string label = fullName.EndsWith(serviceSuffix, StringComparison.OrdinalIgnoreCase) ? fullName.Substring(0, fullName.Length - serviceSuffix.Length) : fullName;
                i = new Instance { Name = label, SeenAt = Now() };
                _instances[fullName] = i;
            }
            return i;
        }

        /// <summary>Reads a name with compression (RFC 1035 §4.1.4) as dotted text, without the root's dot.</summary>
        private static bool ReadName(byte[] m, int length, ref int at, out string name)
        {
            StringBuilder sb = new();
            int p = at;
            bool jumped = false;
            int jumps = 0;
            while (true)
            {
                if (p >= length)
                {
                    name = null;
                    return false;
                }
                int len = m[p];
                if ((len & 0xC0) == 0xC0)
                {
                    if (p + 1 >= length || ++jumps > 32)
                    {
                        name = null;
                        return false;
                    }
                    int target = ((len & 0x3F) << 8) | m[p + 1];
                    if (!jumped) at = p + 2;
                    jumped = true;
                    p = target;
                    continue;
                }
                p++;
                if (len == 0) break;
                if (p + len > length)
                {
                    name = null;
                    return false;
                }
                if (sb.Length > 0) sb.Append('.');
                sb.Append(Encoding.UTF8.GetString(m, p, len));
                p += len;
            }
            if (!jumped) at = p;
            name = sb.ToString();
            return true;
        }
    }
}
