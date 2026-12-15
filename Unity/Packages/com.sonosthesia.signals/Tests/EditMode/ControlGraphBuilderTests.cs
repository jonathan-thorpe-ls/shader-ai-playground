using System.Linq;
using NUnit.Framework;

namespace Sonosthesia.Signals.Tests
{
    public sealed class ControlGraphBuilderTests
    {
        private static string BuildErrors(ControlGraphBuilder builder)
        {
            ControlGraphBuildResult result = builder.Build();
            Assert.That(result.Succeeded, Is.False);
            return string.Join("\n", result.Errors.Select(error => error.Message));
        }

        [Test]
        public void TypeMismatch_IsReported()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInput("v", ControlSignalKind.Continuous, ControlValueType.Vector3);
            int output = builder.AddOutput("out", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(input, 0, output, 0);

            Assert.That(BuildErrors(builder), Does.Contain("Vector3").And.Contain("float").IgnoreCase);
        }

        [Test]
        public void EventIntoContinuousPort_IsReported()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInput("e", ControlSignalKind.Event, ControlValueType.Float);
            int output = builder.AddOutput("out", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(input, 0, output, 0);

            Assert.That(BuildErrors(builder), Does.Contain("Event"));
        }

        [Test]
        public void Cycle_IsReported()
        {
            var builder = new ControlGraphBuilder();
            int a = builder.AddOperation(ControlOpcode.Add, ControlValueType.Float);
            int b = builder.AddOperation(ControlOpcode.Add, ControlValueType.Float);
            int output = builder.AddOutput("out", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(a, 0, b, 0);
            builder.Connect(b, 0, a, 0);
            builder.Connect(b, 0, output, 0);

            Assert.That(BuildErrors(builder), Does.Contain("cycle").IgnoreCase);
        }

        [Test]
        public void MissingRequiredEventInput_IsReported()
        {
            var builder = new ControlGraphBuilder();
            int envelope = builder.AddOperation(ControlOpcode.Envelope, ControlValueType.Float, 0,
                ControlTestGraphs.Adsr(0.01f, 0.1f, 0.5f, 0f, 0.2f));
            int output = builder.AddOutput("out", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(envelope, 0, output, 0);

            Assert.That(BuildErrors(builder), Does.Contain("Trigger"));
        }

        [Test]
        public void DuplicateOutputName_IsReported()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInput("in", ControlSignalKind.Continuous, ControlValueType.Float);
            int first = builder.AddOutput("out", ControlSignalKind.Continuous, ControlValueType.Float);
            int second = builder.AddOutput("out", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(input, 0, first, 0);
            builder.Connect(input, 0, second, 0);

            Assert.That(BuildErrors(builder), Does.Contain("more than once"));
        }

        [Test]
        public void ConflictingInputDeclarations_AreReported()
        {
            var builder = new ControlGraphBuilder();
            int a = builder.AddInput("x", ControlSignalKind.Continuous, ControlValueType.Float);
            int b = builder.AddInput("x", ControlSignalKind.Continuous, ControlValueType.Vector3);
            int outA = builder.AddOutput("a", ControlSignalKind.Continuous, ControlValueType.Float);
            int outB = builder.AddOutput("b", ControlSignalKind.Continuous, ControlValueType.Vector3);
            builder.Connect(a, 0, outA, 0);
            builder.Connect(b, 0, outB, 0);

            Assert.That(BuildErrors(builder), Does.Contain("'x'"));
        }

        [Test]
        public void SameInputDeclaredTwice_SharesOneGraphInput()
        {
            var builder = new ControlGraphBuilder();
            int a = builder.AddInput("x", ControlSignalKind.Continuous, ControlValueType.Float);
            int b = builder.AddInput("x", ControlSignalKind.Continuous, ControlValueType.Float);
            int add = builder.AddOperation(ControlOpcode.Add, ControlValueType.Float);
            int output = builder.AddOutput("out", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(a, 0, add, 0);
            builder.Connect(b, 0, add, 1);
            builder.Connect(add, 0, output, 0);

            ControlGraphBuildResult result = builder.Build();

            Assert.That(result.Succeeded, Is.True);
            Assert.That(result.Data.Inputs.Length, Is.EqualTo(1));
        }

        [Test]
        public void InvalidParameters_AreReported()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInput("in", ControlSignalKind.Event, ControlValueType.Float);
            int envelope = builder.AddOperation(ControlOpcode.Envelope, ControlValueType.Float, 0,
                ControlTestGraphs.Adsr(0.01f, 0.1f, 0.5f, 0f, 0.2f, voices: ControlOpSignatures.MaximumEnvelopeVoices + 1));
            int output = builder.AddOutput("out", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(input, 0, envelope, 0);
            builder.Connect(envelope, 0, output, 0);

            Assert.That(BuildErrors(builder), Does.Contain("Voices").IgnoreCase);
        }

        [Test]
        public void EmptyGraph_BuildsWithoutErrors()
        {
            ControlGraphBuildResult result = new ControlGraphBuilder().Build();

            Assert.That(result.Succeeded, Is.True);
        }

        [Test]
        public void GraphWithNodesButNoOutputs_IsReported()
        {
            var builder = new ControlGraphBuilder();
            builder.AddInput("in", ControlSignalKind.Continuous, ControlValueType.Float);

            Assert.That(BuildErrors(builder), Does.Contain("no outputs"));
        }
    }
}
