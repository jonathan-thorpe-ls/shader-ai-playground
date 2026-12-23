using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.ProcGeo.Channels.Editor;
using Sonosthesia.Testing;
using UnityEngine;
using UnityEngine.TestTools;

namespace Sonosthesia.ProcGeo.Channels.Tests
{
    /// <summary>
    /// The pitch source (Reactive Geometry Phase 9 M10, D18): its five rules, the stride and the
    /// seed, a scale replaced while playing, an empty scale, and the note names of its Inspector.
    /// </summary>
    public sealed class SurfaceTouchPitchTests
    {
        private static readonly float[] Major = { 60f, 62f, 64f, 65f, 67f, 69f, 71f };
        private GameObject _owner;

        [TearDown]
        public void TearDown()
        {
            if (_owner != null) Object.DestroyImmediate(_owner);
        }

        private SurfaceTouchPitch Make(SurfaceTouchPitchRule rule, float[] scale = null)
        {
            _owner = new GameObject("Pitch");
            SurfaceTouchPitch pitch = _owner.AddComponent<SurfaceTouchPitch>();
            pitch.SetScale(scale ?? Major);
            pitch.Rule = rule;
            return pitch;
        }

        private static float[] Take(SurfaceTouchPitch pitch, int count, int group = 0, Vector3 place = default)
        {
            float[] notes = new float[count];
            for (int i = 0; i < count; i++)
                Assert.That(pitch.TryPitch(group, place, out notes[i]), Is.True);
            return notes;
        }

        [Test]
        public void AscendingByTwoPlaysThirdsAndVisitsEveryNote()
        {
            SurfaceTouchPitch pitch = Make(SurfaceTouchPitchRule.Ascending);
            pitch.Stride = 2;
            Assert.That(Take(pitch, 8), Is.EqualTo(new[] { 60f, 64f, 67f, 71f, 62f, 65f, 69f, 60f }));
            Assert.That(pitch.LastIndex, Is.Zero);
            Assert.That(pitch.Given, Is.EqualTo(8));
        }

        [Test]
        public void DescendingGoesRoundToTheTopFromWhereItStarts()
        {
            SurfaceTouchPitch pitch = Make(SurfaceTouchPitchRule.Descending);
            pitch.Start = 2;
            Assert.That(Take(pitch, 5), Is.EqualTo(new[] { 64f, 62f, 60f, 71f, 69f }));
        }

        [Test]
        public void RandomIsTheSameForTheSameSeedAndCanAvoidRepeats()
        {
            SurfaceTouchPitch pitch = Make(SurfaceTouchPitchRule.Random);
            pitch.Seed = 42;
            float[] first = Take(pitch, 200);
            pitch.Restart();
            Assert.That(Take(pitch, 200), Is.EqualTo(first), "the same seed, the same notes");
            Assert.That(new HashSet<float>(first), Is.SubsetOf(Major));
            HashSet<float> seen = new(first);
            Assert.That(seen, Has.Count.EqualTo(7), "every note comes");
            pitch.Seed = 43;
            Assert.That(Take(pitch, 200), Is.Not.EqualTo(first), "another seed, other notes");

            pitch.AllowRepeat = false;
            float[] noRepeat = Take(pitch, 500);
            for (int i = 1; i < noRepeat.Length; i++)
                Assert.That(noRepeat[i], Is.Not.EqualTo(noRepeat[i - 1]), $"note {i}");
        }

        [Test]
        public void BySetAndByPlaceFollowTheTouch()
        {
            SurfaceTouchPitch pitch = Make(SurfaceTouchPitchRule.BySet);
            Assert.That(pitch.TryPitch(3, default, out float note), Is.True);
            Assert.That(note, Is.EqualTo(65f));
            Assert.That(pitch.TryPitch(9, default, out note), Is.True);
            Assert.That(note, Is.EqualTo(64f), "round the scale");
            Assert.That(pitch.TryPitch(-1, default, out note), Is.True);
            Assert.That(note, Is.EqualTo(60f), "no group: the first");

            pitch.Rule = SurfaceTouchPitchRule.ByPlace;
            pitch.Axis = SurfaceTouchAxis.Z;
            Assert.That(pitch.TryPitch(0, new Vector3(1f, 1f, -1f), out note), Is.True);
            Assert.That(note, Is.EqualTo(60f), "−1: the bottom");
            Assert.That(pitch.TryPitch(0, new Vector3(0f, 0f, 1f), out note), Is.True);
            Assert.That(note, Is.EqualTo(71f), "1: the top");
            Assert.That(pitch.TryPitch(0, new Vector3(0f, 0f, 0f), out note), Is.True);
            Assert.That(note, Is.EqualTo(65f), "the middle of seven");
        }

        [Test]
        public void AScaleReplacedWhilePlayingKeepsTheCountersPlaceWithoutAllocating()
        {
            SurfaceTouchPitch pitch = Make(SurfaceTouchPitchRule.Ascending);
            Take(pitch, 3);
            float[] minor = { 60f, 62f, 63f, 65f, 67f, 68f, 70f };
            Assert.That(pitch.TryPitch(0, default, out _), Is.True);
            int last = pitch.LastIndex;
            long allocated = AllocationProbe.SteadyAllocation(() => pitch.SetScale(minor));
            Assert.That(allocated, Is.Zero, "the same length");
            Assert.That(pitch.TryPitch(0, default, out float note), Is.True);
            Assert.That(note, Is.EqualTo(minor[last + 1]));
            allocated = AllocationProbe.SteadyAllocation(() => pitch.TryPitch(0, default, out _));
            Assert.That(allocated, Is.Zero);
        }

        [Test]
        public void AnEmptyScaleGivesNoPitchAndTheSourcePlaysItsDefault()
        {
            SurfaceTouchPitch pitch = Make(SurfaceTouchPitchRule.Ascending);
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("The scale is empty"));
            pitch.SetScale(System.ReadOnlySpan<float>.Empty);
            Assert.That(pitch.Problem, Does.StartWith("The scale is empty"));
            Assert.That(pitch.TryPitch(0, default, out _), Is.False);

            using SurfaceTouchTestRig rig = new();
            rig.Source.Pitch = pitch;
            rig.Source.DefaultPitch = 48f;
            rig.Source.Timing = SurfaceTouchTiming.Soonest;
            rig.Frames(1.15f, 2);
            rig.Frames(1.02f, 2);
            Assert.That(rig.Begins, Has.Count.EqualTo(1));
            Assert.That(rig.Float(0, "pitch"), Is.EqualTo(48f));
        }

        [Test]
        public void TheSourceAsksForAPitchAtEachBegin()
        {
            SurfaceTouchPitch pitch = Make(SurfaceTouchPitchRule.Descending);
            using SurfaceTouchTestRig rig = new();
            rig.Source.Pitch = pitch;
            rig.Source.Timing = SurfaceTouchTiming.Soonest;
            Vector3 a = Vector3.up, b = new Vector3(0.6f, 0.8f, 0f);
            rig.Frames(a * 1.15f, 2);
            rig.Frames(a * 1.02f, 2);
            rig.Frames(b * 1.15f, 2);
            rig.Frames(b * 1.02f, 2);
            Assert.That(rig.Begins, Has.Count.EqualTo(2));
            Assert.That(rig.Float(0, "pitch"), Is.EqualTo(60f));
            Assert.That(rig.Float(1, "pitch"), Is.EqualTo(71f));
            Assert.That(pitch.Given, Is.EqualTo(2));
        }

        [TestCase(60f, "C4")]
        [TestCase(69f, "A4")]
        [TestCase(61f, "C#4")]
        [TestCase(48f, "C3")]
        [TestCase(60.25f, "C4+25¢")]
        [TestCase(71.7f, "C5-30¢")]
        public void TheInspectorNamesNotes(float note, string name) =>
            Assert.That(SurfaceTouchPitchEditor.NoteName(note), Is.EqualTo(name));
    }
}
