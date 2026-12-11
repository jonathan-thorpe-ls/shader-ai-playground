using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;

namespace Sonosthesia.Xas.Tests
{
    /// <summary>
    /// The reader on a subset (specification section 9; Control Signals
    /// Phase 8 §6): the pipeline's <c>fixtures/export/subset.xas</c>, made
    /// from <c>conformance.xas</c> with <c>selection.xsel.json</c>, against
    /// what the pipeline recorded in <c>export.expected.json</c>.
    /// </summary>
    public sealed class Xas2SubsetTests
    {
        private const double Tight = 1e-12;

        private static Xas2File Full => Xas2Fixture.File_;
        private static Xas2File Subset => Xas2Fixture.Subset;
        private static Xas2JsonValue Expected => Xas2Fixture.SubsetExpected;

        private static HashSet<string> Kept()
        {
            var kept = new HashSet<string>(StringComparer.Ordinal);
            foreach (string name in Expected["kept"].AsStringArray())
                kept.Add(name);
            return kept;
        }

        private static bool Holds(Xas2File file, string name) =>
            file.Catalogue.TryGetComponent(name, out _) || file.Catalogue.TryGetEvents(name, out _);

        // ---- container ---------------------------------------------------------------

        [Test]
        public void Container_OpensWithEveryChecksumVerified()
        {
            byte[] bytes = File.ReadAllBytes(Xas2Fixture.SubsetPath);
            Assert.That(bytes.LongLength, Is.EqualTo(Expected["bytes"].AsLong()));
            Assert.That(Xas2File.Probe(bytes), Is.EqualTo(Xas2Probe.Version2));
            Xas2File file = Xas2File.Open(bytes, true);
            Assert.DoesNotThrow(file.Validate);
            Assert.That(file.ChunkCount, Is.EqualTo(Expected["chunks"].Count));
            Assert.That(file.Duration, Is.EqualTo(Full.Duration), "the track is the source's");
            Assert.That(file.TicksPerSecond, Is.EqualTo(Full.TicksPerSecond));
        }

        [Test]
        public void Container_StreamsKeepTheirIdsAndFrameSizes()
        {
            Xas2Catalogue catalogue = Subset.Catalogue;
            Xas2JsonValue streams = Expected["streams"];
            Assert.That(catalogue.StreamCount, Is.EqualTo(streams.Count));
            bool gaps = false;
            for (int index = 0; index < streams.Count; index++)
            {
                Xas2JsonValue expected = streams[index];
                int id = expected["id"].AsInt();
                string name = expected["name"].AsString(string.Empty);
                gaps |= id != index;

                var components = new List<Xas2ComponentInfo>();
                foreach (Xas2ComponentInfo component in catalogue.Components)
                    if (component.StreamName == name)
                        components.Add(component);
                if (components.Count > 0)
                {
                    int frameSize = 0;
                    foreach (Xas2ComponentInfo component in components)
                    {
                        Assert.That(component.StreamId, Is.EqualTo(id), name);
                        frameSize += component.Dimension * component.BytesPerValue;
                    }
                    Assert.That(frameSize, Is.EqualTo(expected["frameSize"].AsInt()), $"{name}: frame size");

                    // A stream that lost components decodes with the offsets of those left.
                    int sourceComponents = 0;
                    foreach (Xas2ComponentInfo component in Full.Catalogue.Components)
                        if (component.StreamName == name)
                            sourceComponents++;
                    Assert.That(components.Count == sourceComponents, Is.EqualTo(expected["whole"].AsBool()),
                        $"{name}: whole");
                }
                else
                {
                    Assert.That(catalogue.TryGetEvents(name, out Xas2EventStreamInfo events), Is.True, name);
                    Assert.That(events.StreamId, Is.EqualTo(id), name);
                    Assert.That(events.RecordSize, Is.EqualTo(expected["frameSize"].AsInt()), $"{name}: record size");
                    Assert.That(expected["whole"].AsBool(), Is.True, "event streams are kept whole");
                }
            }
            Assert.That(gaps, Is.True, "the fixture has ids with gaps");
        }

        [Test]
        public void Container_RecordCountsMatchTheChunks()
        {
            var records = new Dictionary<int, long>();
            Xas2JsonValue chunks = Expected["chunks"];
            for (int index = 0; index < chunks.Count; index++)
            {
                int stream = chunks[index]["stream"].AsInt();
                records[stream] = (records.TryGetValue(stream, out long count) ? count : 0)
                                  + chunks[index]["recordCount"].AsLong();
            }
            foreach (Xas2ComponentInfo component in Subset.Catalogue.Components)
                Assert.That(component.FrameCount, Is.EqualTo(records[component.StreamId]), component.Name);
            foreach (Xas2EventStreamInfo events in Subset.Catalogue.EventStreams)
                Assert.That(events.Count, Is.EqualTo(records[events.StreamId]), events.Name);
        }

        // ---- catalogue ---------------------------------------------------------------

        [Test]
        public void Catalogue_HoldsExactlyTheKeptSignals()
        {
            Xas2Catalogue catalogue = Subset.Catalogue;
            var found = new List<string>();
            foreach (Xas2ComponentInfo component in catalogue.Components)
                found.Add(component.Name);
            foreach (Xas2EventStreamInfo events in catalogue.EventStreams)
                found.Add(events.Name);
            Assert.That(found, Is.EquivalentTo(Expected["kept"].AsStringArray()));
            Assert.That(catalogue.SignalCount, Is.EqualTo(found.Count));

            // Each list keeps the order of the file.
            var expectedComponents = new List<string>();
            var expectedEvents = new List<string>();
            foreach (string name in Expected["kept"].AsStringArray())
                (Full.Catalogue.TryGetComponent(name, out _) ? expectedComponents : expectedEvents).Add(name);
            var components = new List<string>();
            foreach (Xas2ComponentInfo component in catalogue.Components)
                components.Add(component.Name);
            Assert.That(components, Is.EqualTo(expectedComponents));

            // baked lists only the baked signals still in the file.
            var baked = new List<string>();
            foreach (Xas2ComponentInfo component in catalogue.Components)
                if (component.Baked)
                    baked.Add(component.Name);
            Assert.That(catalogue.Baked, Is.EquivalentTo(baked));
            Assert.That(baked, Is.EquivalentTo(new[] { "baked.tension.ahead", "baked.crest" }));
        }

        [Test]
        public void Catalogue_SaysWhatTheFileIsASubsetOf()
        {
            Xas2SubsetInfo subset = Subset.Catalogue.Subset;
            Xas2JsonValue expected = Expected["subset"];
            Assert.That(subset, Is.Not.Null);
            Assert.That(Subset.Catalogue.IsSubset, Is.True);
            Assert.That(subset.SourceFile, Is.EqualTo(expected["of"]["file"].AsString()));
            Assert.That(subset.SourceFileSize, Is.EqualTo(expected["of"]["fileSize"].AsLong()));
            Assert.That(subset.SourceFileSize, Is.EqualTo(new FileInfo(Xas2Fixture.FilePath).Length));
            Assert.That(subset.SourceDescriptorCrc32, Is.EqualTo(expected["of"]["descriptorCrc32"].AsString()));
            Assert.That(subset.SourceStreams, Is.EqualTo(expected["of"]["streams"].AsInt()));
            Assert.That(subset.SourceStreams, Is.EqualTo(Full.Catalogue.StreamCount));
            Assert.That(subset.SourceSignals, Is.EqualTo(expected["of"]["signals"].AsInt()));
            Assert.That(subset.KeptStreams, Is.EqualTo(expected["kept"]["streams"].AsInt()));
            Assert.That(subset.KeptStreams, Is.EqualTo(Subset.Catalogue.StreamCount));
            Assert.That(subset.KeptSignals, Is.EqualTo(expected["kept"]["signals"].AsInt()));
            Assert.That(subset.KeptSignals, Is.EqualTo(Subset.Catalogue.SignalCount));
            Assert.That(subset.Keep, Is.EqualTo(expected["selection"]["keep"].AsStringArray()));
            Assert.That(subset.Drop, Is.EqualTo(expected["selection"]["drop"].AsStringArray()));
            Assert.That(subset.MusicalTime, Is.EqualTo(expected["selection"]["musicalTime"].AsBool()));
            Assert.That(subset.ToolName, Is.EqualTo(expected["tool"]["name"].AsString()));
            Assert.That(subset.ToolVersion, Is.EqualTo(expected["tool"]["version"].AsString()));
            Assert.That(subset.Summary(Subset.Catalogue.SignalCount),
                Is.EqualTo($"{subset.KeptSignals} of {subset.SourceSignals} signals of conformance.xas"));

            // Everything about the track is the source's.
            Assert.That(Subset.Catalogue.ToolName, Is.EqualTo(Full.Catalogue.ToolName), "the top tool made the values");
            Assert.That(Subset.Catalogue.SourceFile, Is.EqualTo(Full.Catalogue.SourceFile));
            Assert.That(Subset.Catalogue.Metadata.ToString(), Is.EqualTo(Full.Catalogue.Metadata.ToString()));
            Assert.That(Subset.Catalogue.Analysers.Count, Is.EqualTo(Full.Catalogue.Analysers.Count));
        }

        [Test]
        public void Catalogue_OfAFullAnalysisHasNoSubset()
        {
            Assert.That(Full.Catalogue.Subset, Is.Null);
            Assert.That(Full.Catalogue.IsSubset, Is.False);
        }

        [Test]
        public void Catalogue_AnIncompleteSubsetObjectIsReadAsFarAsItGoes()
        {
            Xas2SubsetInfo partial = Xas2SubsetInfo.Parse(Xas2JsonValue.Parse("{\"of\": {\"file\": \"Track.xas\"}}"));
            Assert.That(partial, Is.Not.Null);
            Assert.That(partial.SourceFile, Is.EqualTo("Track.xas"));
            Assert.That(partial.SourceSignals, Is.Zero);
            Assert.That(partial.Keep, Is.Empty);
            Assert.That(partial.MusicalTime, Is.Null);
            Assert.That(partial.Summary(5), Is.EqualTo("5 signals of Track.xas"));

            Xas2SubsetInfo empty = Xas2SubsetInfo.Parse(Xas2JsonValue.Parse("{}"));
            Assert.That(empty, Is.Not.Null, "an empty object still says the file is a subset");
            Assert.That(empty.Summary(3), Is.EqualTo("3 signals"));
            Assert.That(Xas2SubsetInfo.Parse(Xas2JsonValue.Parse("true")), Is.Null);
        }

        // ---- same values ---------------------------------------------------------------

        [Test]
        public void SameValues_SampleAndNormaliseAsTheFullFile()
        {
            HashSet<string> kept = Kept();
            int compared = 0;
            foreach (string op in new[] { "sample", "normalised" })
            {
                foreach (Xas2JsonValue @case in Xas2Fixture.Cases(op))
                {
                    string name = @case["name"].AsString(string.Empty);
                    if (!kept.Contains(name))
                        continue;
                    Xas2Component full = Full.GetComponent(name);
                    Xas2Component subset = Subset.GetComponent(name);
                    int element = @case["element"].AsInt();
                    double[] times = Xas2Fixture.Times(Subset, @case);
                    Xas2JsonValue expected = @case["expected"];
                    double tolerance = op == "normalised" && subset.Interpolation == Xas2Interpolation.Step ? 2e-7 : Tight;
                    for (int index = 0; index < times.Length; index++)
                    {
                        double a = full.Sample(times[index], element);
                        double b = subset.Sample(times[index], element);
                        Assert.That(b, Is.EqualTo(a), $"{name}[{element}] at {times[index]:R}: bit for bit");
                        double value = op == "normalised" ? subset.Normalise(b) : b;
                        double want = expected[index].AsDouble();
                        Assert.That(Math.Abs(value - want), Is.LessThanOrEqualTo(tolerance * Math.Max(1, Math.Abs(want))),
                            $"{op} {name}[{element}] at {times[index]:R}");
                        compared++;
                    }
                }
            }
            Assert.That(compared, Is.GreaterThan(50));
        }

        [Test]
        public void SameValues_StoredFramesAreIdentical()
        {
            foreach (Xas2ComponentInfo info in Subset.Catalogue.Components)
            {
                Xas2Component full = Full.GetComponent(info.Name);
                Xas2Component subset = Subset.GetComponent(info.Name);
                Assert.That(subset.Frames, Is.EqualTo(full.Frames), info.Name);
                for (int frame = 0; frame < subset.Frames; frame++)
                    for (int element = 0; element < subset.Dimension; element++)
                        if (subset.Value(frame, element) != full.Value(frame, element))
                            Assert.Fail($"{info.Name}: frame {frame} element {element} differs");
            }
        }

        [Test]
        public void SameValues_EventsInRangesAndSegmentsAsTheFullFile()
        {
            HashSet<string> kept = Kept();
            int ranges = 0, segments = 0;
            var full = new List<int>();
            var subset = new List<int>();
            foreach (Xas2JsonValue @case in Xas2Fixture.Cases("events_in"))
            {
                if (!kept.Contains(@case["name"].AsString(string.Empty)))
                    continue;
                Xas2EventView fullView = Xas2Fixture.View(Full, @case, "name", true);
                Xas2EventView subsetView = Xas2Fixture.View(Subset, @case, "name", true);
                double t0 = @case["tick0"].IsNumber ? @case["tick0"].AsLong() / (double)Subset.TicksPerSecond : @case["t0"].AsDouble();
                double t1 = @case["tick1"].IsNumber ? @case["tick1"].AsLong() / (double)Subset.TicksPerSecond : @case["t1"].AsDouble();
                full.Clear();
                subset.Clear();
                Xas2Ops.EventsIn(fullView, t0, t1, full);
                Xas2Ops.EventsIn(subsetView, t0, t1, subset);
                Assert.That(subset, Is.EqualTo(full), @case["name"].AsString(string.Empty));
                var expected = new List<int>();
                for (int index = 0; index < @case["expected"].Count; index++)
                    expected.Add(@case["expected"][index].AsInt());
                Assert.That(subset, Is.EqualTo(expected));
                ranges++;
            }
            foreach (Xas2JsonValue @case in Xas2Fixture.Cases("segment_at"))
            {
                if (!kept.Contains(@case["name"].AsString(string.Empty)))
                    continue;
                Xas2EventView fullView = Xas2Fixture.View(Full, @case, "name", true);
                Xas2EventView subsetView = Xas2Fixture.View(Subset, @case, "name", true);
                foreach (double t in Xas2Fixture.Times(Subset, @case))
                {
                    Assert.That(Xas2Ops.SegmentAt(subsetView, t), Is.EqualTo(Xas2Ops.SegmentAt(fullView, t)));
                    Assert.That(Xas2Ops.Progress(subsetView, t), Is.EqualTo(Xas2Ops.Progress(fullView, t)));
                    segments++;
                }
            }
            Assert.That(ranges, Is.GreaterThan(5));
            Assert.That(segments, Is.GreaterThan(5));
        }

        [Test]
        public void SameValues_MusicalUnitsAreKeptByDefault()
        {
            foreach (Xas2Unit unit in new[] { Xas2Unit.Pulse, Xas2Unit.Beat, Xas2Unit.Bar, Xas2Unit.Phrase, Xas2Unit.Section })
            {
                Assert.That(Subset.Catalogue.SupportsUnit(unit), Is.True, unit.ToString());
                Xas2Component full = Full.GetPosition(unit);
                Xas2Component subset = Subset.GetPosition(unit);
                Assert.That(subset, Is.Not.Null, unit.ToString());
                for (double t = 0; t < Subset.Duration; t += 0.37)
                    Assert.That(Xas2Ops.Span(subset, t, 1, Xas2Direction.Forward),
                        Is.EqualTo(Xas2Ops.Span(full, t, 1, Xas2Direction.Forward)), $"{unit} at {t}");
            }
        }

        // ---- dropped signals ------------------------------------------------------------

        [Test]
        public void DroppedSignals_FailAsAnyUnknownName()
        {
            HashSet<string> kept = Kept();
            int dropped = 0;
            foreach (Xas2ComponentInfo info in Full.Catalogue.Components)
            {
                if (kept.Contains(info.Name))
                    continue;
                Assert.That(Subset.TryGetComponent(info.Name, out _), Is.False, info.Name);
                Assert.Throws<KeyNotFoundException>(() => Subset.GetComponent(info.Name));
                dropped++;
            }
            foreach (Xas2EventStreamInfo info in Full.Catalogue.EventStreams)
            {
                if (kept.Contains(info.Name))
                    continue;
                Assert.That(Subset.TryGetEvents(info.Name, out _), Is.False, info.Name);
                Assert.Throws<KeyNotFoundException>(() => Subset.GetEvents(info.Name));
                dropped++;
            }
            Assert.That(dropped, Is.EqualTo(Full.Catalogue.SignalCount - kept.Count));
            Assert.That(Holds(Subset, "test.colour"), Is.False, "dropped from a stream otherwise kept");
            Assert.That(Holds(Subset, "beat.tempo"), Is.False, "dropped out of musical time");
            Assert.That(Holds(Subset, "test.vector"), Is.True);
        }

        // ---- conformance of responses ------------------------------------------------------

        [Test]
        public void Responses_AreRecomputedOnlyWhenTheirSourcesAreKept()
        {
            var skipped = new List<string>();
            var operations = new HashSet<string>();
            int checkedStreams = Xas2ConformanceTests.CheckBakedResponses(Subset, skipped, operations);
            // Both baked responses of the fixture are kept without their sources (export.expected.json, notes).
            Assert.That(skipped, Is.EquivalentTo(new[] { "baked.tension.ahead", "baked.crest" }));
            Assert.That(checkedStreams + skipped.Count, Is.EqualTo(Subset.Catalogue.Baked.Length));
            Assert.That(Holds(Subset, "director.tension"), Is.False);
            Assert.That(Holds(Subset, "mix.peak"), Is.False);

            // The stored responses still read as in the full file.
            foreach (string name in skipped)
            {
                Xas2Component full = Full.GetComponent(name);
                Xas2Component subset = Subset.GetComponent(name);
                for (int frame = 0; frame < subset.Frames; frame += 97)
                    Assert.That(subset.Value(frame), Is.EqualTo(full.Value(frame)), name);
            }
        }

        // ---- the selection the subset was made with -----------------------------------------

        [Test]
        public void Selection_IsTheOneRecordedInTheSubset()
        {
            Xas2JsonValue selection = Xas2JsonValue.Parse(
                File.ReadAllText(Path.GetFullPath(Path.Combine(Xas2Fixture.SubsetFolder, Xas2Fixture.SelectionName))));
            Assert.That(selection["format"].AsString(), Is.EqualTo("sonosthesia-xas-selection"));
            Assert.That(selection["version"].AsInt(), Is.EqualTo(1));
            Assert.That(Subset.Catalogue.Subset.Keep, Is.EqualTo(selection["keep"].AsStringArray()));
            Assert.That(Subset.Catalogue.Subset.Drop, Is.EqualTo(selection["drop"].AsStringArray()));
        }
    }
}
