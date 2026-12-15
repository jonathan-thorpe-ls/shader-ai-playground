using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Sonosthesia.Signals.Editor;
using Unity.GraphToolkit.Editor;
using UnityEditor;

namespace Sonosthesia.Signals.Tests
{
    /// <summary>
    /// Phase 10 lanes in the graph editor (plan §5): the Lanes options of
    /// Input and Output, the lane nodes, ×N on ports, and a graph saved
    /// before lanes existed.
    /// </summary>
    public sealed class ControlLaneNodeTests
    {
        private const string GraphPath = "Assets/Scenes/ControlSignals/LaneNodeFixture.controlgraph";
        private const string OldGraphPath = "Assets/Scenes/ControlSignals/PrePhase10Fixture.controlgraph";
        private const string OldGraphSource = "Packages/com.sonosthesia.signals/Tests/EditMode/Fixtures/PrePhase10Graph.controlgraph.txt";
        private const string OldGraphRebuilt = "Assets/Scenes/ControlSignals/Phase3/CurveCubeHeights.controlgraph";

        private static readonly MethodInfo OptionSetter = typeof(INodeOption).GetMethod(nameof(INodeOption.TrySetValue));
        private static readonly MethodInfo PortSetter = typeof(IPort).GetMethod(nameof(IPort.TrySetValue));

        private ControlSignalGraph _graph;
        private ControlTestGraphs _graphs;

        [SetUp]
        public void SetUp()
        {
            AssetDatabase.DeleteAsset(GraphPath);
            _graph = GraphDatabase.CreateGraph<ControlSignalGraph>(GraphPath);
            _graphs = new ControlTestGraphs();
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(GraphPath);
            AssetDatabase.DeleteAsset(OldGraphPath);
            _graphs.Dispose();
        }

        // ---- Helpers ------------------------------------------------------------

        private T Add<T>(params object[] options) where T : Node, new()
        {
            var node = new T();
            _graph.AddNode(node);
            for (int index = 0; index < options.Length; index += 2)
            {
                INodeOption option = node.GetNodeOptionByName((string)options[index]);
                Assert.That(option, Is.Not.Null, $"{typeof(T).Name} has no option '{options[index]}'");
                object value = options[index + 1];
                Type type = option.DataType;
                if (!type.IsInstanceOfType(value))
                    value = type.IsEnum ? Enum.ToObject(type, Convert.ToInt32(value)) : Convert.ChangeType(value, type);
                Assert.That((bool)OptionSetter.MakeGenericMethod(type).Invoke(option, new[] { value }), Is.True,
                    $"{typeof(T).Name}.{options[index]} rejected {value}");
            }
            node.DefineNode();
            return node;
        }

        private ControlInputNode Input(string name, string lanes = "", ControlSignalKind kind = ControlSignalKind.Continuous) =>
            Add<ControlInputNode>(ControlInputNode.NameOption, name, ControlInputNode.LanesOption, lanes,
                ControlInputNode.KindOption, kind);

        private ControlOutputNode Output(string name, INode from, string fromPort, string lanes = "",
            ControlSignalKind kind = ControlSignalKind.Continuous)
        {
            var output = Add<ControlOutputNode>(ControlOutputNode.NameOption, name, ControlOutputNode.LanesOption, lanes,
                ControlOutputNode.KindOption, kind);
            Connect(from, fromPort, output, ControlOutputNode.ValuePort);
            return output;
        }

        private void Connect(INode from, string fromPort, INode to, string toPort)
        {
            IPort output = from.GetOutputPortByName(fromPort);
            IPort input = to.GetInputPortByName(toPort);
            Assert.That(output, Is.Not.Null, $"{from.GetType().Name} has no output '{fromPort}'");
            Assert.That(input, Is.Not.Null, $"{to.GetType().Name} has no input '{toPort}'");
            _graph.Connect(output, input);
        }

        private static void SetPort(INode node, string port, float value)
        {
            IPort input = node.GetInputPortByName(port);
            Assert.That(input, Is.Not.Null, $"{node.GetType().Name} has no input '{port}'");
            Assert.That((bool)PortSetter.MakeGenericMethod(typeof(float)).Invoke(input, new object[] { value }), Is.True);
        }

        private ControlSignalGraphCompilation Compiled()
        {
            ControlGraphLayout.Apply(_graph);
            ControlSignalGraphCompilation compilation = ControlSignalGraphCompiler.Compile(_graph);
            Assert.That(compilation.Succeeded, Is.True, () => string.Join("\n", compilation.Errors.Select(e => e.Message)));
            return compilation;
        }

        private ControlSignalGraphCompilation Failed()
        {
            ControlSignalGraphCompilation compilation = ControlSignalGraphCompiler.Compile(_graph);
            Assert.That(compilation.Succeeded, Is.False, "the graph should not compile");
            return compilation;
        }

        private ControlGraphExecutor Executor(ControlSignalGraphCompilation compilation) =>
            new(_graphs.Track(compilation.Result.CreateAsset()));

        private static string[] InputNames(ControlSignalGraphCompilation compilation) =>
            compilation.Result.Data.Inputs.Select(input => input.Name).ToArray();

        private static string[] OutputNames(ControlSignalGraphCompilation compilation) =>
            compilation.Result.Data.Outputs.Select(output => output.Name).ToArray();

        private static string[] Names(string pattern, int count) =>
            Enumerable.Range(0, count).Select(k => pattern.Replace("{i}", k.ToString())).ToArray();

        private static void SetInput(ControlGraphExecutor executor, string name, float value)
        {
            Assert.That(executor.Graph.TryGetInputIndex(name, out int index), Is.True, name);
            executor.SetInput(index, value);
        }

        private static float GetFloat(ControlGraphExecutor executor, string name)
        {
            Assert.That(executor.TryGetOutputIndex(name, out int index), Is.True, name);
            return executor.GetFloat(index);
        }

        // ---- Input and Output -----------------------------------------------------

        [Test]
        public void InputAndOutput_WithLanes_ImportAsOneSignalPerLane()
        {
            ControlInputNode input = Input("band.{i}", "0..7");
            var remap = Add<RemapNode>();
            Connect(input, ControlInputNode.ValuePort, remap, "In");
            Output("bar.{i}", remap, "Out");

            ControlSignalGraphCompilation compilation = Compiled();
            Assert.That(InputNames(compilation), Is.EqualTo(Names("band.{i}", 8)));
            Assert.That(OutputNames(compilation), Is.EqualTo(Names("bar.{i}", 8)));
            Assert.That(compilation.Result.OperationCount, Is.EqualTo(8));
            Assert.That(compilation.OutputLaneKeys(input, 0), Is.EqualTo(Names("{i}", 8)));
        }

        [Test]
        public void Input_WithAList_IsKeyedByName()
        {
            ControlInputNode input = Input("{i}.level", "bass, drums, melody");
            Output("stem.{i}", input, ControlInputNode.ValuePort);
            ControlSignalGraphCompilation compilation = Compiled();
            Assert.That(InputNames(compilation), Is.EqualTo(new[] { "bass.level", "drums.level", "melody.level" }));
            Assert.That(OutputNames(compilation), Is.EqualTo(new[] { "stem.bass", "stem.drums", "stem.melody" }));
        }

        [Test]
        public void Output_WithItsOwnLanes_NamesFromItsList()
        {
            ControlInputNode input = Input("x.{i}", "0..2");
            Output("pad.{i}.glow", input, ControlInputNode.ValuePort, "a, b, c");
            Assert.That(OutputNames(Compiled()), Is.EqualTo(new[] { "pad.a.glow", "pad.b.glow", "pad.c.glow" }));
        }

        [Test]
        public void Input_WithoutLanes_CompilesAsBefore()
        {
            ControlInputNode input = Input("cube.a");
            Output("cube.b", input, ControlInputNode.ValuePort);
            ControlSignalGraphCompilation compilation = Compiled();
            Assert.That(InputNames(compilation), Is.EqualTo(new[] { "cube.a" }));
            Assert.That(OutputNames(compilation), Is.EqualTo(new[] { "cube.b" }));
        }

        [TestCase("cube.a", "0..3", "has no {i}")]
        [TestCase("band.{i}", "", "needs a lane set")]
        [TestCase("band.{i}", "0..x", "Lanes '0..x'")]
        public void Input_LaneErrors_AreReportedOnTheNode(string name, string lanes, string expected)
        {
            ControlInputNode input = Input(name, lanes);
            Output("out", input, ControlInputNode.ValuePort);
            ControlSignalGraphMessage error = Failed().Errors.First();
            Assert.That(error.Message, Does.Contain(expected));
            Assert.That(error.Context, Is.SameAs(input));
        }

        [Test]
        public void Output_LanesWithoutPlaceholder_IsAnError()
        {
            ControlInputNode input = Input("x.{i}", "0..2");
            ControlOutputNode output = Output("pad", input, ControlInputNode.ValuePort, "a, b, c");
            ControlSignalGraphMessage error = Failed().Errors.First();
            Assert.That(error.Message, Does.Contain("has no {i}"));
            Assert.That(error.Context, Is.SameAs(output));
        }

        [Test]
        public void Output_WithoutPlaceholder_OnAWireOfLanes_NamesBothCounts()
        {
            ControlInputNode input = Input("x.{i}", "0..2");
            Output("pad", input, ControlInputNode.ValuePort);
            Assert.That(Failed().Errors.First().Message, Does.Contain("receives 3 lanes"));
        }

        [Test]
        public void PortsShowTheirLaneCount_AndKeepTheirWires()
        {
            ControlInputNode input = Input("band.{i}", "0..7");
            var remap = Add<RemapNode>();
            Connect(input, ControlInputNode.ValuePort, remap, "In");
            ControlOutputNode output = Output("bar.{i}", remap, "Out");
            var single = Input("gain");
            var scale = Add<ScaleNode>();
            Connect(single, ControlInputNode.ValuePort, scale, "In");
            Output("gain.out", scale, "Out");

            _graph.ShowLanes(Compiled());
            Assert.That(input.GetOutputPortByName(ControlInputNode.ValuePort).DisplayName, Is.EqualTo("Value ×8"));
            Assert.That(remap.GetOutputPortByName("Out").DisplayName, Is.EqualTo("Out ×8"));
            Assert.That(scale.GetOutputPortByName("Out").DisplayName, Is.EqualTo("Out"), "one lane shows nothing");
            Assert.That(output.GetInputPortByName(ControlOutputNode.ValuePort).IsConnected, Is.True, "wires survive");
            Assert.That(remap.GetInputPortByName("In").IsConnected, Is.True);

            // Back to one lane: the mark goes.
            Assert.That(input.GetNodeOptionByName(ControlInputNode.LanesOption).TrySetValue(string.Empty), Is.True);
            Assert.That(input.GetNodeOptionByName(ControlInputNode.NameOption).TrySetValue("band"), Is.True);
            Assert.That(output.GetNodeOptionByName(ControlOutputNode.NameOption).TrySetValue("bar"), Is.True);
            _graph.ShowLanes(Compiled());
            Assert.That(remap.GetOutputPortByName("Out").DisplayName, Is.EqualTo("Out"));
            Assert.That(output.GetInputPortByName(ControlOutputNode.ValuePort).IsConnected, Is.True);
        }

        // ---- Lane nodes ---------------------------------------------------------------

        [Test]
        public void Lanes_PacksSingleWires_WithItsKeys()
        {
            var pack = Add<LanesNode>(ControlLaneNode.CountOption, 3, ControlLaneNode.KeysOption, "kick, snare, hat");
            for (int k = 0; k < 3; k++)
                Connect(Input($"in.{k}"), ControlInputNode.ValuePort, pack, $"In {k}");
            Output("drum.{i}", pack, "Out");
            ControlSignalGraphCompilation compilation = Compiled();
            Assert.That(OutputNames(compilation), Is.EqualTo(new[] { "drum.kick", "drum.snare", "drum.hat" }));
            Assert.That(compilation.Result.OperationCount, Is.Zero, "wiring only");
        }

        [Test]
        public void Lanes_WithTheWrongNumberOfKeys_IsAnError()
        {
            var pack = Add<LanesNode>(ControlLaneNode.CountOption, 3, ControlLaneNode.KeysOption, "kick, snare");
            for (int k = 0; k < 3; k++)
                Connect(Input($"in.{k}"), ControlInputNode.ValuePort, pack, $"In {k}");
            Output("drum.{i}", pack, "Out");
            ControlSignalGraphMessage error = Failed().Errors.First();
            Assert.That(error.Message, Does.Contain("2 keys for 3 lanes"));
            Assert.That(error.Context, Is.SameAs(pack));
        }

        [Test]
        public void SplitLanesAndLane_TakeLanesOut()
        {
            ControlInputNode input = Input("band.{i}", "0..3");
            var split = Add<SplitLanesNode>(ControlLaneNode.CountOption, 4);
            var lane = Add<LaneNode>(ControlLaneNode.IndexOption, 3);
            Connect(input, ControlInputNode.ValuePort, split, "In");
            Connect(input, ControlInputNode.ValuePort, lane, "In");
            Output("third", split, "Out 2");
            Output("last", lane, "Out");
            ControlGraphExecutor executor = Executor(Compiled());
            for (int k = 0; k < 4; k++)
                SetInput(executor, $"band.{k}", k + 0.5f);
            executor.Evaluate(ControlTestGraphs.Initial());
            Assert.That(GetFloat(executor, "third"), Is.EqualTo(2.5f));
            Assert.That(GetFloat(executor, "last"), Is.EqualTo(3.5f));
            Assert.That(executor.Graph.OperationCount, Is.Zero);
        }

        [Test]
        public void SplitLanes_WithTheWrongCount_NamesBothCounts()
        {
            ControlInputNode input = Input("band.{i}", "0..3");
            var split = Add<SplitLanesNode>(ControlLaneNode.CountOption, 3);
            Connect(input, ControlInputNode.ValuePort, split, "In");
            Output("first", split, "Out 0");
            Assert.That(Failed().Errors.First().Message, Does.Contain("expects 3 lanes but receives 4"));
        }

        [TestCase(ControlLaneNumber.Index, "0..3", new[] { 0f, 1f, 2f, 3f })]
        [TestCase(ControlLaneNumber.Fraction, "0..3", new[] { 0f, 1f / 3f, 2f / 3f, 1f })]
        [TestCase(ControlLaneNumber.Key, "0.2, 0.5, 1, 4", new[] { 0.2f, 0.5f, 1f, 4f })]
        public void LaneNumbers_GiveANumberPerLane(ControlLaneNumber value, string lanes, float[] expected)
        {
            ControlInputNode input = Input("a.{i}", "0..3");
            var numbers = Add<LaneNumbersNode>(ControlLaneNode.LanesOption, lanes, ControlLaneNode.ValueOption, value);
            var multiply = Add<MultiplyNode>();
            Connect(input, ControlInputNode.ValuePort, multiply, "A");
            Connect(numbers, "Out", multiply, "B");
            Output("scaled.{i}", multiply, "Out", "0..3");
            ControlSignalGraphCompilation compilation = Compiled();
            Assert.That(compilation.Result.OperationCount, Is.EqualTo(4), "the numbers become port values, not operations");
            ControlGraphExecutor executor = Executor(compilation);
            for (int k = 0; k < 4; k++)
                SetInput(executor, $"a.{k}", 10f);
            executor.Evaluate(ControlTestGraphs.Initial());
            for (int k = 0; k < 4; k++)
                Assert.That(GetFloat(executor, $"scaled.{k}"), Is.EqualTo(expected[k] * 10f).Within(1e-4f), $"lane {k}");
        }

        [Test]
        public void LaneNumbers_KeyThatIsNotANumber_IsAnError()
        {
            var numbers = Add<LaneNumbersNode>(ControlLaneNode.LanesOption, "kick, snare", ControlLaneNode.ValueOption,
                ControlLaneNumber.Key);
            Output("n.{i}", numbers, "Out");
            ControlSignalGraphMessage error = Failed().Errors.First();
            Assert.That(error.Message, Does.Contain("'kick' is not a number"));
            Assert.That(error.Context, Is.SameAs(numbers));
        }

        [TestCase(ControlLaneReduce.Sum, 10f)]
        [TestCase(ControlLaneReduce.Mean, 2.5f)]
        [TestCase(ControlLaneReduce.Min, 1f)]
        [TestCase(ControlLaneReduce.Max, 4f)]
        public void ReduceLanes_CombinesEveryLane(ControlLaneReduce mode, float expected)
        {
            ControlInputNode input = Input("a.{i}", "0..3");
            var reduce = Add<ReduceLanesNode>(ControlLaneNode.ModeOption, mode);
            Connect(input, ControlInputNode.ValuePort, reduce, "In");
            Output("all", reduce, "Out");
            ControlGraphExecutor executor = Executor(Compiled());
            float[] values = { 3f, 1f, 4f, 2f };
            for (int k = 0; k < 4; k++)
                SetInput(executor, $"a.{k}", values[k]);
            executor.Evaluate(ControlTestGraphs.Initial());
            Assert.That(GetFloat(executor, "all"), Is.EqualTo(expected).Within(1e-5f));
        }

        [Test]
        public void LaneSwitch_SendsInToTheLaneAtIndex()
        {
            ControlInputNode input = Input("level");
            var laneSwitch = Add<LaneSwitchNode>(ControlLaneNode.LanesOption, "a, b, c", "Rest", ControlSwitchRest.Default);
            Connect(input, ControlInputNode.ValuePort, laneSwitch, "In");
            SetPort(laneSwitch, ControlLaneNode.IndexPort, 1f);
            Output("lamp.{i}", laneSwitch, "Out");
            ControlSignalGraphCompilation compilation = Compiled();
            Assert.That(OutputNames(compilation), Is.EqualTo(new[] { "lamp.a", "lamp.b", "lamp.c" }));
            ControlGraphExecutor executor = Executor(compilation);
            SetInput(executor, "level", 0.75f);
            executor.Evaluate(ControlTestGraphs.Initial());
            Assert.That(GetFloat(executor, "lamp.a"), Is.Zero);
            Assert.That(GetFloat(executor, "lamp.b"), Is.EqualTo(0.75f), "the Index set on the port");
            Assert.That(GetFloat(executor, "lamp.c"), Is.Zero);
        }

        [Test]
        public void LaneSelect_OutputsTheLaneAtIndex()
        {
            ControlInputNode input = Input("a.{i}", "0..3");
            ControlInputNode index = Input("index");
            var select = Add<LaneSelectNode>();
            Connect(input, ControlInputNode.ValuePort, select, "In");
            Connect(index, ControlInputNode.ValuePort, select, ControlLaneNode.IndexPort);
            Output("chosen", select, "Out");
            ControlGraphExecutor executor = Executor(Compiled());
            for (int k = 0; k < 4; k++)
                SetInput(executor, $"a.{k}", k * 10f);
            SetInput(executor, "index", 2f);
            executor.Evaluate(ControlTestGraphs.Initial());
            Assert.That(GetFloat(executor, "chosen"), Is.EqualTo(20f));
        }

        [Test]
        public void LaneMergeAndDispatch_Compile()
        {
            ControlInputNode hits = Input("hits.{i}", "0..2", ControlSignalKind.Event);
            var merge = Add<LaneMergeNode>();
            var dispatch = Add<LaneDispatchNode>(ControlLaneNode.LanesOption, "0..3");
            Connect(hits, ControlInputNode.ValuePort, merge, "In");
            Connect(merge, "Out", dispatch, "In");
            Output("dealt.{i}", dispatch, "Out", kind: ControlSignalKind.Event);
            ControlSignalGraphCompilation compilation = Compiled();
            Assert.That(OutputNames(compilation), Is.EqualTo(Names("dealt.{i}", 4)));
            ControlOp[] operations = compilation.Result.Data.Operations;
            Assert.That(operations.Select(op => op.Code), Is.EqualTo(new[] { ControlOpcode.Merge, ControlOpcode.Dispatch }));
        }

        // ---- Graphs saved before lanes ---------------------------------------------------

        [Test]
        public void AGraphSavedBeforeLanes_CompilesToTheSameData()
        {
            if (AssetDatabase.LoadMainAssetAtPath(OldGraphRebuilt) == null)
                Assert.Ignore($"{OldGraphRebuilt} is missing; run the Phase 3 builder.");
            File.WriteAllText(OldGraphPath, File.ReadAllText(OldGraphSource));
            AssetDatabase.ImportAsset(OldGraphPath, ImportAssetOptions.ForceSynchronousImport);

            var old = GraphDatabase.LoadGraph<ControlSignalGraph>(OldGraphPath);
            var rebuilt = GraphDatabase.LoadGraph<ControlSignalGraph>(OldGraphRebuilt);
            Assert.That(old, Is.Not.Null);
            foreach (INode node in old.GetNodes())
            {
                if (node is ControlInputNode input)
                    Assert.That(input.Lanes, Is.Empty, "an old Input node has no lanes");
            }
            ControlSignalGraphCompilation before = ControlSignalGraphCompiler.Compile(old);
            ControlSignalGraphCompilation after = ControlSignalGraphCompiler.Compile(rebuilt);
            Assert.That(before.Succeeded, Is.True, () => string.Join("\n", before.Errors.Select(e => e.Message)));
            Assert.That(after.Succeeded, Is.True, () => string.Join("\n", after.Errors.Select(e => e.Message)));

            foreach (FieldInfo field in typeof(ControlGraphData).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                object a = field.GetValue(after.Result.Data), b = field.GetValue(before.Result.Data);
                if (a is IList listA && b is IList listB)
                    Assert.That(listB, Is.EqualTo(listA), field.Name);
                else
                    Assert.That(b, Is.EqualTo(a), field.Name);
            }
        }
    }
}
