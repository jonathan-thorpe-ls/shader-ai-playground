using System;
using System.Collections.Generic;
using System.Net;
using NUnit.Framework;

namespace Sonosthesia.Link.Tests
{
    /// <summary>The protocol in C# against the fixtures written from the specification (plan §5.2), and its pieces.</summary>
    public class LinkProtocolTests
    {
        private static IEnumerable<string> Fixtures() => LinkFixtures.Names();

        [Test]
        public void TheFixturesAreThere()
        {
            Assert.That(new List<string>(LinkFixtures.Names()).Count, Is.GreaterThanOrEqualTo(22), $"fixtures in {LinkFixtures.Folder}");
        }

        [TestCaseSource(nameof(Fixtures))]
        public void DecodesTheFixture(string name)
        {
            byte[] bytes = LinkFixtures.Bytes(name);
            Assert.That(LinkFrames.TryDecode(bytes, out LinkFrame decoded), Is.True, "decode");
            Assert.That(LinkFixtures.Describe(decoded), Is.EqualTo(LinkFixtures.Describe(LinkFixtures.Frame(name))));
        }

        [TestCaseSource(nameof(Fixtures))]
        public void EncodesTheFixture(string name)
        {
            byte[] expected = LinkFixtures.Bytes(name);
            byte[] encoded = LinkFrames.Encode(LinkFixtures.Frame(name));
            Assert.That(BitConverter.ToString(encoded), Is.EqualTo(BitConverter.ToString(expected)));
        }

        [Test]
        public void SkipsAnUnknownKindAndIgnoresBytesAfterTheFields()
        {
            byte[] unknown = { 0x7E, 0, 0, 0, 0, 0, 0, 0, 1, 2, 3 };
            Assert.That(LinkFrames.TryDecode(unknown, out LinkFrame f), Is.True);
            Assert.That(f.Body, Is.InstanceOf<LinkUnknown>());

            byte[] ping = LinkFixtures.Bytes("clock/ping");
            byte[] longer = new byte[ping.Length + 5];
            ping.CopyTo(longer, 0);
            Assert.That(LinkFrames.TryDecode(longer, out LinkFrame p), Is.True);
            Assert.That(((LinkPing)p.Body).PeerTime, Is.EqualTo(123456789));
        }

        [Test]
        public void RefusesAHelloWithoutTheMagicAndAShortFrame()
        {
            byte[] hello = LinkFixtures.Bytes("connection/hello");
            hello[8] ^= 0xFF;
            Assert.That(LinkFrames.TryDecode(hello, out _), Is.False);
            Assert.That(LinkFrames.TryDecode(new byte[] { 0x10, 0, 0, 0, 0, 0, 0, 0, 1, 2 }, out _), Is.False, "a ping cut short");
        }

        [Test]
        public void ReadsTheMixedEventsAsTheMidiSectionWould()
        {
            LinkFrames.TryDecode(LinkFixtures.Bytes("events/mixed-and-skipped"), out LinkFrame f);
            LinkEvents e = (LinkEvents)f.Body;
            Assert.That(e.Records.Count, Is.EqualTo(3));
            Assert.That(e.Records[1].Length, Is.EqualTo(4), "type 5 has four words");
            Assert.That(e.Records[2].Length, Is.EqualTo(2), "sysex has two");
        }

        [TestCase("midi/in/*", "midi/in/Keystation", true)]
        [TestCase("midi/in/*", "midi/in", false)]
        [TestCase("midi/in/*", "midi/in/a/b", false)]
        [TestCase("live/**", "live/time", true)]
        [TestCase("live/**", "live", true)]
        [TestCase("**", "anything/at/all", true)]
        [TestCase("tracks/*/name", "tracks/0/name", true)]
        [TestCase("tracks/*/name", "tracks/0/mute", false)]
        [TestCase("tracks/**/playing", "tracks/0/clips/2/playing", true)]
        [TestCase("live/state", "live/state", true)]
        [TestCase("live/state", "live/time", false)]
        public void MatchesPatterns(string pattern, string name, bool matches)
        {
            Assert.That(LinkPatterns.Matches(pattern, name), Is.EqualTo(matches));
        }

        [Test]
        public void MatchesTheAncestorsOfAPart()
        {
            Assert.That(LinkPatterns.MatchesPrefix("tracks/*/name", "tracks"), Is.True);
            Assert.That(LinkPatterns.MatchesPrefix("tracks/*/name", "tracks/3"), Is.True);
            Assert.That(LinkPatterns.MatchesPrefix("tracks/*/name", "scenes"), Is.False);
        }

        [Test]
        public void ComputesBeatBarAndTimeFromASegment()
        {
            LinkSegment s = new(1_000_000, 16.0, 120.0, 0.0, 4, 4, LinkSegmentFlags.Playing);
            Assert.That(s.BeatAt(1_500_000), Is.EqualTo(17.0).Within(1e-9));
            Assert.That(s.TimeOf(18.0), Is.EqualTo(2_000_000));
            Assert.That(s.BarAt(17.0), Is.EqualTo(4));
            Assert.That(s.PositionInBar(17.5), Is.EqualTo(1.5).Within(1e-9));
            LinkSegment waltz = new(0, 32.0, 90.0, 32.0, 3, 4, LinkSegmentFlags.Playing);
            Assert.That(waltz.BarLength, Is.EqualTo(3.0));
            Assert.That(waltz.BarAt(38.5), Is.EqualTo(2));
            LinkSegment stopped = new(0, 8.0, 120.0, 0.0, 4, 4, 0);
            Assert.That(stopped.BeatAt(10_000_000), Is.EqualTo(8.0));
        }

        [Test]
        public void MergesTimelinesAsTheSpecificationSays()
        {
            LinkTimeline t = new();
            t.Merge(new[] { Seg(0, 0), Seg(8_000_000, 16), Seg(16_000_000, 32) });
            Assert.That(t.Count, Is.EqualTo(3));
            // A later frame replaces every segment not before its first.
            t.Merge(new[] { Seg(6_000_000, 12, LinkSegmentFlags.Jump) });
            Assert.That(t.Count, Is.EqualTo(2));
            Assert.That(t.Jumps, Is.EqualTo(1));
            Assert.That(t.TryAt(7_000_000, out LinkSegment at), Is.True);
            Assert.That(at.Time, Is.EqualTo(6_000_000));
            Assert.That(t.TryNextAfter(1_000_000, out LinkSegment next), Is.True);
            Assert.That(next.Time, Is.EqualTo(6_000_000));
        }

        private static LinkSegment Seg(long time, double beat, byte extra = 0) => new(time, beat, 120.0, 0.0, 4, 4, (byte)(LinkSegmentFlags.Playing | extra));

        [Test]
        public void SummarisesDelaysByNearestRank()
        {
            LinkDelaySamples s = new(128);
            for (int i = 1; i <= 100; i++) s.Add(i);
            LinkDelaySummary sum = s.Summarise(true);
            Assert.That(sum.Count, Is.EqualTo(100));
            Assert.That(sum.Median, Is.EqualTo(50));
            Assert.That(sum.P99, Is.EqualTo(99));
            Assert.That(sum.Worst, Is.EqualTo(100));
            Assert.That(s.Summarise(false).Count, Is.EqualTo(0));
        }

        [TestCase("192.168.1.5", "192.168.1.5", 47400, "/link")]
        [TestCase("studio.local:5000", "studio.local", 5000, "/link")]
        [TestCase("ws://10.0.0.2:47401/link", "10.0.0.2", 47401, "/link")]
        public void ParsesTypedAddresses(string text, string host, int port, string path)
        {
            Assert.That(LinkHubAddress.TryParse(text, out LinkHubAddress a), Is.True);
            Assert.That(a.Host, Is.EqualTo(host));
            Assert.That(a.Port, Is.EqualTo(port));
            Assert.That(a.Path, Is.EqualTo(path));
            Assert.That(LinkHubAddress.TryParse("", out _), Is.False);
        }

        [Test]
        public void ReadsADnsSdAnswer()
        {
            // An answer as mdns-sd sends it: PTR, then SRV, TXT and A in the additional section.
            List<byte> m = new() { 0, 0, 0x84, 0, 0, 0, 0, 1, 0, 0, 0, 3 };
            int service = m.Count;
            Name(m, "_sonosthesia", "_tcp", "local");
            Rr(m, 12, 4500, Bytes(b => { b.Add(6); b.AddRange(System.Text.Encoding.ASCII.GetBytes("Studio")); b.Add(0xC0); b.Add((byte)service); }));
            int instance = m.Count;
            m.Add(6);
            m.AddRange(System.Text.Encoding.ASCII.GetBytes("Studio"));
            m.Add(0xC0);
            m.Add((byte)service);
            Rr(m, 33, 120, Bytes(b => { b.AddRange(new byte[] { 0, 0, 0, 0, 0xB9, 0x28 }); Label(b, "host"); Label(b, "local"); b.Add(0); }), false);
            m.Add(0xC0);
            m.Add((byte)instance);
            Rr(m, 16, 4500, Bytes(b => { Txt(b, "v=0.1"); Txt(b, "id=0123456789abcdef"); Txt(b, "path=/link"); }), false);
            Name(m, "host", "local");
            Rr(m, 1, 120, new byte[] { 192, 168, 1, 20 }, false);

            DnsSdBrowser browser = new();
            browser.Parse(m.ToArray(), m.Count, IPAddress.Parse("192.168.1.20"));
            List<LinkHubInfo> hubs = new();
            browser.CopyHubs(hubs);
            Assert.That(hubs.Count, Is.EqualTo(1));
            Assert.That(hubs[0].Name, Is.EqualTo("Studio"));
            Assert.That(hubs[0].Address.Host, Is.EqualTo("192.168.1.20"));
            Assert.That(hubs[0].Address.Port, Is.EqualTo(47400));
            Assert.That(hubs[0].Version, Is.EqualTo("0.1"));
            Assert.That(hubs[0].Id, Is.EqualTo("0123456789abcdef"));
        }

        private static byte[] Bytes(Action<List<byte>> fill)
        {
            List<byte> b = new();
            fill(b);
            return b.ToArray();
        }

        private static void Label(List<byte> b, string label)
        {
            b.Add((byte)label.Length);
            b.AddRange(System.Text.Encoding.ASCII.GetBytes(label));
        }

        private static void Txt(List<byte> b, string kv) => Label(b, kv);

        private static void Name(List<byte> m, params string[] labels)
        {
            foreach (string l in labels) Label(m, l);
            m.Add(0);
        }

        /// <summary>Type, class IN, TTL, data; the name is already written.</summary>
        private static void Rr(List<byte> m, ushort type, uint ttl, byte[] data, bool unused = true)
        {
            m.Add((byte)(type >> 8));
            m.Add((byte)type);
            m.Add(0);
            m.Add(1);
            m.Add((byte)(ttl >> 24));
            m.Add((byte)(ttl >> 16));
            m.Add((byte)(ttl >> 8));
            m.Add((byte)ttl);
            m.Add((byte)(data.Length >> 8));
            m.Add((byte)data.Length);
            m.AddRange(data);
        }
    }
}
