// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M2 to M5).

using Sonosthesia.Sound.Engine;

namespace Sonosthesia.Sound.Graph.Tests
{
    /// <summary>The small graphs that several tests start from.</summary>
    public static class Graphs
    {
        /// <summary>A sine for each note under an envelope: <c>Note</c>, <c>Oscillator</c>, <c>Adsr</c>, <c>Amp</c>, <c>VoiceMix</c>, <c>Output</c>.</summary>
        public static SoundGraphModel Instrument(float shape = 3f)
        {
            var g = new SoundGraphModel { name = "Instrument" };
            SoundGraphNode note = g.Add("Note"), osc = g.Add("Oscillator").Set("Shape", shape), adsr = g.Add("Adsr").Set("Sustain", 1f).Set("Release", 0.05f);
            SoundGraphNode amp = g.Add("Amp"), voices = g.Add("VoiceMix"), output = g.Add("Output");
            g.Connect(note["Pitch"], osc["Pitch"]).Connect(osc["Out"], amp["In"]).Connect(adsr["Out"], amp["Gain"]).Connect(amp["Out"], voices["Left"]);
            g.Connect(voices["Left"], output["Left"]).Connect(voices["Right"], output["Right"]);
            return g;
        }

        /// <summary>A sound that goes on with no notes: <c>Oscillator</c>, <c>Output</c>.</summary>
        public static SoundGraphModel Drone(float shape = 3f)
        {
            var g = new SoundGraphModel { name = "Drone" };
            SoundGraphNode osc = g.Add("Oscillator").Set("Shape", shape), output = g.Add("Output");
            return g.Connect(osc["Out"], output["Left"]);
        }

        /// <summary>What passes through untouched: <c>AudioIn</c>, <c>Output</c>.</summary>
        public static SoundGraphModel Effect()
        {
            var g = new SoundGraphModel { name = "Effect" };
            SoundGraphNode input = g.Add("AudioIn"), output = g.Add("Output");
            return g.Connect(input["Left"], output["Left"]).Connect(input["Right"], output["Right"]);
        }

        /// <summary>
        /// One node with every sound it takes fed, between a noise and what is heard: in a note, or
        /// after the notes. Its values are its defaults, and an effect or insert is heard alone.
        /// </summary>
        public static SoundGraphModel Around(string type, bool inNote)
        {
            SoundNodeInfo info = SoundNodeCatalogue.Of(type);
            var g = new SoundGraphModel { name = type };
            SoundGraphNode noise = g.Add("PlainNoise"), envelope = g.Add("Adsr").Set("Release", 0.1f), amp = g.Add("Amp"), voices = g.Add("VoiceMix"), output = g.Add("Output");
            SoundGraphNode node = g.Add(type, "Subject"), osc = g.Add("Oscillator", "Extra");
            SoundGraphPort source = inNote ? noise["Out"] : voices["Left"];
            foreach (NodePortInfo input in info.inputs)
                if (input.kind == PortKind.Audio) g.Connect(input.modulates ? osc["Out"] : source, node[input.id]);
            if (info.Input("Mix") >= 0) node.Set("Mix", 1f);
            if (info.Input("ModAmount") >= 0) node.Set("ModAmount", 0.3f);
            SoundGraphPort last = node[info.outputs[0].id];
            g.Connect(envelope["Out"], amp["Gain"]).Connect(inNote ? last : noise["Out"], amp["In"]).Connect(amp["Out"], voices["Left"]);
            g.Connect(inNote ? voices["Left"] : last, output["Left"]);
            string second = info.outputs.FindAll(p => p.kind == PortKind.Audio).Count > 1 ? info.outputs[1].id : null;
            if (!inNote && second != null) g.Connect(node[second], output["Right"]);
            return g;
        }
    }
}
