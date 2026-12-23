using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Tests;
using Sonosthesia.Signals;
using Sonosthesia.Testing;
using Unity.Scripting.LifecycleManagement;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Builder = Sonosthesia.ControlChannels.Editor.ControlChannelsPhase2Builder;

namespace Sonosthesia.ControlChannels.SceneTests
{
    /// <summary>
    /// Phase 2 M11: scene 6 (a graph per stream) at 8, 64 and 256 objects, to set beside K3 (the
    /// cost of a target with its own source, 3.9 to 4.7 µs per target). The scene's hub, pool,
    /// graph and prefab, with N streams held live: per frame, the hub steps (the pool's handlers
    /// run, Stream Signals among them), then every object's target evaluates (Stream Signals'
    /// Contribute, the graph, the routes to its material and light). Explicit, in the category
    /// <c>ChannelsPerformance</c>; the report goes to <c>Temp/ChannelsPerformance</c>.
    /// </summary>
    [Explicit, Category(ChannelsProbe.Category), NoAutoStaticsCleanup]
    public sealed class ControlChannelsPhase2Measurements
    {
        private Scene _scene;

        [TearDown]
        public void TearDown()
        {
            if (_scene.IsValid() && _scene.isLoaded)
                EditorSceneManager.CloseScene(_scene, true);
            _scene = default;
        }

        private ChannelsProbe.Timing Measure(int objects, out long bytes, out long buildBytes)
        {
            string path = Builder.ScenePath(Builder.StreamGraphs);
            if (!File.Exists(path))
                Assert.Ignore($"{path} has not been generated: run Sonosthesia/Control Channels/Phase 2/Create All.");
            if (SceneManager.GetSceneByPath(path).isLoaded)
                Assert.Ignore($"{path} is open in the Editor.");
            _scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            T One<T>() where T : Component => _scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).Single();

            ControlChannelHub hub = One<ControlChannelHub>();
            hub.ClockMode = ChannelClockMode.Manual;
            hub.SetDeclarations(new[] { new ChannelDeclaration("notes", ChannelSchemas.EmptyName, Builder.StreamFields, objects, objects) });
            One<ChannelSequencer>().enabled = false; // the test writes the streams itself
            StreamPool pool = One<StreamPool>();
            pool.Configure("notes", pool.Prefab, null, objects);
            Assert.That(hub.TryGetChannel("notes", out ControlChannel notes), Is.True);
            ChannelWriter writer = notes.CreateWriter(this);
            ChannelFieldHandle place = notes.Schema.GetHandle("place"), hue = notes.Schema.GetHandle("hue"), level = notes.Schema.GetHandle("level");

            double time = 10.0;
            hub.ManualTime = time;
            pool.Refresh();
            ControlSignalTarget[] targets = null;
            void Frame()
            {
                time += 1.0 / 60.0;
                hub.ManualTime = time;
                pool.Refresh();
                hub.StepManual(time);
                ControlFrameHeader header = ControlFrameHeader.Forward(time, 1.0 / 60.0);
                for (int i = 0; i < targets.Length; i++)
                    targets[i].Evaluate(header);
            }

            buildBytes = AllocationProbe.AllocatedBytes(() =>
            {
                for (int i = 0; i < objects; i++)
                {
                    StreamId id = writer.Begin();
                    writer.Set(id, place, new Vector3(i % 16, i / 16, 0f));
                    writer.Set(id, hue, i / (float)objects);
                    writer.Set(id, level, 1f);
                }
                pool.Refresh();
                hub.StepManual(time);
            });
            targets = pool.GetComponentsInChildren<ControlSignalTarget>(false);
            Assert.That(targets.Length, Is.EqualTo(objects), "an object per stream");
            for (int i = 0; i < 120; i++) Frame();
            bytes = AllocationProbe.SteadyAllocation(Frame);
            ChannelsProbe.Timing timing = ChannelsProbe.PerCall(Frame, calls: objects >= 256 ? 100 : 300, runs: 7);
            Assert.That(notes.LiveCount, Is.EqualTo(objects));
            foreach (ControlSignalTarget target in targets)
                Assert.That(target.Problems, Is.Empty, () => string.Join("\n", target.Problems));
            Assert.That(targets[0].TryGetOutput(Builder.IntensityOutput, out float _), Is.True);
            EditorSceneManager.CloseScene(_scene, true);
            _scene = default;
            return timing;
        }

        [Test]
        public void StreamGraphs_At8_64_256Objects()
        {
            List<string> lines = new();
            foreach (int objects in new[] { 8, 64, 256 })
            {
                ChannelsProbe.Timing timing = Measure(objects, out long bytes, out long buildBytes);
                Assert.That(bytes, Is.Zero, $"{objects} objects: steady frames");
                lines.Add($"{objects} objects: {timing} per frame, {timing.Median * 1000.0 / objects:0.00} µs per object; " +
                          $"{buildBytes} bytes to begin them all ({buildBytes / (double)objects:0} per object: the pool makes and activates each)");
            }
            ChannelsProbe.Report($"6 Stream Graphs, the scene's graph per object (envelope, HSV colour, material and light routes), " +
                                 $"hub step and every target's evaluation: {string.Join("; ", lines)}; 0 bytes in steady frames");
        }
    }
}
