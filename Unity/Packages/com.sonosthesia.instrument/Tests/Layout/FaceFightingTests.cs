using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Instrument.Layout.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout.Tests
{
    /// <summary>
    /// No two objects show faces in one plane (Phase 3 M5, its plan §5.4). Judged by a checker
    /// written apart from the pass: it lays points over each face and looks for those that lie on
    /// a face of another object, a hundredth of a millimetre away or less, facing the same way.
    /// </summary>
    public sealed class FaceFightingTests
    {
        private const float Touching = 0.00001f;

        private static List<LayoutSlot> Solve(LayoutDefinition d, List<string> problems = null)
        {
            List<LayoutSlot> slots = new();
            LayoutSolver.Solve(d, ArrangementTests.Library, slots, problems);
            return slots;
        }

        /// <summary>The pairs whose faces lie on each other over at least a quarter of what they share.</summary>
        private static List<(int, int)> Fighting(List<LayoutSlot> slots, bool asMade)
        {
            const int n = 32;
            List<(int, int)> found = new();
            for (int i = 0; i < slots.Count; i++)
            for (int j = 0; j < slots.Count; j++)
            {
                if (i == j) continue;
                LayoutSlot a = slots[i], b = slots[j];
                if (found.Contains((Mathf.Min(a.Id, b.Id), Mathf.Max(a.Id, b.Id)))) continue;
                Vector3 sizeA = asMade ? a.MadeSize : a.Size, sizeB = asMade ? b.MadeSize : b.Size;
                if ((a.Position - b.Position).magnitude > (sizeA.magnitude + sizeB.magnitude) * 0.5f) continue;
                Quaternion toB = Quaternion.Inverse(b.Rotation);
                for (int f = 0; f < 6; f++)
                {
                    int axis = f / 2, u = (axis + 1) % 3, v = (axis + 2) % 3;
                    Vector3 normal = Vector3.zero;
                    normal[axis] = f % 2 == 0 ? 1f : -1f;
                    Vector3 facing = toB * (a.Rotation * normal);
                    int g = Mathf.Abs(facing.x) > 0.99f ? 0 : Mathf.Abs(facing.y) > 0.99f ? 1 : Mathf.Abs(facing.z) > 0.99f ? 2 : -1;
                    if (g < 0) continue;
                    int shared = 0, on = 0;
                    for (int p = 0; p < n; p++)
                    for (int q = 0; q < n; q++)
                    {
                        Vector3 at = normal * (sizeA[axis] * 0.5f);
                        at[u] = ((p + 0.5f) / n - 0.5f) * sizeA[u];
                        at[v] = ((q + 0.5f) / n - 0.5f) * sizeA[v];
                        Vector3 inB = toB * (a.Position + a.Rotation * at - b.Position);
                        bool within = true;
                        for (int k = 0; k < 3; k++) within &= k == g || Mathf.Abs(inB[k]) < sizeB[k] * 0.5f;
                        if (!within) continue;
                        shared++;
                        if (Mathf.Abs(inB[g] * Mathf.Sign(facing[g]) - sizeB[g] * 0.5f) < Touching) on++;
                    }
                    if (on < 2 || on * 4 < shared) continue;
                    found.Add((Mathf.Min(a.Id, b.Id), Mathf.Max(a.Id, b.Id)));
                    break;
                }
            }
            return found;
        }

        private static LayoutDefinition Bars(int count, Vector3 size, float apart, float bend = 0f)
        {
            LayoutDefinition d = ArrangementTests.Definition(ArrangementKind.Line, "", 0, count);
            d.line.start = Vector3.left * (apart * (count - 1) * 0.5f);
            d.line.end = -d.line.start;
            d.line.bend = bend;
            d.templates[0].size = size;
            return d;
        }

        private static LayoutDefinition Ring()
        {
            LayoutDefinition d = ArrangementTests.Definition(ArrangementKind.Ring, "", 0, 9);
            d.ring.radius = 0.08f;
            d.templates[0].size = new Vector3(0.08f, 0.02f, 0.08f);
            return d;
        }

        /// <summary>Bars fanned about a point below them, as between a short and a long curve.</summary>
        private static LayoutDefinition Fan()
        {
            LayoutDefinition d = Bars(15, new Vector3(0.03f, 0.02f, 0.3f), 0.02f);
            for (int i = 0; i < 15; i++)
            {
                Quaternion turn = Quaternion.Euler(0f, (i - 7) * 4f, 0f);
                d.overrides.Add(new SlotOverride { id = i, parts = OverrideParts.Pose, position = turn * new Vector3(0f, 0f, 0.3f), rotation = turn });
            }
            return d;
        }

        [Test]
        public void TheLayoutsThatFoughtNoLongerDo()
        {
            (string name, LayoutDefinition d, int before)[] layouts =
            {
                ("keyboard", LayoutPresets.Make(LayoutPresets.Keyboard), 20),
                ("bars 50 mm wide, 40 mm apart", Bars(15, new Vector3(0.05f, 0.025f, 0.32f), 0.04f), 14),
                ("bars on an arc", Bars(15, new Vector3(0.05f, 0.025f, 0.32f), 0.055f, 120f), 14),
                ("a ring", Ring(), 9),
                ("a fan", Fan(), 14),
                ("bars 50 mm wide, 10 mm apart", Bars(15, new Vector3(0.05f, 0.025f, 0.32f), 0.01f), 14),
            };
            foreach ((string name, LayoutDefinition d, int before) in layouts)
            {
                List<string> problems = new();
                List<LayoutSlot> slots = Solve(d, problems);
                int fought = Fighting(slots, false).Count;
                float most = slots.Max(s => s.Inset);
                System.IO.File.AppendAllText("Temp/VirtualInstrument/P3-M5-layouts.txt", $"{name}: {fought} fought, layers {most / FaceFighting.Inset:0}, {FaceFighting.CountOverlaps(d, slots)} overlap\n");
                TestContext.WriteLine($"{name}: {fought} pairs fought; layers up to {most / FaceFighting.Inset:0}; {FaceFighting.CountOverlaps(d, slots)} overlap");
                Assert.That(fought, Is.GreaterThanOrEqualTo(before), $"{name}: at their true size they fight");
                Assert.That(Fighting(slots, true), Is.Empty, name);
                Assert.That(problems, Is.Empty, name);
                foreach (LayoutSlot s in slots)
                    Assert.That(s.Inset, Is.LessThanOrEqualTo(Mathf.Min(s.Size.x, Mathf.Min(s.Size.y, s.Size.z)) * FaceFighting.Most + 1e-6f), name);
                Assert.That(Solve(d).Select(s => s.Inset), Is.EqualTo(slots.Select(s => s.Inset)), $"{name}: the same again");
            }
        }

        [Test]
        public void NoPresetFightsAndNoneIsInsetWhereNothingDoes()
        {
            foreach (string id in LayoutPresets.Ids)
            {
                LayoutDefinition d = LayoutPresets.Make(id);
                List<string> problems = new();
                List<LayoutSlot> slots = Solve(d, problems);
                Assert.That(Fighting(slots, true), Is.Empty, id);
                Assert.That(problems, Is.Empty, id);
                Assert.That(FaceFighting.CountOverlaps(d, slots), Is.EqualTo(0), $"{id}: a keyboard's rows are not counted");
                if (Fighting(slots, false).Count == 0 && id != LayoutPresets.DrumKit)
                    Assert.That(slots.All(s => s.Inset == 0f), Is.True, id);
            }
        }

        /// <summary>The most level bars that lie over one place, looked for on a line across each of them near both ends.</summary>
        private static int MostOverOnePlace(List<LayoutSlot> slots)
        {
            int most = 0;
            foreach (LayoutSlot s in slots)
            for (int e = -4; e <= 4; e++)
            for (int k = -4; k <= 4; k++)
            {
                Vector3 at = s.Position + s.Rotation * new Vector3(s.Size.x * 0.499f * k / 4f, 0f, s.Size.z * 0.499f * e / 4f);
                int over = slots.Count(o =>
                {
                    Vector3 l = Quaternion.Inverse(o.Rotation) * (at - o.Position);
                    return Mathf.Abs(l.x) < o.Size.x * 0.5f && Mathf.Abs(l.z) < o.Size.z * 0.5f;
                });
                most = Mathf.Max(most, over);
            }
            return most;
        }

        [Test]
        public void ASweepOfSpacingsBendsAndCountsLeavesNoneOrSaysSo()
        {
            int layouts = 0, said = 0;
            foreach (int count in new[] { 5, 15, 40 })
            foreach (float apart in new[] { 0.002f, 0.01f, 0.025f, 0.05f, 0.06f })
            foreach (float bend in new[] { 0f, 20f, 120f, 300f })
            foreach (float height in new[] { 0.004f, 0.025f })
            {
                LayoutDefinition d = Bars(count, new Vector3(0.05f, height, 0.2f), apart, bend);
                List<string> problems = new();
                List<(int, int)> left = Fighting(Solve(d, problems), true);
                layouts++;
                if (problems.Count > 0)
                {
                    // Only where more objects lie over one place than there are layers in the thickness.
                    said++;
                    int layers = Mathf.FloorToInt(height * FaceFighting.Most / FaceFighting.Inset + 1e-3f);
                    Assert.That(MostOverOnePlace(Solve(d)), Is.GreaterThan(layers + 1), $"{count} bars {height} m high, {apart} m apart, bent {bend}°: {problems[0]}");
                }
                else Assert.That(left, Is.Empty, $"{count} bars {height} m high, {apart} m apart, bent {bend}°");
            }
            System.IO.File.WriteAllText("Temp/VirtualInstrument/P3-M5-sweep.txt", $"{layouts} layouts, {said} too dense");
            TestContext.WriteLine($"{layouts} layouts, {said} too dense, which say so");
        }

        [Test]
        public void AnObjectTooThinToInsetIsNamedInAProblem()
        {
            LayoutDefinition d = Bars(4, new Vector3(0.05f, 0.002f, 0.2f), 0.04f);
            List<string> problems = new();
            List<LayoutSlot> slots = Solve(d, problems);
            Assert.That(slots.All(s => s.Inset == 0f), Is.True);
            Assert.That(problems.Single(), Does.StartWith("3 pairs").And.Contain("0 and 1, 1 and 2, 2 and 3"));
            Assert.That(FaceFighting.CountOverlaps(d, slots), Is.EqualTo(3));
        }

        [Test]
        public void RoundObjectsAreLeftAlone()
        {
            LayoutDefinition d = Bars(6, Vector3.one * 0.05f, 0.03f);
            d.templates[0].shape = TemplateShape.Sphere;
            Assert.That(Solve(d).All(s => s.Inset == 0f), Is.True);
        }

        [Test]
        public void TheObjectIsMadeSmallerAndItsSlotKeepsItsSize()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject root = new("Layout");
            PitchedLayout layout = root.AddComponent<PitchedLayout>();
            layout.Configure(LayoutPresets.Make(LayoutPresets.Keyboard), ArrangementTests.Library);
            layout.Rebuild(LayoutEditorHooks.Factory);
            LayoutSlot inset = layout.Slots.First(s => s.Inset > 0f);
            Assert.That(inset.Size, Is.EqualTo(Solve(layout.Definition).First(s => s.Id == inset.Id).Size));
            Vector3 scale = layout.ElementOf(inset.Id).transform.localScale;
            Assert.That((scale - (inset.Size - Vector3.one * 2f * inset.Inset)).magnitude, Is.LessThan(1e-6f));
            Assert.That(layout.CountBehind(), Is.Zero);
            Object.DestroyImmediate(root);
        }

        [Test]
        public void TheCostOfThePass()
        {
            LayoutDefinition d = Bars(128, new Vector3(0.05f, 0.025f, 0.32f), 0.01f, 60f);
            Solve(d);
            List<double> times = new();
            for (int i = 0; i < 20; i++)
            {
                Stopwatch w = Stopwatch.StartNew();
                Solve(d);
                times.Add(w.Elapsed.TotalMilliseconds);
            }
            times.Sort();
            TestContext.WriteLine($"128 bars, each overlapping its neighbours: solved in {times[10]:0.00} ms (median), {times[^1]:0.00} worst");
            System.IO.Directory.CreateDirectory("Temp/VirtualInstrument");
            System.IO.File.WriteAllText("Temp/VirtualInstrument/P3-M5-cost.txt", $"{times[10]:0.00} ms median, {times[^1]:0.00} worst");
            Assert.That(times[10], Is.LessThan(20.0));
        }
    }
}
