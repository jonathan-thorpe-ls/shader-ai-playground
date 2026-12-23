using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Signals.Tests
{
    /// <summary>
    /// Every opcode, for every value type its signature accepts, built into a graph of one
    /// operation and evaluated: the signature, the builder and the executor agree on each. A new
    /// opcode is covered as soon as it is in the enumeration. The values of the operations that no
    /// other test names are in <see cref="ControlOpcodeValueTests"/>.
    /// </summary>
    public sealed class ControlOpcodeCoverageTests
    {
        private static readonly int[] ValueTypes =
        {
            ControlValueType.Float, ControlValueType.Vector2, ControlValueType.Vector3,
            ControlValueType.Quaternion, ControlValueType.Color,
        };

        private ControlTestGraphs _graphs;

        [SetUp]
        public void SetUp() => _graphs = new ControlTestGraphs();

        [TearDown]
        public void TearDown() => _graphs.Dispose();

        private static IEnumerable<ControlOpcode> Opcodes() =>
            Enum.GetValues(typeof(ControlOpcode)).Cast<ControlOpcode>().Where(o => o != ControlOpcode.None);

        private static bool TrySignature(ControlOpcode opcode, int valueType, out ControlOpSignature signature, out string error)
        {
            int count = ControlOpSignatures.HasCount(opcode) ? 3 : 0;
            return ControlOpSignatures.TryCreate(opcode, valueType, count, ReadOnlySpan<float>.Empty, out signature, out error);
        }

        /// <summary>The opcodes with the value types they accept.</summary>
        public static IEnumerable<TestCaseData> Accepted()
        {
            foreach (ControlOpcode opcode in Opcodes())
            foreach (int valueType in ValueTypes)
                if (TrySignature(opcode, valueType, out _, out _))
                    yield return new TestCaseData(opcode, valueType).SetName($"{nameof(AGraphOfOneOperationEvaluates)}({opcode}, {ControlValueTypes.NameOf(valueType)})");
        }

        [Test]
        public void EveryOpcodeHasASignatureForSomeValueType([ValueSource(nameof(Opcodes))] ControlOpcode opcode)
        {
            List<string> errors = new();
            foreach (int valueType in ValueTypes)
            {
                if (TrySignature(opcode, valueType, out _, out string error)) return;
                errors.Add(error);
            }
            Assert.Fail(string.Join("\n", errors));
        }

        [TestCaseSource(nameof(Accepted))]
        public void AGraphOfOneOperationEvaluates(ControlOpcode opcode, int valueType)
        {
            Assert.That(TrySignature(opcode, valueType, out ControlOpSignature signature, out string error), Is.True, error);

            var builder = new ControlGraphBuilder();
            float[] parameters = opcode == ControlOpcode.Constant
                ? ControlValueTypes.Get(valueType).Default.ToArray()
                : signature.DefaultParameters();
            int operation = builder.AddOperation(opcode, valueType, signature.Count, parameters);
            for (int port = 0; port < signature.Inputs.Count; port++)
            {
                ControlPortSpec spec = signature.Inputs[port];
                int input = builder.AddInput($"in.{port}", spec.Kind, spec.ValueType);
                builder.Connect(input, 0, operation, port);
            }
            for (int port = 0; port < signature.Outputs.Count; port++)
            {
                ControlPortSpec spec = signature.Outputs[port];
                int output = builder.AddOutput($"out.{port}", spec.Kind, spec.ValueType);
                builder.Connect(operation, port, output, 0);
            }
            ControlGraphExecutor executor = _graphs.Executor(builder);

            for (int frame = 0; frame < 30; frame++)
            {
                executor.ClearInputEvents();
                for (int port = 0; port < signature.Inputs.Count; port++)
                {
                    ControlPortSpec spec = signature.Inputs[port];
                    float[] value = Value(spec.ValueType, port, frame);
                    if (spec.Kind == ControlSignalKind.Continuous)
                        value.CopyTo(executor.InputRegisters(port));
                    else if (frame % 3 == 0)
                        Assert.That(executor.AddInputEvent(port, -0.001f, new ReadOnlySpan<float>(value)), Is.True);
                }
                executor.Evaluate(frame == 0 ? ControlTestGraphs.Initial() : ControlTestGraphs.Forward(frame / 60.0, 1 / 60.0));
                for (int port = 0; port < signature.Outputs.Count; port++)
                {
                    ControlPortSpec spec = signature.Outputs[port];
                    if (spec.Kind == ControlSignalKind.Continuous)
                    {
                        Assert.That(executor.GetOutputValue(port).Length, Is.EqualTo(spec.Width));
                        AssertFinite(executor.GetOutputValue(port), $"frame {frame}, output '{spec.Name}'");
                        continue;
                    }
                    for (int e = 0; e < executor.GetOutputEventCount(port); e++)
                    {
                        ReadOnlySpan<float> payload = executor.GetOutputEvent(port, e, out float offset);
                        Assert.That(payload.Length, Is.EqualTo(spec.Width));
                        Assert.That(offset, Is.LessThanOrEqualTo(0f));
                        AssertFinite(payload, $"frame {frame}, event of '{spec.Name}'");
                    }
                }
            }
            executor.Evaluate(ControlTestGraphs.Seek(10));
        }

        private static float[] Value(int valueType, int port, int frame)
        {
            float x = (frame % 10) / 10f;
            if (valueType == ControlValueType.Quaternion)
            {
                Quaternion q = Quaternion.Euler(10 * port + frame, 20, 30);
                return new[] { q.x, q.y, q.z, q.w };
            }
            var value = new float[ControlValueTypes.Width(valueType)];
            for (int i = 0; i < value.Length; i++)
                value[i] = Mathf.Repeat(x + 0.25f * i + 0.125f * port, 1f);
            return value;
        }

        private static void AssertFinite(ReadOnlySpan<float> values, string where)
        {
            for (int i = 0; i < values.Length; i++)
                if (!float.IsFinite(values[i]))
                    Assert.Fail($"{where}: component {i} is {values[i]}");
        }
    }
}
