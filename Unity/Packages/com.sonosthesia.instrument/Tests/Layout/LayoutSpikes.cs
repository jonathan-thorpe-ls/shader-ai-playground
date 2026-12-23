using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Testing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Instrument.Layout.Tests
{
    /// <summary>
    /// The spikes of M1 that are measured (plan §5.1): S3, the cost of a physics step of a layout
    /// of 128 touch volumes and of 128 collision sources at rest; S5, what a scene that refers to
    /// the library depends on. Explicit; reports in <c>Temp/VirtualInstrument</c>.
    /// </summary>
    [Explicit]
    public sealed class LayoutSpikes
    {
        private const string Folder = "Temp/VirtualInstrument";

        [SetUp]
        public void SetUp() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        private static PitchedLayout Layout(ContactKind contact, int count)
        {
            GameObject hubObject = new("Hub");
            ControlChannelHub hub = hubObject.AddComponent<ControlChannelHub>();
            hub.Configure(ChannelClockMode.Manual, true,
                new ChannelDeclaration("layout-touch", ChannelSchemas.PitchedTouchName, "", 16, 16),
                new ChannelDeclaration("layout-strike", ChannelSchemas.PitchedCollisionName, "", 16, 16));
            LayoutDefinition d = ArrangementTests.Definition(ArrangementKind.Grid, "", count: count);
            d.grid.columns = 16;
            d.grid.rows = count / 16;
            d.grid.cell = new Vector2(0.06f, 0.06f);
            d.templates[0].size = new Vector3(0.05f, 0.02f, 0.05f);
            d.templates[0].contact = contact;
            GameObject root = new("Layout");
            root.transform.SetParent(hubObject.transform, false);
            PitchedLayout layout = root.AddComponent<PitchedLayout>();
            layout.Configure(d, ArrangementTests.Library);
            layout.Rebuild(RuntimeElementFactory.Instance);
            return layout;
        }

        private static (double microseconds, long bytes) Measure(Action step, int steps)
        {
            for (int i = 0; i < 50; i++) step();
            Stopwatch watch = Stopwatch.StartNew();
            for (int i = 0; i < steps; i++) step();
            watch.Stop();
            // Measured apart from the time, with the profiler's counter (LayoutProbe).
            void Steps()
            {
                for (int i = 0; i < steps; i++) step();
            }
            long bytes = AllocationProbe.SteadyAllocation(Steps);
            return (watch.Elapsed.TotalMilliseconds * 1000.0 / steps, bytes);
        }

        [Test]
        public void S3_TheCostOfAStepOfALayoutAtRest()
        {
            StringBuilder report = new();
            report.AppendLine("S3: one physics step of a layout of 128 elements, nothing touching (Edit Mode, sources ticked by hand, mean of 500 steps)");
            report.AppendLine("case                                   µs/step   bytes/step");

            PitchedLayout touchLayout = Layout(ContactKind.Touch, 128);
            ControlChannelHub hub = touchLayout.GetComponentInParent<ControlChannelHub>();
            List<PitchedElement> elements = new();
            touchLayout.GetElements(elements);
            Assert.That(elements.Count, Is.EqualTo(128));
            TouchSource[] touches = elements.ConvertAll(e => e.GetComponent<TouchSource>()).ToArray();
            double time = 1.0;
            void TouchStep()
            {
                time += 0.02;
                hub.ManualTime = time;
                foreach (TouchSource s in touches) s.Tick();
                hub.StepManual(time);
            }
            List<GameObject> actors = new();
            foreach (int count in new[] { 0, 2, 10 })
            {
                while (actors.Count < count)
                {
                    GameObject actor = new($"finger {actors.Count}");
                    actor.AddComponent<SphereCollider>().radius = 0.008f;
                    actor.AddComponent<TouchActor>();
                    // Above the layout, 5 cm clear of every key: tested, never inside.
                    actor.transform.position = new Vector3(-0.4f + 0.08f * actors.Count, 0.06f, 0f);
                    actors.Add(actor);
                }
                (double us, long bytes) = Measure(TouchStep, 500);
                report.AppendLine($"128 touch volumes, {count,2} actors near      {us,8:0.0}   {bytes / 500.0,9:0.0}");
                Assert.That(hub.TryGetChannel("layout-touch", out ControlChannel channel), Is.True, "the channel");
                Assert.That(channel.InUse, Is.EqualTo(0), "nothing touched");
            }
            foreach (GameObject actor in actors) Object.DestroyImmediate(actor);
            Object.DestroyImmediate(hub.gameObject);

            PitchedLayout strikeLayout = Layout(ContactKind.Collision, 128);
            ControlChannelHub strikeHub = strikeLayout.GetComponentInParent<ControlChannelHub>();
            strikeLayout.GetElements(elements);
            CollisionChannelSource[] strikes = elements.ConvertAll(e => e.GetComponent<CollisionChannelSource>()).ToArray();
            void StrikeStep()
            {
                time += 0.02;
                strikeHub.ManualTime = time;
                foreach (CollisionChannelSource s in strikes) s.Tick();
                strikeHub.StepManual(time);
            }
            (double sus, long sbytes) = Measure(StrikeStep, 500);
            report.AppendLine($"128 collision sources                  {sus,8:0.0}   {sbytes / 500.0,9:0.0}");

            Directory.CreateDirectory(Folder);
            File.WriteAllText($"{Folder}/P2-S3.txt", report.ToString());
            UnityEngine.Debug.Log(report.ToString());
        }

        [Test]
        public void S5_ASceneThatRefersToTheLibraryDependsOnItsFiles()
        {
            const string path = TestAssets.Folder + "/S5.unity";
            PitchedLayout layout = Layout(ContactKind.Touch, 16);
            layout.Definition.pitches.tuning = "shruti-22";
            layout.Definition.pitches.scale = "raga-yaman-22";
            TestAssets.Begin();
            EditorSceneManager.SaveScene(layout.gameObject.scene, path);
            try
            {
                string[] dependencies = AssetDatabase.GetDependencies(path, true);
                StringBuilder report = new();
                report.AppendLine("S5: what a saved scene with a layout depends on (what a player build would take with it)");
                foreach (string d in dependencies)
                    if (d.Contains("PitchLibrary")) report.AppendLine("  " + d);
                Directory.CreateDirectory(Folder);
                File.WriteAllText($"{Folder}/P2-S5.txt", report.ToString());
                Assert.That(dependencies, Has.Some.EndsWith("PitchLibrary.asset"));
                Assert.That(dependencies, Has.Some.EndsWith("shruti-22.scl"));
                Assert.That(dependencies, Has.Some.EndsWith("raga-yaman-22.scale"));
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                TestAssets.Clear();
            }
        }
    }
}
