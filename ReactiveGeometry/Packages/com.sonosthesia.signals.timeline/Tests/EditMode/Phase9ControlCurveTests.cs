using System;
using NUnit.Framework;
using Sonosthesia.Signals.Timeline.Experimental;
using UnityEditor;
using UnityEngine;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Timeline.Tests
{
    public sealed class Phase9ControlCurveTests
    {
        private const string Root = "Assets/Phase9CurveTests";
        private const string Path = Root + "/Fixed.playable";

        [SetUp]
        public void SetUp()
        {
            if (!AssetDatabase.IsValidFolder(Root))
                AssetDatabase.CreateFolder("Assets", "Phase9CurveTests");
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(Path);
            if (AssetDatabase.IsValidFolder(Root))
                AssetDatabase.DeleteAsset(Root);
        }

        [Test]
        public void FixedClip_SerializesSixteenStableCurveFields()
        {
            var timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            AssetDatabase.CreateAsset(timeline, Path);
            FixedControlCurveTrack track =
                timeline.CreateTrack<FixedControlCurveTrack>(
                    null,
                    "Fixed Curves");
            TimelineClip clip =
                track.CreateClip<FixedControlCurvePlayableAsset>();
            var asset = clip.asset as FixedControlCurvePlayableAsset;
            ControlCurveBinding[] bindings =
                new ControlCurveBinding[ControlCurveValues.ChannelCount];
            for (int channel = 0;
                 channel < ControlCurveValues.ChannelCount;
                 channel++)
            {
                bindings[channel] = new ControlCurveBinding(
                    channel,
                    $"phase9.channel{channel:00}");
                asset.SetChannelDefault(channel, channel + 0.25f);
            }
            asset.Configure(bindings);
            clip.CreateCurves("Phase 9 Fixed Curves");
            EditorCurveBinding curveBinding = EditorCurveBinding.FloatCurve(
                "",
                typeof(FixedControlCurvePlayableAsset),
                "template.channel15");
            AnimationUtility.SetEditorCurve(
                clip.curves,
                curveBinding,
                AnimationCurve.Constant(0, 1, 15.25f));
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(
                Path,
                ImportAssetOptions.ForceSynchronousImport);

            var reopened = AssetDatabase.LoadAssetAtPath<TimelineAsset>(Path);
            var reopenedClip = FirstClip(reopened);
            var reopenedAsset =
                reopenedClip.asset as FixedControlCurvePlayableAsset;
            SerializedProperty template =
                new SerializedObject(reopenedAsset)
                    .FindProperty("template");

            Assert.That(reopenedClip.curves, Is.Not.Null);
            Assert.That(template, Is.Not.Null);
            Assert.That(template.FindPropertyRelative("channel00"), Is.Not.Null);
            Assert.That(template.FindPropertyRelative("channel15"), Is.Not.Null);
            Assert.That(reopenedAsset.Bindings, Has.Length.EqualTo(16));
            Assert.That(
                reopenedAsset.Bindings[15].SignalName,
                Is.EqualTo("phase9.channel15"));
            Assert.That(
                AnimationUtility.GetEditorCurve(
                    reopenedClip.curves,
                    curveBinding),
                Is.Not.Null);
        }

        [Test]
        public void Runtime_NormalizesWeightedValues()
        {
            var runtime = new ControlCurveRuntime();
            Assert.That(
                runtime.Initialize(
                    "Weighted",
                    new[]
                    {
                        new ControlCurveBinding(0, "phase9.radius")
                    }),
                Is.True);

            var first = new ControlCurveValues { channel00 = 2f };
            var second = new ControlCurveValues { channel00 = 6f };
            runtime.ResetFrame();
            runtime.Add(first, 0.25f);
            runtime.Add(second, 0.75f);
            ControlSignalFrame frame = runtime.Finish(1, 1f / 60f);

            Assert.That(frame.ContinuousValues[0], Is.EqualTo(5f));
            Assert.That(frame.ContinuousAvailable[0], Is.EqualTo(1));
        }

        [Test]
        public void Runtime_RejectsDuplicateSignalNames()
        {
            var runtime = new ControlCurveRuntime();

            bool valid = runtime.Initialize(
                "Duplicates",
                new[]
                {
                    new ControlCurveBinding(0, "phase9.radius"),
                    new ControlCurveBinding(1, "phase9.radius")
                });

            Assert.That(valid, Is.False);
            Assert.That(
                runtime.ValidationError,
                Does.Contain("multiple bindings"));
        }

        [Test]
        public void Runtime_MarksInactiveSignalsUnavailable()
        {
            var runtime = new ControlCurveRuntime();
            runtime.Initialize(
                "Availability",
                new[]
                {
                    new ControlCurveBinding(0, "phase9.radius")
                });

            runtime.ResetFrame();
            ControlSignalFrame frame = runtime.Finish(0, 0);

            Assert.That(frame.ContinuousAvailable[0], Is.EqualTo(0));
        }

        [Test]
        public void AnimationCurveFallback_EvaluatesAllConfiguredChannels()
        {
            var runtime = new ControlCurveRuntime();
            ControlCurveBinding[] bindings =
            {
                new(0, "phase9.radius"),
                new(1, "phase9.hue")
            };
            runtime.Initialize("Animation Curves", bindings);
            var behaviour = new AnimationCurveControlBehaviour();
            behaviour.Configure(
                bindings,
                new[]
                {
                    AnimationCurve.Linear(0, 1, 1, 3),
                    AnimationCurve.Constant(0, 1, 0.75f)
                });

            runtime.ResetFrame();
            behaviour.Sample(0.5f, runtime, 1f);
            ControlSignalFrame frame = runtime.Finish(0.5, 1f / 60f);

            Assert.That(frame.ContinuousValues[0], Is.EqualTo(2f).Within(1e-5f));
            Assert.That(frame.ContinuousValues[1], Is.EqualTo(0.75f));
        }

        private static TimelineClip FirstClip(TimelineAsset timeline)
        {
            foreach (TrackAsset track in timeline.GetRootTracks())
            foreach (TimelineClip clip in track.GetClips())
                return clip;
            return null;
        }
    }
}
