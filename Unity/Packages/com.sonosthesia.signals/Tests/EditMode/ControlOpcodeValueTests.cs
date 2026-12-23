using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Signals.Tests
{
    /// <summary>
    /// The values of the operations that no other test names: the mathematics, the vectors, the
    /// rotations, the colours, and the operations on events, each against a value worked out by
    /// hand or against Unity's own function.
    /// </summary>
    public sealed class ControlOpcodeValueTests
    {
        private const int F = ControlValueType.Float, V2 = ControlValueType.Vector2, V3 = ControlValueType.Vector3,
            Q = ControlValueType.Quaternion, C = ControlValueType.Color;

        private ControlTestGraphs _graphs;

        [SetUp]
        public void SetUp() => _graphs = new ControlTestGraphs();

        [TearDown]
        public void TearDown() => _graphs.Dispose();

        /// <summary>A graph of one operation, each port an input or an output of the graph.</summary>
        private ControlGraphExecutor One(ControlOpcode opcode, int type, float[] parameters = null, int count = 0)
        {
            Assert.That(ControlOpSignatures.TryCreate(opcode, type, count, parameters ?? Array.Empty<float>(), out ControlOpSignature signature, out string error), Is.True, error);
            var builder = new ControlGraphBuilder();
            int operation = builder.AddOperation(opcode, type, count, parameters ?? signature.DefaultParameters());
            for (int port = 0; port < signature.Inputs.Count; port++)
                builder.Connect(builder.AddInput($"in.{port}", signature.Inputs[port].Kind, signature.Inputs[port].ValueType), 0, operation, port);
            for (int port = 0; port < signature.Outputs.Count; port++)
                builder.Connect(operation, port, builder.AddOutput($"out.{port}", signature.Outputs[port].Kind, signature.Outputs[port].ValueType), 0);
            return _graphs.Executor(builder);
        }

        private static void Set(ControlGraphExecutor executor, params float[][] inputs)
        {
            for (int port = 0; port < inputs.Length; port++)
                inputs[port]?.CopyTo(executor.InputRegisters(port));
        }

        private float[] Evaluate(ControlOpcode opcode, int type, float[] parameters, params float[][] inputs)
        {
            ControlGraphExecutor executor = One(opcode, type, parameters);
            Set(executor, inputs);
            executor.Evaluate(ControlTestGraphs.Initial());
            return executor.GetOutputValue(0).ToArray();
        }

        private static float[] A(params float[] values) => values;
        private static float[] A(Quaternion q) => new[] { q.x, q.y, q.z, q.w };
        private static Quaternion ToQuaternion(float[] v) => new(v[0], v[1], v[2], v[3]);

        private static void AssertClose(float[] actual, params float[] expected) =>
            Assert.That(actual, Is.EqualTo(expected).Within(1e-4f), string.Join(", ", actual));

        private static void AssertRotation(float[] actual, Quaternion expected) =>
            Assert.That(Quaternion.Angle(ToQuaternion(actual), expected), Is.LessThan(0.05f), $"{ToQuaternion(actual).eulerAngles}, expected {expected.eulerAngles}");

        // ---- Any width -----------------------------------------------------------------

        [Test]
        public void Arithmetic_IsByComponent()
        {
            float[] a = A(4, -6, 9), b = A(2, 3, -3);
            AssertClose(Evaluate(ControlOpcode.Subtract, V3, null, a, b), 2, -9, 12);
            AssertClose(Evaluate(ControlOpcode.Multiply, V3, null, a, b), 8, -18, -27);
            AssertClose(Evaluate(ControlOpcode.Min, V3, null, a, b), 2, -6, -3);
            AssertClose(Evaluate(ControlOpcode.Max, V3, null, a, b), 4, 3, 9);
            AssertClose(Evaluate(ControlOpcode.Scale, V3, null, a, A(0.5f)), 2, -3, 4.5f);
        }

        [Test]
        public void Divide_GivesTheFallbackForZero() =>
            AssertClose(Evaluate(ControlOpcode.Divide, V3, A(7), A(4, -6, 9), A(2, 0, -3)), 2, 7, -3);

        [Test]
        public void Clamp_IsByComponent() =>
            AssertClose(Evaluate(ControlOpcode.Clamp, V2, null, A(-1, 5), A(0, 0), A(1, 4)), 0, 4);

        [TestCase(0.49f, 1f)]
        [TestCase(0.5f, 2f)]
        public void Select_TakesBFromTheThreshold(float selector, float expected) =>
            AssertClose(Evaluate(ControlOpcode.Select, F, A(0.5f), A(1), A(2), A(selector)), expected);

        [TestCase(-1f, 10f)]
        [TestCase(1.4f, 20f)]
        [TestCase(9f, 30f)]
        public void SelectN_RoundsAndClampsItsIndex(float index, float expected)
        {
            ControlGraphExecutor executor = One(ControlOpcode.SelectN, F, null, 3);
            Set(executor, A(10), A(20), A(30), A(index));
            executor.Evaluate(ControlTestGraphs.Initial());
            Assert.That(executor.GetFloat(0), Is.EqualTo(expected));
        }

        [Test]
        public void Slew_MovesNoFasterThanItsRate_AndSnapsOnASeek()
        {
            ControlGraphExecutor executor = One(ControlOpcode.Slew, F, A(2));
            Set(executor, A(0));
            executor.Evaluate(ControlTestGraphs.Initial());
            Set(executor, A(1));
            executor.Evaluate(ControlTestGraphs.Forward(0.1, 0.1));
            Assert.That(executor.GetFloat(0), Is.EqualTo(0.2f).Within(1e-5f));
            Set(executor, A(-1));
            executor.Evaluate(ControlTestGraphs.Forward(0.2, 0.1));
            Assert.That(executor.GetFloat(0), Is.EqualTo(0f).Within(1e-5f));
            executor.Evaluate(ControlTestGraphs.Seek(5));
            Assert.That(executor.GetFloat(0), Is.EqualTo(-1f));
        }

        [Test]
        public void AttackRelease_HasATimeForEachDirection()
        {
            ControlGraphExecutor executor = One(ControlOpcode.AttackRelease, F, A(0.1f, 1f));
            Set(executor, A(0));
            executor.Evaluate(ControlTestGraphs.Initial());
            Set(executor, A(1));
            executor.Evaluate(ControlTestGraphs.Forward(0.1, 0.1));
            float up = 1f - Mathf.Exp(-1f);
            Assert.That(executor.GetFloat(0), Is.EqualTo(up).Within(1e-5f));
            Set(executor, A(0));
            executor.Evaluate(ControlTestGraphs.Forward(0.2, 0.1));
            Assert.That(executor.GetFloat(0), Is.EqualTo(up * Mathf.Exp(-0.1f)).Within(1e-5f));
        }

        // ---- Float ---------------------------------------------------------------------

        [TestCase(ControlOpcode.Invert, 0.3f, 0.7f)]
        [TestCase(ControlOpcode.Abs, -0.3f, 0.3f)]
        [TestCase(ControlOpcode.Sin, Mathf.PI / 6, 0.5f)]
        [TestCase(ControlOpcode.Cos, Mathf.PI / 3, 0.5f)]
        [TestCase(ControlOpcode.Fract, -0.25f, 0.75f)]
        [TestCase(ControlOpcode.Floor, -0.25f, -1f)]
        [TestCase(ControlOpcode.Smoothstep, 0.25f, 0.15625f)]
        public void FloatFunctions(ControlOpcode opcode, float x, float expected) =>
            AssertClose(Evaluate(opcode, F, null, A(x)), expected);

        [Test]
        public void Pow_And_Modulo()
        {
            AssertClose(Evaluate(ControlOpcode.Pow, F, null, A(3), A(2)), 9);
            AssertClose(Evaluate(ControlOpcode.Modulo, F, null, A(-1), A(4)), 3);
            AssertClose(Evaluate(ControlOpcode.Modulo, F, null, A(5), A(0)), 0);
        }

        // ---- Vectors -------------------------------------------------------------------

        [Test]
        public void Vectors()
        {
            AssertClose(Evaluate(ControlOpcode.Normalize, V2, null, A(3, 4)), 0.6f, 0.8f);
            AssertClose(Evaluate(ControlOpcode.Normalize, V3, null, A(0, 0, 0)), 0, 0, 1);
            AssertClose(Evaluate(ControlOpcode.Length, V3, null, A(2, 3, 6)), 7);
            AssertClose(Evaluate(ControlOpcode.Dot, V3, null, A(1, 2, 3), A(4, -5, 6)), 12);
            Vector3 cross = Vector3.Cross(new Vector3(1, 2, 3), new Vector3(4, -5, 6));
            AssertClose(Evaluate(ControlOpcode.Cross, V3, null, A(1, 2, 3), A(4, -5, 6)), cross.x, cross.y, cross.z);
            AssertClose(Evaluate(ControlOpcode.DirectionWithLength, V2, null, A(3, 4), A(10)), 6, 8);
        }

        [Test]
        public void AnglesToVectors()
        {
            AssertClose(Evaluate(ControlOpcode.Polar, V2, A(1), A(90), A(2)), 0, 2);
            AssertClose(Evaluate(ControlOpcode.Polar, V2, A(0), A(Mathf.PI), A(2)), -2, 0);
            AssertClose(Evaluate(ControlOpcode.Cylindrical, V3, A(1), A(90), A(2), A(5)), 0, 5, 2);
            AssertClose(Evaluate(ControlOpcode.Spherical, V3, A(1), A(0), A(30), A(2)), Mathf.Sqrt(3), 1, 0);
        }

        [Test]
        public void Oscillator_FollowsTheTimeOfTheFrame()
        {
            ControlGraphExecutor executor = One(ControlOpcode.Oscillator, V2, A(0, 0));
            Set(executor, A(0.5f), A(3), A(0.5f), A(0));
            executor.Evaluate(ControlTestGraphs.Initial(0.5));
            AssertClose(executor.GetOutputValue(0).ToArray(), 1.5f, 0);
        }

        [Test]
        public void Brownian_IsBoundedRepeatable_AndMoves()
        {
            ControlGraphExecutor executor = One(ControlOpcode.Brownian, V3, A(5, 3, 0.5f, 2));
            Set(executor, A(2), A(1), A(1));
            executor.Evaluate(ControlTestGraphs.Initial(1.3));
            float[] first = executor.GetOutputValue(0).ToArray();
            executor.Evaluate(ControlTestGraphs.Seek(7.8));
            Assert.That(executor.GetOutputValue(0).ToArray(), Is.Not.EqualTo(first));
            executor.Evaluate(ControlTestGraphs.Seek(1.3));
            Assert.That(executor.GetOutputValue(0).ToArray(), Is.EqualTo(first));
            Assert.That(first, Has.All.InRange(-2.5f, 2.5f));
        }

        // ---- Rotations -----------------------------------------------------------------

        [Test]
        public void Rotations_MatchUnity()
        {
            Quaternion a = Quaternion.Euler(10, 20, 30), b = Quaternion.Euler(-40, 50, 5);
            AssertRotation(Evaluate(ControlOpcode.RotationMultiply, Q, null, A(a), A(b)), a * b);
            AssertRotation(Evaluate(ControlOpcode.Inverse, Q, null, A(a)), Quaternion.Inverse(a));
            AssertRotation(Evaluate(ControlOpcode.Slerp, Q, null, A(a), A(b), A(0.25f)), Quaternion.Slerp(a, b, 0.25f));
            AssertRotation(Evaluate(ControlOpcode.AxisAngle, Q, null, A(0, 0, 2), A(35)), Quaternion.AngleAxis(35, Vector3.forward));
            AssertRotation(Evaluate(ControlOpcode.AxisAngle, Q, null, A(0, 0, 0), A(35)), Quaternion.identity);
            AssertRotation(Evaluate(ControlOpcode.LookRotation, Q, null, A(1, 0, 1), A(0, 1, 0)), Quaternion.Euler(0, 45, 0));
            Vector3 rotated = a * new Vector3(1, 2, 3);
            AssertClose(Evaluate(ControlOpcode.Rotate, Q, null, A(a), A(1, 2, 3)), rotated.x, rotated.y, rotated.z);
            float[] euler = Evaluate(ControlOpcode.ToEuler, Q, null, A(a));
            Assert.That(euler, Is.EqualTo(new[] { 10f, 20f, 30f }).Within(0.01f));
        }

        // ---- Colours -------------------------------------------------------------------

        [Test]
        public void Colours()
        {
            AssertClose(Evaluate(ControlOpcode.FromHsv, C, null, A(1f / 3), A(1), A(2), A(0.5f)), 0, 2, 0, 0.5f);
            AssertClose(Evaluate(ControlOpcode.FromHsv, C, null, A(1 + 1f / 3), A(1), A(1), A(1)), 0, 1, 0, 1);
            AssertClose(Evaluate(ControlOpcode.Tint, C, A(1, 0, 0, 1), A(0, 1, 0, 1), A(0.25f)), 0.25f, 0.75f, 0, 1);
            AssertClose(Evaluate(ControlOpcode.MultiplyScalar, C, null, A(0.1f, 0.2f, 0.3f, 0.4f), A(2)), 0.2f, 0.4f, 0.6f, 0.4f);

            ControlGraphExecutor executor = One(ControlOpcode.ToHsv, C);
            Set(executor, A(0, 0, 0.5f, 0.25f));
            executor.Evaluate(ControlTestGraphs.Initial());
            AssertClose(A(executor.GetFloat(0), executor.GetFloat(1), executor.GetFloat(2), executor.GetFloat(3)), 2f / 3, 1, 0.5f, 0.25f);
        }

        // ---- Events --------------------------------------------------------------------

        private static List<float> Events(ControlGraphExecutor executor, int output, List<float> offsets = null)
        {
            List<float> payloads = new();
            for (int e = 0; e < executor.GetOutputEventCount(output); e++)
            {
                payloads.Add(executor.GetOutputEvent(output, e, out float offset)[0]);
                offsets?.Add(offset);
            }
            return payloads;
        }

        [Test]
        public void PeakPick_FiresOnceAtTheTop()
        {
            ControlGraphExecutor executor = One(ControlOpcode.PeakPick, F, A(0.5f, 0.05f));
            float[] signal = { 0, 0.2f, 0.4f, 0.2f, 0.6f, 0.9f, 0.3f, 0 };
            List<float> peaks = new(), offsets = new();
            for (int frame = 0; frame < signal.Length; frame++)
            {
                Set(executor, A(signal[frame]));
                executor.Evaluate(frame == 0 ? ControlTestGraphs.Initial() : ControlTestGraphs.Forward(frame * 0.1, 0.1));
                peaks.AddRange(Events(executor, 0, offsets));
            }
            Assert.That(peaks, Is.EqualTo(new[] { 0.9f }), "0.4 is under the threshold");
            Assert.That(offsets[0], Is.EqualTo(-0.1f).Within(1e-6f), "one frame before it is seen");
        }

        [Test]
        public void Gate_IsOpenForItsDuration()
        {
            ControlGraphExecutor executor = One(ControlOpcode.Gate, F, A(0.25f));
            executor.Evaluate(ControlTestGraphs.Initial());
            Assert.That(executor.GetFloat(0), Is.Zero);
            List<float> open = new();
            for (int frame = 1; frame <= 5; frame++)
            {
                executor.ClearInputEvents();
                if (frame == 1) executor.AddInputEvent(0, 0f, 1f);
                executor.Evaluate(ControlTestGraphs.Forward(frame * 0.1, 0.1));
                open.Add(executor.GetFloat(0));
            }
            Assert.That(open, Is.EqualTo(new[] { 1f, 1f, 1f, 0f, 0f }));
        }

        [Test]
        public void Hold_KeepsTheLastPayload_UntilAReset()
        {
            ControlGraphExecutor executor = One(ControlOpcode.Hold, F);
            executor.Evaluate(ControlTestGraphs.Initial());
            executor.AddInputEvent(0, -0.05f, 2f);
            executor.AddInputEvent(0, 0f, 3f);
            executor.Evaluate(ControlTestGraphs.Forward(0.1, 0.1));
            Assert.That(executor.GetFloat(0), Is.EqualTo(3f));
            executor.ClearInputEvents();
            executor.Evaluate(ControlTestGraphs.Forward(0.2, 0.1));
            Assert.That(executor.GetFloat(0), Is.EqualTo(3f));
            executor.Evaluate(ControlTestGraphs.Seek(4));
            Assert.That(executor.GetFloat(0), Is.Zero);
        }

        [Test]
        public void DelayEvents_KeepsPayloadAndTime()
        {
            ControlGraphExecutor executor = One(ControlOpcode.DelayEvents, F, A(0.25f, 4));
            executor.Evaluate(ControlTestGraphs.Initial());
            List<double> times = new();
            for (int frame = 1; frame <= 6; frame++)
            {
                executor.ClearInputEvents();
                if (frame == 1) executor.AddInputEvent(0, -0.02f, 6f); // at 0.08 s
                executor.Evaluate(ControlTestGraphs.Forward(frame * 0.1, 0.1));
                List<float> offsets = new();
                foreach (float payload in Events(executor, 0, offsets)) Assert.That(payload, Is.EqualTo(6f));
                foreach (float offset in offsets) times.Add(frame * 0.1 + offset);
            }
            Assert.That(times, Has.Count.EqualTo(1));
            Assert.That(times[0], Is.EqualTo(0.33).Within(1e-5));
        }

        [Test]
        public void FilterMergeMapAndEventGate()
        {
            ControlGraphExecutor filter = One(ControlOpcode.Filter, F, A(0.2f, 0.8f));
            foreach (float payload in new[] { 0.1f, 0.5f, 0.9f }) filter.AddInputEvent(0, 0f, payload);
            filter.Evaluate(ControlTestGraphs.Initial());
            Assert.That(Events(filter, 0), Is.EqualTo(new[] { 0.5f }));

            ControlGraphExecutor merge = One(ControlOpcode.Merge, F, null, 2);
            merge.AddInputEvent(0, -0.01f, 1f);
            merge.AddInputEvent(1, -0.02f, 2f);
            merge.Evaluate(ControlTestGraphs.Initial());
            Assert.That(Events(merge, 0), Is.EqualTo(new[] { 2f, 1f }), "in the order of their times");

            ControlGraphExecutor map = One(ControlOpcode.MapPayload, F);
            Set(map, null, A(10), A(1));
            map.AddInputEvent(0, 0f, 0.5f);
            map.Evaluate(ControlTestGraphs.Initial());
            Assert.That(Events(map, 0), Is.EqualTo(new[] { 6f }));

            ControlGraphExecutor gate = One(ControlOpcode.EventGate, F);
            gate.AddInputEvent(0, 0f, 4f);
            Set(gate, null, A(0));
            gate.Evaluate(ControlTestGraphs.Initial());
            Assert.That(Events(gate, 0), Is.Empty);
            Set(gate, null, A(1));
            gate.Evaluate(ControlTestGraphs.Forward(0.1, 0.1));
            Assert.That(Events(gate, 0), Is.EqualTo(new[] { 4f }));
        }
    }
}
