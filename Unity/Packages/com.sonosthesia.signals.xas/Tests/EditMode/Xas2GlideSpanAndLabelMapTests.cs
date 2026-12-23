using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Xas;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Signals.Xas.Tests
{
    /// <summary>
    /// Control Signals Phase 9 §4: the glide request, the span key and label
    /// maps. These are Unity additions with no conformance cases, so each is
    /// checked against a reference computed here from the reader's records.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class Xas2GlideSpanAndLabelMapTests
    {
        private static Xas2Analysis _analysis;

        private static Xas2File File
        {
            get
            {
                if (_analysis == null)
                    _analysis = Xas2Rig.FixtureAnalysis("Phase9");
                return _analysis.File;
            }
        }

        [OneTimeTearDown]
        public void TearDown()
        {
            if (_analysis != null)
                UnityEngine.Object.DestroyImmediate(_analysis);
            _analysis = null;
        }

        private static Xas2Sampler Bind(string name, Xas2ClipRange? range = null)
        {
            Assert.That(Xas2Request.TryParse(name, out Xas2Request request, out string error), Is.True, error);
            Xas2Sampler sampler = Xas2Sampler.Create(request, ControlValueType.Float, File, range ?? Xas2ClipRange.Whole(File),
                out string problem);
            Assert.That(sampler, Is.Not.Null, problem);
            return sampler;
        }

        private static float Eval(Xas2Sampler sampler, double t)
        {
            Span<float> value = stackalloc float[4];
            sampler.Evaluate(t, value);
            return value[0];
        }

        private static Xas2EventView View(string stream)
        {
            Assert.That(Xas2EventFilter.TryCreate(File.GetEvents(stream).Info, null, null, null, out Xas2EventFilter filter, out _),
                Is.True);
            return File.GetView(stream, filter);
        }

        // ---- names ------------------------------------------------------------------

        private static IEnumerable<Xas2Request> Samples()
        {
            yield return Xas2Request.NewGlide("structure.sections", "intensity");
            Xas2Request full = Xas2Request.NewGlide("harmony.chords", "root");
            full.Labels = new[] { "Am", "C" };
            full.Length = new Xas2Duration(2, Xas2Unit.Bar);
            full.Curve = Xas2Curve.Linear;
            full.Placement = Xas2GlidePlacement.Centre;
            full.Wrap = 12;
            full.Part = Xas2GlidePart.Mix;
            yield return full;
            Xas2Request after = Xas2Request.NewGlide("structure.sections", Xas2Request.LabelAttribute);
            after.Placement = Xas2GlidePlacement.After;
            after.Part = Xas2GlidePart.From;
            after.LabelMap = new[] { new KeyValuePair<string, float>("C# minor", 3), new KeyValuePair<string, float>("7/8 2+2+3", 1.5f) };
            after.MapElse = 9;
            yield return after;
            yield return new Xas2Request { Signal = "mix.spectrum", Element = 3, Span = 3 };
            yield return new Xas2Request { Signal = "mix.spectrum", Span = 2, Mode = Xas2ValueMode.Normalised, Offset = new Xas2Duration(1, Xas2Unit.Beat) };
            yield return new Xas2Request
            {
                Signal = "structure.roles", Op = Xas2RequestOp.Current, Attribute = Xas2Request.LabelAttribute,
                LabelMap = new[] { new KeyValuePair<string, float>("peak", 2), new KeyValuePair<string, float>("intro", 0) }
            };
            yield return new Xas2Request
            {
                Signal = "structure.sections", Op = Xas2RequestOp.Trigger, Attribute = Xas2Request.LabelAttribute,
                LabelMap = new[] { new KeyValuePair<string, float>("A", 1) }, MapElse = 0
            };
            yield return new Xas2Request
            {
                Signal = "structure.roles", Op = Xas2RequestOp.Active, Attribute = Xas2Request.LabelAttribute, MapElse = 4
            };
            foreach (Xas2RequestOp op in new[] { Xas2RequestOp.Previous, Xas2RequestOp.Next })
                yield return new Xas2Request
                {
                    Signal = "drums.patterns", Op = op, Attribute = Xas2Request.LabelAttribute,
                    LabelMap = new[] { new KeyValuePair<string, float>("p=1;x|y%", 7) }
                };
        }

        [Test]
        public void Names_RoundTripAndAreCanonical()
        {
            var seen = new HashSet<string>();
            foreach (Xas2Request request in Samples())
            {
                string name = request.ToName();
                Assert.That(Xas2Request.TryParse(name, out Xas2Request parsed, out string error), Is.True, $"{name}: {error}");
                Assert.That(parsed.ToName(), Is.EqualTo(name));
                Assert.That(parsed.Op, Is.EqualTo(request.Op), name);
                Assert.That(parsed.Kind, Is.EqualTo(request.Kind), name);
                Assert.That(parsed.LabelMap, Is.EquivalentTo(request.LabelMap), name);
                Assert.That(parsed.MapElse, Is.EqualTo(request.MapElse), name);
                Assert.That(seen.Add(name), Is.True, name);
            }

            // Defaults are left out.
            Assert.That(Xas2Request.NewGlide("structure.sections", "intensity").ToName(),
                Is.EqualTo("xas:structure.sections;op=glide;attr=intensity"));
            Assert.That(new Xas2Request { Signal = "mix.spectrum", Span = 1 }.ToName(), Is.EqualTo("xas:mix.spectrum"));

            // Every key, in canonical order.
            Xas2Request every = Xas2Request.NewGlide("harmony.chords", Xas2Request.LabelAttribute);
            every.Length = new Xas2Duration(1, Xas2Unit.Beat);
            every.Curve = Xas2Curve.Linear;
            every.Placement = Xas2GlidePlacement.Centre;
            every.Wrap = 12;
            every.Part = Xas2GlidePart.To;
            every.LabelMap = new[] { new KeyValuePair<string, float>("G", 7), new KeyValuePair<string, float>("Am", 9) };
            every.MapElse = 0;
            Assert.That(every.ToName(), Is.EqualTo(
                "xas:harmony.chords;op=glide;attr=@label;length=1beat;curve=linear;place=centre;wrap=12;part=to;map.Am=9;map.G=7;mapelse=0"));

            // Any key order parses to the canonical name.
            Assert.That(Xas2Request.TryParse("xas:harmony.chords;part=to;mapelse=0;map.G=7;wrap=12;place=centre;map.Am=9;curve=linear;length=1 beat;attr=@label;op=glide",
                out Xas2Request reordered, out string reorderError), Is.True, reorderError);
            Assert.That(reordered.ToName(), Is.EqualTo(every.ToName()));
            Assert.That(Xas2Request.TryParse("xas:mix.spectrum;span=3;element=2", out Xas2Request span, out _), Is.True);
            Assert.That(span.ToName(), Is.EqualTo("xas:mix.spectrum;element=2;span=3"));

            // Labels that need escaping survive.
            Xas2Request escaped = Xas2Request.NewGlide("harmony.key", Xas2Request.LabelAttribute);
            escaped.LabelMap = new[] { new KeyValuePair<string, float>("C# minor", 1), new KeyValuePair<string, float>("a=b;c", 2) };
            Assert.That(Xas2Request.TryParse(escaped.ToName(), out Xas2Request back, out _), Is.True);
            Assert.That(back.LabelMap, Is.EquivalentTo(escaped.LabelMap));
        }

        [TestCase("xas:structure.sections;op=glide", "needs 'attr'")]
        [TestCase("xas:structure.sections;op=current;attr=cluster;map.A=1", "need attr=@label")]
        [TestCase("xas:structure.sections;op=glide;attr=intensity;mapelse=2", "need attr=@label")]
        [TestCase("xas:structure.sections;op=since;map.A=1", "does not apply to op 'since'")]
        [TestCase("xas:mix.spectrum;span=3;mode=circle", "span cannot be used with mode=circle")]
        [TestCase("xas:mix.spectrum;span=1", "span must be 2 or more")]
        [TestCase("xas:mix.loudness;op=window;span=2", "does not apply to op 'window'")]
        [TestCase("xas:structure.sections;op=glide;attr=intensity;wrap=0", "cannot read '0' for 'wrap'")]
        [TestCase("xas:structure.sections;op=glide;attr=intensity;place=middle", "cannot read 'middle' for 'place'")]
        [TestCase("xas:structure.sections;op=glide;attr=intensity;part=all", "cannot read 'all' for 'part'")]
        [TestCase("xas:structure.sections;op=current;attr=@label;map.A=x", "cannot read 'x' for 'map.A'")]
        public void MalformedNames_AreReported(string name, string expected)
        {
            Assert.That(Xas2Request.TryParse(name, out Xas2Request request, out string error), Is.False);
            Assert.That(request, Is.Null);
            Assert.That(error, Does.Contain(expected));
        }

        [Test]
        public void FilterText_ReadsLabelMaps()
        {
            string error = null;
            Assert.That(Xas2FilterText.TryLabelMap("intro=0, main=1, C# minor=3, *=-2, main=5", out KeyValuePair<string, float>[] map,
                out float otherwise, ref error), Is.True, error);
            Assert.That(otherwise, Is.EqualTo(-2f));
            Assert.That(map, Is.EquivalentTo(new[]
            {
                new KeyValuePair<string, float>("intro", 0), new KeyValuePair<string, float>("C# minor", 3),
                new KeyValuePair<string, float>("main", 5)
            }));
            Assert.That(Xas2FilterText.TryLabelMap("intro", out _, out _, ref error), Is.False);
            Assert.That(error, Does.Contain("is not 'label=number'"));
            Assert.That(Xas2FilterText.TryLabelMap("", out map, out otherwise, ref error), Is.True);
            Assert.That(map, Is.Empty);
            Assert.That(otherwise, Is.EqualTo(-1f));
        }

        // ---- glide ------------------------------------------------------------------

        private static double FlooredMod(double x, double w) => x - w * Math.Floor(x / w);

        /// <summary>The glide by its definition (Phase 9 §4.1), by brute force over the records.</summary>
        private static double[] Reference(Xas2EventView view, int low, int high, Func<int, double> value, Xas2Duration length,
            Xas2Curve curve, Xas2GlidePlacement place, double wrap, double t)
        {
            int n = high - low;
            if (n <= 0)
                return new double[4];
            double B(int i) => view.Start(low + i);
            int held = 0;
            for (int i = 0; i < n; i++)
                if (B(i) <= t)
                    held = i;
            double from = value(low + held), to = from, mix = 0;
            Xas2Component position = length.IsMusical ? File.GetPosition(length.Unit) : null;
            for (int i = 1; i < n; i++)
            {
                double b = B(i);
                Xas2Direction direction = place == Xas2GlidePlacement.After ? Xas2Direction.Forward
                    : place == Xas2GlidePlacement.Centre ? Xas2Direction.Centre : Xas2Direction.Back;
                double l = position != null ? Xas2Ops.Span(position, b, length.Amount, direction) : length.Amount;
                double g, e;
                if (place == Xas2GlidePlacement.Before)
                {
                    g = Math.Max(b - l, B(i - 1));
                    e = b;
                }
                else if (place == Xas2GlidePlacement.After)
                {
                    g = b;
                    e = i + 1 < n ? Math.Min(b + l, B(i + 1)) : b + l;
                }
                else
                {
                    g = Math.Max(b - l / 2, (B(i - 1) + b) / 2);
                    e = i + 1 < n ? Math.Min(b + l / 2, (b + B(i + 1)) / 2) : b + l / 2;
                }
                if (e > g && t >= g && t < e)
                {
                    from = value(low + i - 1);
                    to = value(low + i);
                    mix = Xas2Ops.Rise((t - g) / (e - g), curve);
                }
            }
            double result;
            if (wrap > 0)
            {
                double d = FlooredMod(to - from + wrap / 2, wrap) - wrap / 2;
                result = FlooredMod(from + d * mix, wrap);
            }
            else
            {
                result = from + (to - from) * mix;
            }
            return new[] { result, from, to, mix };
        }

        private static readonly string[] Parts = { "value", "from", "to", "mix" };

        private static void CheckAgainstReference(string stream, string attribute, string lengthText, Xas2Curve curve,
            Xas2GlidePlacement place, double wrap, Xas2ClipRange? clip = null)
        {
            Xas2EventView view = View(stream);
            int index = view.Events.Info.AttributeIndex(attribute);
            Assert.That(index, Is.GreaterThanOrEqualTo(0), attribute);
            Xas2Duration length = Xas2Duration.Parse(lengthText);
            Xas2ClipRange range = clip ?? Xas2ClipRange.Whole(File);
            int low = view.IsSegments ? view.FirstPossiblyActive(range.Start) : view.CountBefore(range.Start);
            int high = Math.Max(low, view.IsSegments ? view.CountBefore(range.End) : view.CountAtOrBefore(range.End));
            var samplers = new Xas2Sampler[4];
            for (int part = 0; part < 4; part++)
            {
                Xas2Request request = Xas2Request.NewGlide(stream, attribute);
                request.Length = length;
                request.Curve = curve;
                request.Placement = place;
                request.Wrap = wrap;
                request.Part = (Xas2GlidePart)part;
                samplers[part] = Bind(request.ToName(), range);
            }
            double scaledAmount = length.IsMusical ? length.Amount : length.Amount * range.Speed;
            var scaled = new Xas2Duration(scaledAmount, length.Unit);
            int inside = 0;
            for (double t = range.Start - 0.5; t < range.End + 0.5; t += 0.0173)
            {
                double[] expected = Reference(view, low, high, i => view.Attribute(i, index), scaled, curve, place, wrap, t);
                if (expected[3] > 0 && expected[3] < 1)
                    inside++;
                for (int part = 0; part < 4; part++)
                {
                    float actual = Eval(samplers[part], t);
                    Assert.That(actual, Is.EqualTo(expected[part]).Within(1e-4),
                        $"{stream} {attribute} {lengthText} {place} wrap {wrap}: {Parts[part]} at {t:0.0000}");
                }
            }
            Assert.That(inside, Is.GreaterThan(5), "some times fall inside a glide");
        }

        [Test]
        public void Glide_EqualsItsDefinition_ForEveryPlacement()
        {
            foreach (Xas2GlidePlacement place in (Xas2GlidePlacement[])Enum.GetValues(typeof(Xas2GlidePlacement)))
            {
                CheckAgainstReference("structure.sections", "intensity", "1 s", Xas2Curve.EaseInOut, place, 0);
                CheckAgainstReference("harmony.chords", "root", "0.5 beat", Xas2Curve.Linear, place, 0);
            }
        }

        [Test]
        public void Glide_ClampsALengthLongerThanTheGap()
        {
            // Chords change every bar or so: 8 bars is far longer than any gap, so every glide is clamped.
            foreach (Xas2GlidePlacement place in (Xas2GlidePlacement[])Enum.GetValues(typeof(Xas2GlidePlacement)))
                CheckAgainstReference("harmony.chords", "root", "8 bars", Xas2Curve.EaseIn, place, 0);

            Xas2EventView chords = View("harmony.chords");
            var glide = new Xas2Glide(File, chords, 0, chords.Count, new float[chords.Count], new Xas2Duration(8, Xas2Unit.Bar),
                Xas2Curve.Linear, Xas2GlidePlacement.Before, 0);
            for (int i = 1; i < chords.Count; i++)
            {
                if (double.IsNaN(glide.GlideStart(i)))
                    continue;
                Assert.That(glide.GlideStart(i), Is.EqualTo(chords.Start(i - 1)), $"glide {i} starts at the previous record");
                if (i + 1 < chords.Count)
                    Assert.That(glide.GlideEnd(i), Is.LessThanOrEqualTo(glide.GlideStart(i + 1)), "glides never overlap");
            }
        }

        [Test]
        public void Glide_MeasuresAMusicalLengthAtEachBoundary_AcrossTheMetreChange()
        {
            CheckAgainstReference("harmony.chords", "root", "1 bar", Xas2Curve.EaseInOut, Xas2GlidePlacement.Before, 0);
            // The fixture changes from 4/4 to 3/4: one bar is not the same number of seconds everywhere.
            Xas2EventView chords = View("harmony.chords");
            var glide = new Xas2Glide(File, chords, 0, chords.Count, new float[chords.Count], new Xas2Duration(1, Xas2Unit.Bar),
                Xas2Curve.Linear, Xas2GlidePlacement.After, 0);
            var lengths = new HashSet<double>();
            for (int i = 1; i < chords.Count - 1; i++)
                if (!double.IsNaN(glide.GlideStart(i)))
                    lengths.Add(Math.Round(glide.GlideEnd(i) - glide.GlideStart(i), 3));
            Assert.That(lengths.Count, Is.GreaterThan(1), "bars of different lengths: " + string.Join(", ", lengths));
        }

        [Test]
        public void Glide_GoesTheShortWayRoundWithAWrap()
        {
            CheckAgainstReference("harmony.chords", "root", "1 beat", Xas2Curve.Linear, Xas2GlidePlacement.Before, 12);
            CheckAgainstReference("harmony.chords", "root", "1 beat", Xas2Curve.Linear, Xas2GlidePlacement.Centre, 12);
            // Root 11 to 0: through 11.5, not back through 6.
            Assert.That(Xas2Glide.Mix(11, 0, 0.5, 12), Is.EqualTo(11.5).Within(1e-12));
            Assert.That(Xas2Glide.Mix(11, 0, 1, 12), Is.EqualTo(0).Within(1e-12));
            Assert.That(Xas2Glide.Mix(0, 11, 0.5, 12), Is.EqualTo(11.5).Within(1e-12));
            Assert.That(Xas2Glide.Mix(0.9, 0.1, 0.25, 1), Is.EqualTo(0.95).Within(1e-12));
            Assert.That(Xas2Glide.Mix(2, 5, 0.5, 0), Is.EqualTo(3.5).Within(1e-12));
        }

        [Test]
        public void Glide_HoldsBeforeTheFirstAndAfterTheLastRecord_AndAnEmptyViewIsZero()
        {
            Xas2EventView sections = View("structure.sections");
            int intensity = sections.Events.Info.AttributeIndex("intensity");
            Xas2Sampler value = Bind("xas:structure.sections;op=glide;attr=intensity;length=2bar");
            Assert.That(Eval(value, -5), Is.EqualTo(sections.Attribute(0, intensity)), "before the first: its value");
            Assert.That(Eval(value, File.Duration + 5), Is.EqualTo(sections.Attribute(sections.Count - 1, intensity)), "after the last");

            Xas2Sampler empty = Bind("xas:structure.sections;op=glide;attr=intensity",
                new Xas2ClipRange(File.Duration + 1, File.Duration + 2, 1));
            foreach (double t in new[] { 0.0, 10.0, 40.0 })
                Assert.That(Eval(empty, t), Is.Zero);
            var nothing = new Xas2Glide(File, sections, 0, 0, Array.Empty<float>(), new Xas2Duration(1), Xas2Curve.Linear,
                Xas2GlidePlacement.Before, 0);
            nothing.Evaluate(3, out double from, out double to, out double mix);
            Assert.That(from + to + mix, Is.Zero);
        }

        [Test]
        public void Glide_SeesOnlyThePartOfTheFileAClipPlays_AtItsSpeed()
        {
            var clip = new Xas2ClipRange(9.0, 30.0, 1.5);
            foreach (Xas2GlidePlacement place in (Xas2GlidePlacement[])Enum.GetValues(typeof(Xas2GlidePlacement)))
            {
                CheckAgainstReference("structure.sections", "intensity", "1 s", Xas2Curve.EaseInOut, place, 0, clip);
                CheckAgainstReference("harmony.chords", "root", "1 beat", Xas2Curve.EaseInOut, place, 12, clip);
            }
        }

        [Test]
        public void Glide_IsContinuous()
        {
            foreach (Xas2GlidePlacement place in (Xas2GlidePlacement[])Enum.GetValues(typeof(Xas2GlidePlacement)))
            {
                Xas2EventView sections = View("structure.sections");
                int intensity = sections.Events.Info.AttributeIndex("intensity");
                var values = new float[sections.Count];
                for (int i = 0; i < values.Length; i++)
                    values[i] = sections.Attribute(i, intensity);
                var glide = new Xas2Glide(File, sections, 0, sections.Count, values, new Xas2Duration(1, Xas2Unit.Bar),
                    Xas2Curve.EaseInOut, place, 0);
                // The steepest step a glide allows: ease in-out has slope 1.5 at its middle.
                double steepest = 0;
                for (int i = 1; i < sections.Count; i++)
                    if (!double.IsNaN(glide.GlideStart(i)))
                        steepest = Math.Max(steepest,
                            1.5 * Math.Abs(values[i] - values[i - 1]) / (glide.GlideEnd(i) - glide.GlideStart(i)));
                const double step = 0.001;
                double previous = glide.Value(0);
                for (double t = step; t < File.Duration; t += step)
                {
                    double value = glide.Value(t);
                    Assert.That(Math.Abs(value - previous), Is.LessThanOrEqualTo(steepest * step + 1e-6),
                        $"{place}: a jump at {t:0.000}");
                    previous = value;
                }
            }
        }

        // ---- span -------------------------------------------------------------------

        [Test]
        public void Span_IsTheMeanOfConsecutiveElements()
        {
            Xas2Component spectrum = File.GetComponent("mix.spectrum");
            Xas2Sampler three = Bind("xas:mix.spectrum;element=2;span=3");
            Xas2Sampler normalised = Bind("xas:mix.spectrum;element=4;span=4;mode=normalised");
            for (double t = 0.3; t < File.Duration; t += 1.7)
            {
                double mean = (spectrum.Sample(t, 2) + spectrum.Sample(t, 3) + spectrum.Sample(t, 4)) / 3;
                Assert.That(Eval(three, t), Is.EqualTo(mean).Within(1e-5), $"at {t}");
                double last = (spectrum.Sample(t, 4) + spectrum.Sample(t, 5) + spectrum.Sample(t, 6) + spectrum.Sample(t, 7)) / 4;
                Assert.That(Eval(normalised, t), Is.EqualTo(spectrum.Normalise(last)).Within(1e-5), $"at {t}");
            }

            Assert.That(Xas2Request.TryParse("xas:mix.spectrum;element=6;span=3", out Xas2Request past, out _), Is.True);
            Assert.That(Xas2Sampler.Create(past, ControlValueType.Float, File, Xas2ClipRange.Whole(File), out string problem), Is.Null);
            Assert.That(problem, Does.Contain("'mix.spectrum' has 8 elements; elements 8 to 8 do not exist"));
            Assert.That(Xas2Request.TryParse("xas:mix.spectrum;element=2;span=2", out Xas2Request wide, out _), Is.True);
            Assert.That(Xas2Sampler.Create(wide, ControlValueType.Vector2, File, Xas2ClipRange.Whole(File), out problem), Is.Null);
            Assert.That(problem, Does.Contain("is a Float"));
        }

        // ---- label maps -------------------------------------------------------------

        [Test]
        public void LabelMap_GivesEachLabelItsNumber_InEveryOperation()
        {
            Xas2EventView sections = View("structure.sections");
            string[] labels = sections.Events.Info.Labels;
            Assert.That(labels, Does.Contain("A").And.Contain("B"));
            // A and B mapped, C not (so mapelse), and a label the file does not have.
            const string map = "map.A=10;map.B=20;map.Z=99;mapelse=5";
            float Mapped(int position)
            {
                string label = labels[sections.Label(position)];
                return label == "A" ? 10f : label == "B" ? 20f : 5f;
            }

            Xas2Sampler current = Bind("xas:structure.sections;op=current;attr=@label;" + map);
            Xas2Sampler next = Bind("xas:structure.sections;op=next;attr=@label;" + map);
            Xas2Sampler previous = Bind("xas:structure.sections;op=previous;attr=@label;" + map);
            Xas2Sampler active = Bind("xas:structure.sections;op=active;attr=@label;" + map);
            Xas2Sampler glide = Bind("xas:structure.sections;op=glide;attr=@label;length=1s;part=to;" + map);
            Assert.That(Xas2Request.TryParse("xas:structure.sections;op=trigger;attr=@label;" + map, out Xas2Request trigger, out _),
                Is.True);
            Xas2Sampler triggers = Xas2Sampler.Create(trigger, ControlValueType.Float, File, Xas2ClipRange.Whole(File), out _);

            bool sawElse = false;
            for (int i = 0; i < sections.Count; i++)
            {
                double inside = (sections.Start(i) + sections.End(i)) / 2;
                Assert.That(Eval(current, inside), Is.EqualTo(Mapped(i)), $"current, section {i}");
                Assert.That(Eval(active, inside), Is.EqualTo(Mapped(i)), $"active, section {i}");
                Assert.That(Eval(previous, inside), Is.EqualTo(Mapped(i)), $"previous, section {i}");
                Assert.That(Eval(glide, inside), Is.EqualTo(Mapped(i)), $"glide, section {i}");
                if (i + 1 < sections.Count)
                    Assert.That(Eval(next, inside), Is.EqualTo(Mapped(i + 1)), $"next, section {i}");
                sawElse |= Mapped(i) == 5f;
            }
            Assert.That(sawElse, Is.True, "an unmapped label gives mapelse");

            // Trigger payloads are mapped too: play the file through a track and collect them.
            Assert.That(triggers.FireTimes.Length, Is.EqualTo(sections.Count));
            using var rig = new Xas2Rig(RigInput.Event(trigger.ToName()));
            rig.AddClip();
            rig.Build();
            var payloads = new List<float>();
            rig.Step(0);
            for (int index = 0; index < rig.EventCount(0); index++)
                payloads.Add(rig.EventPayload(0, index, out _));
            for (double t = 1.0 / 30; t < File.Duration; t += 1.0 / 30)
            {
                rig.Step(t);
                for (int index = 0; index < rig.EventCount(0); index++)
                    payloads.Add(rig.EventPayload(0, index, out _));
            }
            var expected = new List<float>();
            for (int i = 0; i < sections.Count; i++)
                if (sections.Start(i) < File.Duration)
                    expected.Add(Mapped(i));
            Assert.That(payloads, Is.EqualTo(expected), "one mapped payload per section start");
        }

        [Test]
        public void LabelMap_WithoutAnEntryForAnyLabel_GivesMinusOne()
        {
            Xas2Sampler current = Bind("xas:structure.sections;op=current;attr=@label;map.Nothing=3");
            Xas2EventView sections = View("structure.sections");
            Assert.That(Eval(current, (sections.Start(0) + sections.End(0)) / 2), Is.EqualTo(-1f));
        }

        // ---- §4.3: Previous Value on a segment stream -------------------------------

        /// <summary>
        /// Phase 9 §4.3 and §16 row 9: <c>previous</c> is the last record that
        /// starts at or before the time, so inside a segment it is the
        /// current segment, not the one before. The tooltip and the manual
        /// say so; the behaviour is unchanged.
        /// </summary>
        [Test]
        public void PreviousValue_InsideASegment_IsTheCurrentSegment()
        {
            Xas2EventView sections = View("structure.sections");
            int cluster = sections.Events.Info.AttributeIndex("cluster");
            Xas2Sampler previous = Bind("xas:structure.sections;op=previous;attr=cluster");
            Xas2Sampler current = Bind("xas:structure.sections;op=current;attr=cluster");
            bool differsFromTheOneBefore = false;
            for (int i = 1; i < sections.Count; i++)
            {
                double inside = (sections.Start(i) + sections.End(i)) / 2;
                Assert.That(Eval(previous, inside), Is.EqualTo(sections.Attribute(i, cluster)), $"section {i}");
                Assert.That(Eval(previous, inside), Is.EqualTo(Eval(current, inside)));
                differsFromTheOneBefore |= sections.Attribute(i, cluster) != sections.Attribute(i - 1, cluster);
            }
            Assert.That(differsFromTheOneBefore, Is.True, "the fixture can tell the two meanings apart");
        }
    }
}
