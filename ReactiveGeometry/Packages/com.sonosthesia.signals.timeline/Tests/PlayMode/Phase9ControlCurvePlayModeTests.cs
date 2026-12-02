using System;
using System.Collections;
using NUnit.Framework;
using Sonosthesia.Signals.Timeline.Experimental;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.TestTools;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Timeline.Tests
{
    public sealed class Phase9ControlCurvePlayModeTests
    {
        [UnityTest]
        public IEnumerator FixedTrack_SubmitsClipValueToTarget()
        {
            CompiledControlGraph graph =
                CreateIdentityGraph("phase9.radius");
            var targetObject = new GameObject("Fixed Curve Target");
            ControlSignalTarget target =
                targetObject.AddComponent<ControlSignalTarget>();
            ControlCurveParameterBank bank =
                targetObject.AddComponent<ControlCurveParameterBank>();
            target.BindGraph(graph);
            bank.Configure(new[]
            {
                new ControlCurveBinding(0, "phase9.track.radius")
            });
            bank.TrySet(0, 1.75f);
            var director = targetObject.AddComponent<PlayableDirector>();
            var timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            FixedControlCurveTrack track =
                timeline.CreateTrack<FixedControlCurveTrack>(null, "Fixed");

            AddClip(track, 0, 2f, 0, 1);

            director.playableAsset = timeline;
            director.time = 0.25;
            foreach (PlayableBinding output in timeline.outputs)
                director.SetGenericBinding(output.sourceObject, target);
            director.Play();
            yield return null;
            yield return null;

            Assert.That(
                target.TryGetOutput(0, out float value, out _),
                Is.True);
            Assert.That(value, Is.EqualTo(2f).Within(1e-4f));
            Assert.That(target.EvaluationCount, Is.GreaterThanOrEqualTo(1));

            director.Stop();
            yield return null;
            Assert.That(target.HasFrame, Is.False);

            UnityEngine.Object.Destroy(timeline);
            UnityEngine.Object.Destroy(graph);
            UnityEngine.Object.Destroy(targetObject);
        }

        [Test]
        public void ParameterBank_SubmitsSixteenChannelsThroughTarget()
        {
            const int channelCount = ControlCurveValues.ChannelCount;
            var descriptors =
                new ControlSignalDescriptor[channelCount];
            var bindings = new ControlCurveBinding[channelCount];
            for (int channel = 0; channel < channelCount; channel++)
            {
                string name = $"phase9.channel{channel:00}";
                descriptors[channel] = new ControlSignalDescriptor
                {
                    Name = name,
                    Type = ControlSignalType.Continuous
                };
                bindings[channel] = new ControlCurveBinding(channel, name);
            }

            CompiledControlGraph graph = CreateIdentityGraph(descriptors);
            var targetObject = new GameObject("Parameter Bank Target");
            ControlSignalTarget target =
                targetObject.AddComponent<ControlSignalTarget>();
            ControlCurveParameterBank bank =
                targetObject.AddComponent<ControlCurveParameterBank>();
            target.BindGraph(graph);
            bank.Configure(bindings, target);
            for (int channel = 0; channel < channelCount; channel++)
                bank.TrySet(channel, channel + 0.5f);

            Assert.That(bank.TrySubmit(target, 1, 1f / 60f), Is.True);
            Assert.That(
                target.TryGetRawContinuous(
                    ControlSignalId.FromString("phase9.channel15"),
                    out float lastValue),
                Is.True);
            Assert.That(lastValue, Is.EqualTo(15.5f));

            UnityEngine.Object.Destroy(graph);
            UnityEngine.Object.Destroy(targetObject);
        }

        [UnityTest]
        public IEnumerator ParameterTrack_SubmitsBankSignalsToTarget()
        {
            CompiledControlGraph graph =
                CreateIdentityGraph("phase9.track.radius");
            var targetObject = new GameObject("Parameter Track Target");
            ControlSignalTarget target =
                targetObject.AddComponent<ControlSignalTarget>();
            ControlCurveParameterBank parameterBank =
                targetObject.AddComponent<ControlCurveParameterBank>();
            target.BindGraph(graph);
            parameterBank.Configure(new[]
            {
                new ControlCurveBinding(0, "phase9.track.radius")
            });
            parameterBank.TrySet(0, 1.75f);

            var director = targetObject.AddComponent<PlayableDirector>();
            var timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            ControlCurveParameterTrack track =
                timeline.CreateTrack<ControlCurveParameterTrack>();
            TimelineClip clip =
                track.CreateClip<ControlCurveParameterPlayableAsset>();
            clip.duration = 1;
            var parameterAsset =
                clip.asset as ControlCurveParameterPlayableAsset;
            parameterAsset.Configure(1, "ParameterTrackBank");
            director.playableAsset = timeline;
            foreach (PlayableBinding output in timeline.outputs)
            {
                director.SetGenericBinding(output.sourceObject, target);
                director.SetReferenceValue(
                    parameterAsset.ParameterBankProperty,
                    parameterBank);
            }
            director.time = 0.5;
            director.Play();
            yield return null;
            yield return null;
            director.Evaluate();

            Assert.That(target.EvaluationCount, Is.GreaterThan(0));
            Assert.That(
                target.TryGetRawContinuous(
                    ControlSignalId.FromString("phase9.track.radius"),
                    out float raw),
                Is.True);
            Assert.That(raw, Is.EqualTo(1.75f));
            Assert.That(
                target.TryGetOutput(0, out float graphOutput, out _),
                Is.True);
            Assert.That(graphOutput, Is.EqualTo(1.75f));

            UnityEngine.Object.Destroy(timeline);
            UnityEngine.Object.Destroy(graph);
            UnityEngine.Object.Destroy(targetObject);
        }

        private static void AddClip(
            FixedControlCurveTrack track,
            int channel,
            float value,
            double start,
            double duration)
        {
            TimelineClip clip =
                track.CreateClip<FixedControlCurvePlayableAsset>();
            clip.start = start;
            clip.duration = duration;
            var asset = clip.asset as FixedControlCurvePlayableAsset;
            asset.Configure(new[]
            {
                new ControlCurveBinding(channel, "phase9.radius")
            });
            asset.SetChannelDefault(channel, value);
        }

        private static CompiledControlGraph CreateIdentityGraph(string name)
        {
            return CreateIdentityGraph(new[]
            {
                new ControlSignalDescriptor
                {
                    Name = name,
                    Type = ControlSignalType.Continuous
                }
            });
        }

        private static CompiledControlGraph CreateIdentityGraph(
            ControlSignalDescriptor[] descriptors)
        {
            var graph = ScriptableObject.CreateInstance<CompiledControlGraph>();
            var operations = new ControlOperation[descriptors.Length];
            var outputs = new ControlGraphOutput[descriptors.Length];
            for (int index = 0; index < descriptors.Length; index++)
            {
                operations[index] = new ControlOperation
                {
                    Kind = ControlOperationKind.ContinuousSource,
                    OutputType = ControlSignalType.Continuous,
                    InputA = -1,
                    InputB = -1,
                    InputC = -1,
                    InputD = -1,
                    SourceIndex = index
                };
                outputs[index] = new ControlGraphOutput
                {
                    Name = "output." + descriptors[index].Name,
                    Id = ControlSignalId.FromString(
                        "output." + descriptors[index].Name).Value,
                    OperationIndex = index,
                    Type = ControlSignalType.Continuous
                };
            }

            graph.Configure(
                new ControlSignalProfile(
                    "Phase 9 Identity",
                    descriptors,
                    Array.Empty<ControlSignalDescriptor>()),
                operations,
                outputs,
                0,
                0);
            return graph;
        }
    }
}
