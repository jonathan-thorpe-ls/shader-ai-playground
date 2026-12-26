// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M12), on the pattern of SemiModularPlayer.cs.

using System;
using System.Collections.Generic;
using System.Linq;
using Sonosthesia.Sound.Editor;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Sound.Unity;

namespace Sonosthesia.Sound.Graph.Editor
{
    /// <summary>
    /// A graph with a patch on it, offline and as its component would start it: the patch's values and
    /// envelopes, the tables and samples of the sets, the limiter on. For the bounce, the checks of the
    /// factory graphs and what they cost.
    /// </summary>
    public sealed unsafe class SoundGraphPlayer : IDisposable
    {
        public readonly SoundProgram program;
        /// <summary>What the patch names and the graph has not, or gives a value that it cannot take.</summary>
        public readonly IReadOnlyList<string> problems;
        readonly GraphBank _bank;

        public SoundGraphPlayer(SoundProgram program, SynthPatch patch, WavetableSet tables, SampleSet samples, uint seed = PatchRenderer.Seed)
        {
            this.program = program;
            var told = new List<string>();
            var s = new GraphSetting { program = program, values = program.cells.Select(c => c.value).ToArray(), shapes = new EnvelopeShape[program.envelopes.Length], tables = tables, samples = samples, serial = 1 };
            foreach (PatchEntry e in patch?.entries ?? new List<PatchEntry>())
            {
                int cell = e.id == GraphHost.MasterGainId ? GraphLayout.MasterGainDb : e.id == GraphHost.TempoId ? GraphLayout.Tempo : CellOf(e.id);
                if (cell < 0) told.Add("no parameter " + e.id);
                else
                {
                    s.values[cell] = program.cells[cell].Spec.Clamp(e.value);
                    if (s.values[cell] != e.value) told.Add(e.id + " cannot be " + e.value);
                }
            }
            foreach (PatchText t in patch?.texts ?? new List<PatchText>())
                if (!program.envelopes.Any(e => e.name == t.id)) told.Add("no envelope " + t.id);
            for (int k = 0; k < s.shapes.Length; k++)
            {
                SoundEnvelope e = program.envelopes[k];
                string text = e.name.Length > 0 && patch != null && patch.TryGetText(e.name, out string own) ? own : e.text;
                if (!EnvelopeText.TryParse(text, out s.shapes[k], out string problem)) told.Add("envelope " + e.name + ": " + problem);
            }
            foreach (string t in program.tables) if (tables == null || tables.Find(t) == null) told.Add("no wavetable " + t);
            foreach (string t in program.samples) if (samples == null || samples.IndexOf(t) < 0) told.Add("no sample " + t);
            problems = told;
            _bank = new GraphBank(s, PatchRenderer.SampleRate, seed);
        }

        /// <summary>The cell of a parameter, -1 when there is none of that name.</summary>
        public int CellOf(string parameter)
        {
            int at = program.FindParameter(parameter);
            return at < 0 ? -1 : program.parameters[at].cell;
        }

        public long LimitedFrames => _bank.engine->LimitedFrames;
        public int ActiveVoices => _bank.engine->ActiveVoices;
        public float Value(int cell) => _bank.engine->Value(cell);

        /// <summary>Plays on from where it is, in place: what the arrays hold is what an effect is given. The events' times are frames of the engine.</summary>
        public void Render(IEnumerable<SynthEvent> events, float[] left, float[] right, int block = PatchRenderer.HostBlock)
        {
            List<SynthEvent> inOrder = (events ?? Enumerable.Empty<SynthEvent>()).OrderBy(e => e.time).ToList();
            int next = 0;
            long from = _bank.engine->Frame;
            fixed (float* l = left, r = right)
                for (int done = 0; done < left.Length;)
                {
                    int n = Math.Min(block, left.Length - done);
                    while (next < inOrder.Count && inOrder[next].time < from + done + n) _bank.engine->Enqueue(inOrder[next++]);
                    GraphEngineBurst.Render(_bank.engine, l + done, r + done, n);
                    done += n;
                }
        }

        public void Dispose()
        {
            GraphEngine.Destroy(_bank.engine);
            _bank.Release();
        }

        /// <summary>A phrase from the start of a new player, described. An effect is given <see cref="Beat"/> first; a drone needs nothing.</summary>
        public static PatchRender Play(SoundProgram program, SynthPatch patch, WavetableSet tables, SampleSet samples, Phrase phrase, IEnumerable<SynthEvent> also = null)
        {
            using var player = new SoundGraphPlayer(program, patch, tables, samples);
            bool notes = program.kind == SoundGraphKind.Instrument;
            float[] left = program.kind == SoundGraphKind.Effect ? Beat(phrase.frames) : new float[phrase.frames], right = (float[])left.Clone();
            IEnumerable<SynthEvent> events = notes ? phrase.Events() : Enumerable.Empty<SynthEvent>();
            player.Render(also == null ? events : events.Concat(also), left, right);
            return new PatchRender
            {
                phrase = phrase.name, left = left, right = right, limitedFrames = player.LimitedFrames,
                description = SoundDescriptors.Describe(left, right, notes ? phrase.notes : null, PatchRenderer.SampleRate, player.LimitedFrames)
            };
        }

        /// <summary>What an effect is tried with: a chord of saws with a gap in every fourth second and a beat, at an instrument's level, for the first eight seconds.</summary>
        public static float[] Beat(int frames, double seconds = 8)
        {
            const double Sr = PatchRenderer.SampleRate;
            var x = new float[frames];
            uint seed = 7;
            for (int i = 0; i < Math.Min(frames, (int)(seconds * Sr)); i++)
            {
                double t = i / Sr, beat = t * 2 % 1, chord = 0;
                foreach (double hz in new[] { 130.8, 196.0, 311.1 }) chord += 0.09 * (2 * (hz * t % 1) - 1);
                seed ^= seed << 13;
                seed ^= seed >> 17;
                seed ^= seed << 5;
                x[i] = (float)(chord * (t % 4 < 3 ? 1 : 0) + 0.25 * Math.Exp(-beat * 18) * ((seed >> 8) * (2.0 / 16777216) - 1));
            }
            return x;
        }
    }
}
