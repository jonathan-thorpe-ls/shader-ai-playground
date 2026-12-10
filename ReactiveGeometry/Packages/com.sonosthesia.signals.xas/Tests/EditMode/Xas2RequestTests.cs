using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Xas;

namespace Sonosthesia.Signals.Xas.Tests
{
    /// <summary>Request names: the text a node writes and a track reads.</summary>
    public sealed class Xas2RequestTests
    {
        private static IEnumerable<Xas2Request> Samples()
        {
            yield return new Xas2Request { Signal = "mix.loudness" };
            yield return new Xas2Request { Signal = "mix.loudness", Mode = Xas2ValueMode.Normalised };
            yield return new Xas2Request { Signal = "mix.spectrum", Element = 5, Mode = Xas2ValueMode.Normalised };
            yield return new Xas2Request { Signal = "bar.phase", Mode = Xas2ValueMode.Circle };
            yield return new Xas2Request { Signal = "director.tension", Offset = new Xas2Duration(2, Xas2Unit.Bar) };
            yield return new Xas2Request { Signal = "director.tension", Offset = new Xas2Duration(0.25), OffsetBack = true };
            yield return new Xas2Request
            {
                Signal = "mix.loudness", Op = Xas2RequestOp.Window, Width = new Xas2Duration(0.4),
                Alignment = Xas2Alignment.Centred, Shape = Xas2Shape.Gaussian
            };
            yield return new Xas2Request
            {
                Signal = "mix.loudness", Op = Xas2RequestOp.Window, Width = new Xas2Duration(2, Xas2Unit.Beat),
                Statistic = Xas2Statistic.Slope, Offset = new Xas2Duration(0.1), OffsetBack = true
            };
            yield return new Xas2Request { Signal = "drums.hits", Op = Xas2RequestOp.Trigger, Labels = new[] { "kick" } };
            yield return new Xas2Request
            {
                Signal = "drums.hits", Op = Xas2RequestOp.Trigger, Labels = new[] { "snare", "kick" },
                Attribute = "velocity", Lead = new Xas2Duration(0.05)
            };
            yield return new Xas2Request
            {
                Signal = "bass.notes", Op = Xas2RequestOp.Trigger, Edge = Xas2Edge.End,
                Lead = new Xas2Duration(0.25, Xas2Unit.Beat)
            };
            yield return new Xas2Request
            {
                Signal = "drums.hits", Op = Xas2RequestOp.Until, Labels = new[] { "kick" }, Unit = Xas2Unit.Beat
            };
            yield return new Xas2Request { Signal = "mix.onsets", Op = Xas2RequestOp.Since, Channels = new[] { "low" } };
            yield return new Xas2Request
            {
                Signal = "director.accents", Op = Xas2RequestOp.Count,
                Minimums = new[] { new KeyValuePair<string, float>("level", 4f) }
            };
            yield return new Xas2Request { Signal = "bass.notes", Op = Xas2RequestOp.Active, Attribute = "velocity" };
            yield return new Xas2Request { Signal = "structure.roles", Op = Xas2RequestOp.Active, Labels = new[] { "peak" } };
            yield return new Xas2Request { Signal = "structure.sections", Op = Xas2RequestOp.Progress };
            yield return new Xas2Request { Signal = "structure.sections", Op = Xas2RequestOp.Remaining, Unit = Xas2Unit.Bar };
            yield return new Xas2Request { Signal = "structure.sections", Op = Xas2RequestOp.Elapsed };
            yield return new Xas2Request { Signal = "structure.sections", Op = Xas2RequestOp.Current, Attribute = "cluster" };
            yield return new Xas2Request
            {
                Signal = "structure.sections", Op = Xas2RequestOp.Next, Attribute = Xas2Request.LabelAttribute
            };
            yield return new Xas2Request { Signal = "harmony.chords", Op = Xas2RequestOp.Previous, Attribute = "root" };
            yield return new Xas2Request { Signal = "structure.sections", Op = Xas2RequestOp.Index };
            yield return new Xas2Request
            {
                Signal = "drums.hits", Op = Xas2RequestOp.Envelope, Labels = new[] { "kick" },
                Attack = new Xas2Duration(0.04), Lead = new Xas2Duration(0.04), Decay = new Xas2Duration(0.5, Xas2Unit.Beat),
                Fall = Xas2Curve.EaseOut, Scale = "velocity"
            };
            yield return new Xas2Request
            {
                Signal = "drums.hits", Op = Xas2RequestOp.Envelope, Attack = new Xas2Duration(0.25, Xas2Unit.Beat),
                LeadIsAttack = true, Hold = new Xas2Duration(0.03), Rise = Xas2Curve.Exponential,
                Scale = "velocity", ScaleLow = 0.2, ScaleHigh = 0.9, Combine = Xas2Combine.Sum
            };
            yield return new Xas2Request
            {
                Signal = "structure.drops", Op = Xas2RequestOp.Approach, Length = new Xas2Duration(4, Xas2Unit.Bar),
                Curve = Xas2Curve.EaseIn, Release = new Xas2Duration(1, Xas2Unit.Beat), ReleaseCurve = Xas2Curve.EaseOut
            };
            yield return new Xas2Request { Signal = "bar.bars", Op = Xas2RequestOp.Approach, ReleaseCurve = Xas2Curve.Linear };
            yield return new Xas2Request
            {
                Signal = "mix.onsets", Op = Xas2RequestOp.Rate, Channels = new[] { "full" },
                Width = new Xas2Duration(1, Xas2Unit.Bar), Alignment = Xas2Alignment.Centred
            };
            yield return new Xas2Request { Signal = "metre.tempo", Op = Xas2RequestOp.Metadata };
            yield return new Xas2Request { Namespace = "vocal", Signal = "mix.loudness" };
            yield return new Xas2Request { Signal = "odd;name=x|y%", Op = Xas2RequestOp.Trigger, Labels = new[] { "a|b", "c;d" } };
        }

        [Test]
        public void Names_RoundTrip()
        {
            int count = 0;
            var seen = new HashSet<string>();
            foreach (Xas2Request request in Samples())
            {
                string name = request.ToName();
                Assert.That(Xas2Request.TryParse(name, out Xas2Request parsed, out string error), Is.True, $"{name}: {error}");
                Assert.That(parsed.ToName(), Is.EqualTo(name));
                Assert.That(parsed.Op, Is.EqualTo(request.Op), name);
                Assert.That(parsed.Signal, Is.EqualTo(request.Signal), name);
                Assert.That(parsed.Namespace, Is.EqualTo(request.Namespace), name);
                Assert.That(parsed.Kind, Is.EqualTo(request.Kind), name);
                Assert.That(seen.Add(name), Is.True, $"'{name}' is produced by two different requests");
                count++;
            }
            Assert.That(count, Is.GreaterThanOrEqualTo(30));
        }

        [Test]
        public void Names_AreCanonical()
        {
            Assert.That(new Xas2Request { Signal = "mix.loudness" }.ToName(), Is.EqualTo("xas:mix.loudness"),
                "defaults are left out");
            Assert.That(new Xas2Request { Signal = "mix.loudness", Mode = Xas2ValueMode.Normalised }.ToName(),
                Is.EqualTo("xas:mix.loudness;mode=normalised"));
            Assert.That(new Xas2Request
                {
                    Signal = "drums.hits", Op = Xas2RequestOp.Until, Labels = new[] { "kick" }, Unit = Xas2Unit.Beat
                }.ToName(),
                Is.EqualTo("xas:drums.hits;label=kick;op=until;unit=beat"));
            Assert.That(new Xas2Request
                {
                    Signal = "drums.hits", Op = Xas2RequestOp.Envelope, Labels = new[] { "kick" },
                    Attack = new Xas2Duration(0.04), Lead = new Xas2Duration(0.04),
                    Decay = new Xas2Duration(0.5, Xas2Unit.Beat), Scale = "velocity"
                }.ToName(),
                Is.EqualTo("xas:drums.hits;label=kick;op=envelope;attack=0.04s;decay=0.5beat;lead=0.04s;scale=velocity"));

            // Identical settings give identical names, whatever the order they were entered in.
            var a = new Xas2Request { Signal = "drums.hits", Op = Xas2RequestOp.Count, Labels = new[] { "snare", "kick" } };
            var b = new Xas2Request { Signal = "drums.hits", Op = Xas2RequestOp.Count, Labels = new[] { "kick", "snare" } };
            Assert.That(a.ToName(), Is.EqualTo(b.ToName()));

            // Any key order and any spelling of a duration parses to the canonical name.
            Assert.That(Xas2Request.TryParse("xas:drums.hits;unit=beats;op=until;label=kick", out Xas2Request parsed, out _),
                Is.True);
            Assert.That(parsed.ToName(), Is.EqualTo("xas:drums.hits;label=kick;op=until;unit=beat"));
            Assert.That(Xas2Request.TryParse("xas:drums.hits;op=envelope;decay=1/2 beat;attack=40 ms", out parsed, out _),
                Is.True);
            Assert.That(parsed.Decay, Is.EqualTo(new Xas2Duration(0.5, Xas2Unit.Beat)));
            Assert.That(parsed.Attack.Amount, Is.EqualTo(0.04).Within(1e-12));

            // Different settings give different names: two responses to one stream.
            var fast = new Xas2Request { Signal = "drums.hits", Op = Xas2RequestOp.Envelope, Decay = new Xas2Duration(0.1) };
            var slow = new Xas2Request { Signal = "drums.hits", Op = Xas2RequestOp.Envelope, Decay = new Xas2Duration(0.6) };
            Assert.That(fast.ToName(), Is.Not.EqualTo(slow.ToName()));
        }

        [Test]
        public void Names_EscapeReservedCharacters()
        {
            var request = new Xas2Request
            {
                Signal = "odd;name=x|y%", Op = Xas2RequestOp.Trigger, Labels = new[] { "a|b", "c;d" }
            };
            string name = request.ToName();
            Assert.That(name, Is.EqualTo("xas:odd%3Bname%3Dx%7Cy%25;label=a%7Cb|c%3Bd;op=trigger"));
            Assert.That(Xas2Request.TryParse(name, out Xas2Request parsed, out _), Is.True);
            Assert.That(parsed.Signal, Is.EqualTo("odd;name=x|y%"));
            Assert.That(parsed.Labels, Is.EqualTo(new[] { "a|b", "c;d" }));

            Assert.That(ControlRequestName.TryParse("ns:a.b;k=v;list=x|y", out ControlRequestName core, out _), Is.True);
            Assert.That(core.Namespace, Is.EqualTo("ns"));
            Assert.That(core.Signal, Is.EqualTo("a.b"));
            Assert.That(core.Get("k"), Is.EqualTo("v"));
            Assert.That(core.GetList("list"), Is.EqualTo(new[] { "x", "y" }));
            Assert.That(core.ToString(), Is.EqualTo("ns:a.b;k=v;list=x|y"));
            Assert.That(ControlRequestName.IsIn("xas:mix.loudness", "xas"), Is.True);
            Assert.That(ControlRequestName.IsIn("xasx:mix.loudness", "xas"), Is.False);
            Assert.That(ControlRequestName.IsIn("xas", "xas"), Is.False);
        }

        [TestCase("mix.loudness", "no namespace")]
        [TestCase("xas:", "names no signal")]
        [TestCase("xas:drums.hits;op=explode", "unknown op 'explode'")]
        [TestCase("xas:drums.hits;op=until;unit=furlong", "cannot read 'furlong' for 'unit'")]
        [TestCase("xas:drums.hits;op=envelope;decay=soon", "cannot read 'soon' for 'decay'")]
        [TestCase("xas:drums.hits;op=until;width=1s", "'width' does not apply to op 'until'")]
        [TestCase("xas:mix.loudness;label=kick", "'label' does not apply to op 'value'")]
        [TestCase("xas:drums.hits;op=previous", "needs 'attr'")]
        [TestCase("xas:drums.hits;op=until;unit", "is not '<key>=<value>'")]
        [TestCase("xas:drums.hits;op=until;unit=beat;unit=bar", "given twice")]
        [TestCase("xas:mix.loudness;op=window;offset=1beat", "cannot read '1beat' for 'offset'")]
        [TestCase("xas:mix.loudness;element=-1", "cannot read '-1' for 'element'")]
        public void MalformedNames_AreReportedNotThrown(string name, string expected)
        {
            Assert.That(Xas2Request.TryParse(name, out Xas2Request request, out string error), Is.False);
            Assert.That(request, Is.Null);
            Assert.That(error, Does.Contain(expected));
        }

        [Test]
        public void RequestSet_ClaimsItsNamespaceOnly()
        {
            var set = new Xas2RequestSet();
            Assert.That(set.TryAdd(Input("xas:mix.loudness"), out string problem), Is.True);
            Assert.That(problem, Is.Null);
            Assert.That(set.TryAdd(Input("xas:drums.hits;label=kick;op=trigger", ControlSignalKind.Event), out _), Is.True);
            Assert.That(set.TryAdd(Input("speed"), out problem), Is.False);
            Assert.That(problem, Is.Null, "not a request: no problem");
            Assert.That(set.TryAdd(Input("vocal:mix.loudness"), out problem), Is.False);
            Assert.That(problem, Is.Null, "another track's namespace: no problem");
            Assert.That(set.TryAdd(Input("xas:drums.hits;op=explode"), out problem), Is.False);
            Assert.That(problem, Does.Contain("unknown op"));
            Assert.That(set.TryAdd(Input("xas:drums.hits;op=trigger"), out problem), Is.False);
            Assert.That(problem, Does.Contain("is an event request, but the graph input is Continuous"));
            Assert.That(set.TryAdd(Input("xas:drums.hits;op=since", ControlSignalKind.Event), out problem), Is.False);
            Assert.That(problem, Does.Contain("is a continuous request, but the graph input is Event"));

            Assert.That(set.Count, Is.EqualTo(2));
            Assert.That(set.EventCount, Is.EqualTo(1));
            Assert.That(set.Schema.Length, Is.EqualTo(2));
            Assert.That(set.Schema[0].Name, Is.EqualTo("xas:mix.loudness"), "entries carry the names of the inputs they answer");
            Assert.That(set.Schema[1].Kind, Is.EqualTo(ControlSignalKind.Event));
        }

        private static ControlGraphInput Input(string name, ControlSignalKind kind = ControlSignalKind.Continuous,
            int valueType = ControlValueType.Float) => new()
        {
            Name = name,
            Id = ControlSignalId.FromString(name).Value,
            Kind = kind,
            ValueType = valueType
        };
    }
}
