using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using Sonosthesia.Link.Demos;
using Sonosthesia.Link.Tests;
using Sonosthesia.Midi;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Builder = Sonosthesia.Link.Demos.Editor.LinkPhase2Builder;
using Object = UnityEngine.Object;

namespace Sonosthesia.Link.SceneTests
{
    /// <summary>
    /// The scene tests of Link Phase 2 (plan §5.11, §5.12). Each opens its scene additively, gives
    /// its connection a scripted hub that publishes a tree of LiveSession's form, and drives it
    /// frame by frame. A scene that has not been generated, or that is open in the Editor, is
    /// reported as ignored. The explicit test runs the release hub and the mock on a session
    /// fixture.
    /// </summary>
    public sealed class LinkPhase2SceneTests
    {
        private const float Frame = 1f / 60f;
        private Scene _scene;
        private readonly List<Object> _made = new();
        private ScriptedHub _hub;
        private LinkConnection _connection;

        [TearDown]
        public void TearDown()
        {
            if (_scene.IsValid() && _scene.isLoaded)
                EditorSceneManager.CloseScene(_scene, true);
            _scene = default;
            foreach (Object made in _made)
                if (made != null) Object.DestroyImmediate(made);
            _made.Clear();
        }

        private void Open(string name)
        {
            string path = Builder.ScenePath(name);
            if (!File.Exists(path))
                Assert.Ignore($"{path} has not been generated: run Sonosthesia/Link/Phase 2/Create All.");
            if (SceneManager.GetSceneByPath(path).isLoaded)
                Assert.Ignore($"{path} is open in the Editor.");
            _scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        }

        private T[] All<T>() where T : Component =>
            _scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

        private T One<T>() where T : Component
        {
            T[] found = All<T>();
            Assert.That(found.Length, Is.EqualTo(1), $"one {typeof(T).Name} in the scene");
            return found[0];
        }

        private void UseScriptedHub()
        {
            _connection = One<LinkConnection>();
            _hub = new ScriptedHub();
            _connection.ScriptedHub = _hub;
            _connection.ConnectInEditMode = true;
            _connection.Restart();
        }

        private void Step(int frames = 1)
        {
            for (int i = 0; i < frames; i++)
            {
                _connection.Tick();
                MidiInputComponent.AdvanceEditFrame();
            }
        }

        /// <summary>A tree written by path: each node declared with its ancestors, parents first.</summary>
        private sealed class Tree
        {
            private readonly Dictionary<string, uint> _ids = new();
            public readonly List<LinkRecord> Records = new();

            public uint Id(string path)
            {
                if (_ids.TryGetValue(path, out uint id)) return id;
                int slash = path.LastIndexOf('/');
                uint parent = slash < 0 ? 0 : Id(path.Substring(0, slash));
                id = (uint)_ids.Count + 1;
                _ids[path] = id;
                Records.Add(LinkRecord.Declare(id, parent, slash < 0 ? path : path.Substring(slash + 1)));
                return id;
            }

            public Tree Set(string path, LinkValue value)
            {
                Records.Add(LinkRecord.Set(Id(path), value));
                return this;
            }

            public Tree Actions(string path, params string[] actions)
            {
                Records.Add(LinkRecord.ActionsOf(Id(path), actions));
                return this;
            }

            public LinkRecord Change(string path, LinkValue value) => LinkRecord.Set(_ids[path], value);
        }

        private static LinkValue F(double v) => LinkValue.Of(v);
        private static LinkValue I(long v) => LinkValue.Of(v);
        private static LinkValue B(bool v) => LinkValue.Of(v);
        private static LinkValue T(string v) => LinkValue.Of(v);

        // ------------------------------------------------------------------ every scene

        [TestCaseSource(typeof(Builder), nameof(Builder.SceneNames))]
        public void EachSceneIsWholeAndConnectsToTheScriptedHub(string name)
        {
            Open(name);
            foreach (MonoBehaviour behaviour in All<MonoBehaviour>())
                Assert.That(behaviour, Is.Not.Null, "a missing script");
            Assert.That(One<LinkSceneStatus>().Caption, Does.StartWith(name));
            LinkConnection connection = One<LinkConnection>();
            Assert.That(connection.Hub, Is.EqualTo(LinkConnection.HubChoice.FirstFound), "the first hub found, unless set");
            Assert.That(connection.ConnectInEditMode, Is.False, "Edit Mode makes no connection unless told");
            UseScriptedHub();
            Step(4);
            Assert.That(_connection.Client.IsConnected, Is.True, _connection.Client.LastProblem);
        }

        // ------------------------------------------------------------------ 1 Live Session

        [Test]
        public void LiveSession_ATriggeredClipCountsDownAndTheClipThatPlaysStopsItsTrack()
        {
            Open(Builder.LiveSession);
            UseScriptedHub();
            ScriptedHub.Feed state = _hub.AddFeed(Builder.StateFeed, LinkFeedKind.State, takesCommands: true);
            ScriptedHub.Feed time = _hub.AddFeed(Builder.TimeFeed, LinkFeedKind.Time);
            Tree tree = new Tree()
                .Set("song/tempo", F(120)).Actions("tracks/0", "stop")
                .Set("tracks/0/name", T("Bass")).Set("tracks/0/colour", LinkValue.Colour(255, 148, 166, 255)).Set("tracks/0/mute", B(false))
                .Actions("tracks/0/clips/0", "launch")
                .Set("tracks/0/clips/0/has_clip", B(true)).Set("tracks/0/clips/0/name", T("Line"))
                .Set("tracks/0/clips/0/playing", B(false)).Set("tracks/0/clips/0/triggered", B(false)).Set("tracks/0/clips/0/start_beat", default);
            _hub.PublishSnapshot(state, 1, tree.Records.ToArray());
            _hub.CommandHandler = _ => new LinkCommandResult { Status = LinkCommandStatus.Done };
            long t0 = _hub.Clock.Now;
            LinkSegment a = new(t0, 0.0, 120.0, 0.0, 4, 4, LinkSegmentFlags.Playing);
            _hub.PublishTime(time, a);
            Step(4);
            LinkSessionGrid grid = One<LinkSessionGrid>();
            LinkClock clock = One<LinkClock>();
            clock.Evaluate(a.TimeOf(6.0));
            grid.Refresh(0f);
            Assert.That(grid.LabelOf(0, 0), Is.EqualTo("Line"));

            _hub.PublishChanges(state, 2, tree.Change("tracks/0/clips/0/triggered", B(true)), tree.Change("tracks/0/clips/0/start_beat", F(8.0)));
            Step(2);
            clock.Evaluate(a.TimeOf(6.0));
            grid.Refresh(0f);
            Assert.That(grid.LabelOf(0, 0), Is.EqualTo("Line\nin 2.0"), "two beats to its start beat");

            _hub.PublishChanges(state, 3, tree.Change("tracks/0/clips/0/triggered", B(false)), tree.Change("tracks/0/clips/0/start_beat", default),
                tree.Change("tracks/0/clips/0/playing", B(true)));
            Step(2);
            grid.Refresh(0f);
            Assert.That(grid.LabelOf(0, 0), Is.EqualTo("Line"));
            Assert.That(grid.Press(new Ray(grid.CellPosition(0, 0) + Vector3.back * 5f, Vector3.forward)), Is.True);
            grid.Release();
            Step(2);
            Assert.That(_hub.Commands.Count, Is.EqualTo(1));
            Assert.That(_hub.Commands[0].Command.IsCall, Is.True);
            Assert.That(_hub.Commands[0].Command.Action, Is.EqualTo("stop"), "a click on the clip that plays stops its track");
            Assert.That(_hub.Commands[0].Command.Node, Is.EqualTo(tree.Id("tracks/0")));
        }

        // ------------------------------------------------------------------ 2 Live Time

        [Test]
        public void LiveTime_TheSourceAndTheSongAreShownBesideTheTime()
        {
            Open(Builder.LiveTime);
            UseScriptedHub();
            ScriptedHub.Feed state = _hub.AddFeed(Builder.StateFeed, LinkFeedKind.State);
            Step(4);
            LinkSourceView view = One<LinkSourceView>();
            view.Refresh();
            Assert.That(view.SourceText, Does.StartWith("No source"));

            Tree tree = new Tree()
                .Set("source/form", T("script")).Set("source/live", T("11.3.22")).Set("source/buffer", I(512)).Set("source/output_offset", F(11.81))
                .Set("song/quantisation", I(4)).Set("names/quantisation/4", T("1 Bar"))
                .Set("song/loop", B(true)).Set("song/loop_start", F(0)).Set("song/loop_length", F(16))
                .Set("song/root", I(2)).Set("song/scale", T("Dorian"))
                .Set("song/locators/0/name", T("Verse")).Set("song/locators/0/beat", F(0))
                .Set("song/locators/1/name", T("Chorus")).Set("song/locators/1/beat", F(32));
            _hub.PublishSnapshot(state, 1, tree.Records.ToArray());
            Step(2);
            view.Refresh();
            Assert.That(view.SourceText, Does.StartWith("Told by script, Live 11.3.22"));
            Assert.That(view.SourceText, Does.Contain("Audio buffer 512 samples"));
            Assert.That(view.SourceText, Does.Contain("11.81 ms after the beat"));
            Assert.That(view.SongText, Does.Contain("Launch quantisation 1 Bar"));
            Assert.That(view.SongText, Does.Contain("Loop from beat 0 to 16"));
            Assert.That(view.SongText, Does.Contain("Scale D Dorian"));
            Assert.That(view.SongText, Does.Contain("Locators: Verse at beat 0, Chorus at beat 32"));

            _hub.PublishChanges(state, 2, tree.Change("song/loop", B(false)), tree.Change("source/buffer", default));
            Step(2);
            view.Refresh();
            Assert.That(view.SongText, Does.Contain("Loop off"));
            Assert.That(view.SourceText, Does.Contain("Audio buffer not known"));
        }

        // ------------------------------------------------------------------ 3 Clip Notes

        [Test]
        public void ClipNotes_ATriggeredClipComesInFromItsStartAndItsNotesLightAsTheySound()
        {
            Open(Builder.ClipNotes);
            UseScriptedHub();
            ScriptedHub.Feed state = _hub.AddFeed(Builder.StateFeed, LinkFeedKind.State);
            ScriptedHub.Feed time = _hub.AddFeed(Builder.TimeFeed, LinkFeedKind.Time);
            // A MIDI track with a looping clip of 4 beats, two notes; an audio track, which has no lane.
            Tree tree = new Tree()
                .Set("source/output_offset", F(0))
                .Set("tracks/0/name", T("Bass")).Set("tracks/0/type", T("midi")).Set("tracks/0/colour", LinkValue.Colour(255, 148, 166, 255))
                .Set("tracks/0/playing_slot", I(-1)).Set("tracks/0/fired_slot", I(-1))
                .Set("tracks/0/clips/0/notes", default).Set("tracks/0/clips/0/start_beat", default)
                .Set("tracks/0/clips/0/looping", B(true)).Set("tracks/0/clips/0/loop_start", F(0)).Set("tracks/0/clips/0/loop_end", F(4))
                .Set("tracks/0/clips/0/length", F(4))
                .Set("tracks/1/name", T("Drums")).Set("tracks/1/type", T("audio")).Set("tracks/1/playing_slot", I(-1)).Set("tracks/1/fired_slot", I(-1));
            _hub.PublishSnapshot(state, 1, tree.Records.ToArray());
            long t0 = _hub.Clock.Now;
            LinkSegment a = new(t0, 0.0, 120.0, 0.0, 4, 4, LinkSegmentFlags.Playing);
            _hub.PublishTime(time, a);
            Step(4);
            LinkClipNotes notes = One<LinkClipNotes>();
            LinkClock clock = One<LinkClock>();
            clock.Evaluate(a.TimeOf(1.0));
            notes.Refresh();
            Assert.That(notes.Lanes, Is.EqualTo(1), "a lane per MIDI track");
            Assert.That(notes.LaneText(0), Is.EqualTo("Bass"));
            Assert.That(notes.ShownNotes, Is.EqualTo(0), "no clip plays or is triggered: Live tells no notes");

            // Triggered at beat 1 to start at beat 4: its notes come in three beats ahead.
            float[] two = { 48, 0, 1, 100, 0, 52, 2, 1, 90, 0 };
            _hub.PublishChanges(state, 2, tree.Change("tracks/0/fired_slot", I(0)), tree.Change("tracks/0/clips/0/start_beat", F(4.0)),
                tree.Change("tracks/0/clips/0/notes", LinkValue.Of(two)));
            Step(2);
            clock.Evaluate(a.TimeOf(1.0));
            notes.Refresh();
            Assert.That(notes.ShownNotes, Is.EqualTo(3), "beats 3, 5 and 7 ahead, within eight");
            Assert.That(notes.BeatsAheadOf(0), Is.EqualTo(3.5f).Within(1e-3f), "the first note's middle, three and a half beats ahead");
            Assert.That(notes.SoundingNotes, Is.EqualTo(0));

            // It plays from beat 4: at 4.5 its first note sounds, half a beat into the clip.
            _hub.PublishChanges(state, 3, tree.Change("tracks/0/fired_slot", I(-1)), tree.Change("tracks/0/clips/0/start_beat", default),
                tree.Change("tracks/0/playing_slot", I(0)));
            Step(2);
            clock.Evaluate(a.TimeOf(4.5));
            notes.Refresh();
            Assert.That(notes.PositionOf(0), Is.EqualTo(0.5).Within(1e-6));
            Assert.That(notes.SoundingNotes, Is.EqualTo(1));
            Assert.That(notes.SoundingIn(0), Is.EqualTo(1));

            // A loop later, the same; between the notes, none sounds.
            clock.Evaluate(a.TimeOf(8.5));
            notes.Refresh();
            Assert.That(notes.PositionOf(0), Is.EqualTo(0.5).Within(1e-6));
            Assert.That(notes.SoundingNotes, Is.EqualTo(1));
            clock.Evaluate(a.TimeOf(9.5));
            notes.Refresh();
            Assert.That(notes.SoundingNotes, Is.EqualTo(0));

            // The offset to Live's output moves the beat that sounds back: 250 ms at 120 is half a beat.
            _hub.PublishChanges(state, 4, tree.Change("source/output_offset", F(250)));
            Step(2);
            clock.Evaluate(a.TimeOf(9.0));
            notes.Refresh();
            Assert.That(notes.SoundingBeat, Is.EqualTo(8.5).Within(1e-6));
            Assert.That(notes.SoundingNotes, Is.EqualTo(1), "beat 8.5 is in the first note");
        }

        // ------------------------------------------------------------------ 4 Live Latency

        [Test]
        public void LiveLatency_ACommandToItsEffectIsTimedWhenTheStateTellsIt()
        {
            Open(Builder.LiveLatency);
            UseScriptedHub();
            ScriptedHub.Feed state = _hub.AddFeed(Builder.StateFeed, LinkFeedKind.State, takesCommands: true);
            Tree tree = new Tree().Set(Builder.EffectNode, B(false));
            _hub.PublishSnapshot(state, 1, tree.Records.ToArray());
            _hub.CommandHandler = _ => new LinkCommandResult { Status = LinkCommandStatus.Done };
            Step(4);
            LinkEffectProbe effect = One<LinkEffectProbe>();
            LinkLatencyView view = One<LinkLatencyView>();
            effect.Tick(5f);
            Assert.That(effect.Sent, Is.EqualTo(1));
            Step(2);
            Assert.That(_hub.Commands.Count, Is.EqualTo(1));
            Assert.That(_hub.Commands[0].Command.Node, Is.EqualTo(tree.Id(Builder.EffectNode)));
            Assert.That(_hub.Commands[0].Command.Value.AsBool, Is.True, "the opposite of its value");
            effect.Tick(0f);
            Assert.That(effect.Seen, Is.EqualTo(0), "nothing until the state tells it");

            Thread.Sleep(5);
            _hub.PublishChanges(state, 2, tree.Change(Builder.EffectNode, B(true)));
            Step(2);
            effect.Tick(0f);
            Assert.That(effect.Seen, Is.EqualTo(1));
            LinkDelaySummary s = effect.Summary();
            Assert.That(s.Count, Is.EqualTo(1));
            Assert.That(s.Median, Is.GreaterThanOrEqualTo(5000), "at least the 5 ms waited");
            view.Refresh();
            Assert.That(view.ValueText(5), Does.Contain("ms median"));
            Assert.That(view.ValueText(4), Does.StartWith("no loop").Or.StartWith("sending"));
        }

        // ------------------------------------------------------------------ on the mock

        /// <summary>
        /// M14: scenes 1 and 3 against the release hub and the mock playing the session fixture
        /// <c>group</c> (LiveSession §8), stepped at 60 Hz in real time: the grid shows its three
        /// tracks, and the triggered chord's three notes light when it starts at beat 8.
        /// </summary>
        [Test]
        [Explicit]
        [Category(LinkProbe.Category)]
        public void M14_ClipNotesLightTheChordTheMockStarts()
        {
            Open(Builder.ClipNotes);
            int port = LinkHubSpikes.FreePort();
            // The fixture from beat 0 rather than 5: the chord, triggered for beat 8, starts 5.3 s
            // after the mock, time enough for the scene to see it triggered.
            string source = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Link", "Specs", "Fixtures", "session", "group.session.json"));
            string fixture = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", "group-from-0.session.json"));
            string text = File.ReadAllText(source);
            Assert.That(text, Does.Contain("\"position\": 5.0"));
            File.WriteAllText(fixture, text.Replace("\"position\": 5.0", "\"position\": 0.0"));
            using LinkHubSpikes.HubProcess hub = new(port);
            using LinkHubEndToEndTests.MockProcess mock = new(port, $"--session \"{fixture}\"");
            _connection = One<LinkConnection>();
            _connection.Hub = LinkConnection.HubChoice.Address;
            _connection.Address = $"127.0.0.1:{port}";
            _connection.ConnectInEditMode = true;
            _connection.Restart();
            LinkClipNotes notes = One<LinkClipNotes>();
            LinkStateMirror mirror = One<LinkStateMirror>();
            LinkClock clock = One<LinkClock>();
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            double next = 0;

            bool RunUntil(System.Func<bool> done, double seconds)
            {
                double until = watch.Elapsed.TotalSeconds + seconds;
                while (watch.Elapsed.TotalSeconds < until)
                {
                    double now = watch.Elapsed.TotalSeconds;
                    if (now < next)
                    {
                        Thread.Sleep(1);
                        continue;
                    }
                    next = now + Frame;
                    Step();
                    clock.Evaluate();
                    notes.Refresh();
                    if (done()) return true;
                }
                return false;
            }

            Assert.That(RunUntil(() => mirror.IsCurrent && clock.HasTime && notes.Lanes > 0 && notes.ShownNotes > 0, 5), Is.True, _connection.Client.LastProblem);
            Assert.That(notes.Lanes, Is.EqualTo(2), "Piano and Pad; Keys is a group");
            Assert.That(notes.LaneText(0), Is.EqualTo("Piano"));
            Assert.That(notes.SoundingIn(1), Is.EqualTo(1), "the pad's one long note sounds");
            Assert.That(notes.SoundingIn(0), Is.EqualTo(0), () => $"the chord is triggered, not yet playing: beat {clock.Beat:0.00}, piano playing {mirror.Find("tracks/1/playing_slot")?.Value} fired {mirror.Find("tracks/1/fired_slot")?.Value} start {mirror.Find("tracks/1/clips/0/start_beat")?.Value}");
            Assert.That(RunUntil(() => notes.SoundingIn(0) == 3, 8), Is.True,
                () => $"the chord never sounded: beat {clock.Beat:0.00}, piano playing slot {mirror.Find("tracks/1/playing_slot")?.Value}\nmock:\n" +
                      string.Join("\n", mock.Output.TakeLast(20)));
            double beat = notes.SoundingBeat;
            Assert.That(beat, Is.GreaterThanOrEqualTo(8.0), "from its start beat");
            Assert.That(notes.PositionOf(0), Is.EqualTo(beat - 8.0).Within(0.05), "counted from the start beat it was triggered with");
            LinkProbe.Report(System.FormattableString.Invariant(
                $"M14 scene 3 against the release hub and the mock on group.session.json: the chord lit at beat {beat:0.000}, {notes.ShownNotes} notes shown"));
        }
    

        /// <summary>
        /// M15: scene 4 against a hub that Live is connected to, named by the environment variable
        /// <c>LINK_LIVE_HUB</c> (an address, as 127.0.0.1:47400), stepped at 60 Hz in real time for
        /// 30 s: the loop through a track of Live and a command to its effect, with the client's
        /// own delays. Ignored without the variable. The hub runs with --inputs "Link Hub"
        /// --outputs "Link Hub", and a MIDI track of Live takes the hub's port as input (monitor In)
        /// and sends to it (Demos §4). Sets <c>tracks/0/mute</c> back and forth, and leaves it off.
        /// </summary>
        [Test]
        [Explicit]
        [Category(LinkProbe.Category)]
        public void M15_TheDelaysThroughLive()
        {
            string address = System.Environment.GetEnvironmentVariable("LINK_LIVE_HUB");
            if (string.IsNullOrEmpty(address)) Assert.Ignore("No LINK_LIVE_HUB: the address of a hub that Live is connected to.");
            string note = System.Environment.GetEnvironmentVariable("LINK_LIVE_NOTE") ?? "";
            Open(Builder.LiveLatency);
            _connection = One<LinkConnection>();
            _connection.Hub = LinkConnection.HubChoice.Address;
            _connection.Address = address;
            _connection.ConnectInEditMode = true;
            _connection.Restart();
            LinkLoopProbe loop = One<LinkLoopProbe>();
            LinkEffectProbe effect = One<LinkEffectProbe>();
            LinkLatencyView view = One<LinkLatencyView>();
            LinkStateMirror mirror = One<LinkStateMirror>();
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            double next = 0;
            var rows = new List<LinkDelaySummary>[LinkLatencyView.Rows];
            for (int i = 0; i < rows.Length; i++) rows[i] = new List<LinkDelaySummary>();
            double nextSecond = 1;

            void RunFor(double seconds)
            {
                double until = watch.Elapsed.TotalSeconds + seconds;
                while (watch.Elapsed.TotalSeconds < until)
                {
                    double now = watch.Elapsed.TotalSeconds;
                    if (now < next)
                    {
                        Thread.Sleep(1);
                        continue;
                    }
                    next = now + Frame;
                    Step();
                    loop.Tick(Frame);
                    effect.Tick(Frame);
                    if (now >= nextSecond)
                    {
                        nextSecond = now + 1;
                        view.Refresh();
                        for (int i = 0; i < 4; i++)
                            if (view.Shown(i).Count > 0) rows[i].Add(view.Shown(i));
                    }
                }
            }

            RunFor(2);
            Assert.That(_connection.Client.IsConnected, Is.True, _connection.Client.LastProblem);
            Assert.That(mirror.IsCurrent, Is.True, "live/state from Live");
            RunFor(30);
            effect.Probing = false;
            RunFor(1.5);
            if (mirror.Find(Builder.EffectNode)?.Value.AsBool == true) mirror.Set(Builder.EffectNode, LinkValue.Of(false));
            RunFor(0.5);
            view.Refresh();

            LinkDelaySummary l = loop.Summary(), e = effect.Summary();
            string Of(LinkDelaySummary s) => System.FormattableString.Invariant($"median {s.Median / 1000.0:0.000} ms, p99 {s.P99 / 1000.0:0.000} ms, worst {s.Worst / 1000.0:0.000} ms over {s.Count}");
            string Seconds(List<LinkDelaySummary> list) => list.Count == 0 ? "no sample" : System.FormattableString.Invariant(
                $"median of the medians {list.Select(x => x.Median).OrderBy(x => x).ElementAt(list.Count / 2) / 1000.0:0.000} ms, highest p99 {list.Max(x => x.P99) / 1000.0:0.000} ms, worst {list.Max(x => x.Worst) / 1000.0:0.000} ms over {list.Sum(x => x.Count)}");
            string through = System.FormattableString.Invariant(
                $"M15 scene 4 through Live for 30 s, stepped at 60 Hz in Edit Mode ({note}): loop {Of(l)} ({loop.Sent} sent, {loop.Returned} back); command to effect {Of(e)} ({effect.Sent} sent, {effect.Seen} seen, {effect.Refused} refused); ");
            string client = System.FormattableString.Invariant(
                $"round trip {Seconds(rows[0])}; age at arrival {Seconds(rows[1])}; age when read {Seconds(rows[2])}; command to its answer {Seconds(rows[3])}; gaps {_connection.Client.Gaps}");
            LinkProbe.Report(through + client);
            Assert.That(effect.Seen, Is.GreaterThan(20), "the command's effect was told");
            Assert.That(loop.Returned, Is.GreaterThan(100), "the notes came back through Live");
        }

        /// <summary>
        /// M16: scene 1 against the hub given by <c>LINK_LIVE_HUB</c> that Live is connected to,
        /// with the transport stopped and clip 0 of track 0 a clip of the test set, stepped at
        /// 60 Hz in real time: the grid is made from Live's session, a click launches the clip
        /// (which starts Live's transport), and a click on it while it plays stops its track at the
        /// next bar. Stops the transport at the end. Ignored without the variable.
        /// </summary>
        [Test]
        [Explicit]
        [Category(LinkProbe.Category)]
        public void M16_TheSessionSceneDrivesLive()
        {
            string address = System.Environment.GetEnvironmentVariable("LINK_LIVE_HUB");
            if (string.IsNullOrEmpty(address)) Assert.Ignore("No LINK_LIVE_HUB: the address of a hub that Live is connected to.");
            Open(Builder.LiveSession);
            _connection = One<LinkConnection>();
            _connection.Hub = LinkConnection.HubChoice.Address;
            _connection.Address = address;
            _connection.ConnectInEditMode = true;
            _connection.Restart();
            LinkSessionGrid grid = One<LinkSessionGrid>();
            LinkStateMirror mirror = One<LinkStateMirror>();
            LinkClock clock = One<LinkClock>();
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            double next = 0;

            bool RunUntil(System.Func<bool> done, double seconds)
            {
                double until = watch.Elapsed.TotalSeconds + seconds;
                while (watch.Elapsed.TotalSeconds < until)
                {
                    double now = watch.Elapsed.TotalSeconds;
                    if (now < next)
                    {
                        Thread.Sleep(1);
                        continue;
                    }
                    next = now + Frame;
                    Step();
                    clock.Evaluate();
                    grid.Refresh((float)now);
                    if (done()) return true;
                }
                return false;
            }

            Assert.That(RunUntil(() => mirror.IsCurrent && clock.HasTime && grid.CellCount > 0, 10), Is.True, _connection.Client.LastProblem);
            const string clip = "tracks/0/clips/0";
            Assert.That(mirror.Find("song/playing").Value.AsBool, Is.False, "start with Live's transport stopped");
            Assert.That(mirror.Find(clip + "/has_clip").Value.AsBool, Is.True, "the test set's clip 0 of track 0");
            string label = grid.LabelOf(0, 0);
            long sent = LinkProbe.Now();
            Assert.That(grid.Press(new Ray(grid.CellPosition(0, 0) + Vector3.back * 5f, Vector3.forward)), Is.True);
            grid.Release();
            Assert.That(RunUntil(() => mirror.Find(clip + "/playing").Value.AsBool, 3), Is.True, "the launch took no effect");
            long played = LinkProbe.Now() - sent;
            Assert.That(mirror.Find("song/playing").Value.AsBool, Is.True, "Live started its transport");
            RunUntil(() => false, 1);
            Assert.That(grid.LevelOf(0, 0), Is.GreaterThan(0.6f), "lit while it plays");

            sent = LinkProbe.Now();
            Assert.That(grid.Press(new Ray(grid.CellPosition(0, 0) + Vector3.back * 5f, Vector3.forward)), Is.True);
            grid.Release();
            Assert.That(RunUntil(() => !mirror.Find(clip + "/playing").Value.AsBool, 4), Is.True, "the stop took no effect");
            long stopped = LinkProbe.Now() - sent;
            double beat = clock.Beat;
            mirror.Call("song", "stop");
            Assert.That(RunUntil(() => !mirror.Find("song/playing").Value.AsBool, 2), Is.True, "the transport stopped");
            Assert.That(_connection.Client.Gaps, Is.EqualTo(0));
            LinkProbe.Report(System.FormattableString.Invariant(
                $"M16 scene 1 against Live, stepped at 60 Hz in Edit Mode: {grid.Tracks} tracks, {grid.CellCount} cells, {grid.BarCount} bars; clip 0 of track 0 ({label}) launched by a click played {played / 1000.0:0.0} ms later (transport stopped: at once); a click on it stopped its track {stopped / 1000.0:0} ms later, at beat {beat:0.000}"));
        }
    }
}
