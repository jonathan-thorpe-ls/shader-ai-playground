using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Instrument.Pitch.Tests
{
    /// <summary>The notations of plan §5.3 against a table of texts and answers, the problems, and writing a pitch back (M2).</summary>
    [NoAutoStaticsCleanup]
    public sealed class PitchNotationTests
    {
        private const double Tolerance = 1e-6;

        private static PitchSet Major => new(Tuning.Equal(12), MakeScale("ionian", new[] { 0, 2, 4, 5, 7, 9, 11 },
            new[] { "Do", "Re", "Mi", "Fa", "Sol", "La", "Ti" }), 60);

        private static PitchSet Bhairav => new(Tuning.Equal(12), MakeScale("thaat-bhairav", new[] { 0, 1, 4, 5, 7, 8, 11 },
            new[] { "Sa", "komal Re", "Ga", "Ma", "Pa", "komal Dha", "Ni" }), 60);

        internal static Scale MakeScale(string id, int[] degrees, string[] names, int size = 12)
        {
            Assert.That(Scale.TryCreate(id, id, "test", "", "test", size, "12-edo", degrees, names, out Scale scale, out string error), Is.True, error);
            return scale;
        }

        private static double Resolve(string text, PitchContext context, PitchForm form)
        {
            ResolvedPitch r = PitchNotation.Resolve(text, context);
            Assert.That(r.Problem, Is.Null, text);
            Assert.That(r.Form, Is.EqualTo(form), text);
            return r.Note;
        }

        private static readonly object[] Answers =
        {
            // text, expected note, form: in the default context (C4 = 60, A4 = 440 Hz, no root)
            new object[] { "60", 60.0, PitchForm.NoteNumber },
            new object[] { "61.5", 61.5, PitchForm.NoteNumber },
            new object[] { "0", 0.0, PitchForm.NoteNumber },
            new object[] { "127", 127.0, PitchForm.NoteNumber },
            new object[] { "A4", 69.0, PitchForm.NoteName },
            new object[] { "a4", 69.0, PitchForm.NoteName },
            new object[] { "A#3", 58.0, PitchForm.NoteName },
            new object[] { "Bb3", 58.0, PitchForm.NoteName },
            new object[] { "B♭3", 58.0, PitchForm.NoteName },
            new object[] { "C#4", 61.0, PitchForm.NoteName },
            new object[] { "Cb4", 59.0, PitchForm.NoteName },
            new object[] { "B#3", 60.0, PitchForm.NoteName },
            new object[] { "Fx4", 67.0, PitchForm.NoteName },
            new object[] { "Ebb4", 62.0, PitchForm.NoteName },
            new object[] { "C-1", 0.0, PitchForm.NoteName },
            new object[] { "G9", 127.0, PitchForm.NoteName },
            new object[] { "C4 +14c", 60.14, PitchForm.NoteName },
            new object[] { "D5 -50c", 73.5, PitchForm.NoteName },
            new object[] { "440Hz", 69.0, PitchForm.Frequency },
            new object[] { "880 hz", 81.0, PitchForm.Frequency },
            new object[] { "220HZ", 57.0, PitchForm.Frequency },
            new object[] { "Snare", 38.0, PitchForm.TableName },
            new object[] { "kick", 36.0, PitchForm.TableName },
            new object[] { "Closed Hi-Hat", 42.0, PitchForm.TableName },
            new object[] { "closedhihat", 42.0, PitchForm.TableName },
            new object[] { "Open Triangle", 81.0, PitchForm.TableName },
        };

        [TestCaseSource(nameof(Answers))]
        public void ATextResolvesInTheDefaultContext(string text, double expected, PitchForm form) =>
            Assert.That(Resolve(text, PitchContext.Default, form), Is.EqualTo(expected).Within(Tolerance));

        [Test]
        public void AFrequencyIsSixtyNinePlusTwelveTimesTheLogOfItsRatioTo440()
        {
            Assert.That(Resolve("261.63 hz", PitchContext.Default, PitchForm.Frequency), Is.EqualTo(60.0).Within(0.001));
            Assert.That(Resolve("100Hz", PitchContext.Default, PitchForm.Frequency), Is.EqualTo(69 + 12 * Math.Log(100.0 / 440, 2)).Within(Tolerance));
        }

        [Test]
        public void RatiosAndCentsCountFromTheRoot()
        {
            PitchContext context = PitchContext.Default;
            context.HasRoot = true;
            context.Root = 60;
            Assert.That(Resolve("3/2", context, PitchForm.Ratio), Is.EqualTo(60 + 12 * Math.Log(1.5, 2)).Within(Tolerance));
            Assert.That(Resolve("2/1", context, PitchForm.Ratio), Is.EqualTo(72).Within(Tolerance));
            Assert.That(Resolve("5 / 4", context, PitchForm.Ratio), Is.EqualTo(60 + 12 * Math.Log(1.25, 2)).Within(Tolerance));
            Assert.That(Resolve("+702c", context, PitchForm.Cents), Is.EqualTo(67.02).Within(Tolerance));
            Assert.That(Resolve("-50c", context, PitchForm.Cents), Is.EqualTo(59.5).Within(Tolerance));
            Assert.That(Resolve("1200c", context, PitchForm.Cents), Is.EqualTo(72).Within(Tolerance));
        }

        [Test]
        public void StepsAndDegreeNamesCountInThePitchSet()
        {
            PitchContext major = PitchContext.Of(Major);
            Assert.That(Resolve("@0", major, PitchForm.Step), Is.EqualTo(60));
            Assert.That(Resolve("@5", major, PitchForm.Step), Is.EqualTo(69));
            Assert.That(Resolve("@7", major, PitchForm.Step), Is.EqualTo(72));
            Assert.That(Resolve("@-1", major, PitchForm.Step), Is.EqualTo(59));
            Assert.That(Resolve("@ -8", major, PitchForm.Step), Is.EqualTo(47));
            Assert.That(Resolve("Re", major, PitchForm.DegreeName), Is.EqualTo(62), "Re is a degree");
            Assert.That(Resolve("D5", major, PitchForm.NoteName), Is.EqualTo(74), "D5 is a note name");

            PitchContext bhairav = PitchContext.Of(Bhairav);
            Assert.That(Resolve("Sa", bhairav, PitchForm.DegreeName), Is.EqualTo(60));
            Assert.That(Resolve("komal Re", bhairav, PitchForm.DegreeName), Is.EqualTo(61));
            Assert.That(Resolve("KOMAL  re", bhairav, PitchForm.DegreeName), Is.EqualTo(61), "case and spaces ignored");
            Assert.That(Resolve("Ga'", bhairav, PitchForm.DegreeName), Is.EqualTo(76), "one period up");
            Assert.That(Resolve("Ni,", bhairav, PitchForm.DegreeName), Is.EqualTo(59), "one period down");
            Assert.That(Resolve("Sa''", bhairav, PitchForm.DegreeName), Is.EqualTo(84));
            Assert.That(Resolve("komal Dha,", bhairav, PitchForm.DegreeName), Is.EqualTo(56));
            Assert.That(Resolve("3/2", bhairav, PitchForm.Ratio), Is.EqualTo(60 + 12 * Math.Log(1.5, 2)).Within(Tolerance), "the set's root");
        }

        [Test]
        public void TheReferenceMovesNoteNamesAndNotNumbersOrHertz()
        {
            PitchContext at432 = PitchContext.Default;
            at432.ReferenceA4 = 432;
            double shift = 12 * Math.Log(432.0 / 440, 2);
            Assert.That(Resolve("A4", at432, PitchForm.NoteName), Is.EqualTo(69 + shift).Within(Tolerance));
            Assert.That(Resolve("C4", at432, PitchForm.NoteName), Is.EqualTo(60 + shift).Within(Tolerance));
            Assert.That(Resolve("69", at432, PitchForm.NoteNumber), Is.EqualTo(69).Within(Tolerance));
            Assert.That(Resolve("440Hz", at432, PitchForm.Frequency), Is.EqualTo(69).Within(Tolerance));
        }

        [Test]
        public void TheOctaveOfMiddleCCanBeThree()
        {
            PitchContext live = PitchContext.Default;
            live.MiddleCOctave = 3;
            Assert.That(Resolve("C3", live, PitchForm.NoteName), Is.EqualTo(60));
            Assert.That(Resolve("A3", live, PitchForm.NoteName), Is.EqualTo(69));
            Assert.That(PitchNotation.NoteName(60, 3), Is.EqualTo("C3"));
            Assert.That(PitchNotation.NoteName(0, 3), Is.EqualTo("C-2"));
        }

        private static readonly object[] Problems =
        {
            new object[] { "", "nothing typed" },
            new object[] { "   ", "nothing typed" },
            new object[] { "128", "outside 0 to 127" },
            new object[] { "-1", "outside 0 to 127" },
            new object[] { "G#9", "outside 0 to 127" },
            new object[] { "0hz", "above 0 Hz" },
            new object[] { "3/2", "no root" },
            new object[] { "+702c", "no root" },
            new object[] { "@3", "no pitch set" },
            new object[] { "Sa", "is not a note number" },
            new object[] { "Banana", "is not a note number" },
            new object[] { "H4", "is not a note number" },
        };

        [TestCaseSource(nameof(Problems))]
        public void ATextThatResolvesToNothingIsAProblem(string text, string says)
        {
            ResolvedPitch r = PitchNotation.Resolve(text, PitchContext.Default);
            Assert.That(r.IsValid, Is.False, text);
            Assert.That(r.Problem, Does.Contain(says), text);
        }

        [Test]
        public void ANameNotOfTheScaleInUseIsAProblemThatNamesTheScale()
        {
            ResolvedPitch r = PitchNotation.Resolve("komal Re", PitchContext.Of(Major));
            Assert.That(r.IsValid, Is.False);
            Assert.That(r.Problem, Does.Contain("ionian"));
            Assert.That(PitchNotation.Resolve("0/2", PitchContext.Of(Major)).Problem, Does.Contain("above 0"));
        }

        [Test]
        public void ThePitchIsWrittenAsItsNearestNoteNameWithItsCents()
        {
            Assert.That(PitchNotation.NoteName(60), Is.EqualTo("C4"));
            Assert.That(PitchNotation.NoteName(58), Is.EqualTo("A#3"));
            Assert.That(PitchNotation.NoteName(60.14), Is.EqualTo("C4 +14c"));
            Assert.That(PitchNotation.NoteName(61.5), Is.EqualTo("C#4 +50c").Or.EqualTo("D4 -50c"));
            Assert.That(PitchNotation.NoteName(59.7), Is.EqualTo("C4 -30c"));
            Assert.That(PitchNotation.NoteName(0), Is.EqualTo("C-1"));
            Assert.That(PitchNotation.NoteName(60.14, withCents: false), Is.EqualTo("C4"));
            Assert.That(PitchNotation.Describe(69), Is.EqualTo("69.00 · A4 · 440.0 Hz"));
            Assert.That(PitchNotation.Describe(60), Does.StartWith("60.00 · C4 · 261.6"));
            Assert.That(PitchNotation.FormatNumber(61.5), Is.EqualTo("61.5"));
        }

        [Test]
        public void ANoteNameWrittenReadsBackToItsNumber()
        {
            foreach (double reference in new[] { 440.0, 432.0, 415.3 })
            foreach (int octave in new[] { 4, 3 })
            {
                PitchContext context = PitchContext.Default;
                context.ReferenceA4 = reference;
                context.MiddleCOctave = octave;
                for (double note = 1; note <= 126; note += 0.37)
                {
                    string written = PitchNotation.NoteName(note, octave, reference);
                    ResolvedPitch back = PitchNotation.Resolve(written, context);
                    Assert.That(back.IsValid, Is.True, $"{note} as {written}: {back.Problem}");
                    Assert.That(back.Note, Is.EqualTo(note).Within(0.001), $"{note} as {written}");
                }
            }
        }

        [Test]
        public void TheFormsAreTriedInTheOrderTheDocumentGives()
        {
            Assert.That(PitchNotation.Order, Is.EqualTo(new[]
            {
                PitchForm.Step, PitchForm.Frequency, PitchForm.Cents, PitchForm.Ratio, PitchForm.NoteNumber, PitchForm.NoteName,
                PitchForm.DegreeName, PitchForm.TableName,
            }));
            // A degree named like a drum: the degree wins, being tried first.
            PitchSet named = new(Tuning.Equal(12), MakeScale("drums", new[] { 0, 7 }, new[] { "Kick", "Top" }), 48);
            Assert.That(Resolve("Kick", PitchContext.Of(named), PitchForm.DegreeName), Is.EqualTo(48));
            // A number with an 'hz' is a frequency, not a note number; a number with a 'c' is cents.
            PitchContext rooted = PitchContext.Of(named);
            Assert.That(Resolve("100c", rooted, PitchForm.Cents), Is.EqualTo(49).Within(Tolerance));
        }

        [Test]
        public void TheGeneralMidiTableHasItsFortySevenKeysAndShortNames()
        {
            NameTable table = NameTable.GeneralMidiPercussion();
            for (int note = 35; note <= 81; note++) Assert.That(table.NameOf(note), Is.Not.Null, note.ToString());
            Assert.That(table.NameOf(36), Is.EqualTo("Bass Drum 1"));
            Assert.That(table.TryGet("Ride", out double ride) && ride == 51, Is.True);
            Assert.That(table.TryGet("Nothing", out _), Is.False);
        }
    }
}
