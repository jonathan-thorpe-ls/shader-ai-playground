using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Signals.Editor;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.ControlSignals.SceneTests
{
    /// <summary>Generated graphs must be readable (Design.md §15.5, Phase 6 §7).</summary>
    public sealed class ControlGraphLayoutTests
    {
        private const string FixturePath = "Assets/Scenes/ControlSignals/LayoutFixture.controlgraph";

        private static IEnumerable<string> GeneratedGraphs() =>
            AssetDatabase.FindAssets("", new[] { "Assets/Scenes/ControlSignals" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => path.StartsWith("Assets/Scenes/ControlSignals/Phase") && path.EndsWith(".controlgraph"))
                .OrderBy(path => path);

        [Test]
        public void GeneratedGraphs_HaveNoOverlapsOrHiddenWires()
        {
            List<string> paths = GeneratedGraphs().ToList();
            if (paths.Count == 0)
                Assert.Ignore("No generated graphs; run the Sonosthesia/Control Signals builders.");
            var problems = new List<string>();
            foreach (string path in paths)
            {
                var graph = GraphDatabase.LoadGraph<ControlSignalGraph>(path);
                problems.AddRange(ControlGraphLayout.Check(graph).Select(problem => $"{path}: {problem}"));
            }
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        [TearDown]
        public void DeleteFixture() => AssetDatabase.DeleteAsset(FixturePath);

        [Test]
        public void Check_ReportsOverlap_AndApplyResolvesItDeterministically()
        {
            var graph = GraphDatabase.CreateGraph<ControlSignalGraph>(FixturePath);
            var nodes = new List<INode>();
            for (int chain = 0; chain < 3; chain++)
            {
                var input = new ControlInputNode { Position = Vector2.zero };
                var remap = new RemapNode { Position = new Vector2(50f, 20f) };
                var output = new ControlOutputNode { Position = new Vector2(100f, 40f) };
                graph.AddNode(input);
                graph.AddNode(remap);
                graph.AddNode(output);
                graph.Connect(input.GetOutputPorts().First(), remap.GetInputPortByName("In"));
                graph.Connect(remap.GetOutputPorts().First(), output.GetInputPortByName(ControlOutputNode.ValuePort));
                nodes.AddRange(new INode[] { input, remap, output });
            }

            Assert.That(ControlGraphLayout.Check(graph), Is.Not.Empty, "stacked nodes are reported");

            ControlGraphLayout.Apply(graph);
            Assert.That(ControlGraphLayout.Check(graph), Is.Empty, () => string.Join("\n", ControlGraphLayout.Check(graph)));

            Vector2[] first = nodes.Select(node => node.Position).ToArray();
            ControlGraphLayout.Apply(graph);
            Assert.That(nodes.Select(node => node.Position).ToArray(), Is.EqualTo(first), "layout is stable");

            // Left to right: input, remap, output columns.
            Assert.That(nodes[0].Position.x, Is.LessThan(nodes[1].Position.x));
            Assert.That(nodes[1].Position.x, Is.LessThan(nodes[2].Position.x));
        }
    }
}
