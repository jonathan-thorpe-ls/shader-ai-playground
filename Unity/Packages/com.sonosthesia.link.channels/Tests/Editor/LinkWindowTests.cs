using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Link.Graph;
using Sonosthesia.Link.Graph.Editor;
using Sonosthesia.Link.Tests;
using Sonosthesia.Midi;
using Sonosthesia.Testing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Sonosthesia.Link.Channels.Editor.Tests
{
    /// <summary>
    /// The Link window (plan of Phase 5, M4 and M5) on scenes made by the test and against a hub in
    /// memory: each section read, each action applied and undone, each remedy, a session read with no hub.
    /// </summary>
    public sealed class LinkWindowTests
    {
        private const string Graph = @"{ ""nodes"": [ { ""id"": ""source"", ""type"": ""source"" }, { ""id"": ""n"", ""type"": ""remap"" }, { ""id"": ""destination"", ""type"": ""destination"" } ],
            ""wires"": [ { ""from"": ""source.level"", ""to"": ""n.value"" }, { ""from"": ""n.value"", ""to"": ""destination.size"" } ] }";

        private ManualMidiClock _clock;
        private ScriptedHub _hub;
        private LinkWindow _window;
        private Func<string, string, string, bool> _ask;
        private readonly List<string> _asked = new();

        [SetUp]
        public void SetUp()
        {
            // A scene of the test's own: Undo and Play Mode would leave objects in the one that is open.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _clock = new ManualMidiClock(10_000_000);
            _hub = new ScriptedHub(_clock) { PublishesHubState = true, SessionName = "Test" };
            LinkWindow.TestHub = (_hub, _clock);
            _ask = LinkWindow.Ask;
            _asked.Clear();
            LinkWindow.Ask = (_, text, _) =>
            {
                _asked.Add(text);
                return true;
            };
        }

        [TearDown]
        public void TearDown()
        {
            if (_window != null) _window.Close();
            _window = null;
            LinkWindow.TestHub = default;
            LinkWindow.Ask = _ask;
            LinkWindow.TestFolders = default;
            TestAssets.Clear();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        /// <summary>A window of the test's own: one that a person has open is left alone.</summary>
        private IEnumerator OpenWindow()
        {
            _window = ScriptableObject.CreateInstance<LinkWindow>();
            _window.Show();
            for (int i = 0; i < 20 && _window.rootVisualElement.Q("link-scene") == null; i++) yield return null;
            Settle();
        }

        private void Settle()
        {
            for (int i = 0; i < 4; i++) _window.Hub.Tick();
            _window.DrawNow();
            for (int i = 0; i < 4; i++) _window.Hub.Tick();
            _window.DrawNow();
        }

        private static ControlChannelHub Scene(params ChannelDeclaration[] rows)
        {
            ControlChannelHub hub = new GameObject("Link").AddComponent<ControlChannelHub>();
            hub.Configure(ChannelClockMode.Manual, false, rows);
            return hub;
        }

        private static ChannelDeclaration Pulses => new("pulses", ChannelSchemas.EmptyName, "x:fixed, level");
        private static ChannelDeclaration Lamps => new("lamps", ChannelSchemas.EmptyName, "x:fixed, size, tint:color");

        private VisualElement Q(string name) => _window.rootVisualElement.Q(name);
        private string TextOf(string name) => string.Join(" ", Q(name).Query<Label>().ToList().Select(l => l.text));

        private void Click(string button)
        {
            Button b = _window.rootVisualElement.Q<Button>(button);
            Assert.That(b, Is.Not.Null, $"no button '{button}'");
            Assert.That(b.enabledInHierarchy, Is.True, $"'{button}' is off");
            using NavigationSubmitEvent e = NavigationSubmitEvent.GetPooled();
            e.target = b;
            b.SendEvent(e);
        }

        private static string[] Names(ControlChannelHub h) => h.Declarations.Select(d => d.name).ToArray();

        // ------------------------------------------------------------------ reading

        [UnityTest]
        public IEnumerator AnEmptySceneSaysWhatToDo()
        {
            yield return OpenWindow();
            Assert.That(TextOf("link-scene"), Does.Contain("The scene has no channel hub"));
            Assert.That(_window.Problems, Is.Empty, string.Join("; ", _window.Problems));
            Assert.That(TextOf("hub-headline") + _window.Hub.Headline, Does.Contain("Scripted Hub").And.Contain("protocol 0.4").And.Contain("session 'Test'"));
            Assert.That(_hub.KindOf(_window.Hub.Client.Settings.Name), Is.EqualTo(LinkPeerKind.Tool), "the window is a peer of its own, of kind tool");
            Assert.That(_hub.Feeds.Any(f => f.Channel != null), Is.False, "which shares nothing");
            _window.Close();
            _window = null;
            _hub.Pump();
            Assert.That(_hub.PeerCount, Is.EqualTo(0), "closed with the window");
        }

        [UnityTest]
        public IEnumerator TheSceneIsShownWithWhoWritesAndReadsEachChannel()
        {
            ControlChannelHub hub = Scene(Pulses, Lamps, new ChannelDeclaration("copy", ChannelSchemas.EmptyName, "x:fixed, size, tint:color"));
            LinkConnection connection = hub.gameObject.AddComponent<LinkConnection>();
            connection.ClientName = "Stage";
            hub.gameObject.AddComponent<LinkChannelShares>().Configure(connection, new LinkChannelShares.Row("pulses", LinkShareAccess.Readable), new LinkChannelShares.Row("lamps", LinkShareAccess.Writable, "lights"));
            LinkGraphMap map = new GameObject("Map").AddComponent<LinkGraphMap>();
            map.transform.SetParent(hub.transform, false);
            map.Configure("pulses", "copy", null);
            map.SetGraph(LinkGraph.Parse(Graph));
            new GameObject("Pool").AddComponent<StreamPool>().transform.SetParent(hub.transform, false);

            yield return OpenWindow();
            LinkSceneModel m = _window.Model;
            Assert.That(m.ClientName, Is.EqualTo("Stage"));
            Assert.That(m.Channels.Select(c => $"{c.Name} {c.Schema.Name} {c.AccessText} {c.SharedAs} | {string.Join(",", c.Writers.Select(w => w.Text))} | {string.Join(",", c.Readers.Select(r => r.Text))}"), Is.EqualTo(new[]
            {
                "pulses empty+x+level R pulses |  | Map (Link Graph Map),the hub",
                "lamps empty+x+size+tint W lights | the hub | ",
                "copy empty+x+size+tint –  | Map (Link Graph Map) | "
            }));
            Assert.That(TextOf("channel-lamps"), Does.Contain("empty+x+size+tint").And.Contain("the hub").And.Contain("W"));
            Assert.That(TextOf("link-maps"), Does.Contain("pulses → copy").And.Contain("0 errors, 1 warning"));
            Assert.That(_window.Problems.Count(p => p.IsWarning && p.Text.Contains("'level' of 'empty+x+level' declares no range")), Is.EqualTo(1), string.Join("; ", _window.Problems));
            Assert.That(_window.Problems.Any(p => p.Text.StartsWith("Pool:")), Is.True, "a pool with no prefab");
            Assert.That(TextOf("link-peers"), Does.Contain("'Stage', connects in Play Mode, and will share: pulses R, lights W"));
        }

        [UnityTest]
        public IEnumerator OutsidePlayModeItWarnsThatTheHubSeesNoChannel()
        {
            yield return OpenWindow();
            Assert.That(Q("link-not-playing").style.display.value, Is.EqualTo(DisplayStyle.None), "nothing to declare yet");
            ControlChannelHub hub = Scene(Pulses, Lamps);
            _window.DrawNow();
            Assert.That(Q("link-not-playing").style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(TextOf("link-not-playing"), Does.Contain("this scene's channels are not declared to the hub"));
            LinkConnection connection = hub.gameObject.AddComponent<LinkConnection>();
            hub.gameObject.AddComponent<LinkChannelShares>().Configure(connection, new LinkChannelShares.Row("pulses", LinkShareAccess.Readable));
            _window.DrawNow();
            Assert.That(TextOf("link-not-playing"), Does.Contain("shared channels (pulses) are not declared"));
            Assert.That(_window.Problems, Is.Empty, "it is a state, not a problem of the scene");
            Assert.That(LinkWindow.NotPlaying(_window.Model, true), Is.Null);
            connection.ConnectInEditMode = true;
            Assert.That(LinkWindow.NotPlaying(_window.Model, false), Is.Null, "a connection that runs in Edit Mode declares them");
        }

        [UnityTest]
        public IEnumerator TheHubsRoutesAreToldWithThoseOfTheSceneFirst()
        {
            using LinkClient stage = new(new LinkClientSettings { Name = "Stage" }, _hub, _clock), other = new(new LinkClientSettings { Name = "Other" }, _hub, _clock);
            foreach (LinkClient c in new[] { stage, other })
            {
                c.ConnectTo(new LinkHubAddress("memory"));
                c.ShareChannel("a", new LinkChannelDescription { Access = LinkAccess.Both, Schema = "s", Streams = 4 });
                c.ShareChannel("b", new LinkChannelDescription { Access = LinkAccess.Both, Schema = "s", Streams = 4 });
            }
            void Step()
            {
                for (int i = 0; i < 4; i++)
                {
                    _hub.Pump();
                    stage.Update();
                    other.Update();
                }
            }
            Step();
            _hub.AddRoute(_hub.FindChannel("Other", "a"), _hub.FindChannel("Other", "b"), name: "A theirs");
            ScriptedHub.Route ours = _hub.AddRoute(_hub.FindChannel("Stage", "a"), _hub.FindChannel("Stage", "b"), name: "B ours");
            ours.Warnings = "no-range: n: taken as 0 to 1";
            ScriptedHub.ListedPeer old = _hub.AddListedPeer("Old Probe", LinkPeerKind.Tool);
            old.Version = "0.3";
            ControlChannelHub hub = Scene(Pulses);
            hub.gameObject.AddComponent<LinkConnection>().ClientName = "Stage";
            yield return OpenWindow();
            Step();
            Settle();
            List<string> rows = Q("link-routes").Query<VisualElement>().ToList().Where(e => e.name != null && e.name.StartsWith("route-")).Select(e => e.name).ToList();
            Assert.That(rows, Is.EqualTo(new[] { "route-B ours", "route-A theirs" }));
            Assert.That(TextOf("route-B ours"), Does.Contain("bound, with warnings"));
            Assert.That(TextOf("link-routes"), Does.Contain("no-range: n: taken as 0 to 1"));
            Assert.That(TextOf("peer-Stage"), Does.Contain("(this scene)").And.Contain("engine").And.Contain("a RW"));
            Assert.That(TextOf("peer-Old Probe"), Does.Contain("0.3 △").And.Contain("older than the hub"));
            Assert.That(TextOf("peer-Other"), Does.Not.Contain("older"));
            Assert.That(_window.Problems.Select(p => p.Text), Has.Some.StartsWith("Route 'B ours': the scene has no channel 'a'"));
        }

        [Test]
        public void ARouteWaitsForAClientThatIsNotThereAndIsInErrorOtherwise()
        {
            using LinkClient client = new(null, _hub, _clock);
            using LinkHubView view = new(client);
            LinkRouteInfo r = new() { On = true, From = "Stage/a", To = "Stage/b", Errors = "missing-client: no peer 'Stage'" };
            Assert.That(LinkWindow.StateOf(r, view).text, Is.EqualTo("waiting for 'Stage'"));
            r.Errors += "\nmissing-channel: no 'b'";
            Assert.That(LinkWindow.StateOf(r, view).text, Is.EqualTo("in error"));
        }

        [UnityTest]
        public IEnumerator DrawingAgainMakesNothingAgainAndChangesNoScene()
        {
            ControlChannelHub hub = Scene(Pulses, Lamps);
            yield return OpenWindow();
            hub.TryGetChannel("pulses", out ControlChannel pulses);
            Assert.That((pulses.ListenerCount, pulses.WriterOwnerCount), Is.EqualTo((0, 0)), "nothing is added to a channel");
            int built = _window.rootVisualElement.Query<LinkSection>().ToList().Sum(s => s.Built);
            int undo = Undo.GetCurrentGroup();
            for (int i = 0; i < 5; i++) _window.DrawNow();
            Assert.That(_window.rootVisualElement.Query<LinkSection>().ToList().Sum(s => s.Built), Is.EqualTo(built));
            Assert.That(Undo.GetCurrentGroup(), Is.EqualTo(undo));
        }

        /// <summary>Rule 6 of the plan: with the window open, a stream begun, set, stepped and ended allocates nothing.</summary>
        [UnityTest]
        public IEnumerator AStreamsPathAllocatesNothingWithTheWindowOpen()
        {
            ControlChannelHub hub = Scene(Pulses);
            yield return OpenWindow();
            hub.TryGetChannel("pulses", out ControlChannel pulses);
            ChannelWriter w = pulses.CreateWriter(this);
            ChannelFieldHandle level = pulses.Schema.GetHandle("level");
            double time = 1.0;
            Action frames = () =>
            {
                for (int i = 0; i < 100; i++)
                {
                    hub.ManualTime = time += 0.01;
                    StreamId id = w.Begin();
                    w.Set(id, level, 0.5f);
                    hub.StepManual(time);
                    w.End(id);
                    hub.StepManual(time += 0.01);
                }
            };
            frames();
            Assert.That(AllocationProbe.SteadyAllocation(frames, 10), Is.EqualTo(0));
        }

        // ------------------------------------------------------------------ actions

        [UnityTest]
        public IEnumerator AChannelIsAddedToAnEmptySceneFromTheWindow()
        {
            yield return OpenWindow();
            LinkFieldEditor fields = _window.rootVisualElement.Q<LinkFieldEditor>();
            _window.rootVisualElement.Q<TextField>("new-name").value = "lamps";
            fields.AddField(new LinkFieldEditor.Field { Name = "x", Mode = ChannelFieldMode.Fixed });
            fields.AddField(new LinkFieldEditor.Field { Name = "size", HasRange = true, Least = 0f, Most = 2f });
            fields.AddField(new LinkFieldEditor.Field { Name = "tint", Type = ChannelFieldType.Color });
            Assert.That(fields.Text, Is.EqualTo("x:fixed, size, tint:color"));
            Click("new-add");

            LinkSceneModel.Channel c = _window.Model.Channels.Single();
            Assert.That((c.Name, c.Schema.Name, c.Hub.SceneDefault), Is.EqualTo(("lamps", "empty+x+size+tint", true)));
            Assert.That(c.Schema.Field("size").Range, Is.EqualTo(new LinkRange(0f, 2f)));
            Assert.That(_window.Problems, Is.Empty, string.Join("; ", _window.Problems));
            Assert.That(TextOf("channel-lamps"), Does.Contain("nothing yet"));

            _window.rootVisualElement.Q<TextField>("new-name").value = "not a name";
            Assert.That(_window.rootVisualElement.Q<Button>("new-add").enabledSelf, Is.False);
            Assert.That(TextOf("link-add-channel"), Does.Contain("'not a name' is not a channel name"));

            Undo.PerformUndo();
            _window.DrawNow();
            Assert.That(_window.Model.Hubs, Is.Empty, "one step of Undo takes the channel, its ranges and its hub away");
            Assert.That(LinkSchemaRanges.TryGet("empty+x+size+tint", "size", out _), Is.False);
        }

        [Test]
        public void AddingFillsABlankRowAndDuplicatingFindsAName()
        {
            ControlChannelHub hub = Scene(Pulses, new ChannelDeclaration(""));
            LinkSceneActions.AddChannel(hub, "lamps", ChannelSchemas.EmptyName, "size");
            Assert.That(Names(hub), Is.EqualTo(new[] { "pulses", "lamps" }));
            Assert.That(hub.Problems, Is.Empty);
            Assert.That(LinkSceneActions.Duplicate(hub, 1), Is.EqualTo("lamps-2"));
            Assert.That(LinkSceneActions.Duplicate(hub, 1), Is.EqualTo("lamps-3"));
            Assert.That(hub.TryGetChannel("lamps-3", out ControlChannel copy) && copy.Schema.HasField("size"), Is.True);
            Undo.PerformUndo();
            Assert.That(Names(hub), Is.EqualTo(new[] { "pulses", "lamps", "lamps-2" }));
            Assert.That(() => LinkSceneActions.AddChannel(hub, "lamps", ChannelSchemas.EmptyName), Throws.ArgumentException.With.Message.Contains("already"));
            Assert.That(() => LinkSceneActions.AddChannel(hub, "x", ChannelSchemas.EmptyName, "a:wobble"), Throws.ArgumentException);
        }

        [UnityTest]
        public IEnumerator SharingAddsWhatTheSceneLacksOnceAskedAndIsOneStepOfUndo()
        {
            ControlChannelHub hub = Scene(Pulses, Lamps);
            yield return OpenWindow();
            Click("share-pulses");
            Assert.That(_asked.Single(), Does.Contain("a Link Connection and a Link Channel Shares on 'Link'"));
            LinkSceneModel.Channel c = _window.Model.Find("pulses");
            Assert.That((c.AccessText, c.SharedAs), Is.EqualTo(("R", "pulses")));
            Assert.That(_window.Problems, Is.Empty, string.Join("; ", _window.Problems));
            Click("share-lamps");
            Assert.That(_asked, Has.Count.EqualTo(1), "nothing more to add");
            LinkSceneActions.SetAccess(c.Shares, 1, LinkShareAccess.Writable);
            _window.DrawNow();
            Assert.That(_window.Model.Find("lamps").AccessText, Is.EqualTo("W"));
            Undo.PerformUndo();
            Undo.PerformUndo();
            Undo.PerformUndo();
            _window.DrawNow();
            Assert.That(hub.GetComponent<LinkConnection>() == null && hub.GetComponent<LinkChannelShares>() == null, Is.True);
        }

        [Test]
        public void AMapIsMadeWithItsGraphAndNotOnAChannelAnotherWrites()
        {
            ControlChannelHub hub = Scene(Pulses, Lamps, new ChannelDeclaration("held", ChannelSchemas.EmptyName, "x"));
            LinkConnection connection = hub.gameObject.AddComponent<LinkConnection>();
            hub.gameObject.AddComponent<LinkChannelShares>().Configure(connection, new LinkChannelShares.Row("held", LinkShareAccess.Writable));
            LinkSceneModel m = LinkSceneModel.Read();
            TestAssets.Begin();
            string folder = TestAssets.Folder;
            LinkGraphMap map = LinkSceneActions.MapTo(m.Find("pulses"), m.Find("lamps"), folder, false);
            Assert.That(map.Problems, Is.Empty, string.Join("; ", map.Problems));
            Assert.That(AssetDatabase.GetAssetPath(map.GraphAsset), Does.StartWith(folder).And.EndWith("pulses to lamps.linkgraph"));
            Assert.That(map.transform.parent, Is.EqualTo(hub.transform));

            m = LinkSceneModel.Read();
            Assert.That(() => LinkSceneActions.MapTo(m.Find("pulses"), m.Find("lamps"), folder, false), Throws.ArgumentException.With.Message.Contains("written by 'pulses to lamps' already"));
            Assert.That(() => LinkSceneActions.MapTo(m.Find("pulses"), m.Find("held"), folder, false), Throws.ArgumentException.With.Message.Contains("written by the hub"));
            Undo.PerformUndo();
            Assert.That(LinkSceneModel.Read().Maps, Is.Empty);
        }

        [Test]
        public void ARangeIsDeclaredOnceForAField()
        {
            ControlChannelHub hub = Scene(Pulses);
            LinkFieldRanges first = LinkSceneActions.SetRange(hub, "pulses", "level", 0f, 5f);
            Assert.That(LinkSceneActions.SetRange(hub, "pulses", "level", 0f, 3f), Is.SameAs(first));
            Assert.That(first.Rows, Has.Count.EqualTo(1));
            Assert.That(LinkSceneModel.Read().Find("pulses").Schema.Field("level").Range, Is.EqualTo(new LinkRange(0f, 3f)));
            Undo.PerformUndo();
            Assert.That(LinkSceneModel.Read().Find("pulses").Schema.Field("level").Range, Is.EqualTo(new LinkRange(0f, 5f)));
        }

        // ------------------------------------------------------------------ a route's graph (M7)

        private const string Other = @"{ ""nodes"": [ { ""id"": ""source"", ""type"": ""source"" }, { ""id"": ""n"", ""type"": ""remap"", ""options"": { ""in"": [0, 0.3], ""clamp"": true } }, { ""id"": ""destination"", ""type"": ""destination"" } ],
            ""wires"": [ { ""from"": ""n.value"", ""to"": ""destination.size"" }, { ""from"": ""source.level"", ""to"": ""n.value"" } ] }";

        /// <summary>A graph file as the hub gives it, with the revision it says of it.</summary>
        private static string GraphFile(string graph, long revision)
        {
            LinkGraphSchema S(string n, string fields) => LinkSchemaText.TryRead(n, fields, out LinkGraphSchema s, out string e) ? s : throw new ArgumentException(e);
            string text = new LinkGraphFile { Name = "pulses to lamps", From = S("empty+x+level", "x:float:fixed;level"), To = S("empty+x+size+tint", "x:float:fixed;size;tint:colour"), Graph = LinkGraph.Parse(graph) }.ToText();
            return text.Insert(text.LastIndexOf('}'), $", \"revision\": {revision}");
        }

        /// <summary>A scene, 'Stage', whose two channels are shared, and a route of the hub between them.</summary>
        private ScriptedHub.Route RouteOfTheScene(List<LinkClient> clients, out ControlChannelHub hub)
        {
            LinkClient stage = new(new LinkClientSettings { Name = "Stage" }, _hub, _clock);
            clients.Add(stage);
            stage.ConnectTo(new LinkHubAddress("memory"));
            stage.ShareChannel("pulses", new LinkChannelDescription { Access = LinkAccess.Readable, Schema = "s", Streams = 4 });
            stage.ShareChannel("lamps", new LinkChannelDescription { Access = LinkAccess.Writable, Schema = "s", Streams = 4 });
            for (int i = 0; i < 4; i++)
            {
                _hub.Pump();
                stage.Update();
            }
            ScriptedHub.Route route = _hub.AddRoute(_hub.FindChannel("Stage", "pulses"), _hub.FindChannel("Stage", "lamps"), name: "pulses/lamps");
            route.GraphText = GraphFile(Graph, 7);
            route.Revision = 7;
            hub = Scene(Pulses, Lamps);
            LinkConnection connection = hub.gameObject.AddComponent<LinkConnection>();
            connection.ClientName = "Stage";
            hub.gameObject.AddComponent<LinkChannelShares>().Configure(connection, new LinkChannelShares.Row("pulses", LinkShareAccess.Readable), new LinkChannelShares.Row("lamps", LinkShareAccess.Writable));
            TestAssets.Begin();
            string files = Path.Combine(Path.GetTempPath(), $"link-graphs-{Guid.NewGuid():N}");
            LinkWindow.TestFolders = (TestAssets.Folder, files);
            return route;
        }

        private string GraphState => TextOf("graph-of-pulses-lamps");

        private string Notice => _window.rootVisualElement.Q<Label>("link-notice").text;

        private static void Change(string path, string graph)
        {
            Assert.That(LinkGraphFile.TryParse(GraphFile(graph, 0), out LinkGraphFile file, out string problem), Is.True, problem);
            LinkMappingGraphs.Rewrite(path, file, "Change");
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        }

        [UnityTest]
        public IEnumerator ARoutesGraphIsTakenChangedExportedAndToldAgainstTheHubs()
        {
            List<LinkClient> clients = new();
            try
            {
                ScriptedHub.Route route = RouteOfTheScene(clients, out _);
                yield return OpenWindow();
                Settle();
                Assert.That(Q("graph-pulses-lamps"), Is.Null, "no asset yet");
                Click("get-pulses-lamps");
                Settle();
                string path = $"{TestAssets.Folder}/pulses-lamps.linkgraph";
                LinkGraphAsset asset = AssetDatabase.LoadAssetAtPath<LinkGraphAsset>(path);
                Assert.That(asset, Is.Not.Null);
                Assert.That(asset.TryRead(out LinkGraph taken, out _, out string problem), Is.True, problem);
                Assert.That(taken.Canonical(), Is.EqualTo(LinkGraph.Parse(Graph).Canonical()), "the hub's graph, without the revision it says of it");
                Assert.That(GraphState, Does.Contain("graph as in the hub"));
                Assert.That(Q("export-pulses-lamps"), Is.Null, "nothing to export");
                string guid = AssetDatabase.AssetPathToGUID(path);

                // The hub's changes: told, and taken into the same asset, which was not changed here.
                (route.GraphText, route.Revision) = (GraphFile(Other, 8), 8);
                Settle();
                Settle();
                Assert.That(GraphState, Does.Contain("hub's graph differs"));
                Click("get-pulses-lamps");
                Settle();
                Assert.That((_asked.Count, AssetDatabase.AssetPathToGUID(path)), Is.EqualTo((0, guid)));
                Assert.That(GraphState, Does.Contain("graph as in the hub"));

                // Changed here, exported, and taken by the hub, which gives it a revision of its own.
                Change(path, Graph);
                Settle();
                Assert.That(GraphState, Does.Contain("changed here"));
                Click("export-pulses-lamps");
                string file = Path.Combine(LinkWindow.TestFolders.files, "pulses-lamps.linkgraph.json");
                Assert.That(LinkGraphFile.TryParse(File.ReadAllText(file), out LinkGraphFile written, out problem), Is.True, problem);
                Assert.That((written.Name, written.Graph.Canonical()), Is.EqualTo(("pulses-lamps", LinkGraph.Parse(Graph).Canonical())));
                Assert.That(GraphState, Does.Contain("exported: Import it"));
                Assert.That(TextOf("link-notice") + _window.rootVisualElement.Q<Label>("link-notice").text, Does.Contain("press Import beside 'pulses-lamps'"));
                (route.GraphText, route.Revision) = (GraphFile(Graph, 9), 9);
                Settle();
                Settle();
                Assert.That(GraphState, Does.Contain("graph as in the hub"));

                // Changed on both sides: replaced only once agreed to.
                (route.GraphText, route.Revision) = (GraphFile(Graph.Replace("remap", "curve"), 10), 10);
                Change(path, Other.Replace("0.3", "0.7"));
                Settle();
                Settle();
                Assert.That(GraphState, Does.Contain("changed here and in the hub"));
                Click("get-pulses-lamps");
                Settle();
                Assert.That(_asked.Single(), Does.Contain("was changed here"));
                Assert.That(GraphState, Does.Contain("graph as in the hub"));

                // Sent, once the hub's user allows it.
                Change(path, Graph);
                Settle();
                Assert.That(GraphState, Does.Contain("changed here"));
                Assert.That((_window.rootVisualElement.Q<Button>("send-pulses-lamps").enabledSelf, _window.rootVisualElement.Q<Button>("send-pulses-lamps").tooltip), Is.EqualTo((false, "This hub does not accept graphs from tools. In its window, in the tab Hub, switch on 'Accept graphs from tools'; or export the graph and import it there")));
                _hub.AcceptsGraphs = true;
                Settle();
                Settle();
                Click("send-pulses-lamps");
                Settle();
                Settle();
                Assert.That(Notice, Does.Contain("the hub works this graph in 'pulses-lamps' now"));
                Assert.That(LinkGraphFile.TryParse(route.GraphText, out LinkGraphFile got, out problem), Is.True, problem);
                Assert.That((got.Name, got.Graph.Canonical(), route.Revision), Is.EqualTo(("pulses-lamps", LinkGraph.Parse(Graph).Canonical(), 11L)));
                Assert.That(GraphState, Does.Contain("graph as in the hub"));
                Assert.That(Q("send-pulses-lamps"), Is.Null, "nothing to send");

                // Refused: told, and still to be sent.
                Change(path, Other);
                Settle();
                _hub.RefusesGraph = "the graph has an error here: missing-field destination.size: no field";
                Click("send-pulses-lamps");
                Settle();
                Assert.That(Notice, Does.Contain("The hub did not take the graph of 'pulses-lamps': the graph has an error here"));
                Assert.That((route.Revision, GraphState.Contains("changed here")), Is.EqualTo((11L, true)));
                _hub.RefusesGraph = null;

                // Changed on both sides: sent only once agreed to.
                (route.GraphText, route.Revision) = (GraphFile(Graph.Replace("remap", "curve"), 12), 12);
                Settle();
                Settle();
                Click("send-pulses-lamps");
                Settle();
                Settle();
                Assert.That(_asked.Last(), Does.Contain("was changed in the hub too"));
                Assert.That((_asked.Count, route.Revision, GraphState.Contains("graph as in the hub")), Is.EqualTo((2, 13L, true)));

                route.GraphText = null;
                route.Revision = 14;
                Settle();
                Click("get-pulses-lamps");
                Settle();
                Assert.That(_window.rootVisualElement.Q<Label>("link-notice").text, Does.Contain("The hub did not give the graph of 'pulses-lamps': the route's schemas are not known yet"));
            }
            finally
            {
                foreach (LinkClient c in clients) c.Dispose();
                if (Directory.Exists(LinkWindow.TestFolders.files)) Directory.Delete(LinkWindow.TestFolders.files, true);
            }
        }

        [UnityTest]
        public IEnumerator ARouteIsRunInTheSceneIntoACopyOfTheChannelTheHubWrites()
        {
            List<LinkClient> clients = new();
            try
            {
                RouteOfTheScene(clients, out ControlChannelHub hub);
                yield return OpenWindow();
                Settle();
                Click("run-pulses-lamps");
                Settle();
                Assert.That(_asked.Single(), Does.Contain("'lamps' is written by the hub").And.Contain("Add a channel 'lamps-local'"));
                Assert.That(Names(hub), Is.EqualTo(new[] { "pulses", "lamps", "lamps-local" }));
                LinkGraphMap map = _window.Model.Maps.Single();
                Assert.That((map.Input, map.Output, AssetDatabase.GetAssetPath(map.GraphAsset)), Is.EqualTo(("pulses", "lamps-local", $"{TestAssets.Folder}/pulses-lamps.linkgraph")));
                Assert.That(map.Problems, Is.Empty, string.Join("; ", map.Problems));

                Click("run-pulses-lamps");
                Settle();
                Assert.That((_asked.Count, _window.Model.Maps.Count), Is.EqualTo((1, 1)), "it runs already");
                Undo.PerformUndo();
                Settle();
                Assert.That(Names(hub), Is.EqualTo(new[] { "pulses", "lamps" }), "one step of Undo");
                Assert.That(_window.Model.Maps, Is.Empty);

                hub.GetComponent<LinkConnection>().ClientName = "Elsewhere";
                _window.DrawNow();
                Assert.That(_window.rootVisualElement.Q<Button>("run-pulses-lamps").enabledSelf, Is.False);
                Assert.That(_window.rootVisualElement.Q<Button>("get-pulses-lamps").enabledSelf, Is.True, "any route's graph may be taken");
            }
            finally
            {
                foreach (LinkClient c in clients) c.Dispose();
            }
        }

        // ------------------------------------------------------------------ problems

        [UnityTest]
        public IEnumerator EachRemedyPutsItsProblemRight()
        {
            ControlChannelHub hub = Scene(new ChannelDeclaration(""), Pulses, Lamps);
            hub.gameObject.AddComponent<LinkChannelShares>().Configure(null, new LinkChannelShares.Row("pulses", 0), new LinkChannelShares.Row("", LinkShareAccess.Readable));
            GameObject child = new("Map");
            child.transform.SetParent(hub.transform, false);
            hub.ReportMissing("gone", hub);
            yield return OpenWindow();
            Assert.That(_window.Problems.Where(p => p.Remedy != null).Select(p => p.Remedy), Is.EquivalentTo(new[] { "Name it 'channel'", "Look again", "Add a connection", "Readable", "Share 'lamps'" }));
            for (int i = 0; i < 8 && _window.Problems.Any(p => p.Remedy != null); i++)
                Click($"problem-{_window.Problems.ToList().FindIndex(p => p.Remedy != null)}-remedy");
            Assert.That(_window.Problems, Is.Empty, string.Join("; ", _window.Problems));
            Assert.That(Names(hub), Is.EqualTo(new[] { "channel", "pulses", "lamps" }));
        }

        /// <summary>What the scripts' reload does to every scene: a pool woken before its hub says there is none until the scene changes.</summary>
        [Test]
        public void AComponentThatWokeBeforeItsHubIsNotAProblem()
        {
            GameObject prefab = new("prefab"), early = new("Pool");
            early.SetActive(false);
            StreamPool pool = early.AddComponent<StreamPool>();
            SerializedObject so = new(pool);
            so.FindProperty("channelName").stringValue = "pulses";
            so.FindProperty("prefab").objectReferenceValue = prefab;
            so.ApplyModifiedPropertiesWithoutUndo();
            early.SetActive(true);
            ControlChannelHub hub = Scene(new ChannelDeclaration("other", ChannelSchemas.EmptyName));
            hub.SceneDefault = true;
            string[] Said() => LinkProblems.Of(LinkSceneModel.Read(), null).Select(p => p.Text).Where(p => p.StartsWith("Pool:")).ToArray();
            Assert.That(pool.Problem, Does.Contain("no hub on this object"));
            Assert.That(Said(), Has.Length.EqualTo(1), "the hub does not declare it");
            hub.Configure(ChannelClockMode.Manual, true, Pulses);
            Assert.That(pool.Problem, Is.Not.Null, "the pool has not looked again");
            Assert.That(Said(), Is.Empty);
        }

        [Test]
        public void ASceneThatGoesElsewhereIsSentToThisHub()
        {
            ControlChannelHub hub = Scene(Pulses);
            LinkConnection c = hub.gameObject.AddComponent<LinkConnection>();
            LinkSceneActions.SetAddress(c, "127.0.0.1:50123");
            Assert.That((c.Hub, c.Address), Is.EqualTo((LinkConnection.HubChoice.Address, "127.0.0.1:50123")));
            Undo.PerformUndo();
            Assert.That(c.Hub, Is.EqualTo(LinkConnection.HubChoice.FirstFound));
        }

        // ------------------------------------------------------------------ a session with no hub

        private static string Session(string owner) => @"{ ""format"": ""sonosthesia-link-hub-session"", ""version"": 2, ""name"": ""T"", ""routes"": [
            { ""name"": ""pulses to lamps"", ""on"": true, ""from"": { ""owner"": """ + owner + @""", ""channel"": ""pulses"", ""schema"": ""empty: x:fixed, level"" },
              ""to"": { ""owner"": """ + owner + @""", ""channel"": ""lamps"", ""schema"": ""empty: x:fixed, size, tint:colour, more"" }, ""graph"": " + Graph + " } ] }";

        [Test]
        public void ASessionIsToldAgainstTheSceneWithNoHub()
        {
            ControlChannelHub hub = Scene(Pulses, Lamps);
            hub.gameObject.AddComponent<LinkConnection>().ClientName = "Stage";
            Assert.That(LinkSessionFile.TryParse(Session("Stage"), out LinkSessionFile s, out string problem), Is.True, problem);
            List<LinkProblem> Check() => LinkSessionFile.Check(LinkSceneModel.Read(), s.Routes[0]);

            Assert.That(Check().Select(p => p.Remedy).Where(r => r != null), Is.EqualTo(new[] { "Share, readable", "Share, writable" }));
            Check().First(p => p.Remedy == "Share, readable").Apply();
            Check().First(p => p.Remedy == "Share, writable").Apply();
            List<LinkProblem> left = Check();
            Assert.That(left.Any(p => !p.IsWarning), Is.False, string.Join("; ", left));
            Assert.That(left.Select(p => p.Text), Has.Some.Contains("the scene has no 'more'"));
            Assert.That(left.Select(p => p.Text), Has.Some.Contains("no-range: n: 'in' is declared, and the field 'level'"));

            LinkSceneModel m = LinkSceneModel.Read();
            LinkSceneActions.SetAccess(m.Find("lamps").Shares, m.Find("lamps").ShareRow, LinkShareAccess.Readable);
            Assert.That(Check().Single(p => !p.IsWarning).Remedy, Is.EqualTo("Both"));

            Assert.That(LinkSessionFile.TryParse(Session("Tutorial"), out s, out _), Is.True);
            Assert.That(Check()[0].Text, Does.Contain("it is between 'Tutorial', and this scene's client name is 'Stage'"));
            Assert.That(LinkSessionFile.TryParse("{}", out _, out problem), Is.False);
            Assert.That(problem, Does.Contain("not a hub session"));
        }

        [UnityTest]
        public IEnumerator TheWindowShowsASessionsRoutesAndSaysWhenItCannotBeRead()
        {
            ControlChannelHub hub = Scene(Pulses, Lamps);
            hub.gameObject.AddComponent<LinkConnection>().ClientName = "Stage";
            string path = Path.Combine(Path.GetTempPath(), $"link-window-{Guid.NewGuid():N}{LinkSessionFile.Extension}");
            File.WriteAllText(path, Session("Stage"));
            try
            {
                yield return OpenWindow();
                _window.ShowSession(path);
                Assert.That(TextOf("link-session"), Does.Contain("pulses to lamps").And.Contain("2 to put right"));
                Click("session-0-0-remedy");
                Assert.That(TextOf("link-session"), Does.Contain("1 to put right"));
            }
            finally
            {
                File.Delete(path);
            }
            _window.DrawNow();
            Assert.That(Q("session-problem"), Is.Not.Null);
            _window.ShowSession("");
            Assert.That(Q("link-session").style.display.value, Is.EqualTo(DisplayStyle.None));
        }

        // ------------------------------------------------------------------ the hub's programs

        [Test]
        public void AHubIsStartedWithTheOptionsChosen()
        {
            Assert.That(LinkHubProcess.Arguments(null, true), Is.EqualTo(new[] { "--local-only" }));
            Assert.That(LinkHubProcess.Arguments("", false), Is.EqualTo(new[] { "--no-session" }));
            Assert.That(LinkHubProcess.Arguments("6 Strikes To Notes", true), Is.EqualTo(new[] { "--local-only", "--hub-session", "6 Strikes To Notes" }));
            Assert.That(LinkHubProcess.WhatToBuild("link-nothing", out bool missing), Does.Contain("Link/hub.sh build"));
            Assert.That(missing, Is.True);
            Assert.That(LinkHubProcess.Sessions(), Has.Member("6 Strikes To Notes"));
        }

        [Test]
        public void VersionsAreComparedAsNumbers()
        {
            Assert.That(LinkHubWatch.IsOlder("0.3", "0.4") && LinkHubWatch.IsOlder("0.9", "0.10"), Is.True);
            Assert.That(LinkHubWatch.IsOlder("0.4", "0.4") || LinkHubWatch.IsOlder("0.5", "0.4") || LinkHubWatch.IsOlder("", "0.4"), Is.False);
        }

        /// <summary>The release hub started from the Editor on a port that is taken, found by the address it prints, and stopped.</summary>
        [UnityTest, Explicit("Starts the release hub: Link/hub.sh build first"), Category("LinkHub")]
        public IEnumerator TheReleaseHubIsStartedReadAndStopped()
        {
            Assert.That(LinkHubProcess.Running, Is.Null, "a hub was started from this Editor already");
            LinkWindow.TestHub = default;
            using System.Net.Sockets.Socket taken = new(System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp);
            taken.Bind(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
            taken.Listen(1);
            int port = ((System.Net.IPEndPoint)taken.LocalEndPoint).Port;
            try
            {
                Assert.That(LinkHubProcess.Start(LinkHubProcess.Headless, LinkHubProcess.Arguments("", true, "--port", port.ToString(), "--no-live", "--no-virtual-port", "--inputs", "-", "--outputs", "-", "--for", "30"), out string problem), Is.True, problem);
                yield return OpenWindow();
                for (double until = EditorApplication.timeSinceStartup + 5; EditorApplication.timeSinceStartup < until && !_window.Hub.IsConnected;)
                {
                    _window.DrawNow();
                    yield return null;
                }
                Assert.That(_window.Hub.IsConnected, Is.True, _window.Hub.Headline + string.Join("\n", LinkHubProcess.Lines));
                Assert.That(LinkHubProcess.Address, Does.StartWith("127.0.0.1:").And.Not.EndWith(":" + port));
                Assert.That(_window.Hub.Address, Is.EqualTo(LinkHubProcess.Address));
                Assert.That(LinkHubProcess.Run(LinkHubProcess.GraphTool, new[] { "check", LinkHubProcess.SessionPath("6 Strikes To Notes") }, out string output), Is.EqualTo(0), output);
            }
            finally
            {
                LinkHubProcess.Stop();
            }
            Assert.That(LinkHubProcess.Running, Is.Null);
        }

        /// <summary>A graph taken from the release hub, sent back changed, and refused with an error: both against a session whose clients are not there.</summary>
        [UnityTest, Explicit("Starts the release hub: Link/hub.sh build first"), Category("LinkHub")]
        public IEnumerator AGraphIsSentToTheReleaseHub()
        {
            Assert.That(LinkHubProcess.Running, Is.Null, "a hub was started from this Editor already");
            LinkWindow.TestHub = default;
            Scene(Pulses, Lamps);
            TestAssets.Begin();
            LinkWindow.TestFolders = (TestAssets.Folder, Path.GetTempPath());
            IEnumerator For(double seconds, Func<bool> done)
            {
                for (double until = EditorApplication.timeSinceStartup + seconds; EditorApplication.timeSinceStartup < until && !done();)
                {
                    _window.DrawNow();
                    yield return null;
                }
            }
            try
            {
                Assert.That(LinkHubProcess.Start(LinkHubProcess.Headless, LinkHubProcess.Arguments("", true, "--hub-session", LinkHubProcess.SessionPath("1 Strike Envelopes"), "--accept-graphs", "--port", "47498", "--no-live", "--no-virtual-port", "--inputs", "-", "--outputs", "-", "--for", "40"), out string problem), Is.True, problem);
                yield return OpenWindow();
                yield return For(8, () => _window.Hub.IsConnected && _window.Hub.View.Routes.Count > 0);
                Assert.That(_window.Hub.View.AcceptsGraphs, Is.True);
                string name = _window.Hub.View.Routes[0].Name;
                long first = _window.Hub.View.Routes[0].Revision;
                yield return For(5, () => Q("get-" + name) != null);
                Click("get-" + name);
                yield return For(5, () => Q("graph-" + name) != null);
                string path = Directory.GetFiles(TestAssets.Folder, "*.linkgraph").Single().Replace('\\', '/');
                Assert.That(AssetDatabase.LoadAssetAtPath<LinkGraphAsset>(path).TryRead(out LinkGraph graph, out LinkGraphFile file, out problem), Is.True, problem);

                // One node more, wired to nothing.
                LinkGraph changed = LinkGraph.Parse(graph.ToText().Replace("\"nodes\": [", "\"nodes\": [ { \"id\": \"fromUnity\", \"type\": \"constant\", \"at\": [0, 600] },"));
                file.Graph = changed;
                LinkMappingGraphs.Rewrite(path, file, "Change");
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                yield return For(5, () => Q("send-" + name) != null);
                Click("send-" + name);
                yield return For(5, () => Notice.Length > 0 && _window.Hub.View.Routes[0].Revision != first && TextOf("graph-of-" + name).Contains("graph as in the hub"));
                Assert.That(Notice, Does.Contain("the hub works this graph"));
                Assert.That(_window.Hub.View.Routes[0].Revision, Is.Not.EqualTo(first));
                Assert.That(TextOf("graph-of-" + name), Does.Contain("graph as in the hub"));
            }
            finally
            {
                LinkHubProcess.Stop();
            }
        }

        // ------------------------------------------------------------------ Play Mode

        [Test]
        public void ATestStreamSaysWhyItCannotBeSent()
        {
            Scene(Pulses);
            Assert.That(LinkTestStream.WhyNot(LinkSceneModel.Read().Find("pulses")), Does.StartWith("Enter Play Mode first"));
            Assert.That(LinkTestStream.Swell(0.5), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(LinkTestStream.Swell(1.0), Is.EqualTo(0f));
        }

        private static void ReadValues(ControlChannel channel, ref float x, ref float highest)
        {
            foreach (int strand in channel.ActiveStrands)
            {
                x = channel.Values(strand)[0];
                highest = Mathf.Max(highest, channel.Values(strand)[1]);
            }
        }

        [UnityTest]
        public IEnumerator InPlayModeATestStreamIsSeenWithItsValuesAndEnds()
        {
            ControlChannelHub made = Scene(Pulses, Lamps);
            made.ClockMode = ChannelClockMode.Unscaled;
            LinkSceneActions.SetRange(made, "pulses", "level", 0f, 4f);
            LinkGraphMap map = new GameObject("Map").AddComponent<LinkGraphMap>();
            map.transform.SetParent(made.transform, false);
            map.Configure("pulses", "lamps", null);
            yield return new EnterPlayMode();
            // The scene was made again: everything is found again.
            yield return OpenWindow();
            LinkSceneModel.Channel pulses = _window.Model.Find("pulses");
            Assert.That(LinkTestStream.WhyNot(_window.Model.Find("lamps")), Does.Contain("written by 'Map'"));
            Assert.That(_window.rootVisualElement.Q<Button>("test-lamps").enabledSelf, Is.False);
            DisplayStyle warning = Q("link-not-playing").style.display.value;
            Click("open-pulses");
            LinkTestStream.Start(pulses, new Dictionary<string, float> { ["x"] = 0.25f });
            float highest = 0f, x = 0f;
            int drawn = 0;
            for (double until = EditorApplication.timeSinceStartup + 4; EditorApplication.timeSinceStartup < until;)
            {
                yield return null;
                _window.DrawNow();
                drawn = Math.Max(drawn, _window.rootVisualElement.Q<LinkStreamBars>().Drawn);
                ReadValues(pulses.Live, ref x, ref highest);
                if (drawn > 0 && pulses.Live.LiveCount == 0) break;
            }
            int live = pulses.Live.LiveCount;
            // A writer released leaves an empty slot in the channel's list.
            int owners = Enumerable.Range(0, pulses.Live.WriterOwnerCount).Count(i => pulses.Live.GetWriterOwner(i) != null);
            yield return new ExitPlayMode();
            Assert.That(warning, Is.EqualTo(DisplayStyle.None), "no warning in Play Mode");
            Assert.That(drawn, Is.EqualTo(1));
            Assert.That(x, Is.EqualTo(0.25f));
            Assert.That(highest, Is.InRange(3.5f, 4f), "to the top of its range");
            Assert.That((live, owners), Is.EqualTo((0, 0)), "ended, and its writer given back");
        }
    }
}
