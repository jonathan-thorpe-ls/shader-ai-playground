using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using C = Sonosthesia.Channels.ChannelSchemas.CollisionFields;

namespace Sonosthesia.Instrument.Tests
{
    /// <summary>
    /// The cost of the path from contacts to voices (plan M10, D18: measured and reported, with no
    /// budget). The hub steps on a manual clock with a number of live contacts whose fields change
    /// every frame, three ways: the two channels alone, with the gesture map, and with the map and
    /// the consumer (against a target that only counts, so the synth's own cost is not in it).
    /// The differences are the map's and the consumer's. Explicit: it is a measurement.
    /// </summary>
    [Explicit, Category("InstrumentPerformance")]
    public sealed class GestureCostTests : GestureFixture
    {
        private const int Frames = 600;
        private const int Repeats = 5;
        private static readonly int[] StreamCounts = { 1, 8, 32, 64 };

        private enum Path { Channels, Map, MapAndVoices }

        [Test]
        public void TheCostOfTheMapAndTheConsumerPerStreamAndPerFrame()
        {
            double[,] us = new double[StreamCounts.Length, 3];
            for (int s = 0; s < StreamCounts.Length; s++)
                foreach (Path path in Enum.GetValues(typeof(Path)))
                    us[s, (int)path] = Measure(StreamCounts[s], path);

            StringBuilder report = new();
            report.AppendLine($"Gesture path cost: µs per frame (best of {Repeats} runs of {Frames} frames), Editor, Edit Mode");
            report.AppendLine("streams  channels    map  voices   map/stream  voices/stream");
            for (int s = 0; s < StreamCounts.Length; s++)
            {
                int n = StreamCounts[s];
                double map = us[s, 1] - us[s, 0], voices = us[s, 2] - us[s, 1];
                report.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,7} {1,9:0.0} {2,6:0.0} {3,7:0.0} {4,12:0.00} {5,14:0.00}",
                    n, us[s, 0], map, voices, map / n, voices / n));
            }
            InstrumentReport.Write("Cost", report.ToString());
            Assert.That(us[StreamCounts.Length - 1, 2], Is.GreaterThan(0));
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
            if (path == Path.MapAndVoices)
            {
                GestureVoices voices = Add<GestureVoices>("voices");
                voices.Configure(Gestures, null, Keep(GestureVoicesTests.MakeResponse(GestureVoicesTests.Patch(GestureVoicesTests.ReedLead))));
                voices.TargetOverride = new CountingTarget();
                Enable(voices);
                voices.Refresh();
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

        private sealed class CountingTarget : IVoiceTarget
        {
            private int _next;
            public int Streamed;
            public bool IsReady => true;
            public void BeginStep(double previousStepTime, double stepTime) { }
            public int NoteOn(double time, float pitch, float velocity, ReadOnlySpan<VoiceOffset> shape) => ++_next;
            public void Stream(int voice, int destination, float value) => Streamed++;
            public void NoteOff(double time, int voice, ReadOnlySpan<VoiceOffset> release) { }
            public bool TryTakeLost(out int voice) { voice = -1; return false; }
        }
    }
}
