using System;
using NUnit.Framework;
using Sonosthesia.Midi;
using Sonosthesia.Testing;

namespace Sonosthesia.Link.Tests
{
    /// <summary>
    /// Plan rule 9: once connected, receiving events, time and pongs and reading them on the main
    /// thread allocate nothing. Against the scripted hub; the hub's own encoding is done before
    /// the measured window.
    /// </summary>
    public class LinkAllocationTests
    {
        [Test]
        public void ReceivingAndReadingEventsAllocatesNothing()
        {
            ManualMidiClock clock = new(1_000_000);
            ScriptedHub hub = new(clock);
            using LinkClient client = new(new LinkClientSettings(), hub, clock);
            ScriptedHub.Feed keys = hub.AddFeed("midi/in/Keys", LinkFeedKind.Events);
            ScriptedHub.Feed time = hub.AddFeed("live/time", LinkFeedKind.Time);
            LinkEventsFeed input = client.SubscribeEvents("midi/in/*", 4096);
            LinkTimeFeed timeFeed = client.SubscribeTime("live/time");
            client.ConnectTo(new LinkHubAddress("x"));
            for (int i = 0; i < 4; i++)
            {
                hub.Pump();
                client.Update();
            }
            Assert.That(input.IsBound, Is.True);
            TimedMidiMessage[] buffer = new TimedMidiMessage[256];
            TimedMidiMessage[] batch = new TimedMidiMessage[8];
            LinkSegment segment = new(clock.Now, 0, 120, 0, 4, 4, LinkSegmentFlags.Playing);

            void Publish()
            {
                for (int f = 0; f < 32; f++)
                {
                    for (int i = 0; i < batch.Length; i++) batch[i] = new TimedMidiMessage(clock.Now, MidiMessage.NoteOn(0, 40 + i, 100));
                    hub.PublishEvents(keys, batch);
                }
                hub.PublishTime(time, segment);
            }

            // Warm up: every buffer and queue at its size.
            for (int round = 0; round < 3; round++)
            {
                Publish();
                hub.Pump();
                client.Update();
                input.Read(buffer);
            }
            int read = 0;
            long measured = long.MaxValue;
            for (int attempt = 0; attempt < 3 && measured > 0; attempt++)
            {
                Publish();
                read = 0;
                measured = Math.Min(measured, AllocationProbe.AllocatedBytes(() =>
                {
                    hub.Pump();
                    client.Update();
                    while (input.Read(buffer) is int n && n > 0) read += n;
                    timeFeed.TryGetSegment(clock.Now, out _);
                }));
            }
            Assert.That(read, Is.GreaterThanOrEqualTo(256));
            Assert.That(measured, Is.EqualTo(0), $"{measured} bytes for 256 messages and a time frame");
        }
    }
}
