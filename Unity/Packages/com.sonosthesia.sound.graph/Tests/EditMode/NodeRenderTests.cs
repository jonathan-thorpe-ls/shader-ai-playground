// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M3 and M4).

using System;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;

namespace Sonosthesia.Sound.Graph.Tests
{
    /// <summary>Every node that makes or takes sound, in a note and after the notes.</summary>
    public unsafe class NodeRenderTests
    {
        static bool Tested(SoundNodeInfo n) => n.MakesAudio && n.op != GraphOp.VoiceMix && n.op != GraphOp.AudioIn;
        static string[] Sounding() => SoundNodeCatalogue.All.Where(Tested).Select(n => n.id).ToArray();
        static string[] Shared() => SoundNodeCatalogue.All.Where(n => Tested(n) && n.inputs.Any(p => p.kind == PortKind.Audio && !p.modulates)).Select(n => n.id).ToArray();

        static (float[] left, float[] right) Play(SoundProgram program, int block)
        {
            using var rig = new GraphRig(program);
            rig.On(0.0011, 1, 48).On(0.05, 2, 67, 0.7f).Off(0.5, 1).Off(0.55, 2);
            return rig.Render(0.7, block);
        }

        static void Check(SoundGraphModel graph, bool heard)
        {
            SoundProgram program = GraphRig.Compile(graph);
            (float[] left, float[] right) = Play(program, 256);
            Assert.That(left.All(float.IsFinite) && right.All(float.IsFinite), Is.True, "not finite");
            if (heard) Assert.That(GraphRig.Peak(left), Is.GreaterThan(1e-4f), "silent");
            foreach (int block in new[] { 37, 64, 1024 })
            {
                (float[] l, float[] r) = Play(program, block);
                Assert.That(l, Is.EqualTo(left), "in blocks of " + block);
                Assert.That(r, Is.EqualTo(right), "in blocks of " + block);
            }
        }

        /// <summary>Those that read a table or a sample have none here: what they must do is stay finite.</summary>
        static bool Reads(string type) => SoundNodeCatalogue.Of(type).options.Any(o => o.kind == NodeOptionKind.Table || o.kind == NodeOptionKind.Sample);
        static bool Heard(string type) => !Reads(type) && type != "ToAudio";

        [TestCaseSource(nameof(Sounding))]
        public void InANote(string type) => Check(Graphs.Around(type, true), Heard(type));

        [TestCaseSource(nameof(Shared))]
        public void AfterTheNotes(string type) => Check(Graphs.Around(type, false), Heard(type));
    }
}
