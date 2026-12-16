using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.ProcGeo.DemoTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Sonosthesia.ProcGeo.SceneTests
{
    /// <summary>
    /// Opens each Reactive Geometry demo scene in Edit Mode and checks what it must hold
    /// (Phase 7, plan §5.3): no missing script, nothing logged, every host generated with the
    /// counts of <see cref="ReactiveGeometryDemoCatalogue"/>, every deformer, field and effect
    /// bound to a host, and for the Phase 1 to 3 scenes a panel whose tree has the elements its
    /// controller looks up. Whether the controller binds is only known in Play Mode (it binds
    /// in <c>Start</c>): <c>ReactiveGeometryScenePlayModeTests</c> checks it.
    /// </summary>
    public sealed class ReactiveGeometrySceneTests
    {
        private static IEnumerable<TestCaseData> Scenes() =>
            ReactiveGeometryDemoCatalogue.Scenes.Select(scene =>
                new TestCaseData(scene).SetName($"Scene_{scene.Path.Replace('/', '_')}"));

        private readonly List<string> _logged = new();

        private void OnLog(string message, string stackTrace, LogType type)
        {
            if (type != LogType.Log)
                _logged.Add($"{type}: {message}");
        }

        [Test, TestCaseSource(nameof(Scenes))]
        public void SceneOpensWithGeneratedHostsAndBoundComponents(DemoScene demo)
        {
            if (!File.Exists(demo.AssetPath))
                Assert.Ignore($"{demo.AssetPath} does not exist.");
            if (demo.NeedsDemoTrack && !File.Exists(ReactiveGeometryDemoCatalogue.DemoTrackAnalysisPath))
                Assert.Ignore("No demo track: run Sonosthesia/Control Signals/Phase 9/Import Demo Track.");

            if (SceneManager.GetSceneByPath(demo.AssetPath).isLoaded)
                Assert.Ignore($"{demo.AssetPath} is open in the Editor: open another scene first.");

            _logged.Clear();
            Application.logMessageReceived += OnLog;
            Scene scene = default;
            try
            {
                scene = EditorSceneManager.OpenScene(demo.AssetPath, OpenSceneMode.Additive);
                Check(demo, scene);
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
                if (scene.IsValid())
                    EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// <summary>
        /// Two snapshots of the same scene, taken on two openings, are equal: a difference
        /// between a hand-saved scene and the scene its builder writes then comes from the
        /// builder (plan §5.3).
        /// </summary>
        [Test]
        public void SnapshotIsTheSameOnEveryOpening()
        {
            DemoScene demo = ReactiveGeometryDemoCatalogue.Scenes.First(s => s.Path.StartsWith("Phase5/02"));
            if (!File.Exists(demo.AssetPath))
                Assert.Ignore($"{demo.AssetPath} does not exist.");
            if (SceneManager.GetSceneByPath(demo.AssetPath).isLoaded)
                Assert.Ignore($"{demo.AssetPath} is open in the Editor: open another scene first.");

            SortedDictionary<string, string> first = CaptureOnce(demo.AssetPath);
            SortedDictionary<string, string> second = CaptureOnce(demo.AssetPath);
            Assert.That(first.Count, Is.GreaterThan(100));
            Assert.That(SceneSnapshot.Compare(first, second), Is.Empty);

            SortedDictionary<string, string> read = SceneSnapshot.FromJson(SceneSnapshot.ToJson(first));
            Assert.That(SceneSnapshot.Compare(first, read), Is.Empty, "the JSON reads back as written");
        }

        private static SortedDictionary<string, string> CaptureOnce(string path)
        {
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                return SceneSnapshot.Capture(scene);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private void Check(DemoScene demo, Scene scene)
        {
            List<GameObject> objects = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                .Select(transform => transform.gameObject)
                .ToList();

            // 1. No missing script, nothing logged.
            string[] missing = objects
                .Where(o => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(o) > 0)
                .Select(o => o.name)
                .ToArray();
            Assert.That(missing, Is.Empty, "objects with a missing script");

            // 2. Every host generated as the table says.
            ProceduralMeshRenderer[] hosts = Components<ProceduralMeshRenderer>(objects);
            Assert.That(hosts.Select(h => h.name).OrderBy(n => n, StringComparer.Ordinal),
                Is.EqualTo(demo.Hosts.Select(h => h.ObjectName).OrderBy(n => n, StringComparer.Ordinal)),
                "the scene's hosts");
            foreach (DemoHost expected in demo.Hosts)
            {
                ProceduralMeshRenderer host = hosts.Single(h => h.name == expected.ObjectName);
                Assert.That(host.GenerationError, Is.Null, $"{host.name}: generation error");
                Assert.That(host.IsGenerated, Is.True, $"{host.name}: generated");
                Assert.That(host.Resource, Is.Not.Null, $"{host.name}: resource");
                Assert.That(host.VertexCount, Is.EqualTo(expected.Vertices), $"{host.name}: vertices");
                Assert.That(host.TriangleCount, Is.EqualTo(expected.Triangles), $"{host.name}: triangles");
            }

            // 3. Every deformer, field and effect found its host.
            foreach (HostBoundComponent bound in Components<HostBoundComponent>(objects))
                Assert.That(bound.Target, Is.Not.Null, $"{bound.name} ({bound.GetType().Name}): host");
            foreach (NoiseDeformationSource source in Components<NoiseDeformationSource>(objects))
                Assert.That(source.Target, Is.Not.Null, $"{source.name} (NoiseDeformationSource): host");
            foreach (ImpulseWaveSource source in Components<ImpulseWaveSource>(objects))
                Assert.That(source.Target, Is.Not.Null, $"{source.name} (ImpulseWaveSource): host");
            if (demo.Action == DemoAction.TriggerImpulseAndWave)
                Assert.That(Components<ImpulseWaveSource>(objects), Is.Not.Empty, "the sources the action triggers");

            // 4. The panel, its tree and the elements its controller looks up.
            UIDocument[] documents = Components<UIDocument>(objects);
            if (!demo.Panel)
            {
                Assert.That(documents, Is.Empty, "a scene without a panel");
            }
            else
            {
                Assert.That(documents, Has.Length.EqualTo(1), "one panel");
                UIDocument document = documents[0];
                Assert.That(document.panelSettings, Is.Not.Null, "panel settings");
                Assert.That(document.visualTreeAsset, Is.Not.Null, "panel tree");
                Assert.That(document.GetComponent(ControllerType(demo.Folder)), Is.Not.Null,
                    $"a {ControllerType(demo.Folder).Name} beside the panel");

                VisualElement tree = document.visualTreeAsset.Instantiate();
                foreach ((string name, Type type) in ReactiveGeometryDemoCatalogue.PanelElements(demo.Folder))
                {
                    VisualElement element = tree.Q(name);
                    Assert.That(element, Is.Not.Null, $"panel element '{name}'");
                    Assert.That(element, Is.InstanceOf(type), $"panel element '{name}'");
                }
            }

            Assert.That(_logged, Is.Empty, "messages logged while the scene opened");
        }

        private static Type ControllerType(string folder) => folder switch
        {
            "Phase1" => typeof(Phase1SceneController),
            "Phase2" => typeof(Phase2SceneController),
            "Phase3" => typeof(Phase3SceneController),
            _ => throw new ArgumentOutOfRangeException(nameof(folder), folder, "no controller")
        };

        private static T[] Components<T>(IEnumerable<GameObject> objects) where T : Component =>
            objects.SelectMany(o => o.GetComponents<T>()).Where(c => c != null).ToArray();
    }
}
