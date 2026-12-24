using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Instrument.Layout.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Instrument.Layout.Tests
{
    /// <summary>The arrangements on curves (Phase 3 §5.5, §5.6): places, directions and ups along one, and what reaches between two.</summary>
    [NoAutoStaticsCleanup]
    public sealed class CurveTests
    {
        private static CurveShape C(float x0, float y0, float z0, float hx0, float hy0, float hz0, float x1, float y1, float z1, float hx1, float hy1, float hz1) =>
            new(new Vector3(x0, y0, z0), new Vector3(hx0, hy0, hz0), new Vector3(x1, y1, z1), new Vector3(hx1, hy1, hz1));

        /// <summary>Curves of every sort, the awkward ones among them.</summary>
        private static readonly Dictionary<string, CurveShape> Shapes = new()
        {
            ["straight"] = C(-0.5f, 0, 0, 0.1f, 0, 0, 0.5f, 0, 0, -0.6f, 0, 0),
            ["S"] = C(-0.5f, 0, 0, 0.4f, 0, 0.5f, 0.5f, 0, 0, -0.4f, 0, -0.5f),
            ["climbs"] = C(-0.5f, 0, 0, 0.5f, 0, 0, 0.5f, 0.8f, 0.2f, 0, -0.5f, 0),
            ["arch"] = C(-0.3f, 0, 0, 0, 0.6f, 0, 0.3f, 0, 0, 0, 0.6f, 0),
            ["bends back"] = C(0, 0, 0, 0.8f, 0, 0, 0, 0.3f, 0, 0.8f, 0, 0),
            ["loop"] = C(-0.2f, 0, 0, 0.9f, 0.6f, 0, 0.2f, 0, 0.1f, -0.9f, 0.6f, 0),
            ["corkscrew"] = C(-0.4f, 0, 0, 0.2f, 0.7f, 0.5f, 0.4f, 0.1f, 0.3f, -0.3f, 0.2f, -0.9f),
            ["upright"] = C(0, 0, 0, 0, 0.2f, 0, 0, 1, 0, 0, -0.2f, 0),
            ["no start handle"] = C(-0.5f, 0, 0, 0, 0, 0, 0.5f, 0.2f, 0, -0.2f, 0, 0.3f),
            ["no handles"] = C(-0.5f, 0, 0, 0, 0, 0, 0.5f, 0, 0.3f, 0, 0, 0),
            ["cusp"] = C(0, 0, 0, 0.5f, 0, 0.5f, 0.5f, 0, 0, -0.5f, 0, 0.5f),
            ["there and back"] = C(0, 0, 0, 0.9f, 0, 0, 0.2f, 0, 0, 0.6f, 0, 0),
            ["closed"] = C(0, 0, 0, 0.5f, 0, 0.5f, 0, 0, 0, -0.5f, 0, 0.5f),
            ["a point"] = C(0.1f, 0.2f, 0.3f, 0, 0, 0, 0.1f, 0.2f, 0.3f, 0, 0, 0),
        };

        private static IEnumerable<string> Names => Shapes.Keys;

        private static void Copy(CurveShape from, CurveShape to) => JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(from), to);

        private static LayoutDefinition On(string shape, int count = 9)
        {
            LayoutDefinition d = ArrangementTests.Definition(ArrangementKind.Curve, "", 0, count);
            Copy(Shapes[shape], d.curve);
            return d;
        }

        private static LayoutDefinition Between(CurveShape a, CurveShape b, int count = 9)
        {
            LayoutDefinition d = ArrangementTests.Definition(ArrangementKind.TwoCurves, "", 0, count);
            Copy(a, d.twoCurves.a);
            Copy(b, d.twoCurves.b);
            return d;
        }

        private static void AssertValid(IEnumerable<LayoutSlot> slots, string of)
        {
            foreach (LayoutSlot s in slots)
            {
                foreach (float f in new[] { s.Position.x, s.Position.y, s.Position.z, s.Rotation.x, s.Rotation.y, s.Rotation.z, s.Rotation.w, s.Size.x, s.Size.y, s.Size.z })
                    Assert.That(float.IsNaN(f) || float.IsInfinity(f), Is.False, $"{of}, slot {s.Id}: {s.Position} {s.Rotation} {s.Size}");
                Quaternion q = s.Rotation;
                Assert.That(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w, Is.EqualTo(1f).Within(1e-4f), $"{of}, slot {s.Id}");
                Assert.That(Mathf.Min(s.Size.x, Mathf.Min(s.Size.y, s.Size.z)), Is.GreaterThan(0f), $"{of}, slot {s.Id}");
            }
        }

        // ------------------------------------------------------------------ one curve

        [Test]
        public void AStraightCurveGivesTheLinesPlaces([Values] LineSpacing spacing, [Values] CurveTurn turn, [Values(0f, 0.3f)] float climb)
        {
            LayoutDefinition line = ArrangementTests.Definition(ArrangementKind.Line);
            line.line.start = new Vector3(-0.4f, 0f, 0.1f);
            line.line.end = new Vector3(0.5f, climb, -0.2f);
            line.line.spacing = spacing;
            LayoutDefinition curve = ArrangementTests.Definition(ArrangementKind.Curve);
            Vector3 chord = line.line.end - line.line.start;
            // Handles of unequal length: the curve's own parameter does not run evenly.
            Copy(new CurveShape(line.line.start, chord * 0.1f, line.line.end, chord * -0.7f), curve.curve);
            curve.curve.spacing = spacing;
            curve.curve.turn = turn;
            List<LayoutSlot> a = ArrangementTests.Solve(line), b = ArrangementTests.Solve(curve);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.That((a[i].Position - b[i].Position).magnitude, Is.LessThan(1e-4f), $"{i}");
                if (turn == CurveTurn.Level || climb == 0f) Assert.That(Quaternion.Angle(a[i].Rotation, b[i].Rotation), Is.LessThan(0.1f), $"{i}");
                else Assert.That(Vector3.Angle(b[i].Rotation * Vector3.right, chord), Is.LessThan(0.1f), $"{i}: it climbs with the curve");
            }
        }

        [Test]
        public void NeighboursAreEquallyFarApartAlongTheCurve([ValueSource(nameof(Names))] string shape)
        {
            CurveShape c = Shapes[shape];
            List<LayoutSlot> slots = ArrangementTests.Solve(On(shape));
            Assert.That((slots[0].Position - c.start).magnitude, Is.LessThan(1e-6f));
            Assert.That((slots[8].Position - c.end).magnitude, Is.LessThan(1e-6f));
            // The length up to each object, by a walk of its own in short straight steps.
            const int steps = 40000;
            Vector3 At(float u) => (1 - u) * (1 - u) * (1 - u) * c.start + 3 * (1 - u) * (1 - u) * u * (c.start + c.startHandle) + 3 * (1 - u) * u * u * (c.end + c.endHandle) + u * u * u * c.end;
            double length = 0;
            Vector3 last = c.start;
            Vector3[] walked = new Vector3[steps + 1];
            double[] along = new double[steps + 1];
            walked[0] = last;
            for (int i = 1; i <= steps; i++)
            {
                walked[i] = At(i / (float)steps);
                length += (walked[i] - last).magnitude;
                along[i] = length;
                last = walked[i];
            }
            for (int s = 1, i = 0; s < 8; s++)
            {
                while (along[i] < length * s / 8 && i < steps) i++;
                Assert.That((slots[s].Position - walked[i]).magnitude, Is.LessThan(2e-4 + length * 2e-4), $"{shape}, {s} of 8");
            }
        }

        [Test]
        public void NoCurveGivesAnInvalidPose([ValueSource(nameof(Names))] string shape, [Values] CurveTurn turn, [Values(1, 2, 33)] int count)
        {
            LayoutDefinition d = On(shape, count);
            d.curve.turn = turn;
            List<string> problems = new();
            List<LayoutSlot> slots = ArrangementTests.Solve(d, problems);
            AssertValid(slots, shape);
            Assert.That(slots.Count, Is.EqualTo(count));
            if (shape == "a point") Assert.That(problems, Has.Some.Contains("no length"));
            else Assert.That(problems, Is.Empty);
        }

        [Test]
        public void UpNeverFlipsBetweenNeighbours([ValueSource(nameof(Names))] string shape, [Values] CurveTurn turn)
        {
            LayoutDefinition d = On(shape, 65);
            d.curve.turn = turn;
            List<LayoutSlot> slots = ArrangementTests.Solve(d);
            float most = 0f, upright = 0f;
            for (int i = 1; i < slots.Count; i++) most = Mathf.Max(most, Vector3.Angle(slots[i].Rotation * Vector3.up, slots[i - 1].Rotation * Vector3.up));
            foreach (LayoutSlot s in slots) upright += (s.Rotation * Vector3.up).y / slots.Count;
            TestContext.WriteLine($"{shape}: up turns {most:0.0}° at most between neighbours, and is {upright:0.00} upright");
            Assert.That(most, Is.LessThan(35f));
            Assert.That(upright, Is.GreaterThan(-0.01f), "right way up, over the whole curve");
            if (turn == CurveTurn.Level) Assert.That(slots.All(s => Vector3.Angle(s.Rotation * Vector3.up, Vector3.up) < 0.05f), Is.True, "level");
        }

        [Test]
        public void ObjectsFollowTheDirectionAndRollAboutIt()
        {
            foreach (string shape in new[] { "S", "climbs", "arch", "corkscrew" })
            {
                LayoutDefinition d = On(shape, 33);
                CurvePath path = new(d.curve);
                List<LayoutSlot> plain = ArrangementTests.Solve(d);
                d.curve.roll = 30f;
                List<LayoutSlot> rolled = ArrangementTests.Solve(d);
                for (int i = 0; i < plain.Count; i++)
                {
                    Vector3 step = path.At(i / 32f + 0.002f) - path.At(i / 32f - 0.002f);
                    Assert.That(Vector3.Angle(plain[i].Rotation * Vector3.right, step), Is.LessThan(2f), $"{shape} {i}");
                    Assert.That(Vector3.Angle(plain[i].Rotation * Vector3.right, rolled[i].Rotation * Vector3.right), Is.LessThan(0.1f), $"{shape} {i}");
                    Assert.That(Vector3.Angle(plain[i].Rotation * Vector3.up, rolled[i].Rotation * Vector3.up), Is.EqualTo(30f).Within(0.1f), $"{shape} {i}");
                }
            }
            // On the table: up stays up, whatever the bends.
            Assert.That(ArrangementTests.Solve(On("S", 33)).All(s => Vector3.Angle(s.Rotation * Vector3.up, Vector3.up) < 0.05f), Is.True);
        }

        [Test]
        public void OrderAndSizeByPitchApplyAlongACurve()
        {
            LayoutDefinition d = On("S", 8);
            d.order.mode = OrderMode.Alternating;
            d.sizeByPitch.mode = SizeMode.Bar;
            List<LayoutSlot> slots = ArrangementTests.Solve(d);
            LayoutDefinition line = ArrangementTests.Definition(ArrangementKind.Line, "", 0, 8);
            line.order.mode = OrderMode.Alternating;
            line.sizeByPitch.mode = SizeMode.Bar;
            List<LayoutSlot> expected = ArrangementTests.Solve(line);
            Assert.That(slots.Select(s => (s.Id, s.Size, s.Place)), Is.EqualTo(expected.Select(s => (s.Id, s.Size, s.Place))));
        }

        // ------------------------------------------------------------------ two curves

        private static readonly CurveShape Low = C(-0.5f, 0, 0, 0.3f, 0, 0, 0.5f, 0, 0, -0.3f, 0, 0);

        /// <summary>Pairs of curves: how far apart, in what plane and how alike they are.</summary>
        private static readonly Dictionary<string, (CurveShape a, CurveShape b)> Pairs = new()
        {
            ["bars"] = (C(-0.4f, 0, -0.15f, 0.2f, 0, 0.1f, 0.4f, 0, -0.15f, -0.2f, 0, 0.1f), C(-0.5f, 0, 0.2f, 0.2f, 0, 0.2f, 0.4f, 0, 0.1f, -0.2f, 0, 0)),
            ["bars, right to left"] = (C(0.4f, 0, -0.15f, -0.2f, 0, 0, -0.4f, 0, -0.15f, 0.2f, 0, 0), C(0.4f, 0, 0.2f, -0.2f, 0, 0, -0.4f, 0, 0.2f, 0.2f, 0, 0)),
            ["bars, from far to near"] = (C(-0.4f, 0, 0.2f, 0.2f, 0, 0, 0.4f, 0, 0.2f, -0.2f, 0, 0), C(-0.4f, 0, -0.2f, 0.2f, 0, 0, 0.4f, 0, -0.2f, -0.2f, 0, 0)),
            ["harp"] = (Low, C(-0.5f, 0.6f, 0, 0.2f, 0.2f, 0, 0.5f, 0.2f, 0.1f, -0.3f, 0, 0)),
            ["fan"] = (C(-0.03f, 0, 0, 0.02f, 0, 0, 0.03f, 0, 0, -0.02f, 0, 0), C(-0.5f, 0, 0.3f, 0.3f, 0, 0.3f, 0.5f, 0, 0.3f, -0.3f, 0, 0.3f)),
            ["from a point"] = (Shapes["a point"], C(-0.5f, 0, 0.9f, 0.3f, 0, 0.3f, 0.5f, 0, 0.9f, -0.3f, 0, 0.3f)),
            ["twisted"] = (Low, C(0, 0.5f, -0.5f, 0, 0, 0.3f, 0, 0.5f, 0.5f, 0, 0, -0.3f)),
            ["around"] = (C(-0.3f, 0, 0, 0, 0, 0.8f, 0.3f, 0, 0, 0, 0, 0.8f), C(-0.3f, 0.5f, 0, 0, 0, 0.8f, 0.3f, 0.5f, 0, 0, 0, 0.8f)),
        };

        private static IEnumerable<string> PairNames => Pairs.Keys;

        private static Vector3 AxisOf(LayoutAxis axis) => axis == LayoutAxis.X ? Vector3.right : axis == LayoutAxis.Y ? Vector3.up : Vector3.forward;

        [Test]
        public void TheEndFacesAreOnTheCurves([ValueSource(nameof(PairNames))] string pair, [Values] LayoutAxis longAxis, [Values] LineSpacing spacing)
        {
            (CurveShape a, CurveShape b) = Pairs[pair];
            LayoutDefinition d = Between(a, b, 13);
            d.twoCurves.longAxis = longAxis;
            d.twoCurves.spacing = spacing;
            d.twoCurves.roll = 20f;
            List<string> problems = new();
            List<LayoutSlot> slots = ArrangementTests.Solve(d, problems);
            Assert.That(problems, Is.Empty);
            AssertValid(slots, pair);
            CurvePath onA = new(a), onB = new(b);
            Vector3 size = d.templates[0].size;
            foreach (LayoutSlot s in slots)
            {
                Vector3 half = s.Rotation * AxisOf(longAxis) * (s.Size[(int)longAxis] * 0.5f);
                Assert.That((s.Position - half - onA.At(s.Place)).magnitude, Is.LessThan(1e-4f), $"{pair} {s.Id}: on curve a");
                Assert.That((s.Position + half - onB.At(s.Place)).magnitude, Is.LessThan(1e-4f), $"{pair} {s.Id}: on curve b");
                for (int i = 0; i < 3; i++)
                    if (i != (int)longAxis) Assert.That(s.Size[i], Is.EqualTo(size[i]), "only the length is the curves'");
            }
            d.twoCurves.marginA = 0.02f;
            d.twoCurves.marginB = -0.01f;
            foreach (LayoutSlot s in ArrangementTests.Solve(d))
            {
                Vector3 span = (onB.At(s.Place) - onA.At(s.Place)).normalized, half = s.Rotation * AxisOf(longAxis) * (s.Size[(int)longAxis] * 0.5f);
                Assert.That((s.Position - half - onA.At(s.Place) - span * 0.02f).magnitude, Is.LessThan(1e-4f), $"{pair} {s.Id}: back from curve a");
                Assert.That((s.Position + half - onB.At(s.Place) - span * 0.01f).magnitude, Is.LessThan(1e-4f), $"{pair} {s.Id}: past curve b");
            }
        }

        [Test]
        public void NeighboursBetweenCurvesNeverFaceOppositeWays([ValueSource(nameof(PairNames))] string pair, [Values] LayoutAxis longAxis)
        {
            LayoutDefinition d = Between(Pairs[pair].a, Pairs[pair].b, 33);
            d.twoCurves.longAxis = longAxis;
            List<LayoutSlot> slots = ArrangementTests.Solve(d);
            Vector3 side = longAxis == LayoutAxis.Y ? Vector3.forward : Vector3.up;
            for (int i = 1; i < slots.Count; i++)
                Assert.That(Vector3.Angle(slots[i].Rotation * side, slots[i - 1].Rotation * side), Is.LessThan(30f), $"{pair}, {i}");
            if (pair.StartsWith("bars") || pair is "fan")
                if (longAxis != LayoutAxis.Y) Assert.That(slots.All(s => Vector3.Angle(s.Rotation * Vector3.up, Vector3.up) < 0.1f), Is.True, "lying flat: up is up");
            if (pair == "harp" && longAxis == LayoutAxis.Y)
                Assert.That(slots.All(s => (s.Rotation * Vector3.forward).z > 0.85f && (s.Rotation * Vector3.right).x > 0.8f), Is.True, "standing: z away from the player, x along the curves");
        }

        [Test]
        public void ManyAwkwardPairsGiveNoInvalidPose()
        {
            foreach (string a in Names)
            foreach (string b in Names)
            foreach (LayoutAxis axis in new[] { LayoutAxis.X, LayoutAxis.Y, LayoutAxis.Z })
            foreach (SpanWidth width in new[] { SpanWidth.Template, SpanWidth.Fill })
            foreach (int count in new[] { 1, 6 })
            {
                LayoutDefinition d = Between(Shapes[a], Shapes[b], count);
                d.twoCurves.longAxis = axis;
                d.twoCurves.width = width;
                List<LayoutSlot> slots = ArrangementTests.Solve(d);
                Assert.That(slots.Count, Is.EqualTo(count));
                AssertValid(slots, $"{a} to {b}, {axis}, {width}");
            }
        }

        [Test]
        public void FillTakesTheRoomAtTheNarrowEnd()
        {
            // Side by side on level curves: the widths and gaps add up to the room.
            LayoutDefinition d = Between(C(0, 0, 0, 0.2f, 0, 0, 0.8f, 0, 0, -0.2f, 0, 0), C(0, 0, 0.3f, 0.2f, 0, 0, 0.8f, 0, 0.3f, -0.2f, 0, 0));
            d.twoCurves.width = SpanWidth.Fill;
            Assert.That(ArrangementTests.Solve(d).Select(s => s.Size.x), Is.All.EqualTo(0.09f).Within(1e-4f), "eight rooms of 0.1, less a tenth");
            d.twoCurves.fillGap = 0f;
            Assert.That(ArrangementTests.Solve(d).Select(s => s.Size.x), Is.All.EqualTo(0.1f).Within(1e-4f));
            // One curve shorter: its end decides, and nothing overlaps.
            foreach (string pair in new[] { "bars", "fan", "harp" })
            {
                d = Between(Pairs[pair].a, Pairs[pair].b);
                if (pair == "harp") d.twoCurves.longAxis = LayoutAxis.Y;
                d.templates[0].size = new Vector3(0.2f, 0.02f, 0.02f);
                Assert.That(FaceFighting.CountOverlaps(d, ArrangementTests.Solve(d)), Is.GreaterThan(4), $"{pair}: with the template's width");
                d.twoCurves.width = SpanWidth.Fill;
                List<LayoutSlot> slots = ArrangementTests.Solve(d);
                Assert.That(FaceFighting.CountOverlaps(d, slots), Is.Zero, $"{pair}: filled");
                TestContext.WriteLine($"{pair}: {string.Join(" ", slots.Select(s => $"{s.Size.x * 1000f:0.0}"))} mm");
            }
            // The width has a handle, which writes the gap.
            LayoutSlot pressed = ArrangementTests.Solve(d)[4];
            Vector3 face = pressed.Position + pressed.Rotation * Vector3.right * (pressed.Size.x * 0.4f);
            Assert.That(ElementSizes.Apply(d, pressed, 0, 1, face, false, out string limit), Is.True);
            Assert.That(limit, Is.Null);
            Assert.That(ArrangementTests.Solve(d)[4].Size.x, Is.EqualTo(pressed.Size.x * 0.8f).Within(1e-5f));
            ElementSizes.Apply(d, pressed, 0, 1, pressed.Position + pressed.Rotation * Vector3.right, false, out limit);
            Assert.That((d.twoCurves.fillGap, limit), Is.EqualTo((0f, "no gap is left")));
            // Nothing to fill at the point of a fan.
            d = Between(Pairs["from a point"].a, Pairs["from a point"].b);
            d.twoCurves.width = SpanWidth.Fill;
            List<string> problems = new();
            Assert.That(ArrangementTests.Solve(d, problems).Select(s => s.Size.x), Is.All.EqualTo(ElementSizes.Least));
            Assert.That(problems, Has.Some.Contains("Fill finds no room at the narrow end of 9 slots from 0 to 8"));
        }

        [Test]
        public void WhatTwoCurvesCannotDoIsAProblemThatSaysWhere()
        {
            LayoutDefinition d = Between(Pairs["bars"].a, Pairs["bars"].b);
            d.sizeByPitch.mode = SizeMode.Bar;
            d.sizeByPitch.axis = LayoutAxis.Z;
            List<string> problems = new();
            float[] lengths = ArrangementTests.Solve(d, problems).Select(s => s.Size.z).ToArray();
            Assert.That(problems.Single(), Does.Contain("Size By Pitch is on Z"));
            d.sizeByPitch.axis = LayoutAxis.X;
            problems.Clear();
            List<LayoutSlot> slots = ArrangementTests.Solve(d, problems);
            Assert.That(problems, Is.Empty);
            Assert.That(slots.Select(s => s.Size.z), Is.EqualTo(lengths), "the curves' all the same");
            Assert.That(slots.Select(s => s.Size.x), Is.Ordered.Descending, "on another axis it applies");
            Assert.That(slots[0].Size.x, Is.GreaterThan(slots[8].Size.x));
            d.twoCurves.width = SpanWidth.Fill;
            ArrangementTests.Solve(d, problems);
            Assert.That(problems.Single(), Does.Contain("Fill is set aside"));

            // Curves that meet.
            problems.Clear();
            d = Between(Low, C(-0.5f, 0, 0, 0.3f, 0, 0, 0.5f, 0, 0.4f, -0.3f, 0, 0));
            slots = ArrangementTests.Solve(d, problems);
            Assert.That(problems.Single(), Does.Contain("slot 0").And.Contains("5 mm"));
            Assert.That(slots[0].Size.z, Is.EqualTo(0.005f));
            AssertValid(slots, "curves that meet");
        }

        [Test]
        public void CurvesInOppositeDirectionsAreFoundAndReversed([ValueSource(nameof(PairNames))] string pair)
        {
            LayoutDefinition d = Between(Pairs[pair].a, Pairs[pair].b);
            Assert.That(Arrangements.Opposed(d.twoCurves), Is.False, pair);
            List<Vector3> places = ArrangementTests.Solve(d).Select(s => s.Position).ToList();
            if (pair is "from a point" or "twisted") return;
            d.twoCurves.b.Reverse();
            List<string> problems = new();
            ArrangementTests.Solve(d, problems);
            Assert.That(problems, Has.Some.Contains("opposite directions"), pair);
            Assert.That(Arrangements.Opposed(d.twoCurves), Is.True, pair);
            d.twoCurves.b.Reverse();
            Assert.That(ArrangementTests.Solve(d).Select(s => s.Position), Is.EqualTo(places));
        }

        [Test]
        public void ASizeOfItsOwnKeepsTheLengthOfTheCurves()
        {
            LayoutDefinition d = Between(Pairs["bars"].a, Pairs["bars"].b);
            LayoutSlot slot = ArrangementTests.Solve(d)[3];
            ElementSizes.SetLength(d, slot, 0, 0.011f, true, out _);
            Arrangements.ApplyControlPoint(d, "twoCurves.b.middle", new Vector3(0f, 0f, 0.6f));
            LayoutSlot after = ArrangementTests.Solve(d)[3];
            Assert.That(after.Size.x, Is.EqualTo(0.011f).Within(1e-6f));
            Assert.That(after.Size.z, Is.GreaterThan(slot.Size.z + 0.2f), "the curves are further apart, and it still reaches both");
        }

        // ------------------------------------------------------------------ their points

        [Test]
        public void AnEndTakesItsHandleAlongAndTheMiddleTheWholeCurve()
        {
            LayoutDefinition d = Between(Pairs["harp"].a, Pairs["harp"].b);
            List<ControlPoint> points = new(), after = new();
            Arrangements.ControlPoints(d, points);
            Assert.That(points.Count, Is.EqualTo(10));
            Assert.That(points.Count(p => p.Group == 1), Is.EqualTo(5));
            Assert.That(points.Count(p => p.HasLine), Is.EqualTo(4), "a line from each handle to its end");
            foreach (ControlPoint p in points) Assert.That(Mathf.Abs(p.Axis.z), Is.GreaterThan(0.95f), "dragged in the upright plane of the strings");
            Vector3 by = new(0.05f, 0.07f, 0f);
            Vector3 Place(string id) => after.First(p => p.Id == id).Position;
            Vector3 Was(string id) => points.First(p => p.Id == id).Position;
            void Expect(string moved, params string[] along)
            {
                LayoutDefinition m = d.Clone();
                Arrangements.ApplyControlPoint(m, moved, Was(moved) + by);
                Arrangements.ControlPoints(m, after);
                foreach (string id in along) Assert.That((Place(id) - Was(id) - by).magnitude, Is.LessThan(1e-5f), $"{moved}: {id} goes with it");
                foreach (ControlPoint p in points)
                    if (!along.Contains(p.Id) && !p.Id.EndsWith("middle")) Assert.That((Place(p.Id) - p.Position).magnitude, Is.LessThan(1e-5f), $"{moved}: {p.Id} stays");
                Assert.That(Arrangements.DescribeControlPoint(m, moved), Is.Not.Empty);
            }
            Expect("twoCurves.a.start", "twoCurves.a.start", "twoCurves.a.startHandle");
            Expect("twoCurves.b.end", "twoCurves.b.end", "twoCurves.b.endHandle");
            Expect("twoCurves.b.endHandle", "twoCurves.b.endHandle");
            Expect("twoCurves.b.middle", "twoCurves.b.start", "twoCurves.b.end", "twoCurves.b.startHandle", "twoCurves.b.endHandle", "twoCurves.b.middle");
        }

        [Test]
        public void TheInspectorReversesCurveBInOneUndoStep()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            LayoutDefinition d = Between(Pairs["bars"].a, Pairs["bars"].b);
            d.twoCurves.b.Reverse();
            PitchedLayout layout = new GameObject("Layout").AddComponent<PitchedLayout>();
            layout.Configure(d, ArrangementTests.Library);
            layout.Rebuild(LayoutEditorHooks.Factory);
            EditorWindow window = ScriptableObject.CreateInstance<EditorWindow>();
            UnityEditor.Editor editor = UnityEditor.Editor.CreateEditor(layout);
            try
            {
                window.Show();
                window.rootVisualElement.Add(editor.CreateInspectorGUI());
                Button reverse = window.rootVisualElement.Q<Button>("reverse-curve-b");
                Assert.That(reverse.style.display.value, Is.EqualTo(DisplayStyle.Flex));
                Vector3 start = layout.Definition.twoCurves.b.start;
                Undo.IncrementCurrentGroup();
                using (NavigationSubmitEvent e = NavigationSubmitEvent.GetPooled())
                {
                    e.target = reverse;
                    reverse.SendEvent(e);
                }
                LayoutEditorHooks.Flush();
                Assert.That(layout.Definition.twoCurves.b.end, Is.EqualTo(start));
                Assert.That(layout.Problems, Is.Empty);
                Assert.That(layout.CountBehind(), Is.Zero);
                Assert.That(reverse.style.display.value, Is.EqualTo(DisplayStyle.None), "nothing left to repair");
                Undo.PerformUndo();
                LayoutEditorHooks.Flush();
                Assert.That(layout.Definition.twoCurves.b.start, Is.EqualTo(start));
            }
            finally
            {
                Object.DestroyImmediate(editor);
                window.Close();
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }
    }
}
