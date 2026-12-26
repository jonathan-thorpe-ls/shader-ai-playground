// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.3 and §5.4, M2).

using System.Collections.Generic;
using Sonosthesia.Sound.Engine;

namespace Sonosthesia.Sound.Graph
{
    /// <summary>What a wire carries. Only like ports connect.</summary>
    public enum PortKind
    {
        /// <summary>Mono samples.</summary>
        Audio,
        /// <summary>A number, in the unit of what it feeds, every control block.</summary>
        Control,
        /// <summary>On or off, and each new start.</summary>
        Gate,
    }

    /// <summary>What an input has when nothing feeds it.</summary>
    public enum PortRest
    {
        /// <summary>The value written on the node.</summary>
        Value,
        /// <summary>The pitch of the note, in an instrument; the value on the node, in a drone or an effect.</summary>
        NotePitch,
        /// <summary>The gate of the note, in an instrument; on from the start, in a drone or an effect.</summary>
        NoteGate,
        /// <summary>Nothing: no sound, or never on.</summary>
        Nothing,
        /// <summary>What the left side has, so that one wire is enough for a mono sound.</summary>
        LeftSide,
    }

    public sealed class NodePortInfo
    {
        public string id, label, summary;
        public PortKind kind;
        public PortRest rest;
        public ParamSpec spec;
        public ParamUnit unit;
        public ParamTaper taper;
        /// <summary>An error when nothing feeds it.</summary>
        public bool required;
        /// <summary>Audio that moves a source instead of being heard: not part of the path of the sound.</summary>
        public bool modulates;
    }

    public enum NodeOptionKind
    {
        Choice,
        Toggle,
        Number,
        Whole,
        Text,
        /// <summary>The name of a wavetable.</summary>
        Table,
        /// <summary>The name of a sample.</summary>
        Sample,
        /// <summary>An envelope, as <see cref="EnvelopeText"/> writes it.</summary>
        Envelope,
        /// <summary>The values of a step sequence, separated by spaces.</summary>
        Steps,
    }

    /// <summary>A setting no wire can reach: changing it makes another program.</summary>
    public sealed class NodeOptionInfo
    {
        public string id, label, summary;
        public NodeOptionKind kind;
        public string[] choices;
        public float min, max, defaultValue;
        public string defaultText;
        /// <summary>The cell of its module it is the value of; -1 for none.</summary>
        public int cell = -1;

        public bool IsText => kind >= NodeOptionKind.Text;
    }

    /// <summary>A type of node: its ports and options, and the operation it becomes.</summary>
    public sealed class SoundNodeInfo
    {
        /// <summary>The stable name graphs are saved with.</summary>
        public string id;
        public string label, group, summary;
        public GraphOp op;
        public ModuleType module;
        public List<NodePortInfo> inputs = new List<NodePortInfo>(), outputs = new List<NodePortInfo>();
        public List<NodeOptionInfo> options = new List<NodeOptionInfo>();

        public int Input(string port) => inputs.FindIndex(p => p.id == port);
        public int Output(string port) => outputs.FindIndex(p => p.id == port);
        public NodeOptionInfo Option(string option) => options.Find(o => o.id == option);
        public bool MakesAudio => outputs.Exists(p => p.kind == PortKind.Audio);
    }
}
