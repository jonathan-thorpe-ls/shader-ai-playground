// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M2).

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Sonosthesia.Sound.Graph.Tests
{
    /// <summary>What the builder refuses, with the node and the words it says it with, and what it makes.</summary>
    public class GraphBuilderTests
    {
        static SoundGraphModel With(SoundGraphModel g, Action<SoundGraphModel> change)
        {
            change(g);
            return g;
        }

        static IEnumerable<TestCaseData> Refused()
        {
            TestCaseData Case(string name, SoundGraphModel g, string node, string words) => new TestCaseData(g, node, words).SetName("Refuses_" + name);
            SoundGraphModel I(Action<SoundGraphModel> change) => With(Graphs.Instrument(), change);
            SoundGraphModel D(Action<SoundGraphModel> change) => With(Graphs.Drone(), change);
            SoundGraphModel E(Action<SoundGraphModel> change) => With(Graphs.Effect(), change);

            yield return Case("ANodeWithNoId", D(g => g.nodes.Add(new SoundGraphNode { type = "Mix" })), null, "a node has no id");
            yield return Case("TwoNodesOfOneId", D(g => g.nodes.Add(new SoundGraphNode { id = "Output", type = "Mix" })), "Output", "two nodes have this id");
            yield return Case("ATypeThatIsNone", D(g => g.Add("Flute")), "Flute", "no node of the type \"Flute\"");
            yield return Case("AWireFromNowhere", D(g => g.wires.Add(new SoundGraphWire { from = new SoundGraphPort { node = "Gone", port = "Out" }, to = g.Find("Output")["Right"] })), null, "has an end that does not exist");
            yield return Case("AnOutputThatIsNone", D(g => g.Connect(g.Find("Oscillator")["Side"], g.Find("Output")["Right"])), "Oscillator", "no output of this name");
            yield return Case("AnInputThatIsNone", D(g => g.Connect(g.Find("Oscillator")["Out"], g.Find("Output")["Middle"])), "Output", "no input of this name");
            yield return Case("SoundIntoAValue", D(g => g.Connect(g.Find("Oscillator")["Out"], g.Add("Oscillator", "Second")["Pitch"])), "Second", "a Follower turns a sound into a value");
            yield return Case("AValueIntoSound", D(g => g.Connect(g.Add("Constant")["Out"], g.Find("Output")["Right"])), "Output", "a To Audio turns a value into a sound");
            yield return Case("AValueIntoAGate", I(g => g.Connect(g.Add("Constant")["Out"], g.Find("Adsr")["Gate"])), "Adsr", "a Compare turns a value into a gate");
            yield return Case("AGateIntoAValue", I(g => g.Connect(g.Find("Note")["Gate"], g.Find("Amp")["Gain"])), "Amp", "an Envelope turns a gate into a value");
            yield return Case("TwoWiresIntoOneInput", D(g => g.wires.Add(new SoundGraphWire { from = g.Add("PlainNoise")["Out"], to = g.Find("Output")["Left"] })), "Output", "two wires reach it: add them first, with a Mix");
            yield return Case("AnOptionOutOfRange", D(g => g.Find("Oscillator").Set("Shape", 9f)), "Oscillator", "is not one of its values");
            yield return Case("HalfAChoice", D(g => g.Find("Oscillator").Set("Shape", 1.5f)), "Oscillator", "is not one of its values");
            yield return Case("AValueOutOfRange", D(g => g.Find("Oscillator").Set("Width", 2f)), "Oscillator", "is outside its range, 0.01 to 0.99");
            yield return Case("NotANumber", D(g => g.Find("Oscillator").Set("Width", float.NaN)), "Oscillator", "is outside its range");
            yield return Case("AValueThatIsNone", D(g => g.Find("Oscillator").Set("Colour", 1f)), "Oscillator", "no value of this name");
            yield return Case("ATextThatIsNone", D(g => g.Find("Oscillator").Set("Colour", "red")), "Oscillator", "no text of this name");
            yield return Case("NoOutput", D(g => g.nodes.RemoveAll(n => n.type == "Output")), null, "");
            yield return Case("TwoOutputs", D(g => g.Connect(g.Find("Oscillator")["Out"], g.Add("Output", "Second")["Left"])), "Second", "another Output");
            yield return Case("TwoAudioIns", E(g => g.Add("AudioIn", "Second")), "Second", "another Audio In");
            yield return Case("TwoModes", I(g => { g.Add("Mode"); g.Add("Mode", "Second"); }), "Second", "another Mode");
            yield return Case("NothingFed", D(g => g.Connect(g.Add("Amp")["Out"], g.Find("Output")["Left"])), "Amp", "nothing feeds it");
            yield return Case("NotesInAnEffect", E(g => g.Connect(g.Find("AudioIn")["Left"], g.Add("VoiceMix")["Left"]).Connect(g.Find("VoiceMix")["Left"], g.Find("Output")["Left"])), "VoiceMix", "an effect has no notes");
            yield return Case("NotesNeverAdded", D(g => g.Connect(g.Add("Note")["Pitch"], g.Find("Oscillator")["Pitch"])), "Note", "no Voice Mix adds the notes together");
            yield return Case("AParameterWithNoName", D(g => g.Connect(g.Add("Parameter")["Out"], g.Find("Oscillator")["Width"])), "Parameter", "a parameter needs a name");
            yield return Case("TwoParametersOfOneName", D(g =>
            {
                g.Connect(g.Add("Parameter", "P1").Set("Name", "Width")["Out"], g.Find("Oscillator")["Width"]);
                g.Connect(g.Add("Parameter", "P2").Set("Name", "Width")["Out"], g.Find("Oscillator")["Detune"]);
            }), "P2", "\"Width\" is already the name of P1");
            yield return Case("ANameWithAFullStop", D(g => g.Connect(g.Add("Parameter").Set("Name", "Master.GainDb")["Out"], g.Find("Oscillator")["Width"])), "Parameter", "a name has no full stop");
            yield return Case("ARangeUpsideDown", D(g => g.Connect(g.Add("Parameter").Set("Name", "W").Set("Minimum", 1f).Set("Maximum", 0f)["Out"], g.Find("Oscillator")["Width"])), "Parameter", "the maximum must be above the minimum");
            yield return Case("ADefaultOutOfRange", D(g => g.Connect(g.Add("Parameter").Set("Name", "W").Set("Default", 3f)["Out"], g.Find("Oscillator")["Width"])), "Parameter", "the default is outside the range");
            yield return Case("AnExponentialFromZero", D(g => g.Connect(g.Add("Parameter").Set("Name", "W").Set("Taper", (float)Sonosthesia.Sound.Engine.ParamTaper.Exponential)["Out"], g.Find("Oscillator")["Width"])), "Parameter", "needs a minimum above 0");
            yield return Case("TooManyPerNote", I(g =>
            {
                SoundGraphPort sum = g.Add("Constant")["Out"];
                for (int k = 0; k <= GraphLayout.MaxPerNote; k++)
                {
                    SoundGraphNode add = g.Add("Add", "Add" + k);
                    g.Connect(sum, add["A"]).Connect(g.Add("Parameter", "P" + k).Set("Name", "P" + k).Set("PerNote", 1f)["Out"], add["B"]);
                    sum = add["Out"];
                }
                g.Connect(sum, g.Find("Oscillator")["Detune"]);
            }), null, "parameters are per note, and a graph can have " + GraphLayout.MaxPerNote);
            yield return Case("ANotePastTheVoiceMix", I(g => g.Connect(g.Find("VoiceMix")["Left"], g.Add("Amp", "Late")["In"]).Connect(g.Find("Note")["Velocity"], g.Find("Late")["Gain"]).Connect(g.Find("Late")["Out"], g.Find("Output")["Left"])), "Late", "do this before the Voice Mix");
            yield return Case("ANotesSoundPastTheVoiceMix", I(g => g.Connect(g.Find("Oscillator")["Out"], g.Find("Output")["Left"])), "Output", "let it go through a Voice Mix");
            yield return Case("TheSumIntoANote", I(g => g.Connect(g.Find("Oscillator")["Out"], g.Add("Mix")["A"]).Connect(g.Find("VoiceMix")["Right"], g.Find("Mix")["B"]).Connect(g.Find("Mix")["Out"], g.Find("Amp")["In"])), "Mix", "");
            yield return Case("ALoopOfValues", D(g => g.Connect(g.Add("Add", "A")["Out"], g.Add("Add", "B")["A"]).Connect(g.Find("B")["Out"], g.Find("A")["A"]).Connect(g.Find("B")["Out"], g.Find("Oscillator")["Detune"])), "A", "it is in a loop: A, B. Values cannot go round");
            yield return Case("ALoopOfSound", D(g => g.Connect(g.Find("Oscillator")["Out"], g.Add("Mix")["A"]).Connect(g.Find("Mix")["Out"], g.Add("Amp")["In"]).Connect(g.Find("Amp")["Out"], g.Find("Mix")["B"]).Connect(g.Find("Mix")["Out"], g.Find("Output")["Left"])), "Mix", "A loop of sound goes through a Feedback");
            yield return Case("AnEnvelopeThatIsNone", I(g => g.Connect(g.Add("Envelope").Set("Points", "0 0; up")["Out"], g.Find("Amp")["Gain"])), "Envelope", "this is not an envelope");
            yield return Case("StepsThatAreNone", D(g => g.Connect(g.Add("Modulator").Set("Kind", 1f).Set("Steps", "1 two")["Out"], g.Find("Oscillator")["Detune"])), "Modulator", "these are not steps");
            yield return Case("MoreThanTheMemory", I(g =>
            {
                SoundGraphPort sound = g.Find("Oscillator")["Out"];
                for (int k = 0; k < 6; k++)
                {
                    SoundGraphNode line = g.Add("DelayLine", "Line" + k).Set("Longest", 4f);
                    g.Connect(sound, line["In"]);
                    sound = line["Out"];
                }
                g.Connect(sound, g.Find("Amp")["In"]);
            }), null, "MB, and can have 32");
        }

        [TestCaseSource(nameof(Refused))]
        public void Refuses(SoundGraphModel graph, string node, string words)
        {
            SoundGraphBuild build = SoundGraphBuilder.Build(graph);
            Assert.That(build.program, Is.Null);
            Assert.That(build.messages.Any(m => m.isError && m.node == node && m.text.Contains(words)), Is.True, "expected " + (node ?? "the graph") + ": " + words + "\nsaid:\n" + build.Text);
        }

        [Test]
        public void TheGraphsTheyStartFromAreGood()
        {
            Assert.That(GraphRig.Compile(Graphs.Instrument()).kind, Is.EqualTo(SoundGraphKind.Instrument));
            Assert.That(GraphRig.Compile(Graphs.Drone()).kind, Is.EqualTo(SoundGraphKind.Drone));
            Assert.That(GraphRig.Compile(Graphs.Effect()).kind, Is.EqualTo(SoundGraphKind.Effect));
        }

        [Test]
        public void WhatReachesNoOutputIsLeftOutWithAWarning()
        {
            SoundGraphModel g = Graphs.Drone();
            g.Add("Reverb", "Idle");
            SoundGraphBuild build = SoundGraphBuilder.Build(g);
            Assert.That(build.Succeeded, Is.True);
            Assert.That(build.messages.Any(m => !m.isError && m.node == "Idle"), Is.True);
            Assert.That(build.program.sharedOps.Any(o => o.code == GraphOp.Effect), Is.False);
        }

        [Test]
        public void AFreeModulatorIsSharedAndOneResetByTheNoteIsNot()
        {
            SoundGraphModel g = Graphs.Instrument();
            g.Connect(g.Add("Modulator")["Out"], g.Find("Oscillator")["Detune"]);
            Assert.That(GraphRig.Compile(g).sharedOps.Any(o => o.code == GraphOp.Modulator), Is.True);
            g.Connect(g.Find("Note")["Gate"], g.Find("Modulator")["Reset"]);
            Assert.That(GraphRig.Compile(g).voiceOps.Any(o => o.code == GraphOp.Modulator), Is.True);
        }

        [Test]
        public void ALongChainUsesItsBuffersAgain()
        {
            SoundGraphModel g = Graphs.Instrument();
            SoundGraphPort sound = g.Find("Oscillator")["Out"];
            for (int k = 0; k < 40; k++)
            {
                SoundGraphNode filter = g.Add("PlainFilter", "F" + k);
                g.Connect(sound, filter["In"]);
                sound = filter["Out"];
            }
            g.Connect(sound, g.Find("Amp")["In"]);
            Assert.That(GraphRig.Compile(g).voiceBuffers, Is.LessThanOrEqualTo(3));
        }

        [Test]
        public void TheSameGraphMakesTheSameProgram()
        {
            string Json() => UnityEngine.JsonUtility.ToJson(GraphRig.Compile(SubtractiveGraph.Of(SubtractiveGraph.Busy())));
            Assert.That(Json(), Is.EqualTo(Json()));
        }
    }

}
