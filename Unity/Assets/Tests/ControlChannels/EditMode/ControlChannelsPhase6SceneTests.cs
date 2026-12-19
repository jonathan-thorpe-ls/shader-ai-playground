using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.ControlChannels.Demos;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using B = Sonosthesia.ControlChannels.Editor.ControlChannelsPhase6Builder;
using F = Sonosthesia.Channels.ChannelSchemas.TouchFields;

namespace Sonosthesia.ControlChannels.SceneTests
{
    /// <summary>
    /// The scene tests of Control Channels Phase 6 (plan §5.5, M6). Scene 2 is driven frame by
    /// frame as Play Mode would: the press scripts place their actors, the touch source tests its
    /// pad, the pool follows and the hub steps on a manual clock; the fields of each touch are
    /// checked against what the scripts did. Scene 1 needs the physics and plays in the Play Mode
    /// tests; here only its parts are checked. A scene that has not been generated, or that is
    /// open in the Editor, is reported as ignored.
    /// </summary>
    public sealed class ControlChannelsPhase6SceneTests
    {
        private const double Frame60 = 1.0 / 60.0;
        private const double Start = 20.0; // a whole number of periods: every press starts at its beginning
        private Scene _scene;
        private PressScript[] _presses;
        private TouchSource[] _sources;
        private StreamPool[] _pools;
        private ControlChannelHub _hub;
        private double _last;

        [TearDown]
        public void TearDown()
        {
            if (_scene.IsValid() && _scene.isLoaded)
                EditorSceneManager.CloseScene(_scene, true);
            _scene = default;
        }

        private void Open(string name)
        {
            string path = B.ScenePath(name);
            if (!File.Exists(path))
                Assert.Ignore($"{path} has not been generated: run Sonosthesia/Control Channels/Phase 6/Create All.");
            if (SceneManager.GetSceneByPath(path).isLoaded)
                Assert.Ignore($"{path} is open in the Editor.");
            _scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            _presses = All<PressScript>();
            _sources = All<TouchSource>();
            _pools = All<StreamPool>();
            _hub = One<ControlChannelHub>();
            Assert.That(_hub.Problems, Is.Empty, () => string.Join("\n", _hub.Problems));
            _hub.ClockMode = ChannelClockMode.Manual;
            _hub.ManualTime = Start;
            _last = Start;
            foreach (PressScript press in _presses) press.Place(Start);
        }

        private T[] All<T>() where T : Component =>
            _scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

        private T One<T>() where T : Component
        {
            T[] found = All<T>();
            Assert.That(found.Length, Is.EqualTo(1), $"one {typeof(T).Name} in the scene");
            return found[0];
        }

        private void Step(double time)
        {
            _hub.ManualTime = time;
            foreach (PressScript press in _presses) press.Place(time);
            foreach (TouchSource source in _sources) source.Tick();
            foreach (StreamPool pool in _pools) pool.Refresh();
            _hub.StepManual(time);
            _last = time;
        }

        private static float Float(ControlChannel channel, int strand, string field) =>
            channel.View(strand).GetFloat(channel.Schema.GetHandle(field));

        /// <summary>What a touch showed: the largest of each changing field while live, the entry fields and the part speed.</summary>
        private sealed class Touch
        {
            public int Actor;
            public float Incidence, ApproachSpeed, Mass, ActorSharpness, ActorHardness, SourceSharpness, SourceHardness;
            public float Depth, Slide, Twist, PartSpeed = -1f;
            public StreamEndReason Reason;
            public bool Ended;
        }

        // ------------------------------------------------------------------ 1 Strike Detail

        [Test]
        public void StrikeDetail_HasItsParts()
        {
            Open(B.StrikeDetail);
            Assert.That(_hub.TryGetChannel("collision", out ControlChannel channel), Is.True);
            Assert.That(channel.Schema.Name, Is.EqualTo(ChannelSchemas.CollisionName));
            CollisionChannelSource source = One<CollisionChannelSource>();
            source.Tick(); // binds
            Assert.That(source.Problem, Is.Null);
            ContactProfile.Read(source, out float sharpness, out float hardness);
            Assert.That(sharpness, Is.EqualTo(B.PlateSharpness));
            Assert.That(hardness, Is.EqualTo(B.PlateHardness));
            StrikeLauncher launcher = One<StrikeLauncher>();
            StrikeLauncher.Strike[] plan = Enumerable.Range(0, 24).Select(n => launcher.Plan(n)).ToArray();
            Assert.That(plan.Min(s => s.Elevation), Is.EqualTo(10f).Within(1e-4f), "the angles sweep from 10 degrees");
            Assert.That(plan.Max(s => s.Elevation), Is.EqualTo(90f).Within(1e-4f), "to 90");
            Assert.That(plan.Max(s => s.Speed) / plan.Min(s => s.Speed), Is.EqualTo(8f).Within(1e-3f), "the speeds from 0.5 to 4 m/s");
            Assert.That(plan.Max(s => s.Mass) / plan.Min(s => s.Mass), Is.EqualTo(25f).Within(1e-3f), "the masses from 0.2 to 5 kg");
            float gentlest = Enumerable.Range(0, 24).Select(n => launcher.Plan(n))
                .Min(s => s.Speed * Mathf.Sin(s.Elevation * Mathf.Deg2Rad));
            Assert.That(One<PhysicsBounceThreshold>().Threshold, Is.LessThan(gentlest),
                "the gentlest strike arrives above the bounce threshold and bounces");
            One<ColumnRow>();
            StreamPool pool = One<StreamPool>();
            pool.Refresh(); // binds
            Assert.That(pool.Problem, Is.Null);
            Assert.That(pool.Prefab.GetComponent<ContactArrows>(), Is.Not.Null);
            Assert.That(pool.Prefab.GetComponent<StreamBars>().Count, Is.EqualTo(3));
        }

        // ------------------------------------------------------------------ 2 Touch Detail

        [Test]
        public void TouchDetail_EveryPressShowsItsDepthSlideTwistAndPartSpeed()
        {
            Open(B.TouchDetail);
            TouchSource source = One<TouchSource>();
            Step(Start); // binds
            ControlChannel channel = source.Channel;
            Assert.That(channel, Is.Not.Null);
            Assert.That(_presses.Length, Is.EqualTo(B.Actors.Length));
            ChannelFieldHandle actorHandle = channel.Schema.GetHandle(F.Actor);
            Dictionary<StreamId, Touch> touches = new();

            int frames = (int)System.Math.Round(2 * PressScript.Period / Frame60);
            for (int i = 1; i <= frames; i++)
            {
                double time = Start + i * Frame60;
                Step(time);
                foreach (int strand in channel.ActiveStrands)
                {
                    StreamView view = channel.View(strand);
                    if (!touches.TryGetValue(view.Id, out Touch t))
                    {
                        touches[view.Id] = t = new Touch
                        {
                            Actor = view.GetId(actorHandle),
                            Incidence = Float(channel, strand, F.Incidence),
                            ApproachSpeed = Float(channel, strand, F.ApproachSpeed),
                            Mass = Float(channel, strand, F.Mass),
                            ActorSharpness = Float(channel, strand, F.ActorSharpness),
                            ActorHardness = Float(channel, strand, F.ActorHardness),
                            SourceSharpness = Float(channel, strand, F.SourceSharpness),
                            SourceHardness = Float(channel, strand, F.SourceHardness),
                        };
                    }
                    if (!view.IsLive) continue;
                    t.Depth = Mathf.Max(t.Depth, Float(channel, strand, F.Depth));
                    t.Slide = Mathf.Max(t.Slide, Float(channel, strand, F.Slide));
                    t.Twist = Mathf.Max(t.Twist, Mathf.Abs(Float(channel, strand, F.Twist)));
                }
                foreach (StrandEvent end in channel.Ended)
                    if (touches.TryGetValue(end.Id, out Touch t))
                    {
                        t.Ended = true;
                        t.Reason = end.Reason;
                        t.PartSpeed = Float(channel, end.Strand, F.PartSpeed);
                    }
            }

            Assert.That(source.Problem, Is.Null);
            Assert.That(touches.Count, Is.EqualTo(2 * _presses.Length), "each actor pressed once a period");
            PressScript first = _presses[0];
            float incidence = Mathf.Sin(first.EntryElevation * Mathf.Deg2Rad);
            foreach (PressScript press in _presses)
            {
                int id = InteractionEndpoint.IdOf(press);
                var authored = B.Actors.First(a => a.name == press.name);
                List<Touch> own = touches.Values.Where(t => t.Actor == id).ToList();
                Assert.That(own.Count, Is.EqualTo(2), press.name);
                foreach (Touch t in own)
                {
                    string at = press.name;
                    Assert.That(t.Ended, Is.True, at);
                    Assert.That(t.Reason, Is.EqualTo(StreamEndReason.Released), at);
                    Assert.That(t.Incidence, Is.EqualTo(incidence).Within(0.03f), $"{at}: incidence");
                    Assert.That(t.ApproachSpeed, Is.EqualTo(press.DescentSpeed * incidence).Within(0.05f * press.DescentSpeed), $"{at}: approach");
                    Assert.That(t.Mass, Is.EqualTo(authored.mass).Within(1e-5f), $"{at}: mass");
                    Assert.That(t.ActorSharpness, Is.EqualTo(authored.sharpness).Within(1e-5f), $"{at}: sharpness");
                    Assert.That(t.ActorHardness, Is.EqualTo(authored.hardness).Within(1e-5f), $"{at}: hardness");
                    Assert.That(t.SourceSharpness, Is.EqualTo(B.PadSharpness).Within(1e-5f), $"{at}: pad sharpness");
                    Assert.That(t.SourceHardness, Is.EqualTo(B.PadHardness).Within(1e-5f), $"{at}: pad hardness");
                    Assert.That(t.Depth, Is.EqualTo(press.Depth).Within(0.002f), $"{at}: depth");
                    // The slanted entry slides too: depth / tan(elevation) across the normal while going in.
                    float slide = press.Slide + press.Depth / Mathf.Tan(press.EntryElevation * Mathf.Deg2Rad);
                    Assert.That(t.Slide, Is.EqualTo(slide).Within(0.01f * slide), $"{at}: slide");
                    Assert.That(t.Twist, Is.EqualTo(Mathf.Abs(press.Turn)).Within(2f), $"{at}: twist");
                    Assert.That(t.PartSpeed, Is.EqualTo(press.LiftSpeed).Within(0.05f * press.LiftSpeed), $"{at}: part speed");
                }
            }
        }

        [Test]
        public void TouchDetail_TheReadoutsFollowTheirTouchesAndShowTheirBars()
        {
            Open(B.TouchDetail);
            StreamPool pool = One<StreamPool>();
            // Halfway through the turn: pressed, slid, turning.
            double until = Start + (PressScript.TurnStart + PressScript.TurnEnd) / 2;
            for (double time = Start + Frame60; time <= until; time += Frame60)
                Step(time);
            Assert.That(pool.Problem, Is.Null);
            StreamBars[] bars = All<StreamBars>().Where(b => b.gameObject.activeInHierarchy).ToArray();
            Assert.That(bars.Length, Is.EqualTo(_presses.Length), "a readout per touch");
            foreach (StreamBars readout in bars)
            {
                Assert.That(readout.HeightOf(0), Is.EqualTo(0.02f * B.DepthBar).Within(0.02f), "depth bar");
                Assert.That(readout.HeightOf(1), Is.EqualTo(0.3f * B.SlideBar).Within(0.02f), "slide bar");
                Assert.That(readout.HeightOf(2), Is.GreaterThan(0.02f), "twist bar, half a turn");
                Assert.That(readout.GetComponent<StreamText>().Text.text, Does.Contain("kg"));
            }
        }
    }
}
