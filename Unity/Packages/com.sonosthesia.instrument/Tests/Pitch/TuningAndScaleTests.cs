using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Instrument.Pitch.Tests
{
    /// <summary>Tunings, scales, pitch sets and steps, the two readers, and the anchors of plan §5.5 (M2, M3).</summary>
    [NoAutoStaticsCleanup]
    public sealed class TuningAndScaleTests
    {
        private const double Tolerance = 1e-6;
        private const string Library = "Packages/com.sonosthesia.instrument/PitchLibrary";

        private static Tuning Ratios(params string[] texts)
        {
            Assert.That(Tuning.TryCreate("test", "test", "", "test", texts, out Tuning tuning, out string error), Is.True, error);
            return tuning;
        }

        [Test]
        public void EqualStepsDivideThePeriod()
        {
            Tuning twelve = Tuning.Equal(12);
            Assert.That(twelve.Size, Is.EqualTo(12));
            Assert.That(twelve.Cents(7), Is.EqualTo(700).Within(Tolerance));
            Assert.That(twelve.Cents(12), Is.EqualTo(1200).Within(Tolerance));
            Assert.That(twelve.Cents(-1), Is.EqualTo(-100).Within(Tolerance));
            Assert.That(twelve.Cents(-12), Is.EqualTo(-1200).Within(Tolerance));
            Tuning bp = Tuning.Equal(13, 1200 * Math.Log(3, 2));
            Assert.That(bp.Cents(13), Is.EqualTo(1200 * Math.Log(3, 2)).Within(Tolerance), "a period of 3/1");
            Assert.That(bp.PeriodText, Is.Not.EqualTo("2/1"));
        }

        [Test]
        public void RatiosAndCentsKeepTheirTexts()
        {
            // A whole number is a ratio over 1: "3" is the period 3/1.
            Tuning t = Ratios("9/8", "701.955", "3");
            Assert.That(t.Size, Is.EqualTo(3));
            Assert.That(t.PeriodCents, Is.EqualTo(1200 * Math.Log(3, 2)).Within(Tolerance));
            Assert.That(t.DegreeCents(1), Is.EqualTo(1200 * Math.Log(9.0 / 8, 2)).Within(Tolerance));
            Assert.That(t.DegreeCents(2), Is.EqualTo(701.955).Within(Tolerance));
            Assert.That(t.DegreeText(0), Is.EqualTo("1/1"));
            Assert.That(t.DegreeText(1), Is.EqualTo("9/8"));
            Assert.That(t.DegreeText(2), Is.EqualTo("701.955"));
            Assert.That(t.PeriodText, Is.EqualTo("3"));
            Assert.That(Tuning.TryCreate("x", "x", "", "", new[] { "1.0", "3/1" }, out _, out _), Is.True, "a text with a dot is in cents");
        }

        [Test]
        public void ARatioGoesThroughTheNoteNumberAndBackWithinAHundredthOfACent()
        {
            foreach (string ratio in new[] { "3/2", "5/4", "7/4", "81/64", "256/243", "11/8", "27/25" })
            {
                PitchSet set = new(Ratios(ratio, "2/1"), null, 60);
                double note = set.Pitch(1);
                Assert.That(Tuning.TryParsePitch(ratio, out double cents, out _), Is.True);
                Assert.That((note - 60) * 100, Is.EqualTo(cents).Within(0.01), ratio);
                ResolvedPitch typed = PitchNotation.Resolve(ratio, PitchContext.Of(set));
                Assert.That(typed.Note, Is.EqualTo(note).Within(0.0001), ratio);
            }
        }

        private static readonly object[] BadTunings =
        {
            new object[] { new string[0], "no pitches" },
            new object[] { new[] { "3/2", "5/4", "2/1" }, "does not rise" },
            new object[] { new[] { "5/2", "2/1" }, "not below the period" },
            new object[] { new[] { "3/0", "2/1" }, "above 0" },
            new object[] { new[] { "three", "2/1" }, "not a ratio" },
            new object[] { new[] { "1/2" }, "not above the root" },
        };

        [TestCaseSource(nameof(BadTunings))]
        public void ATuningThatCannotBeIsRefusedAndSaysWhy(string[] texts, string says)
        {
            Assert.That(Tuning.TryCreate("bad", "bad", "", "", texts, out _, out string error), Is.False);
            Assert.That(error, Does.Contain(says));
        }

        [Test]
        public void ADegreeInDecimalCentsIsLabelledWithoutItsTrailingZeros()
        {
            Assert.That(ScalaReader.TryRead("Cents\n3\n100.00000\n701.95500\n1200.0", "cents", out Tuning t, out string error), Is.True, error);
            PitchSet set = new(t, null, 60);
            Assert.That(set.Label(1), Is.EqualTo("100"));
            Assert.That(set.Label(2), Is.EqualTo("701.955"));
            Assert.That(set.Label(4), Is.EqualTo("100'"));
            Assert.That(set.TryStepOfName("701.955", out int short5) && short5 == 2, Is.True, "the label names its degree");
            Assert.That(set.TryStepOfName("701.95500", out int long5) && long5 == 2, Is.True, "and so does the file's text");
        }

        [Test]
        public void StepsCountDegreesOfTheScaleAcrossPeriodsBothWays()
        {
            PitchSet major = new(Tuning.Equal(12), PitchNotationTests.MakeScale("ionian", new[] { 0, 2, 4, 5, 7, 9, 11 },
                new[] { "Do", "Re", "Mi", "Fa", "Sol", "La", "Ti" }), 60);
            double[] up = { 60, 62, 64, 65, 67, 69, 71, 72, 74 };
            for (int s = 0; s < up.Length; s++) Assert.That(major.Pitch(s), Is.EqualTo(up[s]).Within(Tolerance), $"step {s}");
            Assert.That(major.Pitch(-1), Is.EqualTo(59).Within(Tolerance));
            Assert.That(major.Pitch(-7), Is.EqualTo(48).Within(Tolerance));
            Assert.That(major.Pitch(-8), Is.EqualTo(47).Within(Tolerance));
            Assert.That(major.Degree(-1), Is.EqualTo(6));
            Assert.That(major.Period(-1), Is.EqualTo(-1));
            Assert.That(major.Label(0), Is.EqualTo("Do"));
            Assert.That(major.Label(7), Is.EqualTo("Do'"));
            Assert.That(major.Label(15), Is.EqualTo("Re''"));
            Assert.That(major.Label(-1), Is.EqualTo("Ti,"));
            Assert.That(major.TryStepOfIndex(1, out _), Is.False, "C# is not in C major");
            Assert.That(major.TryStepOfIndex(14, out int d5) && d5 == 8, Is.True);
            Assert.That(major.TryStepOfIndex(-1, out int b3) && b3 == -1, Is.True);

            PitchSet all = new(Tuning.Equal(12), null, 60);
            Assert.That(all.DegreeCount, Is.EqualTo(12));
            Assert.That(all.Pitch(13), Is.EqualTo(73).Within(Tolerance));
        }

        [Test]
        public void ARangeOfPitchesGivesTheStepsBetweenThem()
        {
            PitchSet major = new(Tuning.Equal(12), PitchNotationTests.MakeScale("ionian", new[] { 0, 2, 4, 5, 7, 9, 11 }, null), 60);
            List<int> steps = new();
            major.StepsBetween(60, 72, steps);
            Assert.That(steps, Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5, 6, 7 }));
            major.StepsBetween(59.5, 72.5, steps);
            Assert.That(steps, Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5, 6, 7 }));
            major.StepsBetween(72, 55, steps);
            Assert.That(steps, Is.EqualTo(new[] { -3, -2, -1, 0, 1, 2, 3, 4, 5, 6, 7 }), "the ends in either order");
            major.Steps(-2, 3, steps);
            Assert.That(steps, Is.EqualTo(new[] { -2, -1, 0 }));
        }

        [Test]
        public void AScaleOfAnotherSizeIsSetAsideWithAProblem()
        {
            Scale seven = PitchNotationTests.MakeScale("seven", new[] { 0, 2, 4, 5, 7, 9, 11 }, null);
            PitchSet set = new(Tuning.Equal(22), seven, 60);
            Assert.That(set.Scale, Is.Null);
            Assert.That(set.Problem, Does.Contain("written for a tuning of 12"));
            Assert.That(set.DegreeCount, Is.EqualTo(22));
        }

        private static readonly object[] BadScales =
        {
            new object[] { new[] { 0, 2, 2 }, null, "does not rise" },
            new object[] { new[] { 0, 12 }, null, "not an index" },
            new object[] { new[] { 0, 2 }, new[] { "a" }, "1 names for 2" },
            new object[] { new[] { 0, 2 }, new[] { "a", "A" }, "given twice" },
            new object[] { new[] { 0, 2 }, new[] { "a", "b'" }, "mark of period" },
            new object[] { new int[0], null, "no degrees" },
        };

        [TestCaseSource(nameof(BadScales))]
        public void AScaleThatCannotBeIsRefusedAndSaysWhy(int[] degrees, string[] names, string says)
        {
            Assert.That(Scale.TryCreate("bad", "bad", "", "", "", 12, "12-edo", degrees, names, out _, out string error), Is.False);
            Assert.That(error, Does.Contain(says));
        }

        // ------------------------------------------------------------------ readers

        [Test]
        public void TheScalaReaderReadsCommentsDescriptionCountAndPitches()
        {
            const string text = "! meantone.scl\n! Name: Quarter-comma meantone (part)\n! Source: a test.\n! Source: two lines.\nA test tuning\n 3\n!\n 193.157 a comment\n 5/4\n 2/1\n";
            Assert.That(ScalaReader.TryRead(text, "meantone", out Tuning t, out string error), Is.True, error);
            Assert.That(t.Id, Is.EqualTo("meantone"));
            Assert.That(t.Name, Is.EqualTo("Quarter-comma meantone (part)"));
            Assert.That(t.Description, Is.EqualTo("A test tuning"));
            Assert.That(t.Source, Is.EqualTo("a test. two lines."));
            Assert.That(t.Size, Is.EqualTo(3));
            Assert.That(t.DegreeCents(1), Is.EqualTo(193.157).Within(Tolerance));
            Assert.That(ScalaReader.TryRead("No name\n2\n3/2\n2/1", "plain", out Tuning plain, out _), Is.True);
            Assert.That(plain.Name, Is.EqualTo("No name"));
        }

        private static readonly object[] BadScala =
        {
            new object[] { "", "empty" },
            new object[] { "! only comments", "no description" },
            new object[] { "desc\n", "no number of pitches" },
            new object[] { "desc\nmany\n3/2\n", "not a number of pitches" },
            new object[] { "desc\n3\n3/2\n2/1\n", "2 pitches for the 3" },
            new object[] { "desc\n2\n3/2\n4/3\n", "not below the period" },
        };

        [TestCaseSource(nameof(BadScala))]
        public void ABadScalaFileIsRefusedAndSaysWhy(string text, string says)
        {
            Assert.That(ScalaReader.TryRead(text, "bad", out _, out string error), Is.False);
            Assert.That(error, Does.Contain(says));
        }

        [Test]
        public void TheScaleReaderReadsItsJson()
        {
            const string json = "{ \"name\": \"Test\", \"family\": \"F\", \"source\": \"S\", \"tuningSize\": 12, \"defaultTuning\": \"12-edo\", " +
                                "\"degrees\": [0, 4, 7], \"degreeNames\": [\"one\", \"three\", \"five \\u00e9\"] }";
            Assert.That(ScaleReader.TryRead(json, "test", out Scale s, out string error), Is.True, error);
            Assert.That(s.Name, Is.EqualTo("Test"));
            Assert.That(s.Count, Is.EqualTo(3));
            Assert.That(s.Degree(2), Is.EqualTo(7));
            Assert.That(s.DegreeName(2), Is.EqualTo("five é"));
            Assert.That(ScaleReader.TryRead("[1, 2]", "x", out _, out error), Is.False);
            Assert.That(error, Does.Contain("JSON object"));
            Assert.That(ScaleReader.TryRead("{\"tuningSize\": 12.5, \"degrees\": [0]}", "x", out _, out error), Is.False);
            Assert.That(error, Does.Contain("tuningSize"));
            Assert.That(ScaleReader.TryRead("{ \"degrees\": [0, 1 }", "x", out _, out error), Is.False);
            Assert.That(error, Does.Contain("not valid JSON"));
        }

        // ------------------------------------------------------------------ the library's files

        private static IEnumerable<string> Files(string folder, string pattern) => Directory.GetFiles(Path.Combine(Library, folder), pattern);

        [Test]
        public void EveryTuningFileOfTheLibraryLoadsRisesAndNamesASource()
        {
            int count = 0;
            foreach (string path in Files("Tunings", "*.scl"))
            {
                Assert.That(ScalaReader.TryRead(File.ReadAllText(path), Path.GetFileNameWithoutExtension(path), out Tuning t, out string error), Is.True, $"{path}: {error}");
                Assert.That(t.Source, Is.Not.Empty, $"{path} names no source");
                for (int i = 1; i < t.Size; i++) Assert.That(t.DegreeCents(i), Is.GreaterThan(t.DegreeCents(i - 1)), path);
                count++;
            }
            Assert.That(count, Is.GreaterThanOrEqualTo(12), "about 12 tunings (D9)");
        }

        [Test]
        public void EveryScaleFileOfTheLibraryLoadsNamesASourceAndFitsItsDefaultTuning()
        {
            Dictionary<string, Tuning> tunings = new();
            foreach (string path in Files("Tunings", "*.scl"))
            {
                ScalaReader.TryRead(File.ReadAllText(path), Path.GetFileNameWithoutExtension(path), out Tuning t, out _);
                tunings[t.Id] = t;
            }
            int count = 0;
            foreach (string path in Files("Scales", "*.scale"))
            {
                string id = Path.GetFileNameWithoutExtension(path);
                Assert.That(ScaleReader.TryRead(File.ReadAllText(path), id, out Scale s, out string error), Is.True, $"{path}: {error}");
                Assert.That(s.Source, Is.Not.Empty, $"{path} names no source");
                Assert.That(s.Family, Is.Not.Empty, $"{path} has no family");
                Assert.That(tunings.TryGetValue(s.DefaultTuning, out Tuning own), Is.True, $"{path}: no tuning '{s.DefaultTuning}'");
                Assert.That(own.Size, Is.EqualTo(s.TuningSize), $"{path}: its default tuning has another size");
                count++;
            }
            Assert.That(count, Is.GreaterThanOrEqualTo(50), "about 50 scales (D9)");
        }

        private static Scale ReadScale(string id)
        {
            Assert.That(ScaleReader.TryRead(File.ReadAllText(Path.Combine(Library, "Scales", id + ".scale")), id, out Scale s, out string error), Is.True, error);
            return s;
        }

        private static int[] DegreesOf(Scale s)
        {
            int[] d = new int[s.Count];
            for (int i = 0; i < d.Length; i++) d[i] = s.Degree(i);
            return d;
        }

        private static readonly object[] Thaats =
        {
            new object[] { "bilawal", new[] { 0, 2, 4, 5, 7, 9, 11 } },
            new object[] { "kalyan", new[] { 0, 2, 4, 6, 7, 9, 11 } },
            new object[] { "khamaj", new[] { 0, 2, 4, 5, 7, 9, 10 } },
            new object[] { "bhairav", new[] { 0, 1, 4, 5, 7, 8, 11 } },
            new object[] { "poorvi", new[] { 0, 1, 4, 6, 7, 8, 11 } },
            new object[] { "marwa", new[] { 0, 1, 4, 6, 7, 9, 11 } },
            new object[] { "kafi", new[] { 0, 2, 3, 5, 7, 9, 10 } },
            new object[] { "asavari", new[] { 0, 2, 3, 5, 7, 8, 10 } },
            new object[] { "bhairavi", new[] { 0, 1, 3, 5, 7, 8, 10 } },
            new object[] { "todi", new[] { 0, 1, 3, 6, 7, 8, 11 } },
        };

        [TestCaseSource(nameof(Thaats))]
        public void TheTenThaatsAreThePlansTable(string thaat, int[] degrees) =>
            Assert.That(DegreesOf(ReadScale("thaat-" + thaat)), Is.EqualTo(degrees));

        [Test]
        public void TheMaqamAnchorsHoldOnTwentyFourSteps()
        {
            Assert.That(DegreesOf(ReadScale("maqam-rast")), Is.EqualTo(new[] { 0, 4, 7, 10, 14, 18, 21 }));
            Assert.That(DegreesOf(ReadScale("maqam-bayati")), Is.EqualTo(new[] { 0, 3, 6, 10, 14, 16, 20 }));
            Assert.That(ReadScale("maqam-rast").TuningSize, Is.EqualTo(24));
        }

        [Test]
        public void TheMelakartaAreMadeByRule()
        {
            Assert.That(Melakarta.Degrees(29), Is.EqualTo(new[] { 0, 2, 4, 5, 7, 9, 11 }), "29 is the major scale");
            Assert.That(Melakarta.Degrees(15), Is.EqualTo(new[] { 0, 1, 4, 5, 7, 8, 11 }));
            Assert.That(Melakarta.Degrees(65), Is.EqualTo(new[] { 0, 2, 4, 6, 7, 9, 11 }));
            Assert.That(Melakarta.Degrees(8), Is.EqualTo(new[] { 0, 1, 3, 5, 7, 8, 10 }));
            Assert.That(Melakarta.Degrees(22), Is.EqualTo(new[] { 0, 2, 3, 5, 7, 9, 10 }));
            Assert.That(Melakarta.Names.Length, Is.EqualTo(72));
            HashSet<string> distinct = new();
            for (int m = 1; m <= 72; m++)
            {
                Scale s = Melakarta.Make(m);
                Assert.That(s.Count, Is.EqualTo(7));
                Assert.That(distinct.Add(string.Join(",", DegreesOf(s))), Is.True, $"melakarta {m} repeats another");
                Assert.That(Melakarta.TryParseId(s.Id, out int back) && back == m, Is.True);
            }
            Assert.That(Melakarta.Make(29).Name, Is.EqualTo("29 Dheerasankarabharanam"));
            Assert.That(Melakarta.DegreeNames(15), Is.EqualTo(new[] { "Sa", "Ri1", "Ga3", "Ma1", "Pa", "Dha1", "Ni3" }));
            Assert.Throws<ArgumentOutOfRangeException>(() => Melakarta.Degrees(73));
        }

        [Test]
        public void TheMeasuredGamelanTuningsKeepTheirPeriods()
        {
            Assert.That(ScalaReader.TryRead(File.ReadAllText(Path.Combine(Library, "Tunings", "slendro-kanyut-mesem.scl")), "s", out Tuning slendro, out _), Is.True);
            Assert.That(slendro.Size, Is.EqualTo(5));
            Assert.That(slendro.PeriodCents, Is.EqualTo(1219).Within(Tolerance));
            Assert.That(ScalaReader.TryRead(File.ReadAllText(Path.Combine(Library, "Tunings", "pelog-kanyut-mesem.scl")), "p", out Tuning pelog, out _), Is.True);
            Assert.That(pelog.Size, Is.EqualTo(7));
            Assert.That(pelog.PeriodCents, Is.EqualTo(1223).Within(Tolerance));
        }
    }
}
