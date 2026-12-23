using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.Link.Graph.Tests
{
    /// <summary>
    /// <see cref="LinkFieldRanges"/> (plan of Phase 5, D4): a scene's own fields are given ranges, a
    /// map finds them without being told, and what was registered goes with the component.
    /// </summary>
    public sealed class LinkFieldRangesTests
    {
        private GameObject _root;
        private ControlChannelHub _hub;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("ranges rig");
            _hub = _root.AddComponent<ControlChannelHub>();
            _hub.Configure(ChannelClockMode.Manual, false,
                new ChannelDeclaration("a", ChannelSchemas.EmptyName, "rangeTest, other"),
                new ChannelDeclaration("twin", ChannelSchemas.EmptyName, "rangeTest, other"),
                new ChannelDeclaration("b", ChannelSchemas.EmptyName, "rangeLevel"),
                new ChannelDeclaration("p", ChannelSchemas.PointerName, "rangeHue"));
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_root);

        private LinkFieldRanges Add(params LinkFieldRanges.Row[] rows)
        {
            LinkFieldRanges r = _root.AddComponent<LinkFieldRanges>();
            r.Configure(rows);
            return r;
        }

        private static LinkRange? Of(string schema, string field) => LinkSchemaRanges.TryGet(schema, field, out LinkRange r) ? r : null;

        [Test]
        public void ARangeIsThereWhileTheComponentIsEnabled()
        {
            LinkFieldRanges r = Add(new LinkFieldRanges.Row("a", "rangeTest", -2f, 3f));
            Assert.That(r.Problems, Is.Empty);
            Assert.That(Of("empty+rangeTest+other", "rangeTest"), Is.EqualTo(new LinkRange(-2f, 3f)));
            Assert.That(Of("empty+rangeTest+other", "other"), Is.Null);
            r.enabled = false;
            Assert.That(Of("empty+rangeTest+other", "rangeTest"), Is.Null, "taken back");
            r.enabled = true;
            Assert.That(Of("empty+rangeTest+other", "rangeTest"), Is.Not.Null);
            r.Configure();
            Assert.That(Of("empty+rangeTest+other", "rangeTest"), Is.Null, "a row taken away");
        }

        [Test]
        public void AFieldAddedToAKnownSchemaLeavesItsRangesThere()
        {
            Assert.That(Of("pointer+rangeHue", "speed"), Is.EqualTo(new LinkRange(0f, 4f)));
            Add(new LinkFieldRanges.Row("p", "rangeHue", 0f, 360f), new LinkFieldRanges.Row("p", "speed", 0f, 9f));
            Assert.That(Of("pointer+rangeHue", "rangeHue"), Is.EqualTo(new LinkRange(0f, 360f)));
            Assert.That(Of("pointer+rangeHue", "speed"), Is.EqualTo(new LinkRange(0f, 9f)), "a scene's own comes first");
            Assert.That(Of("pointer", "speed"), Is.EqualTo(new LinkRange(0f, 4f)), "pointer itself is not touched");
        }

        [Test]
        public void TwoRangesForOneSchemaAreReportedAndTheFirstHolds()
        {
            LinkFieldRanges first = Add(new LinkFieldRanges.Row("a", "rangeTest", 0f, 2f));
            LinkFieldRanges second = Add(new LinkFieldRanges.Row("twin", "rangeTest", 0f, 5f));
            Assert.That(first.Problems, Is.Empty);
            Assert.That(second.Problems.Single(), Does.Contain("already has the range [0, 2]"));
            Assert.That(Of("empty+rangeTest+other", "rangeTest"), Is.EqualTo(new LinkRange(0f, 2f)));
            first.enabled = false;
            Assert.That(second.Problems, Is.Empty);
            Assert.That(Of("empty+rangeTest+other", "rangeTest"), Is.EqualTo(new LinkRange(0f, 5f)), "the other takes its place");
        }

        [Test]
        public void ARangeAScriptRegisteredIsNeitherReplacedNorTakenBack()
        {
            LinkSchemaRanges.Register("empty+rangeLevel", "rangeLevel", 0f, 7f);
            try
            {
                LinkFieldRanges r = Add(new LinkFieldRanges.Row("b", "rangeLevel", 0f, 1f));
                Assert.That(r.Problems.Single(), Does.Contain("a script registered"));
                r.enabled = false;
                Assert.That(Of("empty+rangeLevel", "rangeLevel"), Is.EqualTo(new LinkRange(0f, 7f)));
            }
            finally
            {
                LinkSchemaRanges.Unregister("empty+rangeLevel");
            }
        }

        [Test]
        public void WhatIsNotThereIsReported()
        {
            LinkFieldRanges r = Add(new LinkFieldRanges.Row("gone", "x"), new LinkFieldRanges.Row("a", "gone"),
                new LinkFieldRanges.Row("a", "rangeTest", 2f, 1f), new LinkFieldRanges.Row("", ""));
            Assert.That(r.Problems, Has.Count.EqualTo(4));
            Assert.That(r.Problems[0], Does.Contain("not declared by 'ranges rig'"));
            Assert.That(r.Problems[1], Does.Contain("has no field 'gone' (it has: rangeTest"));
        }

        [Test]
        public void AMapFindsTheRangeWithoutBeingTold()
        {
            GameObject child = new("map");
            child.SetActive(false);
            child.transform.SetParent(_root.transform, false);
            LinkGraphMap map = child.AddComponent<LinkGraphMap>();
            map.Configure("a", "b", null);
            map.SetGraph(LinkGraph.Parse(@"{ ""nodes"": [ { ""id"": ""source"", ""type"": ""source"" },
                { ""id"": ""n"", ""type"": ""remap"", ""options"": { ""out"": ""declared"" } }, { ""id"": ""destination"", ""type"": ""destination"" } ],
              ""wires"": [ { ""from"": ""source.rangeTest"", ""to"": ""n.value"" }, { ""from"": ""n.value"", ""to"": ""destination.rangeLevel"" } ] }"));
            child.SetActive(true);
            Assert.That(map.Problems, Is.Empty, "a warning stops nothing, and is not a problem");
            Assert.That(map.GraphErrors.Select(e => (e.Code, e.IsWarning)), Is.EqualTo(new[] { ("no-range", true), ("no-range", true) }), "in and out");

            LinkFieldRanges r = Add(new LinkFieldRanges.Row("a", "rangeTest", 0f, 10f), new LinkFieldRanges.Row("b", "rangeLevel", 0f, 2f));
            Assert.That(map.Problems, Is.Empty);
            Assert.That(map.GraphErrors, Is.Empty, "the ranges were declared");
            Assert.That(Level(map, 5f), Is.EqualTo(1f).Within(1e-5f), "half of one is half of the other");
            r.enabled = false;
            Assert.That(map.Problems, Is.Empty);
            Assert.That(map.GraphErrors, Has.Count.EqualTo(2));
        }

        private float Level(LinkGraphMap map, float x)
        {
            _hub.TryGetChannel("a", out ControlChannel a);
            _hub.TryGetChannel("b", out ControlChannel b);
            _hub.ManualTime = 1.0;
            ChannelWriter w = a.CreateWriter(this);
            StreamId id = w.Begin();
            w.Set(id, a.Schema.GetHandle("rangeTest"), x);
            _hub.StepManual(1.0);
            _hub.StepManual(1.02);
            foreach (int strand in b.ActiveStrands) return b.Values(strand)[0];
            return float.NaN;
        }
    }
}
