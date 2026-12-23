using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using Sonosthesia.Testing;
using Sonosthesia.Xas;
using UnityEngine.Timeline;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Signals.Xas.Tests
{
    /// <summary>
    /// Phase 9 M2: the playhead of the XAS 2 mixer, and text read from the
    /// records of a stream (Xas2TextQuery), against the fixture read directly.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class Xas2TextQueryTests
    {
        private static Xas2File _file;

        private static Xas2File File => _file ??= Xas2File.Open(Xas2Rig.FixtureBytes());

        private static Xas2TextQuery Query(string stream, Xas2TextWhich which, string format = "{label}",
            Xas2ClipRange? range = null, string[] labels = null, Xas2Duration lead = default,
            KeyValuePair<string, float>[] minimums = null, string[] channels = null)
        {
            Xas2TextQuery query = Xas2TextQuery.Create(File, range ?? Xas2ClipRange.Whole(File), stream,
                channels, labels, minimums, which, lead, format, out string problem);
            Assert.That(query, Is.Not.Null, problem);
            Assert.That(problem, Is.Null);
            return query;
        }

        private static Xas2EventView View(string stream) => File.GetView(stream, Xas2EventFilter.None);

        // ---- Playhead -------------------------------------------------------

        [Test]
        public void Playhead_IsTheClipsSourceTime_WithClipInAndSpeed()
        {
            using var rig = new Xas2Rig("xas:mix.loudness");
            rig.AddClip(start: 2, clipIn: 5, timeScale: 1.5);
            rig.Build();
            rig.Step(1);
            Xas2TrackMixerBehaviour mixer = Xas2TrackMixerBehaviour.Find(rig.Target, "xas");
            Assert.That(mixer, Is.Not.Null);
            Assert.That(mixer.TryGetPlayhead(out _), Is.False, "before the clip starts");

            rig.Step(6);
            Assert.That(mixer.TryGetPlayhead(out Xas2Playhead playhead), Is.True);
            Assert.That(playhead.SourceTime, Is.EqualTo(5 + (6 - 2) * 1.5).Within(1e-6));
            Assert.That(playhead.Analysis, Is.SameAs(rig.Analysis));
            Assert.That(playhead.File, Is.SameAs(rig.File));
            Assert.That(playhead.Range.Start, Is.EqualTo(5).Within(1e-9));
            Assert.That(playhead.Range.Speed, Is.EqualTo(1.5).Within(1e-9));
        }

        [Test]
        public void Playhead_OfOverlappingClips_IsTheLaterOne()
        {
            using var rig = new Xas2Rig("xas:mix.loudness");
            Xas2Analysis second = Xas2Rig.FixtureAnalysis("Second");
            try
            {
                rig.AddClip(start: 0, duration: 20);
                rig.AddClip(start: 10, duration: 20, clipIn: 3, analysis: second);
                rig.Build();
                Xas2TrackMixerBehaviour mixer = null;

                rig.Step(5);
                mixer = Xas2TrackMixerBehaviour.Find(rig.Target, "xas");
                Assert.That(mixer.TryGetPlayhead(out Xas2Playhead early), Is.True);
                Assert.That(early.Analysis, Is.SameAs(rig.Analysis));

                rig.Step(15);
                Assert.That(mixer.TryGetPlayhead(out Xas2Playhead both), Is.True);
                Assert.That(both.Analysis, Is.SameAs(second), "two clips play: the later one leads");
                Assert.That(both.SourceTime, Is.EqualTo(3 + 5).Within(1e-6));

                rig.Step(25);
                Assert.That(mixer.TryGetPlayhead(out Xas2Playhead late), Is.True);
                Assert.That(late.Analysis, Is.SameAs(second));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(second);
            }
        }

        [Test]
        public void Playhead_IsGoneWhenTheGraphStops()
        {
            using var rig = new Xas2Rig("xas:mix.loudness");
            rig.AddClip();
            rig.Build();
            rig.Step(4);
            Xas2TrackMixerBehaviour mixer = Xas2TrackMixerBehaviour.Find(rig.Target, "xas");
            Assert.That(mixer.TryGetPlayhead(out _), Is.True);

            // In an Edit Mode test neither PlayableDirector.Stop nor destroying
            // the director's graph reaches the mixer's callbacks (Phase 9 §17),
            // so the callback is called as Timeline calls it when a graph stops.
            mixer.OnGraphStop(default);
            Assert.That(mixer.TryGetPlayhead(out _), Is.False);
            rig.Step(5);
            Assert.That(mixer.TryGetPlayhead(out _), Is.True, "and back on the next frame");
        }

        [Test]
        public void Find_TellsTracksApartByNamespace_AndWorksWithoutAGraph()
        {
            // No inputs: the target has no graph (spike T2).
            using var rig = new Xas2Rig();
            Assert.That(rig.Target.Graph, Is.Null);
            Xas2Track other = rig.Timeline.CreateTrack<Xas2Track>(null, "Other");
            other.SignalNamespace = "b";
            rig.Director.SetGenericBinding(other, rig.Target);
            rig.AddClip();
            TimelineClip clip = other.CreateClip<Xas2Clip>();
            ((Xas2Clip)clip.asset).Analysis = rig.Analysis;
            clip.start = 0;
            clip.clipIn = 10;
            clip.duration = 20;
            rig.Build();
            rig.Step(3);

            Xas2TrackMixerBehaviour main = Xas2TrackMixerBehaviour.Find(rig.Target, "xas");
            Xas2TrackMixerBehaviour b = Xas2TrackMixerBehaviour.Find(rig.Target, "b");
            Assert.That(main, Is.Not.Null);
            Assert.That(b, Is.Not.Null);
            Assert.That(main, Is.Not.SameAs(b));
            Assert.That(main.Namespace, Is.EqualTo("xas"));
            Assert.That(b.Namespace, Is.EqualTo("b"));
            Assert.That(Xas2TrackMixerBehaviour.Find(rig.Target, "c"), Is.Null);
            Assert.That(Xas2TrackMixerBehaviour.Find(rig.Target, null), Is.SameAs(main), "empty is the default namespace");

            Assert.That(main.TryGetPlayhead(out Xas2Playhead p), Is.True);
            Assert.That(b.TryGetPlayhead(out Xas2Playhead q), Is.True);
            Assert.That(p.SourceTime, Is.EqualTo(3).Within(1e-6));
            Assert.That(q.SourceTime, Is.EqualTo(13).Within(1e-6));
        }

        // ---- Which ----------------------------------------------------------

        [Test]
        public void Which_InsideEachSection()
        {
            Xas2EventView view = View("structure.sections");
            string[] labels = view.Events.Info.Labels;
            Xas2TextQuery current = Query("structure.sections", Xas2TextWhich.Current);
            Xas2TextQuery latest = Query("structure.sections", Xas2TextWhich.Latest);
            Xas2TextQuery next = Query("structure.sections", Xas2TextWhich.Next);
            Xas2TextQuery previous = Query("structure.sections", Xas2TextWhich.Previous);
            Assert.That(view.Count, Is.GreaterThanOrEqualTo(3));
            for (int index = 0; index < view.Count; index++)
            {
                double t = (view.Start(index) + view.End(index)) / 2;
                Assert.That(current.PositionAt(t), Is.EqualTo(index), $"current at {t}");
                Assert.That(latest.PositionAt(t), Is.EqualTo(index));
                Assert.That(next.PositionAt(t), Is.EqualTo(index + 1 < view.Count ? index + 1 : -1));
                Assert.That(previous.PositionAt(t), Is.EqualTo(index - 1));
                Assert.That(current.TextAtTime(t), Is.EqualTo(labels[view.Label(index)]));
                // On the boundary the new section is current.
                Assert.That(current.PositionAt(view.Start(index)), Is.EqualTo(index));
            }
            Assert.That(next.PositionAt(-1), Is.EqualTo(0), "before the first section, next is the first");
            Assert.That(next.TextAt(-1), Is.Empty);
            Assert.That(current.PositionAt(File.Duration + 5), Is.EqualTo(-1), "after the last section ended");
            Assert.That(latest.PositionAt(File.Duration + 5), Is.EqualTo(view.Count - 1));
        }

        [Test]
        public void Current_IsNoneInAGapBetweenNotes_WhileLatestHoldsTheNoteThatEnded()
        {
            Xas2EventView view = View("bass.notes");
            int gap = -1;
            for (int index = 0; index + 1 < view.Count && gap < 0; index++)
                if (view.End(index) < view.Start(index + 1) - 0.01)
                    gap = index;
            Assert.That(gap, Is.GreaterThanOrEqualTo(0), "the fixture's bass has a rest between two notes");
            double during = (view.Start(gap) + view.End(gap)) / 2;
            double rest = (view.End(gap) + view.Start(gap + 1)) / 2;

            Xas2TextQuery current = Query("bass.notes", Xas2TextWhich.Current, "{pitch:0}");
            Xas2TextQuery latest = Query("bass.notes", Xas2TextWhich.Latest, "{pitch:0}");
            Assert.That(current.PositionAt(during), Is.EqualTo(gap));
            Assert.That(current.PositionAt(rest), Is.EqualTo(-1));
            Assert.That(latest.PositionAt(rest), Is.EqualTo(gap));
            int pitch = view.Events.Info.AttributeIndex("pitch");
            Assert.That(latest.TextAtTime(rest),
                Is.EqualTo(view.Attribute(gap, pitch).ToString("0", CultureInfo.InvariantCulture)));
        }

        [Test]
        public void Latest_OfHits_IsTheHitThatJustHappened()
        {
            Xas2TextQuery latest = Query("drums.hits", Xas2TextWhich.Latest, "{label}", labels: new[] { "snare" });
            Xas2EventView all = View("drums.hits");
            string[] labels = all.Events.Info.Labels;
            int snare = Array.IndexOf(labels, "snare");
            int seen = 0;
            for (int index = 0; index < all.Count; index++)
            {
                if (all.Label(index) != snare)
                    continue;
                int position = latest.PositionAt(all.Start(index) + 1e-4);
                Assert.That(position, Is.EqualTo(seen), "the filtered view counts snares only");
                Assert.That(latest.TextAt(position), Is.EqualTo("snare"));
                seen++;
            }
            Assert.That(seen, Is.GreaterThan(2));
            Assert.That(latest.Count, Is.EqualTo(seen));
        }

        [Test]
        public void Filter_LeavesOutOtherLabels()
        {
            Xas2EventView view = View("structure.sections");
            string[] labels = view.Events.Info.Labels;
            Xas2TextQuery onlyB = Query("structure.sections", Xas2TextWhich.Current, labels: new[] { "B" });
            for (int index = 0; index < view.Count; index++)
            {
                double t = (view.Start(index) + view.End(index)) / 2;
                string expected = labels[view.Label(index)] == "B" ? "B" : string.Empty;
                Assert.That(onlyB.TextAtTime(t), Is.EqualTo(expected), $"at {t}");
            }
        }

        [Test]
        public void Lead_ReadsAhead_InSecondsAndInBeats()
        {
            Xas2EventView view = View("structure.sections");
            double boundary = view.Start(1);
            Xas2TextQuery plain = Query("structure.sections", Xas2TextWhich.Current);
            Xas2TextQuery seconds = Query("structure.sections", Xas2TextWhich.Current, lead: new Xas2Duration(0.5));
            Assert.That(plain.PositionAt(boundary - 0.3), Is.EqualTo(0));
            Assert.That(seconds.PositionAt(boundary - 0.3), Is.EqualTo(1), "0.5 s ahead is past the boundary");
            Assert.That(seconds.PositionAt(boundary - 0.7), Is.EqualTo(0));

            // Seconds are Timeline seconds: at speed 2 the file runs twice as far.
            Xas2TextQuery fast = Query("structure.sections", Xas2TextWhich.Current, lead: new Xas2Duration(0.5),
                range: new Xas2ClipRange(0, File.Duration, 2));
            Assert.That(fast.PositionAt(boundary - 0.7), Is.EqualTo(1));

            Xas2TextQuery beat = Query("structure.sections", Xas2TextWhich.Current, lead: new Xas2Duration(1, Xas2Unit.Beat));
            Xas2Component beats = File.GetPosition(Xas2Unit.Beat);
            foreach (double t in new[] { boundary - 2, boundary - 0.6, boundary - 0.2, boundary + 0.1 })
            {
                double ahead = t + Xas2Ops.Span(beats, t, 1, Xas2Direction.Forward);
                Assert.That(beat.PositionAt(t), Is.EqualTo(plain.PositionAt(ahead)), $"at {t}");
            }
        }

        // ---- Format ---------------------------------------------------------

        [Test]
        public void Format_EveryToken()
        {
            Xas2EventView view = View("structure.sections");
            Xas2EventStreamInfo info = view.Events.Info;
            Xas2TextQuery query = Query("structure.sections", Xas2TextWhich.Current,
                "{{{label}}} #{number} of {count} at {start:0.00} for {duration:0.0} s, {bars:0} bars, {intensity}, ch {channel}");
            CultureInfo c = CultureInfo.InvariantCulture;
            for (int index = 0; index < view.Count; index++)
            {
                string channel = view.Channel(index) < info.Channels.Length ? info.Channels[view.Channel(index)]
                    : view.Channel(index).ToString(c);
                string expected = "{" + info.Labels[view.Label(index)] + "} #" + (index + 1) + " of " + view.Count
                                  + " at " + view.Start(index).ToString("0.00", c)
                                  + " for " + view.Duration(index).ToString("0.0", c) + " s, "
                                  + view.Attribute(index, info.AttributeIndex("bars")).ToString("0", c) + " bars, "
                                  + view.Attribute(index, info.AttributeIndex("intensity")).ToString(Xas2TextQuery.DefaultNumberFormat, c)
                                  + ", ch " + channel;
                Assert.That(query.TextAt(index), Is.EqualTo(expected));
            }
        }

        [TestCase("{x}", "'structure.sections' has no attribute 'x' (it has: ")]
        [TestCase("Section {label", "is not closed")]
        [TestCase("{bars:0", "is not closed")]
        public void Format_Problems(string format, string expected)
        {
            Xas2TextQuery query = Xas2TextQuery.Create(File, Xas2ClipRange.Whole(File), "structure.sections",
                null, null, null, Xas2TextWhich.Current, default, format, out string problem);
            Assert.That(query, Is.Null);
            Assert.That(problem, Does.Contain(expected));
        }

        [Test]
        public void Stream_Problems_AreWordedAsTheSamplersAre()
        {
            Assert.That(Xas2TextQuery.Create(File, Xas2ClipRange.Whole(File), "no.such", null, null, null,
                Xas2TextWhich.Current, default, "{label}", out string missing), Is.Null);
            Assert.That(missing, Is.EqualTo("the file has no event stream 'no.such'."));
            Assert.That(Xas2TextQuery.Create(File, Xas2ClipRange.Whole(File), "mix.loudness", null, null, null,
                Xas2TextWhich.Current, default, "{label}", out string continuous), Is.Null);
            Assert.That(continuous, Does.Contain("is a continuous signal"));
            Assert.That(Xas2TextQuery.Create(File, Xas2ClipRange.Whole(File), "structure.sections", null,
                new[] { "Z" }, null, Xas2TextWhich.Current, default, "{label}", out string label), Is.Null);
            Assert.That(label, Does.Contain("has no label 'Z'"));
        }

        [Test]
        public void ClipRange_LimitsTheRecords_AndNumbersFromItsStart()
        {
            var range = new Xas2ClipRange(9, 30, 1);
            Xas2EventView view = View("structure.sections");
            int low = view.FirstPossiblyActive(9);
            int high = view.CountBefore(30);
            Xas2TextQuery query = Query("structure.sections", Xas2TextWhich.Current, "{number}/{count}", range);
            Assert.That(query.Low, Is.EqualTo(low));
            Assert.That(query.High, Is.EqualTo(high));
            Assert.That(query.TextAtTime(9), Is.EqualTo("1/" + (high - low)));
            Xas2TextQuery next = Query("structure.sections", Xas2TextWhich.Next, "{label}", range);
            Assert.That(next.PositionAt(29.9), Is.EqualTo(high < view.Count && view.Start(high) <= 29.9 ? high : -1));
            if (high < view.Count)
                Assert.That(next.PositionAt(view.Start(high) - 0.5), Is.EqualTo(-1),
                    "the section after the range's end is not next");

            Xas2TextQuery hits = Query("drums.hits", Xas2TextWhich.Latest, "{number}", range);
            Xas2EventView all = View("drums.hits");
            Assert.That(hits.Low, Is.EqualTo(all.CountBefore(9)));
            Assert.That(hits.PositionAt(8.9), Is.EqualTo(-1), "hits before the range are not shown");
        }

        [Test]
        public void PositionAt_DoesNotAllocate()
        {
            Xas2TextQuery current = Query("structure.sections", Xas2TextWhich.Current);
            Xas2TextQuery beat = Query("drums.hits", Xas2TextWhich.Latest, lead: new Xas2Duration(1, Xas2Unit.Beat));
            int sum = 0;
            for (double t = 0; t < 2; t += 0.01)
                sum += current.PositionAt(t) + beat.PositionAt(t);
            using AllocationMeter meter = AllocationMeter.Start();
            for (double t = 0; t < File.Duration; t += 1.0 / 60)
                sum += current.PositionAt(t) + beat.PositionAt(t);
            long allocated = meter.Bytes;
            Assert.That(sum, Is.Not.EqualTo(int.MinValue));
            Assert.That(allocated, Is.EqualTo(0));
        }
    }
}
