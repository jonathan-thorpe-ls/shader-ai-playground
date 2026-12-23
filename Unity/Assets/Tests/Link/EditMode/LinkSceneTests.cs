using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Link.Demos;
using Sonosthesia.Link.Tests;
using Sonosthesia.Midi;
using Sonosthesia.Midi.Channels;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Builder = Sonosthesia.Link.Demos.Editor.LinkPhase1Builder;
using Object = UnityEngine.Object;

namespace Sonosthesia.Link.SceneTests
{
    /// <summary>
    /// The scene tests of Link Phase 1 (plan §5.7). Each opens its scene additively, gives its
    /// connection a scripted hub, and drives it frame by frame as Play Mode would. A scene that
    /// has not been generated, or that is open in the Editor, is reported as ignored.
    /// </summary>
    public sealed class LinkSceneTests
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
                Assert.Ignore($"{path} has not been generated: run Sonosthesia/Link/Phase 1/Create All.");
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

        /// <summary>Gives the scene's connection a scripted hub and connects it.</summary>
        private void UseScriptedHub()
        {
            _connection = One<LinkConnection>();
            _hub = new ScriptedHub();
            _connection.PumpedTransports = _hub;
            _connection.ConnectInEditMode = true;
            _connection.Restart();
        }

        private ControlChannelHub _channels;
        private double _time;

        /// <summary>
        /// Puts the scene's channel hub, if any, on a manual clock from 10 s, starts the scripted
        /// fingers, and gives the cameras a target so that their viewports are fixed.
        /// </summary>
        private void StartChannels()
        {
            _time = 10.0;
            _channels = All<ControlChannelHub>().FirstOrDefault();
            if (_channels != null)
            {
                Assert.That(_channels.Problems, Is.Empty, () => string.Join("\n", _channels.Problems));
                _channels.ClockMode = ChannelClockMode.Manual;
                _channels.ManualTime = _time;
            }
            foreach (ScriptedPointerProvider script in All<ScriptedPointerProvider>()) script.Restart();
            foreach (Camera camera in All<Camera>())
            {
                RenderTexture target = new(1600, 900, 24);
                _made.Add(target);
                camera.targetTexture = target;
            }
        }

        /// <summary>
        /// One frame, in the order Play Mode gives: the connection moves on, inputs gather anew,
        /// sources write, outputs and pools follow, the channel hub steps, the displays follow.
        /// </summary>
        private void Step(int frames = 1)
        {
            for (int i = 0; i < frames; i++)
            {
                _time += Frame;
                _connection.Tick();
                MidiInputComponent.AdvanceEditFrame();
                if (_channels != null) _channels.ManualTime = _time;
                foreach (MidiNoteSource source in All<MidiNoteSource>()) source.Tick();
                foreach (PointerChannelSource source in All<PointerChannelSource>()) source.Tick();
                foreach (MidiNoteOutput output in All<MidiNoteOutput>()) output.Refresh();
                foreach (StreamPool pool in All<StreamPool>()) pool.Refresh();
                if (_channels != null) _channels.StepManual(_time);
                foreach (LinkKeysDisplay keys in All<LinkKeysDisplay>()) keys.Tick(Frame);
                foreach (LinkLoopProbe probe in All<LinkLoopProbe>()) probe.Tick(Frame);
            }
        }

        private void RunFor(double seconds) => Step((int)System.Math.Round(seconds / Frame));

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
            StartChannels();
            Step(4);
            Assert.That(_connection.Client.IsConnected, Is.True, _connection.Client.LastProblem);
            foreach (MidiNoteSource source in All<MidiNoteSource>()) Assert.That(source.Problem, Is.Null, source.name);
            foreach (MidiNoteOutput output in All<MidiNoteOutput>()) Assert.That(output.Problem, Is.Null, output.name);
            foreach (StreamPool pool in All<StreamPool>()) Assert.That(pool.Problem, Is.Null, pool.name);
            foreach (PointerChannelSource source in All<PointerChannelSource>()) Assert.That(source.Problem, Is.Null, source.name);
        }

        [Test]
        public void TheMonitorIsBuiltAsTheBuilderSays()
        {
            Open(Builder.MidiMonitor);
            LinkConnection connection = One<LinkConnection>();
            Assert.That(connection.Hub, Is.EqualTo(LinkConnection.HubChoice.FirstFound));
            LinkMidiInput input = One<LinkMidiInput>();
            Assert.That(input.Feed, Is.EqualTo(Builder.MidiFeed));
            Assert.That(One<LinkKeysDisplay>().GetComponentsInChildren<Renderer>().Length, Is.EqualTo(Builder.KeyCount));
            Assert.That(One<LinkSceneStatus>().Caption, Does.StartWith(Builder.MidiMonitor));
        }

        [Test]
        public void TheMonitorLightsAKeyFromAFeedOfTheHub()
        {
            Open(Builder.MidiMonitor);
            UseScriptedHub();
            ScriptedHub.Feed feed = _hub.AddFeed("midi/in/Keys", LinkFeedKind.Events);
            Step(4);
            Assert.That(_connection.Client.IsConnected, Is.True, _connection.Client.LastProblem);
            LinkKeysDisplay keys = One<LinkKeysDisplay>();
            Assert.That(One<LinkMidiInput>().IsAvailable, Is.True);

            _hub.PublishEvents(feed, _hub.Clock.Now, MidiMessage.NoteOn(0, 60, 100));
            Step();
            Assert.That(keys.Held, Is.EqualTo(1));
            Assert.That(keys.LevelOf(60), Is.GreaterThan(0.5f));
            Assert.That(keys.LastAge, Is.InRange(0, 100_000), "the message is applied in the frame it came, on the hub clock");

            _hub.PublishEvents(feed, _hub.Clock.Now, MidiMessage.NoteOff(0, 60));
            Step(20);
            Assert.That(keys.Held, Is.EqualTo(0));
            Assert.That(keys.LevelOf(60), Is.EqualTo(0f));
            Assert.That(keys.Applied, Is.EqualTo(2));

            LinkSceneStatus status = One<LinkSceneStatus>();
            status.Refresh();
            Assert.That(status.Text, Does.Contain("Connected").And.Contain("Scripted Hub").And.Contain("midi/in/Keys*"));
        }

        [Test]
        public void TheMonitorLetsTheKeysGoWhenTheConnectionIsLost()
        {
            Open(Builder.MidiMonitor);
            UseScriptedHub();
            ScriptedHub.Feed feed = _hub.AddFeed("midi/in/Keys", LinkFeedKind.Events);
            Step(4);
            _hub.PublishEvents(feed, _hub.Clock.Now, MidiMessage.NoteOn(0, 60, 100), MidiMessage.NoteOn(0, 64, 100));
            Step();
            LinkKeysDisplay keys = One<LinkKeysDisplay>();
            Assert.That(keys.Held, Is.EqualTo(2));
            _hub.DropAll();
            Step();
            Assert.That(keys.Held, Is.EqualTo(0), "an interruption ends every note");
            Assert.That(_connection.Client.State, Is.EqualTo(LinkConnectionState.Waiting));
        }

        // ------------------------------------------------------------------ 1 Connection

        [Test]
        public void Connection_EachFeedOfTheHubIsAMarker()
        {
            Open(Builder.ConnectionScene);
            UseScriptedHub();
            LinkConnectionView view = One<LinkConnectionView>();
            ScriptedHub.Feed keys = _hub.AddFeed("midi/in/Keys", LinkFeedKind.Events);
            _hub.AddFeed("live/time", LinkFeedKind.Time);
            _hub.AddFeed("live/state", LinkFeedKind.State, takesCommands: true);
            ScriptedHub.Feed synth = _hub.AddFeed("midi/out/Synth", LinkFeedKind.Events, writable: true);
            Step(4);
            view.Refresh();
            Assert.That(_connection.Client.IsConnected, Is.True, _connection.Client.LastProblem);
            Assert.That(view.OrbLevel, Is.EqualTo(1f), "the hub's orb lights when connected");
            Assert.That(view.Shown, Is.EqualTo(4), "a marker per feed");
            Assert.That(view.LabelOf(0), Does.StartWith("midi/in/Keys\nevents"));
            Assert.That(view.LabelOf(1), Does.StartWith("live/time\ntime"));
            Assert.That(view.LabelOf(2), Does.StartWith("live/state\nstate").And.Contain("commands"));
            Assert.That(view.LabelOf(3), Does.Contain("writable"));
            Assert.That(view.LevelOf(0), Is.EqualTo(0.35f), "on, not subscribed");
            Assert.That(view.HubsText, Does.Contain("in memory"));

            // A writable feed's switch reaches every peer (Protocol §8): its marker dims.
            _hub.Switch(synth, false);
            Step(2);
            view.Refresh();
            Assert.That(view.LevelOf(3), Is.LessThan(0.1f));
            Assert.That(view.LabelOf(3), Does.Contain("off"));

            _hub.RemoveFeed(keys);
            Step(2);
            view.Refresh();
            Assert.That(view.Shown, Is.EqualTo(3), "a removed feed loses its marker");
            Assert.That(view.LabelOf(0), Does.StartWith("live/time"));

            _hub.DropAll();
            Step();
            view.Refresh();
            Assert.That(view.OrbLevel, Is.LessThan(1f), "the orb dims while the client waits");
        }

        // ------------------------------------------------------------------ 5 Musical Time

        [Test]
        public void MusicalTime_TheLampsAndTheHandFollowTheSegments()
        {
            Open(Builder.MusicalTime);
            UseScriptedHub();
            ScriptedHub.Feed time = _hub.AddFeed(Builder.TimeFeed, LinkFeedKind.Time);
            Step(4);
            LinkClock clock = One<LinkClock>();
            LinkBeatDisplay display = One<LinkBeatDisplay>();
            display.Refresh(Frame);
            Assert.That(display.PositionText, Does.StartWith("Waiting for the time of live/time"));

            // 120 in 4/4 from beat 0, then 90 in 3/4 from beat 16, the start of the fifth bar.
            long t0 = _hub.Clock.Now;
            LinkSegment a = new(t0, 0.0, 120.0, 0.0, 4, 4, LinkSegmentFlags.Playing);
            LinkSegment b = new(a.TimeOf(16.0), 16.0, 90.0, 16.0 - 4 * 3.0, 3, 4, LinkSegmentFlags.Playing);
            _hub.PublishTime(time, a, b);
            Step(2);

            clock.Evaluate(a.TimeOf(5.5));
            display.Refresh(Frame);
            Assert.That(clock.HasTime, Is.True);
            Assert.That(display.ShownLamps, Is.EqualTo(4), "a lamp per beat of 4/4");
            Assert.That(display.LitLamp, Is.EqualTo(1));
            Assert.That(display.PositionText, Does.StartWith("Bar 2   beat 2"));
            Assert.That(display.HandAngle, Is.EqualTo(135f).Within(0.01f), "a bar and a half beat of four: 3/8 of a turn");
            Assert.That(display.TempoText, Does.StartWith("120.0").And.Contain("4/4"));
            Assert.That(display.NextText, Does.Contain("at bar 5").And.Contain("90.0, 3/4"), "the change is announced before it comes");

            clock.Evaluate(b.TimeOf(16.0 + 3 * 2 + 1));
            display.Refresh(Frame);
            Assert.That(display.ShownLamps, Is.EqualTo(3), "a lamp per beat of 3/4");
            Assert.That(display.LitLamp, Is.EqualTo(1));
            Assert.That(display.PositionText, Does.StartWith("Bar 7   beat 2"));
            Assert.That(display.HandAngle, Is.EqualTo(120f).Within(0.01f));
            Assert.That(display.NextText, Is.EqualTo("No change announced"));

            long t1 = b.TimeOf(30.0);
            _hub.PublishTime(time, new LinkSegment(t1, 30.0, 90.0, 4.0, 3, 4, 0));
            Step(2);
            clock.Evaluate(t1 + 2_000_000);
            display.Refresh(Frame);
            Assert.That(display.LitLamp, Is.EqualTo(-1), "stopped: no lamp lit");
            Assert.That(display.PositionText, Does.Contain("(stopped)"));
        }

        // ------------------------------------------------------------------ 6 Mock Session

        private static LinkRecord[] SessionTree() => new[]
        {
            LinkRecord.Declare(1, 0, "song"), LinkRecord.ActionsOf(1, "start", "stop"),
            LinkRecord.Declare(2, 1, "tempo"), LinkRecord.Set(2, LinkValue.Of(120.0)),
            LinkRecord.Declare(3, 0, "tracks"),
            LinkRecord.Declare(4, 3, "0"), LinkRecord.ActionsOf(4, "stop"),
            LinkRecord.Declare(5, 4, "name"), LinkRecord.Set(5, LinkValue.Of("Drums")),
            LinkRecord.Declare(6, 4, "colour"), LinkRecord.Set(6, LinkValue.Colour(255, 80, 40, 255)),
            LinkRecord.Declare(7, 4, "mute"), LinkRecord.Set(7, LinkValue.Of(false)),
            LinkRecord.Declare(8, 4, "clips"),
            LinkRecord.Declare(9, 8, "0"), LinkRecord.ActionsOf(9, "launch"),
            LinkRecord.Declare(10, 9, "has_clip"), LinkRecord.Set(10, LinkValue.Of(true)),
            LinkRecord.Declare(11, 9, "name"), LinkRecord.Set(11, LinkValue.Of("Groove")),
            LinkRecord.Declare(12, 9, "colour"), LinkRecord.Set(12, LinkValue.Colour(40, 200, 255, 255)),
            LinkRecord.Declare(13, 9, "playing"), LinkRecord.Set(13, LinkValue.Of(false)),
            LinkRecord.Declare(14, 9, "triggered"), LinkRecord.Set(14, LinkValue.Of(false)),
            LinkRecord.Declare(15, 8, "1"),
            LinkRecord.Declare(16, 15, "has_clip"), LinkRecord.Set(16, LinkValue.Of(false)),
            LinkRecord.Declare(17, 15, "playing"), LinkRecord.Set(17, LinkValue.Of(false)),
            LinkRecord.Declare(18, 15, "triggered"), LinkRecord.Set(18, LinkValue.Of(false)),
            LinkRecord.Declare(19, 4, "devices"),
            LinkRecord.Declare(20, 19, "0"),
            LinkRecord.Declare(21, 20, "name"), LinkRecord.Set(21, LinkValue.Of("Filter")),
            LinkRecord.Declare(22, 20, "parameters"),
            LinkRecord.Declare(23, 22, "0"),
            LinkRecord.Declare(24, 23, "name"), LinkRecord.Set(24, LinkValue.Of("Cutoff")),
            LinkRecord.Declare(25, 23, "value"), LinkRecord.Set(25, LinkValue.Of(0.5)),
            LinkRecord.Declare(26, 23, "min"), LinkRecord.Set(26, LinkValue.Of(0.0)),
            LinkRecord.Declare(27, 23, "max"), LinkRecord.Set(27, LinkValue.Of(1.0)),
        };

        private static Ray Straight(Vector3 at) => new(at + Vector3.back * 5f, Vector3.forward);

        [Test]
        public void MockSession_ClicksAndDragsSendCommandsAndTheStateShowsTheirEffect()
        {
            Open(Builder.MockSession);
            UseScriptedHub();
            ScriptedHub.Feed state = _hub.AddFeed(Builder.StateFeed, LinkFeedKind.State, takesCommands: true);
            _hub.PublishSnapshot(state, 1, SessionTree());
            _hub.CommandHandler = _ => new LinkCommandResult { Status = LinkCommandStatus.Done };
            Step(4);
            LinkStateMirror mirror = One<LinkStateMirror>();
            Assert.That(mirror.IsCurrent, Is.True);
            LinkSessionGrid grid = One<LinkSessionGrid>();
            grid.Refresh(0f);
            Assert.That(grid.Tracks, Is.EqualTo(1));
            Assert.That(grid.CellCount, Is.EqualTo(2), "a cell per clip slot");
            Assert.That(grid.BarCount, Is.EqualTo(1), "a bar per parameter");
            Assert.That(grid.HeaderText(0), Is.EqualTo("Drums"));
            Assert.That(grid.LabelOf(0, 0), Is.EqualTo("Groove"));
            Assert.That(grid.LevelOf(0, 0), Is.EqualTo(0.2f), "a clip that does not play");
            Assert.That(grid.LevelOf(0, 1), Is.EqualTo(0.05f), "an empty slot");
            Assert.That(grid.BarText(0), Is.EqualTo("Cutoff 0.50"));

            // A click on the clip launches it; nothing changes until the state says so.
            Assert.That(grid.Press(Straight(grid.CellPosition(0, 0))), Is.True);
            grid.Release();
            Assert.That(grid.CommandsSent, Is.EqualTo(1));
            Step(2);
            Assert.That(_hub.Commands.Count, Is.EqualTo(1));
            Assert.That(_hub.Commands[0].Command.IsCall, Is.True);
            Assert.That(_hub.Commands[0].Command.Action, Is.EqualTo("launch"));
            Assert.That(_hub.Commands[0].Command.Node, Is.EqualTo(9u));
            Assert.That(grid.LastResult?.Status, Is.EqualTo(LinkCommandStatus.Done));
            grid.Refresh(0f);
            Assert.That(grid.LevelOf(0, 0), Is.EqualTo(0.2f), "the mirror changes only when the hub says so");

            _hub.PublishChanges(state, 2, LinkRecord.Set(14, LinkValue.Of(true)));
            Step(2);
            grid.Refresh(0f);
            Assert.That(grid.LevelOf(0, 0), Is.EqualTo(0.8f), "triggered: blinking, lit at this time");
            grid.Refresh(0.2f);
            Assert.That(grid.LevelOf(0, 0), Is.EqualTo(0.2f), "triggered: blinking, dark at this time");
            _hub.PublishChanges(state, 3, LinkRecord.Set(14, LinkValue.Of(false)), LinkRecord.Set(13, LinkValue.Of(true)));
            Step(2);
            grid.Refresh(0f);
            Assert.That(grid.LevelOf(0, 0), Is.EqualTo(0.9f).Within(1e-4f), "playing (no clock: no pulse)");

            // A click on an empty slot sends nothing.
            Assert.That(grid.Press(Straight(grid.CellPosition(0, 1))), Is.True);
            grid.Release();
            Assert.That(grid.CommandsSent, Is.EqualTo(1));

            // Pressing and dragging a bar sets its parameter.
            Assert.That(grid.Press(Straight(grid.BarPoint(0, 0.75f))), Is.True);
            grid.Drag(Straight(grid.BarPoint(0, 0.25f)));
            grid.Release();
            grid.Drag(Straight(grid.BarPoint(0, 0.9f)));
            Assert.That(grid.CommandsSent, Is.EqualTo(3), "a set on press, one on the drag, none once released");
            Step(2);
            List<ScriptedHub.ReceivedCommand> sets = _hub.Commands.Where(c => !c.Command.IsCall).ToList();
            Assert.That(sets.Count, Is.EqualTo(2));
            Assert.That(sets.All(c => c.Command.Node == 25u), Is.True);
            Assert.That(sets[0].Command.Value.AsDouble, Is.EqualTo(0.75).Within(0.01));
            Assert.That(sets[1].Command.Value.AsDouble, Is.EqualTo(0.25).Within(0.01));
            _hub.PublishChanges(state, 4, LinkRecord.Set(25, LinkValue.Of(0.25)));
            Step(2);
            grid.Refresh(0f);
            Assert.That(grid.BarText(0), Is.EqualTo("Cutoff 0.25"));

            // A slot added to the tree: the grid is made again.
            _hub.PublishChanges(state, 5, LinkRecord.Declare(40, 8, "2"), LinkRecord.Declare(41, 40, "has_clip"), LinkRecord.Set(41, LinkValue.Of(false)));
            Step(2);
            grid.Refresh(0f);
            Assert.That(grid.CellCount, Is.EqualTo(3));
        }

        /// <summary>
        /// M13: scene 6 against the release hub and the mock, stepped at 60 Hz in real time: the
        /// grid is made from the mock's session, a click launches a clip that plays from the next
        /// bar, and a drag sets a parameter that comes back as state.
        /// </summary>
        [Test]
        [Explicit]
        [Category(LinkProbe.Category)]
        public void M13_TheSessionSceneDrivesTheMock()
        {
            Open(Builder.MockSession);
            int port = LinkHubSpikes.FreePort();
            using LinkHubSpikes.HubProcess hub = new(port);
            using LinkHubEndToEndTests.MockProcess mock = new(port, "-v");
            _connection = One<LinkConnection>();
            _connection.Hub = LinkConnection.HubChoice.Address;
            _connection.Address = $"127.0.0.1:{port}";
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

            Assert.That(RunUntil(() => mirror.IsCurrent && clock.HasTime && grid.CellCount > 0, 5), Is.True, _connection.Client.LastProblem);
            Assert.That(grid.Tracks, Is.EqualTo(4), "the mock's four tracks");
            Assert.That(grid.CellCount, Is.EqualTo(16), "four slots each");
            Assert.That(grid.BarCount, Is.GreaterThan(0));
            Assert.That(grid.HeaderText(1), Does.StartWith("Bass"));

            const string clip = "tracks/2/clips/2";
            Assert.That(mirror.Find(clip + "/has_clip").Value.AsBool, Is.True);
            long sent = LinkProbe.Now();
            Assert.That(grid.Press(Straight(grid.CellPosition(2, 2))), Is.True);
            grid.Release();
            Assert.That(grid.CommandsSent, Is.EqualTo(1));
            Assert.That(RunUntil(() => mirror.Find(clip + "/playing").Value.AsBool, 3), Is.True,
                () => $"the launch took no effect: {grid.LastResult?.Status} {grid.LastResult?.Reason} {grid.LastResult?.Text}; triggered {mirror.Find(clip + "/triggered").Value}, " +
                      $"song playing {mirror.Find("song/playing")?.Value}, commands {_connection.Client.LastCommand}\nmock:\n" +
                      string.Join("\n", mock.Output.Where(l => !l.StartsWith("time")).TakeLast(40)));
            long played = LinkProbe.Now() - sent;
            RunUntil(() => false, 0.1);
            Assert.That(grid.LastResult?.Status, Is.EqualTo(LinkCommandStatus.Done), grid.LastResult?.Text);
            Assert.That(grid.LevelOf(2, 2), Is.GreaterThan(0.6f), "lit while it plays");

            string path = grid.BarPath(0);
            LinkStateNode min = mirror.Find(path.Replace("/value", "/min")), max = mirror.Find(path.Replace("/value", "/max"));
            double want = min.Value.AsDouble + 0.8 * (max.Value.AsDouble - min.Value.AsDouble);
            Assert.That(grid.Press(Straight(grid.BarPoint(0, 0.8f))), Is.True);
            grid.Release();
            Assert.That(RunUntil(() => System.Math.Abs(mirror.Find(path).Value.AsDouble - want) < (max.Value.AsDouble - min.Value.AsDouble) * 0.01, 3), Is.True,
                $"{path} did not come back near {want}");
            Assert.That(_connection.Client.Gaps, Is.EqualTo(0));
            LinkProbe.Report(System.FormattableString.Invariant(
                $"M13 scene 6 against the release hub and mock, stepped at 60 Hz in Edit Mode: {grid.CellCount} cells, {grid.BarCount} bars; a click's clip played {played / 1000.0:0} ms later (the next bar); {path} set by a drag came back as state"));
        }

        // ------------------------------------------------------------------ 7 Latency

        [Test]
        public void Latency_TheLoopIsMeasuredThroughTheHub()
        {
            Open(Builder.Latency);
            UseScriptedHub();
            Step(4);
            LinkLoopProbe probe = One<LinkLoopProbe>();
            LinkLatencyView view = One<LinkLatencyView>();
            view.Refresh();
            Assert.That(probe.HasLoop, Is.False);
            Assert.That(view.ValueText(4), Does.StartWith("no loop"));
            Assert.That(view.ValueText(3), Is.EqualTo("no command in the last second"));

            // The loopback port appears; the scripted hub carries each note back 3 ms later.
            ScriptedHub.Feed output = _hub.AddFeed(Builder.LoopOutput, LinkFeedKind.Events, writable: true);
            ScriptedHub.Feed input = _hub.AddFeed(Builder.LoopInput, LinkFeedKind.Events);
            Step(2);
            Assert.That(probe.HasLoop, Is.True);
            int carried = 0;
            for (int frame = 0; frame < 120; frame++)
            {
                Step();
                _hub.Pump();
                for (; carried < _hub.ReceivedEvents.Count; carried++)
                {
                    ScriptedHub.ReceivedEvent e = _hub.ReceivedEvents[carried];
                    Assert.That(e.Feed, Is.EqualTo(output.Id));
                    _hub.PublishEvents(input, e.Message.Time + 3000, e.Message.Message);
                }
            }
            Step();
            Assert.That(probe.Sent, Is.InRange(7, 9), "a probe every quarter second for two seconds");
            Assert.That(probe.Returned, Is.GreaterThanOrEqualTo(probe.Sent - 1));
            LinkDelaySummary loop = probe.Summary();
            // The client stamps a message when it sends it, a few microseconds after the probe read the clock.
            Assert.That(loop.Median, Is.InRange(3000, 3500));
            Assert.That(loop.Worst, Is.InRange(3000, 3500));
            view.Refresh();
            Assert.That(view.ValueText(4), Does.StartWith("3.").And.Contain("ms median"));
            Assert.That(view.Shown(4).Count, Is.EqualTo(probe.Returned));
            Assert.That(LinkLatencyView.Position(3000), Is.EqualTo((Mathf.Log10(3000f) - 1f) / 4f).Within(1e-4f));
            Assert.That(LinkLatencyView.Position(1), Is.EqualTo(0f));
            Assert.That(LinkLatencyView.Position(1e9), Is.EqualTo(1f));
        }

        // ------------------------------------------------------------------ 3 Notes From The Hub

        [Test]
        public void NotesFromTheHub_EachNoteOfAFeedIsAStreamWithItsObject()
        {
            Open(Builder.NotesFromTheHub);
            UseScriptedHub();
            StartChannels();
            ScriptedHub.Feed feed = _hub.AddFeed("midi/in/Keys", LinkFeedKind.Events);
            Step(4);
            Assert.That(_channels.TryGetChannel(Builder.NotesChannel, out ControlChannel notes), Is.True);
            ChannelSchema schema = notes.Schema;

            _hub.PublishEvents(feed, _hub.Clock.Now, MidiMessage.NoteOn(0, 60, 100), MidiMessage.NoteOn(0, 67, 64));
            Step(2);
            Assert.That(notes.LiveCount, Is.EqualTo(2));
            StreamView[] live = notes.ActiveStrands.ToArray().Select(notes.View).Where(v => v.IsLive).OrderBy(v => v.GetFloat(schema.GetHandle("pitch"))).ToArray();
            Assert.That(live.Select(v => v.GetFloat(schema.GetHandle("pitch"))), Is.EqualTo(new[] { 60f, 67f }));
            Assert.That(live[0].GetFloat(schema.GetHandle("velocity")), Is.EqualTo(100f / 127f).Within(0.01f));
            LinkNoteView[] shown = All<LinkNoteView>().Where(v => v.Level > 0f).ToArray();
            Assert.That(shown.Select(v => v.Pitch).OrderBy(p => p), Is.EqualTo(new[] { 60f, 67f }), "an object per note");

            // A bend on the channel moves both (plain MIDI: the channel's bend is each note's).
            _hub.PublishEvents(feed, _hub.Clock.Now, MidiMessage.PitchBendMessage(0, 16383));
            Step(2);
            Assert.That(All<LinkNoteView>().Where(v => v.Level > 0f).Select(v => v.Pitch).Min(), Is.GreaterThan(61f));

            _hub.PublishEvents(feed, _hub.Clock.Now, MidiMessage.NoteOff(0, 60), MidiMessage.NoteOff(0, 67));
            RunFor(Builder.NoteTail + 0.2);
            Assert.That(notes.LiveCount, Is.Zero);
            Assert.That(All<LinkNoteView>().All(v => v.Level == 0f), Is.True, "faded over the tail, then freed");

            // The connection is lost with a note held: the note ends.
            _hub.PublishEvents(feed, _hub.Clock.Now, MidiMessage.NoteOn(0, 72, 90));
            Step(2);
            Assert.That(notes.LiveCount, Is.EqualTo(1));
            _hub.DropAll();
            Step(2);
            Assert.That(notes.LiveCount, Is.Zero, "an interrupted input ends its notes");
        }

        // ------------------------------------------------------------------ 4 Pad To Synth

        [Test]
        public void PadToSynth_TouchesArePlayedOutThroughTheHubAsMpe()
        {
            Open(Builder.PadToSynth);
            UseScriptedHub();
            ScriptedHub.Feed synth = _hub.AddFeed("midi/out/Synth", LinkFeedKind.Events, writable: true);
            Step(4);
            Assert.That(_connection.Client.IsConnected, Is.True);
            StartChannels();
            MidiOutputMonitor monitor = One<MidiOutputMonitor>();
            LinkMidiOutput output = One<LinkMidiOutput>();
            Assert.That(output.Feed, Is.EqualTo(Builder.OutputFeed));

            RunFor(1.5);
            Assert.That(_channels.TryGetChannel(Builder.NotesChannel, out ControlChannel notes), Is.True);
            Assert.That(notes.LiveCount, Is.EqualTo(2), "two scripted fingers down");
            Assert.That(monitor.Sounding, Is.EqualTo(2));
            Assert.That(output.Output.FeedId, Is.EqualTo(synth.Id), "midi/out/* is the hub's first output");
            _hub.Pump();
            List<MidiMessage> received = _hub.ReceivedEvents.Select(e => e.Message.Message).ToList();
            Assert.That(received.Count, Is.EqualTo(monitor.Total), "everything sent reached the hub");
            Assert.That(output.Output.Unsent, Is.Zero);
            Assert.That(received.Take(3).Select(m => m.Controller), Is.EqualTo(new[] { 101, 100, 6 }), "the MPE configuration first");
            int[] channels = received.Where(m => m.Kind == MidiMessageKind.NoteOn).Select(m => m.Channel).ToArray();
            Assert.That(channels.Distinct().Count(), Is.EqualTo(2), "a member channel each");
            Assert.That(received.Count(m => m.Kind == MidiMessageKind.PitchBend), Is.GreaterThan(4), "the fingers glide: the notes bend");
            Assert.That(_hub.ReceivedEvents.All(e => e.Feed == synth.Id), Is.True);
            Assert.That(One<LinkKeysDisplay>().Held, Is.EqualTo(2), "the keys show what was sent");

            // The hub's output switched off: nothing more is sent, and it is counted.
            _hub.Switch(synth, false);
            RunFor(0.5);
            long unsent = output.Output.Unsent;
            Assert.That(unsent, Is.GreaterThan(0));

            RunFor(4.0); // to 6.0 s: every finger lifted
            Assert.That(monitor.Sounding, Is.Zero, "every finger lifted, every note ended");
        }

        /// <summary>
        /// M5 of the plan: a note from the hub's test pattern lights a key of the scene, through
        /// the real hub on this machine, and the delays are written down. The scene runs in Edit
        /// Mode, stepped every 16.7 ms as frames at 60 per second would be.
        /// </summary>
        [Test]
        [Explicit]
        [Category(LinkProbe.Category)]
        public void M5_TheTestPatternLightsTheMonitor()
        {
            Open(Builder.MidiMonitor);
            int port;
            {
                System.Net.Sockets.TcpListener l = new(System.Net.IPAddress.Loopback, 0);
                l.Start();
                port = ((System.Net.IPEndPoint)l.LocalEndpoint).Port;
                l.Stop();
            }
            using LinkHubSpikes.HubProcess hub = new(port, "--test-pattern");
            _connection = One<LinkConnection>();
            _connection.Hub = LinkConnection.HubChoice.Address;
            _connection.Address = $"127.0.0.1:{port}";
            _connection.ConnectInEditMode = true;
            _connection.Restart();
            LinkKeysDisplay keys = One<LinkKeysDisplay>();
            List<long> ages = new();
            long applied = 0;
            float maxLevel = 0f;
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            double next = 0;
            while (watch.Elapsed.TotalSeconds < 12.0)
            {
                double now = watch.Elapsed.TotalSeconds;
                if (now < next)
                {
                    Thread.Sleep(1);
                    continue;
                }
                next += Frame;
                Step();
                if (keys.Applied != applied)
                {
                    applied = keys.Applied;
                    if (watch.Elapsed.TotalSeconds > 2.0) ages.Add(keys.LastAge);
                }
                for (int k = Builder.LowestKey; k < Builder.LowestKey + Builder.KeyCount; k++) maxLevel = Mathf.Max(maxLevel, keys.LevelOf(k));
            }
            LinkClient client = _connection.Client;
            string summary = hub.Summary();
            long[] a = ages.ToArray();
            LinkProbe.Report($"scene 2 MIDI Monitor stepped at 60 Hz in Edit Mode against the hub's test pattern (hub in release, one machine): " +
                             $"{applied} messages applied, offset {client.Offset} us, gaps {client.Gaps}; age when the frame applied them {LinkProbe.Describe(a, a.Length)}; " +
                             $"client last second: round trip {client.LastRoundTrip}, arrival {client.LastArrival}, read {client.LastApplication}; hub {summary}");
            Assert.That(client.IsConnected, Is.True, client.LastProblem);
            Assert.That(applied, Is.GreaterThan(20));
            Assert.That(maxLevel, Is.GreaterThan(0.5f), "a key lit");
            Assert.That(client.Gaps, Is.EqualTo(0));
        }
    }
}
