// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.1, M1); moved from the tests into the engine at M11, for the bounce and the audition.

using System.Collections.Generic;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// A phrase the descriptors are measured on (phase 5 plan §5.1): notes in frames, the render's
    /// length, and for the macro sweep the macro that moves. Any note instrument plays it: the
    /// events are note-ons and note-offs, and the sweep a <see cref="SynthEventKind.RampParameter"/>
    /// on the parameter index the caller gives.
    /// </summary>
    public sealed class Phrase
    {
        public string name;
        public List<PhraseNote> notes = new List<PhraseNote>();
        public int frames;
        /// <summary>P5: the macro (0-based) that sweeps from 0 to 1 over the held note; -1 for none.</summary>
        public int macro = -1;

        /// <summary>The events at a sample rate of 48 kHz times <paramref name="rateScale"/> (4 for the 192 kHz reference).</summary>
        public List<SynthEvent> Events(int macroParameter = -1, int rateScale = 1)
        {
            var e = new List<SynthEvent>();
            if (macro >= 0 && macroParameter >= 0)
            {
                e.Add(new SynthEvent { time = 0, kind = SynthEventKind.SetParameter, parameter = macroParameter, value0 = 0f });
                PhraseNote first = notes[0];
                e.Add(new SynthEvent
                {
                    time = first.start * rateScale, kind = SynthEventKind.RampParameter, parameter = macroParameter,
                    value0 = 1f, value1 = (first.end - first.start) * rateScale
                });
            }
            foreach (PhraseNote n in notes)
            {
                e.Add(SynthEvent.NoteOn(n.start * rateScale, n.id, n.pitch, n.velocity));
                e.Add(SynthEvent.NoteOff(n.end * rateScale, n.id));
            }
            return e;
        }
    }

    /// <summary>A phrase of the resonator (phase 5, M11): its events, its length, and the span the descriptors take as held.</summary>
    public sealed class ResonatorPhrase
    {
        public string name;
        public int frames;
        public List<SynthEvent> events = new List<SynthEvent>();
        public PhraseNote held;
    }

    /// <summary>The standard phrases of the phase 5 plan §5.1, at 48 kHz.</summary>
    public static class StandardPhrases
    {
        public const int Sr = 48000;
        /// <summary>Every phrase starts its first note 0.1 s in, so the render's start is silent.</summary>
        public const int Lead = Sr / 10;
        /// <summary>Time after the last note-off that every phrase renders (a long release reaches 40 dB down within it, or is reported as not).</summary>
        public const int Tail = 4 * Sr;

        /// <summary>P1: a held note, 48 at velocity 0.8, four seconds, then its release.</summary>
        public static Phrase P1() => Held("P1", 48f, 4 * Sr);

        /// <summary>P1 held for <paramref name="seconds"/> (the drone window holds it 20 s).</summary>
        public static Phrase Held(string name, float pitch, int heldFrames)
        {
            var p = new Phrase { name = name, frames = Lead + heldFrames + Tail };
            p.notes.Add(new PhraseNote(1, Lead, Lead + heldFrames, pitch, 0.8f));
            return p;
        }

        /// <summary>P6: P1 held for 24 seconds, for what a sound becomes after ten (phase 8, M15).</summary>
        public static Phrase Long() => Held("P6", 48f, 24 * Sr);

        /// <summary>P2: a chord, 48, 52, 55, 59, two seconds.</summary>
        public static Phrase P2()
        {
            var p = new Phrase { name = "P2", frames = Lead + 2 * Sr + Tail };
            float[] pitches = { 48, 52, 55, 59 };
            for (int k = 0; k < pitches.Length; k++) p.notes.Add(new PhraseNote(k + 1, Lead, Lead + 2 * Sr, pitches[k], 0.8f));
            return p;
        }

        /// <summary>
        /// P3: a line, eight short notes over two octaves at 120 beats a minute: one a beat (0.5 s),
        /// each held for a quarter of a second.
        /// </summary>
        public static Phrase P3()
        {
            float[] pitches = { 48, 51, 55, 58, 60, 63, 67, 72 };
            var p = new Phrase { name = "P3", frames = Lead + 8 * Sr / 2 + Tail };
            for (int k = 0; k < pitches.Length; k++)
            {
                long start = Lead + k * (Sr / 2);
                p.notes.Add(new PhraseNote(k + 1, start, start + Sr / 4, pitches[k], 0.8f));
            }
            return p;
        }

        /// <summary>P4: a low note, 24, two seconds.</summary>
        public static Phrase P4() => Held("P4", 24f, 2 * Sr);

        /// <summary>
        /// The phrase a category is measured and auditioned on (phase 5 plan §5.10): P4 for Bass, P2
        /// for Pad, P3 for Pluck and Percussion, P1 for Lead, Motion, Drone and Effect; P3 for a
        /// patch with no category (an earlier instrument's).
        /// </summary>
        public static Phrase ForCategory(string category)
        {
            switch (category)
            {
                case "Bass": return P4();
                case "Pad": return P2();
                case "Pluck":
                case "Percussion": return P3();
                case "Lead":
                case "Motion":
                case "Drone":
                case "Effect": return P1();
                default: return P3();
            }
        }

        /// <summary>The resonator's phrases (phase 5 plan §5.10): a strike, a two-second scrape at rising speed, five strikes along the body.</summary>
        public static ResonatorPhrase[] ResonatorPhrases() => new[] { ResonatorStrike(), ResonatorScrape(), ResonatorStrikes() };

        /// <summary>R1: one strike at 0.3 of the body, strength 0.8.</summary>
        public static ResonatorPhrase ResonatorStrike()
        {
            var p = new ResonatorPhrase { name = "R1", frames = Lead + Tail };
            p.events.Add(ResonatorEvents.Strike(Lead, 0.3f, 0.8f));
            p.held = new PhraseNote(1, Lead, Lead + Sr / 2, 0f, 0.8f);
            return p;
        }

        /// <summary>R2: a contact at 0.2 moving to 0.8 over two seconds, pressure 0.6, its speed rising from 0.1 to 1.</summary>
        public static ResonatorPhrase ResonatorScrape()
        {
            const int length = 2 * Sr;
            var p = new ResonatorPhrase { name = "R2", frames = Lead + length + Tail };
            p.events.Add(ResonatorEvents.ContactOn(Lead, 1, 0.2f, 0.6f));
            p.events.Add(ResonatorEvents.Contact(Lead, 1, ContactParam.Speed, 0.1f, 0));
            p.events.Add(ResonatorEvents.Contact(Lead, 1, ContactParam.Speed, 1f, length));
            p.events.Add(ResonatorEvents.Contact(Lead, 1, ContactParam.Position, 0.8f, length));
            p.events.Add(ResonatorEvents.ContactOff(Lead + length, 1));
            p.held = new PhraseNote(1, Lead, Lead + length, 0f, 0.6f);
            return p;
        }

        /// <summary>R3: five strikes along the body, at 0.1 to 0.9, half a second apart, strength 0.6.</summary>
        public static ResonatorPhrase ResonatorStrikes()
        {
            var p = new ResonatorPhrase { name = "R3", frames = Lead + 5 * Sr / 2 + Tail };
            for (int k = 0; k < 5; k++) p.events.Add(ResonatorEvents.Strike(Lead + k * (Sr / 2), 0.1f + 0.2f * k, 0.6f));
            p.held = new PhraseNote(1, Lead, Lead + 5 * Sr / 2, 0f, 0.6f);
            return p;
        }

        /// <summary>P5: P1 with macro <paramref name="macro"/> (0-based) moving from 0 to 1 over the four held seconds.</summary>
        public static Phrase P5(int macro)
        {
            Phrase p = Held("P5." + (macro + 1), 48f, 4 * Sr);
            p.macro = macro;
            return p;
        }
    }
}
