using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.XR.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.XR.Instrument.Tests
{
    /// <summary>The instrument's page against the library the package ships, filled into a bare element. A press is a call: no panel, no pointer.</summary>
    public sealed class InstrumentPageTests
    {
        private readonly List<Object> _made = new();
        private XRWorkspace _workspace;
        private InstrumentPage _page;
        private PitchedLayout _layout;
        private VisualElement _root;

        private static PitchLibrary Library => AssetDatabase.LoadAssetAtPath<PitchLibrary>(PitchLibrary.DefaultPath);
        private PitchSetDefinition Pitches => _layout.Definition.pitches;

        [TearDown]
        public void TearDown()
        {
            if (_page != null) _page.Leave();
            foreach (Object made in _made) if (made != null) Object.DestroyImmediate(made);
            _made.Clear();
        }

        private void Open(string preset, System.Action<LayoutDefinition> change = null)
        {
            LayoutDefinition definition = LayoutPresets.MakeOrThrow(preset);
            change?.Invoke(definition);
            GameObject scene = new("Workspace"), made = new("Raga Harp"), panel = new("Panel");
            _made.AddRange(new Object[] { scene, made, panel });
            _workspace = scene.AddComponent<XRWorkspace>();
            _layout = made.AddComponent<PitchedLayout>();
            _layout.Configure(definition, Library);
            _layout.Rebuild(RuntimeElementFactory.Instance);
            _page = panel.AddComponent<InstrumentPage>();
            Selectable selected = made.AddComponent<Selectable>();
            Assert.IsTrue(_page.AppliesTo(selected));
            Assert.IsFalse(_page.AppliesTo(scene.AddComponent<Selectable>()));
            _root = new VisualElement();
            _page.Fill(_root, selected, _workspace);
        }

        private float[] Heard() => _layout.Slots.Select(s => s.Pitch).ToArray();

        private string Undo()
        {
            string name = _workspace.History.NextUndo?.Name;
            Assert.IsTrue(_workspace.Undo());
            return name;
        }

        [Test]
        public void ItSaysWhatTheInstrumentIs()
        {
            Open(LayoutPresets.Harp);
            Assert.AreEqual("15 strings", _page.Objects);
            Assert.AreEqual("12 equal steps of the octave", _page.Tuning.Value);
            Assert.AreEqual("Ionian (major)", _page.Scale.Value);
            Assert.AreEqual("C3", _page.Root.Value);
            Assert.AreEqual("131 Hz", _page.Octave.Value);
            Assert.AreEqual("0   Do", _page.First.Value);
            Assert.AreEqual("15", _page.Count.Value);
            Assert.AreEqual("440 Hz", _page.Reference.Value);
            Assert.AreEqual("An arc, bend 70°", _page.Shape);
            Assert.AreEqual("No problems", _page.Problems);
            Assert.AreEqual("", _page.RangeNote);
        }

        /// <summary>Every tuning of the library, with the scales it lists: all of them solve, with no word of a fallback.</summary>
        [Test]
        public void EveryScaleListedForATuningFitsIt()
        {
            List<string> problems = new();
            List<LayoutSlot> slots = new();
            int tunings = 0, scales = 0;
            HashSet<string> seen = new();
            foreach (Choice tuning in PitchChoices.Tunings(Library))
            {
                if (tuning.IsHeading) continue;
                tunings++;
                Assert.IsTrue(Library.TryGetTuning(tuning.Id, out var t, out _));
                List<Choice> listed = PitchChoices.Scales(Library, t.Size);
                Assert.AreEqual(PitchChoices.EveryDegree, listed[0].Id);
                Assert.IsFalse(listed[^1].IsHeading, "No family without a scale.");
                foreach (Choice scale in listed)
                {
                    if (scale.IsHeading) continue;
                    LayoutDefinition d = LayoutPresets.MakeOrThrow(LayoutPresets.Harp);
                    d.pitches.tuning = tuning.Id;
                    d.pitches.scale = scale.Id;
                    problems.Clear();
                    var set = LayoutSolver.Solve(d, Library, slots, problems);
                    CollectionAssert.IsEmpty(problems, $"{tuning.Id}, {scale.Id}");
                    Assert.AreEqual(tuning.Id, set.Tuning.Id);
                    Assert.AreEqual(scale.Id, set.Scale?.Id ?? "");
                    if (scale.Id != "") seen.Add(scale.Id);
                    scales++;
                }
            }
            List<LibraryEntry> all = new();
            Library.TuningEntries(all);
            Assert.AreEqual(all.Count, tunings);
            Library.ScaleEntries(all);
            CollectionAssert.AreEquivalent(all.Select(e => e.Id), seen, "Every scale of the library can be reached.");
            TestContext.WriteLine($"{tunings} tunings, {scales} pairs, {seen.Count} scales");
        }

        [Test]
        public void ScalesAreGroupedByFamily()
        {
            List<Choice> lines = PitchChoices.Scales(Library, 22);
            CollectionAssert.AreEqual(new[] { "", "Hindustani raga", "raga-bhairav-22", "raga-darbari-22", "raga-todi-22", "raga-yaman-22" }, lines.Select(l => l.IsHeading ? l.Text : l.Id));
            Assert.AreEqual("7", lines[^1].Detail);
            string[] families = PitchChoices.Scales(Library, 12).Where(l => l.IsHeading).Select(l => l.Text).ToArray();
            CollectionAssert.AllItemsAreUnique(families);
            CollectionAssert.Contains(families, "Western");
        }

        [Test]
        public void AScaleIsChosenHeardAndTakenBack()
        {
            Open(LayoutPresets.Harp);
            float[] before = Heard();
            _page.Scale.Press();
            Assert.IsNotNull(_page.List);
            Assert.AreEqual("ionian", _page.List.Current);
            _page.List.Choose("raga-bhairav");
            Assert.IsNotNull(_page.List, "It stays open, to try another.");
            Assert.AreEqual("raga-bhairav", _page.List.Current);
            Assert.AreEqual(49f, _layout.Slots[1].Pitch, 1e-4f, "The second degree is low.");
            Assert.AreEqual(49f, _layout.ElementOf(_layout.Slots[1].Id).GetComponent<ContactPitch>().Pitch, 1e-4f, "What a touch will play.");
            _page.List.Choose("raga-bhairav");
            Assert.AreEqual(1, _workspace.History.Count, "The one in use chosen again is no step.");
            _page.List.Back.Press();
            Assert.IsNull(_page.List);
            Assert.AreEqual("Bhairav", _page.Scale.Value);
            Assert.AreEqual("Raga Harp: Bhairav", Undo());
            CollectionAssert.AreEqual(before, Heard());
            Assert.AreEqual("Ionian (major)", _page.Scale.Value);
            Assert.IsTrue(_workspace.Redo());
            Assert.AreEqual("Bhairav", _page.Scale.Value);
        }

        [Test]
        public void ATuningTheScaleDoesNotFitTakesEveryDegree()
        {
            Open(LayoutPresets.Harp);
            _page.Tuning.Press();
            _page.List.Choose("just-12");
            Assert.AreEqual("ionian", Pitches.scale, "Of the same size, the scale stays.");
            _page.List.Choose("shruti-22");
            Assert.AreEqual("", Pitches.scale);
            Assert.AreEqual("Every degree", _page.Scale.Value);
            Assert.AreEqual("No problems", _page.Problems);
            Assert.AreEqual(22, _layout.PitchSet.DegreeCount);
            _page.List.Back.Press();
            _page.Scale.Press();
            Assert.IsTrue(_page.List.Choices.Any(c => c.Id == "raga-yaman-22"));
            Assert.IsFalse(_page.List.Choices.Any(c => c.Id == "ionian"));
            _page.List.Choose("raga-yaman-22");
            // Undone with the list open: another tuning has other scales.
            Undo();
            Assert.AreEqual("Raga Harp: The 22 shruti", Undo());
            Assert.AreEqual("just-12", Pitches.tuning);
            Assert.AreEqual("ionian", Pitches.scale);
            Assert.AreEqual("ionian", _page.List.Current);
            Assert.IsTrue(_page.List.Choices.Any(c => c.Id == "dorian"));
        }

        /// <summary>A scale of another size, set in the Editor, brings its own tuning: the lists are about that one.</summary>
        [Test]
        public void AScaleThatBroughtItsOwnTuningIsSaidAndCanBeLeft()
        {
            Open(LayoutPresets.Harp, d => d.pitches.scale = "raga-yaman-22");
            StringAssert.Contains("The 22 shruti", _page.Problems);
            _page.Scale.Press();
            Assert.AreEqual("raga-yaman-22", _page.List.Current);
            _page.List.Choose("raga-todi-22");
            Assert.AreEqual("No problems", _page.Problems);
            Assert.AreEqual("shruti-22", Pitches.tuning);
        }

        [Test]
        public void TheRootGoesBySemitonesAndOctaves()
        {
            Open(LayoutPresets.Harp);
            _page.Root.Up.Press();
            Assert.AreEqual("C#3", _page.Root.Value);
            Assert.AreEqual(49f, _layout.Slots[0].Pitch, 1e-4f);
            _page.Octave.Up.Press();
            Assert.AreEqual("C#4", _page.Root.Value);
            _page.Root.Down.Press();
            _page.Root.Down.Press();
            Assert.AreEqual("B3", _page.Root.Value);
            Assert.AreEqual(59f, _layout.Slots[0].Pitch, 1e-4f);
            Assert.AreEqual("Raga Harp: root B3", Undo());
            for (int i = 0; i < 3; i++) Undo();
            Assert.AreEqual("C3", _page.Root.Value);
            for (int i = 0; i < 9; i++) _page.Octave.Up.Press();
            Assert.LessOrEqual(Pitches.root.note, 127f, "It stops where notes end.");
        }

        [Test]
        public void ARootBetweenTwoNamesGoesToTheNext()
        {
            Open(LayoutPresets.Harp, d => d.pitches.root = new TypedPitch("A3 +30c", 57.3f));
            _page.Octave.Up.Press();
            Assert.AreEqual("A4 +30c", _page.Root.Value, "An octave keeps its cents.");
            _page.Root.Up.Press();
            Assert.AreEqual("A#4", _page.Root.Value);
            _page.Root.Down.Press();
            Assert.AreEqual("A4", _page.Root.Value);
        }

        [Test]
        public void TheReferenceMovesTheNames()
        {
            Open(LayoutPresets.Harp);
            for (int i = 0; i < 8; i++) _page.Reference.Down.Press();
            Assert.AreEqual("432 Hz", _page.Reference.Value);
            Assert.AreEqual("C3", _page.Root.Value);
            Assert.AreEqual(47.682f, _layout.Slots[0].Pitch, 1e-3f);
            _page.Root.Up.Press();
            Assert.AreEqual("C#3", _page.Root.Value, "A semitone from the name, whatever A4 is.");
            Assert.AreEqual(48.682f, _layout.Slots[0].Pitch, 1e-3f);
        }

        [Test]
        public void TheRangeIsMovedAndMadeLonger()
        {
            Open(LayoutPresets.Harp);
            _page.Count.Up.Press();
            Assert.AreEqual(16, _layout.Slots.Count);
            Assert.AreEqual("16 strings", _page.Objects);
            Assert.AreEqual("Raga Harp: 16 steps", _workspace.History.NextUndo.Name);
            _page.First.Down.Press();
            Assert.AreEqual("-1   Ti,", _page.First.Value);
            Assert.AreEqual(47f, _layout.Slots[0].Pitch, 1e-4f);
            for (int i = 0; i < 40; i++) _page.Count.Down.Press();
            Assert.AreEqual(1, _layout.Slots.Count, "It does not go to nothing.");
            Assert.AreEqual("1 string", _page.Objects);
        }

        [Test]
        public void ARangeByPitchesSaysSoAndBecomesTheSameBySteps()
        {
            Open(LayoutPresets.Harp, d =>
            {
                d.pitches.rangeMode = RangeMode.Pitches;
                d.pitches.lowest = new TypedPitch("G2", 43f);
                d.pitches.highest = new TypedPitch("G4", 67f);
            });
            float[] before = Heard();
            Assert.AreEqual(15, before.Length);
            StringAssert.StartsWith("From G2 to G4", _page.RangeNote);
            Assert.AreEqual("-3   Sol,", _page.First.Value);
            Assert.AreEqual("15", _page.Count.Value);
            _page.Count.Up.Press();
            Assert.AreEqual(RangeMode.Steps, Pitches.rangeMode);
            Assert.AreEqual("", _page.RangeNote);
            CollectionAssert.AreEqual(before, Heard().Take(15), "The same steps, and one more.");
            Undo();
            Assert.AreEqual(RangeMode.Pitches, Pitches.rangeMode);
            StringAssert.StartsWith("From G2 to G4", _page.RangeNote);
            CollectionAssert.AreEqual(before, Heard());
        }

        [Test]
        public void AGridsCountIsItsColumnsAndRows()
        {
            Open(LayoutPresets.GridInFourths);
            Assert.IsFalse(_page.Count.Up.enabledSelf);
            Assert.AreEqual("A grid, 8 columns, 4 rows", _page.Shape);
            _page.First.Up.Press();
            Assert.AreEqual(49f, _layout.Slots[0].Pitch, 1e-4f);
        }

        [Test]
        public void EveryPresetFillsAndAProblemIsSaidInTheLayoutsWords([ValueSource(nameof(Presets))] string preset)
        {
            Open(preset);
            Assert.IsNotEmpty(_page.Shape);
            Assert.AreEqual("No problems", _page.Problems);
            _layout.Change(d => d.pitches.tuning = "gone");
            StringAssert.StartsWith("No tuning 'gone'", _page.Problems);
        }

        private static IEnumerable<string> Presets => LayoutPresets.Ids;

        [Test]
        public void APullAndAPressAreUndoneEachByItself()
        {
            Open(LayoutPresets.Harp);
            _page.Root.Up.Press();
            _layout.Change(d => d.line.bend = 20f);
            Assert.AreEqual("An arc, bend 20°", _page.Shape, "It follows what the hands do.");
            Undo();
            Assert.AreEqual(20f, _layout.Definition.line.bend, "Undoing a press leaves the shape.");
            Assert.AreEqual("C3", _page.Root.Value);
        }

        [Test]
        public void WhenItIsLeftItFollowsNothing()
        {
            Open(LayoutPresets.Harp);
            _page.Leave();
            Assert.DoesNotThrow(() => _layout.Rebuild(RuntimeElementFactory.Instance));
            Assert.DoesNotThrow(() => _page.Root.Up.Press());
        }
    }
}
