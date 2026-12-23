using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Testing;
using Sonosthesia.Xas;
using UnityEngine;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Xas.Tests
{
    /// <summary>
    /// The XAS version 2 track as a source: what reaches a graph through a
    /// director, a Timeline and a target, against direct calls to the reader.
    /// </summary>
    public sealed class Xas2SourceTests
    {
        private static void AssertClose(float actual, double expected, string context, double tolerance = 1e-5)
        {
            double allowed = tolerance * Math.Max(1.0, Math.Abs(expected));
            if (!(Math.Abs(actual - expected) <= allowed))
                Assert.Fail($"{context}: expected {expected:R}, got {actual:R}");
        }

        // ---------------------------------------------- every request type

        private sealed class Probe
        {
            public RigInput Input;
            /// <summary>What a direct call to the reader gives at a source time.</summary>
            public Func<double, double[]> Expected;
        }

        private static int LastAtOrBefore(Xas2EventView view, double t)
        {
            int found = -1;
            for (int index = 0; index < view.Count; index++)
                if (view.Start(index) <= t)
                    found = index;
            return found;
        }

        private static int FirstAfter(Xas2EventView view, double t)
        {
            for (int index = 0; index < view.Count; index++)
                if (view.Start(index) > t)
                    return index;
            return -1;
        }

        private static int Running(Xas2EventView view, double t)
        {
            int index = LastAtOrBefore(view, t);
            return index >= 0 && t < view.End(index) ? index : -1;
        }

        /// <summary>Every kind of continuous request, each with what the reader says it is.</summary>
        private static List<Probe> Probes(Xas2Rig rig)
        {
            Xas2File file = rig.File;
            Xas2Component loudness = file.GetComponent("mix.loudness");
            Xas2Component spectrum = file.GetComponent("mix.spectrum");
            Xas2Component timbre = file.GetComponent("timbre.position");
            Xas2Component colour = file.GetComponent("test.colour");
            Xas2Component vector = file.GetComponent("test.vector");
            Xas2Component phase = file.GetComponent("bar.phase");
            Xas2Component tension = file.GetComponent("director.tension");
            Xas2Component baked = file.GetComponent("baked.bar.approach");
            Xas2Component barPosition = file.GetPosition(Xas2Unit.Bar);
            Xas2EventView kicks = rig.View("drums.hits", "kick");
            Xas2EventView low = rig.View("mix.onsets", null, "low");
            Xas2EventView full = rig.View("mix.onsets", null, "full");
            Xas2EventView chords = rig.View("harmony.chords");
            Xas2EventView sections = rig.View("structure.sections");
            Xas2EventView peaks = rig.View("structure.roles", "peak");
            Xas2EventView notes = rig.View("bass.notes");
            Xas2EventView drops = rig.View("structure.drops");
            Xas2EventStreamInfo accentInfo = file.GetEvents("director.accents").Info;
            Assert.That(Xas2EventFilter.TryCreate(accentInfo, null, null,
                new[] { new KeyValuePair<string, float>("level", 4f) }, out Xas2EventFilter strong, out _), Is.True);
            Xas2EventView accents = file.GetView("director.accents", strong);
            int root = chords.Events.Info.AttributeIndex("root");
            int cluster = sections.Events.Info.AttributeIndex("cluster");
            int velocity = notes.Events.Info.AttributeIndex("velocity");

            var centred = new Xas2Window(file, loudness, 0, new Xas2WindowSpec
            {
                Width = new Xas2Duration(0.4), Alignment = Xas2Alignment.Centred, Shape = Xas2Shape.Gaussian
            });
            var slope = new Xas2Window(file, loudness, 0, new Xas2WindowSpec
            {
                Width = new Xas2Duration(2, Xas2Unit.Beat), Statistic = Xas2Statistic.Slope, Offset = -0.1
            });
            Xas2EnvelopeSpec punch = Xas2EnvelopeSpec.Default;
            punch.Attack = new Xas2Duration(0.04);
            punch.Lead = new Xas2Duration(0.04);
            punch.Decay = new Xas2Duration(0.5, Xas2Unit.Beat);
            punch.DecayCurve = Xas2Curve.EaseOut;
            punch.ScaleAttribute = kicks.Events.Info.AttributeIndex("velocity");
            var envelope = new Xas2Envelope(file, kicks, punch);
            var approach = new Xas2Envelope(file, drops, Xas2EnvelopeSpec.Approach(
                new Xas2Duration(4, Xas2Unit.Bar), Xas2Curve.EaseIn, new Xas2Duration(1, Xas2Unit.Beat), Xas2Curve.EaseOut));

            double[] One(double value) => new[] { value };
            var probes = new List<Probe>();
            void Add(RigInput input, Func<double, double[]> expected) =>
                probes.Add(new Probe { Input = input, Expected = expected });

            // Values.
            Add("xas:mix.loudness", t => One(loudness.Sample(t)));
            Add("xas:mix.loudness;mode=normalised", t => One(loudness.Normalise(loudness.Sample(t))));
            Add("xas:mix.spectrum;element=5", t => One(spectrum.Sample(t, 5)));
            Add(new RigInput("xas:timbre.position", ControlSignalKind.Continuous, ControlValueType.Vector3),
                t => new[] { timbre.Sample(t, 0), timbre.Sample(t, 1), timbre.Sample(t, 2) });
            Add(new RigInput("xas:test.colour", ControlSignalKind.Continuous, ControlValueType.Color),
                t => new[] { colour.Sample(t, 0), colour.Sample(t, 1), colour.Sample(t, 2), colour.Sample(t, 3) });
            Add(new RigInput("xas:test.vector", ControlSignalKind.Continuous, ControlValueType.Vector2),
                t => new[] { vector.Sample(t, 0), vector.Sample(t, 1) });
            Add(new RigInput("xas:bar.phase;mode=circle", ControlSignalKind.Continuous, ControlValueType.Vector2),
                t => new[] { Math.Cos(2 * Math.PI * phase.Sample(t)), Math.Sin(2 * Math.PI * phase.Sample(t)) });
            Add("xas:director.tension;offset=2bar",
                t => One(tension.Sample(t + Xas2Ops.Span(barPosition, t, 2, Xas2Direction.Forward))));
            Add("xas:director.tension;offset=-0.25s", t => One(tension.Sample(t - 0.25)));
            Add("xas:baked.bar.approach", t => One(baked.Sample(t)));
            Add("xas:mix.loudness;op=window;width=0.4s;align=centred;shape=gaussian", t => One(centred.Evaluate(t)));
            Add("xas:mix.loudness;op=window;width=2beat;stat=slope;offset=-0.1s", t => One(slope.Evaluate(t)));
            Add("xas:metre.tempo;op=metadata", t => One(240.0));

            // Proximity.
            Add("xas:drums.hits;label=kick;op=since", t => One(Xas2Ops.SincePrevious(file, kicks, t)));
            Add("xas:drums.hits;label=kick;op=until;unit=beat", t => One(Xas2Ops.UntilNext(file, kicks, t, Xas2Unit.Beat)));
            Add("xas:mix.onsets;channel=low;op=since;unit=bar", t => One(Xas2Ops.SincePrevious(file, low, t, Xas2Unit.Bar)));
            Add("xas:structure.drops;op=until;unit=section", t => One(Xas2Ops.UntilNext(file, drops, t, Xas2Unit.Section)));
            Add("xas:harmony.chords;op=previous;attr=root", t =>
            {
                int index = LastAtOrBefore(chords, t);
                return One(index < 0 ? 0 : chords.Attribute(index, root));
            });
            Add("xas:structure.sections;op=next;attr=@label", t =>
            {
                int index = FirstAfter(sections, t);
                return One(index < 0 ? 0 : sections.Label(index));
            });
            Add("xas:director.accents;min.level=4;op=count", t => One(LastAtOrBefore(accents, t) + 1));

            // Phase 10: the requests nodes with lanes write, lane by lane (Xas2NodeTests.Lanes_*):
            // Label {i} over kick, snare, hat, and XAS Elements with Outputs set to Lanes.
            foreach (string label in new[] { "snare", "hat" })
            {
                Xas2EventView view = rig.View("drums.hits", label);
                Add($"xas:drums.hits;label={label};op=since", t => One(Xas2Ops.SincePrevious(file, view, t)));
            }
            Add("xas:mix.spectrum", t => One(spectrum.Sample(t, 0)));
            Add("xas:mix.spectrum;element=7", t => One(spectrum.Sample(t, 7)));

            // State.
            Add("xas:bass.notes;op=active;attr=velocity", t =>
            {
                double best = 0;
                for (int index = 0; index < notes.Count; index++)
                    if (notes.Start(index) <= t && t < notes.End(index))
                        best = Math.Max(best, notes.Attribute(index, velocity));
                return One(best);
            });
            Add("xas:structure.roles;label=peak;op=active", t => One(Running(peaks, t) >= 0 ? 1 : 0));
            Add("xas:structure.sections;op=progress", t => One(Xas2Ops.Progress(sections, t)));
            Add("xas:structure.sections;op=elapsed", t =>
            {
                int index = Running(sections, t);
                return One(index < 0 ? 0 : t - sections.Start(index));
            });
            Add("xas:structure.sections;op=remaining;unit=bar", t =>
            {
                int index = Running(sections, t);
                return One(index < 0 ? 0 : Xas2Ops.Distance(file, Xas2Unit.Bar, t, sections.End(index)));
            });
            Add("xas:structure.sections;op=current;attr=cluster", t =>
            {
                int index = Running(sections, t);
                return One(index < 0 ? 0 : sections.Attribute(index, cluster));
            });
            Add("xas:structure.sections;op=index", t => One(Running(sections, t)));

            // Responses.
            Add("xas:drums.hits;label=kick;op=envelope;attack=0.04s;decay=0.5beat;lead=0.04s;fall=ease_out;scale=velocity",
                t => One(envelope.Evaluate(t)));
            Add("xas:structure.drops;op=approach;length=4bar;curve=ease_in;release=1beat;releasecurve=ease_out",
                t => One(approach.Evaluate(t)));
            Add("xas:mix.onsets;channel=full;op=rate;width=1bar;align=centred",
                t => One(Xas2Ops.Rate(file, full, t, new Xas2Duration(1, Xas2Unit.Bar), Xas2Alignment.Centred)));

            // Phase 9: glide, span and label maps.
            int intensity = sections.Events.Info.AttributeIndex("intensity");
            var intensities = new float[sections.Count];
            for (int index = 0; index < intensities.Length; index++)
                intensities[index] = sections.Attribute(index, intensity);
            var roots = new float[chords.Count];
            for (int index = 0; index < roots.Length; index++)
                roots[index] = chords.Attribute(index, root);
            string[] sectionLabels = sections.Events.Info.Labels;
            var mappedLabels = new float[sections.Count];
            for (int index = 0; index < mappedLabels.Length; index++)
                mappedLabels[index] = sectionLabels[sections.Label(index)] == "B" ? 7f : -1f;
            var sectionGlide = new Xas2Glide(file, sections, 0, sections.Count, intensities, new Xas2Duration(1, Xas2Unit.Bar),
                Xas2Curve.EaseInOut, Xas2GlidePlacement.Before, 0);
            var rootGlide = new Xas2Glide(file, chords, 0, chords.Count, roots, new Xas2Duration(1, Xas2Unit.Beat),
                Xas2Curve.Linear, Xas2GlidePlacement.Centre, 12);
            var labelGlide = new Xas2Glide(file, sections, 0, sections.Count, mappedLabels, new Xas2Duration(0.5),
                Xas2Curve.EaseInOut, Xas2GlidePlacement.After, 0);
            Add("xas:structure.sections;op=glide;attr=intensity;length=1bar", t => One(sectionGlide.Value(t)));
            Add("xas:structure.sections;op=glide;attr=intensity;length=1bar;part=mix",
                t => One(sectionGlide.Evaluate(t, Xas2GlidePart.Mix)));
            Add("xas:harmony.chords;op=glide;attr=root;length=1beat;curve=linear;place=centre;wrap=12", t => One(rootGlide.Value(t)));
            Add("xas:structure.sections;op=glide;attr=@label;length=0.5s;place=after;part=from;map.B=7",
                t => One(labelGlide.Evaluate(t, Xas2GlidePart.From)));
            Add("xas:mix.spectrum;element=1;span=3", t => One((spectrum.Sample(t, 1) + spectrum.Sample(t, 2) + spectrum.Sample(t, 3)) / 3));
            Add("xas:structure.sections;op=current;attr=@label;map.B=7", t =>
            {
                int index = Running(sections, t);
                return One(index < 0 ? 0 : mappedLabels[index]);
            });
            return probes;
        }

        private static RigInput[] Inputs(List<Probe> probes)
        {
            var inputs = new RigInput[probes.Count];
            for (int index = 0; index < inputs.Length; index++)
                inputs[index] = probes[index].Input;
            return inputs;
        }

        private static void ReadInto(Xas2Rig rig, List<Probe> probes, int index, float[] into)
        {
            switch (probes[index].Input.ValueType)
            {
                case ControlValueType.Vector2:
                {
                    Vector2 value = rig.Value<Vector2>(index);
                    into[0] = value.x;
                    into[1] = value.y;
                    break;
                }
                case ControlValueType.Vector3:
                {
                    Vector3 value = rig.Value<Vector3>(index);
                    into[0] = value.x;
                    into[1] = value.y;
                    into[2] = value.z;
                    break;
                }
                case ControlValueType.Color:
                {
                    Color value = rig.Value<Color>(index);
                    into[0] = value.r;
                    into[1] = value.g;
                    into[2] = value.b;
                    into[3] = value.a;
                    break;
                }
                default:
                    into[0] = rig.Value(index);
                    break;
            }
        }

        [Test]
        public void Values_EqualDirectReaderCalls()
        {
            using var rig = new Xas2Rig();
            List<Probe> probes = Probes(rig);
            rig.SetGraph(Inputs(probes));
            rig.AddClip();
            rig.Build();

            var read = new float[4];
            // Before the first event, on events, across the changes of metre, near the end.
            double[] times = { 0.0, 0.25, 0.5, 2.5, 3.37, 8.5, 9.1, 16.5, 17.03, 22.9, 28.5, 30.0, 36.5, 39.75, 41.2 };
            foreach (double t in times)
            {
                rig.Step(t);
                for (int index = 0; index < probes.Count; index++)
                {
                    double[] expected = probes[index].Expected(t);
                    ReadInto(rig, probes, index, read);
                    for (int element = 0; element < expected.Length; element++)
                        AssertClose(read[element], expected[element], $"{probes[index].Input.Name}[{element}] at t={t}");
                }
            }
            Assert.That(rig.Target.Problems, Is.Empty, string.Join(" | ", rig.Target.Problems));
        }

        /// <summary>
        /// The value at a time is the same bits whether the time is reached by
        /// playing forward, by a seek, or by scrubbing backwards.
        /// </summary>
        [Test]
        public void Values_AreExactUnderSeekAndReverseScrub()
        {
            using var rig = new Xas2Rig();
            List<Probe> probes = Probes(rig);
            rig.SetGraph(Inputs(probes));
            rig.AddClip();
            rig.Build();

            const int frames = 240;
            var times = new double[frames];
            for (int frame = 0; frame < frames; frame++)
                times[frame] = 15.0 + frame / 60.0;      // across the first change of metre
            var forward = new float[frames, probes.Count, 4];
            var read = new float[4];

            rig.Step(times[0] - 1.0 / 60);
            for (int frame = 0; frame < frames; frame++)
            {
                rig.Step(times[frame]);
                Assert.That(rig.Target.LastHeader.Direction, Is.EqualTo(ControlPlaybackDirection.Forward));
                Assert.That(rig.Target.LastHeader.IsDiscontinuous, Is.False);
                for (int index = 0; index < probes.Count; index++)
                {
                    Array.Clear(read, 0, 4);
                    ReadInto(rig, probes, index, read);
                    for (int element = 0; element < 4; element++)
                        forward[frame, index, element] = read[element];
                }
            }

            void Compare(int frame, string how)
            {
                for (int index = 0; index < probes.Count; index++)
                {
                    Array.Clear(read, 0, 4);
                    ReadInto(rig, probes, index, read);
                    for (int element = 0; element < 4; element++)
                        if (BitConverter.SingleToInt32Bits(read[element])
                            != BitConverter.SingleToInt32Bits(forward[frame, index, element]))
                            Assert.Fail($"{probes[index].Input.Name}[{element}] {how} at t={times[frame]:R}: {read[element]:R} against {forward[frame, index, element]:R} when played");
                }
            }

            // Reverse scrubbing.
            for (int frame = frames - 1; frame >= 0; frame--)
            {
                rig.Step(times[frame]);
                if (frame < frames - 1)
                    Assert.That(rig.Target.LastHeader.Direction, Is.EqualTo(ControlPlaybackDirection.Reverse));
                Compare(frame, "scrubbed backwards");
            }

            // Seeks, in a random order.
            var random = new System.Random(3);
            for (int step = 0; step < frames; step++)
            {
                int frame = random.Next(frames);
                rig.Step(times[frame]);
                Compare(frame, "after a seek");
            }
        }

        // ---------------------------------------------------------- triggers

        private static int CollectEvents(Xas2Rig rig, int input, List<(double time, float offset, float payload)> into)
        {
            int count = rig.EventCount(input);
            for (int index = 0; index < count; index++)
            {
                float payload = rig.EventPayload(input, index, out float offset);
                into.Add((rig.Director.time, offset, payload));
            }
            return count;
        }

        [Test]
        public void Triggers_FireOncePerRecord_WithExactOffsets_WhenPlayingForward()
        {
            using var rig = new Xas2Rig(
                RigInput.Event("xas:drums.hits;label=kick;op=trigger"),
                RigInput.Event("xas:drums.hits;label=kick;op=trigger;attr=velocity"),
                RigInput.Event("xas:drums.hits;label=kick;op=trigger;lead=0.05s"),
                RigInput.Event("xas:drums.hits;label=kick;op=trigger;lead=1beat"),
                RigInput.Event("xas:bass.notes;op=trigger;attr=pitch;edge=end"),
                RigInput.Event("xas:structure.sections;op=trigger;attr=@label"));
            rig.AddClip();
            rig.Build();

            Xas2File file = rig.File;
            Xas2EventView kicks = rig.View("drums.hits", "kick");
            Xas2EventView notes = rig.View("bass.notes");
            Xas2EventView sections = rig.View("structure.sections");
            int velocity = kicks.Events.Info.AttributeIndex("velocity");
            int pitch = notes.Events.Info.AttributeIndex("pitch");
            Xas2Component beats = file.GetPosition(Xas2Unit.Beat);

            const double from = 6.0, to = 12.0;
            var events = new List<(double time, float offset, float payload)>[6];
            for (int input = 0; input < 6; input++)
                events[input] = new List<(double, float, float)>();
            const double step = 1.0 / 60;
            int frames = (int)Math.Round((to - from) / step);
            rig.Step(from);
            Assert.That(rig.Target.GetBinding(0).Capacity, Is.EqualTo(6 * Xas2TrackMixerBehaviour.EventsPerRequest),
                "the binding's event capacity follows the number of event requests");
            for (int frame = 1; frame <= frames; frame++)
            {
                rig.Step(from + frame * step);
                for (int input = 0; input < 6; input++)
                    CollectEvents(rig, input, events[input]);
            }

            // What should have fired: fire times in (from, to].
            void Check(int input, List<(double fire, float payload)> expected, string what)
            {
                Assert.That(events[input].Count, Is.EqualTo(expected.Count), what);
                Assert.That(expected.Count, Is.GreaterThan(0), what);
                for (int index = 0; index < expected.Count; index++)
                {
                    (double time, float offset, float payload) = events[input][index];
                    Assert.That(offset, Is.LessThanOrEqualTo(0f), what);
                    Assert.That(offset, Is.GreaterThan(-(float)step - 1e-6f), what);
                    Assert.That(time + offset, Is.EqualTo(expected[index].fire).Within(1e-5), $"{what} event {index}");
                    Assert.That(payload, Is.EqualTo(expected[index].payload).Within(1e-6f), $"{what} event {index}");
                }
            }

            var plain = new List<(double, float)>();
            var scaled = new List<(double, float)>();
            var early = new List<(double, float)>();
            var beatEarly = new List<(double, float)>();
            for (int index = 0; index < kicks.Count; index++)
            {
                double start = kicks.Start(index);
                if (start > from && start <= to)
                {
                    plain.Add((start, 1f));
                    scaled.Add((start, kicks.Attribute(index, velocity)));
                }
                if (start - 0.05 > from && start - 0.05 <= to)
                    early.Add((start - 0.05, 1f));
                double fire = start - Xas2Ops.Span(beats, start, 1, Xas2Direction.Back);
                if (fire > from && fire <= to)
                    beatEarly.Add((fire, 1f));
            }
            var ends = new List<(double, float)>();
            for (int index = 0; index < notes.Count; index++)
                if (notes.End(index) > from && notes.End(index) <= to)
                    ends.Add((notes.End(index), notes.Attribute(index, pitch)));
            ends.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            var boundaries = new List<(double, float)>();
            for (int index = 0; index < sections.Count; index++)
                if (sections.Start(index) > from && sections.Start(index) <= to)
                    boundaries.Add((sections.Start(index), sections.Label(index)));

            Check(0, plain, "kicks");
            Check(1, scaled, "kicks with velocity");
            Check(2, early, "kicks 50 ms early");
            Check(3, beatEarly, "kicks one beat early");
            Check(4, ends, "note ends");
            Check(5, boundaries, "section starts");
            Assert.That(rig.Target.GetBinding(0).DroppedEvents, Is.EqualTo(0));
        }

        [Test]
        public void Triggers_FollowTheFrameRules()
        {
            using var rig = new Xas2Rig(RigInput.Event("xas:drums.hits;label=kick;op=trigger"));
            rig.AddClip();
            rig.Build();
            Xas2EventView kicks = rig.View("drums.hits", "kick");
            double kick = kicks.Start(4);
            Assume.That(kicks.Start(5) - kick, Is.GreaterThan(0.2));

            // A seek that lands exactly on a record fires it, with no offset.
            rig.Step(kick + 5);
            rig.Step(kick);
            Assert.That(rig.Target.LastHeader.IsDiscontinuous, Is.True);
            Assert.That(rig.EventCount(0), Is.EqualTo(1), "seek onto the record");
            rig.EventPayload(0, 0, out float offset);
            Assert.That(offset, Is.EqualTo(0f));

            // A seek that lands just after it does not.
            rig.Step(kick + 5);
            rig.Step(kick + 0.001);
            Assert.That(rig.EventCount(0), Is.EqualTo(0), "seek past the record");

            // The first frame fires only a record exactly on it.
            rig.Build();
            rig.Step(kick);
            Assert.That(rig.Target.LastHeader.Discontinuity, Is.Not.EqualTo(ControlDiscontinuity.None));
            Assert.That(rig.EventCount(0), Is.EqualTo(1), "first frame on the record");

            // Playing forward across it fires once.
            rig.Step(kick - 0.2);
            rig.Step(kick - 0.2 + 1.0 / 60);
            int fired = 0;
            for (int frame = 2; frame < 24; frame++)
            {
                rig.Step(kick - 0.2 + frame / 60.0);
                fired += rig.EventCount(0);
            }
            Assert.That(fired, Is.EqualTo(1), "forward across the record");

            // Paused: nothing.
            rig.Step(rig.Director.time);
            Assert.That(rig.EventCount(0), Is.EqualTo(0), "paused");

            // Backwards across it: nothing.
            double here = rig.Director.time;
            fired = 0;
            for (int frame = 1; frame < 24; frame++)
            {
                rig.Step(here - frame / 60.0);
                Assert.That(rig.Target.LastHeader.Direction, Is.EqualTo(ControlPlaybackDirection.Reverse));
                fired += rig.EventCount(0);
            }
            Assert.That(here - 23 / 60.0, Is.LessThan(kick));
            Assert.That(fired, Is.EqualTo(0), "reverse across the record");
        }

        [Test]
        public void Triggers_FireARecordAtTheStartOfAClipThatBecomesActiveWhilePlaying()
        {
            using var rig = new Xas2Rig(RigInput.Event("xas:drums.hits;label=kick;op=trigger"));
            Xas2EventView kicks = rig.View("drums.hits", "kick");
            double kick = kicks.Start(6);
            // The clip starts at 2 s on the Timeline, and its first source time is exactly a kick.
            rig.AddClip(2.0, 5.0, kick);
            rig.Build();

            const double step = 1.0 / 60;
            int fired = 0;
            float offset = 1f;
            double at = 0;
            rig.Step(1.9);
            for (int frame = 1; frame <= 12; frame++)
            {
                double time = 1.9 + frame * step;
                rig.Step(time);
                if (rig.EventCount(0) > 0)
                {
                    fired += rig.EventCount(0);
                    rig.EventPayload(0, 0, out offset);
                    at = time;
                }
            }
            Assert.That(fired, Is.EqualTo(1), "the record at the clip's start fires once");
            Assert.That(at, Is.GreaterThanOrEqualTo(2.0).And.LessThan(2.0 + step + 1e-6), "on the first frame of the clip");
            Assert.That(at + offset, Is.EqualTo(2.0).Within(1e-5), "placed at the clip's start");
        }

        // ------------------------------------------- clip-in, speed and range

        /// <summary>
        /// Spike S6: the clip playable's time is the source time, with
        /// Timeline's clip-in and speed applied. Durations in seconds on a
        /// request are Timeline seconds; results in seconds are too.
        /// </summary>
        [Test]
        public void ClipInAndSpeed_GiveTheSourceTime()
        {
            const double speed = 1.5, clipIn = 3.0, clipStart = 2.0, clipLength = 10.0;
            using var rig = new Xas2Rig(
                "xas:mix.loudness",
                "xas:drums.hits;label=kick;op=since",
                "xas:drums.hits;label=kick;op=until;unit=beat",
                "xas:mix.loudness;op=window;width=0.4s",
                "xas:mix.loudness;op=window;width=0.4s;stat=slope",
                "xas:mix.onsets;channel=full;op=rate;width=2s",
                "xas:drums.hits;label=kick;op=envelope;decay=0.3s",
                "xas:director.tension;offset=0.5s",
                "xas:structure.sections;op=until",
                "xas:structure.sections;op=count",
                "xas:drums.hits;label=kick;op=count",
                "xas:structure.sections;op=elapsed");
            rig.AddClip(clipStart, clipLength, clipIn, speed);
            rig.Build();

            Xas2File file = rig.File;
            Xas2Component loudness = file.GetComponent("mix.loudness");
            Xas2Component tension = file.GetComponent("director.tension");
            Xas2EventView kicks = rig.View("drums.hits", "kick");
            Xas2EventView full = rig.View("mix.onsets", null, "full");
            Xas2EventView sections = rig.View("structure.sections");
            var window = new Xas2Window(file, loudness, 0, new Xas2WindowSpec { Width = new Xas2Duration(0.4 * speed) });
            var slope = new Xas2Window(file, loudness, 0, new Xas2WindowSpec
            {
                Width = new Xas2Duration(0.4 * speed), Statistic = Xas2Statistic.Slope
            });
            Xas2EnvelopeSpec spec = Xas2EnvelopeSpec.Default;
            spec.Decay = new Xas2Duration(0.3 * speed);
            var envelope = new Xas2Envelope(file, kicks, spec);

            foreach (double director in new[] { 4.0, 6.5, 9.0, 11.3 })
            {
                rig.Step(director);
                // The hand calculation of S6: at director time 4, 3 + (4 - 2) * 1.5 = 6.
                double t = clipIn + (director - clipStart) * speed;
                if (director == 4.0)
                    Assert.That(t, Is.EqualTo(6.0));
                string at = $"director {director}, source {t}";
                AssertClose(rig.Value(0), loudness.Sample(t), "value " + at);
                AssertClose(rig.Value(1), Xas2Ops.SincePrevious(file, kicks, t) / speed, "since in Timeline seconds " + at);
                AssertClose(rig.Value(2), Xas2Ops.UntilNext(file, kicks, t, Xas2Unit.Beat), "until in beats " + at);
                AssertClose(rig.Value(3), window.Evaluate(t), "window " + at);
                AssertClose(rig.Value(4), slope.Evaluate(t) * speed, "slope per Timeline second " + at, 1e-4);
                AssertClose(rig.Value(5),
                    Xas2Ops.Rate(file, full, t, new Xas2Duration(2 * speed), Xas2Alignment.Trailing,
                        full.CountBefore(clipIn), full.Count) * speed, "rate per Timeline second " + at);
                AssertClose(rig.Value(6), envelope.Evaluate(t, kicks.CountBefore(clipIn), kicks.Count), "envelope " + at);
                AssertClose(rig.Value(7), tension.Sample(t + 0.5 * speed), "offset " + at);
                AssertClose(rig.Value(11), (t - sections.Start(Running(sections, t))) / speed, "elapsed " + at);

                // The clip plays the file from 3 s to 18 s: the section that starts at 28.5 s will not happen.
                double clipEnd = clipIn + clipLength * speed;
                int next = FirstAfter(sections, t);
                double until = next >= 0 && sections.Start(next) < clipEnd
                    ? (sections.Start(next) - t) / speed
                    : file.Duration / speed;
                AssertClose(rig.Value(8), until, "until the next section " + at);
                // Sections are counted from the one running where the clip starts; kicks from the clip's start.
                AssertClose(rig.Value(9), LastAtOrBefore(sections, t) + 1, "sections so far " + at);
                int kicksSoFar = 0;
                for (int index = 0; index < kicks.Count; index++)
                    if (kicks.Start(index) >= clipIn && kicks.Start(index) <= t)
                        kicksSoFar++;
                AssertClose(rig.Value(10), kicksSoFar, "kicks so far " + at);
            }

            // Just before the clip's last section boundary inside the range, and after it.
            rig.Step(clipStart + (17.0 - clipIn) / speed);
            AssertClose(rig.Value(8), file.Duration / speed, "no later section in the part the clip plays");
        }

        [Test]
        public void TwoClips_BlendByTimelineWeight()
        {
            using var rig = new Xas2Rig(
                new RigInput("xas:mix.loudness"),
                new RigInput("xas:bar.position", ControlSignalKind.Continuous, ControlValueType.Float, ControlCombine.Last),
                new RigInput("xas:director.tension", ControlSignalKind.Continuous, ControlValueType.Float, ControlCombine.Max));
            TimelineClip first = rig.AddClip(0, 10, 0);
            TimelineClip second = rig.AddClip(8, 10, 20);
            first.blendOutDuration = 2;
            second.blendInDuration = 2;
            rig.Build();

            Xas2Component loudness = rig.File.GetComponent("mix.loudness");
            Xas2Component position = rig.File.GetComponent("bar.position");
            Xas2Component tension = rig.File.GetComponent("director.tension");

            rig.Step(5);
            AssertClose(rig.Value(0), loudness.Sample(5), "one clip");

            rig.Step(9);    // halfway through the blend
            double a = 9, b = 20 + (9 - 8);
            AssertClose(rig.Value(0), 0.5 * loudness.Sample(a) + 0.5 * loudness.Sample(b), "Blend: by weight", 1e-4);
            AssertClose(rig.Value(1), position.Sample(b), "Last: the later clip");
            AssertClose(rig.Value(2), Math.Max(tension.Sample(a), tension.Sample(b)), "Max");

            rig.Step(8.5);  // a quarter of the way: weights follow the Timeline's mix curves
            a = 8.5;
            b = 20.5;
            float blended = rig.Value(0);
            double low = Math.Min(loudness.Sample(a), loudness.Sample(b));
            double high = Math.Max(loudness.Sample(a), loudness.Sample(b));
            Assert.That(blended, Is.InRange(low - 1e-4, high + 1e-4));
            Assert.That(Math.Abs(blended - loudness.Sample(a)), Is.LessThan(Math.Abs(blended - loudness.Sample(b))),
                "nearer the outgoing clip early in the blend");

            rig.Step(15);
            AssertClose(rig.Value(0), loudness.Sample(20 + 7), "the second clip alone");

            rig.Step(19);   // after both clips
            Assert.That(rig.Available(0), Is.False, "no clip: the input is unavailable");
        }

        [Test]
        public void TwoTracks_AnswerTheirOwnNamespaces()
        {
            using var rig = new Xas2Rig("xas:mix.loudness", "other:mix.loudness");
            rig.AddClip();
            Xas2Track second = rig.Timeline.CreateTrack<Xas2Track>(null, "Other");
            second.SignalNamespace = "other";
            TimelineClip clip = second.CreateClip<Xas2Clip>();
            ((Xas2Clip)clip.asset).Analysis = rig.Analysis;
            clip.start = 0;
            clip.clipIn = 12;
            clip.duration = 20;
            rig.Director.SetGenericBinding(second, rig.Target);
            rig.Build();

            Xas2Component loudness = rig.File.GetComponent("mix.loudness");
            rig.Step(4);
            AssertClose(rig.Value(0), loudness.Sample(4), "the default namespace");
            AssertClose(rig.Value(1), loudness.Sample(16), "the other track");
            Assert.That(rig.Target.BindingCount, Is.EqualTo(2));
        }

        // ------------------------------------------------- problems and setup

        [Test]
        public void WhatAFileCannotAnswer_IsReportedAndLeftUnavailable()
        {
            using var rig = new Xas2Rig(
                "xas:mix.loudness",
                "xas:no.such.signal",
                "xas:drums.hits;label=cowbell;op=since",
                "xas:drums.hits;op=previous;attr=loudness",
                "xas:mix.loudness;op=since",
                "xas:drums.hits",
                "xas:mix.spectrum;element=9",
                "xas:drums.hits;op=explode",
                new RigInput("xas:mix.loudness;mode=normalised", ControlSignalKind.Continuous, ControlValueType.Vector3),
                "xas:nothing.here;op=metadata",
                "xas:drums.hits;label=kick;op=until");
            rig.AddClip();
            rig.Build();
            Assert.DoesNotThrow(() => rig.Step(3.0));
            Assert.DoesNotThrow(() => rig.Step(3.1));

            Assert.That(rig.Available(0), Is.True, "a good request beside bad ones still plays");
            Assert.That(rig.Available(10), Is.True);
            for (int input = 1; input <= 9; input++)
                if (input != 8)
                    Assert.That(rig.Available(input), Is.False, $"input {input} holds its default");
            Assert.That(rig.Target.TryGetInputValue("xas:mix.loudness;mode=normalised", out Vector3 _), Is.False);

            string problems = string.Join("\n", rig.Target.Problems);
            Assert.That(problems, Does.Contain("no continuous signal 'no.such.signal'"));
            Assert.That(problems, Does.Contain("no label 'cowbell'").And.Contain("kick, snare, hat"));
            Assert.That(problems, Does.Contain("no attribute 'loudness'"));
            Assert.That(problems, Does.Contain("'mix.loudness' is a continuous signal, not an event stream"));
            Assert.That(problems, Does.Contain("'drums.hits' is an event stream, not a continuous signal"));
            Assert.That(problems, Does.Contain("element 9 does not exist").Or.Contain("has 8 elements"));
            Assert.That(problems, Does.Contain("unknown op 'explode'"));
            Assert.That(problems, Does.Contain("needs 3"));
            Assert.That(problems, Does.Contain("no number at 'nothing.here'"));
        }

        [Test]
        public void VersionOneAndBrokenAssets_AreInertNotErrors()
        {
            byte[] versionOne = Xas2Rig.FixtureBytes();
            versionOne[3] = (byte)'1';
            Xas2Analysis old = Xas2Analysis.CreateFromBytes(versionOne, "Old");
            // A byte of the first chunk's payload.
            byte[] damaged = Xas2Rig.FixtureBytes();
            int index = (int)BitConverter.ToInt64(damaged, 32);
            int chunk = (int)BitConverter.ToInt64(damaged, index + Xas2File.IndexHeaderSize + 8);
            damaged[chunk + Xas2File.ChunkHeaderSize + 5] ^= 0x40;
            Xas2Analysis broken = Xas2Analysis.CreateFromBytes(damaged, "Broken");
            Xas2Analysis nothing = Xas2Analysis.CreateFromBytes(new byte[] { 1, 2, 3 }, "Nothing");
            try
            {
                Assert.That(old.FormatVersion, Is.EqualTo(1));
                Assert.That(old.IsValid, Is.False);
                Assert.That(old.Error, Does.Contain("version 1"));
                Assert.That(old.File, Is.Null);
                Assert.That(broken.IsValid, Is.False);
                Assert.That(broken.FormatVersion, Is.EqualTo(2));
                Assert.That(broken.Error, Does.Contain("checksum"));
                Assert.That(nothing.IsValid, Is.False);
                Assert.That(nothing.Error, Does.Contain("not an XAS file"));

                using var rig = new Xas2Rig("xas:mix.loudness");
                rig.AddClip(0, 10, 0, 1, old);
                rig.Build();
                Assert.DoesNotThrow(() => rig.Step(1));
                Assert.That(rig.Available(0), Is.False);
                Assert.That(string.Join("\n", rig.Target.Problems), Does.Contain("cannot play").And.Contain("version 1"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(old);
                UnityEngine.Object.DestroyImmediate(broken);
                UnityEngine.Object.DestroyImmediate(nothing);
            }
        }

        /// <summary>
        /// Spike S1: the track's schema follows the graph. Changing the graph
        /// of a bound target changes what the track provides, with no rebuild
        /// of the Timeline.
        /// </summary>
        [Test]
        public void Schema_FollowsTheGraph()
        {
            using var rig = new Xas2Rig("xas:mix.loudness", "speed");
            rig.AddClip();
            rig.Build();
            Xas2Component loudness = rig.File.GetComponent("mix.loudness");
            Xas2Component tension = rig.File.GetComponent("director.tension");

            rig.Step(2);
            AssertClose(rig.Value(0), loudness.Sample(2), "before the graph changes");
            ControlSourceBinding binding = rig.Target.GetBinding(0);
            Assert.That(binding.SchemaCount, Is.EqualTo(1), "one entry: the one request, not the plain input");
            Assert.That(binding.GetSchema(0).Name, Is.EqualTo("xas:mix.loudness"));

            rig.SetGraph("xas:director.tension", "xas:mix.loudness;mode=normalised", "xas:drums.hits;label=kick;op=since");
            Assert.That(rig.Target.GetBinding(0), Is.SameAs(binding), "the binding survives");
            Assert.That(binding.SchemaCount, Is.EqualTo(3));
            rig.Step(2.5);
            AssertClose(rig.Value(0), tension.Sample(2.5), "a request the old graph did not make");
            AssertClose(rig.Value(1), loudness.Normalise(loudness.Sample(2.5)), "the same signal, another request");
            AssertClose(rig.Value(2), Xas2Ops.SincePrevious(rig.File, rig.View("drums.hits", "kick"), 2.5), "an event request");

            rig.Target.SetGraph(null);
            Assert.That(binding.SchemaCount, Is.EqualTo(0));
            Assert.DoesNotThrow(() => rig.Step(3));

            rig.SetGraph("xas:mix.loudness");
            rig.Step(3.5);
            AssertClose(rig.Value(0), loudness.Sample(3.5), "after the graph returns");
        }

        [Test]
        public void SteadyState_DoesNotAllocate()
        {
            using var rig = new Xas2Rig();
            List<Probe> probes = Probes(rig);
            var inputs = new List<RigInput>(Inputs(probes))
            {
                RigInput.Event("xas:drums.hits;op=trigger;attr=velocity"),
                RigInput.Event("xas:mix.onsets;op=trigger;lead=0.05s"),
                RigInput.Event("xas:bass.notes;op=trigger;edge=end"),
                RigInput.Event("xas:structure.sections;op=trigger;attr=@label;map.A=1;mapelse=0")
            };
            rig.SetGraph(inputs.ToArray());
            rig.AddClip();
            rig.Build();

            const double step = 1.0 / 60;
            double time = 5.0;
            for (int frame = 0; frame < 120; frame++, time += step)
                rig.Step(time);

            Assert.That(rig.Target.Executor.TryGetOutputIndex("o" + probes.Count, out int eventOutput), Is.True);
            using AllocationMeter meter = AllocationMeter.Start();
            int events = 0;
            for (int frame = 0; frame < 300; frame++, time += step)
            {
                rig.Director.time = time;
                rig.Director.Evaluate();
                rig.Target.Evaluate();
                events += rig.Target.Executor.GetOutputEventCount(eventOutput);
            }
            long allocated = meter.Bytes;

            Assert.That(events, Is.GreaterThan(10), "events flowed while measuring");
            Assert.That(allocated, Is.EqualTo(0), "300 frames through track, target and graph");
            Assert.That(rig.Target.Problems, Is.Empty, string.Join(" | ", rig.Target.Problems));
        }
    }
}
