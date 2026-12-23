using System;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Sonosthesia.Link
{
    /// <summary>
    /// A WebSocket client of the package's own over a <see cref="Socket"/> (Protocol §2, D14):
    /// Nagle off, a receiving thread of its own, buffers made at set-up. Only what the protocol
    /// needs: binary messages, fragments joined, ping answered, close. The spike S1 found that
    /// the <c>ClientWebSocket</c> of Unity's Mono cannot turn Nagle off (Design §13.3).
    /// Receiving and sending a frame allocate nothing once the connection is open.
    /// </summary>
    public sealed class WebSocketTransport : ILinkTransport
    {
        private const string AcceptGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
        private const int MaximumMessage = 16 * 1024 * 1024;
        /// <summary>Milliseconds a send may wait for a hub that does not read. Every send of the client is on the main thread.</summary>
        private const int SendTimeout = 250;
        private const byte OpContinuation = 0x0, OpText = 0x1, OpBinary = 0x2, OpClose = 0x8, OpPing = 0x9, OpPong = 0xA;

        private readonly LinkHubAddress _address;
        private readonly int _connectTimeout;
        private readonly object _sendLock = new();
        private byte[] _sendBuffer = new byte[4096];
        private byte[] _receive = new byte[64 * 1024];
        private byte[] _message = new byte[4096];
        private int _messageLength;
        private bool _inMessage, _messageIsBinary;
        private uint _mask;

        private Socket _socket;
        private Thread _thread;
        private ILinkTransportHandler _handler;
        private volatile bool _open;
        private volatile bool _closing;
        private volatile string _sendProblem;
        private int _finished;

        public WebSocketTransport(LinkHubAddress address, int connectTimeoutMilliseconds = 3000)
        {
            _address = address;
            _connectTimeout = Math.Max(100, connectTimeoutMilliseconds);
            _mask = (uint)(Environment.TickCount ^ GetHashCode() ^ 0x5F3759DF) | 1u;
        }

        public bool IsOpen => _open;

        /// <summary>Frames received since the connection opened.</summary>
        public long FramesReceived { get; private set; }

        public void Open(ILinkTransportHandler handler)
        {
            if (_thread != null) throw new InvalidOperationException("A transport is opened once.");
            _handler = handler ?? throw new ArgumentNullException(nameof(handler));
            _thread = new Thread(Run) { IsBackground = true, Name = "Link receive" };
            _thread.Start();
        }

        private void Run()
        {
            string reason = "closed";
            try
            {
                Connect();
                if (_closing) return;
                int leftover = Handshake();
                _open = true;
                _handler.OnOpen();
                ReceiveLoop(leftover, ref reason);
            }
            catch (Exception e)
            {
                reason = _closing ? "closed" : _sendProblem ?? e.Message;
            }
            finally
            {
                Finish(reason);
            }
        }

        private void Connect()
        {
            IPAddress ip;
            if (!IPAddress.TryParse(_address.Host, out ip))
            {
                IPAddress[] found = Dns.GetHostAddresses(_address.Host);
                ip = null;
                foreach (IPAddress a in found)
                {
                    if (a.AddressFamily == AddressFamily.InterNetwork)
                    {
                        ip = a;
                        break;
                    }
                }
                ip ??= found.Length > 0 ? found[0] : throw new SocketException((int)SocketError.HostNotFound);
            }
            Socket socket = new(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true, SendTimeout = SendTimeout };
            _socket = socket;
            IAsyncResult ar = socket.BeginConnect(new IPEndPoint(ip, _address.Port), null, null);
            if (!ar.AsyncWaitHandle.WaitOne(_connectTimeout))
            {
                socket.Close();
                throw new TimeoutException($"no answer from {_address.Host}:{_address.Port}");
            }
            socket.EndConnect(ar);
        }

        /// <summary>The opening handshake; returns how many bytes after it are already in the receive buffer.</summary>
        private int Handshake()
        {
            byte[] nonce = new byte[16];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(nonce);
            string key = Convert.ToBase64String(nonce);
            string request =
                $"GET {_address.Path} HTTP/1.1\r\n" +
                $"Host: {_address.Host}:{_address.Port}\r\n" +
                "Upgrade: websocket\r\n" +
                "Connection: Upgrade\r\n" +
                $"Sec-WebSocket-Key: {key}\r\n" +
                "Sec-WebSocket-Version: 13\r\n" +
                $"Sec-WebSocket-Protocol: {LinkProtocol.Subprotocol}\r\n\r\n";
            byte[] bytes = Encoding.ASCII.GetBytes(request);
            SendAll(bytes, bytes.Length);

            int length = 0;
            int end;
            while ((end = IndexOfHeaderEnd(_receive, length)) < 0)
            {
                if (length == _receive.Length) throw new InvalidOperationException("the hub's answer to the handshake is too long");
                int n = _socket.Receive(_receive, length, _receive.Length - length, SocketFlags.None);
                if (n <= 0) throw new InvalidOperationException("the hub closed the connection during the handshake");
                length += n;
            }
            string response = Encoding.ASCII.GetString(_receive, 0, end);
            string[] lines = response.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0 || lines[0].IndexOf(" 101", StringComparison.Ordinal) < 0)
                throw new InvalidOperationException($"the hub refused the handshake: {(lines.Length > 0 ? lines[0] : "no answer")}");
            string expected;
            using (SHA1 sha = SHA1.Create())
                expected = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key + AcceptGuid)));
            bool accepted = false;
            foreach (string line in lines)
            {
                int colon = line.IndexOf(':');
                if (colon <= 0) continue;
                if (string.Equals(line.Substring(0, colon).Trim(), "Sec-WebSocket-Accept", StringComparison.OrdinalIgnoreCase))
                    accepted = line.Substring(colon + 1).Trim() == expected;
            }
            if (!accepted) throw new InvalidOperationException("the hub's handshake answer has a wrong accept key");
            int body = end + 4;
            int leftover = length - body;
            Buffer.BlockCopy(_receive, body, _receive, 0, leftover);
            return leftover;
        }

        private static int IndexOfHeaderEnd(byte[] b, int length)
        {
            for (int i = 0; i + 3 < length; i++)
                if (b[i] == '\r' && b[i + 1] == '\n' && b[i + 2] == '\r' && b[i + 3] == '\n')
                    return i;
            return -1;
        }

        private void ReceiveLoop(int length, ref string reason)
        {
            int start = 0;
            while (true)
            {
                // Parse every whole frame in the buffer.
                while (TryParse(start, length - start, out int consumed, out bool closed))
                {
                    start += consumed;
                    if (closed)
                    {
                        reason = "the hub closed the connection";
                        return;
                    }
                }
                // Keep the partial frame at the head of the buffer.
                if (start > 0)
                {
                    Buffer.BlockCopy(_receive, start, _receive, 0, length - start);
                    length -= start;
                    start = 0;
                }
                if (length == _receive.Length)
                {
                    if (_receive.Length >= MaximumMessage + 14) throw new InvalidOperationException("a frame is too long");
                    Array.Resize(ref _receive, _receive.Length * 2);
                }
                int n = _socket.Receive(_receive, length, _receive.Length - length, SocketFlags.None);
                if (n <= 0)
                {
                    reason = _sendProblem ?? "the hub closed the connection";
                    return;
                }
                length += n;
            }
        }

        /// <summary>Reads one WebSocket frame at <paramref name="at"/> if it is whole.</summary>
        private bool TryParse(int at, int available, out int consumed, out bool closed)
        {
            consumed = 0;
            closed = false;
            if (available < 2) return false;
            byte b0 = _receive[at], b1 = _receive[at + 1];
            bool fin = (b0 & 0x80) != 0;
            byte op = (byte)(b0 & 0x0F);
            bool masked = (b1 & 0x80) != 0;
            long len = b1 & 0x7F;
            int header = 2;
            if (len == 126)
            {
                if (available < 4) return false;
                len = (_receive[at + 2] << 8) | _receive[at + 3];
                header = 4;
            }
            else if (len == 127)
            {
                if (available < 10) return false;
                len = 0;
                for (int i = 0; i < 8; i++) len = (len << 8) | _receive[at + 2 + i];
                header = 10;
            }
            // A length with the top bit set is negative here.
            if (len < 0 || len > MaximumMessage) throw new InvalidOperationException("a frame is too long");
            int maskAt = at + header;
            if (masked) header += 4;
            if (available < header + len)
            {
                // Make room for the whole frame: the loop grows the buffer when it is full.
                if (header + len > _receive.Length) Array.Resize(ref _receive, (int)Math.Max(_receive.Length * 2, header + len + 16));
                return false;
            }
            int payload = at + header;
            int count = (int)len;
            if (masked)
                for (int i = 0; i < count; i++)
                    _receive[payload + i] ^= _receive[maskAt + (i & 3)];
            consumed = header + count;
            FramesReceived++;
            switch (op)
            {
                case OpBinary:
                case OpText:
                    if (fin)
                    {
                        if (op == OpBinary) _handler.OnFrame(new ReadOnlySpan<byte>(_receive, payload, count));
                    }
                    else
                    {
                        _inMessage = true;
                        _messageIsBinary = op == OpBinary;
                        _messageLength = 0;
                        Append(payload, count);
                    }
                    break;
                case OpContinuation:
                    if (!_inMessage) break;
                    Append(payload, count);
                    if (fin)
                    {
                        _inMessage = false;
                        if (_messageIsBinary) _handler.OnFrame(new ReadOnlySpan<byte>(_message, 0, _messageLength));
                    }
                    break;
                case OpPing:
                    SendFrame(OpPong, new ReadOnlySpan<byte>(_receive, payload, count));
                    break;
                case OpPong:
                    break;
                case OpClose:
                    if (!_closing) SendFrame(OpClose, ReadOnlySpan<byte>.Empty);
                    closed = true;
                    break;
            }
            return true;
        }

        private void Append(int at, int count)
        {
            if (_messageLength + count > MaximumMessage) throw new InvalidOperationException("a message is too long");
            if (_messageLength + count > _message.Length) Array.Resize(ref _message, Math.Max(_message.Length * 2, _messageLength + count));
            Buffer.BlockCopy(_receive, at, _message, _messageLength, count);
            _messageLength += count;
        }

        public bool Send(ReadOnlySpan<byte> frame) => _open && SendFrame(OpBinary, frame);

        private bool SendFrame(byte op, ReadOnlySpan<byte> payload)
        {
            Socket socket = _socket;
            if (socket == null || _sendProblem != null) return false;
            lock (_sendLock)
            {
                int n = payload.Length;
                int need = n + 14;
                if (need > _sendBuffer.Length) Array.Resize(ref _sendBuffer, Math.Max(_sendBuffer.Length * 2, need));
                byte[] b = _sendBuffer;
                int at = 0;
                b[at++] = (byte)(0x80 | op);
                if (n < 126)
                {
                    b[at++] = (byte)(0x80 | n);
                }
                else if (n <= 0xFFFF)
                {
                    b[at++] = 0x80 | 126;
                    b[at++] = (byte)(n >> 8);
                    b[at++] = (byte)n;
                }
                else
                {
                    b[at++] = 0x80 | 127;
                    for (int i = 7; i >= 0; i--) b[at++] = (byte)((long)n >> (8 * i));
                }
                // A client masks what it sends (RFC 6455 §5.3): a key from a xorshift, which is
                // enough on a local network and allocates nothing (Design §13.3).
                uint m = _mask;
                m ^= m << 13;
                m ^= m >> 17;
                m ^= m << 5;
                _mask = m;
                int keyAt = at;
                b[at++] = (byte)m;
                b[at++] = (byte)(m >> 8);
                b[at++] = (byte)(m >> 16);
                b[at++] = (byte)(m >> 24);
                for (int i = 0; i < n; i++) b[at + i] = (byte)(payload[i] ^ b[keyAt + (i & 3)]);
                at += n;
                try
                {
                    SendAll(b, at);
                    return true;
                }
                catch (Exception e)
                {
                    // Part of the frame may be on its way: nothing can follow it. Closing the
                    // socket wakes the receiving thread, which ends the connection.
                    if (!_closing) _sendProblem = $"the hub does not read what is sent: {e.Message}";
                    _open = false;
                    try { socket.Close(); }
                    catch (Exception) { /* already gone */ }
                    return false;
                }
            }
        }

        private void SendAll(byte[] bytes, int count)
        {
            int sent = 0;
            while (sent < count)
            {
                int n = _socket.Send(bytes, sent, count - sent, SocketFlags.None);
                if (n <= 0) throw new SocketException((int)SocketError.ConnectionReset);
                sent += n;
            }
        }

        public void Close()
        {
            if (_closing) return;
            _closing = true;
            Socket socket = _socket;
            if (socket == null)
            {
                if (_thread == null) Finish("closed");
                return;
            }
            if (_open)
            {
                ReadOnlySpan<byte> normal = stackalloc byte[] { 0x03, 0xE8 };
                SendFrame(OpClose, normal);
            }
            try { socket.Shutdown(SocketShutdown.Both); }
            catch (Exception) { /* already gone */ }
            try { socket.Close(); }
            catch (Exception) { /* already gone */ }
        }

        private void Finish(string reason)
        {
            if (Interlocked.Exchange(ref _finished, 1) != 0) return;
            _open = false;
            try { _socket?.Close(); }
            catch (Exception) { /* already gone */ }
            _handler?.OnClosed(reason);
        }

        public void Dispose() => Close();
    }
}
