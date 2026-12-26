// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M1 to M5).

using System;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;

namespace Sonosthesia.Sound.Graph.Tests
{
    /// <summary>A graph built, run and rendered offline, by the compiled code the audio thread runs.</summary>
    public sealed unsafe class GraphRig : IDisposable
    {
        public const float SampleRate = 48000f;

        public readonly SoundProgram program;
        public GraphEngine* engine;

        public GraphRig(SoundGraphModel model, uint seed = 1, float sampleRate = SampleRate) : this(Compile(model), seed, sampleRate) { }

        public GraphRig(SoundProgram program, uint seed = 1, float sampleRate = SampleRate)
        {
            this.program = program;
            engine = GraphEngine.Create(program, sampleRate, seed);
        }

        public void Dispose()
        {
            GraphEngine.Destroy(engine);
            engine = null;
        }

        public static SoundProgram Compile(SoundGraphModel model)
        {
            SoundGraphBuild build = SoundGraphBuilder.Build(model);
            Assert.That(build.Succeeded, Is.True, model.name + ": " + build.Text);
            return build.program;
        }

        /// <summary>What the builder says of a graph that must not pass: its errors, one a line.</summary>
        public static string Errors(SoundGraphModel model)
        {
            SoundGraphBuild build = SoundGraphBuilder.Build(model);
            Assert.That(build.Succeeded, Is.False, "the graph was built");
            return string.Join("\n", build.messages.Where(m => m.isError).Select(m => m.ToString()));
        }

        public GraphRig On(double seconds, int id, float pitch, float velocity = 1f)
        {
            engine->Enqueue(SynthEvent.NoteOn((long)(seconds * SampleRate), id, pitch, velocity));
            return this;
        }

        public GraphRig Off(double seconds, int id)
        {
            engine->Enqueue(SynthEvent.NoteOff((long)(seconds * SampleRate), id));
            return this;
        }

        /// <summary>Both channels, in host blocks of a size.</summary>
        public (float[] left, float[] right) Render(double seconds, int block = 256) => Render(engine, (int)(seconds * SampleRate), block);

        public static (float[] left, float[] right) Render(GraphEngine* engine, int frames, int block = 256, float[] inLeft = null, float[] inRight = null)
        {
            var left = new float[frames];
            var right = new float[frames];
            if (inLeft != null) Array.Copy(inLeft, left, frames);
            if (inLeft != null) Array.Copy(inRight ?? inLeft, right, frames);
            fixed (float* l = left, r = right)
                for (int done = 0; done < frames; done += block) GraphEngineBurst.Render(engine, l + done, r + done, Math.Min(block, frames - done));
            return (left, right);
        }

        public static float Peak(float[] x, int from = 0, int to = int.MaxValue)
        {
            float peak = 0f;
            for (int i = from; i < Math.Min(to, x.Length); i++) peak = Math.Max(peak, Math.Abs(x[i]));
            return peak;
        }

        /// <summary>The largest difference, in dB below the louder sound's peak.</summary>
        public static double DifferenceDb(float[] a, float[] b)
        {
            double worst = 0;
            for (int i = 0; i < a.Length; i++) worst = Math.Max(worst, Math.Abs((double)a[i] - b[i]));
            return 20.0 * Math.Log10(Math.Max(1e-12, worst) / Math.Max(1e-9, Math.Max(Peak(a), Peak(b))));
        }
    }
}
