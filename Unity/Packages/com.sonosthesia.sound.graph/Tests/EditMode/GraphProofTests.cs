// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M1 and M5).

using System;
using System.Diagnostics;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;

namespace Sonosthesia.Sound.Graph.Tests
{
    /// <summary>The proof: a fixed instrument drawn as a graph sounds the same, and what it costs beside it.</summary>
    public unsafe class GraphProofTests
    {
        const float Rate = GraphRig.SampleRate;
        static readonly int[] Chord = { 36, 43, 48, 52, 55, 60, 64, 72 };

        static SubtractiveSynth* Fixed(float[] values)
        {
            SubtractiveSynth* s = SubtractiveSynth.Create(Rate);
            for (int p = 0; p < SubtractiveParameters.Count; p++) s->Initialise((P)p, values[p]);
            return s;
        }

        static GraphRig Graph(float[] values)
        {
            var rig = new GraphRig(SubtractiveGraph.Of(values));
            rig.engine->Initialise(GraphLayout.MasterGainDb, values[(int)P.MasterGainDb]);
            return rig;
        }

        static (float[] left, float[] right) Render(SubtractiveSynth* s, int frames, int block = 256)
        {
            var left = new float[frames];
            var right = new float[frames];
            fixed (float* l = left, r = right)
                for (int done = 0; done < frames; done += block) SubtractiveSynthBurst.RenderStereo(s, l + done, r + done, Math.Min(block, frames - done));
            return (left, right);
        }

        /// <summary>
        /// Slots that route nothing audible to the pitch, the width and the cutoff make the fixed voice
        /// move them smoothly across a block, as a graph always does; without them it steps.
        /// </summary>
        static float[] Smooth(float[] values)
        {
            var v = (float[])values.Clone();
            var to = new[] { ModDestination.Pitch, ModDestination.PulseWidth, ModDestination.Cutoff };
            for (int k = 0; k < 3; k++)
            {
                v[(int)P.Mod1Source + 3 * k] = (float)ModSource.Velocity;
                v[(int)P.Mod1Source + 3 * k + 1] = (float)to[k];
                v[(int)P.Mod1Source + 3 * k + 2] = 0f;
            }
            return v;
        }

        [TestCase(0f)] [TestCase(1f)] [TestCase(2f)] [TestCase(3f)]
        public void TheSubtractiveSynthIsAGraph(float filter)
        {
            float[] values = SubtractiveGraph.Busy();
            values[(int)P.FilterType] = filter;
            SubtractiveSynth* synth = Fixed(Smooth(values));
            try
            {
                using GraphRig rig = Graph(values);
                void Send(SynthEvent e)
                {
                    synth->Enqueue(e);
                    rig.engine->Enqueue(e);
                }
                for (int k = 0; k < 4; k++)
                {
                    Send(SynthEvent.NoteOn(1000 + 4801 * k, k, Chord[k], 0.4f + 0.2f * k));
                    Send(SynthEvent.NoteOff(40000 + 3001 * k, k));
                }
                var a = Render(synth, 96000);
                var b = rig.Render(2.0);
                double db = GraphRig.DifferenceDb(a.left, b.left);
                Report.Line("proof", "filter " + filter + ": " + db.ToString("F1") + " dB, peak " + GraphRig.Peak(a.left).ToString("F3"));
                Assert.That(GraphRig.Peak(a.left), Is.GreaterThan(0.02f));
                Assert.That(db, Is.LessThan(-80.0));
                Assert.That(GraphRig.DifferenceDb(a.right, b.right), Is.LessThan(-80.0));
                Assert.That(rig.engine->ActiveVoices, Is.Zero);
            }
            finally
            {
                SubtractiveSynth.Destroy(synth);
            }
        }

        [Test, Explicit("a measurement"), Category("SoundPerformance")]
        public void S1_TheCostBesideTheSubtractiveSynth()
        {
            for (int filter = 0; filter < 4; filter += 3)
            {
                float[] values = SubtractiveGraph.Busy();
                values[(int)P.FilterType] = filter;
                SubtractiveSynth* stepped = Fixed(values), smooth = Fixed(Smooth(values));
                using GraphRig rig = Graph(values);
                try
                {
                    for (int k = 0; k < 8; k++)
                    {
                        SynthEvent e = SynthEvent.NoteOn(0, k, Chord[k], 0.7f);
                        stepped->Enqueue(e);
                        smooth->Enqueue(e);
                        rig.engine->Enqueue(e);
                    }
                    double a = double.MaxValue, b = double.MaxValue, c = double.MaxValue;
                    // The least of many short runs, taken in turn, so that all three meet the same machine.
                    for (int run = 0; run < 400; run++)
                    {
                        a = Math.Min(a, Time(() => Render(stepped, 4800)));
                        c = Math.Min(c, Time(() => GraphRig.Render(rig.engine, 4800)));
                        b = Math.Min(b, Time(() => Render(smooth, 4800)));
                    }
                    double ns = 1e9 / 4800 / 8;
                    Report.Line("s1", $"filter {filter}: fixed {a * ns:F1} ns a note's sample, fixed and smooth {b * ns:F1}, graph {c * ns:F1}: {c / a:F2} and {c / b:F2} times");
                    Assert.That(c / a, Is.LessThan(1.5));
                }
                finally
                {
                    SubtractiveSynth.Destroy(stepped);
                    SubtractiveSynth.Destroy(smooth);
                }
            }
        }

        static double Time(Action work)
        {
            long t = Stopwatch.GetTimestamp();
            work();
            return (Stopwatch.GetTimestamp() - t) / (double)Stopwatch.Frequency;
        }
    }
}
