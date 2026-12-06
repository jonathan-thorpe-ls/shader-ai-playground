using System.Linq;
using NUnit.Framework;
using Sonosthesia.Signals.Timeline.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Timeline.Tests
{
    /// <summary>Phase 6 channel authoring: operations keep channels, slots and curves in step, with undo.</summary>
    public sealed class ControlCurveChannelOperationTests
    {
        private TimelineAsset _timeline;
        private ControlCurveTrack _track;
        private TimelineClip _clip;
        private ControlCurveClip Asset => (ControlCurveClip)_clip.asset;

        [SetUp]
        public void SetUp()
        {
            _timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            _track = _timeline.CreateTrack<ControlCurveTrack>(null, "Curves");
            _clip = AddClip("A", 0);
        }

        [TearDown]
        public void TearDown()
        {
            Undo.ClearAll();
            Object.DestroyImmediate(_timeline);
        }

        private TimelineClip AddClip(string name, double start)
        {
            TimelineClip clip = _track.CreateClip<ControlCurveClip>();
            clip.displayName = name;
            clip.start = start;
            clip.duration = 4;
            ((ControlCurveClip)clip.asset).SetDuration(4);
            return clip;
        }

        private static int CurveCount(TimelineClip clip) =>
            clip.curves == null ? 0 : AnimationUtility.GetCurveBindings(clip.curves).Length;

        [Test]
        public void AddChannel_AllocatesSlotsAndCreatesFlatCurvesAtRestValue()
        {
            ControlCurveChannel a = ControlCurveClipUtility.AddChannel(_clip, "a", ControlValueTypeOption.Float, 0.25f);
            ControlCurveChannel colour = ControlCurveClipUtility.AddChannel(_clip, "colour", ControlValueTypeOption.Color, 1f, 0.5f, 0f, 1f);

            Assert.That(a.Slot, Is.EqualTo(0));
            Assert.That(colour.Slot, Is.EqualTo(1), "next free slots");
            Assert.That(Asset.Validate(), Is.Null);
            Assert.That(CurveCount(_clip), Is.EqualTo(5), "one curve per component, so the Curves view shows them at once");
            AnimationCurve g = ControlCurveClipUtility.GetCurve(_clip, "colour", 1);
            Assert.That(g.length, Is.EqualTo(1));
            Assert.That(g.Evaluate(2f), Is.EqualTo(0.5f));
            Assert.That(ControlCurveClipUtility.GetCurve(_clip, "a", 0).Evaluate(0f), Is.EqualTo(0.25f));
        }

        [Test]
        public void AddDefaultChannel_UsesUniqueNames()
        {
            ControlCurveClipUtility.AddDefaultChannel(_clip);
            ControlCurveClipUtility.AddDefaultChannel(_clip);
            Assert.That(Asset.Channels.Select(channel => channel.Name),
                Is.EqualTo(new[] { "control.value", "control.value 1" }));
        }

        [Test]
        public void RemoveChannel_RemovesCurvesAndFreesSlots()
        {
            ControlCurveClipUtility.AddChannel(_clip, "a", ControlValueTypeOption.Vector3, 1f, 2f, 3f);
            ControlCurveClipUtility.AddChannel(_clip, "b", ControlValueTypeOption.Float);
            ControlCurveClipUtility.RemoveChannel(_clip, "a");

            Assert.That(Asset.FindChannel("a"), Is.Null);
            Assert.That(CurveCount(_clip), Is.EqualTo(1));
            Assert.That(Asset.Template.Get(0), Is.EqualTo(0f), "rest value reset");
            ControlCurveChannel c = ControlCurveClipUtility.AddChannel(_clip, "c", ControlValueTypeOption.Vector2);
            Assert.That(c.Slot, Is.EqualTo(0), "freed slots are reused");
        }

        [Test]
        public void DuplicateChannel_CopiesCurvesIntoNewSlotsAfterTheSource()
        {
            ControlCurveClipUtility.AddChannel(_clip, "a", ControlValueTypeOption.Float);
            ControlCurveClipUtility.AddChannel(_clip, "b", ControlValueTypeOption.Float);
            ControlCurveClipUtility.SetCurve(_clip, "a", 0, AnimationCurve.Linear(0f, 0f, 4f, 2f));

            ControlCurveChannel copy = ControlCurveClipUtility.DuplicateChannel(_clip, "a");

            Assert.That(copy.Name, Is.EqualTo("a 1"));
            Assert.That(Asset.Channels.Select(channel => channel.Name), Is.EqualTo(new[] { "a", "a 1", "b" }));
            Assert.That(ControlCurveClipUtility.GetCurve(_clip, "a 1", 0).Evaluate(2f), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(Asset.Validate(), Is.Null);
        }

        [Test]
        public void ChangeChannelType_ReallocatesSlotsKeepsPositionAndReplacesCurves()
        {
            ControlCurveClipUtility.AddChannel(_clip, "a", ControlValueTypeOption.Float);
            ControlCurveClipUtility.AddChannel(_clip, "b", ControlValueTypeOption.Float);
            ControlCurveClipUtility.SetCurve(_clip, "a", 0, AnimationCurve.Linear(0f, 0f, 4f, 2f));

            ControlCurveChannel changed = ControlCurveClipUtility.ChangeChannelType(_clip, "a", ControlValueTypeOption.Quaternion);

            Assert.That(Asset.Channels[0], Is.SameAs(changed));
            Assert.That(changed.Width, Is.EqualTo(3));
            Assert.That(Asset.Validate(), Is.Null);
            Assert.That(CurveCount(_clip), Is.EqualTo(4), "three Euler curves plus b");
            Assert.That(ControlCurveClipUtility.GetCurve(_clip, "a", 0).length, Is.EqualTo(1), "flat, old keys gone");
        }

        [Test]
        public void MoveAndRename_KeepCurves()
        {
            ControlCurveClipUtility.AddChannel(_clip, "a", ControlValueTypeOption.Float);
            ControlCurveClipUtility.AddChannel(_clip, "b", ControlValueTypeOption.Float);
            ControlCurveClipUtility.SetCurve(_clip, "a", 0, AnimationCurve.Linear(0f, 0f, 4f, 2f));

            ControlCurveClipUtility.MoveChannel(_clip, 0, 1);
            ControlCurveClipUtility.RenameChannel(_clip, "a", "renamed");

            Assert.That(Asset.Channels.Select(channel => channel.Name), Is.EqualTo(new[] { "b", "renamed" }));
            Assert.That(ControlCurveClipUtility.GetCurve(_clip, "renamed", 0).Evaluate(4f), Is.EqualTo(2f).Within(1e-5f));
            Assert.Throws<System.ArgumentException>(() => ControlCurveClipUtility.RenameChannel(_clip, "b", "renamed"));
        }

        [Test]
        public void TrackOperations_AddRenameRemoveAcrossClips()
        {
            TimelineClip second = AddClip("B", 6);
            ControlCurveClipUtility.AddChannel(_clip, "shared", ControlValueTypeOption.Vector2);

            Assert.That(ControlCurveClipUtility.AddChannelToAllClips(_track, "shared", ControlValueTypeOption.Vector2), Is.EqualTo(1));
            Assert.That(((ControlCurveClip)second.asset).FindChannel("shared"), Is.Not.Null);

            ControlCurveClipUtility.RenameChannelEverywhere(_track, "shared", "both");
            var channels = ControlCurveClipUtility.CollectTrackChannels(_track);
            Assert.That(channels.Single().Name, Is.EqualTo("both"));
            Assert.That(channels.Single().Clips.Count, Is.EqualTo(2));
            Assert.That(channels.Single().TypeConflict, Is.False);

            ControlCurveClipUtility.RemoveChannelEverywhere(_track, "both");
            Assert.That(ControlCurveClipUtility.CollectTrackChannels(_track), Is.Empty);
            Assert.That(CurveCount(second), Is.EqualTo(0));
        }

        [Test]
        public void TrackConflict_IsReportedForSameNameDifferentType()
        {
            TimelineClip second = AddClip("B", 6);
            ControlCurveChannel mine = ControlCurveClipUtility.AddChannel(_clip, "spin", ControlValueTypeOption.Quaternion);
            ControlCurveClipUtility.AddChannel(second, "spin", ControlValueTypeOption.Vector3);

            Assert.That(ControlCurveClipUtility.TrackConflict(_clip, mine), Does.Contain("Vector3"));
            Assert.That(ControlCurveClipUtility.CollectTrackChannels(_track).Single().TypeConflict, Is.True);
        }

        [Test]
        public void Undo_RestoresChannelsAndCurves()
        {
            ControlCurveClipUtility.AddChannel(_clip, "a", ControlValueTypeOption.Float, 1f);
            Undo.IncrementCurrentGroup();
            ControlCurveClipUtility.RemoveChannel(_clip, "a");
            Assert.That(Asset.FindChannel("a"), Is.Null);

            Undo.PerformUndo();

            Assert.That(Asset.FindChannel("a"), Is.Not.Null, "remove undone");
            Assert.That(ControlCurveClipUtility.GetCurve(_clip, "a", 0), Is.Not.Null, "curve restored");
            Assert.That(Asset.Template.Get(0), Is.EqualTo(1f), "rest value restored");
        }

        [Test]
        public void AddedChannel_ReachesTheTargetAfterGraphRebuild()
        {
            var builder = new ControlGraphBuilder();
            int input = builder.AddInput("late.added", ControlSignalKind.Continuous, ControlValueType.Float);
            int output = builder.AddOutput("out", ControlSignalKind.Continuous, ControlValueType.Float);
            builder.Connect(input, output, "Value");
            ControlGraphBuildResult result = builder.Build();
            Assert.That(result.Succeeded, Is.True, () => string.Join("\n", result.Errors));
            CompiledControlGraph graph = result.CreateAsset();

            var targetObject = new GameObject("Target");
            var directorObject = new GameObject("Director");
            try
            {
                ControlSignalTarget target = targetObject.AddComponent<ControlSignalTarget>();
                target.SetGraph(graph);
                PlayableDirector director = directorObject.AddComponent<PlayableDirector>();
                director.playableAsset = _timeline;
                director.SetGenericBinding(_track, target);
                director.RebuildGraph();

                // Added after the graph was built: a rebuild (what the utility's Timeline refresh does) picks it up.
                ControlCurveClipUtility.AddChannel(_clip, "late.added", ControlValueTypeOption.Float, 0.75f);
                director.RebuildGraph();
                director.time = 1;
                director.Evaluate();
                target.Evaluate();

                Assert.That(target.TryGetInputValue("late.added", out float value), Is.True);
                Assert.That(value, Is.EqualTo(0.75f).Within(1e-5f));
            }
            finally
            {
                Object.DestroyImmediate(directorObject);
                Object.DestroyImmediate(targetObject);
                Object.DestroyImmediate(graph);
            }
        }
    }
}
