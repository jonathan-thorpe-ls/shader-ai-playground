using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Link.Graph;
using Sonosthesia.Link.Tests;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using P1 = Sonosthesia.Link.Demos.Editor.LinkPhase1Builder;
using P2 = Sonosthesia.Link.Demos.Editor.LinkPhase2Builder;
using P3 = Sonosthesia.Link.Demos.Editor.LinkPhase3Builder;

namespace Sonosthesia.Link.SceneTests
{
    /// <summary>
    /// Link Phase 4 M12: the eighteen scenes of phases 1 to 3 against the hub of protocol 0.3, in
    /// release, each played 4 s in Play Mode:
    /// <list type="bullet">
    /// <item>Phase 1's with the hub's test pattern, and the mock of Live for <c>6 Mock Session</c>;</item>
    /// <item>Phase 2's with the mock of Live;</item>
    /// <item>Phase 3's with the test pattern and the scene's hub session as Phase 3 wrote it
    /// (version 1, routes of assignments), which the hub reads as graphs.</item>
    /// </list>
    /// Each of the scene's connections must be connected with no problem. For a session, it must
    /// load with no error, each route must be of the earlier form, and each route whose two ends
    /// are this scene's clients or the hub's must be bound, with no error. Needs
    /// <c>cargo build --release -p link-hub -p link-mock</c>. A report line per scene goes to
    /// <c>Temp/LinkPerformance</c>.
    /// </summary>
    [Explicit, Category(LinkProbe.Category)]
    public sealed class LinkEarlierScenesTests
    {
        public static IEnumerable<TestCaseData> Scenes()
        {
            foreach (string name in P1.SceneNames)
                yield return new TestCaseData(1, name).Returns(null).SetName($"Phase1 {name}");
            foreach (string name in P2.SceneNames)
                yield return new TestCaseData(2, name).Returns(null).SetName($"Phase2 {name}");
            foreach (string name in P3.SceneNames)
                yield return new TestCaseData(3, name).Returns(null).SetName($"Phase3 {name}");
        }

        private static string ScenePath(int phase, string name) =>
            phase == 1 ? P1.ScenePath(name) : phase == 2 ? P2.ScenePath(name) : P3.ScenePath(name);

        /// <summary>The name the connection's client gives the hub: its own, or the product's.</summary>
        private static string Named(LinkConnection c) => string.IsNullOrEmpty(c.ClientName) ? Application.productName : c.ClientName;

        [UnityTest]
        [TestCaseSource(nameof(Scenes))]
        public IEnumerator M12_TheSceneWorksAgainstTheHubOf03(int phase, string name)
        {
            string path = ScenePath(phase, name);
            if (!File.Exists(path)) Assert.Ignore($"{path} is not built.");
            if (SceneManager.GetActiveScene().isDirty) Assert.Ignore("The open scene has unsaved changes.");
            // Phase 3's scenes have a session each but 1 Hub Directory, which shows the hub as it is.
            string session = phase == 3 && File.Exists(P3.SessionPath(name)) ? Path.GetFullPath(P3.SessionPath(name)) : null;
            bool mock = phase == 2 || name == P1.MockSession;
            string args = phase == 2 ? "" : "--test-pattern";
            if (session != null) args += $" --no-session --hub-session \"{session}\"";

            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            int port = LinkHubSpikes.FreePort();
            using LinkHubSpikes.HubProcess hub = new(port, args, name: "M12");
            using LinkHubEndToEndTests.MockProcess live = mock ? new LinkHubEndToEndTests.MockProcess(port) : null;
            foreach (LinkConnection c in Object.FindObjectsByType<LinkConnection>(FindObjectsInactive.Include))
            {
                c.Hub = LinkConnection.HubChoice.Address;
                c.Address = $"127.0.0.1:{port}";
            }

            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            LinkConnection[] connections = Object.FindObjectsByType<LinkConnection>(FindObjectsInactive.Exclude);
            float start = Time.realtimeSinceStartup;
            while (connections.Any(c => c.Client == null || !c.Client.IsConnected) && Time.realtimeSinceStartup - start < 6f) yield return null;
            start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 4f) yield return null;

            List<string> problems = new();
            StringBuilder line = new($"M12 {path}: ");
            foreach (LinkConnection c in connections)
            {
                LinkClient client = c.Client;
                bool connected = client != null && client.IsConnected;
                line.Append($"'{Named(c)}' {(connected ? "connected" : "not connected")} to {client?.HubName}; ");
                if (!connected) problems.Add($"'{Named(c)}' not connected: {client?.LastProblem}");
                else if (!string.IsNullOrEmpty(client.LastProblem)) problems.Add($"'{Named(c)}': {client.LastProblem}");
            }
            foreach (LinkStateMirror m in Object.FindObjectsByType<LinkStateMirror>(FindObjectsInactive.Exclude))
            {
                line.Append($"mirror {(m.IsCurrent ? "current" : "not current")}; ");
                if (mock && !m.IsCurrent) problems.Add($"the mirror '{m.name}' is not current");
            }
            string summary = hub.Summary();
            HashSet<string> clients = new(connections.Select(Named));
            yield return new ExitPlayMode();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            if (session != null)
            {
                Assert.That(summary, Is.Not.Empty, "the hub's summary");
                LinkJsonObject channels = (LinkJsonObject)((LinkJsonObject)LinkJson.Parse(summary))["channels"];
                LinkJsonObject loaded = channels["session"] as LinkJsonObject;
                Assert.That(loaded, Is.Not.Null, "a session loaded");
                if (System.Convert.ToDouble(loaded["errors"]) != 0) problems.Add($"the session has {loaded["errors"]} errors");
                int bound = 0, routes = 0;
                foreach (object o in (List<object>)channels["routes"])
                {
                    LinkJsonObject r = (LinkJsonObject)o;
                    LinkJsonObject route = (LinkJsonObject)r["route"];
                    string routeName = route["name"] as string;
                    routes++;
                    if (r["form"] as string != "mapping") problems.Add($"route '{routeName}' is of the form '{r["form"]}', not the earlier one");
                    if (((List<object>)r["errors"]).Count > 0) problems.Add($"route '{routeName}' has errors: {LinkJson.Write(r["errors"])}");
                    string Owner(string end) => (route[end] as LinkJsonObject)?["owner"] as string ?? "";
                    bool ours = (clients.Contains(Owner("from")) || Owner("from") == "hub") && (clients.Contains(Owner("to")) || Owner("to") == "hub");
                    bool isBound = r["bound"] is bool b && b;
                    if (isBound) bound++;
                    else if (ours) problems.Add($"route '{routeName}' ({Owner("from")} to {Owner("to")}) is not bound");
                }
                line.Append($"session '{loaded["name"]}', {routes} routes of the earlier form, {bound} bound");
            }
            LinkProbe.Report(line.ToString());
            Assert.That(problems, Is.Empty, string.Join("; ", problems) + "\n" + line);
        }
    }
}
