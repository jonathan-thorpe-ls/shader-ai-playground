// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.8, M2).

using System;
using System.Globalization;
using System.Text;
using Sonosthesia.Sound.Engine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Sound.Graph
{
    /// <summary>
    /// An <see cref="EnvelopeShape"/> as text, which is how a graph keeps one: a node's option cannot
    /// hold a list. Points are separated by <c>;</c>, each <c>time level</c> or <c>time level curve</c>,
    /// the time from the point before. A point may end with <c>hold</c> (the envelope waits there while
    /// the gate is on), <c>loop</c> (a loop starts there) or <c>back</c> (it ends there). A last part
    /// may say <c>beats</c> (times are in beats) and <c>every 4</c> (it starts again every four beats).
    /// </summary>
    [NoAutoStaticsCleanup]
    public static unsafe class EnvelopeText
    {
        public const string Default = "0 0; 0.005 1; 0.2 0.8 hold; 0.2 0";

        static readonly char[] Blank = { ' ', '\t', '\n', '\r' };

        /// <summary>Reads a shape. False, with what is wrong, when the text is not one.</summary>
        public static bool TryParse(string text, out EnvelopeShape shape, out string problem)
        {
            shape = new EnvelopeShape { sustain = -1, loopStart = -1, loopEnd = -1 };
            problem = null;
            if (string.IsNullOrWhiteSpace(text)) return Fail(out problem, "it has no points");
            string[] parts = text.Split(';');
            for (int i = 0; i < parts.Length; i++)
            {
                string[] words = parts[i].Split(Blank, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length == 0) continue;
                if (words[0] == "beats" || words[0] == "every")
                {
                    for (int w = 0; w < words.Length; w++)
                    {
                        if (words[w] == "beats") shape.beats = true;
                        else if (words[w] == "every" && w + 1 < words.Length && Number(words[w + 1], out float beats) && beats > 0f)
                        {
                            shape.retriggerBeats = beats;
                            w++;
                        }
                        else return Fail(out problem, "\"" + words[w] + "\" is not understood");
                    }
                    continue;
                }
                int index = shape.count;
                if (index == EnvelopeShape.MaxPoints) return Fail(out problem, "it has more than " + EnvelopeShape.MaxPoints + " points");
                int numbers = 0;
                float time = 0f, level = 0f, curve = 0f;
                foreach (string word in words)
                {
                    if (word == "hold") shape.sustain = index;
                    else if (word == "loop") shape.loopStart = index;
                    else if (word == "back") shape.loopEnd = index;
                    else if (numbers < 3 && Number(word, out float v))
                    {
                        if (numbers == 0) time = v;
                        else if (numbers == 1) level = v;
                        else curve = v;
                        numbers++;
                    }
                    else return Fail(out problem, "\"" + word + "\" in point " + (index + 1) + " is not understood");
                }
                if (numbers < 2) return Fail(out problem, "point " + (index + 1) + " needs a time and a level");
                if (time < 0f || time > EnvelopeShape.MaxSeconds) return Fail(out problem, "the time of point " + (index + 1) + " is not between 0 and " + EnvelopeShape.MaxSeconds);
                if (level < 0f || level > 1f) return Fail(out problem, "the level of point " + (index + 1) + " is not between 0 and 1");
                if (curve < -1f || curve > 1f) return Fail(out problem, "the curve of point " + (index + 1) + " is not between -1 and 1");
                shape.SetPoint(index, time, level, curve);
                shape.count++;
            }
            if (shape.count < 2) return Fail(out problem, "it needs two points or more");
            if (shape.sustain == 0) return Fail(out problem, "it cannot wait at its first point");
            if (shape.loopStart >= 0 != shape.loopEnd >= 0) return Fail(out problem, "a loop needs both \"loop\" and \"back\"");
            if (shape.loopStart >= 0 && shape.loopEnd <= shape.loopStart) return Fail(out problem, "\"back\" must come after \"loop\"");
            shape.Clamp();
            return true;
        }

        static bool Fail(out string problem, string what)
        {
            problem = what;
            return false;
        }

        static bool Number(string word, out float value) =>
            float.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && !float.IsNaN(value) && !float.IsInfinity(value);

        /// <summary>The text that <see cref="TryParse"/> reads as this shape. Macros, which a graph has no need of, are left out.</summary>
        public static string Write(in EnvelopeShape shape)
        {
            var b = new StringBuilder();
            for (int i = 0; i < shape.count; i++)
            {
                if (i > 0) b.Append("; ");
                b.Append(Text(shape.time[i])).Append(' ').Append(Text(shape.level[i]));
                if (shape.curve[i] != 0f) b.Append(' ').Append(Text(shape.curve[i]));
                if (shape.sustain == i) b.Append(" hold");
                if (shape.loopStart == i) b.Append(" loop");
                if (shape.loopEnd == i) b.Append(" back");
            }
            if (shape.beats || shape.retriggerBeats > 0f) b.Append(';');
            if (shape.beats) b.Append(" beats");
            if (shape.retriggerBeats > 0f) b.Append(" every ").Append(Text(shape.retriggerBeats));
            return b.ToString();
        }

        static string Text(float v) => v.ToString("0.######", CultureInfo.InvariantCulture);

        /// <summary>Reads the values of a step sequence: up to sixteen numbers from -1 to 1.</summary>
        public static bool TryParseSteps(string text, out float[] steps, out string problem)
        {
            steps = null;
            problem = null;
            string[] words = (text ?? "").Split(Blank, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return Fail(out problem, "it has no steps");
            if (words.Length > Dsp.StepModulator.MaxSteps) return Fail(out problem, "it has more than " + Dsp.StepModulator.MaxSteps + " steps");
            var values = new float[words.Length];
            for (int i = 0; i < words.Length; i++)
                if (!Number(words[i], out values[i]) || values[i] < -1f || values[i] > 1f) return Fail(out problem, "step " + (i + 1) + " is not a number between -1 and 1");
            steps = values;
            return true;
        }
    }
}
