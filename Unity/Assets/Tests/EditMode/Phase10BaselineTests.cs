using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Unity.GraphToolkit.Editor;
using UnityEngine;

namespace Sonosthesia.ControlSignals.SceneTests
{
    /// <summary>
    /// Phase 10 baseline (plan §13 M5): every Phase 9 scene's outputs at 20
    /// times across its Timeline, written once before the builders change and
    /// compared after every regeneration. The baseline lives in
    /// <c>Temp/Phase10Baseline</c> (not committed): without it the comparison
    /// reports itself as ignored.
    /// </summary>
    public sealed class Phase10BaselineTests
    {
        public const string Folder = "Temp/Phase10Baseline";
        private const string Root = "Assets/TestScenes/ControlSignalsPhase9/";
        private const int Times = 20;
        private const string MemorySuffix = ".mem";
        private const float Tolerance = 1e-5f;

        [Serializable]
        public sealed class Output
        {
            public string name;
            public int kind;
            public int valueType;
            /// <summary>Continuous: the value at each time, component by component. Event: the event count at each time.</summary>
            public float[] values;
        }

        [Serializable]
        public sealed class Baseline
        {
            public string scene;
            public int graphNodes;
            public int operations;
            public int inputs;
            public double duration;
            public List<Output> outputs = new();
        }

        public static IEnumerable<string> Scenes()
        {
            foreach (string group in new[] { "Display", "Physics" })
            {
                string folder = Root + group;
                if (!Directory.Exists(folder))
                    continue;
                foreach (string path in Directory.GetFiles(folder, "*.unity").OrderBy(p => p, StringComparer.Ordinal))
                    yield return path.Replace('\\', '/');
            }
        }

        private static IEnumerable<TestCaseData> Cases(string prefix) =>
            Scenes().Select(path => new TestCaseData(path).SetName(prefix + "_" + Path.GetFileName(Path.GetDirectoryName(path)) + "_" +
                                                              Path.GetFileNameWithoutExtension(path)));

        private static IEnumerable<TestCaseData> WriteCases() => Cases("Phase10_Baseline_Write");
        private static IEnumerable<TestCaseData> CompareCases() => Cases("Phase10_Baseline_Compare");

        private static string FileOf(string scene) =>
            $"{Folder}/{Path.GetFileName(Path.GetDirectoryName(scene))}_{Path.GetFileNameWithoutExtension(scene)}.json";

        /// <summary>What a scene's target gives at 20 times, each reached by a seek.</summary>
        public static Baseline Measure(string scenePath)
        {
            using var driver = new ControlSignalsSceneDriver(scenePath);
            CompiledControlGraph compiled = driver.Target.Graph;
            string graphPath = Path.ChangeExtension(scenePath, ".controlgraph");
            ControlSignalGraph graph = GraphDatabase.LoadGraph<ControlSignalGraph>(graphPath);
            var baseline = new Baseline
            {
                scene = scenePath,
                graphNodes = graph != null ? graph.GetNodes().Count() : -1,
                operations = compiled.OperationCount,
                inputs = compiled.InputCount,
                duration = driver.Director.duration
            };
            ControlGraphExecutor executor = driver.Target.Executor;
            var values = new List<float>[compiled.OutputCount];
            for (int index = 0; index < values.Length; index++)
                values[index] = new List<float>();
            for (int step = 0; step < Times; step++)
            {
                double time = baseline.duration * (step + 0.5) / Times;
                driver.Seek(time);
                for (int index = 0; index < compiled.OutputCount; index++)
                {
                    ControlGraphOutput output = compiled.GetOutput(index);
                    if (output.Kind == ControlSignalKind.Continuous)
                        foreach (float value in executor.GetOutputValue(index))
                            values[index].Add(value);
                    else
                        values[index].Add(executor.GetOutputEventCount(index));
                }
            }
            for (int index = 0; index < compiled.OutputCount; index++)
            {
                ControlGraphOutput output = compiled.GetOutput(index);
                baseline.outputs.Add(new Output
                {
                    name = output.Name,
                    kind = (int)output.Kind,
                    valueType = output.ValueType,
                    values = values[index].ToArray()
                });
            }
            return baseline;
        }

        /// <summary>Writes the baseline. Run once, before the Phase 9 builders change.</summary>
        [Test, Explicit("Writes Temp/Phase10Baseline: run before changing the Phase 9 builders.")]
        [TestCaseSource(nameof(WriteCases))]
        public void Write(string scenePath)
        {
            Directory.CreateDirectory(Folder);
            Baseline baseline = Measure(scenePath);
            File.WriteAllText(FileOf(scenePath), JsonUtility.ToJson(baseline, true));
            TestContext.WriteLine($"{scenePath}: {baseline.graphNodes} nodes, {baseline.operations} operations, " +
                                  $"{baseline.inputs} inputs, {baseline.outputs.Count} outputs");
        }

        /// <summary>
        /// The scene as generated now gives the same outputs as the baseline:
        /// the same names, and the same value at every time for every output
        /// without memory (plan §11, Scenes before and after).
        /// </summary>
        [Test]
        [TestCaseSource(nameof(CompareCases))]
        public void Compare(string scenePath)
        {
            string file = FileOf(scenePath);
            if (!File.Exists(file))
                Assert.Ignore($"No baseline at {file}: run the explicit Phase10BaselineTests.Write first.");
            Baseline before = JsonUtility.FromJson<Baseline>(File.ReadAllText(file));
            Baseline now = Measure(scenePath);
            TestContext.WriteLine($"{scenePath}: nodes {before.graphNodes} → {now.graphNodes}, operations {before.operations} → {now.operations}");

            var names = new HashSet<string>(now.outputs.Select(o => o.name));
            var expectedNames = new HashSet<string>(before.outputs.Select(o => o.name));
            Assert.That(names.Except(expectedNames), Is.Empty, "outputs that are new");
            Assert.That(expectedNames.Except(names), Is.Empty, "outputs that are gone");

            var problems = new List<string>();
            foreach (Output expected in before.outputs)
            {
                if (expected.name.EndsWith(MemorySuffix, StringComparison.Ordinal))
                    continue;
                Output actual = now.outputs.First(o => o.name == expected.name);
                if (actual.kind != expected.kind || actual.valueType != expected.valueType)
                {
                    problems.Add($"{expected.name}: kind or type changed");
                    continue;
                }
                for (int index = 0; index < expected.values.Length; index++)
                {
                    if (Math.Abs(expected.values[index] - actual.values[index]) > Tolerance)
                    {
                        problems.Add($"{expected.name}[{index}]: {expected.values[index]} → {actual.values[index]}");
                        break;
                    }
                }
            }
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }
    }
}
