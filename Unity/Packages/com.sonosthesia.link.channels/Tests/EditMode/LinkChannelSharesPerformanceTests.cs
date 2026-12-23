using System;
using System.Diagnostics;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Link.Tests;
using Sonosthesia.Testing;
using UnityEngine;

namespace Sonosthesia.Link.Channels.Tests
{
    /// <summary>
    /// Spike S2 (plan §8): what a step of the bridge costs for 10 and 100 streams of
    /// <c>touch</c> at the cap of 100 frames a second, every field demanded and six. Each step
    /// changes every changing field of every stream, so every step sends a set of each. The
    /// cost is the frame of a shared channel less the same frame unshared, measured on the
    /// same rig; the bytes are what the tap counted.
    /// </summary>
    [Explicit, Category(LinkProbe.Category)]
    public sealed class LinkChannelSharesPerformanceTests
    {
        private const double Step = 0.01;
        private const int Frames = 500;

        private static readonly int[] Six = { 0, 3, 4, 5, 20, 26 };

        [TestCase(10, true)]
        [TestCase(10, false)]
        [TestCase(100, true)]
        [TestCase(100, false)]
        public void S2_TheCostOfAStepOfTouch(int streams, bool everyField)
        {
            (double shared, long bytes, int frames, long allocated) = Run(streams, everyField, true);
            (double alone, _, _, _) = Run(streams, everyField, false);
            double perStep = (shared - alone) / Frames;
            string what = everyField ? "every field (27)" : "six fields";
            string line = LinkProbe.Report(
                FormattableString.Invariant($"{streams} touch streams, {what} at 100 frames a second: ") +
                FormattableString.Invariant($"bridge {perStep * 1e6:0.0} µs a step (shared {shared / Frames * 1e6:0.0}, unshared {alone / Frames * 1e6:0.0}), ") +
                FormattableString.Invariant($"{bytes / (double)Math.Max(1, frames):0} bytes a frame, {bytes / (Frames * Step) / 1024:0.0} KiB/s, allocated {allocated} bytes"));
            Assert.That(line, Is.Not.Empty);
            Assert.That(frames, Is.EqualTo(Frames));
            Assert.That(allocated, Is.EqualTo(0));
        }

        private static (double seconds, long bytes, int frames, long allocated) Run(int streams, bool everyField, bool share)
        {
            ChannelDeclaration[] declarations = { new("touch", ChannelSchemas.TouchName, "", 128, 128) };
            using ShareRig rig = share
                ? new ShareRig(declarations, new LinkChannelShares.Row("touch", LinkShareAccess.Readable))
                : new ShareRig(declarations);
            TapFactory tap = new(rig.Hub);
            rig.Connection.Client.Transports = tap;
            rig.Connection.Restart();
            rig.Frames(3, Step);
            if (share)
            {
                ScriptedHub.Feed f = rig.Feed("touch");
                if (everyField) rig.Hub.DemandAll(f, 100);
                else rig.Hub.Demand(f, true, 100, Six);
                rig.Frames(2, Step);
                Assert.That(rig.Shares.ShareAt(0).Wanted, Is.True);
            }
            ControlChannel channel = rig.Channel("touch");
            ChannelSchema schema = channel.Schema;
            ChannelWriter w = channel.CreateWriter(rig);
            StreamId[] ids = new StreamId[streams];
            rig.Frame(rig.Time + Step, () =>
            {
                for (int s = 0; s < streams; s++) ids[s] = w.Begin();
            });
            int changing = 0;
            ChannelFieldHandle[] handles = new ChannelFieldHandle[schema.FieldCount];
            for (int i = 0; i < schema.FieldCount; i++)
                if (schema[i].Mode == ChannelFieldMode.Changing)
                    handles[changing++] = schema[i].Handle;
            float[] values = new float[4];
            Action<int> write = k =>
            {
                for (int s = 0; s < streams; s++)
                for (int h = 0; h < changing; h++)
                {
                    ChannelFieldHandle handle = handles[h];
                    for (int x = 0; x < handle.Width; x++) values[x] = k * 0.001f + s + x * 0.1f;
                    w.Set(ids[s], handle, new ReadOnlySpan<float>(values, 0, handle.Width));
                }
            };
            tap.Last.Tapped = true;
            rig.Frames(50, Step, write);
            tap.Last.StreamsBytes = 0;
            tap.Last.StreamsSent = 0;
            Stopwatch watch = Stopwatch.StartNew();
            rig.Frames(Frames, Step, write);
            watch.Stop();
            long bytes = tap.Last.StreamsBytes;
            int sent = tap.Last.StreamsSent;
            // The recorder counts the Editor's own threads too: short windows, the smallest of a few.
            long allocated = AllocationProbe.SteadyAllocation(() => rig.Frames(20, Step, write), 5);
            return (watch.Elapsed.TotalSeconds, bytes, sent, share ? allocated : 0);
        }
    }
}
