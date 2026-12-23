using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Sonosthesia.Link.Graph.Tests
{
    /// <summary>
    /// The catalogue this assembly holds is the specification's (Phase 4 rule 3: one list of
    /// nodes), the engine works out every node of it, the ranges are the hub's, and the
    /// templates of the hub read and check.
    /// </summary>
    public sealed class LinkGraphCatalogueTests
    {
        [Test]
        public void TheCopyOfTheCatalogueIsTheSpecifications()
        {
            string file = File.ReadAllText(LinkGraphTestFiles.Catalogue).Replace("\r\n", "\n");
            Assert.That(LinkGraphCatalogueText.Text, Is.EqualTo(file),
                "The catalogue changed: run python3 Tools~/write_catalogue.py in com.sonosthesia.link.graph.");
        }

        [Test]
        public void TheCatalogueReadsWithItsTypesAndNodes()
        {
            LinkGraphCatalogue c = LinkGraphCatalogue.Default;
            Assert.That(c.Types.Select(t => t.Name), Is.EquivalentTo(new[] { "float", "vector2", "vector3", "colour", "quaternion", "id" }));
            Assert.That(c.Nodes.Count, Is.EqualTo(36));
            Assert.That(c.Node("source").Schema, Is.EqualTo("from"));
            Assert.That(c.Node("destination").Schema, Is.EqualTo("to"));
            Assert.That(c.Node("stream").TimeOutputs, Is.EqualTo(new[] { "age", "release" }));
            Assert.That(c.Node("envelope").Holds, Is.True);
            Assert.That(c.Node("smooth").Time, Is.True);
            Assert.That(c.Type("quaternion").Default, Is.EqualTo(new[] { 0f, 0f, 0f, 1f }));
        }

        /// <summary>A schema with a changing field of every type, and one of each of the other modes.</summary>
        private static LinkGraphSchema EveryType() => new("every", new[]
        {
            ("f", LinkGraphType.Float, LinkGraphMode.Changing),
            ("v2", LinkGraphType.Vector2, LinkGraphMode.Changing),
            ("v3", LinkGraphType.Vector3, LinkGraphMode.Changing),
            ("q", LinkGraphType.Quaternion, LinkGraphMode.Changing),
            ("c", LinkGraphType.Colour, LinkGraphMode.Changing),
            ("id", LinkGraphType.Id, LinkGraphMode.Changing),
            ("fixed", LinkGraphType.Float, LinkGraphMode.Fixed),
            ("last", LinkGraphType.Float, LinkGraphMode.Final)
        });

        /// <summary>As <c>the_engine_works_out_every_node_of_the_catalogue</c> in <c>link-channels</c>.</summary>
        [Test]
        public void TheEngineWorksOutEveryNodeOfTheCatalogue()
        {
            LinkGraphCatalogue c = LinkGraphCatalogue.Default;
            LinkGraphSchema s = EveryType();
            foreach (LinkGraphNodeDef n in c.Nodes)
            {
                if (n.Type is "source" or "stream" or "destination") continue;
                foreach (string t in n.IsTyped ? n.TypedTypes : new string[] { null })
                {
                    LinkGraph g = LinkGraph.NewFor(s, s);
                    g.Wires.Clear();
                    LinkGraphNode node = new("n", n.Type);
                    if (t != null) node.Options["type"] = t;
                    foreach (LinkGraphOptionDef o in n.Options)
                        if (o.Kind == "range" && o.Default as string == "declared")
                            node.Options[o.Name] = new List<object> { 0.0, 1.0 };
                    g.Nodes.Add(node);
                    LinkCompiledGraph alone = LinkCompiledGraph.Compile(g, s, s);
                    Assert.That(alone.Errors, Is.Empty, $"{n.Type} {t}: {string.Join("; ", alone.Errors)}");
                    foreach (LinkGraphPortDef p in n.Outputs.Where(p => p.ExistsFor(t)))
                    {
                        string ty = p.ResolvedType(t);
                        LinkGraphField f = s.Fields.First(x => LinkGraphTypes.Name(x.Type) == ty && x.Mode == LinkGraphMode.Changing);
                        LinkGraph g2 = g.Clone();
                        g2.Wires.Add(new LinkGraphWire($"n.{p.Name}", $"destination.{f.Name}"));
                        LinkCompiledGraph cg = LinkCompiledGraph.Compile(g2, s, s);
                        Assert.That(cg.Errors, Is.Empty, $"{n.Type} {t}.{p.Name}: {string.Join("; ", cg.Errors)}");
                        Assert.That(cg.Order, Does.Contain("n"), $"{n.Type} is not worked out");
                        float[] row = (float[])cg.Template.Clone();
                        float[] state = new float[cg.StateWidth];
                        for (int k = 0; k < 3; k++)
                        {
                            LinkGraphContext ctx = new() { Age = k * 0.01f, Dt = k == 0 ? 0f : 0.01f };
                            cg.Evaluate(row, state, ctx);
                        }
                        Assert.That(row.All(float.IsFinite), Is.True, $"{n.Type} {t}: [{string.Join(", ", row)}]");
                    }
                }
            }
        }

        /// <summary>The table of ranges is the hub's (<c>known_ranges</c> in <c>link-channels</c>' <c>schema.rs</c>).</summary>
        [Test]
        public void TheRangesAreTheHubs()
        {
            string rust = File.ReadAllText(Path.Combine(LinkGraphTestFiles.Link, "Hub", "channels", "src", "schema.rs"));
            int start = rust.IndexOf("fn known_ranges", StringComparison.Ordinal);
            Assert.That(start, Is.GreaterThanOrEqualTo(0));
            string body = rust.Substring(start, rust.IndexOf("\n}\n", start, StringComparison.Ordinal) - start);
            int rows = 0;
            foreach (Match arm in Regex.Matches(body, "\"(?<schema>\\w+)\" => &\\[(?<rows>[^\\]]*)\\]"))
            {
                string schema = arm.Groups["schema"].Value;
                foreach (Match row in Regex.Matches(arm.Groups["rows"].Value, "\\(\"(?<field>\\w+)\", (?<a>-?[0-9.]+), (?<b>-?[0-9.]+)\\)"))
                {
                    float a = float.Parse(row.Groups["a"].Value, CultureInfo.InvariantCulture), b = float.Parse(row.Groups["b"].Value, CultureInfo.InvariantCulture);
                    string field = row.Groups["field"].Value;
                    Assert.That(LinkSchemaRanges.TryGet(schema, field, out LinkRange r), Is.True, $"{schema}.{field}");
                    Assert.That(r, Is.EqualTo(new LinkRange(a, b)), $"{schema}.{field}");
                    rows++;
                    if (schema != "note")
                    {
                        Assert.That(LinkSchemaRanges.TryGet("pitched" + char.ToUpperInvariant(schema[0]) + schema.Substring(1), field, out LinkRange pr), Is.True);
                        Assert.That(pr, Is.EqualTo(r));
                    }
                }
            }
            Assert.That(rows, Is.EqualTo(4 + 21 + 24 + 6));
            foreach (string pitched in new[] { "pitchedPointer", "pitchedCollision", "pitchedTouch" })
            {
                Assert.That(LinkSchemaRanges.TryGet(pitched, "pitch", out LinkRange p), Is.True);
                Assert.That(p, Is.EqualTo(new LinkRange(0, 127)));
            }
            Assert.That(LinkSchemaRanges.TryGet("pointer", "pitch", out _), Is.False);
            Assert.That(LinkSchemaRanges.TryGet("collision", "point", out _), Is.False);
        }

        [Test]
        public void ASceneAddsTheRangesOfItsOwnSchema()
        {
            try
            {
                Assert.That(LinkSchemaRanges.TryGet("testGlow", "level", out _), Is.False);
                LinkSchemaRanges.Register("testGlow", "level", 0, 4);
                Assert.That(LinkSchemaRanges.TryGet("testGlow", "level", out LinkRange r), Is.True);
                Assert.That(r, Is.EqualTo(new LinkRange(0, 4)));
                LinkGraphSchema s = LinkSchemaRanges.Apply(new LinkGraphSchema("testGlow", new[] { ("level", LinkGraphType.Float, LinkGraphMode.Changing), ("hue", LinkGraphType.Float, LinkGraphMode.Changing) }));
                Assert.That(s.Field("level").Range, Is.EqualTo(new LinkRange(0, 4)));
                Assert.That(s.Field("hue").Range, Is.Null);
            }
            finally
            {
                LinkSchemaRanges.Unregister("testGlow");
            }
        }

        public static IEnumerable<string> Templates =>
            Directory.Exists(LinkGraphTestFiles.Templates) ? Directory.GetFiles(LinkGraphTestFiles.Templates, "*.linkgraph.json").Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal) : Enumerable.Empty<string>();

        [TestCaseSource(nameof(Templates))]
        public void ATemplateOfTheHubReadsAndChecks(string file)
        {
            string text = File.ReadAllText(Path.Combine(LinkGraphTestFiles.Templates, file));
            Assert.That(LinkGraphFile.TryParse(text, out LinkGraphFile f, out string problem), Is.True, problem);
            Assert.That(f.Name, Is.EqualTo(file.Replace(".linkgraph.json", "")));
            LinkCompiledGraph cg = LinkCompiledGraph.Compile(f.Graph, f.From, f.To);
            Assert.That(cg.Errors, Is.Empty, string.Join("; ", cg.Errors));
            Assert.That(cg.Writes.IsEmpty, Is.False);
            // Written and read again, it is the same JSON.
            Assert.That(LinkJson.Same(LinkJson.Parse(f.ToText()), LinkJson.Parse(text)), Is.True, f.ToText());
        }
    }
}
