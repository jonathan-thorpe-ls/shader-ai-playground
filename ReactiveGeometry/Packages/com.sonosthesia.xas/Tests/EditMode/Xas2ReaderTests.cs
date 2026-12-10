using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;

namespace Sonosthesia.Xas.Tests
{
    /// <summary>
    /// Properties of the reader the reference values do not cover: results
    /// depend on the time asked alone, evaluation does not allocate, durations
    /// parse, and filters and ranges select what they say.
    /// </summary>
    public sealed class Xas2ReaderTests
    {
        [Test]
        public void Durations_Parse()
        {
            Assert.That(Xas2Duration.Parse("8 s"), Is.EqualTo(new Xas2Duration(8)));
            Assert.That(Xas2Duration.Parse("120 ms"), Is.EqualTo(new Xas2Duration(120 * 0.001)));
            Assert.That(Xas2Duration.Parse("1/2 beat"), Is.EqualTo(new Xas2Duration(0.5, Xas2Unit.Beat)));
            Assert.That(Xas2Duration.Parse("2 bars"), Is.EqualTo(new Xas2Duration(2, Xas2Unit.Bar)));
            Assert.That(Xas2Duration.Parse("3 pulses"), Is.EqualTo(new Xas2Duration(3, Xas2Unit.Pulse)));
            Assert.That(Xas2Duration.Parse("1 phrase"), Is.EqualTo(new Xas2Duration(1, Xas2Unit.Phrase)));
            Assert.That(Xas2Duration.Parse("1/4 section"), Is.EqualTo(new Xas2Duration(0.25, Xas2Unit.Section)));
            Assert.That(Xas2Duration.Parse("0.04"), Is.EqualTo(new Xas2Duration(0.04)));
            Assert.That(Xas2Duration.Parse("0.5beat"), Is.EqualTo(new Xas2Duration(0.5, Xas2Unit.Beat)));

            foreach (string canonical in new[] { "0.04s", "0.5beat", "2bar", "0.125section", "0s" })
                Assert.That(Xas2Duration.Parse(canonical).ToString(), Is.EqualTo(canonical));

            foreach (string bad in new[] { "", "fast", "-1 s", "1 parsec", "1/0 beat", "1,5 s", "s" })
                Assert.That(Xas2Duration.TryParse(bad, out _), Is.False, bad);
        }

        [Test]
        public void Curves_StartAndEndWhereTheSpecificationSays()
        {
            foreach (Xas2Curve curve in (Xas2Curve[])Enum.GetValues(typeof(Xas2Curve)))
            {
                Assert.That(Xas2Ops.Rise(0, curve), Is.EqualTo(0).Within(1e-12), curve.ToString());
                Assert.That(Xas2Ops.Rise(1, curve), Is.EqualTo(1).Within(1e-12), curve.ToString());
                Assert.That(Xas2Ops.Fall(0, curve), Is.EqualTo(1).Within(1e-12), curve.ToString());
                Assert.That(Xas2Ops.Fall(1, curve), Is.EqualTo(0).Within(1e-12), curve.ToString());
                Assert.That(Xas2Ops.Rise(-1, curve), Is.EqualTo(0).Within(1e-12), "clamped below");
                Assert.That(Xas2Ops.Rise(2, curve), Is.EqualTo(1).Within(1e-12), "clamped above");
                double previous = 0;
                for (int step = 1; step <= 20; step++)
                {
                    double value = Xas2Ops.Rise(step / 20.0, curve);
                    Assert.That(value, Is.GreaterThan(previous), $"{curve} rises");
                    previous = value;
                }
            }
            Assert.That(Xas2Ops.Rise(0.5, Xas2Curve.EaseInOut), Is.EqualTo(0.5).Within(1e-12));
            Assert.That(Xas2Ops.Rise(0.5, Xas2Curve.EaseIn), Is.EqualTo(0.25).Within(1e-12));
            Assert.That(Xas2Ops.Rise(0.5, Xas2Curve.EaseOut), Is.EqualTo(0.75).Within(1e-12));
        }

        [Test]
        public void Filters_SelectByChannelLabelAndLeastValue()
        {
            Xas2File file = Xas2Fixture.File_;
            Xas2Events hits = file.GetEvents("drums.hits");
            Xas2EventStreamInfo info = hits.Info;

            Assert.That(Xas2EventFilter.TryCreate(info, null, new[] { "kick" }, null, out Xas2EventFilter kick,
                out _), Is.True);
            Xas2EventView kicks = file.GetView("drums.hits", kick);
            Assert.That(kicks.Count, Is.GreaterThan(0).And.LessThan(hits.Count));
            for (int index = 0; index < kicks.Count; index++)
                Assert.That(info.Labels[kicks.Label(index)], Is.EqualTo("kick"));
            Assert.That(file.GetView("drums.hits", kick), Is.SameAs(kicks), "one view per distinct filter");

            Assert.That(Xas2EventFilter.TryCreate(info, null, new[] { "kick", "snare" }, null,
                out Xas2EventFilter both, out _), Is.True);
            Assert.That(Xas2EventFilter.TryCreate(info, null, new[] { "snare", "kick" }, null,
                out Xas2EventFilter reversed, out _), Is.True);
            Assert.That(file.GetView("drums.hits", reversed), Is.SameAs(file.GetView("drums.hits", both)),
                "the order of names does not matter");
            Assert.That(file.GetView("drums.hits", both).Count, Is.GreaterThan(kicks.Count));

            int weight = info.AttributeIndex("weight");
            Assert.That(Xas2EventFilter.TryCreate(info, null, null,
                new[] { new KeyValuePair<string, float>("weight", 2f) }, out Xas2EventFilter heavy, out _), Is.True);
            Xas2EventView heavyHits = file.GetView("drums.hits", heavy);
            Assert.That(heavyHits.Count, Is.GreaterThan(0).And.LessThan(hits.Count));
            for (int index = 0; index < heavyHits.Count; index++)
                Assert.That(heavyHits.Attribute(index, weight), Is.GreaterThanOrEqualTo(2f));

            Assert.That(file.GetView("drums.hits").Count, Is.EqualTo(hits.Count));
            Assert.That(file.GetView("drums.hits", Xas2EventFilter.None), Is.SameAs(file.GetView("drums.hits")));

            Assert.That(Xas2EventFilter.TryCreate(info, null, new[] { "cowbell" }, null, out _, out string error),
                Is.False);
            Assert.That(error, Does.Contain("cowbell").And.Contain("kick"), "the error lists what the stream has");
            Assert.That(Xas2EventFilter.TryCreate(info, new[] { "left" }, null, null, out _, out error), Is.False);
            Assert.That(error, Does.Contain("no channel 'left'"));
            Assert.That(Xas2EventFilter.TryCreate(info, null, null,
                new[] { new KeyValuePair<string, float>("loudness", 1f) }, out _, out error), Is.False);
            Assert.That(error, Does.Contain("no attribute 'loudness'"));
        }

        [Test]
        public void ViewSearches_AgreeWithALinearScan()
        {
            Xas2File file = Xas2Fixture.File_;
            foreach (string name in new[] { "mix.onsets", "bass.notes", "layers.active", "structure.sections" })
            {
                Xas2EventView view = file.GetView(name);
                var random = new Random(11);
                int cursor = 0;
                for (int step = 0; step < 400; step++)
                {
                    // On a start, just around one, and anywhere.
                    double t = step % 3 == 0 && view.Count > 0
                        ? view.Start(random.Next(view.Count)) + (step % 2 == 0 ? 0 : 1e-9 * (random.Next(3) - 1))
                        : random.NextDouble() * (file.Duration + 2) - 1;
                    int atOrBefore = 0, before = 0, firstActive = view.Count;
                    for (int index = 0; index < view.Count; index++)
                    {
                        if (view.Start(index) <= t) atOrBefore++;
                        if (view.Start(index) < t) before++;
                    }
                    for (int index = view.Count - 1; index >= 0; index--)
                        if (view.End(index) > t)
                            firstActive = index;
                    Assert.That(view.CountAtOrBefore(t), Is.EqualTo(atOrBefore), $"{name} t={t:R}");
                    Assert.That(view.CountAtOrBefore(t, ref cursor), Is.EqualTo(atOrBefore), $"{name} cursor t={t:R}");
                    Assert.That(view.CountBefore(t), Is.EqualTo(before), $"{name} t={t:R}");
                    Assert.That(view.FirstPossiblyActive(t), Is.LessThanOrEqualTo(firstActive), $"{name} t={t:R}");
                }
            }
        }

        [Test]
        public void EnvelopeRange_SeesOnlyTheRecordsItIsGiven()
        {
            Xas2File file = Xas2Fixture.File_;
            Xas2EventView view = file.GetView("drums.hits");
            Xas2EnvelopeSpec spec = Xas2EnvelopeSpec.Default;
            spec.Decay = new Xas2Duration(0.4);
            var envelope = new Xas2Envelope(file, view, spec);

            int low = view.Count / 3, high = 2 * view.Count / 3;
            double before = view.Start(low - 1) + 0.01;
            Assume.That(view.Start(low) - view.Start(low - 1), Is.GreaterThan(0.02));
            Assert.That(envelope.Evaluate(before), Is.GreaterThan(0));
            Assert.That(envelope.Evaluate(before, low, high), Is.EqualTo(0), "a record before the range is not seen");
            double inside = view.Start(low) + 0.01;
            Assert.That(envelope.Evaluate(inside, low, high), Is.GreaterThan(0));
            Assert.That(envelope.Evaluate(inside, low, high), Is.EqualTo(envelope.Contribution(low, inside)).Within(1e-12));

            double rateAll = Xas2Ops.Rate(file, view, inside, new Xas2Duration(2.0), Xas2Alignment.Trailing);
            double rateRange = Xas2Ops.Rate(file, view, inside, new Xas2Duration(2.0), Xas2Alignment.Trailing, low, high);
            Assert.That(rateAll, Is.GreaterThan(rateRange));
            Assert.That(rateRange, Is.EqualTo(0.5), "one record of the range in the last two seconds");
        }

        private static List<Func<double, double>> Queries(Xas2File file)
        {
            Xas2Component loudness = file.GetComponent("mix.loudness");
            Xas2Component phase = file.GetComponent("bar.phase");
            Xas2Component spectrum = file.GetComponent("mix.spectrum");
            Xas2EventView hits = file.GetView("drums.hits");
            Xas2EventView sections = file.GetView("structure.sections");
            Xas2EventView bars = file.GetView("bar.bars");

            var trailing = new Xas2Window(file, loudness, 0, new Xas2WindowSpec { Width = new Xas2Duration(0.3) });
            var musical = new Xas2Window(file, loudness, 0, new Xas2WindowSpec
            {
                Width = new Xas2Duration(2, Xas2Unit.Beat), Alignment = Xas2Alignment.Centred,
                Shape = Xas2Shape.Gaussian
            });
            var slope = new Xas2Window(file, loudness, 0, new Xas2WindowSpec
            {
                Width = new Xas2Duration(0.5), Shape = Xas2Shape.Triangular, Statistic = Xas2Statistic.Slope,
                Offset = 0.1
            });
            var maximum = new Xas2Window(file, spectrum, 3, new Xas2WindowSpec
            {
                Width = new Xas2Duration(1, Xas2Unit.Bar), Alignment = Xas2Alignment.Leading,
                Statistic = Xas2Statistic.Maximum
            });
            Xas2EnvelopeSpec spec = Xas2EnvelopeSpec.Default;
            spec.Attack = new Xas2Duration(0.25, Xas2Unit.Beat);
            spec.LeadIsAttack = true;
            spec.Decay = new Xas2Duration(0.5, Xas2Unit.Beat);
            spec.DecayCurve = Xas2Curve.Exponential;
            spec.ScaleAttribute = hits.Events.Info.AttributeIndex("velocity");
            spec.Combine = Xas2Combine.Sum;
            var envelope = new Xas2Envelope(file, hits, spec);
            var approach = new Xas2Envelope(file, bars, Xas2EnvelopeSpec.Approach(
                new Xas2Duration(1, Xas2Unit.Bar), Xas2Curve.EaseIn, new Xas2Duration(0.1), Xas2Curve.EaseOut));
            int segmentCursor = 0;

            return new List<Func<double, double>>
            {
                t => loudness.Sample(t),
                t => phase.Sample(t),
                t => spectrum.Sample(t, 5),
                trailing.Evaluate,
                musical.Evaluate,
                slope.Evaluate,
                maximum.Evaluate,
                envelope.Evaluate,
                approach.Evaluate,
                t => Xas2Ops.Rate(file, hits, t, new Xas2Duration(1, Xas2Unit.Bar), Xas2Alignment.Centred),
                t => Xas2Ops.SincePrevious(file, hits, t, Xas2Unit.Beat),
                t => Xas2Ops.UntilNext(file, bars, t),
                t => Xas2Ops.SegmentAt(sections, t, ref segmentCursor),
                t => Xas2Ops.Progress(sections, t),
                t => Xas2Ops.Span(file.GetPosition(Xas2Unit.Bar), t, 1, Xas2Direction.Back)
            };
        }

        /// <summary>
        /// The same times asked forward, backward and in a random order give
        /// the same bits: the caches the reader keeps (weights, the frames
        /// computed last, search cursors) do not show in its results.
        /// </summary>
        [Test]
        public void Results_DependOnTheTimeAlone()
        {
            Xas2File file = Xas2Fixture.File_;
            List<Func<double, double>> queries = Queries(file);
            const int count = 1500;
            var times = new double[count];
            for (int index = 0; index < count; index++)
                times[index] = -0.5 + index * (file.Duration + 1.0) / (count - 1);

            var forward = new double[queries.Count][];
            for (int q = 0; q < queries.Count; q++)
            {
                forward[q] = new double[count];
                for (int index = 0; index < count; index++)
                    forward[q][index] = queries[q](times[index]);
            }

            // Fresh objects, so nothing is carried over from the forward pass.
            queries = Queries(file);
            for (int q = 0; q < queries.Count; q++)
                for (int index = count - 1; index >= 0; index--)
                    Assert.That(BitConverter.DoubleToInt64Bits(queries[q](times[index])),
                        Is.EqualTo(BitConverter.DoubleToInt64Bits(forward[q][index])),
                        $"query {q} backward at t={times[index]:R}");

            queries = Queries(file);
            var random = new Random(5);
            for (int q = 0; q < queries.Count; q++)
            {
                for (int step = 0; step < count; step++)
                {
                    int index = random.Next(count);
                    Assert.That(BitConverter.DoubleToInt64Bits(queries[q](times[index])),
                        Is.EqualTo(BitConverter.DoubleToInt64Bits(forward[q][index])),
                        $"query {q} shuffled at t={times[index]:R}");
                }
            }

            int moving = 0;
            for (int q = 0; q < queries.Count; q++)
            {
                double low = double.PositiveInfinity, high = double.NegativeInfinity;
                foreach (double value in forward[q])
                {
                    low = Math.Min(low, value);
                    high = Math.Max(high, value);
                }
                if (high - low > 1e-3)
                    moving++;
            }
            Assert.That(moving, Is.EqualTo(queries.Count), "every query varies over the file");
        }

        [Test]
        public void Evaluation_DoesNotAllocate()
        {
            Xas2File file = Xas2Fixture.File_;
            List<Func<double, double>> queries = Queries(file);
            double step = file.Duration / 2000;
            double sink = 0;
            for (int warm = 0; warm < 2; warm++)
                foreach (Func<double, double> query in queries)
                    for (int index = 0; index < 2000; index++)
                        sink += query(index * step);

            long before = GC.GetAllocatedBytesForCurrentThread();
            foreach (Func<double, double> query in queries)
                for (int index = 0; index < 2000; index++)
                    sink += query(index * step);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(allocated, Is.EqualTo(0));
            Assert.That(double.IsNaN(sink), Is.False);
        }

        /// <summary>Cost of the operations at playback steps: reported, with a loose ceiling.</summary>
        [Test]
        public void Evaluation_IsCheap()
        {
            Xas2File file = Xas2Fixture.File_;
            List<Func<double, double>> queries = Queries(file);
            const int frames = 2000;
            double step = 1.0 / 60;
            double sink = 0;
            foreach (Func<double, double> query in queries)
                for (int index = 0; index < 200; index++)
                    sink += query(index * step);

            var watch = Stopwatch.StartNew();
            for (int index = 0; index < frames; index++)
                foreach (Func<double, double> query in queries)
                    sink += query(index * step);
            watch.Stop();
            double microsecondsPerQuery = watch.Elapsed.TotalMilliseconds * 1000 / (frames * queries.Count);
            UnityEngine.Debug.Log($"XAS v2 reader: {microsecondsPerQuery:F3} us per query over {queries.Count} kinds of query.");
            Assert.That(microsecondsPerQuery, Is.LessThan(20), "per query, averaged over every kind");
            Assert.That(double.IsNaN(sink), Is.False);
        }
    }
}
