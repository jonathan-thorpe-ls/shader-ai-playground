using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Channels.Tests
{
    /// <summary>The hub (plan §5.3, M4): names, the scene default, problems, the version, the Inspector.</summary>
    public sealed class ChannelHubTests
    {
        private readonly List<GameObject> _made = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject made in _made)
                if (made != null)
                    Object.DestroyImmediate(made);
            _made.Clear();
        }

        private GameObject Make(string name, Transform parent = null)
        {
            GameObject made = new(name);
            if (parent != null) made.transform.SetParent(parent, false);
            else _made.Add(made);
            return made;
        }

        private ControlChannelHub Hub(GameObject on, params ChannelDeclaration[] rows)
        {
            ControlChannelHub hub = on.AddComponent<ControlChannelHub>();
            hub.Configure(ChannelClockMode.Manual, false, rows);
            return hub;
        }

        [Test]
        public void TheNearestHubThatDeclaresTheNameWins()
        {
            GameObject root = Make("root");
            ControlChannelHub outer = Hub(root, new ChannelDeclaration("a"), new ChannelDeclaration("b"));
            GameObject middle = Make("middle", root.transform);
            ControlChannelHub inner = Hub(middle, new ChannelDeclaration("a"));
            GameObject leaf = Make("leaf", middle.transform);

            Assert.That(ControlChannelHub.TryFind(leaf.transform, "a", out ControlChannel a, out ControlChannelHub hubA), Is.True);
            Assert.That(hubA, Is.SameAs(inner));
            Assert.That(ControlChannelHub.TryFind(leaf.transform, "b", out ControlChannel b, out ControlChannelHub hubB), Is.True);
            Assert.That(hubB, Is.SameAs(outer));
            Assert.That(outer.TryGetChannel("a", out ControlChannel outerA), Is.True);
            Assert.That(a, Is.Not.SameAs(outerA));
            Assert.That(b.Name, Is.EqualTo("b"));
        }

        [Test]
        public void APrefabInstantiatedTwice_EachInstanceFindsItsOwnHub()
        {
            GameObject template = Make("template");
            Hub(template, new ChannelDeclaration("pad"));
            Make("source", template.transform);
            GameObject first = Object.Instantiate(template);
            GameObject second = Object.Instantiate(template);
            _made.Add(first);
            _made.Add(second);

            Assert.That(ControlChannelHub.TryFind(first.transform.Find("source"), "pad", out ControlChannel one, out ControlChannelHub hubOne), Is.True);
            Assert.That(ControlChannelHub.TryFind(second.transform.Find("source"), "pad", out ControlChannel two, out ControlChannelHub hubTwo), Is.True);
            Assert.That(hubOne.gameObject, Is.SameAs(first));
            Assert.That(hubTwo.gameObject, Is.SameAs(second));
            Assert.That(one, Is.Not.SameAs(two));
        }

        [Test]
        public void TheSceneDefaultResolvesWhatNoHubAboveDeclares()
        {
            GameObject fallback = Make("default");
            ControlChannelHub sceneDefault = Hub(fallback, new ChannelDeclaration("shared"));
            sceneDefault.SceneDefault = true;
            GameObject root = Make("root");
            Hub(root, new ChannelDeclaration("local"));
            GameObject leaf = Make("leaf", root.transform);
            GameObject loose = Make("loose");

            Assert.That(ControlChannelHub.TryFind(leaf.transform, "shared", out _, out ControlChannelHub found), Is.True);
            Assert.That(found, Is.SameAs(sceneDefault));
            Assert.That(ControlChannelHub.TryFind(loose.transform, "shared", out _, out found), Is.True);
            Assert.That(found, Is.SameAs(sceneDefault));
            Assert.That(ControlChannelHub.TryFind(leaf.transform, "local", out _, out found), Is.True);
            Assert.That(ControlChannelHub.TryFind(loose.transform, "local", out _, out _), Is.False);
        }

        [Test]
        public void ADisabledHubOrAHubOnAnInactiveObjectDoesNotCount()
        {
            GameObject root = Make("root");
            ControlChannelHub outer = Hub(root, new ChannelDeclaration("a"));
            GameObject middle = Make("middle", root.transform);
            ControlChannelHub inner = Hub(middle, new ChannelDeclaration("a"));
            GameObject leaf = Make("leaf", middle.transform);

            inner.enabled = false;
            Assert.That(ControlChannelHub.TryFind(leaf.transform, "a", out _, out ControlChannelHub found), Is.True);
            Assert.That(found, Is.SameAs(outer));
            outer.enabled = false;
            Assert.That(ControlChannelHub.TryFind(leaf.transform, "a", out _, out _), Is.False);

            outer.enabled = true;
            GameObject hidden = Make("hidden");
            Hub(hidden, new ChannelDeclaration("x"));
            GameObject child = Make("child", hidden.transform);
            hidden.SetActive(false);
            Assert.That(ControlChannelHub.TryFind(child.transform, "x", out _, out _), Is.False);
        }

        [Test]
        public void AChannelExistsAsSoonAsItsHubIsAskedForIt()
        {
            GameObject root = Make("root");
            root.SetActive(false);
            ControlChannelHub hub = root.AddComponent<ControlChannelHub>();
            hub.Configure(ChannelClockMode.Manual, false, new ChannelDeclaration("early"));
            Assert.That(hub.TryGetChannel("early", out ControlChannel channel), Is.True, "Before OnEnable.");
            root.SetActive(true);
            Assert.That(hub.TryGetChannel("early", out ControlChannel same), Is.True);
            Assert.That(same, Is.SameAs(channel), "Enabling does not make the channel again.");
        }

        [Test]
        public void EachProblemIsReportedOnce()
        {
            GameObject root = Make("root");
            ControlChannelHub hub = Hub(root,
                new ChannelDeclaration("dup"),
                new ChannelDeclaration("dup"),
                new ChannelDeclaration("unknown", "no-such-schema"),
                new ChannelDeclaration("bad", addedFields: "x:banana"),
                new ChannelDeclaration("reserved", addedFields: "age"),
                new ChannelDeclaration("a.b"),
                new ChannelDeclaration("rank", whenFull: ChannelFullPolicy.StealLowest, rankingField: "missing"));
            GameObject leaf = Make("leaf", root.transform);
            ChannelBinding binding = new();
            binding.Refresh(leaf.transform, "wanted");
            ControlChannelHub.TryFind(leaf.transform, "wanted", out _, out _);
            Component requester = leaf.transform;
            hub.ReportMissing("wanted", requester);

            IReadOnlyList<string> problems = hub.Problems;
            Assert.That(problems.Count(p => p.Contains("declared twice")), Is.EqualTo(1));
            Assert.That(problems.Count(p => p.Contains("unknown schema 'no-such-schema'")), Is.EqualTo(1));
            Assert.That(problems.Count(p => p.Contains("Channel 'bad'") && p.Contains("not a type")), Is.EqualTo(1));
            Assert.That(problems.Count(p => p.Contains("Channel 'reserved'") && p.Contains("reserved")), Is.EqualTo(1));
            Assert.That(problems.Count(p => p.Contains("'a.b' is not a valid channel name")), Is.EqualTo(1));
            Assert.That(problems.Count(p => p.Contains("Steal Lowest needs a float ranking field")), Is.EqualTo(1));
            Assert.That(problems.Count(p => p.Contains("Channel 'wanted'")), Is.EqualTo(1));
            Assert.That(problems.Single(p => p.Contains("Channel 'wanted'")), Does.Contain("declared: dup, rank"));
            Assert.That(binding.Problem, Does.Contain("not declared by 'root'"));
            Assert.That(hub.TryGetChannel("dup", out _), Is.True, "One bad row does not disable the others.");
            Assert.That(hub.TryGetChannel("rank", out ControlChannel rank), Is.True);
            Assert.That(rank.WhenFull, Is.EqualTo(ChannelFullPolicy.StealOldest));
        }

        [Test]
        public void ASecondSceneDefaultIsReported()
        {
            ControlChannelHub first = Hub(Make("first"), new ChannelDeclaration("x"));
            first.SceneDefault = true;
            ControlChannelHub second = Hub(Make("second"), new ChannelDeclaration("y"));
            second.SceneDefault = true;
            Assert.That(first.Problems.Count(p => p.Contains("more than one scene default")), Is.EqualTo(1));
            Assert.That(second.Problems.Count(p => p.Contains("more than one scene default")), Is.EqualTo(1));
            Assert.That(ControlChannelHub.SceneDefaultOf(first.gameObject.scene), Is.SameAs(first));
        }

        [Test]
        public void ANameNoHubResolvesIsReportedOnTheComponent()
        {
            GameObject loose = Make("loose");
            ChannelBinding binding = new();
            binding.Refresh(loose.transform, "nowhere");
            Assert.That(binding.IsBound, Is.False);
            Assert.That(binding.Problem, Does.Contain("no hub"));
        }

        [Test]
        public void AChangedDeclarationEndsItsStreamsWithReset_TheOthersGoOn()
        {
            GameObject root = Make("root");
            ControlChannelHub hub = Hub(root, new ChannelDeclaration("kept"), new ChannelDeclaration("changed"));
            hub.TryGetChannel("kept", out ControlChannel kept);
            hub.TryGetChannel("changed", out ControlChannel changed);
            ChannelWriter keptWriter = kept.CreateWriter();
            ChannelWriter changedWriter = changed.CreateWriter();
            StreamId keptStream = keptWriter.Begin();
            StreamId changedStream = changedWriter.Begin();
            hub.StepManual(0.0);
            RecordingListener recorder = new();
            changed.AddListener(recorder);

            int version = ControlChannelHub.Version;
            hub.SetDeclarations(new[] { new ChannelDeclaration("kept"), new ChannelDeclaration("changed", tail: 0.5f) });
            Assert.That(ControlChannelHub.Version, Is.GreaterThan(version));
            Assert.That(hub.TryGetChannel("changed", out ControlChannel remade), Is.True);
            Assert.That(remade, Is.Not.SameAs(changed));
            Assert.That(remade.Tail, Is.EqualTo(0.5).Within(1e-6));
            Assert.That(recorder.Calls, Is.EqualTo(new[] { $"end 0 {changedStream} Reset", "free 0" }));
            Assert.That(hub.TryGetChannel("kept", out ControlChannel same), Is.True);
            Assert.That(same, Is.SameAs(kept));
            Assert.That(kept.IsLive(keptStream), Is.True);
        }

        [Test]
        public void TheVersionIsRaisedWhenAHubIsEnabledDisabledOrChanged()
        {
            ControlChannelHub hub = Hub(Make("root"), new ChannelDeclaration("a"));
            int version = ControlChannelHub.Version;
            hub.enabled = false;
            Assert.That(ControlChannelHub.Version, Is.GreaterThan(version));
            version = ControlChannelHub.Version;
            hub.enabled = true;
            Assert.That(ControlChannelHub.Version, Is.GreaterThan(version));
            version = ControlChannelHub.Version;
            hub.MarkChanged();
            Assert.That(ControlChannelHub.Version, Is.GreaterThan(version));
        }

        [Test]
        public void DisablingAHubEndsItsStreamsWithReset()
        {
            ControlChannelHub hub = Hub(Make("root"), new ChannelDeclaration("a"));
            hub.TryGetChannel("a", out ControlChannel channel);
            StreamId id = channel.CreateWriter().Begin();
            hub.StepManual(0.0);
            hub.enabled = false;
            Assert.That(channel.IsActive(id), Is.False);
            Assert.That(channel.Counters.Ended, Is.EqualTo(1));
        }

        [Test]
        public void ARowWithAddedFieldsGivesAChannelWhoseSchemaHasThem()
        {
            ControlChannelHub hub = Hub(Make("root"),
                new ChannelDeclaration("lit", ChannelSchemas.PointerName, "level, hue:color, key:float:fixed", 4, 8, ChannelFullPolicy.StealOldest, tail: 0.25f));
            Assert.That(hub.TryGetChannel("lit", out ControlChannel channel), Is.True);
            Assert.That(channel.Schema.GetHandle("level").Mode, Is.EqualTo(ChannelFieldMode.Changing));
            Assert.That(channel.Schema.GetHandle("hue").Type, Is.EqualTo(ChannelFieldType.Color));
            Assert.That(channel.Schema.GetHandle("key").Mode, Is.EqualTo(ChannelFieldMode.Fixed));
            Assert.That(channel.Schema.HasField("world"), Is.True);
            Assert.That(channel.Capacity, Is.EqualTo(4));
            Assert.That(channel.MaximumCapacity, Is.EqualTo(8));
            Assert.That(channel.WhenFull, Is.EqualTo(ChannelFullPolicy.StealOldest));
            Assert.That(channel.Tail, Is.EqualTo(0.25).Within(1e-6));
            Assert.That(channel.Clock, Is.SameAs(hub));
        }

        [Test]
        public void TheManualClockStampsCommands_AndStepManualSteps()
        {
            ControlChannelHub hub = Hub(Make("root"), new ChannelDeclaration("a"));
            hub.TryGetChannel("a", out ControlChannel channel);
            hub.ManualTime = 3.5;
            StreamId id = channel.CreateWriter().Begin(-0.5);
            hub.StepManual(4.0);
            Assert.That(channel.Begun[0].Time, Is.EqualTo(3.0).Within(1e-12));
            Assert.That(channel.FrameTime, Is.EqualTo(4.0));
            Assert.That(channel.IsLive(id), Is.True);
            hub.EnsureStepped(); // Edit Mode and a manual clock: nothing steps by itself
            Assert.That(channel.StepCount, Is.EqualTo(1));
        }

        [Test]
        public void ADestroyedOwnersStreamsAreEndedBeforeTheStep()
        {
            ControlChannelHub hub = Hub(Make("root"), new ChannelDeclaration("a"));
            hub.TryGetChannel("a", out ControlChannel channel);
            GameObject owner = Make("owner");
            StreamId id = channel.CreateWriter(owner).Begin();
            hub.StepManual(0.0);
            Object.DestroyImmediate(owner);
            hub.StepManual(0.1);
            Assert.That(channel.IsActive(id), Is.False);
            Assert.That(channel.Ended[0].Reason, Is.EqualTo(StreamEndReason.SourceLost));
        }

        [Test]
        public void TheInspectorBuiltFromCodeShowsOneRowPerStrandInUse_TheCapacityAndTheCounters()
        {
            ControlChannelHub hub = Hub(Make("root"),
                new ChannelDeclaration("notes", addedFields: "pitch:fixed, level", tail: 1f),
                new ChannelDeclaration("idle"));
            hub.TryGetChannel("notes", out ControlChannel channel);
            ChannelWriter writer = channel.CreateWriter();
            ChannelFieldHandle pitch = channel.Schema.GetHandle("pitch");
            StreamId[] ids = { writer.Begin(), writer.Begin(), writer.Begin(), writer.Begin() };
            for (int i = 0; i < ids.Length; i++) writer.Set(ids[i], pitch, 60 + i);
            hub.StepManual(0.0);
            writer.End(ids[1]);
            hub.StepManual(0.1);

            ControlChannelHubEditor editor = (ControlChannelHubEditor)UnityEditor.Editor.CreateEditor(hub);
            try
            {
                VisualElement root = editor.CreateInspectorGUI();
                VisualElement notes = root.Q(ControlChannelHubEditor.ChannelPrefix + "notes");
                Assert.That(notes, Is.Not.Null);
                List<Label> rows = notes.Query<Label>().Where(l => l.name.StartsWith(ControlChannelHubEditor.StrandPrefix)).ToList();
                Assert.That(rows.Count, Is.EqualTo(4));
                Assert.That(rows[0].text, Does.StartWith("0  Live  " + ids[0]));
                Assert.That(rows[0].text, Does.Contain("pitch 60"));
                Assert.That(rows[1].text, Does.Contain("Released").And.Contain("ended Released"));
                string summary = notes.Q<Label>(ControlChannelHubEditor.SummaryName).text;
                Assert.That(summary, Does.Contain("capacity 16 of 1024").And.Contain("4 in use").And.Contain("3 live"));
                Assert.That(notes.Q<Label>(ControlChannelHubEditor.CountersName).text, Does.Contain("begun 4, ended 1"));
                Assert.That(root.Q(ControlChannelHubEditor.ChannelPrefix + "idle").Query<Label>()
                    .Where(l => l.name.StartsWith(ControlChannelHubEditor.StrandPrefix)).ToList(), Is.Empty);

                hub.ManualTime = 1.4;
                writer.EndAll();
                hub.StepManual(1.5);
                editor.RefreshNow();
                notes = root.Q(ControlChannelHubEditor.ChannelPrefix + "notes");
                Assert.That(notes.Query<Label>().Where(l => l.name.StartsWith(ControlChannelHubEditor.StrandPrefix)).ToList().Count, Is.EqualTo(3), "Three in their tails.");
            }
            finally
            {
                Object.DestroyImmediate(editor);
            }
        }

        [Test]
        public void TheInspectorShowsTheProblems()
        {
            ControlChannelHub hub = Hub(Make("root"), new ChannelDeclaration("x", "no-such-schema"));
            ControlChannelHubEditor editor = (ControlChannelHubEditor)UnityEditor.Editor.CreateEditor(hub);
            try
            {
                VisualElement root = editor.CreateInspectorGUI();
                List<HelpBox> boxes = root.Q(ControlChannelHubEditor.ProblemsName).Query<HelpBox>().ToList();
                Assert.That(boxes.Count, Is.EqualTo(1));
                Assert.That(boxes[0].text, Does.Contain("no-such-schema"));
            }
            finally
            {
                Object.DestroyImmediate(editor);
            }
        }
    }
}
