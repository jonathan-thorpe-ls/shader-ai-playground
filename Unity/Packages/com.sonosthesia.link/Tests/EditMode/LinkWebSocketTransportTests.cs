using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using NUnit.Framework;

namespace Sonosthesia.Link.Tests
{
    /// <summary>
    /// The package's own WebSocket client against a server made of a <see cref="TcpListener"/> in
    /// the test, so that the frames a well-behaved hub never sends are sent too.
    /// </summary>
    public sealed class LinkWebSocketTransportTests
    {
        private const int Wait = 3000;
        private const byte Continuation = 0x0, Binary = 0x2, Close = 0x8, Ping = 0x9, Pong = 0xA;

        private sealed class Handler : ILinkTransportHandler
        {
            public readonly List<byte[]> Frames = new();
            public readonly ManualResetEventSlim Opened = new(), Closed = new();
            public readonly AutoResetEvent Received = new(false);
            public string Reason;
            public int Closes;

            public void OnOpen() => Opened.Set();

            public void OnFrame(ReadOnlySpan<byte> frame)
            {
                lock (Frames) Frames.Add(frame.ToArray());
                Received.Set();
            }

            public void OnClosed(string reason)
            {
                Reason = reason;
                Interlocked.Increment(ref Closes);
                Closed.Set();
            }

            public byte[] Next()
            {
                Assert.That(Received.WaitOne(Wait), Is.True, "a message");
                lock (Frames)
                {
                    byte[] frame = Frames[0];
                    Frames.RemoveAt(0);
                    if (Frames.Count > 0) Received.Set();
                    return frame;
                }
            }
        }

        private TcpListener _listener;
        private Socket _server;
        private WebSocketTransport _transport;
        private Handler _handler;

        [SetUp]
        public void SetUp()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            _handler = new Handler();
            _transport = new WebSocketTransport(new LinkHubAddress("127.0.0.1", ((IPEndPoint)_listener.LocalEndpoint).Port));
        }

        [TearDown]
        public void TearDown()
        {
            _transport.Close();
            _server?.Close();
            _server = null;
            _listener.Stop();
        }

        /// <summary>Accepts the connection and answers the handshake, with a wrong key if asked.</summary>
        private void Accept(bool rightKey = true, byte[] sentWithTheAnswer = null)
        {
            _transport.Open(_handler);
            _server = _listener.AcceptSocket();
            _server.NoDelay = true;
            _server.ReceiveTimeout = Wait;
            StringBuilder request = new();
            byte[] one = new byte[1];
            while (!request.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
            {
                Assert.That(_server.Receive(one), Is.EqualTo(1));
                request.Append((char)one[0]);
            }
            string key = null;
            foreach (string line in request.ToString().Split(new[] { "\r\n" }, StringSplitOptions.None))
                if (line.StartsWith("Sec-WebSocket-Key: ", StringComparison.Ordinal)) key = line.Substring(19);
            Assert.That(key, Is.Not.Null);
            using SHA1 sha = SHA1.Create();
            string accept = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
            List<byte> answer = new(Encoding.ASCII.GetBytes(
                "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n" +
                $"Sec-WebSocket-Accept: {(rightKey ? accept : "bm90IHRoZSBrZXk=")}\r\n\r\n"));
            if (sentWithTheAnswer != null) answer.AddRange(sentWithTheAnswer);
            _server.Send(answer.ToArray());
        }

        private void Open()
        {
            Accept();
            Assert.That(_handler.Opened.Wait(Wait), Is.True, "open");
        }

        private static byte[] Frame(byte op, byte[] payload, bool fin = true)
        {
            List<byte> frame = new() { (byte)((fin ? 0x80 : 0) | op) };
            if (payload.Length < 126) frame.Add((byte)payload.Length);
            else if (payload.Length <= 0xFFFF)
            {
                frame.Add(126);
                frame.Add((byte)(payload.Length >> 8));
                frame.Add((byte)payload.Length);
            }
            else
            {
                frame.Add(127);
                for (int i = 7; i >= 0; i--) frame.Add((byte)((long)payload.Length >> (8 * i)));
            }
            frame.AddRange(payload);
            return frame.ToArray();
        }

        /// <summary>A header alone, with a 64-bit length.</summary>
        private static byte[] Header64(ulong length)
        {
            byte[] header = new byte[10];
            header[0] = 0x80 | Binary;
            header[1] = 127;
            for (int i = 0; i < 8; i++) header[2 + i] = (byte)(length >> (8 * (7 - i)));
            return header;
        }

        private static byte[] Bytes(int count)
        {
            byte[] bytes = new byte[count];
            for (int i = 0; i < count; i++) bytes[i] = (byte)(i * 31 + 7);
            return bytes;
        }

        private byte[] ReceiveExactly(int count)
        {
            byte[] bytes = new byte[count];
            int at = 0;
            while (at < count)
            {
                int n = _server.Receive(bytes, at, count - at, SocketFlags.None);
                Assert.That(n, Is.Positive, "the client closed");
                at += n;
            }
            return bytes;
        }

        /// <summary>Reads one frame of the client, which must be masked, and unmasks it.</summary>
        private byte[] ReceiveFrame(out byte op)
        {
            byte[] head = ReceiveExactly(2);
            op = (byte)(head[0] & 0x0F);
            Assert.That(head[1] & 0x80, Is.Not.Zero, "a client masks what it sends");
            int length = head[1] & 0x7F;
            if (length == 126)
            {
                byte[] more = ReceiveExactly(2);
                length = (more[0] << 8) | more[1];
            }
            byte[] mask = ReceiveExactly(4);
            byte[] payload = ReceiveExactly(length);
            for (int i = 0; i < length; i++) payload[i] ^= mask[i & 3];
            return payload;
        }

        private void AssertCloses()
        {
            Assert.That(_handler.Closed.Wait(Wait), Is.True, "closed");
            Assert.That(_transport.IsOpen, Is.False);
            Assert.That(_handler.Closes, Is.EqualTo(1), "told once");
        }

        [TestCase(0)]
        [TestCase(125)]
        [TestCase(126)]
        [TestCase(0xFFFF)]
        [TestCase(0x10000)]
        [TestCase(200_000)]
        public void AMessageOfEachLengthFormArrivesWhole(int length)
        {
            Open();
            byte[] sent = Bytes(length);
            _server.Send(Frame(Binary, sent));
            Assert.That(_handler.Next(), Is.EqualTo(sent));
        }

        [Test]
        public void AMessageSentWithTheHandshakesAnswerIsRead()
        {
            Accept(sentWithTheAnswer: Frame(Binary, Bytes(5)));
            Assert.That(_handler.Next(), Is.EqualTo(Bytes(5)));
        }

        [Test]
        public void AFrameThatArrivesByteByByteIsRead()
        {
            Open();
            foreach (byte b in Frame(Binary, Bytes(140))) _server.Send(new[] { b });
            Assert.That(_handler.Next(), Is.EqualTo(Bytes(140)));
        }

        [Test]
        public void FragmentsAreJoined_AndAPingBetweenThemIsAnswered()
        {
            Open();
            _server.Send(Frame(Binary, new byte[] { 1, 2 }, fin: false));
            _server.Send(Frame(Ping, new byte[] { 9, 8, 7 }));
            _server.Send(Frame(Continuation, new byte[] { 3 }, fin: false));
            _server.Send(Frame(Continuation, new byte[] { 4, 5 }));
            Assert.That(_handler.Next(), Is.EqualTo(new byte[] { 1, 2, 3, 4, 5 }));
            Assert.That(ReceiveFrame(out byte op), Is.EqualTo(new byte[] { 9, 8, 7 }));
            Assert.That(op, Is.EqualTo(Pong));
        }

        [Test]
        public void ASentMessageArrivesMasked()
        {
            Open();
            Assert.That(_transport.Send(Bytes(300)), Is.True);
            Assert.That(ReceiveFrame(out byte op), Is.EqualTo(Bytes(300)));
            Assert.That(op, Is.EqualTo(Binary));
        }

        [Test]
        public void AFrameLongerThanTheLimitCloses()
        {
            Open();
            _server.Send(Header64(16 * 1024 * 1024 + 1));
            AssertCloses();
            Assert.That(_handler.Reason, Does.Contain("too long"));
        }

        /// <summary>A length with the top bit set is negative in a <c>long</c>: it was not refused, and the receiving thread could stop advancing.</summary>
        [TestCase(0x8000000000000000ul)]
        [TestCase(0xFFFFFFFFFFFFFFF6ul)]
        [TestCase(0xFFFFFFFFFFFFFFFFul)]
        public void ALengthWithTheTopBitSetCloses(ulong length)
        {
            Open();
            _server.Send(Header64(length));
            AssertCloses();
            Assert.That(_handler.Reason, Does.Contain("too long"));
        }

        [Test]
        public void FragmentsThatExceedTheLimitTogetherClose()
        {
            Open();
            byte[] part = new byte[6 * 1024 * 1024];
            _server.SendTimeout = Wait;
            try
            {
                _server.Send(Frame(Binary, part, fin: false));
                _server.Send(Frame(Continuation, part, fin: false));
                _server.Send(Frame(Continuation, part));
            }
            catch (SocketException)
            {
                // The client closed while the last part was on its way.
            }
            AssertCloses();
            Assert.That(_handler.Reason, Does.Contain("too long"));
        }

        [Test]
        public void ACloseFrameIsAnsweredAndCloses()
        {
            Open();
            _server.Send(Frame(Close, new byte[] { 0x03, 0xE8 }));
            ReceiveFrame(out byte op);
            Assert.That(op, Is.EqualTo(Close));
            AssertCloses();
        }

        [Test]
        public void AWrongAcceptKeyIsRefused()
        {
            Accept(rightKey: false);
            AssertCloses();
            Assert.That(_handler.Opened.IsSet, Is.False);
            Assert.That(_handler.Reason, Does.Contain("accept key"));
        }

        /// <summary>A hub that stops reading: a send must give up and close, since every send is on the main thread.</summary>
        [Test]
        public void AHubThatStopsReadingDoesNotHoldTheSender()
        {
            Open();
            byte[] frame = new byte[256 * 1024];
            long longest = 0;
            bool sent = true;
            for (int i = 0; i < 400 && sent; i++)
            {
                long before = LinkProbe.Now();
                sent = _transport.Send(frame);
                longest = Math.Max(longest, LinkProbe.Now() - before);
            }
            Assert.That(sent, Is.False, "100 MB cannot fit in the socket's buffers");
            Assert.That(longest / 1000.0, Is.LessThan(1500), "milliseconds in one send");
            AssertCloses();
            Assert.That(_transport.Send(frame), Is.False, "nothing is sent after half a frame");
        }
    }
}
