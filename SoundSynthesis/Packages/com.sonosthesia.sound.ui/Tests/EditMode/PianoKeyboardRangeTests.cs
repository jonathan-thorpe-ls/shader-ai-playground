// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 3 plan, M5).

using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Sound.UI.Tests
{
    /// <summary>
    /// A keyboard range of any number of white keys from any white key (phase 3 plan M5), as the
    /// compact layout uses. The whole-octave range keeps its own tests (PianoKeyboardModelTests).
    /// </summary>
    public class PianoKeyboardRangeTests
    {
        static PianoKeyboardModel Range(int lowest, int whiteKeys)
        {
            var m = new PianoKeyboardModel { Width = 40f * whiteKeys, Height = 120f };
            m.SetRange(lowest, whiteKeys);
            return m;
        }

        static Vector2 OnWhite(PianoKeyboardModel m, int note) => new Vector2(m.KeyRect(note).center.x, m.Height * 0.9f);
        static Vector2 OnBlack(PianoKeyboardModel m, int note) => m.KeyRect(note).center;

        [Test]
        public void SixteenWhiteKeysFromCEndOnD()
        {
            PianoKeyboardModel m = Range(48, 16);
            Assert.That(m.WholeOctaves, Is.False);
            Assert.That(m.LowestNote, Is.EqualTo(48));
            Assert.That(m.HighestNote, Is.EqualTo(74), "C3 + 16 white keys ends on D5");
            Assert.That(m.RangeText, Is.EqualTo("C3-D5"));
            Assert.That(m.WhiteKeyWidth, Is.EqualTo(40f));
        }

        [Test]
        public void ElevenWhiteKeysFromFEndOnB()
        {
            PianoKeyboardModel m = Range(53, 11);
            Assert.That(m.LowestNote, Is.EqualTo(53));
            Assert.That(m.HighestNote, Is.EqualTo(71), "F3 + 11 white keys ends on B4");
            Assert.That(m.RangeText, Is.EqualTo("F3-B4"));
        }

        [Test]
        public void ALowestBlackKeyMovesDownToItsWhiteKey()
        {
            PianoKeyboardModel m = Range(54, 11);
            Assert.That(m.LowestNote, Is.EqualTo(53));
        }

        [Test]
        public void TheKeyUnderAPointAtBothEnds([Values(48, 53)] int lowest)
        {
            PianoKeyboardModel m = Range(lowest, lowest == 48 ? 16 : 11);
            int high = m.HighestNote;
            // Left end: the lowest white key, and the black key just above it when there is one.
            Assert.That(m.NoteAt(OnWhite(m, lowest)), Is.EqualTo(lowest));
            Assert.That(m.NoteAt(new Vector2(1f, 1f)), Is.EqualTo(lowest), "the top left corner is the lowest white key: no black key below it");
            Assert.That(m.NoteAt(OnBlack(m, lowest + 1)), Is.EqualTo(lowest + 1));
            // Right end: the highest white key; the black key below it; nothing above it.
            Assert.That(m.NoteAt(OnWhite(m, high)), Is.EqualTo(high));
            Assert.That(m.NoteAt(new Vector2(m.Width - 1f, 1f)), Is.EqualTo(high), "the top right corner is the highest white key: no black key above it");
            Assert.That(m.NoteAt(OnBlack(m, high - 1)), Is.EqualTo(high - 1));
            Assert.That(PianoKeyboardModel.IsBlack(high - 1), Is.True);
            Assert.That(m.NoteAt(new Vector2(m.Width + 1f, 10f)), Is.EqualTo(-1));
            // Every key in the range is under its own rectangle's centre.
            for (int note = lowest; note <= high; note++)
            {
                Vector2 p = PianoKeyboardModel.IsBlack(note) ? OnBlack(m, note) : OnWhite(m, note);
                Assert.That(m.NoteAt(p), Is.EqualTo(note), PianoKeyboardModel.NoteName(note));
            }
        }

        [Test]
        public void VelocityFollowsTheHeightOnAnyRange()
        {
            PianoKeyboardModel m = Range(53, 11);
            Rect r = m.KeyRect(55);
            Assert.That(m.VelocityAt(55, new Vector2(r.center.x, 0f)), Is.EqualTo(PianoKeyboardModel.VelocityAtTop).Within(1e-5f));
            Assert.That(m.VelocityAt(55, new Vector2(r.center.x, r.yMax)), Is.EqualTo(PianoKeyboardModel.VelocityAtBottom).Within(1e-5f));
            Rect b = m.KeyRect(54);
            Assert.That(m.VelocityAt(54, new Vector2(b.center.x, b.yMax)), Is.EqualTo(PianoKeyboardModel.VelocityAtBottom).Within(1e-5f));
        }

        [Test]
        public void TwoPointersOnOneKeyAreTwoInstances()
        {
            PianoKeyboardModel m = Range(53, 11);
            Vector2 p = OnWhite(m, 71);
            NoteInstance a = m.Press(1, p, out _);
            NoteInstance b = m.Press(2, p + new Vector2(0f, -5f), out _);
            Assert.That(a.note, Is.EqualTo(71));
            Assert.That(b.note, Is.EqualTo(71));
            Assert.That(m.Instances, Has.Count.EqualTo(2));
            Assert.That(m.Release(1), Is.SameAs(a));
            Assert.That(m.IsHeld(71), Is.True, "the second instance still holds the key");
            Assert.That(m.Release(2), Is.SameAs(b));
            Assert.That(m.IsHeld(71), Is.False);
        }

        [Test]
        public void OctaveShiftsKeepTheRangeAndHeldNotes()
        {
            PianoKeyboardModel m = Range(53, 11);
            NoteInstance held = m.Press(1, OnWhite(m, 60), out _);
            Assert.That(m.ShiftOctave(1), Is.True);
            Assert.That(m.LowestNote, Is.EqualTo(65));
            Assert.That(m.HighestNote, Is.EqualTo(83));
            Assert.That(m.WhiteKeyCount, Is.EqualTo(11));
            Assert.That(held.note, Is.EqualTo(60), "a held note keeps its pitch");
            Assert.That(m.ShiftOctave(-2), Is.True);
            Assert.That(m.LowestNote, Is.EqualTo(41));
        }

        [Test]
        public void TheRangeStaysWithinTheMidiRange()
        {
            PianoKeyboardModel m = Range(120, 16);
            Assert.That(m.HighestNote, Is.LessThanOrEqualTo(127));
            Assert.That(m.WhiteKeyCount, Is.EqualTo(16));
            Assert.That(m.ShiftOctave(1), Is.False, "a shift past G9 is refused");
            int lowest = m.LowestNote;
            m.SetRange(-5, 16);
            Assert.That(m.LowestNote, Is.Zero);
            Assert.That(m.ShiftOctave(-1), Is.False);
            Assert.That(lowest, Is.GreaterThan(0));
        }

        [Test]
        public void SettingOctavesGoesBackToWholeOctaves()
        {
            PianoKeyboardModel m = Range(53, 11);
            m.Octaves = 2;
            Assert.That(m.WholeOctaves, Is.True);
            Assert.That(m.LowestNote % 12, Is.Zero);
            Assert.That(m.WhiteKeyCount, Is.EqualTo(15));
        }

        [Test]
        public void TheElementAppliesItsAttributesInAnyOrder()
        {
            var a = new PianoKeyboard { lowestNote = 53, whiteKeys = 11 };
            var b = new PianoKeyboard { whiteKeys = 11, lowestNote = 53 };
            Assert.That(a.Model.LowestNote, Is.EqualTo(53));
            Assert.That(b.Model.LowestNote, Is.EqualTo(53));
            Assert.That(a.Model.HighestNote, Is.EqualTo(b.Model.HighestNote));
            var c = new PianoKeyboard { lowestNote = 36, octaves = 4 };
            Assert.That(c.Model.WholeOctaves, Is.True);
            Assert.That(c.Model.HighestNote, Is.EqualTo(84));
        }
    }
}
