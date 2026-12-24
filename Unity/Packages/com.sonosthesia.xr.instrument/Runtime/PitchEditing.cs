using System;
using System.Collections.Generic;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.Instrument.Pitch;
using UnityEngine;

namespace Sonosthesia.XR.Instrument
{
    /// <summary>
    /// What the presses of the page do to the pitches of an instrument, with no panel and no scene:
    /// each takes the pitches and changes them, or leaves them when there is nothing further.
    /// </summary>
    public static class PitchEditing
    {
        /// <summary>The most steps the page makes, the furthest first step, and the references for A4 it goes between, in hertz.</summary>
        public const int MaximumCount = 128, FurthestStep = 128;
        public const float LowestA4 = 380f, HighestA4 = 480f;

        /// <summary>Another tuning. A scale that is not written for it gives way to the tuning's every degree (D14).</summary>
        public static void Tuning(PitchSetDefinition p, PitchLibrary library, string id)
        {
            p.tuning = id;
            if (!PitchChoices.Fits(library, p.scale, id)) p.scale = PitchChoices.EveryDegree;
        }

        /// <summary>
        /// Another scale, of those that fit the tuning in use. That may not be the one that is named:
        /// a scale of another size brings its own, and the choice was made among what fits it.
        /// </summary>
        public static void Scale(PitchSetDefinition p, PitchLibrary library, PitchSet inUse, string id)
        {
            if (inUse != null && library != null && library.TryGetTuning(inUse.Tuning.Id, out _, out _)) p.tuning = inUse.Tuning.Id;
            p.scale = id;
        }

        /// <summary>
        /// The root moved by semitones, and written as a note name. From between two names it goes to
        /// the next one that way; by whole octaves it keeps its cents.
        /// </summary>
        public static void Root(PitchSetDefinition p, int semitones)
        {
            double shift = PitchMath.ReferenceShift(p.referenceA4);
            double named = p.root.note - shift, moved;
            // A note number is kept with four figures after the point at the least.
            if (semitones % 12 == 0 || Math.Abs(named - Math.Round(named)) < 1e-3) moved = named + semitones;
            else moved = semitones > 0 ? Math.Floor(named) + semitones : Math.Ceiling(named) + semitones;
            if (moved is < 0.0 or > 127.0) return;
            double note = moved + shift;
            p.root = new TypedPitch(PitchNotation.NoteName(note, p.middleCOctave, p.referenceA4), (float)note);
        }

        public static void FirstStep(PitchSetDefinition p, PitchSet set, int by)
        {
            BySteps(p, set);
            p.firstStep = Mathf.Clamp(p.firstStep + by, -FurthestStep, FurthestStep);
        }

        public static void Count(PitchSetDefinition p, PitchSet set, int by)
        {
            BySteps(p, set);
            p.stepCount = Mathf.Clamp(p.stepCount + by, 1, Mathf.Max(MaximumCount, p.stepCount));
        }

        public static void Reference(PitchSetDefinition p, int by) => p.referenceA4 = Mathf.Clamp(Mathf.Round(p.referenceA4) + by, LowestA4, HighestA4);

        /// <summary>The range as a first step and a count: its own, or those that two pitches give.</summary>
        public static (int first, int count) Range(PitchSetDefinition p, PitchSet set)
        {
            if (p.rangeMode == RangeMode.Steps || set == null) return (p.firstStep, p.stepCount);
            List<int> steps = new();
            set.StepsBetween(p.lowest.note, p.highest.note, steps, LayoutSolver.MaximumSlots);
            return steps.Count > 0 ? (steps[0], steps.Count) : (p.firstStep, 0);
        }

        /// <summary>A range by two pitches becomes the same one by steps.</summary>
        private static void BySteps(PitchSetDefinition p, PitchSet set)
        {
            if (p.rangeMode == RangeMode.Steps) return;
            (p.firstStep, p.stepCount) = Range(p, set);
            p.rangeMode = RangeMode.Steps;
        }
    }
}
