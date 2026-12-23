using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine.TestTools;
using Sonosthesia.Channels;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEngine;
using GtGraph = Unity.GraphToolkit.Editor.Graph;
using Object = UnityEngine.Object;

namespace Sonosthesia.Link.Graph.Editor.Tests
{
    /// <summary>
    /// The Graph Toolkit editor of mapping graphs (Link plan M9): every node of the catalogue has
    /// its class, ports and options; a new graph; the templates and the graph fixtures through
    /// the editor and back unchanged; the importer; errors on their nodes and ports; an unknown
    /// node kept; files both ways; the shapes of the node views; live values from a running map.
    /// </summary>
    public sealed class LinkGraphEditorTests
    {
        private const string Parent = "Assets/Tests/Link";
        private const string FolderName = "GraphEditorTemp";
        private const string Folder = Parent + "/" + FolderName;

        private static string Repository => Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
        private static string Templates => Path.Combine(Repository, "Link", "Graphs", "Templates");
        private static string GraphFixtures => Path.Combine(Repository, "Link", "Specs", "Fixtures", "graph");
        private static string PackageFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Packages", "com.sonosthesia.link.graph"));

        private GameObject _root;

        [SetUp]
        public void SetUp()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder(Parent, FolderName);
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
            if (AssetDatabase.IsValidFolder(Folder)) AssetDatabase.DeleteAsset(Folder);
            AssetDatabase.Refresh();
        }

        private static string PathOf(string name) => $"{Folder}/{name}.{LinkMappingGraph.Extension}";

        private static LinkGraphSchema Schema(string name, params (string, LinkGraphType, LinkGraphMode)[] fields) => new(name, fields);

        // ------------------------------------------------------------------ nodes

        [Test]
        public void EveryNodeOfTheCatalogueHasItsClassPortsAndOptions()
        {
            LinkGraphCatalogue catalogue = LinkGraphCatalogue.Default;
            Assert.That(LinkGraphNodeClasses.ByType.Keys, Is.EquivalentTo(catalogue.Nodes.Select(n => n.Type)), "a class a type, written from the catalogue");
            LinkMappingGraph graph = GraphDatabase.CreateGraph<LinkMappingGraph>(PathOf("nodes"));
            int checkedTypes = 0;
            foreach (LinkGraphNodeDef d in catalogue.Nodes)
            {
                if (d.Schema != null) continue;
                LinkCatalogueNode node = (LinkCatalogueNode)Activator.CreateInstance(LinkGraphNodeClasses.ByType[d.Type]);
                graph.AddNode(node);
                Assert.That(node.NodeType, Is.EqualTo(d.Type));
                foreach (string typed in d.IsTyped ? d.TypedTypes : new string[] { null })
                {
                    if (typed != null)
                    {
                        Assert.That(LinkGraphValues.TrySet(node.GetNodeOptionByName(LinkCatalogueNode.TypeOption), typed), Is.True, $"{d.Type}: type {typed}");
                        node.DefineNode();
                        Assert.That(node.Typed, Is.EqualTo(typed));
                    }
                    string[] inputs = d.Inputs.Where(p => p.ExistsFor(typed)).Select(p => p.Name).ToArray();
                    string[] outputs = d.Outputs.Where(p => p.ExistsFor(typed)).Select(p => p.Name).ToArray();
                    Assert.That(node.GetInputPorts().Select(p => p.Name), Is.EqualTo(inputs), $"{d.Type} {typed}: inputs");
                    Assert.That(node.GetOutputPorts().Select(p => p.Name), Is.EqualTo(outputs), $"{d.Type} {typed}: outputs");
                    foreach (LinkGraphPortDef p in d.Inputs.Where(p => p.ExistsFor(typed)))
                    {
                        IPort port = node.GetInputPortByName(p.Name);
                        Assert.That(port.DataType, Is.EqualTo(LinkGraphValues.DataTypeOf(p.ResolvedType(typed))), $"{d.Type}.{p.Name}");
                        Assert.That(LinkGraphValues.TryGet(port, out object v), Is.True);
                        Assert.That(LinkGraphValues.Unbox(v), Is.EqualTo(LinkGraphValues.DefaultOf(catalogue, p.ResolvedType(typed), p.Default)), $"{d.Type}.{p.Name}: its default");
                    }
                    foreach (LinkGraphPortDef p in d.Outputs.Where(p => p.ExistsFor(typed)))
                        Assert.That(node.GetOutputPortByName(p.Name).DataType, Is.EqualTo(LinkGraphValues.DataTypeOf(p.ResolvedType(typed))), $"{d.Type}.{p.Name}");
                    checkedTypes++;
                }
                foreach (LinkGraphOptionDef o in d.Options)
                {
                    Assert.That(node.GetNodeOptionByName(o.Name), Is.Not.Null, $"{d.Type}: option {o.Name}");
                    if (o.Kind is "choice" or "ease")
                    {
                        Type e = node.ChoiceTypeOf(o.Name);
                        Assert.That(e, Is.Not.Null, $"{d.Type}.{o.Name}: an enum");
                        Assert.That(Enum.GetNames(e), Is.EqualTo(o.Kind == "ease" ? catalogue.Eases.ToArray() : o.Values), $"{d.Type}.{o.Name}: the catalogue's values");
                    }
                    if (o.Kind == "range" && o.Declared)
                        Assert.That(node.GetNodeOptionByName(o.Name + LinkCatalogueNode.DeclaredSuffix), Is.Not.Null);
                }
            }
            Assert.That(checkedTypes, Is.GreaterThan(60), "every type of every typed node");
        }

        // ------------------------------------------------------------------ a new graph

        [Test]
        public void ANewGraphHasSourceStreamDestinationAndAWireForEachFieldOfOneNameAndType()
        {
            LinkGraphSchema from = Schema("pad", ("pressure", LinkGraphType.Float, LinkGraphMode.Changing), ("where", LinkGraphType.Vector3, LinkGraphMode.Changing), ("key", LinkGraphType.Id, LinkGraphMode.Fixed));
            LinkGraphSchema to = Schema("glow", ("pressure", LinkGraphType.Float, LinkGraphMode.Changing), ("where", LinkGraphType.Vector2, LinkGraphMode.Changing));
            from.WithRange("pressure", 0f, 2f);
            LinkMappingGraph graph = LinkMappingGraphs.Create(PathOf("new"), from, to);
            LinkGraphFile file = LinkGraphConvert.ToFile(graph, out _);
            Assert.That(file.Graph.Nodes.Select(n => (n.Id, n.Type)), Is.EqualTo(new[] { ("source", "source"), ("stream", "stream"), ("destination", "destination") }));
            Assert.That(file.Graph.Wires.Select(w => $"{w.From} {w.To}"), Is.EqualTo(new[] { "source.pressure destination.pressure" }), "vector3 to vector2 is not wired");
            Assert.That(LinkJson.Same(file.From.ToJson(), from.ToJson()), Is.True, "the source's schema, with its range");
            Assert.That(LinkJson.Same(file.To.ToJson(), to.ToJson()), Is.True);
            Assert.That(LinkGraphCheck.Of(graph).Messages, Is.Empty);
        }

        [Test]
        public void ANewGraphForRegisteredSchemasTakesTheRangesLinkKnows()
        {
            Assert.That(ChannelSchemas.TryGet(ChannelSchemas.PitchedTouchName, out ChannelSchema touch), Is.True);
            LinkMappingGraph graph = LinkMappingGraphs.Create(PathOf("registered"), touch, touch);
            LinkGraphFile file = LinkGraphConvert.ToFile(graph, out _);
            Assert.That(file.From.Field("pitch").Range, Is.EqualTo(new LinkRange(0f, 127f)));
            Assert.That(file.Graph.Wires.Count, Is.EqualTo(touch.FieldCount), "every field to itself");
        }

        // ------------------------------------------------------------------ files through the editor

        private static IEnumerable<string> TemplateNames() =>
            Directory.Exists(Templates) ? Directory.GetFiles(Templates, "*.linkgraph.json").Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal) : Enumerable.Empty<string>();

        private static IEnumerable<string> FixtureNames() =>
            Directory.Exists(GraphFixtures) ? Directory.GetFiles(GraphFixtures, "*.json").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n, StringComparer.Ordinal) : Enumerable.Empty<string>();

        [TestCaseSource(nameof(TemplateNames))]
        public void ATemplateGoesThroughTheEditorUnchanged(string name)
        {
            Assert.That(LinkGraphFile.TryParse(File.ReadAllText(Path.Combine(Templates, name)), out LinkGraphFile file, out string problem), Is.True, problem);
            RoundTrip(file, "template");
        }

        [TestCaseSource(nameof(FixtureNames))]
        public void AGraphFixtureGoesThroughTheEditorUnchanged(string name)
        {
            LinkJsonObject fixture = (LinkJsonObject)LinkJson.Parse(File.ReadAllText(Path.Combine(GraphFixtures, name + ".json")));
            LinkGraphFile file = new()
            {
                Name = name,
                From = LinkGraphSchema.FromJson(fixture["from"]),
                To = LinkGraphSchema.FromJson(fixture["to"]),
                Graph = LinkGraph.FromJson(fixture["graph"])
            };
            RoundTrip(file, "fixture");
        }

        private static void RoundTrip(LinkGraphFile file, string asset)
        {
            LinkMappingGraph graph = LinkGraphConvert.Build(file, PathOf(asset));
            LinkGraphFile back = LinkGraphConvert.ToFile(graph, out _);
            Assert.That(LinkJson.Write(back.From.ToJson()), Is.EqualTo(LinkJson.Write(file.From.ToJson())), "from");
            Assert.That(LinkJson.Write(back.To.ToJson()), Is.EqualTo(LinkJson.Write(file.To.ToJson())), "to");
            Assert.That(LinkJson.Write(Normal(back.Graph), true), Is.EqualTo(LinkJson.Write(Normal(file.Graph), true)));
            // Checked as the hub checks it, the graph has the same errors after the editor as before.
            LinkCompiledGraph before = LinkCompiledGraph.Compile(file.Graph, file.From, file.To);
            LinkCompiledGraph after = LinkCompiledGraph.Compile(back.Graph, back.From, back.To);
            Assert.That(after.Errors.Select(e => e.ToString()).OrderBy(x => x), Is.EqualTo(before.Errors.Select(e => e.ToString()).OrderBy(x => x)));
            // Reopened from its file, it is the same again.
            GraphDatabase.SaveGraph(graph);
            AssetDatabase.SaveAssets();
            // A name of its own: Graph Toolkit keeps a graph loaded by its path after its asset is deleted.
            string copy = PathOf($"{asset} {Guid.NewGuid():N}");
            File.Copy(GraphDatabase.GetGraphAssetPath(graph), copy, true);
            AssetDatabase.ImportAsset(copy, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            LinkMappingGraph reopened = GraphDatabase.LoadGraph<LinkMappingGraph>(copy);
            Assert.That(reopened, Is.Not.Null);
            Assert.That(LinkJson.Write(Normal(LinkGraphConvert.ToFile(reopened, out _).Graph), true), Is.EqualTo(LinkJson.Write(Normal(file.Graph), true)), "reopened");
        }

        /// <summary>A graph as JSON with what a reader may leave out taken out: options and inputs at their defaults, places, numbers to single precision; wires as a sorted set.</summary>
        private static LinkJsonObject Normal(LinkGraph graph)
        {
            LinkGraphCatalogue catalogue = LinkGraphCatalogue.Default;
            List<object> nodes = new();
            foreach (LinkGraphNode n in graph.Nodes.OrderBy(n => n.Id, StringComparer.Ordinal))
            {
                LinkGraphNodeDef d = catalogue.Node(n.Type);
                LinkJsonObject o = new() { ["id"] = n.Id, ["type"] = n.Type };
                string typed = d?.IsTyped == true ? n.Options["type"] as string ?? d.TypedDefault : null;
                LinkJsonObject options = new(), inputs = new();
                foreach (string k in n.Options.Keys.OrderBy(k => k, StringComparer.Ordinal))
                {
                    object v = n.Options[k];
                    if (d != null && k == "type" && v as string == d.TypedDefault) continue;
                    LinkGraphOptionDef od = d?.Option(k);
                    object dflt = od == null ? null : od.Kind == "values" ? LinkGraphValues.Json(LinkGraphValues.DefaultOf(catalogue, typed ?? "float", null)) : od.Default;
                    if (od != null && dflt != null && LinkJson.Same(Single(v), Single(dflt))) continue;
                    options[k] = Single(v);
                }
                foreach (string k in n.Inputs.Keys.OrderBy(k => k, StringComparer.Ordinal))
                {
                    object v = n.Inputs[k];
                    LinkGraphPortDef pd = d?.Schema == null ? d?.Input(k) : null;
                    if (pd != null && pd.ExistsFor(typed))
                    {
                        float[] dv = LinkGraphValues.DefaultOf(catalogue, pd.ResolvedType(typed), pd.Default);
                        float[] given = LinkGraphValues.DefaultOf(catalogue, pd.ResolvedType(typed), v);
                        if (LinkGraphValues.SameFloats(given, dv)) continue;
                        v = LinkGraphValues.Json(given);
                    }
                    inputs[k] = Single(v);
                }
                if (options.Count > 0) o["options"] = options;
                if (inputs.Count > 0) o["inputs"] = inputs;
                foreach (string k in n.Extra.Keys) o[k] = n.Extra[k];
                nodes.Add(o);
            }
            List<object> wires = new();
            foreach (string w in graph.Wires.Select(w => $"{w.From} -> {w.To}").OrderBy(w => w, StringComparer.Ordinal)) wires.Add(w);
            LinkJsonObject g = new() { ["nodes"] = nodes, ["wires"] = wires };
            foreach (string k in graph.Extra.Keys) g[k] = graph.Extra[k];
            return g;
        }

        private static object Single(object v) => v switch
        {
            double d => LinkJson.Decimal((float)d),
            List<object> l => l.Select(Single).ToList(),
            LinkJsonObject o => SingleObject(o),
            _ => v
        };

        private static LinkJsonObject SingleObject(LinkJsonObject o)
        {
            LinkJsonObject r = new();
            foreach (string k in o.Keys) r[k] = Single(o[k]);
            return r;
        }

        [Test]
        public void PlacesAreKept()
        {
            LinkGraphSchema s = Schema("s", ("x", LinkGraphType.Float, LinkGraphMode.Changing));
            LinkGraphFile file = new() { Name = "places", From = s, To = s, Graph = LinkGraph.Parse(@"{ ""nodes"": [
                { ""id"": ""source"", ""type"": ""source"", ""at"": [-400, 20] },
                { ""id"": ""half"", ""type"": ""multiply"", ""at"": [0, 60], ""inputs"": { ""b"": 0.5 } },
                { ""id"": ""destination"", ""type"": ""destination"", ""at"": [360, 0] } ],
              ""wires"": [ { ""from"": ""source.x"", ""to"": ""half.a"" }, { ""from"": ""half.value"", ""to"": ""destination.x"" } ] }") };
            LinkGraphFile back = LinkGraphConvert.ToFile(LinkGraphConvert.Build(file, PathOf("places")), out _);
            Assert.That(back.Graph.Nodes.Select(n => $"{n.Id} {n.At[0]} {n.At[1]}"), Is.EqualTo(new[] { "source -400 20", "half 0 60", "destination 360 0" }));
            Assert.That(LinkJson.Write(back.Graph.Node("half").Inputs), Is.EqualTo(@"{""b"":0.5}"));
        }

        [Test]
        public void AnUnknownNodeAndAWireTheEditorCannotDrawAreKept()
        {
            LinkGraphSchema from = Schema("s", ("x", LinkGraphType.Float, LinkGraphMode.Changing), ("v", LinkGraphType.Vector3, LinkGraphMode.Changing));
            LinkGraphFile file = new() { Name = "kept", From = from, To = from, Graph = LinkGraph.Parse(@"{ ""nodes"": [
                { ""id"": ""source"", ""type"": ""source"" },
                { ""id"": ""w"", ""type"": ""wobble"", ""options"": { ""depth"": 3 }, ""colour"": ""red"" },
                { ""id"": ""destination"", ""type"": ""destination"" } ],
              ""wires"": [ { ""from"": ""source.x"", ""to"": ""w.in"" }, { ""from"": ""w.out"", ""to"": ""destination.x"" },
                           { ""from"": ""source.v"", ""to"": ""destination.x"" }, { ""from"": ""source.gone"", ""to"": ""destination.v"" } ],
              ""layout"": ""by hand"" }") };
            LinkMappingGraph graph = LinkGraphConvert.Build(file, PathOf("kept"));
            Assert.That(graph.GetNodes().OfType<LinkUnknownNode>().Count(), Is.EqualTo(1));
            LinkGraphFile back = LinkGraphConvert.ToFile(graph, out _);
            LinkGraphNode w = back.Graph.Node("w");
            Assert.That(w.Type, Is.EqualTo("wobble"));
            Assert.That(LinkJson.Write(w.Options), Is.EqualTo(@"{""depth"":3}"));
            Assert.That(w.Extra["colour"], Is.EqualTo("red"));
            Assert.That(back.Graph.Wires.Select(x => $"{x.From} {x.To}"), Is.EquivalentTo(file.Graph.Wires.Select(x => $"{x.From} {x.To}")));
            Assert.That(back.Graph.Extra["layout"], Is.EqualTo("by hand"));
        }

        // ------------------------------------------------------------------ errors, the importer, files

        [Test]
        public void ErrorsSitOnTheirNodesAndPorts()
        {
            LinkGraphSchema from = Schema("s", ("x", LinkGraphType.Float, LinkGraphMode.Changing), ("v", LinkGraphType.Vector3, LinkGraphMode.Changing));
            LinkGraphSchema to = Schema("t", ("level", LinkGraphType.Float, LinkGraphMode.Changing));
            LinkGraphFile file = new() { Name = "errors", From = from, To = to, Graph = LinkGraph.Parse(@"{ ""nodes"": [
                { ""id"": ""source"", ""type"": ""source"" },
                { ""id"": ""r"", ""type"": ""remap"", ""options"": { ""in"": ""declared"" } },
                { ""id"": ""destination"", ""type"": ""destination"" } ],
              ""wires"": [ { ""from"": ""source.x"", ""to"": ""r.value"" }, { ""from"": ""r.value"", ""to"": ""destination.level"" },
                           { ""from"": ""source.v"", ""to"": ""destination.level"" } ] }") };
            LinkMappingGraph graph = LinkGraphConvert.Build(file, PathOf("errors"));
            LinkGraphCheck check = LinkGraphCheck.Of(graph);
            LinkGraphCheck.Message noRange = check.Messages.Single(m => m.Code == LinkGraphError.NoRange);
            Assert.That(noRange.Context, Is.SameAs(check.Nodes["r"]), "a remap with no range to take, on its node");
            LinkGraphCheck.Message second = check.Messages.Single(m => m.Code != LinkGraphError.NoRange);
            Assert.That(second.Context, Is.SameAs(check.Nodes["destination"].GetInputPortByName("level")), $"{second.Text}: on the port the wire reaches");
        }

        [Test]
        public void TheImporterMakesAGraphAssetASceneRuns()
        {
            LinkGraphSchema s = Schema("s", ("x", LinkGraphType.Float, LinkGraphMode.Changing));
            string path = PathOf("imported");
            LinkMappingGraphs.Create(path, s, s);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            LinkGraphAsset asset = AssetDatabase.LoadAssetAtPath<LinkGraphAsset>(path);
            Assert.That(asset, Is.Not.Null, "the main asset");
            Assert.That(asset.TryRead(out LinkGraph g, out LinkGraphFile file, out string problem), Is.True, problem);
            Assert.That(file.Name, Is.EqualTo("imported"));
            Assert.That(asset.Errors, Is.Empty);
            Assert.That(LinkCompiledGraph.Compile(g, file.From, file.To).Errors, Is.Empty);
        }

        [Test]
        public void AGraphWithErrorsIsStillImportedAndSaysSo()
        {
            LinkGraphSchema s = Schema("s", ("x", LinkGraphType.Float, LinkGraphMode.Changing));
            LinkGraphFile file = new() { Name = "broken", From = s, To = s, Graph = LinkGraph.Parse(@"{ ""nodes"": [
                { ""id"": ""source"", ""type"": ""source"" }, { ""id"": ""destination"", ""type"": ""destination"" } ],
              ""wires"": [ { ""from"": ""source.gone"", ""to"": ""destination.x"" } ] }") };
            string path = PathOf("broken");
            LinkGraphConvert.Build(file, path);
            LogAssert.ignoreFailingMessages = true;
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            LogAssert.ignoreFailingMessages = false;
            LinkGraphAsset asset = AssetDatabase.LoadAssetAtPath<LinkGraphAsset>(path);
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.Errors.Single(), Does.StartWith("missing-port: source.gone"));
            Assert.That(asset.TryRead(out _, out _, out string problem), Is.True, problem);
        }

        [Test]
        public void AGraphIsExportedAndImportedBack()
        {
            Assert.That(LinkGraphFile.TryParse(File.ReadAllText(Path.Combine(Templates, "touch to note.linkgraph.json")), out LinkGraphFile file, out _), Is.True);
            LinkMappingGraph graph = LinkGraphConvert.Build(file, PathOf("touch to note"));
            string exported = Path.Combine(Path.GetFullPath(Folder), "touch to note" + LinkMappingGraphs.FileExtension);
            LinkMappingGraphs.Export(graph, exported);
            Assert.That(LinkGraphFile.TryParse(File.ReadAllText(exported), out LinkGraphFile written, out string problem), Is.True, problem);
            Assert.That(written.Name, Is.EqualTo("touch to note"));
            LinkMappingGraph again = LinkMappingGraphs.Import(exported, PathOf("again"), out problem);
            Assert.That(again, Is.Not.Null, problem);
            Assert.That(LinkJson.Write(Normal(LinkGraphConvert.ToFile(again, out _).Graph)), Is.EqualTo(LinkJson.Write(Normal(file.Graph))));
            Assert.That(LinkMappingGraphs.Import(Path.Combine(GraphFixtures, "math.json"), PathOf("not a file"), out problem), Is.Null, "a fixture is not a graph file");
            Assert.That(problem, Is.Not.Empty);
        }

        // ------------------------------------------------------------------ views and live values

        [Test]
        public void KeysAndStopsGoThroughTheViewsFields()
        {
            const string keys = @"[{""t"":0,""v"":0,""in"":0,""out"":2,""to"":""linear""},{""t"":0.5,""v"":1,""in"":-1,""out"":0,""to"":""step""},{""t"":1,""v"":0.25,""in"":0,""out"":0,""to"":""smooth""}]";
            AnimationCurve curve = LinkGraphShapes.Curve(keys);
            Assert.That(curve.length, Is.EqualTo(3));
            string keysBack = LinkGraphShapes.Keys(curve, keys);
            Assert.That(LinkJson.Same(LinkJson.Parse(keysBack), LinkJson.Parse(keys)), Is.True, $"the joins kept by place: {keysBack}");
            const string stops = "[[0,1,0,0,1],[0.5,0,1,0,0.5],[1,0,0,1,1]]";
            Gradient gradient = LinkGraphShapes.Gradient(stops);
            string stopsBack = LinkGraphShapes.Stops(gradient);
            Assert.That(LinkJson.Same(Single(LinkJson.Parse(stopsBack)), Single(LinkJson.Parse(stops))), Is.True, stopsBack);
        }

        [UnityTest]
        public IEnumerator LiveValuesAreTheRunningMapsPorts()
        {
            LinkGraphSchema s = Schema("", ("x", LinkGraphType.Float, LinkGraphMode.Changing));
            LinkGraphFile file = new() { Name = "live", From = s, To = s, Graph = LinkGraph.Parse(@"{ ""nodes"": [
                { ""id"": ""source"", ""type"": ""source"" },
                { ""id"": ""twice"", ""type"": ""multiply"", ""inputs"": { ""b"": 2 } },
                { ""id"": ""destination"", ""type"": ""destination"" } ],
              ""wires"": [ { ""from"": ""source.x"", ""to"": ""twice.a"" }, { ""from"": ""twice.value"", ""to"": ""destination.x"" } ] }") };
            string path = PathOf("live");
            LinkMappingGraph graph = LinkGraphConvert.Build(file, path);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            LinkGraphAsset asset = AssetDatabase.LoadAssetAtPath<LinkGraphAsset>(path);

            _root = new GameObject("live values rig");
            ControlChannelHub hub = _root.AddComponent<ControlChannelHub>();
            hub.Configure(ChannelClockMode.Manual, false,
                new ChannelDeclaration("in", ChannelSchemas.EmptyName, "x", 4, 16),
                new ChannelDeclaration("out", ChannelSchemas.EmptyName, "x", 4, 16));
            GameObject child = new("map");
            child.SetActive(false);
            child.transform.SetParent(_root.transform, false);
            LinkGraphMap map = child.AddComponent<LinkGraphMap>();
            map.Configure("in", "out", asset);
            child.SetActive(true);
            Assert.That(map.Problems, Is.Empty, string.Join("; ", map.Problems));
            hub.TryGetChannel("in", out ControlChannel input);
            ChannelWriter w = input.CreateWriter(this);
            hub.ManualTime = 0.1;
            w.Set(w.Begin(), input.Schema.GetHandle("x"), 0.375f);
            hub.StepManual(0.1);

            // Port previews are drawn by the graph's window (spike S3): the graph is opened in it.
            Assert.That(AssetDatabase.OpenAsset(AssetDatabase.LoadMainAssetAtPath(path)), Is.True, "opened");
            double until = EditorApplication.timeSinceStartup + 10.0;
            EditorWindow window = null;
            while (window == null && EditorApplication.timeSinceStartup < until)
            {
                foreach (EditorWindow e in Resources.FindObjectsOfTypeAll<EditorWindow>())
                    if (e is IGraphWindow { Graph: LinkMappingGraph shownGraph } && shownGraph.ID == graph.ID)
                        window = e;
                yield return null;
            }
            if (window == null) Assert.Ignore("No graph window opened (a batch Editor): live values are drawn by it.");
            yield return null;

            int shown = LinkGraphLiveValues.Apply(graph, map);
            try
            {
                Assert.That(shown, Is.GreaterThanOrEqualTo(2), "source.x and twice.value");
                IPort twice = LinkGraphConvert.ToFile(graph, out Dictionary<string, INode> byId).Graph.Node("twice") != null ? byId["twice"].GetOutputPortByName("value") : null;
                Assert.That(LinkGraphLiveValues.PreviewOf(graph, twice), Is.EqualTo("0.750"));
                Assert.That(LinkGraphLiveValues.MapOf(graph), Is.SameAs(map));
            }
            finally
            {
                LinkGraphLiveValues.Clear(graph);
                window.Close();
            }
        }

        // ------------------------------------------------------------------ dependencies

        [Serializable]
        private sealed class AssemblyDefinition
        {
            public string[] references = Array.Empty<string>();
            public string[] includePlatforms = Array.Empty<string>();
        }

        [Test]
        public void TheEditorAssemblyRefersToThePackageAndTheChannelsCoreOnly()
        {
            AssemblyDefinition d = JsonUtility.FromJson<AssemblyDefinition>(File.ReadAllText(Path.Combine(PackageFolder, "Editor", "Sonosthesia.Link.Graph.Editor.asmdef")));
            Assert.That(d.references, Is.EquivalentTo(new[] { "Sonosthesia.Link.Graph", "Sonosthesia.Link.Graph.Channels", "Sonosthesia.Channels.Runtime" }));
            Assert.That(d.includePlatforms, Is.EqualTo(new[] { "Editor" }));
            string[] referenced = typeof(LinkMappingGraph).Assembly.GetReferencedAssemblies().Select(a => a.Name).Where(n => n.StartsWith("Sonosthesia", StringComparison.Ordinal)).ToArray();
            Assert.That(referenced, Is.SubsetOf(new[] { "Sonosthesia.Link.Graph", "Sonosthesia.Link.Graph.Channels", "Sonosthesia.Channels.Runtime" }));
        }
    }
}
