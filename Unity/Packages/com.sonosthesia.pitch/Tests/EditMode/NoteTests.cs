using NUnit.Framework;

namespace Sonosthesia.Pitch.Tests
{
    public sealed class NoteTests
    {
        [TestCase(60, "C4")]
        [TestCase(61, "C#4")]
        [TestCase(69, "A4")]
        [TestCase(0, "C-1")]
        [TestCase(127, "G9")]
        [TestCase(128, "G#9")]
        [TestCase(-1, "B-2")]
        [TestCase(-12, "C-2")]
        public void ANoteHasItsNameAndOctave(long note, string name) => Assert.That(NoteNames.Of(note), Is.EqualTo(name));

        [TestCase(0, "C")]
        [TestCase(11, "B")]
        [TestCase(13, "C#")]
        [TestCase(-1, "B")]
        public void APitchClassHasItsName(long pitchClass, string name) => Assert.That(NoteNames.OfPitchClass(pitchClass), Is.EqualTo(name));

        [Test]
        public void ThereAreTwelveNames()
        {
            Assert.That(NoteNames.PitchClasses.Count, Is.EqualTo(12));
            for (int note = 0; note < 128; note++)
                Assert.That(NoteNames.Of(note), Is.EqualTo(NoteNames.PitchClasses[note % 12] + (note / 12 - 1)));
        }

        [TestCase(69.0, 440.0)]
        [TestCase(57.0, 220.0)]
        [TestCase(60.0, 261.6255653)]
        [TestCase(69.5, 452.8929841)]
        public void ANoteHasItsFrequency(double note, double hertz)
        {
            Assert.That(NoteFrequency.OfNote(note), Is.EqualTo(hertz).Within(1e-6));
            Assert.That(NoteFrequency.NoteOf(hertz), Is.EqualTo(note).Within(1e-6));
        }
    }
}
