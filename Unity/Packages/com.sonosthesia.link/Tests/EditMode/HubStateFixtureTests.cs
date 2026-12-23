using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Json;
using Sonosthesia.Midi;

namespace Sonosthesia.Link.Tests
{
    /// <summary>
    /// The scripted hub's <c>hub/state</c>, leaf by leaf, against <c>Link/Specs/Fixtures/hubstate</c>
    /// (Channels.md §4). The hub is held to the same file by <c>hub_state_fixture.rs</c>, so that
    /// what is tested against the scripted hub (<see cref="LinkHubView"/>, the hub's panel) is
    /// tested against the tree the hub writes.
    /// </summary>
    public sealed class HubStateFixtureTests
    {
        [Test]
        public void TheScriptedHubWritesTheTreeOfTheFixture()
        {
            JsonObject rig = (JsonObject)JsonText.Parse(File.ReadAllText(Path.Combine(LinkFixtures.Folder, "hubstate", "bars.json")));
            JsonObject me = Map(rig, "peer"), route = Map(rig, "route"), output = Map(rig, "noteOutput");
            Assert.That(Text(me, "kind"), Is.EqualTo("engine"), "what a Unity client says it is");

            ManualMidiClock clock = new(10_000_000);
            ScriptedHub hub = new(clock, Text(rig, "hub")) { PublishesHubState = true };
            using LinkClient client = new(new LinkClientSettings { Name = Text(me, "name"), Application = Text(me, "application") }, hub, clock);
            LinkStateFeed state = client.SubscribeState("hub/state");
            void Step()
            {
                for (int i = 0; i < 4; i++)
                {
                    hub.Pump();
                    client.Update();
                }
                hub.Pump();
            }

            client.SetDescription(List(me, "about").Select(p => new KeyValuePair<string, string>((string)((List<object>)p)[0], (string)((List<object>)p)[1])).ToList());
            client.ConnectTo(new LinkHubAddress("scripted"));
            Step();
            Assert.That(client.State, Is.EqualTo(LinkConnectionState.Connected), client.LastProblem);
            foreach (JsonObject c in List(rig, "channels").Cast<JsonObject>())
                client.ShareChannel(Text(c, "name"), Description(c));
            Step();
            ScriptedHub.Feed from = hub.FindChannel(Text(me, "name"), Text(route, "from")), to = hub.FindChannel(Text(me, "name"), Text(route, "to"));
            hub.AddRoute(from, to, name: Text(route, "name"));
            hub.DemandAll(from);
            hub.AddNoteOutput(Text(output, "name"), Text(output, "port"), Text(output, "mode"));
            Step();

            Dictionary<string, object> expected = Map(rig, "leaves").ToDictionary(l => l.Key.Replace("<peer>", hub.PeerIdOf(Text(me, "name")).ToString()), l => l.Value);
            Dictionary<string, LinkValue> found = new();
            Collect(state.Root, found);
            Assert.That(found.Keys, Is.EquivalentTo(expected.Keys));
            foreach ((string path, object want) in expected)
            {
                LinkValue value = found[path];
                switch (want)
                {
                    case "<text>": Assert.That(value.Type, Is.EqualTo(LinkValueType.Text), path); break;
                    case "<int>": Assert.That(value.Type, Is.EqualTo(LinkValueType.Int), path); break;
                    default: Assert.That(value, Is.EqualTo(Value(want)), path); break;
                }
            }

            Dictionary<string, object> actions = Map(rig, "actions").ToDictionary(l => l.Key, l => l.Value);
            Dictionary<string, List<string>> takes = new();
            CollectActions(state.Root, takes);
            Assert.That(takes.Keys, Is.EquivalentTo(actions.Keys), "the nodes that take an action");
            foreach ((string path, object want) in actions) Assert.That(takes[path], Is.EqualTo((List<object>)want), path);
        }

        private static JsonObject Map(JsonObject d, string key) => (JsonObject)d[key];
        private static List<object> List(JsonObject d, string key) => (List<object>)d[key];
        private static string Text(JsonObject d, string key) => (string)d[key];

        private static LinkValue Value(object v) => v switch
        {
            string s => LinkValue.Of(s),
            bool b => LinkValue.Of(b),
            double d when d == System.Math.Floor(d) => LinkValue.Of((long)d),
            _ => throw new System.FormatException($"the fixture has no value of type {v?.GetType()}")
        };

        private static LinkChannelDescription Description(JsonObject c)
        {
            LinkChannelDescription d = new()
            {
                Access = Text(c, "access") switch { "r" => LinkAccess.Readable, "w" => LinkAccess.Writable, _ => LinkAccess.Both },
                Streams = 16,
                Schema = Text(c, "schema")
            };
            foreach (List<object> f in List(c, "fields").Cast<List<object>>())
                d.Fields.Add(new LinkChannelField((string)f[0], System.Enum.Parse<LinkFieldType>((string)f[1], true), System.Enum.Parse<LinkFieldMode>((string)f[2], true)));
            return d;
        }

        private static void CollectActions(LinkStateNode node, Dictionary<string, List<string>> into)
        {
            if (node.Actions.Count > 0) into.Add(node.Path, node.Actions.ToList());
            foreach (LinkStateNode child in node.Children) CollectActions(child, into);
        }

        /// <summary>The tree's leaves: every node with a value.</summary>
        private static void Collect(LinkStateNode node, Dictionary<string, LinkValue> into)
        {
            if (!node.Value.IsNothing) into.Add(node.Path, node.Value);
            foreach (LinkStateNode child in node.Children) Collect(child, into);
        }
    }
}
