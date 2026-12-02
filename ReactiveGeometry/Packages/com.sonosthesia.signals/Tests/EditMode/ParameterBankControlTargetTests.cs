using System;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Signals.Tests
{
    public sealed class ParameterBankControlTargetTests
    {
        [Test]
        public void PendingProvidersAndParameterBank_EvaluateOnce()
        {
            const string first = "test.manual";
            const string second = "test.xas";
            var profile = new ControlSignalProfile(
                "Merged Inputs",
                new[]
                {
                    new ControlSignalDescriptor
                    {
                        Name = first,
                        Type = ControlSignalType.Continuous
                    },
                    new ControlSignalDescriptor
                    {
                        Name = second,
                        Type = ControlSignalType.Continuous
                    }
                },
                Array.Empty<ControlSignalDescriptor>());
            CompiledControlGraph graph =
                ScriptableObject.CreateInstance<CompiledControlGraph>();
            graph.Configure(
                profile,
                new[]
                {
                    Operation(0),
                    Operation(1)
                },
                new[]
                {
                    Output("output.manual", 0),
                    Output("output.xas", 1)
                },
                0,
                0);

            var targetObject = new GameObject("Aggregated Target");
            ParameterBank bank =
                targetObject.AddComponent<ParameterBank>();
            bank.TrySet(1, 0.75f);
            ControlSignalTarget target =
                targetObject.AddComponent<ControlSignalTarget>();
            target.BindGraph(graph);
            target.SetParameterBank(bank);
            target.SetParameterBindings(new[]
            {
                new ParameterBinding(1, first)
            });

            var provider = new ControlSignalProfile(
                "XAS",
                new[]
                {
                    new ControlSignalDescriptor
                    {
                        Name = second,
                        Type = ControlSignalType.Continuous
                    }
                },
                Array.Empty<ControlSignalDescriptor>());
            target.Submit(new ControlSignalFrame(
                provider,
                1,
                1f / 60f,
                ControlPlaybackDirection.Forward,
                false,
                new[] { 0.4f },
                new byte[] { 1 },
                Array.Empty<float>(),
                Array.Empty<float>(),
                Array.Empty<byte>()));

            Assert.That(target.EvaluatePendingFrame(), Is.True);
            Assert.That(target.EvaluationCount, Is.EqualTo(1));
            Assert.That(
                target.EvaluatePendingFrame(),
                Is.False);
            Assert.That(target.EvaluationCount, Is.EqualTo(1));
            Assert.That(
                target.TryGetRawContinuous(
                    ControlSignalId.FromString(first),
                    out float manual),
                Is.True);
            Assert.That(manual, Is.EqualTo(0.75f));
            Assert.That(
                target.TryGetRawContinuous(
                    ControlSignalId.FromString(second),
                    out float xas),
                Is.True);
            Assert.That(xas, Is.EqualTo(0.4f));

            UnityEngine.Object.DestroyImmediate(targetObject);
            UnityEngine.Object.DestroyImmediate(graph);
        }

        [Test]
        public void NoBindings_UsesMatchingChannelSignalNames()
        {
            var profile = new ControlSignalProfile(
                "Default Channel Names",
                new[]
                {
                    new ControlSignalDescriptor
                    {
                        Name = "channel03",
                        Type = ControlSignalType.Continuous
                    }
                },
                Array.Empty<ControlSignalDescriptor>());
            CompiledControlGraph graph =
                ScriptableObject.CreateInstance<CompiledControlGraph>();
            graph.Configure(
                profile,
                new[] { Operation(0) },
                new[] { Output("output.channel03", 0) },
                0,
                0);

            var targetObject = new GameObject("Default Channel Target");
            ParameterBank bank =
                targetObject.AddComponent<ParameterBank>();
            bank.TrySet(3, 0.625f);
            ControlSignalTarget target =
                targetObject.AddComponent<ControlSignalTarget>();
            target.BindGraph(graph);
            target.SetParameterBank(bank);

            target.EvaluatePendingFrame();
            Assert.That(
                target.TryGetRawContinuous(
                    ControlSignalId.FromString("channel03"),
                    out float value),
                Is.True);
            Assert.That(value, Is.EqualTo(0.625f));

            UnityEngine.Object.DestroyImmediate(targetObject);
            UnityEngine.Object.DestroyImmediate(graph);
        }

        private static ControlOperation Operation(int sourceIndex)
        {
            return new ControlOperation
            {
                Kind = ControlOperationKind.ContinuousSource,
                OutputType = ControlSignalType.Continuous,
                InputA = -1,
                InputB = -1,
                InputC = -1,
                InputD = -1,
                SourceIndex = sourceIndex
            };
        }

        private static ControlGraphOutput Output(
            string name,
            int operationIndex)
        {
            return new ControlGraphOutput
            {
                Name = name,
                Id = ControlSignalId.FromString(name).Value,
                OperationIndex = operationIndex,
                Type = ControlSignalType.Continuous
            };
        }
    }
}
