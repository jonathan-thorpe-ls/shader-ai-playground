// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M10).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;

namespace Sonosthesia.Sound.Graph.Tests
{
    /// <summary>What the graph window needs of a program that plays: which edits are only numbers, where each output's value is, and how fast a graph is built.</summary>
    public sealed unsafe class GraphLiveTests
    {
        static SoundGraphModel Full()
        {
            SoundGraphModel g = Graphs.Instrument();
            SoundGraphNode cutoff = g.Add("Parameter", "Knob").Set("Name", "Cutoff").Set("Minimum", 50f).Set("Maximum", 8000f).Set("Default", 900f);
            SoundGraphNode own = g.Add("Parameter", "Own").Set("Name", "Colour").Set("PerNote", 1f).Set("Default", 0.25f), half = g.Add("Constant", "Half").Set("Value", 0.5f);
            SoundGraphNode filter = g.Add("PlainFilter"), times = g.Add("Times"), envelope = g.Add("Envelope").Set("Name", "Shape").Set("Points", "0 1; 0.1 0.5 hold; 0.1 0");
            g.Connect(g.Find("Oscillator")["Out"], filter["In"]).Connect(cutoff["Out"], filter["Cutoff"]).Connect(filter["Out"], g.Find("Amp")["In"]);
            g.Connect(own["Out"], times["A"]).Connect(half["Out"], times["B"]).Connect(times["Out"], filter["Resonance"]).Connect(envelope["Out"], g.Find("Oscillator")["Width"]);
            return g;
        }

        static IEnumerable<TestCaseData> Edits()
        {
            TestCaseData Case(string name, bool same, Action<SoundGraphModel> edit) => new TestCaseData(edit, same).SetName("OnlyNumbersLeaveTheShape: " + name);
            yield return Case("nothing", true, g => { });
            yield return Case("the value of an input", true, g => g.Find("Oscillator").Set("Detune", 7f));
            yield return Case("where a parameter starts", true, g => g.Find("Knob").Set("Default", 400f));
            yield return Case("a constant", true, g => g.Find("Half").Set("Value", 0.1f));
            yield return Case("the points of an envelope", true, g => g.Find("Envelope").Set("Points", "0 0; 0.2 1; 0.1 0"));
            yield return Case("the range of a parameter", false, g => g.Find("Knob").Set("Maximum", 9000f));
            yield return Case("the name of a parameter", false, g => g.Find("Knob").Set("Name", "Bright"));
            yield return Case("the name of an envelope", false, g => g.Find("Envelope").Set("Name", "Other"));
            yield return Case("a choice", false, g => g.Find("Oscillator").Set("Shape", 0f));
            yield return Case("a wire less", false, g => g.Disconnect(g.Find("Oscillator")["Width"]));
            yield return Case("a node more", false, g => g.Connect(g.Add("Constant")["Out"], g.Find("Oscillator")["Detune"]));
        }

        [TestCaseSource(nameof(Edits))]
        public void OnlyNumbersLeaveTheShape(Action<SoundGraphModel> edit, bool same)
        {
            SoundGraphModel other = Full();
            edit(other);
            Assert.That(GraphRig.Compile(Full()).SameShape(GraphRig.Compile(other)), Is.EqualTo(same));
        }

        [Test]
        public void EachOutputIsReadWhereItIs()
        {
            SoundGraphModel model = Full();
            using var rig = new GraphRig(model);
            Dictionary<string, GraphReading> places = GraphReadings.Of(model, rig.program);
            float Read(string port)
            {
                Assert.That(places.TryGetValue(port, out GraphReading at), Is.True, port + " has no place");
                Assert.That(rig.engine->TryRead(at, rig.engine->NewestVoice(), out float v), Is.True, port);
                return v;
            }
            Assert.That(rig.engine->NewestVoice(), Is.EqualTo(-1));
            Assert.That(rig.engine->TryRead(places["Adsr.Out"], -1, out _), Is.False, "there is no note");
            rig.engine->Watch(true);
            rig.On(0, 1, 40f, 0.5f).On(0.2, 2, 64f, 0.75f).Render(1.0);
            Assert.That((Read("Note.Pitch"), Read("Note.Velocity")), Is.EqualTo((64f, 0.75f)), "the newest note");
            Assert.That((Read("Knob.Out"), Read("Own.Out"), Read("Half.Out"), Read("Times.Out")), Is.EqualTo((900f, 0.25f, 0.5f, 0.125f)));
            Assert.That(Read("Envelope.Out"), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(Read("Adsr.Out"), Is.GreaterThan(0.5f));
            Assert.That(Read("Oscillator.Out"), Is.InRange(0.3f, 1.5f));
            Assert.That(Read("VoiceMix.Left"), Is.GreaterThan(0.01f));
            Assert.That(Read("Oscillator.Out"), Is.Zero, "a level is that since it was last read");
        }

        /// <summary>A level is of the sound itself: the sum of the notes is what is heard before the master gain.</summary>
        [Test]
        public void TheLevelOfTheNotesIsWhatIsHeard()
        {
            SoundGraphModel model = Graphs.Instrument();
            model.Find("VoiceMix").Set("Level", 0.25f);
            using var rig = new GraphRig(model);
            rig.engine->Initialise(GraphLayout.MasterGainDb, 0f);
            Dictionary<string, GraphReading> places = GraphReadings.Of(model, rig.program);
            rig.engine->Watch(true);
            // Notes that begin inside a block: their part of the sum has another place in it.
            (float[] left, float[] right) = rig.On(0.001, 1, 50f).On(0.0105, 2, 57f).Render(0.5);
            Assert.That(rig.engine->TryRead(places["VoiceMix.Left"], -1, out float l) && rig.engine->TryRead(places["VoiceMix.Right"], -1, out float r) ? (l, r) : default, Is.EqualTo((GraphRig.Peak(left), GraphRig.Peak(right))));
        }

        /// <summary>Whatever makes a sound or a value, in a note or after them, has a place for every output that is heard.</summary>
        [Test]
        public void EveryNodeOfAProgramHasItsPlaces([Values] bool inNote)
        {
            foreach (SoundNodeInfo info in SoundNodeCatalogue.All.Where(i => i.MakesAudio && i.inputs.Any(p => p.kind == PortKind.Audio) && i.op != GraphOp.VoiceMix))
            {
                SoundGraphModel model = Graphs.Around(info.id, inNote);
                SoundGraphBuild build = SoundGraphBuilder.Build(model);
                if (!build.Succeeded) continue;
                Dictionary<string, GraphReading> places = GraphReadings.Of(model, build.program);
                foreach (NodePortInfo port in info.outputs) Assert.That(places.ContainsKey("Subject." + port.id), Is.True, info.id + "." + port.id);
                foreach (KeyValuePair<string, GraphReading> p in places)
                {
                    int count = p.Value.kind switch
                    {
                        GraphReadingKind.Shared => build.program.cells.Length + build.program.sharedControls,
                        GraphReadingKind.Note => build.program.voiceControls,
                        GraphReadingKind.NoteLevel => 2 * build.program.voiceSounds,
                        _ => 2 * build.program.sharedSounds
                    };
                    Assert.That(p.Value.at, Is.InRange(0, count - 1), info.id + ": " + p.Key);
                }
            }
        }

        [Test]
        public void WatchingChangesNoSample()
        {
            using var plain = new GraphRig(Full());
            using var watched = new GraphRig(Full());
            watched.engine->Watch(true);
            var a = plain.On(0, 1, 50f).Off(0.4, 1).Render(0.6);
            var b = watched.On(0, 1, 50f).Off(0.4, 1).Render(0.6);
            Assert.That(b.left, Is.EqualTo(a.left));
            Assert.That(b.right, Is.EqualTo(a.right));
        }

        /// <summary>A graph of a size: chains of noise and filters under one envelope, each value moved by a modulator.</summary>
        public static SoundGraphModel OfSize(int nodes)
        {
            SoundGraphModel g = Graphs.Instrument();
            SoundGraphPort last = g.Find("Oscillator")["Out"];
            while (g.nodes.Count + 3 <= nodes)
            {
                SoundGraphNode lfo = g.Add("Modulator"), scale = g.Add("Octaves").Set("In", 1500f), filter = g.Add("PlainFilter");
                g.Connect(lfo["Out"], scale["Shift"]).Connect(scale["Out"], filter["Cutoff"]).Connect(last, filter["In"]);
                last = filter["Out"];
            }
            return g.Connect(last, g.Find("Amp")["In"]);
        }

        /// <summary>Plan §7: 200 nodes in 50 ms; the best of several, since the first compiles the code.</summary>
        [Test, Explicit, Category("SoundPerformance")]
        public void TimeToBuild([Values(50, 200)] int nodes)
        {
            SoundGraphModel model = OfSize(nodes);
            double best = double.MaxValue, first = 0;
            for (int i = 0; i < 20; i++)
            {
                var clock = Stopwatch.StartNew();
                SoundGraphBuild build = SoundGraphBuilder.Build(model);
                double ms = clock.Elapsed.TotalMilliseconds;
                Assert.That(build.Succeeded, Is.True, build.Text);
                if (i == 0) first = ms;
                best = Math.Min(best, ms);
            }
            Report.Line("live", $"build of {model.nodes.Count} nodes: first {first:F2} ms, best {best:F2} ms");
            Assert.That(best, Is.LessThan(50.0));
        }
    }
}
