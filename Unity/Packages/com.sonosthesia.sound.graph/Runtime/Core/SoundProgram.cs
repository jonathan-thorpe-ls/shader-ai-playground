// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.5, M2).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Sound.Graph
{
    /// <summary>What an operation does. Numbers are saved in programs: a change of them is a change of <see cref="SoundProgram.CurrentVersion"/>.</summary>
    public enum GraphOp
    {
        /// <summary>A node that is no operation: its outputs are values that exist without it.</summary>
        Alias = 0,
        Mode,
        VoiceMix,
        Envelope,
        Adsr,
        Modulator,
        Slew,
        SampleAndHold,
        Follower,

        Oscillator = 20,
        Noise,
        Filter,
        Ladder,
        Mix,
        Amp,
        MultiplyAudio,
        Pan,
        Crossfade,
        DelayLine,
        FeedbackRead,
        FeedbackWrite,
        DcBlock,
        ToAudio,
        /// <summary>A delay of whole samples the builder adds, so that paths meet in time.</summary>
        Align,

        Source = 50,
        Insert,
        Effect,

        Add = 60,
        Times,
        Scale,
        Clamp,
        Curve,
        Quantise,
        Compare,
        Octaves,
        Decibels,
        PitchToHz,

        AudioIn = 80,
        Output,
    }

    /// <summary>One operation of a program. Memory is given to it by the engine, which knows the sample rate.</summary>
    [Serializable]
    public struct SoundOp : IEquatable<SoundOp>
    {
        public GraphOp code;
        public ModuleType module;
        /// <summary>The node it was made from: an index of <see cref="SoundProgram.nodes"/>, -1 for one the builder added.</summary>
        public int node;
        /// <summary>The audio buffers it reads; -1 for nothing.</summary>
        public int in0, in1, in2, in3;
        /// <summary>The audio buffers it writes; -1 for none.</summary>
        public int out0, out1;
        /// <summary>Its values, from here in <see cref="SoundProgram.args"/>.</summary>
        public int args;
        /// <summary>The first value it writes, in its side's outputs; -1 for none.</summary>
        public int control;
        /// <summary>A choice its options make: a shape, a response, a law.</summary>
        public int choice;
        /// <summary>An index its code knows: a shape, the numbers of a modulator, the operation a loop shares its memory with.</summary>
        public int data;
        /// <summary>A length its code knows: the longest delay in seconds, or the samples of an <see cref="GraphOp.Align"/>.</summary>
        public float length;
        /// <summary>An envelope that a note's loudness follows: the note lasts as long as it.</summary>
        public bool ends;

        public bool Equals(SoundOp o) =>
            code == o.code && module == o.module && node == o.node && in0 == o.in0 && in1 == o.in1 && in2 == o.in2 && in3 == o.in3 && out0 == o.out0 && out1 == o.out1
            && args == o.args && control == o.control && choice == o.choice && data == o.data && length == o.length && ends == o.ends;

        public override bool Equals(object other) => other is SoundOp o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(code, module, node, args, control);
    }

    /// <summary>A value of a program that can be set while it plays.</summary>
    [Serializable]
    public struct SoundCell
    {
        public float min, max, value, smoothing;
        /// <summary>The input of a node it is the value of, as <c>node.port</c>; empty for the engine's own and for a parameter.</summary>
        public string input;

        public ParamSpec Spec => new ParamSpec(min, max, value, smoothing);
    }

    /// <summary>A parameter a graph exposes.</summary>
    [Serializable]
    public struct SoundParameter
    {
        public string name, group;
        public ParamUnit unit;
        public ParamTaper taper;
        public float min, max, defaultValue;
        /// <summary>Its cell.</summary>
        public int cell;
        /// <summary>The destination that moves it for one note; 0 for none.</summary>
        public int destination;

        public bool PerNote => destination > 0;
        public ParamSpec Spec => new ParamSpec(min, max, defaultValue, GraphLayout.ParameterSmoothing);
    }

    /// <summary>An envelope of a program; with a name, one that a patch holds and the panel shows.</summary>
    [Serializable]
    public struct SoundEnvelope
    {
        public string name, text;
        public int node;
    }

    /// <summary>What a program's kind of sound is.</summary>
    public enum SoundGraphKind
    {
        Instrument,
        Drone,
        Effect,
    }

    /// <summary>The places a program and its engine agree on.</summary>
    public static class GraphLayout
    {
        public const float ParameterSmoothing = 0.01f;

        // The cells every program begins with; the parameters' follow, in their order.
        public const int MasterGainDb = 0, Tempo = 1, Bend = 2, ReservedCells = 3;

        // The values every note begins with, and after them its own values of the parameters.
        public const int NotePitch = 0, NoteVelocity = 1, NoteGate = 2, NoteX = 3, NoteY = 4, NoteRandom = 5, NoteValues = 6;

        // The destinations every program has: 0 is none.
        public const int PitchDestination = 1, LevelDestination = 2, FirstFactor = 3, Factors = 6, ReservedDestinations = FirstFactor + Factors;
        public const int MaxPerNote = 64 - ReservedDestinations;

        /// <summary>An index of <see cref="SoundProgram.args"/> that names a value of the note, not a shared one.</summary>
        public static int OfNote(int value) => ~value;
        public static bool IsOfNote(int arg) => arg < 0;
    }

    /// <summary>
    /// A graph compiled: two lists of operations, the notes' and the shared ones, with every place
    /// settled but the memory of their states, which depends on the sample rate. Plain data, so
    /// that an asset can hold it and a player needs nothing else.
    /// </summary>
    [Serializable]
    public sealed class SoundProgram
    {
        /// <summary>Raised with every change of what a program means. An asset of another version is imported again.</summary>
        public const int CurrentVersion = 1;

        public int version = CurrentVersion;
        public string name = "";
        public SoundGraphKind kind;
        /// <summary>The operations of a note and the shared ones. Those that make sound come first, in the order they run.</summary>
        public SoundOp[] voiceOps = Array.Empty<SoundOp>(), sharedOps = Array.Empty<SoundOp>();
        /// <summary>How many of them make sound.</summary>
        public int voiceSounds, sharedSounds;
        /// <summary>The order in which they take their values at a control update.</summary>
        public int[] voiceUpdates = Array.Empty<int>(), sharedUpdates = Array.Empty<int>();
        /// <summary>Where each operation finds its values: a shared one, or <see cref="GraphLayout.OfNote"/>.</summary>
        public int[] args = Array.Empty<int>();
        public SoundCell[] cells = Array.Empty<SoundCell>();
        public SoundParameter[] parameters = Array.Empty<SoundParameter>();
        public SoundEnvelope[] envelopes = Array.Empty<SoundEnvelope>();
        /// <summary>The settings of the modulators, twenty-four each, as <see cref="WavetableModulator"/> reads them.</summary>
        public float[] numbers = Array.Empty<float>();
        /// <summary>The wavetables and samples it names, in the order its operations count them.</summary>
        public string[] tables = Array.Empty<string>(), samples = Array.Empty<string>();
        /// <summary>The ids of the nodes, for messages.</summary>
        public string[] nodes = Array.Empty<string>();
        public int voiceBuffers, sharedBuffers, voiceControls, sharedControls;
        /// <summary>The voices' mode, and where the glide time is.</summary>
        public int voiceMode, glide;
        public float tailSeconds;
        /// <summary>No envelope shapes the loudness: the gate does, in five milliseconds.</summary>
        public bool gated;
        /// <summary>Something may sound after the envelopes have ended.</summary>
        public bool rings;
        /// <summary>An estimate, in nanoseconds: a note's sample, and a sample of what the notes share.</summary>
        public float voiceCost, sharedCost;

        /// <summary>How many destinations a note has, none included.</summary>
        public int Destinations
        {
            get
            {
                int n = GraphLayout.ReservedDestinations;
                foreach (SoundParameter p in parameters) if (p.PerNote) n++;
                return n;
            }
        }

        /// <summary>
        /// Whether another program differs in nothing but the numbers it starts with: the values of its
        /// cells and the points of its envelopes. An engine of the one plays the other once it is sent them.
        /// </summary>
        public bool SameShape(SoundProgram other)
        {
            if (other == null || version != other.version || kind != other.kind || voiceMode != other.voiceMode || glide != other.glide || tailSeconds != other.tailSeconds || gated != other.gated || rings != other.rings) return false;
            if (voiceSounds != other.voiceSounds || sharedSounds != other.sharedSounds || voiceBuffers != other.voiceBuffers || sharedBuffers != other.sharedBuffers) return false;
            if (voiceControls != other.voiceControls || sharedControls != other.sharedControls) return false;
            if (!Same(voiceOps, other.voiceOps) || !Same(sharedOps, other.sharedOps) || !Same(voiceUpdates, other.voiceUpdates) || !Same(sharedUpdates, other.sharedUpdates)) return false;
            if (!Same(args, other.args) || !Same(numbers, other.numbers) || !Same(tables, other.tables) || !Same(samples, other.samples) || !Same(nodes, other.nodes)) return false;
            if (cells.Length != other.cells.Length || parameters.Length != other.parameters.Length || envelopes.Length != other.envelopes.Length) return false;
            for (int i = 0; i < cells.Length; i++)
            {
                SoundCell a = cells[i], b = other.cells[i];
                if (a.min != b.min || a.max != b.max || a.smoothing != b.smoothing || (a.input ?? "") != (b.input ?? "")) return false;
            }
            for (int i = 0; i < parameters.Length; i++)
            {
                SoundParameter a = parameters[i], b = other.parameters[i];
                if (a.name != b.name || a.group != b.group || a.unit != b.unit || a.taper != b.taper || a.min != b.min || a.max != b.max || a.cell != b.cell || a.destination != b.destination) return false;
            }
            for (int i = 0; i < envelopes.Length; i++) if (envelopes[i].name != other.envelopes[i].name || envelopes[i].node != other.envelopes[i].node) return false;
            return true;
        }

        static bool Same<T>(T[] a, T[] b) where T : IEquatable<T>
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (!a[i].Equals(b[i])) return false;
            return true;
        }

        public int FindParameter(string parameter) => Array.FindIndex(parameters, p => p.name == parameter);
        /// <summary>The cell of an input that nothing feeds; -1 when there is none.</summary>
        public int FindCell(string node, string port)
        {
            string input = node + "." + port;
            return Array.FindIndex(cells, c => c.input == input);
        }
    }

    /// <summary>What is wrong with a graph, or worth knowing, and where.</summary>
    public readonly struct SoundGraphMessage
    {
        public readonly bool isError;
        /// <summary>The node it is about, and its port; null for the whole graph.</summary>
        public readonly string node, port;
        public readonly string text;

        public SoundGraphMessage(bool isError, string node, string port, string text)
        {
            this.isError = isError;
            this.node = node;
            this.port = port;
            this.text = text;
        }

        public override string ToString() => (isError ? "error" : "warning") + (node == null ? "" : " at " + node + (port == null ? "" : "." + port)) + ": " + text;
    }

    /// <summary>What a build gives: a program, or the reasons there is none.</summary>
    [NoAutoStaticsCleanup]
    public sealed class SoundGraphBuild
    {
        /// <summary>Null when there is an error.</summary>
        public SoundProgram program;
        public readonly List<SoundGraphMessage> messages = new List<SoundGraphMessage>();

        public bool Succeeded => program != null;
        public string Text => string.Join("\n", messages);
    }
}
