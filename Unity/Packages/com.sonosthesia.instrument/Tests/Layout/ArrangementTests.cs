using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Instrument.Pitch;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout.Tests
{
    /// <summary>The arrangements, the order, size by pitch and the solver (M5): counts, places, identifiers, arithmetic.</summary>
    public sealed class ArrangementTests
    {
        internal static PitchLibrary Library => AssetDatabase.LoadAssetAtPath<PitchLibrary>(PitchLibrary.DefaultPath);

        internal static LayoutDefinition Definition(ArrangementKind kind, string scale = "ionian", int first = 0, int count = 8)
        {
            LayoutDefinition d = new() { arrangement = kind };
            d.pitches.scale = scale;
            d.pitches.firstStep = first;
            d.pitches.stepCount = count;
            return d;
        }

        internal static List<LayoutSlot> Solve(LayoutDefinition d, List<string> problems = null)
        {
            List<LayoutSlot> slots = new();
            LayoutSolver.Solve(d, Library, slots, problems ?? new List<string>());
            return slots;
        }

        private static float MinimumDistance(List<LayoutSlot> slots)
        {
            float least = float.MaxValue;
            for (int i = 0; i < slots.Count; i++)
            for (int j = i + 1; j < slots.Count; j++)
                least = Mathf.Min(least, Vector3.Distance(slots[i].Position, slots[j].Position));
            return least;
        }

        [Test]
        public void TheLibraryAssetListsEveryFileOfTheLibrary()
        {
            PitchLibrary library = Library;
            Assert.That(library, Is.Not.Null, PitchLibrary.DefaultPath);
            int tunings = System.IO.Directory.GetFiles("Packages/com.sonosthesia.instrument/PitchLibrary/Tunings", "*.scl").Length;
            int scales = System.IO.Directory.GetFiles("Packages/com.sonosthesia.instrument/PitchLibrary/Scales", "*.scale").Length;
            List<LibraryEntry> entries = new();
            library.TuningEntries(entries);
            Assert.That(entries.Count, Is.EqualTo(tunings));
            library.ScaleEntries(entries);
            Assert.That(entries.Count(e => !e.Id.StartsWith("melakarta-")), Is.EqualTo(scales));
            Assert.That(entries.Count(e => e.Id.StartsWith("melakarta-")), Is.EqualTo(72));
            Assert.That(library.TryGetScale("melakarta-29", out Scale m29, out _), Is.True);
            Assert.That(m29.Count, Is.EqualTo(7));
            Assert.That(library.TryGetTuning("shruti-22", out Tuning shruti, out _) && shruti.Size == 22, Is.True);
        }

        [Test]
        public void ALineGivesOneSlotPerStepRisingAndEvenlySpaced()
        {
            List<LayoutSlot> slots = Solve(Definition(ArrangementKind.Line));
            Assert.That(slots.Select(s => s.Id), Is.EqualTo(Enumerable.Range(0, 8)));
            Assert.That(slots.Select(s => s.Pitch), Is.EqualTo(new[] { 60f, 62, 64, 65, 67, 69, 71, 72 }));
            Assert.That(slots.Select(s => s.Label), Is.EqualTo(new[] { "Do", "Re", "Mi", "Fa", "Sol", "La", "Ti", "Do'" }));
            for (int i = 0; i < 8; i++)
                Assert.That(Vector3.Distance(slots[i].Position, new Vector3(-0.5f + i / 7f, 0f, 0f)), Is.LessThan(1e-5f));
            Assert.That(slots[0].IsRoot && slots[7].IsRoot && !slots[1].IsRoot, Is.True);
        }

        [Test]
        public void AnArcKeepsItsEndsAndBulgesAwayFromThePlayer()
        {
            LayoutDefinition d = Definition(ArrangementKind.Line, count: 9);
            d.line.bend = 120f;
            List<LayoutSlot> slots = Solve(d);
            Assert.That(Vector3.Distance(slots[0].Position, d.line.start), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(slots[8].Position, d.line.end), Is.LessThan(1e-4f));
            Assert.That(slots[4].Position.z, Is.GreaterThan(0.1f));
            // Evenly spaced along the arc: the chords between neighbours are equal.
            float chord = Vector3.Distance(slots[0].Position, slots[1].Position);
            for (int i = 1; i < 8; i++) Assert.That(Vector3.Distance(slots[i].Position, slots[i + 1].Position), Is.EqualTo(chord).Within(1e-4f));
        }

        [Test]
        public void SpacingByIntervalPlacesEachStepInProportionToItsPitch()
        {
            LayoutDefinition d = Definition(ArrangementKind.Line);
            d.line.spacing = LineSpacing.ByInterval;
            List<LayoutSlot> slots = Solve(d);
            for (int i = 0; i < 8; i++)
                Assert.That(slots[i].Position.x, Is.EqualTo(-0.5f + (slots[i].Pitch - 60f) / 12f).Within(1e-5f));
        }

        [Test]
        public void AKeyboardOfTwoOctavesHasTwentyFiveKeysTheBlackOnesGhostsInAMajorScale()
        {
            LayoutDefinition d = Definition(ArrangementKind.Keyboard, count: 15);
            List<LayoutSlot> slots = Solve(d);
            Assert.That(slots.Count, Is.EqualTo(25));
            Assert.That(slots.Count(s => s.Ghost), Is.EqualTo(10));
            Assert.That(slots.Count(s => s.Class == 1), Is.EqualTo(10), "upper keys");
            Assert.That(slots.Where(s => s.Ghost).All(s => s.Class == 1), Is.True, "C major leaves out the black keys");
            Assert.That(slots.Select(s => s.Id), Is.EqualTo(Enumerable.Range(0, 25)), "a key's identifier is its index in the tuning");
            Assert.That(slots.Select(s => s.Pitch), Is.EqualTo(Enumerable.Range(60, 25).Select(n => (float)n)));
            Assert.That(slots.Where(s => s.Ghost).All(s => !s.WritesChannel), Is.True);
            float pitch = d.keyboard.keySize.x + d.keyboard.gap;
            List<LayoutSlot> lower = slots.Where(s => s.Class == 0).ToList();
            for (int i = 1; i < lower.Count; i++) Assert.That(lower[i].Position.x - lower[i - 1].Position.x, Is.EqualTo(pitch).Within(1e-5f));
            Assert.That(slots.Single(s => s.Id == 1).Position.x, Is.InRange(lower[0].Position.x, lower[1].Position.x), "C# between C and D");

            d.keyboard.ghosts = GhostMode.Omit;
            Assert.That(Solve(d).Count, Is.EqualTo(15));
            d.keyboard.ghosts = GhostMode.Ghosts;
            d.pitches.scale = "";
            Assert.That(Solve(d).Count(s => s.Ghost), Is.EqualTo(0), "no scale: every key plays");
        }

        [Test]
        public void AGridTakesAStepPerColumnAndAnotherPerRow()
        {
            LayoutDefinition d = Definition(ArrangementKind.Grid, scale: "", first: -3);
            d.grid.columns = 4;
            d.grid.rows = 3;
            d.grid.columnStep = 1;
            d.grid.rowStep = 5;
            List<LayoutSlot> slots = Solve(d);
            Assert.That(slots.Count, Is.EqualTo(12));
            for (int r = 0; r < 3; r++)
            for (int c = 0; c < 4; c++)
            {
                LayoutSlot s = slots.Single(x => x.Id == r * 4 + c);
                Assert.That(s.Step, Is.EqualTo(-3 + c + 5 * r));
                Assert.That(s.Pitch, Is.EqualTo(57f + c + 5 * r));
            }
            Assert.That(MinimumDistance(slots), Is.EqualTo(0.07f).Within(1e-5f));
            d.grid.hexagonal = true;
            Assert.That(MinimumDistance(Solve(d)), Is.EqualTo(0.07f).Within(1e-4f), "a hexagonal grid keeps neighbours a cell apart");
        }

        [Test]
        public void ARingPutsTheRootAtItsCentreAndTheRestAroundAtItsRadius()
        {
            LayoutDefinition d = Definition(ArrangementKind.Ring, count: 7);
            List<LayoutSlot> slots = Solve(d);
            Assert.That(slots[0].Position, Is.EqualTo(Vector3.zero));
            Assert.That(slots.Skip(1).All(s => Mathf.Abs(s.Position.magnitude - d.ring.radius) < 1e-5f), Is.True);
            Assert.That(slots[1].Position.z, Is.LessThan(0f), "the first place is towards the player");
        }

        [Test]
        public void ASpiralTurnsOncePerPeriod()
        {
            LayoutDefinition d = Definition(ArrangementKind.Spiral, count: 15);
            d.spiral.risePerPeriod = 0.1f;
            List<LayoutSlot> slots = Solve(d);
            LayoutSlot root = slots[0], octave = slots[7], two = slots[14];
            Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z).normalized;
            Assert.That(Vector3.Angle(Flat(root.Position), Flat(octave.Position)), Is.LessThan(0.1f), "an octave is a whole turn");
            Assert.That(octave.Position.y - root.Position.y, Is.EqualTo(0.1f).Within(1e-5f));
            Assert.That(new Vector2(two.Position.x, two.Position.z).magnitude - new Vector2(octave.Position.x, octave.Position.z).magnitude,
                Is.EqualTo(d.spiral.growthPerPeriod).Within(1e-5f));
        }

        [Test]
        public void ADomeSpreadsItsPlacesOnTheCapAtItsRadiusFacingIn()
        {
            LayoutDefinition d = Definition(ArrangementKind.Dome, scale: "", count: 48);
            List<LayoutSlot> slots = Solve(d);
            Assert.That(slots.Count, Is.EqualTo(48));
            Vector3 axis = d.dome.axis.normalized;
            foreach (LayoutSlot s in slots)
            {
                Assert.That(s.Position.magnitude, Is.EqualTo(d.dome.radius).Within(1e-4f));
                Assert.That(Vector3.Angle(axis, s.Position), Is.LessThanOrEqualTo(d.dome.capAngle * 0.5f + 0.01f));
                Assert.That(Vector3.Dot(s.Rotation * Vector3.up, s.Position), Is.LessThan(0f), "facing in");
            }
            Assert.That(MinimumDistance(slots), Is.GreaterThan(0.1f));
        }

        [TestCase(ArrangementKind.Line)]
        [TestCase(ArrangementKind.Keyboard)]
        [TestCase(ArrangementKind.Ring)]
        [TestCase(ArrangementKind.Spiral)]
        [TestCase(ArrangementKind.Dome)]
        [TestCase(ArrangementKind.Curve)]
        [TestCase(ArrangementKind.TwoCurves)]
        public void AWiderRangeKeepsTheIdentifiersAndPitchesOfTheSlotsItHad(ArrangementKind kind)
        {
            LayoutDefinition d = Definition(kind, count: 8);
            Dictionary<int, float> before = Solve(d).ToDictionary(s => s.Id, s => s.Pitch);
            d.pitches.firstStep = -3;
            d.pitches.stepCount = 16;
            Dictionary<int, float> after = Solve(d).ToDictionary(s => s.Id, s => s.Pitch);
            foreach (KeyValuePair<int, float> kv in before)
            {
                Assert.That(after.ContainsKey(kv.Key), Is.True, $"slot {kv.Key} is gone");
                Assert.That(after[kv.Key], Is.EqualTo(kv.Value), $"slot {kv.Key}");
            }
        }

        [TestCase(ArrangementKind.Line, 128)]
        [TestCase(ArrangementKind.Ring, 128)]
        [TestCase(ArrangementKind.Spiral, 128)]
        [TestCase(ArrangementKind.Dome, 128)]
        [TestCase(ArrangementKind.Keyboard, 88)]
        public void NoTwoSlotsShareAPlace(ArrangementKind kind, int count)
        {
            LayoutDefinition d = Definition(kind, scale: "", count: count);
            d.line.end = new Vector3(3f, 0f, 0f);
            d.ring.radius = 1f;
            List<LayoutSlot> slots = Solve(d);
            Assert.That(slots.Count, Is.EqualTo(count));
            Assert.That(MinimumDistance(slots), Is.GreaterThan(0.005f));
        }

        [Test]
        public void EveryOrderIsAPermutationOfTheSteps()
        {
            List<int> steps = Enumerable.Range(0, 12).ToList(), ordered = new();
            List<string> problems = new();
            Arrangements.Order(new OrderSettings { mode = OrderMode.Alternating }, steps, ordered, problems);
            Assert.That(ordered.OrderBy(x => x), Is.EqualTo(steps));
            Assert.That(ordered[5], Is.EqualTo(0), "the lowest in the middle");
            Assert.That(ordered[6], Is.EqualTo(1));
            Assert.That(ordered[4], Is.EqualTo(2));

            Arrangements.Order(new OrderSettings { mode = OrderMode.Generator, generator = 7 }, steps, ordered, problems);
            Assert.That(ordered, Is.EqualTo(new[] { 0, 7, 2, 9, 4, 11, 6, 1, 8, 3, 10, 5 }), "the circle of fifths");
            Assert.That(problems, Is.Empty);

            Arrangements.Order(new OrderSettings { mode = OrderMode.Generator, generator = 4 }, steps, ordered, problems);
            Assert.That(ordered.OrderBy(x => x), Is.EqualTo(steps));
            Assert.That(problems.Single(), Does.Contain("reaches 3 of 12"));

            problems.Clear();
            Arrangements.Order(new OrderSettings { mode = OrderMode.Manual, manual = new List<int> { 3, 3, 20, 1 } }, steps, ordered, problems);
            Assert.That(ordered.Take(2), Is.EqualTo(new[] { 3, 1 }));
            Assert.That(ordered.OrderBy(x => x), Is.EqualTo(steps));
            Assert.That(problems.Count, Is.EqualTo(3));
        }

        [Test]
        public void AStringHalvesItsLengthAnOctaveUpAndABarByTheSquareRoot()
        {
            SizeByPitch s = new() { mode = SizeMode.String, lengthAtLowest = 0.8f, least = 0.01f, greatest = 2f };
            Assert.That(Arrangements.LengthOf(s, 60, 60, 84), Is.EqualTo(0.8f).Within(1e-6f));
            Assert.That(Arrangements.LengthOf(s, 72, 60, 84), Is.EqualTo(0.4f).Within(1e-6f));
            Assert.That(Arrangements.LengthOf(s, 84, 60, 84), Is.EqualTo(0.2f).Within(1e-6f));
            s.mode = SizeMode.Bar;
            Assert.That(Arrangements.LengthOf(s, 72, 60, 84), Is.EqualTo(0.8f / Mathf.Sqrt(2f)).Within(1e-6f));
            s.least = 0.7f;
            Assert.That(Arrangements.LengthOf(s, 84, 60, 84), Is.EqualTo(0.7f), "held to the least");
            s.mode = SizeMode.None;
            Assert.That(float.IsNaN(Arrangements.LengthOf(s, 72, 60, 84)), Is.True);

            LayoutDefinition d = Definition(ArrangementKind.Line, count: 15);
            d.sizeByPitch = new SizeByPitch { mode = SizeMode.String, lengthAtLowest = 0.6f, least = 0.05f, greatest = 2f, axis = LayoutAxis.Y };
            List<LayoutSlot> slots = Solve(d);
            Assert.That(slots[7].Size.y, Is.EqualTo(0.3f).Within(1e-5f));
        }

        [Test]
        public void TheSolverFallsBackAndSaysWhy()
        {
            List<string> problems = new();
            LayoutDefinition d = Definition(ArrangementKind.Line, scale: "maqam-rast");
            List<LayoutSlot> slots = Solve(d, problems);
            Assert.That(problems.Single(), Does.Contain("the scale's own tuning"));
            Assert.That(slots[1].Pitch, Is.EqualTo(62f).Within(1e-4f), "rast's second degree is 4 of 24");
            Assert.That(slots[2].Pitch, Is.EqualTo(63.5f).Within(1e-4f), "and its third a quarter tone below E");

            problems.Clear();
            d.pitches.tuning = "nothing";
            d.pitches.scale = "";
            Solve(d, problems);
            Assert.That(problems.Single(), Does.Contain("12 equal steps is used"));

            problems.Clear();
            d.pitches.tuning = "12-edo";
            d.pitches.root = new TypedPitch("Banana", 60f);
            Solve(d, problems);
            Assert.That(problems.Single(), Does.StartWith("The root:"));

            problems.Clear();
            d.pitches.root = new TypedPitch("D4", 62f);
            d.pitches.rangeMode = RangeMode.Pitches;
            d.pitches.lowest = new TypedPitch("D4", 62f);
            d.pitches.highest = new TypedPitch("D5", 74f);
            Assert.That(Solve(d, problems).Count, Is.EqualTo(13));
            Assert.That(problems, Is.Empty);
        }

        [Test]
        public void ARagaOnTheShrutiAndOnTwelveStepsGivesTheSameDegreesNearlyInTune()
        {
            LayoutDefinition on22 = Definition(ArrangementKind.Line, "raga-yaman-22");
            on22.pitches.tuning = "shruti-22";
            LayoutDefinition on12 = Definition(ArrangementKind.Line, "raga-yaman");
            List<LayoutSlot> a = Solve(on22), b = Solve(on12);
            Assert.That(a.Count, Is.EqualTo(b.Count));
            for (int i = 0; i < a.Count; i++)
                Assert.That(Mathf.Abs(a[i].Pitch - b[i].Pitch), Is.LessThan(0.25f), $"degree {i}: {a[i].Pitch} and {b[i].Pitch}");
        }

        [Test]
        public void TheControlPointsMoveTheParametersTheyStandFor()
        {
            LayoutDefinition d = Definition(ArrangementKind.Line);
            List<ControlPoint> points = new();
            Arrangements.ControlPoints(d, points);
            Assert.That(points.Select(p => p.Id), Is.SupersetOf(new[] { "line.start", "line.end", "line.bend" }));
            Assert.That(Arrangements.ApplyControlPoint(d, "line.end", new Vector3(1f, 0f, 0f)), Is.True);
            Assert.That(d.line.end, Is.EqualTo(new Vector3(1f, 0f, 0f)));
            Assert.That(Arrangements.ApplyControlPoint(d, "nothing", Vector3.one), Is.False);

            d.arrangement = ArrangementKind.Ring;
            Arrangements.ControlPoints(d, points);
            Assert.That(Arrangements.ApplyControlPoint(d, "ring.radius", new Vector3(0.4f, 0f, 0f)), Is.True);
            Assert.That(d.ring.radius, Is.EqualTo(0.4f).Within(1e-5f));

            d.arrangement = ArrangementKind.Dome;
            Assert.That(Arrangements.ApplyControlPoint(d, "dome.radius", d.dome.axis.normalized * 1.2f), Is.True);
            Assert.That(d.dome.radius, Is.EqualTo(1.2f).Within(1e-4f));
        }

        [Test]
        public void ADefinitionGoesThroughJsonUnchanged()
        {
            LayoutDefinition d = Definition(ArrangementKind.Keyboard, "raga-bhairav");
            d.overrides.Add(new SlotOverride { id = 3, parts = OverrideParts.Pitch | OverrideParts.Pose, position = Vector3.one, pitch = new TypedPitch("3/2", 67.02f) });
            d.free.slots.Add(new FreeSlot { id = 4, name = "Bell", pitch = new TypedPitch("Ride", 51f) });
            LayoutDefinition back = LayoutDefinition.FromJson(d.ToJson());
            Assert.That(PitchedLayout.Hash(back), Is.EqualTo(PitchedLayout.Hash(d)));
            Assert.That(back.ToJson(), Is.EqualTo(d.ToJson()));
            Assert.That(back.overrides[0].pitch.text, Is.EqualTo("3/2"));
            back.pitches.root.text = "D4";
            Assert.That(PitchedLayout.Hash(back), Is.Not.EqualTo(PitchedLayout.Hash(d)));
        }
    }
}
