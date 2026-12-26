// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.9, M12).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Sound.Unity;

namespace Sonosthesia.Sound.Graph.Editor
{
    public static partial class FactoryGraphs
    {
        /// <summary>A patch: what it sets, by the names of the graph's parameters and envelopes; the rest is the graph's own.</summary>
        static SynthPatch Patch(string name, string category, string energy, params (string name, Given value)[] set)
        {
            var patch = new SynthPatch { name = name, tags = new List<string> { category, energy } };
            foreach ((string id, Given v) in set)
                if (v.text != null) patch.SetText(id, v.text);
                else patch.SetEntry(id, v.number);
            return patch;
        }

        /// <summary>The patches of a graph as they are written here.</summary>
        public static SynthPatch[] PatchesOf(string graph)
        {
            SynthPatch[] patches = Written(graph);
            foreach (SynthPatch p in patches) p.instrument = GraphHost.InstrumentPrefix + graph;
            return patches;
        }

        static SynthPatch[] Written(string graph)
        {
            switch (graph)
            {
                case "SubtractiveVoice":
                    return new[]
                    {
                        Patch("Round Bass", "Bass", "Flowing", ("Balance", 0.7f), ("Detune", -12f), ("Width", 0.5f), ("Noise", 0f), ("Cutoff", 180f), ("Resonance", 0.35f), ("FilterEnvelope", 2.2f), ("FilterDecay", 0.25f), ("FilterSustain", 0.1f), ("Sustain", 0.8f), ("Release", 0.12f), ("Chorus Mix", 0f)),
                        Patch("Slow Brass", "Pad", "Flowing", ("Balance", 0.5f), ("Detune", 0.12f), ("Cutoff", 350f), ("FilterEnvelope", 3f), ("FilterDecay", 2.5f), ("FilterSustain", 0.6f), ("Attack", 0.35f), ("Sustain", 0.9f), ("Release", 1.2f), ("VibratoDepth", 0.12f), ("Chorus Mix", 0.5f)),
                    };
                case "ModularVoice":
                    return new[]
                    {
                        Patch("Open Mouth", "Pad", "Flowing", ("Morph", 0.55f), ("Cross", 0.05f), ("Index", 0.6f), ("Cutoff", 900f), ("Wander", 0.6f), ("Pace", 0.12f), ("Space", 0.5f), ("Level", "0 0; 0.7 1 0.2; 1 0.8 hold; 2 0 -0.2")),
                        Patch("Torn Metal", "Motion", "Charged", ("Master.GainDb", -2f), ("Sweep", 3f), ("Morph", 0.1f), ("Cross", 0.8f), ("Index", 5f), ("Drive", 16f), ("Cutoff", 2600f), ("Pace", 3f), ("Wander", 0.8f), ("Motion", "0 0.2 loop; 0.25 1; 0.35 0.3; 0.4 0.2 back")),
                    };
                case "TouchFm":
                    return new[]
                    {
                        Patch("Glass Keys", "Pluck", "Calm", ("Ratio", 3.5f), ("Index", 2.2f), ("Hold", 0f), ("BiteDecay", 0.3f), ("Decay", 1.1f), ("Sustain", 0f), ("Release", 0.6f), ("Weight", 0.5f), ("Space", 0.3f)),
                        Patch("Reed Under Finger", "Lead", "Flowing", ("Ratio", 1f), ("Index", 6f), ("Hold", 0.8f), ("Reach", 5f), ("Attack", 0.02f), ("Sustain", 0.85f), ("Weight", 0f), ("Shimmer", 0.1f)),
                    };
                case "PluckedLoop":
                    return new[]
                    {
                        Patch("Nylon", "Pluck", "Calm", ("Master.GainDb", -5f), ("Finger", 900f), ("Brightness", 2.6f), ("Loss", 22f), ("BodyMix", 0.45f), ("BodySize", 110f)),
                        Patch("Long Wire", "Pluck", "Flowing", ("Master.GainDb", -14f), ("Finger", 3500f), ("Brightness", 5.5f), ("Loss", 5f), ("Damping", 25f), ("BodyMix", 0.1f), ("Space", 0.35f)),
                    };
                case "StruckBody":
                    return new[]
                    {
                        Patch("Soft Marimba", "Percussion", "Calm", ("Mallet", 0.03f), ("GritLevel", 0.02f), ("Drive", 2f), ("Decay", 0.6f), ("Damped", 0.4f), ("Brightness", 0.2f), ("Spread", 0.1f)),
                        Patch("Folded Plate", "Percussion", "Charged", ("Master.GainDb", 0f), ("Mallet", 0.008f), ("GritLevel", 0.6f), ("Drive", 26f), ("Decay", 5f), ("Damped", 1.5f), ("Brightness", 0.85f), ("Spread", 0.8f)),
                    };
                case "CrossedChains":
                    return new[]
                    {
                        Patch("Three In A Ring", "Drone", "Flowing", ("Cross", 0.6f), ("Ring", 0.8f), ("IntervalB", 7f), ("IntervalC", -12f), ("Attack", 2f), ("Release", 4f), ("Cutoff", 1200f), ("Swell", "0 0; 6 1 0.3; 8 0.3 hold; 3 0")),
                        Patch("Sharp Chain", "Lead", "Charged", ("Cross", 0.8f), ("Ring", 0.5f), ("IntervalB", 12f), ("IntervalC", 0f), ("Attack", 0.005f), ("Release", 0.3f), ("Cutoff", 4500f), ("Sweep", 0.4f), ("Space", 0.1f), ("Swell", "0 0.4; 0.15 1; 0.6 0.4 hold; 0.3 0")),
                    };
                case "StepGates":
                    return new[]
                    {
                        Patch("Dry Machine", "Motion", "Charged", ("Length", 0.07f), ("Cutoff", 700f), ("Sweep", 3.5f), ("Master.GainDb", -10f), ("Resonance", 0.6f), ("Ticks", 0.4f), ("Echo", 0.05f)),
                        Patch("Under Water", "Motion", "Calm", ("Length", 0.4f), ("Cutoff", 160f), ("Sweep", 2f), ("Resonance", 0.3f), ("Leap Range", 24f), ("Ticks", 0.05f), ("TickTone", 2500f), ("Echo", 0.5f)),
                    };
                case "SlowNetwork":
                    return new[]
                    {
                        Patch("Deep Cistern", "Drone", "Calm", ("Loudness", 1f), ("Root", 31f), ("Density", 14f), ("Colour", 500f), ("Size", 1.7f), ("Memory", 0.93f), ("Chord", 0.6f), ("Drift", 0.8f), ("Space", 0.5f)),
                        Patch("Busy Wires", "Drone", "Flowing", ("Master.GainDb", -8f), ("Loudness", 1f), ("Root", 45f), ("Density", 260f), ("Colour", 3200f), ("Size", 0.25f), ("Memory", 0.9f), ("Chord", 0.05f), ("Drift", 2.4f)),
                    };
                case "WindAndVoices":
                    return new[]
                    {
                        Patch("Bare Ridge", "Drone", "Flowing", ("Force", 0.6f), ("Height", 700f), ("Whistle", 0.85f), ("Choir", 0.12f), ("Space", 0.2f)),
                        Patch("Far Choir", "Drone", "Calm", ("Master.GainDb", -15f), ("Force", 0.15f), ("Height", 250f), ("Choir", 1f), ("Root", 45f), ("Interval", 5f), ("Breath", 0.996f), ("Vowel", 0.25f), ("Space", 0.7f)),
                    };
                case "DuckingDelay":
                    return new[]
                    {
                        Patch("Behind The Beat", "Effect", "Flowing", ("Time", 0.375f), ("Feedback", 0.6f), ("Duck", 1f), ("Return", 0.4f), ("Echo", 0.9f), ("Tone", 3000f)),
                        Patch("Worn Tape", "Effect", "Calm", ("Time", 0.16f), ("Feedback", 0.35f), ("Duck", 0.5f), ("Return", 0.12f), ("Echo", 0.7f), ("Tone", 1800f), ("Wobble", 0.7f)),
                    };
                case "SpiralShift":
                    return new[]
                    {
                        Patch("Barber Pole", "Effect", "Flowing", ("Shift", 4f), ("Time", 0.02f), ("Feedback", 0.88f), ("Apart", 0f), ("Wet", 0.6f), ("Tone", 9000f)),
                        Patch("Falling Stairs", "Effect", "Charged", ("Shift", -90f), ("Time", 0.31f), ("Feedback", 0.8f), ("Wet", 0.7f), ("Tone", 7000f)),
                    };
                case "BreathingRoom":
                    return new[]
                    {
                        Patch("Sighing Hall", "Effect", "Calm", ("Small", 0.7f), ("Large", 1.5f), ("LongDecay", 12f), ("Inhale", 1.5f), ("Exhale", 6f), ("Wet", 0.4f)),
                        Patch("Gasp", "Effect", "Charged", ("Small", 1.5f), ("Large", 0.5f), ("ShortDecay", 4f), ("LongDecay", 0.4f), ("Inhale", 0.05f), ("Exhale", 0.5f), ("Wet", 0.7f)),
                    };
                default: throw new ArgumentException("no patches are written for " + graph, nameof(graph));
            }
        }
    }
}
