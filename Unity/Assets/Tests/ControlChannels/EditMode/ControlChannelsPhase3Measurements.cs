using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Channels.Tests;
using Sonosthesia.Channels.XR;
using Sonosthesia.ControlChannels.Demos;
using Unity.Scripting.LifecycleManagement;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using B = Sonosthesia.ControlChannels.Editor.ControlChannelsPhase3Builder;

namespace Sonosthesia.ControlChannels.SceneTests
{
    /// <summary>
    /// The cost of a frame of scenes 1 and 6 of Control Channels Phase 3 (plan §6, M10): the
    /// scripted actors or hands, the touch sources, the pools and the hub's step with its
    /// operations (scene 6: <c>Smooth</c>). Explicit, category <c>ChannelsPerformance</c>.
    /// </summary>
    [Explicit, Category(ChannelsProbe.Category), NoAutoStaticsCleanup]
    public sealed class ControlChannelsPhase3Measurements
    {
        private Scene _scene;

        [TearDown]
        public void TearDown()
        {
            if (_scene.IsValid() && _scene.isLoaded)
                EditorSceneManager.CloseScene(_scene, true);
            _scene = default;
        }

        [TestCase(B.TouchPads)]
        [TestCase(B.Hands)]
        public void AFrameOfTheScene(string name)
        {
            string path = B.ScenePath(name);
            if (!File.Exists(path))
                Assert.Ignore($"{path} has not been generated: run Sonosthesia/Control Channels/Phase 3/Create All.");
            if (SceneManager.GetSceneByPath(path).isLoaded)
                Assert.Ignore($"{path} is open in the Editor.");
            _scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            T[] All<T>() where T : Component => _scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();

            ControlChannelHub hub = All<ControlChannelHub>().Single();
            hub.ClockMode = ChannelClockMode.Manual;
            TouchMover[] movers = All<TouchMover>();
            HandPuppet[] puppets = All<HandPuppet>();
            HandTouchActors[] hands = All<HandTouchActors>();
            TouchSource[] sources = All<TouchSource>();
            StreamPool[] pools = All<StreamPool>();
            double time = 12.0;
            void Frame()
            {
                time += 1.0 / 60.0;
                hub.ManualTime = time;
                foreach (TouchMover mover in movers) mover.Place(time);
                foreach (HandPuppet puppet in puppets) puppet.Pose(time);
                foreach (HandTouchActors hand in hands) hand.Tick();
                foreach (TouchSource source in sources) source.Tick();
                foreach (StreamPool pool in pools) pool.Refresh();
                hub.StepManual(time);
            }

            for (int i = 0; i < 600; i++) Frame();
            int actors = All<TouchActor>().Length;
            long begunBefore = 0;
            for (int c = 0; c < hub.ChannelCount; c++) begunBefore += hub.GetChannel(c).Counters.Begun;
            ChannelsProbe.Timing timing = ChannelsProbe.PerCall(Frame, calls: 300, runs: 7);
            long begun = -begunBefore;
            for (int c = 0; c < hub.ChannelCount; c++) begun += hub.GetChannel(c).Counters.Begun;
            ChannelsProbe.Report($"{name}: {timing} per frame ({movers.Length} movers, {hands.Length} hands, {actors} touch actors, " +
                                 $"{sources.Length} pads, {hub.ChannelCount} channels); {begun} streams begun while timed");
            Assert.That(begun, Is.GreaterThan(0));
        }
    }
}
