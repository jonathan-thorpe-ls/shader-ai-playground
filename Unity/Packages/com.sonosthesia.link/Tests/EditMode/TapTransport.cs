using System;

namespace Sonosthesia.Link.Tests
{
    /// <summary>
    /// Transports through a <see cref="ScriptedHub"/> that a test can tap: once tapped, what the
    /// client sends is counted and kept nowhere, and the test gives frames itself. The scripted
    /// hub's loopback copies every frame, so allocation is measured through a tap.
    /// </summary>
    public sealed class TapFactory : ILinkTransportFactory
    {
        private readonly ScriptedHub _hub;
        public Tap Last;
        public TapFactory(ScriptedHub hub) => _hub = hub;
        public ILinkTransport Create(LinkHubAddress address) => Last = new Tap(_hub.Create(address));
    }

    public sealed class Tap : ILinkTransport, ILinkTransportHandler
    {
        private readonly ILinkTransport _inner;
        private ILinkTransportHandler _handler;

        /// <summary>True: frames sent are counted, not carried.</summary>
        public bool Tapped;
        public int Sent;
        public long Bytes;
        /// <summary>Streams frames (0x70) among those sent, and their bytes.</summary>
        public int StreamsSent;
        public long StreamsBytes;

        public Tap(ILinkTransport inner) => _inner = inner;
        public bool IsOpen => _inner.IsOpen;

        public void Open(ILinkTransportHandler handler)
        {
            _handler = handler;
            _inner.Open(this);
        }

        public bool Send(ReadOnlySpan<byte> frame)
        {
            if (!Tapped) return _inner.Send(frame);
            Sent++;
            Bytes += frame.Length;
            if (frame.Length > 0 && frame[0] == LinkKind.Streams)
            {
                StreamsSent++;
                StreamsBytes += frame.Length;
            }
            return true;
        }

        /// <summary>Gives the client a frame, as its receiving thread would.</summary>
        public void Inject(byte[] frame) => _handler.OnFrame(frame);

        public void Close() => _inner.Close();
        public void Dispose() => _inner.Dispose();
        public void OnOpen() => _handler.OnOpen();
        public void OnFrame(ReadOnlySpan<byte> frame) => _handler.OnFrame(frame);
        public void OnClosed(string reason) => _handler.OnClosed(reason);
    }
}
