using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Channels;
using UnityEngine;
using F = Sonosthesia.ProcGeo.Channels.SurfaceTouchSchema.Fields;

namespace Sonosthesia.ProcGeo.Channels.Tests
{
    /// <summary>
    /// The cost of the bridge per stream (Reactive Geometry Phase 9 M13, plan §5.8), measured as the
    /// Virtual Instrument measured its gesture map: the hub stepped on a manual clock with live
    /// touches whose changing fields (depth, slide speed) change every frame, two ways: a writer
    /// that sets them itself (the channel alone), and the source, told of each change as the reader
    /// tells it and writing them in its tick. The difference is the bridge's: the listener's queue
    /// and the writing. Best of five runs of 600 frames, Edit Mode. Explicit; a measurement, with
    /// no budget. Report in <c>Temp/ProcGeoPerformance/bridge_cost.txt</c>.
    /// </summary>
    public sealed class SurfaceTouchCostTests
    {
        private const int Frames = 600;
        private const int Repeats = 5;
        private static readonly int[] StreamCounts = { 1, 8, 32, 64 };

        [Test, Explicit("A measurement: run with the ProcGeoPerformance category."), Category("ProcGeoPerformance")]
        public void TheCostOfTheBridgePerStreamAndPerFrame()
        {
            StringBuilder report = new();
            report.AppendLine($"surfaceTouch bridge: µs per frame (best of {Repeats} runs of {Frames} frames), Editor, Edit Mode, " +
                $"{SystemInfo.graphicsDeviceName}, Unity {Application.unityVersion}");
            report.AppendLine("streams  channel alone  with the source  bridge  bridge/stream");
            double last = 0;
            foreach (int streams in StreamCounts)
            {
                double alone = Best(streams, false), source = Best(streams, true);
                double bridge = source - alone;
                last = bridge;
                report.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,7} {1,14:0.0} {2,16:0.0} {3,7:0.0} {4,14:0.00}",
                    streams, alone, source, bridge, bridge / streams));
            }
            Directory.CreateDirectory("Temp/ProcGeoPerformance");
            File.AppendAllText("Temp/ProcGeoPerformance/bridge_cost.txt", report + "\n");
            TestContext.WriteLine(report.ToString());
            Assert.That(last, Is.GreaterThan(0), "the source costs something");
        }

        private static double Best(int streams, bool withSource)
        {
            double best = double.MaxValue;
            for (int r = 0; r < Repeats; r++)
                best = Math.Min(best, Run(streams, withSource));
            return best;
        }

        private static double Run(int streams, bool withSource)
        {
            using SurfaceTouchTestRig rig = new(withSource: withSource, streams: Math.Max(16, streams * 2));
            rig.Recording = false;
            Assert.That(rig.Channel.Schema.TryGetHandle(F.Depth, out ChannelFieldHandle depth), Is.True);
            Assert.That(rig.Channel.Schema.TryGetHandle(F.SlideSpeed, out ChannelFieldHandle slide), Is.True);
            ContactTouch[] touches = new ContactTouch[streams];
            StreamId[] ids = new StreamId[streams];
            ChannelWriter writer = default;
            IContactTouchListener listener = rig.Source;
            if (withSource)
            {
                rig.Source.Timing = SurfaceTouchTiming.Soonest;
                rig.Source.LongestLife = 0f;
                for (int i = 0; i < streams; i++)
                {
                    touches[i] = new ContactTouch
                    {
                        Slot = i, Sequence = 1, Kind = ContactSphereKind.Free, Radius = 0.05f, Mass = 1f,
                        Colour = Color.white, Normal = Vector3.up, Point = Vector3.up, RestPoint = Vector3.up,
                        ApproachSpeed = 2f, Impulse = 1f, State = ContactTouchState.InContact,
                    };
                    listener.TouchBegan(touches[i]);
                }
            }
            else
            {
                writer = rig.Channel.CreateWriter(rig);
                for (int i = 0; i < streams; i++)
                    ids[i] = writer.Begin();
            }
            for (int f = 0; f < 60; f++) Frame(f);
            Assert.That(rig.Channel.LiveCount, Is.EqualTo(streams), "every stream live");

            Stopwatch watch = Stopwatch.StartNew();
            for (int f = 0; f < Frames; f++) Frame(f);
            watch.Stop();
            Assert.That(rig.Channel.LiveCount, Is.EqualTo(streams), "every stream still live");
            if (!withSource) writer.Release();
            return watch.Elapsed.TotalMilliseconds * 1000.0 / Frames;

            void Frame(int f)
            {
                float phase = f * 0.05f;
                for (int i = 0; i < streams; i++)
                {
                    float x = phase + i;
                    float d = 0.01f + 0.005f * MathF.Sin(x), s = 0.2f + 0.2f * MathF.Sin(x * 0.7f);
                    if (withSource)
                    {
                        touches[i].Depth = d;
                        touches[i].SlideSpeed = s;
                        listener.TouchChanged(touches[i]);
                    }
                    else
                    {
                        writer.Set(ids[i], depth, d);
                        writer.Set(ids[i], slide, s);
                    }
                }
                rig.Idle();
            }
        }
    }
}
