using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Signals.Xas;
using Sonosthesia.Signals.Xas.Editor;
using Unity.GraphToolkit.Editor;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Visuals.Demos.Editor
{
    /// <summary>
    /// Writes a signal graph and the routes from its outputs to the slots of an effect. The helpers of the
    /// Control Signals builders are internal to another assembly; this is the part of them this section needs.
    /// </summary>
    [NoAutoStaticsCleanup]
    internal sealed class SignalGraphKit
    {
        private static readonly MethodInfo OptionSetter = typeof(INodeOption).GetMethod(nameof(INodeOption.TrySetValue));
        private static readonly MethodInfo PortSetter = typeof(IPort).GetMethod(nameof(IPort.TrySetValue));

        /// <summary>An output of a node: its only one, or the one named.</summary>
        public readonly struct Wire
        {
            public readonly INode Node;
            public readonly string Port;

            public Wire(INode node, string port = null)
            {
                Node = node;
                Port = port;
            }
        }

        private readonly string _path;
        private readonly ControlSignalGraph _graph;
        private readonly List<(string output, string slot, UnityEngine.Object on)> _routes = new();

        public SignalGraphKit(string path, Xas2Analysis reference)
        {
            _path = path;
            _graph = GraphDatabase.LoadGraph<ControlSignalGraph>(path) ?? GraphDatabase.CreateGraph<ControlSignalGraph>(path);
            foreach (INode node in _graph.GetNodes().ToArray()) _graph.RemoveNode(node);
            Node<Xas2ReferenceNode>((Xas2ReferenceNode.AnalysisOption, reference));
        }

        public T Node<T>(params (string name, object value)[] options) where T : Node, new()
        {
            var node = new T();
            _graph.AddNode(node);
            foreach ((string name, object value) in options)
            {
                INodeOption option = node.GetNodeOptionByName(name) ?? throw new ArgumentException($"{typeof(T).Name} has no option '{name}'.");
                object typed = option.DataType == null || option.DataType.IsInstanceOfType(value) ? value
                    : option.DataType.IsEnum ? Enum.ToObject(option.DataType, Convert.ToInt32(value))
                    : Convert.ChangeType(value, option.DataType);
                if (!(bool)OptionSetter.MakeGenericMethod(typed.GetType()).Invoke(option, new[] { typed }))
                    throw new ArgumentException($"{typeof(T).Name}.{name} rejected {value}.");
            }
            if (options.Length > 0) node.DefineNode();
            return node;
        }

        public void Set(INode node, string port, object value)
        {
            IPort input = node.GetInputPortByName(port) ?? throw new ArgumentException($"{node.GetType().Name} has no input '{port}'.");
            if (!(bool)PortSetter.MakeGenericMethod(value.GetType()).Invoke(input, new[] { value }))
                throw new ArgumentException($"{node.GetType().Name}.{port} rejected {value}.");
        }

        public void Connect(Wire from, INode to, string port)
        {
            IPort output = from.Port == null ? from.Node.GetOutputPorts().First() : from.Node.GetOutputPortByName(from.Port);
            IPort input = to.GetInputPortByName(port);
            if (output == null || input == null)
                throw new ArgumentException($"{from.Node.GetType().Name}.{from.Port} to {to.GetType().Name}.{port}: no such port.");
            _graph.Connect(output, input);
        }

        // ---- the pieces the scenes are made of -----------------------------------------------------

        /// <summary>A signal in decibels or any other unit, brought from a range to another and held inside it, with an attack and a release.</summary>
        public Wire Level(string signal, float low, float high, float toLow, float toHigh, float attack = 0.02f, float release = 0.25f)
        {
            var value = Node<Xas2ValueNode>((Xas2ValueNode.SignalOption, signal));
            var follow = Node<AttackReleaseNode>(("Attack", attack), ("Release", release));
            return Remap(new Wire(Through(Clamped(new Wire(value), low, high), follow)), low, high, toLow, toHigh);
        }

        /// <summary>
        /// The bands of the mix's spectrum, each from 0 to 1 over its own range: music falls by some 2 dB from one
        /// band to the next, so the floor and the ceiling go down along two lines. One lane per band.
        /// </summary>
        public Wire Spectrum(int bands, float span = 18f, float release = 0.18f)
        {
            string lanes = $"0..{bands - 1}";
            var spectrum = Node<Xas2ElementsNode>((Xas2ElementsNode.SignalOption, "mix.spectrum"), (Xas2ElementsNode.OutputsOption, Xas2ElementOutputs.Lanes),
                (Xas2ElementsNode.CountOption, bands));
            var place = Node<LaneNumbersNode>((ControlLaneNode.LanesOption, lanes), (ControlLaneNode.ValueOption, ControlLaneNumber.Fraction));
            // Above the floor, in decibels, then over the band's span.
            var floor = Remap(new Wire(place), 0f, 1f, 14f, -26f);
            var above = Node<SubtractNode>();
            Connect(new Wire(spectrum), above, "A");
            Connect(floor, above, "B");
            var follow = Node<AttackReleaseNode>(("Attack", 0.01f), ("Release", release));
            Connect(Clamped(Remap(new Wire(above), 0f, span, 0f, 1f), 0f, 1.5f), follow, "In");
            return new Wire(follow);
        }

        /// <summary>
        /// Which hits light which lanes: a drum's envelope on the lanes around <paramref name="centre"/> (0 the first
        /// lane, 1 the last), falling to nothing at <paramref name="reach"/>. One lane per lane.
        /// </summary>
        public Wire Around(Wire envelope, int lanes, float centre, float reach)
        {
            var place = Node<LaneNumbersNode>((ControlLaneNode.LanesOption, $"0..{lanes - 1}"), (ControlLaneNode.ValueOption, ControlLaneNumber.Fraction));
            var away = Node<AbsNode>();
            Connect(Remap(new Wire(place), 0f, 1f, -centre, 1f - centre), away, "In");
            return Multiply(envelope, Clamped(Remap(new Wire(away), 0f, reach, 1f, 0f), 0f, 1f));
        }

        /// <summary>An envelope for each hit of a stream, its peak on the hit.</summary>
        public Wire Hits(string stream, string label, string attack, string decay, string scaleBy = "", string minimums = "") =>
            new(Node<Xas2EnvelopeNode>((Xas2EventNode.StreamOption, stream), (Xas2EventNode.LabelOption, label), (Xas2EventNode.MinimumsOption, minimums),
                (Xas2EnvelopeNode.AttackOption, attack), (Xas2EnvelopeNode.DecayOption, decay), (Xas2EnvelopeNode.ScaleByOption, scaleBy)));

        /// <summary>An event for each hit of a stream, carrying an attribute.</summary>
        /// <param name="lead">How long before the hit, such as <c>300 ms</c>: for what takes time to arrive.</param>
        public Wire Trigger(string stream, string label, string value, string minimums = "", string lead = "") =>
            new(Node<Xas2EventsNode>((Xas2EventNode.StreamOption, stream), (Xas2EventNode.LabelOption, label), (Xas2EventNode.MinimumsOption, minimums),
                (Xas2EventsNode.ValueOption, value), (Xas2EventsNode.LeadOption, lead)), Xas2EventsNode.TriggerPort);

        /// <summary>0, rising to 1 over a length before each drop.</summary>
        public Wire BeforeDrops(string length, string release) =>
            new(Node<Xas2ApproachNode>((Xas2EventNode.StreamOption, "structure.drops"), (Xas2ApproachNode.LengthOption, length), (Xas2ApproachNode.ReleaseOption, release)));

        /// <summary>As the other, around a lane that moves: 0 the first, 1 the last.</summary>
        public Wire Around(Wire envelope, int lanes, Wire centre, float reach)
        {
            var place = Node<LaneNumbersNode>((ControlLaneNode.LanesOption, $"0..{lanes - 1}"), (ControlLaneNode.ValueOption, ControlLaneNumber.Fraction));
            var away = Node<AbsNode>();
            Connect(Two(Node<SubtractNode>(), new Wire(place), centre), away, "In");
            return Multiply(envelope, Clamped(Remap(new Wire(away), 0f, reach, 1f, 0f), 0f, 1f));
        }

        /// <summary>0, rising to 1 over a length before each event of a stream.</summary>
        public Wire Before(string stream, string length, string release, string minimums = "") =>
            new(Node<Xas2ApproachNode>((Xas2EventNode.StreamOption, stream), (Xas2EventNode.MinimumsOption, minimums),
                (Xas2ApproachNode.LengthOption, length), (Xas2ApproachNode.ReleaseOption, release)));

        /// <summary>A position that counts up through the track: <c>Bar Position</c>, <c>Beat Position</c>, <c>Phrase Position</c>.</summary>
        public Wire Position(string port) => new(Node<Xas2MusicalTimeNode>(), port);

        /// <summary>
        /// The kick as a control: an envelope that peaks on each. An accent counts for up to half a kick, so that a
        /// passage without drums is not dead.
        /// </summary>
        public Wire Kick(string decay = "220 ms") =>
            Max(Hits("drums.hits", "kick", "15 ms", decay, "velocity"),
                Remap(Hits("director.accents", "", "15 ms", decay, "strength"), 0f, 1f, 0f, 0.5f));

        /// <summary>An event on each kick, and a weaker one on each strong accent, for passages without drums.</summary>
        public Wire Struck(float accents = 0.6f, string level = "level=3", string label = "kick", string lead = "") =>
            Merge(Trigger("drums.hits", label, "velocity", "", lead), Gain(Trigger("director.accents", "", "strength", level, lead), accents));

        public Wire Snare(string decay = "180 ms") => Hits("drums.hits", "snare, tom", "10 ms", decay, "velocity");
        public Wire Hat(string decay = "90 ms") => Hits("drums.hits", "hat, cymbal", "8 ms", decay, "velocity");

        public Wire Fract(Wire value) => new(Through(value, Node<FractNode>()));
        public Wire Floor(Wire value) => new(Through(value, Node<FloorNode>()));

        public Wire Pow(Wire value, float power)
        {
            var pow = Node<PowNode>();
            Connect(value, pow, "A");
            Set(pow, "B", power);
            return new Wire(pow);
        }

        /// <summary>value × factor.</summary>
        public Wire Times(Wire value, float factor) => Remap(value, 0f, 1f, 0f, factor);

        /// <summary>value + term.</summary>
        public Wire Plus(Wire value, float term) => Remap(value, 0f, 1f, term, 1f + term);

        /// <summary>1 − value.</summary>
        public Wire Less(Wire value) => Remap(value, 0f, 1f, 1f, 0f);

        /// <summary>A colour for the kind of section that plays: kinds alike have one hue.</summary>
        public Wire SectionColour(float hue, float step, float saturation, float value) => SectionColour(hue, step, saturation, value, null);

        /// <summary>The same with a brightness that moves, such as an envelope over a dim floor.</summary>
        public Wire SectionColour(float hue, float step, float saturation, Wire value) => SectionColour(hue, step, saturation, 0f, value);

        private Wire SectionColour(float hue, float step, float saturation, float still, Wire? value)
        {
            var section = Node<Xas2SegmentNode>((Xas2EventNode.StreamOption, "structure.sections"), (Xas2SegmentNode.ValueOption, "cluster"));
            var smooth = Node<SmoothNode>(("Time", 0.4f));
            Connect(new Wire(section, Xas2SegmentNode.ValuePort), smooth, "In");
            var colour = Node<FromHsvNode>();
            Connect(Remap(new Wire(smooth), 0f, 1f, hue, hue + step), colour, "Hue");
            Set(colour, "Saturation", saturation);
            if (value is { } moving) Connect(moving, colour, "Value");
            else Set(colour, "Value", still);
            return new Wire(colour);
        }

        public Wire Constant(float value) => new(Node<FloatConstantNode>((ConstantNodeBase.ValueOption, value)));

        public Wire Remap(Wire value, float low, float high, float toLow, float toHigh)
        {
            var remap = Node<RemapNode>();
            Connect(value, remap, "In");
            Set(remap, "In Min", low);
            Set(remap, "In Max", high);
            Set(remap, "Out Min", toLow);
            Set(remap, "Out Max", toHigh);
            return new Wire(remap);
        }

        public Wire Clamped(Wire value, float low, float high)
        {
            var clamp = Node<ClampNode>();
            Connect(value, clamp, "In");
            Set(clamp, "Min", low);
            Set(clamp, "Max", high);
            return new Wire(clamp);
        }

        /// <summary>A dim floor, and what the wires that are 1 at their loudest add to it.</summary>
        public Wire Lit(float floor, params (Wire wire, float gain)[] lights) =>
            Plus(lights.Select(l => Times(l.wire, l.gain)).Aggregate(Add), floor);

        public Wire Multiply(Wire a, Wire b) => Two(Node<MultiplyNode>(), a, b);
        public Wire Add(Wire a, Wire b) => Two(Node<AddNode>(), a, b);
        public Wire Max(Wire a, Wire b) => Two(Node<MaxNode>(), a, b);

        private Wire Two(INode node, Wire a, Wire b)
        {
            Connect(a, node, "A");
            Connect(b, node, "B");
            return new Wire(node);
        }

        private INode Through(Wire value, INode node)
        {
            Connect(value, node, "In");
            return node;
        }

        public Wire Gain(Wire events, float gain)
        {
            var map = Node<MapPayloadNode>();
            Connect(events, map, "In");
            Set(map, "Gain", gain);
            return new Wire(map);
        }

        public Wire Merge(Wire a, Wire b)
        {
            var merge = Node<MergeNode>();
            Connect(a, merge, "In 0");
            Connect(b, merge, "In 1");
            return new Wire(merge);
        }

        /// <summary>Publishes a value under the name of a slot, and routes it there.</summary>
        public void Drive(string slot, Wire value, ControlSignalKind kind = ControlSignalKind.Continuous, ControlValueTypeOption type = ControlValueTypeOption.Float)
        {
            var output = Node<ControlOutputNode>((ControlOutputNode.NameOption, slot), (ControlOutputNode.KindOption, kind), (ControlOutputNode.TypeOption, type));
            Connect(value, output, ControlOutputNode.ValuePort);
            if (!slot.Contains("{i}")) _routes.Add((slot, slot, null));
        }

        /// <summary>Publishes a value under a name, and routes it to a slot of one of several objects.</summary>
        public void DriveOn(UnityEngine.Object on, string output, string slot, Wire value, ControlSignalKind kind = ControlSignalKind.Continuous,
            ControlValueTypeOption type = ControlValueTypeOption.Float)
        {
            Drive(output, value, kind, type);
            _routes[^1] = (output, slot, on);
        }

        public void Route(string output, string slot, UnityEngine.Object on = null) => _routes.Add((output, slot, on));

        /// <summary>Lays the graph out, compiles it, and gives it with its routes to a target.</summary>
        public void Finish(ControlSignalTarget target, UnityEngine.Object slots)
        {
            ControlGraphLayout.Apply(_graph);
            GraphDatabase.SaveGraph(_graph);
            ControlSignalGraphCompilation compilation = ControlSignalGraphCompiler.Compile(_graph);
            if (compilation.Errors.Count > 0)
                throw new InvalidOperationException($"{_path} does not compile:\n" + string.Join("\n", compilation.Errors.Select(e => e.Message)));
            AssetDatabase.ImportAsset(_path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            target.SetGraph(AssetDatabase.LoadAssetAtPath<CompiledControlGraph>(_path)
                            ?? throw new InvalidOperationException($"{_path} imported without a compiled graph."));
            target.SetRoutes(_routes.Select(r => new ControlRoute(r.output, r.on != null ? r.on : slots, r.slot)).ToArray());
        }
    }
}
