using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Json;
using Sonosthesia.Link.Channels.Tests;
using Sonosthesia.Link.Channels;
using Sonosthesia.Link.Demos;
using Sonosthesia.Link.Graph;
using Sonosthesia.Link.Tests;
using Sonosthesia.Link.UI;
using Sonosthesia.Midi;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Builder = Sonosthesia.Link.Demos.Editor.LinkPhase4Builder;
using Object = UnityEngine.Object;

namespace Sonosthesia.Link.SceneTests
{
    /// <summary>
    /// The scene tests of Link Phase 4 (plan §5.12). Each opens its scene additively and drives it
    /// frame by frame on a manual clock, as the Phase 3 tests do: with no hub, the scene works its
    /// graph itself; with the scripted hub and a route worked by <see cref="LinkGraphRoute"/> (the
    /// hub's engine ported), the hub works the graph of the scene's session. Captures go to
    /// <c>Temp/LinkScenes</c>. A scene that has not been generated, or that is open in the Editor,
    /// is reported as ignored.
    /// </summary>
    public sealed class LinkPhase4SceneTests
    {
        private const float Frame = 1f / 60f;

        private Scene _scene;
        private readonly List<Object> _made = new();
        private ScriptedHub _hub;
        private ManualMidiClock _clock;
        private LinkConnection[] _connections = new LinkConnection[0];
        private ControlChannelHub _channels;
        private double _time;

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
                Assert.Ignore($"{path} has not been generated: run Sonosthesia/Link/Phase 4/Create All.");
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

        private T Named<T>(string name) where T : Component
        {
            T found = All<T>().FirstOrDefault(c => c.name == name);
            Assert.That(found, Is.Not.Null, $"{typeof(T).Name} '{name}'");
            return found;
        }

        /// <summary>
        /// The scene on a manual clock, its connection given the scripted hub (connected: a hub
        /// with no route reading the scene's channels, so that the scene still works its graphs).
        /// </summary>
        private void UseScriptedHub()
        {
            _time = 10.0;
            _clock = new ManualMidiClock(MidiTime.FromSeconds(_time));
            _connections = All<LinkConnection>();
            Assert.That(_connections, Is.Not.Empty);
            _hub = new ScriptedHub(_clock, "Studio Hub") { PublishesHubState = true, SessionName = "Phase 4" };
            foreach (LinkConnection c in _connections)
            {
                c.LocalClock = _clock;
                c.PumpedTransports = _hub;
                c.ConnectInEditMode = true;
                c.Restart();
            }
            _channels = One<ControlChannelHub>();
            Assert.That(_channels.Problems, Is.Empty, () => string.Join("\n", _channels.Problems));
            _channels.ClockMode = ChannelClockMode.Manual;
            _channels.ManualTime = _time;
            foreach (ScriptedPointerProvider script in All<ScriptedPointerProvider>()) script.Restart();
            foreach (Camera camera in All<Camera>())
            {
                RenderTexture target = new(1600, 900, 24);
                _made.Add(target);
                camera.targetTexture = target;
            }
        }

        /// <summary>One frame, in the order Play Mode gives.</summary>
        private void Step(int frames = 1)
        {
            for (int i = 0; i < frames; i++)
            {
                _time += Frame;
                _clock.Now = MidiTime.FromSeconds(_time);
                _channels.ManualTime = _time;
                foreach (LinkActorMover mover in All<LinkActorMover>()) mover.Place(_time);
                foreach (LinkConnection c in _connections) c.Tick();
                foreach (LinkChannelShares shares in All<LinkChannelShares>()) shares.Tick();
                foreach (LinkGraphHandOver handOver in All<LinkGraphHandOver>()) handOver.Refresh();
                foreach (PointerChannelSource source in All<PointerChannelSource>()) source.Tick();
                foreach (TouchSource source in All<TouchSource>()) source.Tick();
                foreach (StreamPool pool in All<StreamPool>()) pool.Refresh();
                _channels.StepManual(_time);
                foreach (LinkLevelTrace trace in All<LinkLevelTrace>().Where(t => !string.IsNullOrEmpty(t.Channel))) trace.Refresh();
                foreach (LinkEchoDifference difference in All<LinkEchoDifference>()) difference.Refresh();
                foreach (LinkLevelTrace trace in All<LinkLevelTrace>().Where(t => string.IsNullOrEmpty(t.Channel))) trace.Refresh();
                foreach (LinkHubPanel panel in All<LinkHubPanel>()) panel.Refresh();
            }
        }

        private void RunFor(double seconds) => Step((int)System.Math.Round(seconds / Frame));

        private ControlChannel Channel(string name)
        {
            Assert.That(_channels.TryGetChannel(name, out ControlChannel c), Is.True, $"channel {name}");
            return c;
        }

        private static ChannelFieldHandle H(ControlChannel c, string field)
        {
            Assert.That(c.Schema.TryGetHandle(field, out ChannelFieldHandle h), Is.True, $"{c.Name}.{field}");
            return h;
        }

        /// <summary>The streams of a glow channel in flight (their tails too): where, level, size and tint.</summary>
        private static (Vector3 where, float level, float size, Color tint, bool released)[] Glows(ControlChannel glow)
        {
            ChannelFieldHandle w = H(glow, LinkGlowSchema.Fields.Where), l = H(glow, LinkGlowSchema.Fields.Level),
                s = H(glow, LinkGlowSchema.Fields.Size), t = H(glow, LinkGlowSchema.Fields.Tint);
            return glow.ActiveStrands.ToArray().Select(i =>
            {
                StreamView v = glow.View(i);
                return (v.GetVector3(w), v.GetFloat(l), v.GetFloat(s), v.GetColor(t), v.IsReleased);
            }).ToArray();
        }

        /// <summary>The route of a scene's hub session, with the graph it holds, worked by the scripted hub.</summary>
        private LinkGraphRoute RouteOfSession(string scene, string route)
        {
            string path = Builder.SessionPath(scene);
            Assert.That(File.Exists(path), Is.True, path);
            JsonObject session = (JsonObject)JsonText.Parse(File.ReadAllText(path));
            JsonObject r = ((List<object>)session["routes"]).Cast<JsonObject>().Single(x => (string)x["name"] == route);
            JsonObject from = (JsonObject)r["from"], to = (JsonObject)r["to"];
            ScriptedHub.Feed source = _hub.FindChannel((string)from["owner"], (string)from["channel"]);
            ScriptedHub.Feed destination = _hub.FindChannel((string)to["owner"], (string)to["channel"]);
            Assert.That(source != null && destination != null, Is.True, $"{route}: both ends shared");
            LinkGraphRoute work = LinkGraphRoute.Add(_hub, source, destination, LinkGraph.FromJson(r["graph"]),
                new LinkGraphRouteSettings { Tick = (int)(double)r["tick"], Tail = (float)(double)r["tail"] }, route);
            Assert.That(work.Run.Errors(), Is.Empty, () => string.Join("\n", work.Run.Errors()));
            return work;
        }

        // ------------------------------------------------------------------ every scene

        [TestCaseSource(typeof(Builder), nameof(Builder.SceneNames))]
        public void EachSceneIsWholeAndWorksItsGraphsWithNoHub(string name)
        {
            Open(name);
            foreach (MonoBehaviour behaviour in All<MonoBehaviour>())
                Assert.That(behaviour, Is.Not.Null, "a missing script");
            Assert.That(One<LinkSceneStatus>().Caption, Does.StartWith(name));
            foreach (LinkConnection connection in All<LinkConnection>())
            {
                Assert.That(connection.Hub, Is.EqualTo(LinkConnection.HubChoice.FirstFound), "the first hub found, unless set");
                Assert.That(connection.ConnectInEditMode, Is.False, "Edit Mode makes no connection unless told");
            }
            LinkGraphMap[] maps = All<LinkGraphMap>();
            Assert.That(maps, Is.Not.Empty);
            UseScriptedHub();
            Step(3);
            Assert.That(One<LinkChannelShares>().Problem, Is.Null);
            foreach (LinkGraphMap map in maps)
            {
                Assert.That(map.GraphAsset, Is.Not.Null, $"{map.name}: a graph asset");
                Assert.That(AssetDatabase.GetAssetPath(map.GraphAsset), Does.StartWith(Builder.GraphAssetFolder));
                Assert.That(map.GraphAsset.Errors, Is.Empty, $"{map.name}: the asset's errors");
                Assert.That(map.GraphErrors, Is.Empty, () => $"{map.name}: " + string.Join("\n", map.GraphErrors.Select(e => e.ToString())));
                Assert.That(map.enabled, Is.True, $"{map.name}: no route reads its source, so the scene works it");
            }
            foreach (LinkGraphHandOver handOver in All<LinkGraphHandOver>())
                Assert.That(handOver.HubWorks, Is.False);
        }

        [Test]
        public void TheGraphFilesAreWhatTheAssetsHoldAndTheSessionsHoldThem()
        {
            foreach (string graph in Builder.GraphNames)
            {
                string file = Builder.GraphFilePath(graph);
                if (!File.Exists(file)) Assert.Ignore($"{file} has not been written: run Sonosthesia/Link/Phase 4/Create All.");
                LinkGraphAsset asset = AssetDatabase.LoadAssetAtPath<LinkGraphAsset>(Builder.GraphAssetPath(graph));
                Assert.That(asset, Is.Not.Null, Builder.GraphAssetPath(graph));
                Assert.That(File.ReadAllText(file).TrimEnd(), Is.EqualTo(asset.Text.TrimEnd()), $"{graph}: the file is the asset's export");
                Assert.That(LinkGraphFile.TryParse(asset.Text, out LinkGraphFile parsed, out string problem), Is.True, problem);
                Assert.That(parsed.Name, Is.EqualTo(graph));
            }
            (string scene, string route, string graph)[] routes =
            {
                (Builder.StrikeEnvelopes, Builder.StrikeRoute, Builder.StrikeGlowGraph),
                (Builder.TrackedTouch, Builder.TouchRoute, Builder.TouchLevelGraph),
                (Builder.CurvesAndRanges, Builder.PadRoute, Builder.PadGlowGraph),
                (Builder.CurvesAndRanges, Builder.CentredRoute, Builder.PadGlowGraph),
                (Builder.OneGraphTwoPlaces, Builder.EchoRoute, Builder.PadEchoGraph),
            };
            foreach ((string scene, string route, string graph) in routes)
            {
                JsonObject session = (JsonObject)JsonText.Parse(File.ReadAllText(Builder.SessionPath(scene)));
                Assert.That(session["version"], Is.EqualTo(2.0));
                JsonObject r = ((List<object>)session["routes"]).Cast<JsonObject>().Single(x => (string)x["name"] == route);
                LinkGraphFile file = Builder.ReadGraphFile(graph);
                Assert.That(JsonText.Same(r["graph"], file.Graph.ToJson()), Is.True, $"{scene} / {route}: the graph of {graph}");
                Assert.That(r["tick"], Is.EqualTo((double)Builder.Tick));
            }
        }

        // ------------------------------------------------------------------ 1 Strike Envelopes

        private StreamId Strike(ChannelWriter writer, ControlChannel strike, Vector3 point, float impulse, float mass)
        {
            StreamId id = writer.Begin();
            writer.Set(id, H(strike, ChannelSchemas.CollisionFields.Point), point);
            writer.Set(id, H(strike, ChannelSchemas.CollisionFields.Impulse), impulse);
            writer.Set(id, H(strike, ChannelSchemas.CollisionFields.Mass), mass);
            writer.Set(id, H(strike, ChannelSchemas.CollisionFields.ApproachSpeed), impulse / Mathf.Max(0.01f, mass));
            return id;
        }

        [Test]
        public void StrikeEnvelopes_EachGlowOutlivesItsStrikeAndAHeavyBallsLonger()
        {
            Open(Builder.StrikeEnvelopes);
            UseScriptedHub();
            Step(3);
            ControlChannel strikes = Channel(Builder.StrikeChannel), glows = Channel(Builder.GlowChannel);
            ChannelWriter writer = strikes.CreateWriter(this);
            Vector3 lightAt = new(-0.8f, 0f, 0.2f), heavyAt = new(0.8f, 0f, -0.2f), softAt = new(0f, 0f, 0.4f);
            StreamId light = Strike(writer, strikes, lightAt, 6f, 0.2f);
            StreamId heavy = Strike(writer, strikes, heavyAt, 6f, 2f);
            StreamId soft = Strike(writer, strikes, softAt, 1f, 0.2f);

            Dictionary<string, float> peak = new() { ["light"] = 0f, ["heavy"] = 0f, ["soft"] = 0f };
            Dictionary<string, double> gone = new();
            double start = _time + Frame;
            Dictionary<string, Vector3> at = new() { ["light"] = lightAt, ["heavy"] = heavyAt, ["soft"] = softAt };
            for (int f = 0; f < 300 && gone.Count < 3; f++)
            {
                Step(1);
                if (f == 0)
                {
                    writer.End(light);
                    writer.End(heavy);
                    writer.End(soft);
                }
                if (f == 1) Assert.That(strikes.LiveCount, Is.Zero, "the strikes lasted a step");
                // A held glow is ended with its tail lengthened while the envelope holds: it is gone when freed.
                var live = Glows(glows);
                foreach (string k in at.Keys)
                {
                    if (gone.ContainsKey(k)) continue;
                    var mine = live.Where(g => Vector3.Distance(g.where, at[k]) < 1e-3f).ToArray();
                    if (mine.Length == 0) gone[k] = _time - start;
                    else peak[k] = Mathf.Max(peak[k], mine[0].level);
                }
                if (f == 30) Capture(One<Camera>(), "Phase4 1 Strike Envelopes");
            }
            // The envelope lasts (0.03 + 0.25 + 0.15 + 1.2) x time, time 0.5 + mass / 2 x 2 by the mass's declared range.
            Assert.That(gone["light"], Is.InRange(1.63 * 0.7 - 0.05, 1.63 * 0.7 + 0.1), "the light ball's glow: time 0.7");
            Assert.That(gone["soft"], Is.InRange(1.63 * 0.7 - 0.05, 1.63 * 0.7 + 0.1));
            Assert.That(gone["heavy"], Is.InRange(1.63 * 2.5 - 0.05, 1.63 * 2.5 + 0.1), "the heavy ball's glow: time 2.5");
            // The attack (0.03 x 0.7 s) ends between two steps: the peak seen is a little under the amplitude.
            float amplitude = 0.35f + 0.65f * 0.75f;
            Assert.That(peak["light"], Is.InRange(0.85f * amplitude, amplitude + 1e-4f), "the amplitude of impulse 6 of 8");
            Assert.That(peak["heavy"], Is.InRange(0.95f * amplitude, amplitude + 1e-4f), "a slower attack, its top seen");
            Assert.That(peak["soft"], Is.LessThan(peak["light"] - 0.3f), "a soft strike dimmer");
            LinkGraphMap map = One<LinkGraphMap>();
            Assert.That(map.Begun, Is.EqualTo(3));
            Assert.That(map.Ended, Is.EqualTo(3));
            Assert.That(map.TailCut, Is.Zero);
        }

        [Test]
        public void StrikeEnvelopes_TheHubTakesTheGraphWhenItsRouteReadsTheStrikes()
        {
            Open(Builder.StrikeEnvelopes);
            UseScriptedHub();
            Step(3);
            LinkGraphMap map = One<LinkGraphMap>();
            LinkGraphHandOver handOver = One<LinkGraphHandOver>();
            Assert.That(map.enabled, Is.True);
            LinkGraphRoute route = RouteOfSession(Builder.StrikeEnvelopes, Builder.StrikeRoute);
            Step(3);
            Assert.That(handOver.HubWorks, Is.True, "a route reads the strikes");
            Assert.That(map.enabled, Is.False, "the scene's map is off");
            ControlChannel strikes = Channel(Builder.StrikeChannel), glows = Channel(Builder.GlowChannel);
            ChannelWriter writer = strikes.CreateWriter(this);
            Vector3 point = new(0.3f, 0f, 0.1f);
            StreamId id = Strike(writer, strikes, point, 6f, 2f);
            Step(1);
            writer.End(id);
            RunFor(1.0);
            var live = Glows(glows).Where(g => !g.released).ToArray();
            Assert.That(live.Length, Is.EqualTo(1), "the hub's glow outlives its strike");
            Assert.That(Vector3.Distance(live[0].where, point), Is.LessThan(1e-3f));
            Assert.That(live[0].size, Is.EqualTo(0.7f).Within(1e-4f), "the size of 2 kg, by the declared range of mass");
            Assert.That(route.Run.Counters.Begun, Is.EqualTo(1));
            Assert.That(map.Begun, Is.Zero, "the scene did not work it too");
            Assert.That(handOver.Line(), Does.Contain("the hub works"));
        }

        // ------------------------------------------------------------------ 2 Tracked Touch

        private StreamId Touch(ChannelWriter writer, ControlChannel touch, Vector3 position, float approach, float depth)
        {
            StreamId id = writer.Begin();
            writer.Set(id, H(touch, ChannelSchemas.TouchFields.Position), position);
            writer.Set(id, H(touch, ChannelSchemas.TouchFields.ApproachSpeed), approach);
            writer.Set(id, H(touch, ChannelSchemas.TouchFields.Depth), depth);
            return id;
        }

        [Test]
        public void TrackedTouch_TheLevelRisesFollowsTheDepthAndFallsAsTheFingerParts()
        {
            Open(Builder.TrackedTouch);
            foreach (LinkActorMover mover in All<LinkActorMover>()) mover.gameObject.SetActive(false); // the test's own touches only
            UseScriptedHub();
            Step(3);
            ControlChannel touches = Channel(Builder.TouchChannel), glows = Channel(Builder.GlowChannel);
            ChannelWriter writer = touches.CreateWriter(this);
            Vector3 quickAt = new(-0.6f, 0.05f, 0.1f), slowAt = new(0.6f, 0.02f, -0.1f);
            StreamId quick = Touch(writer, touches, quickAt, 1.8f, 0.04f);
            StreamId slow = Touch(writer, touches, slowAt, 0.2f, 0.01f);
            Vector3 floor = Builder.TouchFloor;
            Vector3 quickGlow = new(quickAt.x + floor.x, floor.y, quickAt.z + floor.z), slowGlow = new(slowAt.x + floor.x, floor.y, slowAt.z + floor.z);
            float LevelAt(Vector3 where) => Glows(glows).Where(g => Vector3.Distance(g.where, where) < 1e-3f).Select(g => g.level).DefaultIfEmpty(-1f).First();

            RunFor(0.5);
            // Sustain 0.65, amplitude 0.35 + 0.65 x 1.8 / 2, depth 0.7 + 0.6 x 0.04 / 0.05 (declared ranges).
            float quickAmplitude = 0.35f + 0.65f * 0.9f, slowAmplitude = 0.35f + 0.65f * 0.1f;
            Assert.That(LevelAt(quickGlow), Is.EqualTo(0.65f * quickAmplitude * (0.7f + 0.6f * 0.8f)).Within(1e-3f), "a fast approach, deep");
            Assert.That(LevelAt(slowGlow), Is.EqualTo(0.65f * slowAmplitude * (0.7f + 0.6f * 0.2f)).Within(1e-3f), "a slow approach, shallow");
            writer.Set(quick, H(touches, ChannelSchemas.TouchFields.Depth), 0.01f);
            Step(2);
            Assert.That(LevelAt(quickGlow), Is.EqualTo(0.65f * quickAmplitude * (0.7f + 0.6f * 0.2f)).Within(1e-3f), "follows the depth while the finger stays");
            Capture(One<Camera>(), "Phase4 2 Tracked Touch");

            // A quick parting: release 0.8 x (3 - 2.7 x 0.9); a slow one: 0.8 x (3 - 2.7 x 0.05).
            writer.Set(quick, H(touches, ChannelSchemas.TouchFields.PartSpeed), 1.8f);
            writer.Set(slow, H(touches, ChannelSchemas.TouchFields.PartSpeed), 0.1f);
            writer.End(quick);
            writer.End(slow);
            double ended = _time + Frame;
            double quickGone = double.NaN, slowGone = double.NaN;
            for (int f = 0; f < 240 && (double.IsNaN(quickGone) || double.IsNaN(slowGone)); f++)
            {
                Step(1);
                var live = Glows(glows);
                if (double.IsNaN(quickGone) && !live.Any(g => Vector3.Distance(g.where, quickGlow) < 1e-3f)) quickGone = _time - ended;
                if (double.IsNaN(slowGone) && !live.Any(g => Vector3.Distance(g.where, slowGlow) < 1e-3f)) slowGone = _time - ended;
            }
            Assert.That(quickGone, Is.InRange(0.8 * 0.57 - 0.03, 0.8 * 0.57 + 0.09), "a quick parting, a short release");
            Assert.That(slowGone, Is.InRange(0.8 * 2.865 - 0.03, 0.8 * 2.865 + 0.09), "a slow parting, a long release");
            LinkLevelTrace trace = One<LinkLevelTrace>();
            Assert.That(trace.Count, Is.GreaterThan(100));
            Assert.That(trace.Peak, Is.GreaterThan(0.6f), "the trace drew the rise");
            Assert.That(trace.Latest, Is.Zero);
        }

        [Test]
        public void TrackedTouch_TheScriptedFingersTouchAndTheTraceMoves()
        {
            Open(Builder.TrackedTouch);
            UseScriptedHub();
            RunFor(12.0);
            LinkGraphMap map = One<LinkGraphMap>();
            Assert.That(map.Begun, Is.GreaterThan(0), "the fingers touched");
            LinkLevelTrace trace = One<LinkLevelTrace>();
            Assert.That(trace.Peak, Is.GreaterThan(0.1f));
            Assert.That(One<LineRenderer>().positionCount, Is.EqualTo(trace.Count));
        }

        // ------------------------------------------------------------------ 3 Curves And Ranges

        private static void Press(ChannelWriter writer, ControlChannel pad, StreamId id, Vector2 position, Vector3 world, float speed)
        {
            writer.Set(id, H(pad, ChannelSchemas.PointerFields.Position), position);
            writer.Set(id, H(pad, ChannelSchemas.PointerFields.World), world);
            writer.Set(id, H(pad, ChannelSchemas.PointerFields.Speed), speed);
            writer.Set(id, H(pad, ChannelSchemas.PointerFields.Pressure), 1f);
        }

        [Test]
        public void CurvesAndRanges_APadOfOtherRangesGivesTheSamePicture()
        {
            Open(Builder.CurvesAndRanges);
            foreach (PointerChannelSource source in All<PointerChannelSource>()) source.enabled = false; // the test's own strokes only
            UseScriptedHub();
            Step(3);
            ControlChannel a = Channel(Builder.PadChannel), b = Channel(Builder.RawPadChannel);
            ControlChannel glowA = Channel(Builder.GlowChannel), glowB = Channel(Builder.CentredGlowChannel);
            ChannelWriter wa = a.CreateWriter(this), wb = b.CreateWriter(this);
            StreamId ia = wa.Begin(), ib = wb.Begin();
            Vector3 world = new(0.2f, 0.025f, 0.4f);
            Press(wa, a, ia, new Vector2(0.25f, 0.7f), world, 1.5f);
            Press(wb, b, ib, new Vector2(0.25f, 0.7f), world, 1.5f);
            Step(10);
            var ga = Glows(glowA).Single();
            var gb = Glows(glowB).Single();
            // Across 0.25: keys from (0, 0) to (0.5, 1), smooth with flat slopes, give 0.5 halfway: 0.08 + 0.5 x 0.37.
            Assert.That(ga.size, Is.EqualTo(0.265f).Within(1e-4f));
            Assert.That(gb.size, Is.EqualTo(ga.size).Within(1e-4f), "the same size from the other range");
            Assert.That(gb.level, Is.EqualTo(ga.level).Within(1e-4f), "the same level: speed 3 of 8 is speed 1.5 of 4");
            Assert.That(ga.level, Is.EqualTo(0.3f + 0.7f * 1.5f / 4f).Within(1e-4f));
            Assert.That(Vector4.Distance(gb.tint, ga.tint), Is.LessThan(1e-4f), "the same tint");
            Assert.That(gb.where.y, Is.EqualTo(world.y + 0.03f).Within(1e-5f), "split and joined, lifted");

            Press(wa, a, ia, new Vector2(0.8f, 0.2f), world, 3f);
            Press(wb, b, ib, new Vector2(0.8f, 0.2f), world, 3f);
            Step(30);
            ga = Glows(glowA).Single();
            gb = Glows(glowB).Single();
            Assert.That(gb.size, Is.EqualTo(ga.size).Within(1e-4f));
            Assert.That(Vector4.Distance(gb.tint, ga.tint), Is.LessThan(1e-4f));
            // The second pad's streams pass one map more, which may put them a step behind: its filter too.
            Assert.That(gb.level, Is.EqualTo(ga.level).Within(5e-3f));
            wa.End(ia);
            wb.End(ib);
            Step(30);
            Assert.That(Glows(glowA).Length + Glows(glowB).Length, Is.Zero);
        }

        [Test]
        public void CurvesAndRanges_TheScriptedStrokesDrawOnBothPads()
        {
            Open(Builder.CurvesAndRanges);
            UseScriptedHub();
            RunFor(1.6);
            Capture(One<Camera>(), "Phase4 3 Curves And Ranges");
            RunFor(2.4);
            LinkGraphMap a = Named<LinkGraphMap>("Graph Map A"), b = Named<LinkGraphMap>("Graph Map B");
            Assert.That(a.Begun, Is.GreaterThan(0));
            Assert.That(b.Begun, Is.EqualTo(a.Begun), "the same strokes on both pads");
            Assert.That(Named<LinkGraphMap>("Centring Map").Begun, Is.EqualTo(a.Begun));
        }

        // ------------------------------------------------------------------ 4 One Graph Two Places

        [Test]
        public void OneGraphTwoPlaces_TheSceneAndTheHubDrawTheSameEchoes()
        {
            Open(Builder.OneGraphTwoPlaces);
            UseScriptedHub();
            Step(3);
            LinkEchoDifference difference = One<LinkEchoDifference>();
            RunFor(1.0);
            Assert.That(difference.HubStreams, Is.Zero, "no route yet: the hub writes nothing");
            RunFor(2.0); // the strokes before the route end, and their echoes
            LinkGraphMap map = One<LinkGraphMap>();
            LinkGraphRoute route = RouteOfSession(Builder.OneGraphTwoPlaces, Builder.EchoRoute);
            foreach (ScriptedPointerProvider script in All<ScriptedPointerProvider>()) script.Restart();
            long begunBefore = map.Begun;
            int mostPaired = 0;
            List<float> differences = new();
            ControlChannel sceneEcho = Channel(Builder.SceneEchoChannel), hubEcho = Channel(Builder.HubEchoChannel);
            System.Text.StringBuilder series = new("time\tpointer\tscene\thub\tscene released\n");
            for (int f = 0; f < (int)(5.9 / Frame); f++)
            {
                Step(1);
                mostPaired = Mathf.Max(mostPaired, difference.Paired);
                if (difference.Paired > 0) differences.Add(difference.Current);
                if (f == (int)(1.6 / Frame)) Capture(One<Camera>(), "Phase4 4 One Graph Two Places");
                foreach (int strand in sceneEcho.ActiveStrands.ToArray())
                {
                    StreamView s = sceneEcho.View(strand);
                    int id = s.GetId(H(sceneEcho, ChannelSchemas.PointerFields.Pointer));
                    float hub = float.NaN;
                    foreach (int other in hubEcho.ActiveStrands.ToArray())
                        if (hubEcho.View(other).GetId(H(hubEcho, ChannelSchemas.PointerFields.Pointer)) == id)
                            hub = hubEcho.View(other).GetFloat(H(hubEcho, ChannelSchemas.PointerFields.Pressure));
                    series.Append((f * Frame).ToString("0.000", CultureInfo.InvariantCulture)).Append('\t').Append(id).Append('\t')
                        .Append(s.GetFloat(H(sceneEcho, ChannelSchemas.PointerFields.Pressure)).ToString("0.0000", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(hub.ToString("0.0000", CultureInfo.InvariantCulture)).Append('\t').Append(s.IsReleased).Append('\n');
                }
            }
            Directory.CreateDirectory(LinkPhase3SceneTests.CaptureFolder);
            File.WriteAllText(Path.Combine(LinkPhase3SceneTests.CaptureFolder, "phase4_difference.tsv"), series.ToString());
            File.WriteAllText(Path.Combine(LinkPhase3SceneTests.CaptureFolder, "phase4_difference.txt"),
                $"scene begun {map.Begun - begunBefore}, hub begun {route.Run.Counters.Begun}, most paired {mostPaired}, frames paired {differences.Count}\n" +
                $"difference: peak {difference.Peak.ToString("0.0000", CultureInfo.InvariantCulture)}, " +
                $"median {Median(differences).ToString("0.0000", CultureInfo.InvariantCulture)}\n");
            Assert.That(mostPaired, Is.GreaterThanOrEqualTo(2), "two strokes at once, each in both places");
            Assert.That(route.Run.Counters.Begun, Is.EqualTo(map.Begun - begunBefore), "every stroke in both places");
            Assert.That(Median(differences), Is.LessThan(0.02f), "the same values, but for the hub's delay");
            // The hub's echo comes a frame after the scene's: while the pressure rises (an attack of
            // 0.15 s to 0.7 or more), a frame is about 0.08 of it.
            Assert.That(difference.Peak, Is.LessThan(0.15f), "a frame of the attack at most");
            Assert.That(difference.Text(), Does.Contain("paired"));
        }

        private static float Median(List<float> values)
        {
            if (values.Count == 0) return float.NaN;
            List<float> sorted = values.OrderBy(v => v).ToList();
            return sorted[sorted.Count / 2];
        }

        private static string Capture(Camera camera, string name) => LinkPhase3SceneTests.Capture(camera, name);
    }
}
