using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Sonosthesia.Json.Tests
{
    public sealed class JsonTextTests
    {
        private const string Document = @"{""b"":1.5,""a"":[1,-2e3,true,false,null],""text"":""\""q\"" \\ \u00e9\n"",""none"":{},""empty"":[]}";

        [Test]
        public void ADocumentIsWrittenAsItWasRead()
        {
            var o = (JsonObject)JsonText.Parse(Document);
            Assert.That(o.Keys, Is.EqualTo(new[] { "b", "a", "text", "none", "empty" }), "members keep their order");
            Assert.That(o["b"], Is.EqualTo(1.5));
            Assert.That(o["a"], Is.EqualTo(new List<object> { 1.0, -2000.0, true, false, null }));
            Assert.That(o["text"], Is.EqualTo("\"q\" \\ \u00e9\n"));
            Assert.That(o["missing"], Is.Null);
            Assert.That(o.Select(m => m.Key), Is.EqualTo(o.Keys));
            foreach (JsonStyle style in Enum.GetValues(typeof(JsonStyle)))
                Assert.That(JsonText.Same(JsonText.Parse(JsonText.Write(o, style)), o), Is.True, style.ToString());
        }

        [Test]
        public void TheStylesLayTheTextOut()
        {
            object v = JsonText.Parse(@"{""a"":[1,2],""b"":{}}");
            Assert.That(JsonText.Write(v), Is.EqualTo(@"{""a"":[1,2],""b"":{}}"));
            Assert.That(JsonText.Write(v, JsonStyle.Spaced), Is.EqualTo(@"{""a"": [1, 2], ""b"": {}}"));
            Assert.That(JsonText.Write(v, JsonStyle.Indented), Is.EqualTo("{\n  \"a\": [\n    1,\n    2\n  ],\n  \"b\": {}\n}"));
        }

        [TestCase("")]
        [TestCase("{")]
        [TestCase("[1,")]
        [TestCase("{\"a\"}")]
        [TestCase("{\"a\":1 \"b\":2}")]
        [TestCase("\"no end")]
        [TestCase("\"\\x\"")]
        [TestCase("\"\\u12\"")]
        [TestCase("\"\\u 12z\"")]
        [TestCase("tru")]
        [TestCase("1.2.3")]
        [TestCase("1 2")]
        [TestCase("NaN")]
        [TestCase("-Infinity")]
        public void AWrongTextIsAProblemThatSaysWhat(string text)
        {
            Assert.That(JsonText.TryParse(text, out object value, out string problem), Is.False);
            Assert.That(value, Is.Null);
            Assert.That(problem, Does.StartWith("JSON: "));
            Assert.Throws<FormatException>(() => JsonText.Parse(text));
        }

        [Test]
        public void NoTextIsAProblemToo()
        {
            Assert.That(JsonText.TryParse(null, out _, out string problem), Is.False);
            Assert.That(problem, Does.Contain("no text"));
            Assert.Throws<ArgumentNullException>(() => JsonText.Parse(null));
        }

        [Test]
        public void NumbersThatAreNotFiniteAreReadWhenAskedFor()
        {
            var a = (List<object>)JsonText.Parse("[NaN, Infinity, -Infinity, -1]", true);
            Assert.That(a, Is.EqualTo(new List<object> { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1.0 }));
            Assert.That(JsonText.Write(a), Is.EqualTo("[null,null,null,-1]"), "JSON has no way to write them");
        }

        [Test]
        public void TheLastOfTwoMembersWithOneNameCounts() =>
            Assert.That(((JsonObject)JsonText.Parse(@"{""a"":1,""b"":2,""a"":3}"))["a"], Is.EqualTo(3.0));

        [TestCase("[", "]")]
        [TestCase("{\"a\":", "}")]
        public void ATextNestedTooDeepIsAProblemNotACrash(string open, string close)
        {
            string Nested(int depth) => string.Concat(Enumerable.Repeat(open, depth)) + "1" + string.Concat(Enumerable.Repeat(close, depth));
            Assert.That(JsonText.TryParse(Nested(JsonText.MaximumDepth), out _, out string problem), Is.True, problem);
            Assert.That(JsonText.TryParse(Nested(JsonText.MaximumDepth + 1), out _, out problem), Is.False);
            Assert.That(problem, Does.Contain("deeper"));
            Assert.That(JsonText.TryParse(string.Concat(Enumerable.Repeat(open, 200000)), out _, out _), Is.False);
        }

        [Test]
        public void ACloneIsItsOwn()
        {
            var o = (JsonObject)JsonText.Parse(@"{""a"":{""b"":[1]}}");
            JsonObject copy = o.Clone();
            ((List<object>)((JsonObject)copy["a"])["b"]).Add(2.0);
            copy.Remove("a");
            Assert.That(copy.Has("a"), Is.False);
            Assert.That(JsonText.Write(o), Is.EqualTo(@"{""a"":{""b"":[1]}}"));
        }

        [Test]
        public void AFloatIsWrittenAsItsShortestDecimal()
        {
            Assert.That(JsonText.Write(0.05f), Is.EqualTo("0.05"));
            Assert.That(JsonText.Write(JsonText.Decimal(0.05f)), Is.EqualTo("0.05"));
            Assert.That(JsonText.Write(3.0), Is.EqualTo("3"));
            Assert.Throws<ArgumentException>(() => JsonText.Write(DateTime.Now));
        }
    }
}
