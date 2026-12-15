using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

namespace Sonosthesia.Signals.Tests
{
    /// <summary>Phase 10 lanes: lane sets, lowering, inference errors and lane nodes (plan §4, §11).</summary>
    public sealed class ControlLaneTests
    {
        private const ControlSignalKind Continuous = ControlSignalKind.Continuous;
        private const ControlSignalKind Event = ControlSignalKind.Event;
        private const int Float = ControlValueType.Float;

        private ControlTestGraphs _graphs;

        [SetUp]
        public void SetUp() => _graphs = new ControlTestGraphs();

        [TearDown]
        public void TearDown() => _graphs.Dispose();

        // ---- Helpers ------------------------------------------------------------

        private static ControlGraphData Data(ControlGraphBuilder builder)
        {
            ControlGraphBuildResult result = builder.Build();
            Assert.That(result.Succeeded, Is.True, () => string.Join("\n", result.Errors));
            return result.Data;
        }

        private static ControlGraphBuildResult Failed(ControlGraphBuilder builder)
        {
            ControlGraphBuildResult result = builder.Build();
            Assert.That(result.Succeeded, Is.False, "the graph should not compile");
            return result;
        }

        /// <summary>Every field of the compiled data, optionally ignoring operation labels.</summary>
        private static void AssertSameData(ControlGraphData expected, ControlGraphData actual, bool labels)
        {
            foreach (FieldInfo field in typeof(ControlGraphData).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!labels && field.Name == nameof(ControlGraphData.OperationLabels))
                    continue;
                object a = field.GetValue(expected), b = field.GetValue(actual);
                if (a is IList listA && b is IList listB)
                {
                    Assert.That(listB.Count, Is.EqualTo(listA.Count), field.Name + " length");
                    for (int index = 0; index < listA.Count; index++)
                        Assert.That(listB[index], Is.EqualTo(listA[index]), $"{field.Name}[{index}]");
                }
                else
                {
                    Assert.That(b, Is.EqualTo(a), field.Name);
                }
            }
        }

        private static string[] Names(string pattern, int count) =>
            Enumerable.Range(0, count).Select(k => pattern.Replace("{i}", k.ToString())).ToArray();

        private static int Input(ControlGraphExecutor executor, string name)
        {
            Assert.That(executor.Graph.TryGetInputIndex(name, out int index), Is.True, name);
            return index;
        }

        private static int Output(ControlGraphExecutor executor, string name)
        {
            Assert.That(executor.TryGetOutputIndex(name, out int index), Is.True, name);
            return index;
        }

        // ---- Lane sets ------------------------------------------------------------

        [Test]
        public void LaneSet_ParsesRangesStepsAndLists()
        {
            Assert.That(ControlLaneSet.TryParse("0..3", out string[] keys, out _), Is.True);
            Assert.That(keys, Is.EqualTo(new[] { "0", "1", "2", "3" }));
            Assert.That(ControlLaneSet.TryParse(" 2 .. 8 : 3 ", out keys, out _), Is.True);
            Assert.That(keys, Is.EqualTo(new[] { "2", "5", "8" }));
            Assert.That(ControlLaneSet.TryParse("1..5", out keys, out _), Is.True);
            Assert.That(keys.Length, Is.EqualTo(5));
            Assert.That(ControlLaneSet.TryParse("kick, snare ,hat", out keys, out _), Is.True);
            Assert.That(keys, Is.EqualTo(new[] { "kick", "snare", "hat" }));
            Assert.That(ControlLaneSet.TryParse("harmony.majorness, harmony.tension", out keys, out _), Is.True);
            Assert.That(keys, Is.EqualTo(new[] { "harmony.majorness", "harmony.tension" }), "a list item may hold dots");
            Assert.That(ControlLaneSet.TryParse("0..63", out keys, out _), Is.True);
            Assert.That(keys.Length, Is.EqualTo(ControlLaneSet.MaximumLanes));
        }

        [Test]
        public void LaneSet_EmptyIsNoLanes()
        {
            Assert.That(ControlLaneSet.TryParse("", out string[] keys, out string error), Is.False);
            Assert.That(keys, Is.Null);
            Assert.That(error, Is.Null);
            Assert.That(ControlLaneSet.TryParse("   ", out _, out error), Is.False);
            Assert.That(error, Is.Null);
        }

        [TestCase("0..", "write a range")]
        [TestCase("a..b", "write a range")]
        [TestCase("5..2", "must not be above")]
        [TestCase("0..4:0", "step")]
        [TestCase("kick,,hat", "empty")]
        [TestCase("kick, snare, kick", "twice")]
        [TestCase("0..64", "at most 64")]
        public void LaneSet_ReportsErrors(string text, string expected)
        {
            Assert.That(ControlLaneSet.TryParse(text, out _, out string error), Is.False);
            Assert.That(error, Does.Contain(expected));
            Assert.That(error, Does.StartWith("Lanes '"));
        }

        [Test]
        public void LaneSet_ListOfMoreThan64_IsAnError()
        {
            string list = string.Join(", ", Enumerable.Range(0, 65).Select(k => "k" + k));
            Assert.That(ControlLaneSet.TryParse(list, out _, out string error), Is.False);
            Assert.That(error, Does.Contain("at most 64"));
        }

        [Test]
        public void LaneSet_FormatsPlaceholders()
        {
            Assert.That(ControlLaneSet.TryFormat("band.{i}.height", "7", out string name, out _), Is.True);
            Assert.That(name, Is.EqualTo("band.7.height"));
            Assert.That(ControlLaneSet.TryFormat("band.{i:00}", "7", out name, out _), Is.True);
            Assert.That(name, Is.EqualTo("band.07"));
            Assert.That(ControlLaneSet.TryFormat("{i}.{i}", "kick", out name, out _), Is.True);
            Assert.That(name, Is.EqualTo("kick.kick"));
            Assert.That(ControlLaneSet.TryFormat("{i}.level", "bass", out name, out _), Is.True);
            Assert.That(name, Is.EqualTo("bass.level"));
            Assert.That(ControlLaneSet.TryFormat("pad.{i:00}", "kick", out _, out string error), Is.False);
            Assert.That(error, Does.Contain("not a number"));
            Assert.That(ControlLaneSet.HasPlaceholder("a.{i}"), Is.True);
            Assert.That(ControlLaneSet.HasPlaceholder("a.{i:0}"), Is.True);
            Assert.That(ControlLaneSet.HasPlaceholder("a.i"), Is.False);
        }

        [Test]
        public void LaneSet_MatchIsTheReverseOfFormat()
        {
            foreach ((string pattern, string key) in new[] { ("spectrum.{i}.height", "12"), ("{i}.level", "drums"), ("band.{i:00}", "03"), ("x{i}", "mix.band") })
            {
                Assert.That(ControlLaneSet.TryFormat(pattern, key, out string name, out _), Is.True);
                Assert.That(ControlLaneSet.TryMatch(pattern, name, out string matched), Is.True, name);
                Assert.That(matched, Is.EqualTo(key));
            }
            Assert.That(ControlLaneSet.TryMatch("spectrum.{i}.height", "spectrum..height", out _), Is.False, "an empty key");
            Assert.That(ControlLaneSet.TryMatch("spectrum.{i}.height", "chroma.3.height", out _), Is.False);
            Assert.That(ControlLaneSet.TryMatch("band.{i:00}", "band.3", out _), Is.False, "the format writes 03");
            Assert.That(ControlLaneSet.TryMatch("no.placeholder", "no.placeholder", out _), Is.False);
        }

        // ---- Lowering ------------------------------------------------------------------

        /// <summary>Input band.k → Remap (Out Max 3) → Smooth → Output bar.k, for 8 lanes.</summary>
        private static ControlGraphBuilder LanedChain(int lanes)
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInputLanes(Names("band.{i}", lanes), null, Continuous, Float);
            int remap = builder.AddOperation(ControlOpcode.Remap, Float);
            builder.SetInputDefault(remap, "Out Max", 3f);
            int smooth = builder.AddOperation(ControlOpcode.Smooth, Float, 0, new[] { 0.2f });
            int output = builder.AddOutput("bar.{i}", Continuous, Float);
            builder.Connect(input, 0, remap, 0);
            builder.Connect(remap, 0, smooth, 0);
            builder.Connect(smooth, 0, output, 0);
            return builder;
        }

        private static ControlGraphBuilder HandChains(int lanes)
        {
            var builder = new ControlGraphBuilder();
            var inputs = new int[lanes];
            var remaps = new int[lanes];
            var smooths = new int[lanes];
            var outputs = new int[lanes];
            for (int k = 0; k < lanes; k++)
                inputs[k] = builder.AddInput($"band.{k}", Continuous, Float);
            for (int k = 0; k < lanes; k++)
            {
                remaps[k] = builder.AddOperation(ControlOpcode.Remap, Float);
                builder.SetInputDefault(remaps[k], "Out Max", 3f);
            }
            for (int k = 0; k < lanes; k++)
                smooths[k] = builder.AddOperation(ControlOpcode.Smooth, Float, 0, new[] { 0.2f });
            for (int k = 0; k < lanes; k++)
                outputs[k] = builder.AddOutput($"bar.{k}", Continuous, Float);
            for (int k = 0; k < lanes; k++)
            {
                builder.Connect(inputs[k], 0, remaps[k], 0);
                builder.Connect(remaps[k], 0, smooths[k], 0);
                builder.Connect(smooths[k], 0, outputs[k], 0);
            }
            return builder;
        }

        [Test]
        public void ChainOnEightLanes_EqualsEightHandMadeChains()
        {
            ControlGraphData laned = Data(LanedChain(8));
            ControlGraphData hand = Data(HandChains(8));
            AssertSameData(hand, laned, labels: false);
            Assert.That(laned.Outputs.Select(o => o.Name), Is.EqualTo(Names("bar.{i}", 8)), "outputs in lane order");
            Assert.That(laned.OperationLabels, Has.Some.EqualTo("Remap [3]"));
        }

        [Test]
        public void GraphWhoseLanesAreAllSingle_GivesTheSameDataAsWithoutLanes()
        {
            // The same graph, once plain and once through the lane expansion (an input with a list of one name).
            ControlGraphBuilder Graph(bool laned)
            {
                var builder = new ControlGraphBuilder();
                int x = laned
                    ? builder.AddInputLanes(new[] { "x" }, null, Continuous, Float, label: "Input 'x'")
                    : builder.AddInput("x", Continuous, Float);
                int hit = builder.AddInput("hit", Event, Float);
                int smooth = builder.AddOperation(ControlOpcode.Smooth, Float, 0, new[] { 0.2f });
                int envelope = builder.AddOperation(ControlOpcode.Envelope, Float, 0, ControlTestGraphs.Adsr(0.01f, 0.1f, 0.5f, 0.1f, 0.2f));
                int add = builder.AddOperation(ControlOpcode.Add, Float);
                int clamp = builder.AddOperation(ControlOpcode.Clamp, Float);
                builder.SetInputDefault(clamp, "Max", 0.75f);
                int brownian = builder.AddOperation(ControlOpcode.Brownian, ControlValueType.Vector3);
                int value = builder.AddOutput("value", Continuous, Float);
                int noise = builder.AddOutput("noise", Continuous, ControlValueType.Vector3);
                builder.Connect(x, 0, smooth, 0);
                builder.Connect(hit, 0, envelope, 0);
                builder.Connect(smooth, 0, add, 0);
                builder.Connect(envelope, 0, add, 1);
                builder.Connect(add, 0, clamp, 0);
                builder.Connect(clamp, 0, value, 0);
                builder.Connect(brownian, 0, noise, 0);
                return builder;
            }

            AssertSameData(Data(Graph(false)), Data(Graph(true)), labels: true);
        }

        [Test]
        public void SingleInput_IsSharedByEveryLane()
        {
            var builder = new ControlGraphBuilder();
            int bands = builder.AddInputLanes(Names("band.{i}", 4), null, Continuous, Float);
            int gain = builder.AddInput("gain", Continuous, Float);
            int multiply = builder.AddOperation(ControlOpcode.Multiply, Float);
            int output = builder.AddOutput("bar.{i}", Continuous, Float);
            builder.Connect(bands, 0, multiply, 0);
            builder.Connect(gain, 0, multiply, 1);
            builder.Connect(multiply, 0, output, 0);

            ControlGraphExecutor executor = _graphs.Executor(builder);
            Assert.That(executor.Graph.InputCount, Is.EqualTo(5), "four bands and one gain");
            for (int k = 0; k < 4; k++)
                executor.SetInput(Input(executor, $"band.{k}"), (float)(k + 1));
            executor.SetInput(Input(executor, "gain"), 10f);
            executor.Evaluate(ControlTestGraphs.Initial());
            for (int k = 0; k < 4; k++)
                Assert.That(executor.GetFloat(Output(executor, $"bar.{k}")), Is.EqualTo((k + 1) * 10f));
        }

        [Test]
        public void PortDefaults_AreInEveryLane()
        {
            ControlGraphExecutor executor = _graphs.Executor(LanedChain(3));
            for (int k = 0; k < 3; k++)
                executor.SetInput(Input(executor, $"band.{k}"), 1f);
            executor.Evaluate(ControlTestGraphs.Initial());
            for (int k = 0; k < 3; k++)
                Assert.That(executor.GetFloat(Output(executor, $"bar.{k}")), Is.EqualTo(3f).Within(1e-5f), "Out Max 3 in lane " + k);
        }

        [Test]
        public void State_IsPerLane()
        {
            ControlGraphExecutor executor = _graphs.Executor(LanedChain(2));
            int a = Input(executor, "band.0"), b = Input(executor, "band.1");
            executor.SetInput(a, 0f);
            executor.SetInput(b, 0f);
            executor.Evaluate(ControlTestGraphs.Initial());
            for (int frame = 1; frame <= 10; frame++)
            {
                executor.SetInput(a, 1f);
                executor.SetInput(b, 0f);
                executor.Evaluate(ControlTestGraphs.Forward(frame / 60.0, 1 / 60.0));
            }
            float first = executor.GetFloat(Output(executor, "bar.0"));
            float second = executor.GetFloat(Output(executor, "bar.1"));
            Assert.That(first, Is.GreaterThan(0.1f).And.LessThan(3f), "lane 0 is smoothing towards 3");
            Assert.That(second, Is.EqualTo(0f), "lane 1 has its own state, at rest");
        }

        [Test]
        public void Seeds_DifferPerLane()
        {
            ControlGraphBuilder Brownian(int lanes)
            {
                var builder = new ControlGraphBuilder();
                int amplitude = lanes > 1
                    ? builder.AddLaneNode(ControlLaneOp.Numbers, Continuous, Float, lanes, null, Enumerable.Repeat(1f, lanes).ToArray())
                    : builder.AddConstant(1f);
                int brownian = builder.AddOperation(ControlOpcode.Brownian, ControlValueType.Vector3);
                int output = builder.AddOutput(lanes > 1 ? "noise.{i}" : "noise.0", Continuous, ControlValueType.Vector3);
                builder.Connect(amplitude, 0, brownian, 0);
                builder.Connect(brownian, 0, output, 0);
                return builder;
            }

            ControlGraphExecutor laned = _graphs.Executor(Brownian(3));
            ControlGraphExecutor single = _graphs.Executor(Brownian(1));
            for (int frame = 0; frame < 30; frame++)
            {
                ControlFrameHeader header = frame == 0 ? ControlTestGraphs.Initial() : ControlTestGraphs.Forward(frame / 30.0, 1 / 30.0);
                laned.Evaluate(header);
                single.Evaluate(header);
            }
            UnityEngine.Vector3 lane0 = laned.GetOutput<UnityEngine.Vector3>(Output(laned, "noise.0"));
            UnityEngine.Vector3 lane1 = laned.GetOutput<UnityEngine.Vector3>(Output(laned, "noise.1"));
            UnityEngine.Vector3 alone = single.GetOutput<UnityEngine.Vector3>(Output(single, "noise.0"));
            Assert.That(lane0, Is.EqualTo(alone), "lane 0 keeps the node's own seed");
            Assert.That((lane1 - lane0).magnitude, Is.GreaterThan(1e-4f), "lane 1 moves on its own");
            int seed = ControlOpSignatures.TryCreate(ControlOpcode.Brownian, ControlValueType.Vector3, 0, ReadOnlySpan<float>.Empty,
                out ControlOpSignature signature, out _) ? signature.ParameterIndexOf("Seed") : -1;
            ControlGraphData data = Data(Brownian(3));
            Assert.That(Enumerable.Range(0, 3).Select(k => data.Constants[data.Operations[k].ConstantOffset + seed]),
                Is.EqualTo(new[] { 0f, 1f, 2f }));
        }

        [Test]
        public void EventLanes_CarryTheirOwnEvents()
        {
            var builder = new ControlGraphBuilder();
            int hits = builder.AddInputLanes(new[] { "kick", "snare", "hat" }, new[] { "kick", "snare", "hat" }, Event, Float);
            int every = builder.AddOperation(ControlOpcode.EveryNth, Float, 0, new[] { 2f, 0f });
            int output = builder.AddOutput("{i}.half", Event, Float);
            builder.Connect(hits, 0, every, 0);
            builder.Connect(every, 0, output, 0);

            ControlGraphExecutor executor = _graphs.Executor(builder);
            executor.Evaluate(ControlTestGraphs.Initial());
            int kicks = 0, snares = 0, hats = 0;
            for (int frame = 1; frame <= 4; frame++)
            {
                executor.ClearInputEvents();
                executor.AddInputEvent(Input(executor, "kick"), 0f, 1f);
                if (frame % 2 == 0)
                    executor.AddInputEvent(Input(executor, "snare"), 0f, 1f);
                executor.Evaluate(ControlTestGraphs.Forward(frame / 60.0, 1 / 60.0));
                kicks += executor.GetOutputEventCount(Output(executor, "kick.half"));
                snares += executor.GetOutputEventCount(Output(executor, "snare.half"));
                hats += executor.GetOutputEventCount(Output(executor, "hat.half"));
            }
            Assert.That(kicks, Is.EqualTo(2), "every second of four kicks");
            Assert.That(snares, Is.EqualTo(1), "every second of two snares: each lane counts on its own");
            Assert.That(hats, Is.EqualTo(0));
        }

        [Test]
        public void LaneCountsAndKeys_AreReported()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInputLanes(new[] { "bass.level", "drums.level" }, new[] { "bass", "drums" }, Continuous, Float);
            int scale = builder.AddOperation(ControlOpcode.Scale, Float);
            int gain = builder.AddInput("gain", Continuous, Float);
            int output = builder.AddOutput("{i}.height", Continuous, Float);
            builder.Connect(input, 0, scale, 0);
            builder.Connect(gain, 0, scale, 1);
            builder.Connect(scale, 0, output, 0);
            ControlGraphBuildResult result = builder.Build();
            Assert.That(result.Succeeded, Is.True, () => string.Join("\n", result.Errors));
            Assert.That(result.LaneCount(scale, 0), Is.EqualTo(2));
            Assert.That(result.LaneKeys(scale, 0), Is.EqualTo(new[] { "bass", "drums" }));
            Assert.That(result.LaneCount(gain, 0), Is.EqualTo(1));
            Assert.That(result.LaneKeys(gain, 0), Is.Empty);
            Assert.That(result.OperationCount, Is.EqualTo(2));
            Assert.That(result.Data.Outputs.Select(o => o.Name), Is.EqualTo(new[] { "bass.height", "drums.height" }));
        }

        [Test]
        public void OutputWithKeysOfItsOwn_NamesItsLanes_AndPublishesOneLaneUnderEveryName()
        {
            var builder = new ControlGraphBuilder();
            int bands = builder.AddInputLanes(Names("band.{i}", 3), null, Continuous, Float);
            int one = builder.AddInput("level", Continuous, Float);
            int named = builder.AddOutputLanes("pad.{i}.glow", new[] { "a", "b", "c" }, Continuous, Float);
            int shared = builder.AddOutputLanes("copy.{i}", new[] { "x", "y" }, Continuous, Float);
            builder.Connect(bands, 0, named, 0);
            builder.Connect(one, 0, shared, 0);
            ControlGraphData data = Data(builder);
            Assert.That(data.Outputs.Select(o => o.Name), Is.EqualTo(new[] { "pad.a.glow", "pad.b.glow", "pad.c.glow", "copy.x", "copy.y" }));
            Assert.That(data.Outputs[3].Location, Is.EqualTo(data.Outputs[4].Location), "one lane, published twice");
        }

        // ---- Inference errors -------------------------------------------------------------

        [Test]
        public void MismatchedLaneCounts_AreReportedOnThePort()
        {
            var builder = new ControlGraphBuilder();
            int wide = builder.AddInputLanes(Names("a.{i}", 24), null, Continuous, Float);
            int narrow = builder.AddInputLanes(Names("b.{i}", 12), null, Continuous, Float);
            int remap = builder.AddOperation(ControlOpcode.Remap, Float, label: "Remap");
            int output = builder.AddOutput("out.{i}", Continuous, Float);
            builder.Connect(wide, 0, remap, 0);
            builder.Connect(narrow, 0, remap, 4);
            builder.Connect(remap, 0, output, 0);
            ControlGraphBuildResult result = Failed(builder);
            ControlGraphError error = result.Errors.Single();
            Assert.That(error.Node, Is.EqualTo(remap));
            Assert.That(error.Port, Is.EqualTo(4));
            Assert.That(error.Message, Is.EqualTo("Remap: input 'Out Max' carries 12 lanes, but the node runs 24 (from 'In')."));
        }

        [Test]
        public void OutputWithoutPlaceholder_FedLanes_IsAnError()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInputLanes(Names("a.{i}", 24), null, Continuous, Float);
            int output = builder.AddOutput("height", Continuous, Float);
            builder.Connect(input, 0, output, 0);
            ControlGraphError error = Failed(builder).Errors.Single();
            Assert.That(error.Node, Is.EqualTo(output));
            Assert.That(error.Message, Is.EqualTo("Output 'height' receives 24 lanes. Put {i} in its name, or reduce the lanes to one."));
        }

        [Test]
        public void OutputWithPlaceholder_OnOneLaneWithoutKeys_IsAnError()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInput("a", Continuous, Float);
            int output = builder.AddOutput("height.{i}", Continuous, Float);
            builder.Connect(input, 0, output, 0);
            Assert.That(Failed(builder).Errors.Single().Message, Does.Contain("one lane with no key"));
        }

        [Test]
        public void OutputKeys_MustMatchTheWire()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInputLanes(Names("a.{i}", 4), null, Continuous, Float);
            int output = builder.AddOutputLanes("b.{i}", new[] { "x", "y", "z" }, Continuous, Float);
            builder.Connect(input, 0, output, 0);
            Assert.That(Failed(builder).Errors.Single().Message, Does.Contain("3 keys of its own, but its wire carries 4 lanes"));

            builder = new ControlGraphBuilder();
            input = builder.AddInput("a", Continuous, Float);
            output = builder.AddOutputLanes("b", new[] { "x", "y" }, Continuous, Float);
            builder.Connect(input, 0, output, 0);
            Assert.That(Failed(builder).Errors.Single().Message, Does.Contain("no {i} in its name"));
        }

        [Test]
        public void UnpackAndPick_CheckTheirLanes()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInputLanes(Names("a.{i}", 8), null, Continuous, Float);
            int unpack = builder.AddLaneNode(ControlLaneOp.Unpack, Continuous, Float, 4, null, null, "Split Lanes");
            int output = builder.AddOutput("x", Continuous, Float);
            builder.Connect(input, 0, unpack, 0);
            builder.Connect(unpack, 0, output, 0);
            Assert.That(Failed(builder).Errors.Single().Message, Is.EqualTo("Split Lanes: expects 4 lanes but receives 8."));

            builder = new ControlGraphBuilder();
            input = builder.AddInputLanes(Names("a.{i}", 8), null, Continuous, Float);
            int pick = builder.AddLaneNode(ControlLaneOp.Pick, Continuous, Float, 0, null, new[] { 8f }, "Lane");
            output = builder.AddOutput("x", Continuous, Float);
            builder.Connect(input, 0, pick, 0);
            builder.Connect(pick, 0, output, 0);
            Assert.That(Failed(builder).Errors.Single().Message, Does.Contain("lane 8 is outside the 8 lanes"));
        }

        [Test]
        public void Cycle_IsReportedOnce()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInputLanes(Names("a.{i}", 6), null, Continuous, Float);
            int a = builder.AddOperation(ControlOpcode.Add, Float);
            int b = builder.AddOperation(ControlOpcode.Add, Float);
            int output = builder.AddOutput("out.{i}", Continuous, Float);
            builder.Connect(input, 0, a, 0);
            builder.Connect(b, 0, a, 1);
            builder.Connect(a, 0, b, 0);
            builder.Connect(b, 0, output, 0);
            ControlGraphBuildResult result = Failed(builder);
            Assert.That(result.Errors.Count(e => e.Message.Contains("cycle")), Is.EqualTo(1),
                () => string.Join("\n", result.Errors));
        }

        [Test]
        public void ErrorInALoweredCopy_IsReportedOnce()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInputLanes(Names("a.{i}", 16), null, Continuous, Float);
            int remap = builder.AddOperation(ControlOpcode.Remap, Float, label: "Remap");
            builder.SetInputDefault(remap, 4, new[] { float.NaN });
            int output = builder.AddOutput("out.{i}", Continuous, Float);
            builder.Connect(input, 0, remap, 0);
            builder.Connect(remap, 0, output, 0);
            ControlGraphBuildResult result = Failed(builder);
            ControlGraphError error = result.Errors.Single();
            Assert.That(error.Node, Is.EqualTo(remap), "reported on the node as added");
            Assert.That(error.Port, Is.EqualTo(4));
            Assert.That(error.Message, Does.Contain("Remap [0]"), "with the first lane's message");
        }

        [Test]
        public void SixtyFiveLanes_AreRefused()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInputLanes(Names("a.{i}", 65), null, Continuous, Float);
            int output = builder.AddOutput("out.{i}", Continuous, Float);
            builder.Connect(input, 0, output, 0);
            Assert.That(string.Join("\n", Failed(builder).Errors), Does.Contain("at most 64"));
        }

        [Test]
        public void OperationBudget_IsCheckedOnTheLoweredGraph()
        {
            var builder = new ControlGraphBuilder();
            int previous = builder.AddInputLanes(Names("a.{i}", 64), null, Continuous, Float);
            for (int step = 0; step < 65; step++)
            {
                int add = builder.AddOperation(ControlOpcode.Add, Float);
                builder.Connect(previous, 0, add, 0);
                previous = add;
            }
            int output = builder.AddOutput("out.{i}", Continuous, Float);
            builder.Connect(previous, 0, output, 0);
            Assert.That(string.Join("\n", Failed(builder).Errors), Does.Contain("4160 operations; the budget is 4096"));
        }

        // ---- Lane nodes -----------------------------------------------------------------

        [Test]
        public void PackAndUnpack_RoundTrip()
        {
            var builder = new ControlGraphBuilder();
            int pack = builder.AddLaneNode(ControlLaneOp.Pack, Continuous, Float, 3, new[] { "x", "y", "z" }, null, "Lanes");
            for (int k = 0; k < 3; k++)
                builder.Connect(builder.AddInput($"in.{k}", Continuous, Float), 0, pack, k);
            int scale = builder.AddOperation(ControlOpcode.Scale, Float);
            builder.SetInputDefault(scale, 1, new[] { 2f });
            int unpack = builder.AddLaneNode(ControlLaneOp.Unpack, Continuous, Float, 3, null, null, "Split Lanes");
            builder.Connect(pack, 0, scale, 0);
            builder.Connect(scale, 0, unpack, 0);
            for (int k = 0; k < 3; k++)
                builder.Connect(unpack, k, builder.AddOutput($"out.{k}", Continuous, Float), 0);
            int keyed = builder.AddOutput("keyed.{i}", Continuous, Float);
            builder.Connect(scale, 0, keyed, 0);

            ControlGraphExecutor executor = _graphs.Executor(builder);
            for (int k = 0; k < 3; k++)
                executor.SetInput(Input(executor, $"in.{k}"), k + 1f);
            executor.Evaluate(ControlTestGraphs.Initial());
            for (int k = 0; k < 3; k++)
                Assert.That(executor.GetFloat(Output(executor, $"out.{k}")), Is.EqualTo((k + 1) * 2f));
            Assert.That(executor.GetFloat(Output(executor, "keyed.z")), Is.EqualTo(6f), "the Pack's keys travel");
            Assert.That(executor.Graph.OperationCount, Is.EqualTo(3), "Pack and Unpack are wiring only");
        }

        [Test]
        public void Pick_TakesOneLane()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInputLanes(Names("a.{i}", 4), null, Continuous, Float);
            int pick = builder.AddLaneNode(ControlLaneOp.Pick, Continuous, Float, 0, null, new[] { 2f });
            int output = builder.AddOutput("picked", Continuous, Float);
            builder.Connect(input, 0, pick, 0);
            builder.Connect(pick, 0, output, 0);
            ControlGraphData data = Data(builder);
            Assert.That(data.Operations, Is.Empty);
            Assert.That(data.Outputs[0].Location, Is.EqualTo(data.Inputs[2].Location));
        }

        [Test]
        public void Numbers_AreDefaultsWhereTheyFeedAPort_AndConstantsWhereTheyFeedAnOutput()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInputLanes(Names("a.{i}", 3), null, Continuous, Float);
            int numbers = builder.AddLaneNode(ControlLaneOp.Numbers, Continuous, Float, 3, null, new[] { 0.2f, 0.5f, 1f }, "Lane Numbers");
            int multiply = builder.AddOperation(ControlOpcode.Multiply, Float);
            int scaled = builder.AddOutput("scaled.{i}", Continuous, Float);
            int raw = builder.AddOutput("raw.{i}", Continuous, Float);
            builder.Connect(input, 0, multiply, 0);
            builder.Connect(numbers, 0, multiply, 1);
            builder.Connect(multiply, 0, scaled, 0);
            builder.Connect(numbers, 0, raw, 0);

            ControlGraphExecutor executor = _graphs.Executor(builder);
            Assert.That(executor.Graph.OperationCount, Is.EqualTo(6), "3 multiplies, 3 constants for the raw outputs");
            for (int k = 0; k < 3; k++)
                executor.SetInput(Input(executor, $"a.{k}"), 10f);
            executor.Evaluate(ControlTestGraphs.Initial());
            Assert.That(executor.GetFloat(Output(executor, "scaled.0")), Is.EqualTo(2f).Within(1e-5f));
            Assert.That(executor.GetFloat(Output(executor, "scaled.2")), Is.EqualTo(10f).Within(1e-5f));
            Assert.That(executor.GetFloat(Output(executor, "raw.1")), Is.EqualTo(0.5f));

            ControlGraphData data = Data(builder);
            Assert.That(data.Operations.Count(op => op.Code == ControlOpcode.Constant), Is.EqualTo(3));
        }

        [TestCase(ControlLaneReduce.Sum, 10f)]
        [TestCase(ControlLaneReduce.Mean, 2.5f)]
        [TestCase(ControlLaneReduce.Min, 1f)]
        [TestCase(ControlLaneReduce.Max, 4f)]
        public void Reduce_MatchesTheDirectComputation(ControlLaneReduce mode, float expected)
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInputLanes(Names("a.{i}", 4), null, Continuous, Float);
            int reduce = builder.AddLaneNode(ControlLaneOp.Reduce, Continuous, Float, 0, null, new[] { (float)mode });
            int output = builder.AddOutput("all", Continuous, Float);
            builder.Connect(input, 0, reduce, 0);
            builder.Connect(reduce, 0, output, 0);
            ControlGraphExecutor executor = _graphs.Executor(builder);
            float[] values = { 3f, 1f, 4f, 2f };
            for (int k = 0; k < 4; k++)
                executor.SetInput(Input(executor, $"a.{k}"), values[k]);
            executor.Evaluate(ControlTestGraphs.Initial());
            Assert.That(executor.GetFloat(Output(executor, "all")), Is.EqualTo(expected).Within(1e-5f));
        }

        [Test]
        public void Reduce_OfOneLane_PassesItThrough()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInput("a", Continuous, Float);
            int reduce = builder.AddLaneNode(ControlLaneOp.Reduce, Continuous, Float, 0, null, new[] { (float)ControlLaneReduce.Mean });
            int output = builder.AddOutput("all", Continuous, Float);
            builder.Connect(input, 0, reduce, 0);
            builder.Connect(reduce, 0, output, 0);
            Assert.That(Data(builder).Operations, Is.Empty);
        }

        [Test]
        public void Switch_EqualsSwitchN()
        {
            var laned = new ControlGraphBuilder();
            int value = laned.AddInput("value", Continuous, Float);
            int index = laned.AddInput("index", Continuous, Float);
            int lane = laned.AddLaneNode(ControlLaneOp.Switch, Continuous, Float, 4, ControlLaneSet.TryParse("1..4", out string[] keys, out _) ? keys : null,
                new[] { (float)ControlSwitchRest.Default });
            int output = laned.AddOutput("beat.{i}.glow", Continuous, Float);
            laned.Connect(value, 0, lane, 0);
            laned.Connect(index, 0, lane, 1);
            laned.Connect(lane, 0, output, 0);

            var hand = new ControlGraphBuilder();
            value = hand.AddInput("value", Continuous, Float);
            index = hand.AddInput("index", Continuous, Float);
            int switchN = hand.AddOperation(ControlOpcode.SwitchN, Float, 4, new[] { (float)ControlSwitchRest.Default });
            var outputs = Enumerable.Range(1, 4).Select(k => hand.AddOutput($"beat.{k}.glow", Continuous, Float)).ToArray();
            hand.Connect(value, 0, switchN, 0);
            hand.Connect(index, 0, switchN, 1);
            for (int k = 0; k < 4; k++)
                hand.Connect(switchN, k, outputs[k], 0);
            AssertSameData(Data(hand), Data(laned), labels: false);
        }

        [Test]
        public void Select_EqualsSelectN()
        {
            var laned = new ControlGraphBuilder();
            int colours = laned.AddInputLanes(Names("c.{i}", 3), null, Continuous, ControlValueType.Color);
            int index = laned.AddInput("index", Continuous, Float);
            int lane = laned.AddLaneNode(ControlLaneOp.Select, Continuous, ControlValueType.Color, 0, null, null);
            int output = laned.AddOutput("picked", Continuous, ControlValueType.Color);
            laned.Connect(colours, 0, lane, 0);
            laned.Connect(index, 0, lane, 1);
            laned.Connect(lane, 0, output, 0);

            var hand = new ControlGraphBuilder();
            var inputs = Enumerable.Range(0, 3).Select(k => hand.AddInput($"c.{k}", Continuous, ControlValueType.Color)).ToArray();
            index = hand.AddInput("index", Continuous, Float);
            int selectN = hand.AddOperation(ControlOpcode.SelectN, ControlValueType.Color, 3);
            output = hand.AddOutput("picked", Continuous, ControlValueType.Color);
            for (int k = 0; k < 3; k++)
                hand.Connect(inputs[k], 0, selectN, k);
            hand.Connect(index, 0, selectN, 3);
            hand.Connect(selectN, 0, output, 0);
            AssertSameData(Data(hand), Data(laned), labels: false);
        }

        [Test]
        public void Merge_EqualsMerge()
        {
            var laned = new ControlGraphBuilder();
            int hits = laned.AddInputLanes(new[] { "kick", "snare" }, null, Event, Float);
            int lane = laned.AddLaneNode(ControlLaneOp.Merge, Event, Float, 0, null, null);
            int output = laned.AddOutput("all", Event, Float);
            laned.Connect(hits, 0, lane, 0);
            laned.Connect(lane, 0, output, 0);

            var hand = new ControlGraphBuilder();
            int kick = hand.AddInput("kick", Event, Float);
            int snare = hand.AddInput("snare", Event, Float);
            int merge = hand.AddOperation(ControlOpcode.Merge, Float, 2);
            output = hand.AddOutput("all", Event, Float);
            hand.Connect(kick, 0, merge, 0);
            hand.Connect(snare, 0, merge, 1);
            hand.Connect(merge, 0, output, 0);
            AssertSameData(Data(hand), Data(laned), labels: false);
        }

        [Test]
        public void Dispatch_EqualsDispatch()
        {
            float[] parameters = { (float)ControlDispatchMode.ByPayload, 0f };
            var laned = new ControlGraphBuilder();
            int notes = laned.AddInput("notes", Event, Float);
            int lane = laned.AddLaneNode(ControlLaneOp.Dispatch, Event, Float, 8, null, parameters);
            int output = laned.AddOutput("pluck.{i}", Event, Float);
            laned.Connect(notes, 0, lane, 0);
            laned.Connect(lane, 0, output, 0);

            var hand = new ControlGraphBuilder();
            notes = hand.AddInput("notes", Event, Float);
            int dispatch = hand.AddOperation(ControlOpcode.Dispatch, Float, 8, parameters);
            var outputs = Enumerable.Range(0, 8).Select(k => hand.AddOutput($"pluck.{k}", Event, Float)).ToArray();
            hand.Connect(notes, 0, dispatch, 0);
            for (int k = 0; k < 8; k++)
                hand.Connect(dispatch, k, outputs[k], 0);
            AssertSameData(Data(hand), Data(laned), labels: false);
        }

        [Test]
        public void LaneNodeTypes_AreChecked()
        {
            var builder = new ControlGraphBuilder();
            int colours = builder.AddInputLanes(Names("c.{i}", 2), null, Continuous, ControlValueType.Color);
            int reduce = builder.AddLaneNode(ControlLaneOp.Reduce, Continuous, Float, 0, null, new[] { 0f }, "Reduce Lanes");
            int output = builder.AddOutput("x", Continuous, Float);
            builder.Connect(colours, 0, reduce, 0);
            builder.Connect(reduce, 0, output, 0);
            Assert.That(Failed(builder).Errors.Single().Message, Does.Contain("expects Continuous float but is connected to Continuous Color").IgnoreCase);
        }

        // ---- Allocation -------------------------------------------------------------------

        [Test]
        public void SteadyStateEvaluation_WithLanes_DoesNotAllocate()
        {
            ControlGraphBuilder builder = LanedChain(16);
            ControlGraphExecutor executor = _graphs.Executor(builder);
            int first = Input(executor, "band.0");
            void Frame(int frame)
            {
                executor.SetInput(first, (float)(frame % 7));
                executor.Evaluate(frame == 0 ? ControlTestGraphs.Initial() : ControlTestGraphs.Forward(frame / 60.0, 1 / 60.0));
            }
            for (int frame = 0; frame < 10; frame++)
                Frame(frame);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int frame = 10; frame < 310; frame++)
                Frame(frame);
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0));
        }
    }
}
