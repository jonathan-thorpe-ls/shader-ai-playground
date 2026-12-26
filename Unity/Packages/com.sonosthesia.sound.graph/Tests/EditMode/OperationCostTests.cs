// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M1 and M5).

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;

namespace Sonosthesia.Sound.Graph.Tests
{
    /// <summary>What each node costs a note's sample: it is put twice in a chain that has everything else already, and the difference halved.</summary>
    [Explicit("a measurement"), Category("SoundPerformance")]
    public unsafe class OperationCostTests
    {
        static readonly int[] Chord = { 36, 43, 48, 52, 55, 60, 64, 72 };

        /// <summary>Two copies of a node between a noise and the Voice Mix; none when it is null.</summary>
        static SoundGraphModel Chain(SoundNodeInfo type)
        {
            var g = new SoundGraphModel { name = type?.id ?? "nothing" };
            SoundGraphNode noise = g.Add("PlainNoise"), envelope = g.Add("Adsr"), sum = g.Add("Mix"), amp = g.Add("Amp"), voices = g.Add("VoiceMix"), output = g.Add("Output");
            SoundGraphPort sound = noise["Out"];
            g.Connect(envelope["Out"], amp["Gain"]).Connect(sum["Out"], amp["In"]).Connect(amp["Out"], voices["Left"]);
            g.Connect(voices["Left"], output["Left"]).Connect(voices["Right"], output["Right"]);
            if (type != null)
                for (int k = 0; k < 2; k++)
                {
                    SoundGraphNode node = g.Add(type.id, "Subject" + k);
                    bool fed = false;
                    foreach (NodePortInfo input in type.inputs)
                        if (input.kind == PortKind.Audio && !input.modulates)
                        {
                            g.Connect(sound, node[input.id]);
                            fed = true;
                        }
                    if (fed) sound = node[type.outputs[0].id];
                    else g.Connect(node[type.outputs[0].id], sum[k == 0 ? "B" : "C"]);
                }
            g.Connect(sound, sum["A"]);
            return g;
        }

        static double Least(GraphEngine* e, int runs = 150)
        {
            double least = double.MaxValue;
            for (int run = 0; run < runs; run++)
            {
                long t = Stopwatch.GetTimestamp();
                GraphRig.Render(e, 2400);
                least = Math.Min(least, (Stopwatch.GetTimestamp() - t) / (double)Stopwatch.Frequency);
            }
            return least * 1e9 / 2400 / 8;
        }

        static double Cost(SoundNodeInfo type)
        {
            using var rig = new GraphRig(Chain(type));
            for (int k = 0; k < 8; k++) rig.On(0, k, Chord[k]);
            return Least(rig.engine);
        }

        [Test]
        public void TheCostCard()
        {
            File.Delete("Temp/SoundGraph/costs.txt");
            double nothing = Cost(null);
            Report.Line("costs", $"nothing\t{nothing:F2}");
            foreach (SoundNodeInfo type in SoundNodeCatalogue.All.Where(t => t.MakesAudio && t.op != GraphOp.VoiceMix && t.op != GraphOp.AudioIn && t.op != GraphOp.Output && t.op != GraphOp.FeedbackRead))
                Report.Line("costs", $"{type.id}\t{(Cost(type) - nothing) / 2:F2}");
        }
    }
}
