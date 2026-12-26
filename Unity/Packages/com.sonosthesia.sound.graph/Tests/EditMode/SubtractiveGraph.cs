// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M1 and M5): SubtractiveVoice drawn as a graph.

using Sonosthesia.Sound.Engine;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;

namespace Sonosthesia.Sound.Graph.Tests
{
    /// <summary>The subtractive synthesizer as a graph, from the values of a patch: one voice a note and no modulation slots.</summary>
    static class SubtractiveGraph
    {
        public static float[] Defaults()
        {
            var values = new float[SubtractiveParameters.Count];
            for (int p = 0; p < values.Length; p++) values[p] = SubtractiveParameters.Spec((P)p).defaultValue;
            return values;
        }

        /// <summary>A patch that uses every part of the voice.</summary>
        public static float[] Busy()
        {
            float[] v = Defaults();
            void Set(P p, float value) => v[(int)p] = value;
            Set(P.Osc1Shape, 0f);
            Set(P.Osc1Level, 0.6f);
            Set(P.Osc2Shape, 1f);
            Set(P.Osc2Level, 0.5f);
            Set(P.Osc2Semitones, -12f);
            Set(P.Osc2DetuneCents, 7f);
            Set(P.PulseWidth, 0.3f);
            Set(P.NoiseLevel, 0.05f);
            Set(P.CutoffHz, 900f);
            Set(P.Resonance, 0.4f);
            Set(P.FilterEnvOctaves, 3f);
            Set(P.FilterKeyTrack, 0.5f);
            Set(P.AmpAttack, 0.01f);
            Set(P.AmpDecay, 0.3f);
            Set(P.AmpSustain, 0.7f);
            Set(P.AmpRelease, 0.25f);
            Set(P.FilterAttack, 0.02f);
            Set(P.FilterDecay, 0.4f);
            Set(P.FilterSustain, 0.3f);
            Set(P.FilterRelease, 0.3f);
            Set(P.LfoRateHz, 5.5f);
            Set(P.LfoToPitchSemitones, 0.2f);
            Set(P.LfoToCutoffOctaves, 0.3f);
            Set(P.MasterGainDb, -12f);
            return v;
        }

        public static SoundGraphModel Of(float[] v)
        {
            float V(P p) => v[(int)p];
            var g = new SoundGraphModel { name = "Subtractive" };
            SoundGraphNode note = g.Add("Note"), lfo = g.Add("Modulator", "Lfo").Set("Rate", V(P.LfoRateHz));
            SoundGraphNode vibrato = Binary(g, "Times", "Vibrato", lfo["Out"], V(P.LfoToPitchSemitones));
            SoundGraphNode pitch = g.Add("Add", "Pitch");
            g.Connect(note["Pitch"], pitch["A"]).Connect(vibrato["Out"], pitch["B"]);

            SoundGraphNode osc1 = g.Add("Oscillator", "Osc1").Set("Shape", V(P.Osc1Shape)).Set("Width", V(P.PulseWidth));
            SoundGraphNode osc2 = g.Add("Oscillator", "Osc2").Set("Shape", V(P.Osc2Shape)).Set("Width", V(P.PulseWidth))
                .Set("Detune", V(P.Osc2Semitones) + 0.01f * V(P.Osc2DetuneCents));
            g.Connect(pitch["Out"], osc1["Pitch"]).Connect(pitch["Out"], osc2["Pitch"]);
            SoundGraphNode noise = g.Add("PlainNoise", "Noise");
            SoundGraphNode mix = g.Add("Mix").Set("LevelA", V(P.Osc1Level)).Set("LevelB", V(P.Osc2Level)).Set("LevelC", V(P.NoiseLevel));
            g.Connect(osc1["Out"], mix["A"]).Connect(osc2["Out"], mix["B"]).Connect(noise["Out"], mix["C"]);

            // Octaves: the envelope's, the LFO's and the key's.
            SoundGraphNode filterEnvelope = Adsr(g, "FilterEnvelope", v, P.FilterAttack, P.FilterDecay, P.FilterSustain, P.FilterRelease);
            SoundGraphNode byEnvelope = Binary(g, "Times", "ByEnvelope", filterEnvelope["Out"], V(P.FilterEnvOctaves));
            SoundGraphNode byLfo = Binary(g, "Times", "ByLfo", lfo["Out"], V(P.LfoToCutoffOctaves));
            SoundGraphNode byKey = g.Add("Scale", "ByKey").Set("InMin", 60f).Set("InMax", 72f).Set("OutMin", 0f).Set("OutMax", V(P.FilterKeyTrack));
            g.Connect(note["Pitch"], byKey["In"]);
            SoundGraphNode sum = g.Add("Add", "Sum1"), all = g.Add("Add", "Sum2");
            g.Connect(byEnvelope["Out"], sum["A"]).Connect(byLfo["Out"], sum["B"]).Connect(sum["Out"], all["A"]).Connect(byKey["Out"], all["B"]);
            SoundGraphNode cutoff = g.Add("Octaves", "Cutoff").Set("In", V(P.CutoffHz));
            g.Connect(all["Out"], cutoff["Shift"]);

            int type = (int)V(P.FilterType);
            SoundGraphNode filter = g.Add(type == 3 ? "PlainLadder" : "PlainFilter", "Filter").Set("Resonance", V(P.Resonance));
            if (type != 3) filter.Set("Response", type);
            g.Connect(mix["Out"], filter["In"]).Connect(cutoff["Out"], filter["Cutoff"]);

            SoundGraphNode ampEnvelope = Adsr(g, "AmpEnvelope", v, P.AmpAttack, P.AmpDecay, P.AmpSustain, P.AmpRelease);
            SoundGraphNode loudness = g.Add("Times", "Loudness"), amp = g.Add("Amp");
            g.Connect(ampEnvelope["Out"], loudness["A"]).Connect(note["Velocity"], loudness["B"]);
            g.Connect(filter["Out"], amp["In"]).Connect(loudness["Out"], amp["Gain"]);
            SoundGraphNode voices = g.Add("VoiceMix"), output = g.Add("Output");
            g.Connect(amp["Out"], voices["Left"]).Connect(voices["Left"], output["Left"]).Connect(voices["Right"], output["Right"]);
            return g;
        }

        static SoundGraphNode Binary(SoundGraphModel g, string type, string id, SoundGraphPort a, float b)
        {
            SoundGraphNode node = g.Add(type, id).Set("B", b);
            g.Connect(a, node["A"]);
            return node;
        }

        static SoundGraphNode Adsr(SoundGraphModel g, string id, float[] v, P attack, P decay, P sustain, P release) =>
            g.Add("Adsr", id).Set("Attack", v[(int)attack]).Set("Decay", v[(int)decay]).Set("Sustain", v[(int)sustain]).Set("Release", v[(int)release]);
    }
}
