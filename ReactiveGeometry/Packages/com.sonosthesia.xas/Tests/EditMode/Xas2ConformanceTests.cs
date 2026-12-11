using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace Sonosthesia.Xas.Tests
{
    /// <summary>
    /// The reader against the results of the Python reference
    /// (specification section 8). The basic-level tests cover sample,
    /// normalise, events in a range and the segment at a time; the full-level
    /// tests cover every other operation; the last test recomputes every
    /// baked response from its recipe and compares it with the stored stream.
    /// </summary>
    public sealed class Xas2ConformanceTests
    {
        // Double arithmetic in the same order as the reference: differences
        // come from the order of sums only.
        private const double Tight = 1e-12;
        private const double Sum = 1e-9;

        private static void AssertClose(double actual, double expected, double tolerance, string context)
        {
            double allowed = tolerance * Math.Max(1.0, Math.Abs(expected));
            if (!(Math.Abs(actual - expected) <= allowed))
                Assert.Fail($"{context}: expected {expected:R}, got {actual:R} (difference {Math.Abs(actual - expected):E3}, allowed {allowed:E3}).");
        }

        private static string Describe(Xas2JsonValue @case, int index, double t)
        {
            string text = @case.ToString();
            int cut = text.IndexOf(",\"t\":", StringComparison.Ordinal);
            if (cut < 0)
                cut = text.IndexOf(",\"ticks\":", StringComparison.Ordinal);
            if (cut < 0)
                cut = Math.Min(text.Length, 200);
            return $"{text.Substring(0, Math.Min(cut, 300))}}} [{index}] t={t:R}";
        }

        // ------------------------------------------------------- basic level

        [Test]
        public void Basic_Sample_MatchesTheReference()
        {
            Xas2File file = Xas2Fixture.File_;
            int checkedCases = 0, values = 0;
            var interpolations = new HashSet<Xas2Interpolation>();
            var codecs = new HashSet<Xas2Codec>();
            foreach (Xas2JsonValue @case in Xas2Fixture.Cases("sample"))
            {
                Xas2Component component = file.GetComponent(@case["name"].AsString(string.Empty));
                int element = @case["element"].AsInt();
                double[] times = Xas2Fixture.Times(file, @case);
                Xas2JsonValue expected = @case["expected"];
                Assert.That(expected.Count, Is.EqualTo(times.Length));
                for (int index = 0; index < times.Length; index++, values++)
                    AssertClose(component.Sample(times[index], element), expected[index].AsDouble(), Tight,
                        Describe(@case, index, times[index]));
                interpolations.Add(component.Interpolation);
                codecs.Add(component.Info.Codec);
                checkedCases++;
            }
            Assert.That(checkedCases, Is.GreaterThanOrEqualTo(30));
            Assert.That(values, Is.GreaterThan(500));
            Assert.That(interpolations.Count, Is.EqualTo(3), "linear, step and wrap");
            Assert.That(codecs.Count, Is.EqualTo(3), "float32, uint16 and uint8");
        }

        [Test]
        public void Basic_Normalise_MatchesTheReference()
        {
            Xas2File file = Xas2Fixture.File_;
            int checkedCases = 0;
            foreach (Xas2JsonValue @case in Xas2Fixture.Cases("normalised"))
            {
                Xas2Component component = file.GetComponent(@case["name"].AsString(string.Empty));
                int element = @case["element"].AsInt();
                double[] times = Xas2Fixture.Times(file, @case);
                Xas2JsonValue expected = @case["expected"];
                // The reference normalises a stepped value in single precision.
                double tolerance = component.Interpolation == Xas2Interpolation.Step ? 2e-7 : Tight;
                for (int index = 0; index < times.Length; index++)
                    AssertClose(component.Normalise(component.Sample(times[index], element)),
                        expected[index].AsDouble(), tolerance, Describe(@case, index, times[index]));
                checkedCases++;
            }
            Assert.That(checkedCases, Is.GreaterThanOrEqualTo(20));
        }

        [Test]
        public void Basic_EventsInARange_MatchTheReference()
        {
            Xas2File file = Xas2Fixture.File_;
            var found = new List<int>();
            int checkedCases = 0, exact = 0;
            foreach (Xas2JsonValue @case in Xas2Fixture.Cases("events_in"))
            {
                Xas2EventView view = Xas2Fixture.View(file, @case, "name", true);
                double t0, t1;
                if (@case["tick0"].IsNumber)
                {
                    t0 = @case["tick0"].AsLong() / (double)file.TicksPerSecond;
                    t1 = @case["tick1"].AsLong() / (double)file.TicksPerSecond;
                    exact++;
                }
                else
                {
                    t0 = @case["t0"].AsDouble();
                    t1 = @case["t1"].AsDouble();
                }
                found.Clear();
                Xas2Ops.EventsIn(view, t0, t1, found);
                Xas2JsonValue expected = @case["expected"];
                var expectedList = new List<int>();
                for (int index = 0; index < expected.Count; index++)
                    expectedList.Add(expected[index].AsInt());
                Assert.That(found, Is.EqualTo(expectedList),
                    $"{@case["name"].AsString(string.Empty)} channel {@case["channel"].AsString("-")} [{t0:R}, {t1:R}]");
                checkedCases++;
            }
            Assert.That(checkedCases, Is.GreaterThanOrEqualTo(40));
            Assert.That(exact, Is.GreaterThan(0), "ranges that begin and end exactly on an event");
        }

        [Test]
        public void Basic_SegmentAtATime_MatchesTheReference()
        {
            Xas2File file = Xas2Fixture.File_;
            int checkedCases = 0, inside = 0, outside = 0;
            foreach (Xas2JsonValue @case in Xas2Fixture.Cases("segment_at"))
            {
                Xas2EventView view = Xas2Fixture.View(file, @case, "name", true);
                double[] times = Xas2Fixture.Times(file, @case);
                Xas2JsonValue expected = @case["expected"];
                Xas2JsonValue progress = @case["progress"];
                int cursor = 0;
                for (int index = 0; index < times.Length; index++)
                {
                    string context = Describe(@case, index, times[index]);
                    int segment = Xas2Ops.SegmentAt(view, times[index]);
                    Assert.That(segment, Is.EqualTo(expected[index].AsInt()), context);
                    Assert.That(Xas2Ops.SegmentAt(view, times[index], ref cursor), Is.EqualTo(segment), context);
                    AssertClose(Xas2Ops.Progress(view, times[index]), progress[index].AsDouble(), Tight, context);
                    if (segment >= 0) inside++;
                    else outside++;
                }
                checkedCases++;
            }
            Assert.That(checkedCases, Is.GreaterThanOrEqualTo(10));
            Assert.That(inside, Is.GreaterThan(0));
            Assert.That(outside, Is.GreaterThan(0));
        }

        // -------------------------------------------------------- full level

        [Test]
        public void Full_Proximity_MatchesTheReference()
        {
            Xas2File file = Xas2Fixture.File_;
            var units = new HashSet<Xas2Unit>();
            int checkedCases = 0;
            foreach (string op in new[] { "since_previous", "until_next" })
            {
                foreach (Xas2JsonValue @case in Xas2Fixture.Cases(op))
                {
                    Xas2EventView view = Xas2Fixture.View(file, @case);
                    Xas2Unit unit = Xas2Fixture.Unit(@case["unit"]);
                    double[] times = Xas2Fixture.Times(file, @case);
                    Xas2JsonValue expected = @case["expected"];
                    for (int index = 0; index < times.Length; index++)
                    {
                        double actual = op == "since_previous"
                            ? Xas2Ops.SincePrevious(file, view, times[index], unit)
                            : Xas2Ops.UntilNext(file, view, times[index], unit);
                        AssertClose(actual, expected[index].AsDouble(), Sum, Describe(@case, index, times[index]));
                    }
                    units.Add(unit);
                    checkedCases++;
                }
            }
            Assert.That(checkedCases, Is.GreaterThanOrEqualTo(100));
            Assert.That(units.Count, Is.EqualTo(6), "seconds, pulses, beats, bars, phrases and sections");
        }

        [Test]
        public void Full_MusicalDurations_MatchTheReference()
        {
            Xas2File file = Xas2Fixture.File_;
            int checkedCases = 0;
            foreach (Xas2JsonValue @case in Xas2Fixture.Cases("span"))
            {
                Xas2Component position = file.GetPosition(Xas2Fixture.Unit(@case["unit"]));
                Assert.That(position, Is.Not.Null);
                double amount = @case["amount"].AsDouble();
                Xas2Direction direction = @case["direction"].AsString(string.Empty) switch
                {
                    "forward" => Xas2Direction.Forward,
                    "centre" => Xas2Direction.Centre,
                    _ => Xas2Direction.Back
                };
                double[] times = Xas2Fixture.Times(file, @case);
                Xas2JsonValue expected = @case["expected"];
                for (int index = 0; index < times.Length; index++)
                    AssertClose(Xas2Ops.Span(position, times[index], amount, direction), expected[index].AsDouble(),
                        Sum, Describe(@case, index, times[index]));
                checkedCases++;
            }
            Assert.That(checkedCases, Is.GreaterThanOrEqualTo(40));
        }

        [Test]
        public void Full_Window_MatchesTheReference()
        {
            Xas2File file = Xas2Fixture.File_;
            int checkedCases = 0;
            var statistics = new HashSet<Xas2Statistic>();
            foreach (Xas2JsonValue @case in Xas2Fixture.Cases("window"))
            {
                Xas2Window window = Xas2Fixture.Window(file, @case);
                Assert.That(window.Valid, Is.True);
                Xas2Statistic statistic = Xas2Fixture.Enum(@case["statistic"], Xas2Statistic.Mean);
                // The slope subtracts products of sums that nearly cancel.
                double tolerance = statistic == Xas2Statistic.Slope ? 1e-7 : Sum;
                double[] times = Xas2Fixture.Times(file, @case);
                Xas2JsonValue expected = @case["expected"];
                for (int index = 0; index < times.Length; index++)
                    AssertClose(window.Evaluate(times[index]), expected[index].AsDouble(), tolerance,
                        Describe(@case, index, times[index]));
                statistics.Add(statistic);
                checkedCases++;
            }
            Assert.That(checkedCases, Is.GreaterThanOrEqualTo(50));
            Assert.That(statistics.Count, Is.EqualTo(4));
        }

        [Test]
        public void Full_Envelope_MatchesTheReference()
        {
            Xas2File file = Xas2Fixture.File_;
            int checkedCases = 0, nonZero = 0;
            foreach (Xas2JsonValue @case in Xas2Fixture.Cases("envelope"))
            {
                Xas2Envelope envelope = Xas2Fixture.Envelope(file, @case);
                Assert.That(envelope.Valid, Is.True);
                double[] times = Xas2Fixture.Times(file, @case);
                Xas2JsonValue expected = @case["expected"];
                for (int index = 0; index < times.Length; index++)
                {
                    double value = envelope.Evaluate(times[index]);
                    AssertClose(value, expected[index].AsDouble(), Sum, Describe(@case, index, times[index]));
                    if (value > 0) nonZero++;
                }
                checkedCases++;
            }
            Assert.That(checkedCases, Is.GreaterThanOrEqualTo(12));
            Assert.That(nonZero, Is.GreaterThan(100));
        }

        [Test]
        public void Full_Approach_MatchesTheReference()
        {
            Xas2File file = Xas2Fixture.File_;
            int checkedCases = 0;
            foreach (Xas2JsonValue @case in Xas2Fixture.Cases("approach"))
            {
                Xas2Envelope approach = Xas2Fixture.Approach(file, @case);
                double[] times = Xas2Fixture.Times(file, @case);
                Xas2JsonValue expected = @case["expected"];
                for (int index = 0; index < times.Length; index++)
                    AssertClose(approach.Evaluate(times[index]), expected[index].AsDouble(), Sum,
                        Describe(@case, index, times[index]));
                checkedCases++;
            }
            Assert.That(checkedCases, Is.GreaterThanOrEqualTo(8));
        }

        [Test]
        public void Full_Rate_MatchesTheReference()
        {
            Xas2File file = Xas2Fixture.File_;
            int checkedCases = 0;
            foreach (Xas2JsonValue @case in Xas2Fixture.Cases("rate"))
            {
                Xas2EventView view = Xas2Fixture.View(file, @case);
                Xas2Duration width = Xas2Fixture.Duration(@case["width"], new Xas2Duration(1.0));
                Xas2Alignment alignment = Xas2Fixture.Enum(@case["alignment"], Xas2Alignment.Trailing);
                double[] times = Xas2Fixture.Times(file, @case);
                Xas2JsonValue expected = @case["expected"];
                for (int index = 0; index < times.Length; index++)
                    AssertClose(Xas2Ops.Rate(file, view, times[index], width, alignment), expected[index].AsDouble(),
                        Sum, Describe(@case, index, times[index]));
                checkedCases++;
            }
            Assert.That(checkedCases, Is.GreaterThanOrEqualTo(4));
        }

        // ---------------------------------------------------- baked responses

        /// <summary>
        /// Specification section 7: a response computed from the facts with a
        /// recipe's parameters equals the stream the recipe baked, up to the
        /// quantisation of the stream and of the recipe's sources. This is the
        /// same comparison as tests/test_conformance.py in the pipeline.
        /// </summary>
        [Test]
        public void Full_ComputedResponses_EqualTheBakedStreams()
        {
            Xas2File file = Xas2Fixture.File_;
            var skipped = new List<string>();
            var operations = new HashSet<string>();
            int checkedStreams = CheckBakedResponses(file, skipped, operations);
            Assert.That(skipped, Is.Empty, "a full analysis has the sources of every recipe");
            Assert.That(checkedStreams, Is.EqualTo(file.Catalogue.Baked.Length));
            Assert.That(checkedStreams, Is.EqualTo(28));
            Assert.That(operations, Is.EquivalentTo(new[]
                { "window", "rate", "envelope", "approach", "proximity", "difference", "ratio" }));
        }

        /// <summary>
        /// Recomputes every baked response of a file from its recipe and
        /// compares it with the stored stream. A response whose recipe names a
        /// signal the file does not hold (a subset may keep a response without
        /// its sources) is not recomputed: its name goes to
        /// <paramref name="skipped"/>. Returns the number checked.
        /// </summary>
        internal static int CheckBakedResponses(Xas2File file, List<string> skipped, HashSet<string> operations)
        {
            int checkedStreams = 0;
            foreach (Xas2ComponentInfo info in file.Catalogue.Components)
            {
                if (info.Source != "baked")
                    continue;
                Assert.That(info.Baked, Is.True, info.Name);
                Assert.That(info.Recipe, Is.Not.Null, info.Name);
                var sources = new List<string>();
                Xas2Fixture.RecipeSignals(info.Recipe, sources);
                Assert.That(sources, Is.Not.Empty, $"{info.Name}: the recipe names no signal; recipe {info.Recipe}");
                if (!sources.TrueForAll(name =>
                        file.Catalogue.TryGetComponent(name, out _) || file.Catalogue.TryGetEvents(name, out _)))
                {
                    skipped.Add(info.Name);
                    continue;
                }
                Xas2Component stored = file.GetComponent(info.Name);
                Func<double, double> computed = Recipe(file, info.Recipe, out double sourceError);
                operations.Add(info.Recipe["op"].AsString(string.Empty));

                double largest = 0;
                for (int frame = 0; frame < stored.Frames; frame++)
                    largest = Math.Max(largest, Math.Abs(stored.Value(frame)));
                double tolerance = info.QuantStep / 2 + sourceError;
                tolerance = tolerance * 1.001 + 1e-5 * Math.Max(1.0, largest);

                double worst = 0;
                int worstFrame = 0;
                for (int frame = 0; frame < stored.Frames; frame++)
                {
                    double difference = Math.Abs(computed(stored.FrameTime(frame)) - stored.Value(frame));
                    if (!(difference <= worst))
                    {
                        worst = difference;
                        worstFrame = frame;
                    }
                }
                Assert.That(worst, Is.LessThanOrEqualTo(tolerance),
                    $"{info.Name}: frame {worstFrame} of {stored.Frames} (t={stored.FrameTime(worstFrame):R}) differs by {worst:E3}; recipe {info.Recipe}");
                checkedStreams++;
            }
            return checkedStreams;
        }

        /// <summary>What a full reader computes for a recipe, and the error the quantisation of its sources allows.</summary>
        private static Func<double, double> Recipe(Xas2File file, Xas2JsonValue recipe, out double sourceError)
        {
            sourceError = 0;
            string op = recipe["op"].AsString(string.Empty);
            switch (op)
            {
                case "window":
                {
                    Xas2Window window = Xas2Fixture.Window(file, recipe, "source");
                    sourceError = window.Component.Info.QuantStep / 2;
                    return window.Evaluate;
                }
                case "difference":
                case "ratio":
                {
                    Func<double, double> a = Operand(file, recipe["a"], out double errorA);
                    Func<double, double> b = Operand(file, recipe["b"], out double errorB);
                    sourceError = errorA + errorB;
                    if (op == "difference")
                        return t => a(t) - b(t);
                    return t =>
                    {
                        double denominator = b(t);
                        return Math.Abs(denominator) > 1e-9 ? a(t) / denominator : 0.0;
                    };
                }
                case "rate":
                {
                    Xas2EventView view = Xas2Fixture.View(file, recipe, "source");
                    Xas2Duration width = Xas2Fixture.Duration(recipe["width"], new Xas2Duration(1.0));
                    Xas2Alignment alignment = Xas2Fixture.Enum(recipe["alignment"], Xas2Alignment.Trailing);
                    return t => Xas2Ops.Rate(file, view, t, width, alignment);
                }
                case "envelope":
                {
                    Xas2Envelope envelope = Xas2Fixture.Envelope(file, recipe, "source");
                    return envelope.Evaluate;
                }
                case "approach":
                {
                    Xas2Envelope approach = Xas2Fixture.Approach(file, recipe, "source");
                    return approach.Evaluate;
                }
                case "proximity":
                {
                    string measure = recipe["measure"].AsString("until_next");
                    if (measure == "progress")
                    {
                        Xas2EventView segments = Xas2Fixture.View(file, recipe, "source", true);
                        return t => Xas2Ops.Progress(segments, t);
                    }
                    Xas2EventView view = Xas2Fixture.View(file, recipe, "source");
                    Xas2Unit unit = Xas2Fixture.Unit(recipe["unit"]);
                    bool since = measure == "since_previous";
                    bool clamped = recipe["clamp"].IsNumber;
                    double clamp = recipe["clamp"].AsDouble();
                    return t =>
                    {
                        double value = since
                            ? Xas2Ops.SincePrevious(file, view, t, unit)
                            : Xas2Ops.UntilNext(file, view, t, unit);
                        return clamped ? Math.Min(value, clamp) : value;
                    };
                }
                default:
                    throw new NotSupportedException($"Unknown recipe operation '{op}'.");
            }
        }

        private static Func<double, double> Operand(Xas2File file, Xas2JsonValue source, out double error)
        {
            if (source.IsObject)
                return Recipe(file, source, out error);
            Xas2Component component = file.GetComponent(source.AsString(string.Empty));
            error = component.Info.QuantStep / 2;
            return t => component.Sample(t);
        }
    }
}
