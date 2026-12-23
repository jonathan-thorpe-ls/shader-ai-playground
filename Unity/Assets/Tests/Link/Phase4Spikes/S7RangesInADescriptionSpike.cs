using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Link.Tests;
using UnityEngine;

namespace Sonosthesia.Link.Phase4.Spikes
{
    /// <summary>
    /// Link Phase 4, spike S7 (plan §5.13), the C# side: does the Unity client of protocol 0.2 read
    /// a channel's description that carries ranges after its fields (the form proposed for 0.3: a
    /// u8 count, then per range a u8 field index and two little-endian f32, the least and the most),
    /// and ignore them? The frame header carries no length (Protocol §3: the body runs to the end
    /// of the frame), so the block is appended and nothing else changes.
    /// Kept as a record: since M7 the client is of 0.3 and reads the ranges, so S7a, S7c and S7d,
    /// which assert that it does not, no longer hold. Explicit for that reason.
    /// </summary>
    [Explicit("A record of the 0.2 client: since Phase 4 M7 the client is of protocol 0.3 and reads ranges")]
    [Category("LinkSpike")]
    public sealed class S7RangesInADescriptionSpike
    {
        private static string Fixture => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..",
            "Link", "Specs", "Fixtures", "feeds", "declare-channel.hex"));

        /// <summary>The bytes of a <c>.hex</c> fixture: comments after '#', whitespace ignored.</summary>
        private static byte[] ReadHex(string path)
        {
            StringBuilder digits = new();
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw;
                int hash = line.IndexOf('#');
                if (hash >= 0) line = line.Substring(0, hash);
                foreach (char c in line)
                    if (!char.IsWhiteSpace(c))
                        digits.Append(c);
            }
            byte[] bytes = new byte[digits.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
                bytes[i] = byte.Parse(digits.ToString(2 * i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return bytes;
        }

        private static byte[] WithRanges(byte[] declare, params (byte field, float min, float max)[] ranges)
        {
            List<byte> bytes = new(declare) { (byte)ranges.Length };
            foreach ((byte field, float min, float max) in ranges)
            {
                bytes.Add(field);
                bytes.AddRange(LittleEndian(min));
                bytes.AddRange(LittleEndian(max));
            }
            return bytes.ToArray();
        }

        private static byte[] LittleEndian(float value)
        {
            byte[] b = BitConverter.GetBytes(value);
            if (!BitConverter.IsLittleEndian) Array.Reverse(b);
            return b;
        }

        private static LinkChannelDescription Decode(byte[] bytes)
        {
            Assert.That(LinkFrames.TryDecode(bytes, out LinkFrame frame), Is.True, "TryDecode");
            Assert.That(frame.Kind, Is.EqualTo(LinkKind.Declare));
            LinkDeclare declare = frame.Body as LinkDeclare;
            Assert.That(declare, Is.Not.Null);
            Assert.That(declare.Kind, Is.EqualTo(LinkFeedKind.Channel));
            Assert.That(declare.Name, Is.EqualTo("channel/Left/lights"));
            Assert.That(declare.Channel, Is.Not.Null);
            return declare.Channel;
        }

        [Test]
        public void S7a_TheClientOf02ReadsADescriptionWithRangesAndIgnoresThem()
        {
            Assert.That(LinkProtocol.Major, Is.EqualTo(0));
            Assert.That(LinkProtocol.Minor, Is.EqualTo(2), "this spike is about the 0.2 client");
            byte[] plain = ReadHex(Fixture);
            // "level" (index 1) from 0 to 1, "tint" (index 2) from 0 to 1, "fade" (index 3) from 0 to 40.
            byte[] ranged = WithRanges(plain, (1, 0f, 1f), (2, 0f, 1f), (3, 0f, 40f));
            Assert.That(ranged.Length, Is.EqualTo(plain.Length + 1 + 3 * 9));

            LinkChannelDescription expected = Decode(plain);
            LinkChannelDescription read = Decode(ranged);
            Debug.Log($"[S7a] fixture {plain.Length} bytes, with three ranges {ranged.Length}; description read: access {read.Access}, " +
                      $"streams {read.Streams}, schema '{read.Schema}', {read.Fields.Count} fields, valid {read.IsValid}, same {read.SameAs(expected)}");
            Assert.That(read.SameAs(expected), Is.True, "the same description");
            Assert.That(read.IsValid, Is.True);
            Assert.That(read.Fields.Count, Is.EqualTo(4));

            // Written again by the 0.2 client, the ranges are gone and the bytes are the fixture's.
            Assert.That(LinkFrames.Encode(new LinkFrame(LinkKind.Declare, new LinkDeclare { Kind = LinkFeedKind.Channel, Name = "channel/Left/lights", Channel = read })),
                Is.EqualTo(plain));
        }

        [Test]
        public void S7b_AnEmptyRangeBlockAndATruncatedOneAreReadToo()
        {
            byte[] plain = ReadHex(Fixture);
            LinkChannelDescription expected = Decode(plain);
            Assert.That(Decode(WithRanges(plain)).SameAs(expected), Is.True, "a count of 0");
            byte[] truncated = WithRanges(plain, (1, 0f, 1f));
            Array.Resize(ref truncated, truncated.Length - 3);
            Assert.That(Decode(truncated).SameAs(expected), Is.True, "a block cut short is ignored as well");
        }

        /// <summary>The fixture of 0.3 written by hand at M1 (<c>declare-channel-ranges</c>), when it is there, read by the 0.2 client.</summary>
        [Test]
        public void S7d_TheFixtureOf03IsReadAsTheDescriptionOf02()
        {
            string path = Path.Combine(Path.GetDirectoryName(Fixture)!, "declare-channel-ranges.hex");
            if (!File.Exists(path)) Assert.Ignore($"No {path} yet");
            byte[] plain = ReadHex(Fixture);
            byte[] ranged = ReadHex(path);
            Assert.That(ranged.Length, Is.GreaterThan(plain.Length));
            Assert.That(new ArraySegment<byte>(ranged, 0, plain.Length), Is.EqualTo(plain), "the 0.3 bytes begin with the 0.2 declaration");
            Assert.That(Decode(ranged).SameAs(Decode(plain)), Is.True);
        }

        /// <summary>The scripted hub of the client package (its hub in memory) takes such a declare from a peer.</summary>
        [Test]
        public void S7c_TheScriptedHubOf02AcceptsTheDeclare()
        {
            byte[] ranged = WithRanges(ReadHex(Fixture), (1, 0f, 1f), (3, 0f, 40f));
            ScriptedHub hub = new();
            ILinkTransport transport = hub.Create(new LinkHubAddress("127.0.0.1"));
            Handler handler = new();
            transport.Open(handler);
            hub.Pump();
            transport.Send(LinkFrames.Encode(new LinkFrame(LinkKind.Hello, new LinkHello { Name = "Left", Application = "S7", PeerKind = 0 })));
            hub.Pump();
            transport.Send(ranged);
            hub.Pump();
            ScriptedHub.Feed feed = hub.FindFeed("channel/Left/lights");
            Debug.Log($"[S7c] frames back to the peer {handler.Frames}; feed {(feed == null ? "none" : $"{feed.Id}, {feed.Channel?.Fields.Count} fields")}");
            Assert.That(feed, Is.Not.Null, "the scripted hub declared the channel");
            Assert.That(feed.Channel.SameAs(Decode(ReadHex(Fixture))), Is.True);
            transport.Close();
            hub.Pump();
        }

        private sealed class Handler : ILinkTransportHandler
        {
            public int Frames;
            public void OnOpen() { }
            public void OnFrame(ReadOnlySpan<byte> frame) => Frames++;
            public void OnClosed(string reason) { }
        }
    }
}
