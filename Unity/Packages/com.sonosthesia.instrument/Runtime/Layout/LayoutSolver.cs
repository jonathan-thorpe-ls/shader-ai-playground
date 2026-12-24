using System;
using System.Collections.Generic;
using Sonosthesia.Instrument.Pitch;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout
{
    /// <summary>
    /// The pure part of a layout (plan §5.8): its definition and a library give the pitch set and
    /// the slots, each with its identifier, step, pitch, label, pose, size, class and template,
    /// the overrides applied. It reads no scene and makes no object; what it cannot do is a
    /// problem, never an exception.
    /// </summary>
    public static class LayoutSolver
    {
        /// <summary>The most slots a layout makes; a range or grid beyond it is cut, and a problem says so.</summary>
        public const int MaximumSlots = 1024;

        /// <summary>The pitch set a definition names, with the fallbacks of plan §5.4, and its problems.</summary>
        public static PitchSet ResolvePitchSet(PitchSetDefinition p, PitchLibrary library, List<string> problems)
        {
            Tuning tuning = null;
            string problem = null;
            if (library == null)
            {
                problems?.Add("No pitch library: only 12 equal steps and no scale.");
                tuning = PitchLibrary.EqualTwelveTuning;
            }
            else if (!library.TryGetTuning(p.tuning, out tuning, out problem))
            {
                problems?.Add((problem ?? $"No tuning '{p.tuning}'.") + " 12 equal steps is used.");
                tuning = PitchLibrary.EqualTwelveTuning;
            }

            Scale scale = null;
            if (library != null && !string.IsNullOrWhiteSpace(p.scale))
            {
                if (!library.TryGetScale(p.scale, out scale, out problem))
                    problems?.Add((problem ?? $"No scale '{p.scale}'.") + " Every degree of the tuning is used.");
                else if (scale.TuningSize != tuning.Size)
                {
                    if (library.TryGetTuning(scale.DefaultTuning, out Tuning fallback, out _) && fallback.Size == scale.TuningSize)
                    {
                        problems?.Add($"The scale '{scale.Name}' is written for a tuning of {scale.TuningSize}, and '{tuning.Name}' has {tuning.Size}: the scale's own tuning, '{fallback.Name}', is used.");
                        tuning = fallback;
                    }
                    else
                    {
                        problems?.Add($"The scale '{scale.Name}' is written for a tuning of {scale.TuningSize}, and '{tuning.Name}' has {tuning.Size}: every degree of the tuning is used.");
                        scale = null;
                    }
                }
            }

            PitchContext rootContext = Context(p, null);
            string rootProblem = p.root.Resolve(rootContext, out _);
            if (rootProblem != null) problems?.Add($"The root: {rootProblem}. It stays {p.root.note:0.##}.");
            return new PitchSet(tuning, scale, p.root.note);
        }

        /// <summary>The context pitches of a layout are read in: its convention, reference, and the pitch set and its root when there is one.</summary>
        public static PitchContext Context(PitchSetDefinition p, PitchSet set) => set != null
            ? PitchContext.Of(set, p.middleCOctave, p.referenceA4)
            : new PitchContext { MiddleCOctave = p.middleCOctave, ReferenceA4 = p.referenceA4, Table = NameTable.GeneralMidiPercussion() };

        /// <summary>The steps of the range, rising, at most <see cref="MaximumSlots"/>.</summary>
        public static void RangeSteps(PitchSetDefinition p, PitchSet set, List<int> steps, List<string> problems)
        {
            if (p.rangeMode == RangeMode.Pitches)
            {
                PitchContext context = Context(p, set);
                string low = p.lowest.Resolve(context, out _), high = p.highest.Resolve(context, out _);
                if (low != null) problems?.Add($"The lowest pitch: {low}.");
                if (high != null) problems?.Add($"The highest pitch: {high}.");
                set.StepsBetween(p.lowest.note, p.highest.note, steps, MaximumSlots);
            }
            else
            {
                int count = Math.Min(Math.Max(0, p.stepCount), MaximumSlots);
                if (p.stepCount > MaximumSlots) problems?.Add($"A range of {p.stepCount} steps is cut to {MaximumSlots}.");
                set.Steps(p.firstStep, count, steps);
            }
        }

        /// <summary>Solves a definition into slots; returns the pitch set it used.</summary>
        public static PitchSet Solve(LayoutDefinition d, PitchLibrary library, List<LayoutSlot> slots, List<string> problems)
        {
            slots.Clear();
            PitchSet set = ResolvePitchSet(d.pitches, library, problems);
            PitchContext context = Context(d.pitches, set);
            List<int> steps = new(), ordered = new();
            if (d.arrangement != ArrangementKind.Free && d.arrangement != ArrangementKind.Grid)
                RangeSteps(d.pitches, set, steps, problems);
            if (d.arrangement is ArrangementKind.Line or ArrangementKind.Ring or ArrangementKind.Dome or ArrangementKind.Curve or ArrangementKind.TwoCurves)
                Arrangements.Order(d.order, steps, ordered, problems);
            else
                ordered.AddRange(steps);
            Arrangements.Input input = new(set, steps, ordered);

            switch (d.arrangement)
            {
                case ArrangementKind.Line: Arrangements.Line(d.line, input, slots); break;
                case ArrangementKind.Keyboard:
                {
                    Scale rows = null;
                    if (library != null && !string.IsNullOrWhiteSpace(d.keyboard.rows) && !library.TryGetScale(d.keyboard.rows, out rows, out string rowProblem))
                        problems?.Add($"The keyboard's rows: {rowProblem} Every key is in the lower row.");
                    if (rows != null && rows.TuningSize != set.Tuning.Size)
                    {
                        problems?.Add($"The keyboard's rows, '{rows.Name}', are written for {rows.TuningSize} and the tuning has {set.Tuning.Size}: every key is in the lower row.");
                        rows = null;
                    }
                    Arrangements.Keyboard(d.keyboard, input, rows, slots);
                    break;
                }
                case ArrangementKind.Grid:
                {
                    int cells = Math.Max(1, d.grid.columns) * Math.Max(1, d.grid.rows);
                    if (cells > MaximumSlots) problems?.Add($"A grid of {cells} cells is more than {MaximumSlots}.");
                    Arrangements.Grid(d.grid, d.pitches.firstStep, slots);
                    if (slots.Count > MaximumSlots) slots.RemoveRange(MaximumSlots, slots.Count - MaximumSlots);
                    break;
                }
                case ArrangementKind.Ring: Arrangements.Ring(d.ring, input, slots); break;
                case ArrangementKind.Spiral: Arrangements.Spiral(d.spiral, input, slots); break;
                case ArrangementKind.Dome: Arrangements.Dome(d.dome, input, slots); break;
                case ArrangementKind.Free: Arrangements.Free(d.free, slots); break;
                case ArrangementKind.Curve: Arrangements.Curve(d.curve, input, slots, problems); break;
                case ArrangementKind.TwoCurves: Arrangements.TwoCurves(d.twoCurves, input, slots, problems); break;
            }

            // Pitches, labels, templates and base sizes.
            HashSet<int> ids = new();
            for (int i = 0; i < slots.Count; i++)
            {
                LayoutSlot slot = slots[i];
                if (!ids.Add(slot.Id))
                {
                    problems?.Add($"Two slots have the identifier {slot.Id}; the second is left out.");
                    slots.RemoveAt(i--);
                    continue;
                }
                if (slot.HasStep)
                {
                    slot.Pitch = (float)set.Pitch(slot.Step);
                    slot.Label = set.Label(slot.Step);
                    slot.PitchText = "@" + slot.Step;
                }
                else if (d.arrangement == ArrangementKind.Free)
                {
                    FreeSlot own = FindFree(d.free, slot.Id);
                    if (own != null)
                    {
                        string problem = own.pitch.Resolve(context, out PitchForm form);
                        if (problem != null) problems?.Add($"Slot '{(string.IsNullOrEmpty(own.name) ? own.id.ToString() : own.name)}': {problem}.");
                        slot.Pitch = own.pitch.note;
                        slot.PitchText = own.pitch.text;
                        slot.Label = LabelOf(own.pitch.text, form, slot.Pitch, set, d.pitches);
                        slot.HasStep = StepOf(own.pitch.text, form, set, out slot.Step);
                    }
                }
                else
                {
                    // A ghost key: its pitch is the tuning's, named by the note.
                    slot.Label = PitchNotation.NoteName(slot.Pitch, d.pitches.middleCOctave, d.pitches.referenceA4, false);
                    slot.PitchText = PitchNotation.FormatNumber(slot.Pitch);
                }
                ElementTemplate template = d.TemplateOf(slot.Class, slot.Template);
                slot.Template = template?.name ?? "";
                Vector3 made = template?.size ?? Vector3.one * 0.05f;
                if (slot.Size == Vector3.zero) slot.Size = made;
                else if (d.arrangement == ArrangementKind.TwoCurves)
                    // The curves give a length, and with Fill a width; the template the rest.
                    for (int a = 0; a < 3; a++)
                        if (slot.Size[a] == 0f) slot.Size[a] = made[a];
                slots[i] = slot;
            }

            // Size by pitch, across the range.
            bool byPitch = d.sizeByPitch.mode != SizeMode.None && slots.Count > 0;
            if (byPitch && d.arrangement == ArrangementKind.TwoCurves)
            {
                if (ElementSizes.IsByCurves(d, (int)d.sizeByPitch.axis))
                {
                    byPitch = false;
                    problems?.Add($"Size By Pitch is on {d.sizeByPitch.axis}, the axis whose length the two curves decide: it is set aside. Give it another axis, or none.");
                }
                else if (d.twoCurves.width == SpanWidth.Fill && (int)d.sizeByPitch.axis == Arrangements.WidthAxis(d.twoCurves.longAxis))
                    problems?.Add("Size By Pitch gives the objects their width, and Fill is set aside.");
            }
            if (byPitch)
            {
                float lowest = float.MaxValue, highest = float.MinValue;
                foreach (LayoutSlot slot in slots)
                {
                    lowest = Mathf.Min(lowest, slot.Pitch);
                    highest = Mathf.Max(highest, slot.Pitch);
                }
                int axis = (int)d.sizeByPitch.axis;
                for (int i = 0; i < slots.Count; i++)
                {
                    LayoutSlot slot = slots[i];
                    float length = Arrangements.LengthOf(d.sizeByPitch, slot.Pitch, lowest, highest);
                    if (float.IsNaN(length)) continue;
                    slot.Size[axis] = length;
                    slot.LengthFactor = Arrangements.LengthFactor(d.sizeByPitch, slot.Pitch, lowest, highest);
                    slots[i] = slot;
                }
            }

            // Overrides, by identifier.
            for (int i = 0; i < slots.Count; i++)
            {
                LayoutSlot slot = slots[i];
                SlotOverride entry = d.Override(slot.Id);
                if (entry != null && entry.parts != OverrideParts.None)
                {
                    slot.Overridden = entry.parts;
                    if (entry.Has(OverrideParts.Pose))
                    {
                        slot.Position = entry.position;
                        slot.Rotation = entry.rotation;
                        slot.Pinned = true;
                    }
                    if (entry.Has(OverrideParts.Size))
                    {
                        Vector3 size = entry.size;
                        // Between two curves the length stays the curves', which would else leave it behind.
                        if (d.arrangement == ArrangementKind.TwoCurves && !slot.Pinned) size[(int)d.twoCurves.longAxis] = slot.Size[(int)d.twoCurves.longAxis];
                        slot.Size = size;
                    }
                    if (entry.Has(OverrideParts.Pitch))
                    {
                        string problem = entry.pitch.Resolve(context, out PitchForm form);
                        if (problem != null) problems?.Add($"The pitch typed for slot {slot.Id}: {problem}.");
                        slot.Pitch = entry.pitch.note;
                        slot.PitchText = entry.pitch.text;
                        slot.Label = LabelOf(entry.pitch.text, form, slot.Pitch, set, d.pitches);
                        slot.HasStep = StepOf(entry.pitch.text, form, set, out slot.Step);
                        slot.Ghost = false;
                    }
                    if (entry.Has(OverrideParts.Template))
                    {
                        ElementTemplate template = d.Template(entry.template);
                        if (template != null) slot.Template = template.name;
                        else problems?.Add($"Slot {slot.Id} names the template '{entry.template}', which the layout does not have.");
                    }
                    if (entry.Has(OverrideParts.Muted)) slot.Muted = true;
                }
                slot.PlaceInPeriod = PlaceInPeriod(slot.Pitch, set);
                if (!PitchMath.InRange(slot.Pitch)) problems?.Add($"Slot {slot.Id} is at note {slot.Pitch:0.##}, outside 0 to 127: its contacts carry it clamped.");
                slots[i] = slot;
            }
            ElementSizes.CheckShapes(d, slots, problems);
            FaceFighting.Settle(d, slots, problems);
            return set;
        }

        private static FreeSlot FindFree(FreeParameters free, int id)
        {
            foreach (FreeSlot slot in free.slots)
                if (slot != null && slot.id == id) return slot;
            return null;
        }

        /// <summary>The step a typed pitch names, for a step or a degree name.</summary>
        private static bool StepOf(string text, PitchForm form, PitchSet set, out int step)
        {
            step = 0;
            return form == PitchForm.Step ? TryStepText(text, out step) : form == PitchForm.DegreeName && set.TryStepOfName(text, out step);
        }

        private static bool TryStepText(string text, out int step)
        {
            step = 0;
            string t = text?.Trim() ?? "";
            return t.StartsWith("@", StringComparison.Ordinal) && int.TryParse(t.Substring(1).Trim(), out step);
        }

        /// <summary>How a pitch typed by hand is labelled: its degree for a step or a degree name, the text for a drum name, else the note name.</summary>
        private static string LabelOf(string text, PitchForm form, float pitch, PitchSet set, PitchSetDefinition p)
        {
            if (form == PitchForm.Step && TryStepText(text, out int step)) return set.Label(step);
            if (form == PitchForm.DegreeName) return text.Trim();
            if (form == PitchForm.TableName) return text.Trim();
            return PitchNotation.NoteName(pitch, p.middleCOctave, p.referenceA4);
        }

        /// <summary>Where a pitch lies in the period of the set, 0 at the root, for the colour.</summary>
        public static float PlaceInPeriod(float pitch, PitchSet set)
        {
            double period = set.Tuning.PeriodCents;
            double cents = (pitch - set.Root) * 100.0;
            double place = cents / period - Math.Floor(cents / period);
            if (place > 1.0 - 1e-6) place = 0.0;
            return (float)place;
        }

        /// <summary>The colour of a slot (plan §5.10, D17): by its place in the period, the root marked, a ghost grey.</summary>
        public static Color ColorOf(in LayoutSlot slot, LayoutColors colors)
        {
            if (slot.Ghost || slot.Muted) return colors.ghost;
            if (!colors.byDegree) return colors.plain;
            if (slot.IsRoot) return colors.root;
            return Color.HSVToRGB(slot.PlaceInPeriod, colors.saturation, colors.value);
        }
    }
}
