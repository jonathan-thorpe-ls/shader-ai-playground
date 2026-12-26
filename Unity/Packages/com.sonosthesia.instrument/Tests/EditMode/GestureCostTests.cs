using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Channels;
using C = Sonosthesia.Channels.ChannelSchemas.CollisionFields;

namespace Sonosthesia.Instrument.Tests
{
    /// <summary>
    /// The cost of the gesture map (measured and reported, with no budget). The hub steps on a manual
    /// clock with a number of live contacts whose fields change every frame, two ways: the two channels
    /// alone, and with the map; the difference is the map's. <see cref="SoundChannelCostTests"/> measures
    /// what follows, from gestures to voices. Explicit: it is a measurement.
    /// </summary>
    [Explicit, Category("InstrumentPerformance")]
    public sealed class GestureCostTests : GestureFixture
    {
        private const int Frames = 600;
        private const int Repeats = 5;
        private static readonly int[] StreamCounts = { 1, 8, 32, 64 };

        private enum Path { Channels, Map }

        [Test]
        public void TheCostOfTheMapPerStreamAndPerFrame()
        {
            double[,] us = new double[StreamCounts.Length, 2];
            for (int s = 0; s < StreamCounts.Length; s++)
                foreach (Path path in Enum.GetValues(typeof(Path)))
                    us[s, (int)path] = Measure(StreamCounts[s], path);

            StringBuilder report = new();
            report.AppendLine($"Gesture map cost: µs per frame (best of {Repeats} runs of {Frames} frames), Editor, Edit Mode");
            report.AppendLine("streams  channels    map   map/stream");
            for (int s = 0; s < StreamCounts.Length; s++)
            {
                int n = StreamCounts[s];
                double map = us[s, 1] - us[s, 0];
                report.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,7} {1,9:0.0} {2,6:0.0} {3,12:0.00}",
                    n, us[s, 0], map, map / n));
            }
            InstrumentReport.Write("Cost", report.ToString());
            Assert.That(us[StreamCounts.Length - 1, 1], Is.GreaterThan(0));
        }

        private double Measure(int streams, Path path)
        {
            double best = double.MaxValue;
            for (int r = 0; r < Repeats; r++)
            {
                TearDownGesture();
                TearDownFixture();
                SetUpFixture();
                SetUpGesture();
                best = Math.Min(best, Run(streams, path));
            }
            return best;
        }

        private double Run(int streams, Path path)
        {
            int capacity = Math.Max(16, streams * 2);
            if (path == Path.Channels)
            {
                MakeHub(Row(Contacts, "", capacity, capacity, schema: ChannelSchemas.CollisionName),
                    Row(Gestures, "", capacity, capacity, schema: GestureSchema.Name));
                Contact = Writer(Contacts);
                Hub.ManualTime = Now + Frame;
            }
            else
            {
                Build(ChannelSchemas.CollisionName, Keep(GestureMappings.DefaultCollision()), capacity);
            }

            ChannelFieldHandle momentum = In(C.Momentum), force = In(C.Force), slide = In(C.SlideSpeed), incidence = In(C.Incidence);
            StreamId[] ids = new StreamId[streams];
            for (int i = 0; i < streams; i++)
                ids[i] = BeginContact((C.Momentum, 0.1f), (C.Incidence, 1f), (C.Force, 1f));
            for (int f = 0; f < 60; f++) Frame_(f);

            Stopwatch watch = Stopwatch.StartNew();
            for (int f = 0; f < Frames; f++) Frame_(f);
            watch.Stop();
            return watch.Elapsed.TotalMilliseconds * 1000.0 / Frames;

            void Frame_(int f)
            {
                float phase = f * 0.05f;
                for (int i = 0; i < streams; i++)
                {
                    float x = phase + i;
                    Contact.Set(ids[i], momentum, 0.1f + 0.05f * MathF.Sin(x));
                    Contact.Set(ids[i], force, 2f + MathF.Sin(x * 1.3f));
                    Contact.Set(ids[i], slide, 0.2f + 0.2f * MathF.Sin(x * 0.7f));
                    Contact.Set(ids[i], incidence, 0.8f);
                }
                StepQuiet(Now += Frame);
                Hub.ManualTime = Now + Frame;
            }
        }
    }
}
