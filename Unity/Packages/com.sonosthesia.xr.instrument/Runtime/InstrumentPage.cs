using System;
using System.Collections.Generic;
using System.Globalization;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.Instrument.Pitch;
using Sonosthesia.Pitch;
using Sonosthesia.XR.UI;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.XR.Instrument
{
    /// <summary>
    /// The panel's page for an instrument (Phase 1 §6.5): its tuning and scale, chosen from the
    /// library's lists, its root, range and reference, its arrangement in words, and what the layout
    /// itself has to say. One press is one step of the history, and is heard at the next touch.
    /// </summary>
    [NoAutoStaticsCleanup]
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/XR/Instrument Page")]
    public sealed class InstrumentPage : XRPage
    {
        [NonSerialized] private PitchedLayout _layout;
        [NonSerialized] private LayoutEditing _editing;
        [NonSerialized] private XRWorkspace _workspace;
        [NonSerialized] private string _title;
        [NonSerialized] private VisualElement _page;
        [NonSerialized] private Label _objects, _range, _shape, _problems;
        [NonSerialized] private bool _choosingScale;
        [NonSerialized] private int _listedSize;

        public OpenRow Tuning { get; private set; }
        public OpenRow Scale { get; private set; }
        public StepRow Root { get; private set; }
        public StepRow Octave { get; private set; }
        public StepRow First { get; private set; }
        public StepRow Count { get; private set; }
        public StepRow Reference { get; private set; }

        /// <summary>The list of tunings or of scales, while one is open; else null.</summary>
        public ChoiceList List { get; private set; }

        public string Objects => _objects.text;
        public string Shape => _shape.text;
        public string Problems => _problems.text;

        /// <summary>What is said of a range that two pitches give; empty for one by steps.</summary>
        public string RangeNote => _range.style.display == DisplayStyle.None ? "" : _range.text;

        public override bool AppliesTo(Selectable selected) => selected != null && selected.TryGetComponent(out PitchedLayout _);

        public override void Fill(VisualElement root, Selectable selected, XRWorkspace workspace)
        {
            _layout = selected.GetComponent<PitchedLayout>();
            selected.TryGetComponent(out _editing);
            _workspace = workspace;
            _title = selected.Title;
            _page = new VisualElement();
            _page.AddToClassList("xr-page");
            root.Add(_page);

            _objects = Note(_page, "xr-note");
            Tuning = new OpenRow("Tuning", OpenTunings);
            Scale = new OpenRow("Scale", OpenScales);
            Root = new StepRow("Root", by => Change(p => PitchEditing.Root(p, by), p => "root " + p.root.text));
            Octave = new StepRow("Octave", by => Change(p => PitchEditing.Root(p, 12 * by), p => "root " + p.root.text));
            First = new StepRow("First", by => Change(p => PitchEditing.FirstStep(p, _layout.PitchSet, by), p => "first step " + p.firstStep));
            Count = new StepRow("Count", by => Change(p => PitchEditing.Count(p, _layout.PitchSet, by), p => p.stepCount + " steps"));
            Reference = new StepRow("A4", by => Change(p => PitchEditing.Reference(p, by), p => "A4 " + Hertz(p.referenceA4)));
            _page.Add(Tuning);
            _page.Add(Scale);
            Pair(_page, Root, Octave);
            Pair(_page, First, Count);
            _range = Note(_page, "xr-note");
            _page.Add(Reference);
            VisualElement foot = new();
            foot.AddToClassList("xr-foot");
            _page.Add(foot);
            _shape = Note(foot, "xr-note");
            _problems = Note(foot, "xr-problem");

            if (_layout.Slots.Count == 0) _layout.Solve();
            _layout.Rebuilt += OnRebuilt;
            Show();
        }

        public override void Leave()
        {
            if (_layout != null) _layout.Rebuilt -= OnRebuilt;
            _layout = null;
            _editing = null;
            List = null;
        }

        private static Label Note(VisualElement parent, string style)
        {
            Label label = new();
            label.AddToClassList(style);
            parent.Add(label);
            return label;
        }

        /// <summary>Two that belong together, side by side.</summary>
        private static void Pair(VisualElement parent, VisualElement left, VisualElement right)
        {
            VisualElement pair = new();
            pair.AddToClassList("xr-pair");
            pair.Add(left);
            pair.Add(right);
            parent.Add(pair);
        }

        private static string Hertz(float a4) => a4.ToString("0.##", CultureInfo.InvariantCulture) + " Hz";

        // ------------------------------------------------------------------ changes

        private void Change(Action<PitchSetDefinition> change, Func<PitchSetDefinition, string> name)
        {
            if (_layout == null) return;
            PitchStep step = PitchStep.Do(_layout, change, p => $"{_title}: {name(p)}");
            if (step != null && _workspace != null) _workspace.History.Record(step);
        }

        private void OnRebuilt(PitchedLayout layout) => Show();

        private void Show()
        {
            LayoutDefinition d = _layout.Definition;
            PitchSetDefinition p = d.pitches;
            PitchSet set = _layout.PitchSet;
            PitchLibrary library = _layout.Library;
            _objects.text = Counted(d, _layout.Slots.Count);
            Tuning.Show(PitchChoices.NameOfTuning(library, p.tuning));
            Scale.Show(PitchChoices.NameOfScale(library, p.scale));
            Root.Show(p.root.text);
            Octave.Show(NoteFrequency.OfNote(p.root.note).ToString("0", CultureInfo.InvariantCulture) + " Hz");
            (int first, int count) = PitchEditing.Range(p, set);
            bool free = d.arrangement == ArrangementKind.Free, grid = d.arrangement == ArrangementKind.Grid;
            First.Show(free ? "placed by hand" : set != null ? $"{first}   {set.Label(first)}" : first.ToString(), !free);
            Count.Show(free ? "placed by hand" : grid ? "columns × rows" : count.ToString(), !free && !grid);
            bool byPitches = p.rangeMode == RangeMode.Pitches && !free && !grid;
            _range.text = byPitches ? $"From {p.lowest.text} to {p.highest.text}: a press on either makes it a range by steps." : "";
            _range.style.display = byPitches ? DisplayStyle.Flex : DisplayStyle.None;
            Reference.Show(Hertz(p.referenceA4));
            _shape.text = Shaped(d) + (_editing != null && _editing.IsOnSplines ? ", on Unity's splines: they are shaped in the Editor" : "");
            IReadOnlyList<string> problems = _layout.Problems;
            _problems.text = problems.Count == 0 ? "No problems" : problems.Count == 1 ? problems[0] : $"{problems[0]}\nand {problems.Count - 1} more";
            _problems.EnableInClassList("xr-problem--none", problems.Count == 0);
            if (List == null) return;
            // An undo may bring another tuning, and with it other scales.
            if (_choosingScale && set != null && set.Tuning.Size != _listedSize) FillScales();
            else List.Mark(_choosingScale ? CurrentScale : CurrentTuning);
        }

        /// <summary>"15 strings"; "24 objects" when they are not all of one kind.</summary>
        private static string Counted(LayoutDefinition d, int count)
        {
            string kind = d.templates.Count == 1 && !string.IsNullOrWhiteSpace(d.templates[0].name) ? d.templates[0].name : "object";
            return $"{count} {kind}{(count == 1 ? "" : "s")}";
        }

        private static string Shaped(LayoutDefinition d) => d.arrangement switch
        {
            ArrangementKind.Line => Mathf.Abs(d.line.bend) < 0.5f ? "A line" : "An arc, " + Arrangements.DescribeControlPoint(d, "line.bend"),
            ArrangementKind.Keyboard => "A keyboard, " + Arrangements.DescribeControlPoint(d, "keyboard.key"),
            ArrangementKind.Grid => $"A grid, {Arrangements.DescribeControlPoint(d, "grid.columns")}, {Arrangements.DescribeControlPoint(d, "grid.rows")}",
            ArrangementKind.Ring => "A ring, " + Arrangements.DescribeControlPoint(d, "ring.radius"),
            ArrangementKind.Spiral => "A spiral, " + Arrangements.DescribeControlPoint(d, "spiral.radius"),
            ArrangementKind.Dome => "A dome, " + Arrangements.DescribeControlPoint(d, "dome.radius"),
            ArrangementKind.Curve => "Along a curve",
            ArrangementKind.TwoCurves => "Between two curves",
            _ => "Placed by hand",
        };

        // ------------------------------------------------------------------ the lists

        private string CurrentTuning => _layout.PitchSet != null ? _layout.PitchSet.Tuning.Id : _layout.Definition.pitches.tuning;

        private string CurrentScale => _layout.PitchSet is { Scale: { } scale } ? scale.Id : PitchChoices.EveryDegree;

        private void OpenTunings()
        {
            Open(false);
            List.Open("Tuning", PitchChoices.Tunings(_layout.Library), CurrentTuning, id =>
                Change(p => PitchEditing.Tuning(p, _layout.Library, id), p => PitchChoices.NameOfTuning(_layout.Library, p.tuning)));
        }

        private void OpenScales()
        {
            Open(true);
            FillScales();
        }

        private void FillScales()
        {
            _listedSize = (_layout.PitchSet ?? _layout.Solve()).Tuning.Size;
            List.Open("Scale", PitchChoices.Scales(_layout.Library, _listedSize), CurrentScale, id =>
                Change(p => PitchEditing.Scale(p, _layout.Library, _layout.PitchSet, id), p => PitchChoices.NameOfScale(_layout.Library, p.scale)));
        }

        private void Open(bool scales)
        {
            Close();
            _choosingScale = scales;
            List = new ChoiceList(Close);
            _page.style.display = DisplayStyle.None;
            _page.parent.Add(List);
        }

        /// <summary>Back from a list to the page.</summary>
        private void Close()
        {
            List?.RemoveFromHierarchy();
            List = null;
            _page.style.display = DisplayStyle.Flex;
        }
    }
}
