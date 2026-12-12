// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Sound.UI.Tests
{
    /// <summary>Piano keyboard and wheel models (phase 2 plan M4).</summary>
    public class PianoKeyboardModelTests
    {
        // Two octaves from C3 (48) to C5 (72): 15 white keys of 40 px, 120 px high.
        static PianoKeyboardModel Model() =>
            new PianoKeyboardModel { Octaves = 2, LowestNote = 48, Width = 600f, Height = 120f };

        [Test]
        public void RangeRoundsToCAndStaysWithinMidi()
        {
            var m = Model();
            Assert.That(m.HighestNote, Is.EqualTo(72));
            Assert.That(m.WhiteKeyCount, Is.EqualTo(15));
            m.LowestNote = 53;
            Assert.That(m.LowestNote, Is.EqualTo(48));
            m.LowestNote = 200;
            Assert.That(m.HighestNote, Is.LessThanOrEqualTo(127));
            Assert.That(m.LowestNote % 12, Is.Zero);
            m.LowestNote = -30;
            Assert.That(m.LowestNote, Is.Zero);
        }

        [Test]
        public void KeyUnderPointForWhiteAndBlackKeys()
        {
            var m = Model();
            // Low on the keys only white keys: the centre of each white key.
            int[] whites = { 48, 50, 52, 53, 55, 57, 59, 60, 62, 64, 65, 67, 69, 71, 72 };
            for (int i = 0; i < whites.Length; i++)
                Assert.That(m.NoteAt(new Vector2(i * 40f + 20f, 100f)), Is.EqualTo(whites[i]), $"white key {i}");
            // Black keys are 24 px wide, centred on the boundaries between white keys, 74.4 px high.
            int[] blacks = { 49, 51, 54, 56, 58, 61, 63, 66, 68, 70 };
            int[] boundary = { 1, 2, 4, 5, 6, 8, 9, 11, 12, 13 };
            for (int i = 0; i < blacks.Length; i++)
            {
                float x = boundary[i] * 40f;
                Assert.That(m.NoteAt(new Vector2(x, 30f)), Is.EqualTo(blacks[i]), $"black key {blacks[i]}");
                Assert.That(m.NoteAt(new Vector2(x - 11f, 70f)), Is.EqualTo(blacks[i]), "inside its left edge");
                Assert.That(m.NoteAt(new Vector2(x - 13f, 70f)), Is.EqualTo(whites[boundary[i] - 1]), "past its left edge: the white key");
                Assert.That(m.NoteAt(new Vector2(x + 11f, 30f)), Is.EqualTo(blacks[i]), "inside its right edge");
                Assert.That(m.NoteAt(new Vector2(x, 80f)), Is.Not.EqualTo(blacks[i]), "below it");
            }
            // No black key between E and F, or between B and C.
            Assert.That(m.NoteAt(new Vector2(120f, 30f)), Is.EqualTo(53));
            Assert.That(m.NoteAt(new Vector2(119f, 30f)), Is.EqualTo(52));
            Assert.That(m.NoteAt(new Vector2(280f, 30f)), Is.EqualTo(60));
            // Outside the keyboard.
            Assert.That(m.NoteAt(new Vector2(-1f, 50f)), Is.EqualTo(-1));
            Assert.That(m.NoteAt(new Vector2(600f, 50f)), Is.EqualTo(-1));
            Assert.That(m.NoteAt(new Vector2(300f, 120f)), Is.EqualTo(-1));
            // Every key's own rectangle centre maps back to it, across a shifted range too.
            m.ShiftOctave(2);
            for (int note = m.LowestNote; note <= m.HighestNote; note++)
                Assert.That(m.NoteAt(m.KeyRect(note).center), Is.EqualTo(note), $"centre of {note}");
        }

        [Test]
        public void VelocityFromPressPosition()
        {
            var m = Model();
            Assert.That(m.VelocityAt(60, new Vector2(300f, 0f)), Is.EqualTo(0.2f).Within(1e-6f));
            Assert.That(m.VelocityAt(60, new Vector2(300f, 60f)), Is.EqualTo(0.6f).Within(1e-6f));
            Assert.That(m.VelocityAt(60, new Vector2(300f, 120f)), Is.EqualTo(1f).Within(1e-6f));
            float blackBottom = 120f * PianoKeyboardModel.BlackKeyHeightRatio;
            Assert.That(m.VelocityAt(61, new Vector2(320f, blackBottom / 2f)), Is.EqualTo(0.6f).Within(1e-5f), "a black key's own height");
            NoteInstance i = m.Press(1, new Vector2(300f, 90f), out _);
            Assert.That(i.velocity, Is.EqualTo(0.8f).Within(1e-6f));
        }

        [Test]
        public void TwoPointersOnOneKeyGiveTwoInstancesReleasedIndependently()
        {
            var m = Model();
            NoteInstance a = m.Press(1, new Vector2(290f, 100f), out _);
            NoteInstance b = m.Press(2, new Vector2(300f, 110f), out _);
            Assert.That(a.note, Is.EqualTo(60));
            Assert.That(b.note, Is.EqualTo(60));
            Assert.That(a.serial, Is.Not.EqualTo(b.serial));
            Assert.That(m.Instances, Has.Count.EqualTo(2));
            Assert.That(m.Release(1), Is.SameAs(a));
            Assert.That(m.IsHeld(60), Is.True, "the second instance still holds the key");
            Assert.That(m.Instances, Is.EqualTo(new[] { b }));
            Assert.That(m.Release(1), Is.Null, "a second release of the same pointer does nothing");
            Assert.That(m.Release(2), Is.SameAs(b));
            Assert.That(m.IsHeld(60), Is.False);
        }

        [Test]
        public void TenSimultaneousPointers()
        {
            var m = Model();
            var notes = new List<int>();
            for (int p = 1; p <= 10; p++)
            {
                NoteInstance i = m.Press(p, new Vector2(p * 40f + 20f, 100f), out NoteInstance released);
                Assert.That(released, Is.Null);
                notes.Add(i.note);
            }
            Assert.That(m.Instances, Has.Count.EqualTo(10));
            Assert.That(notes, Is.EqualTo(new[] { 50, 52, 53, 55, 57, 59, 60, 62, 64, 65 }));
            for (int p = 10; p >= 1; p -= 2) Assert.That(m.Release(p).pointerId, Is.EqualTo(p));
            Assert.That(m.Instances, Has.Count.EqualTo(5));
            Assert.That(m.ReleaseAll(), Has.Count.EqualTo(5));
            Assert.That(m.Instances, Is.Empty);
        }

        [Test]
        public void PressAgainWithAHeldPointerReleasesTheStaleInstance()
        {
            var m = Model();
            NoteInstance a = m.Press(1, new Vector2(20f, 100f), out _);
            NoteInstance b = m.Press(1, new Vector2(60f, 100f), out NoteInstance released);
            Assert.That(released, Is.SameAs(a));
            Assert.That(m.Instances, Is.EqualTo(new[] { b }));
            Assert.That(m.Press(1, new Vector2(-5f, 100f), out released), Is.Null, "off the keys: no instance");
            Assert.That(released, Is.SameAs(b));
        }

        [Test]
        public void DraggedOffTheKeyboardKeepsItsInstanceAndNote()
        {
            var m = Model();
            NoteInstance i = m.Press(3, new Vector2(300f, 100f), out _);
            Assert.That(m.Move(3, new Vector2(330f, 100f)), Is.SameAs(i));
            Assert.That(i.note, Is.EqualTo(60), "moving onto D does not change the note");
            Assert.That(m.Move(3, new Vector2(900f, -400f)), Is.SameAs(i));
            Assert.That(i.note, Is.EqualTo(60));
            Assert.That(m.Instances, Has.Count.EqualTo(1));
            Assert.That(m.Move(4, new Vector2(10f, 10f)), Is.Null, "another pointer holds nothing");
            Assert.That(m.Release(3), Is.SameAs(i));
        }

        [Test]
        public void ExpressionForKnownDrags()
        {
            var m = Model(); // octave width 280 px, height 120 px
            NoteInstance i = m.Press(1, new Vector2(300f, 100f), out _);
            Assert.That((i.x, i.y), Is.EqualTo((0f, 0f)));
            m.Move(1, new Vector2(370f, 70f));
            Assert.That(i.x, Is.EqualTo(0.25f).Within(1e-6f), "70 px right of 280");
            Assert.That(i.y, Is.EqualTo(0.25f).Within(1e-6f), "30 px up of 120");
            m.Move(1, new Vector2(160f, 140f));
            Assert.That(i.x, Is.EqualTo(-0.5f).Within(1e-6f));
            Assert.That(i.y, Is.EqualTo(-1f / 3f).Within(1e-6f));
            m.Move(1, new Vector2(2000f, -1000f));
            Assert.That((i.x, i.y), Is.EqualTo((1f, 1f)), "clamped");
            m.Move(1, new Vector2(-2000f, 1000f));
            Assert.That((i.x, i.y), Is.EqualTo((-1f, -1f)));
            Assert.That(i.point, Is.EqualTo(new Vector2(-2000f, 1000f)));
            Assert.That(i.pressPoint, Is.EqualTo(new Vector2(300f, 100f)));
        }

        [Test]
        public void CancelReleasesTheInstance()
        {
            // The element maps pointer cancel and lost capture to Release; the model has one path.
            var m = Model();
            NoteInstance i = m.Press(5, new Vector2(300f, 100f), out _);
            Assert.That(m.Release(5), Is.SameAs(i));
            Assert.That(m.Find(5), Is.Null);
        }

        [Test]
        public void OctaveShiftKeepsHeldInstancesAtTheirNotes()
        {
            var m = Model();
            NoteInstance i = m.Press(1, new Vector2(300f, 100f), out _);
            Assert.That(m.ShiftOctave(1), Is.True);
            Assert.That(m.LowestNote, Is.EqualTo(60));
            Assert.That(i.note, Is.EqualTo(60));
            Assert.That(m.IsHeld(60), Is.True);
            m.Move(1, new Vector2(310f, 100f));
            Assert.That(i.note, Is.EqualTo(60));
            Assert.That(m.NoteAt(new Vector2(300f, 100f)), Is.EqualTo(72), "a new press there gets the shifted key");
            Assert.That(m.Release(1).note, Is.EqualTo(60));
            m.LowestNote = 108;
            Assert.That(m.ShiftOctave(1), Is.False, "the top of the MIDI range");
        }

        [Test]
        public void ExternalNotesNest()
        {
            var m = Model();
            m.SetExternalNote(60, true);
            m.SetExternalNote(60, true);
            m.SetExternalNote(60, false);
            Assert.That(m.IsExternal(60), Is.True);
            m.SetExternalNote(60, false);
            m.SetExternalNote(60, false);
            Assert.That(m.IsExternal(60), Is.False);
            m.SetExternalNote(60, true);
            Assert.That(m.IsExternal(60), Is.True, "an extra off does not go below zero");
            m.ClearExternalNotes();
            Assert.That(m.IsExternal(60), Is.False);
            m.SetExternalNote(200, true);
            Assert.That(m.IsExternal(200), Is.False);
        }

        [Test]
        public void PitchWheelReturnsToZero()
        {
            var w = new WheelModel { Bipolar = true, SpringBack = true, Length = 200f };
            Assert.That(w.BeginDrag(1, 100f), Is.True);
            Assert.That(w.BeginDrag(2, 100f), Is.False, "one pointer at a time");
            Assert.That(w.Drag(1, 50f), Is.True);
            Assert.That(w.Value, Is.EqualTo(0.5f).Within(1e-6f), "50 px of 200 is a quarter of the range -1..1");
            w.Drag(1, -500f);
            Assert.That(w.Value, Is.EqualTo(1f));
            w.Drag(1, 500f);
            Assert.That(w.Value, Is.EqualTo(-1f));
            Assert.That(w.EndDrag(2), Is.False);
            Assert.That(w.EndDrag(1), Is.True);
            Assert.That(w.Value, Is.Zero);
            Assert.That(w.IsDragging, Is.False);
        }

        [Test]
        public void ModulationWheelStays()
        {
            var w = new WheelModel { Bipolar = false, SpringBack = false, Length = 200f };
            w.BeginDrag(0, 100f);
            w.Drag(0, 40f);
            Assert.That(w.Value, Is.EqualTo(0.3f).Within(1e-6f), "60 px of 200 over 0..1");
            w.Drag(0, 300f);
            Assert.That(w.Value, Is.Zero, "clamped at 0");
            w.Drag(0, 20f);
            Assert.That(w.EndDrag(0), Is.False);
            Assert.That(w.Value, Is.EqualTo(0.4f).Within(1e-6f));
            w.BeginDrag(0, 100f);
            w.Drag(0, 80f);
            Assert.That(w.Value, Is.EqualTo(0.5f).Within(1e-6f), "a new drag starts from the current value");
        }
    }
}
