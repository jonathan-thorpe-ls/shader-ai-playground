// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M6).

using System;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.Graph.PlayTests
{
    /// <summary>The graphs and components the host's tests share.</summary>
    static class HostGraphs
    {
        /// <summary>
        /// A saw through a filter under a named envelope. Parameters: <c>Cutoff</c> (per note, by
        /// octaves), <c>Loudness</c> (per note), <c>ModWheel</c>, which detunes. Envelope: <c>Level</c>.
        /// </summary>
        public static SoundGraphModel Instrument(float shape = 0f, float cutoff = 2000f)
        {
            var g = new SoundGraphModel { name = "Host" };
            SoundGraphNode osc = g.Add("Oscillator").Set("Shape", shape), filter = g.Add("PlainFilter"), amp = g.Add("Amp"), voices = g.Add("VoiceMix"), output = g.Add("Output");
            SoundGraphNode cut = g.Add("Parameter", "CutoffKnob").Set("Name", "Cutoff").Set("Group", "Filter").Set("Minimum", 50f).Set("Maximum", 12000f).Set("Default", cutoff)
                .Set("Unit", (float)ParamUnit.Hz).Set("Taper", (float)ParamTaper.Exponential).Set("PerNote", 1f);
            SoundGraphNode loud = g.Add("Parameter", "LoudKnob").Set("Name", "Loudness").Set("Default", 0.3f).Set("PerNote", 1f);
            SoundGraphNode wheel = g.Add("Parameter", "Wheel").Set("Name", "ModWheel").Set("Default", 0f);
            SoundGraphNode envelope = g.Add("Envelope").Set("Name", "Level").Set("Points", "0 0; 0.01 1; 0.2 0.7 hold; 0.1 0"), times = g.Add("Times");
            g.Connect(osc["Out"], filter["In"]).Connect(cut["Out"], filter["Cutoff"]).Connect(filter["Out"], amp["In"]).Connect(wheel["Out"], osc["Detune"]);
            g.Connect(envelope["Out"], times["A"]).Connect(loud["Out"], times["B"]).Connect(times["Out"], amp["Gain"]).Connect(amp["Out"], voices["Left"]);
            return g.Connect(voices["Left"], output["Left"]).Connect(voices["Right"], output["Right"]);
        }

        /// <summary>What comes in, times the parameter <c>Amount</c>.</summary>
        public static SoundGraphModel Gain(float amount)
        {
            var g = new SoundGraphModel { name = "Gain" };
            SoundGraphNode input = g.Add("AudioIn"), a = g.Add("Amp", "L"), b = g.Add("Amp", "R"), output = g.Add("Output"), knob = g.Add("Parameter").Set("Name", "Amount").Set("Default", amount);
            g.Connect(input["Left"], a["In"]).Connect(input["Right"], b["In"]).Connect(knob["Out"], a["Gain"]).Connect(knob["Out"], b["Gain"]);
            return g.Connect(a["Out"], output["Left"]).Connect(b["Out"], output["Right"]);
        }

        public static GraphSynthGenerator Make(SoundGraphAsset graph, Action<GraphSynthGenerator> configure = null)
        {
            var go = new GameObject("Graph Synth");
            go.SetActive(false);
            go.AddComponent<AudioSource>().playOnAwake = false;
            var synth = go.AddComponent<GraphSynthGenerator>();
            synth.graph = graph;
            go.AddComponent<NoteSynthState>();
            configure?.Invoke(synth);
            go.SetActive(true);
            return synth;
        }
    }
}
