using System;
using System.Collections.Generic;
using System.Globalization;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Xas;
using Unity.GraphToolkit.Editor;

namespace Sonosthesia.Signals.Xas.Editor
{
    /// <summary>The value types an XAS Value node can produce.</summary>
    public enum Xas2OutputType
    {
        Float = ControlValueType.Float,
        Vector2 = ControlValueType.Vector2,
        Vector3 = ControlValueType.Vector3,
        Color = ControlValueType.Color
    }

    /// <summary>One output port of an XAS node: the request it makes.</summary>
    public readonly struct Xas2Port
    {
        public readonly string Name;
        public readonly Xas2RequestOp Op;
        public readonly Xas2Edge Edge;
        /// <summary>The component a Musical Time port reads; null elsewhere.</summary>
        public readonly string Signal;
        /// <summary>What the port gives, for its tooltip.</summary>
        public readonly string Tooltip;

        public Xas2Port(string name, Xas2RequestOp op, Xas2Edge edge = Xas2Edge.Start, string signal = null,
            string tooltip = null)
        {
            Name = name;
            Op = op;
            Edge = edge;
            Signal = signal;
            Tooltip = tooltip;
        }
    }

    [Serializable]
    public abstract class Xas2Node : ControlSourceNode
    {
        public const string SourceOption = "Source";

        /// <summary>The end of every XAS 2 node's header tooltip.</summary>
        protected const string SourceNote =
            "\n\nThe XAS 2 track whose Signal Namespace is this node's Source answers it, from the file the track's clip plays. " +
            "Values are read from the file at the playhead, so they are the same when playing, scrubbing or after a seek. " +
            "Each connected output becomes one graph input; an output nothing is connected to costs nothing.";

        protected const string SignalNote =
            " The analysis asset's Inspector lists what a file holds, with a Copy button for each name.";

        protected const string DurationNote =
            " Durations are text: seconds (0.25, 250 ms, 2 s) or musical lengths (1/2 beat, 4 bars, 1 phrase), which follow the tempo.";

        protected const string CurveNote =
            "\nLinear: a straight line.\nEase In: starts slowly, ends fast.\nEase Out: starts fast, ends slowly.\n" +
            "Ease In Out: slow at both ends.\nExponential: stays low, then rises steeply; when falling, drops fast and trails off.";

        protected abstract Xas2Port[] Ports { get; }

        /// <summary>The track namespace the node's requests go to.</summary>
        public string Source
        {
            get
            {
                string source = ReadOption(SourceOption, Xas2Request.DefaultNamespace);
                return string.IsNullOrWhiteSpace(source) ? Xas2Request.DefaultNamespace : source.Trim();
            }
        }

        protected virtual int ValueTypeOf(in Xas2Port port) => ControlValueType.Float;

        /// <summary>
        /// How two clips' values combine: responses and values blend by
        /// weight; positions, proximity and segment state take the last clip.
        /// </summary>
        protected virtual ControlCombine CombineOf(in Xas2Port port) => port.Op switch
        {
            Xas2RequestOp.Value or Xas2RequestOp.Window or Xas2RequestOp.Envelope or Xas2RequestOp.Approach
                or Xas2RequestOp.Rate or Xas2RequestOp.Trigger => ControlCombine.Blend,
            _ => ControlCombine.Last
        };

        /// <summary>Fills the request for a port from the node's options.</summary>
        protected abstract bool TryBuildRequest(in Xas2Port port, Xas2Request request, out string error);

        protected sealed override void OnDefineOptions(IOptionDefinitionContext context)
        {
            ApplyDescription();
            DefineRequestOptions(context);
            context.AddOption<string>(LanesOption).WithDefaultValue(string.Empty)
                .WithTooltip(
                    "Empty for one request per output. Otherwise a lane set, and every connected output carries one lane per key " +
                    "on one wire: {i} in any text option is replaced by the lane's key. Signal {i}.loudness with Lanes " +
                    "bass, drums, melody reads three stems; Label {i} with kick, snare, hat makes a punch per drum class. " +
                    "A range such as 0..7 or a list; at most 64 lanes.").Delayed();
            context.AddOption<string>(SourceOption).WithDefaultValue(Xas2Request.DefaultNamespace)
                .WithTooltip(
                    "The Signal Namespace of the XAS 2 track that answers this node (xas unless changed). " +
                    "Give two tracks different namespaces to read two files in one graph.").Delayed();
        }

        protected abstract void DefineRequestOptions(IOptionDefinitionContext context);

        protected override void OnDefinePorts(IPortDefinitionContext context)
        {
            Xas2Port[] ports = Ports;
            for (int index = 0; index < ports.Length; index++)
            {
                Xas2Port port = ports[index];
                ControlSignalKind kind = port.Op == Xas2RequestOp.Trigger ? ControlSignalKind.Event : ControlSignalKind.Continuous;
                int valueType = ValueTypeOf(port);
                AddOutput(context, index, port.Name, port.Tooltip, kind, valueType);
            }
        }

        // ---- lanes (Phase 10) ------------------------------------------------

        public const string LanesOption = "Lanes";

        // The lane being described: ReadText replaces {i} with its key.
        [NonSerialized] private string _laneKey;
        [NonSerialized] private int _lane;
        [NonSerialized] private string _laneError;

        /// <summary>The lane being described, from 0; 0 outside a lane.</summary>
        protected int CurrentLane => _lane;

        /// <summary>The text of the Lanes option, trimmed.</summary>
        protected string LanesText => (ReadOption(LanesOption, string.Empty) ?? string.Empty).Trim();

        /// <summary>The keys of the Lanes option; null when it is empty or does not parse.</summary>
        public override IReadOnlyList<string> LaneKeys =>
            LanesText.Length > 0 && ControlLaneSet.TryParse(LanesText, out string[] keys, out _) ? keys : null;

        /// <summary>
        /// True when the node's lanes need no {i}: each lane already makes its
        /// own request (XAS Elements with Outputs set to Lanes).
        /// </summary>
        protected virtual bool LanesNeedNoPlaceholder => false;

        /// <summary>The first text option (other than Lanes and Source) that holds {i}, or null.</summary>
        private string PlaceholderOption()
        {
            foreach (INodeOption option in NodeOptions)
            {
                if (option.DataType != typeof(string) || option.Name == LanesOption || option.Name == SourceOption)
                    continue;
                if (option.TryGetValue(out string text) && ControlLaneSet.HasPlaceholder(text))
                    return option.Name;
            }
            return null;
        }

        /// <summary>Why the node's lane options are wrong for a node described with one lane, or null.</summary>
        private string SingleLaneProblem()
        {
            string lanes = LanesText;
            if (lanes.Length > 0)
                return ControlLaneSet.TryParse(lanes, out _, out string error) ? null : error;
            string option = PlaceholderOption();
            return option == null
                ? null
                : $"{option} holds {ControlLaneSet.Placeholder}, but Lanes is empty. Give a lane set, such as kick, snare, hat or 0..7.";
        }

        /// <summary>The request behind an output port for one lane, or null with the reason.</summary>
        public Xas2Request Request(int port, int lane, out string error)
        {
            IReadOnlyList<string> keys = LaneKeys;
            if (keys == null)
            {
                error = SingleLaneProblem();
                return error == null ? Request(port, out error) : null;
            }
            if (!LanesNeedNoPlaceholder && PlaceholderOption() == null)
            {
                error = $"Lanes is filled, but no text option holds {ControlLaneSet.Placeholder}: every lane would make the same request. " +
                        $"Put {ControlLaneSet.Placeholder} where each lane's key goes, such as Signal {{i}}.loudness or Label {{i}}.";
                return null;
            }
            if ((uint)lane >= (uint)keys.Count)
            {
                error = $"There is no lane {lane}.";
                return null;
            }
            _laneKey = keys[lane];
            _lane = lane;
            _laneError = null;
            try
            {
                Xas2Request request = Request(port, out error);
                if (_laneError != null)
                {
                    error = _laneError;
                    return null;
                }
                return request;
            }
            finally
            {
                _laneKey = null;
                _lane = 0;
                _laneError = null;
            }
        }

        public override bool TryDescribeOutput(int port, int lane, out ControlSourceOutput output, out string error)
        {
            output = default;
            Xas2Request request = Request(port, lane, out error);
            if (request == null)
                return false;
            Xas2Port described = Ports[port];
            output = new ControlSourceOutput(request.ToName(), request.Kind, ValueTypeOf(described), CombineOf(described));
            return true;
        }

        public int PortCount => Ports.Length;

        /// <summary>The request behind an output port, or null with the reason.</summary>
        public Xas2Request Request(int port, out string error)
        {
            Xas2Port[] ports = Ports;
            if (port < 0 || port >= ports.Length)
            {
                error = $"There is no output port {port}.";
                return null;
            }
            var request = new Xas2Request { Namespace = Source, Op = ports[port].Op, Edge = ports[port].Edge };
            if (!TryBuildRequest(ports[port], request, out error))
                return null;
            if (string.IsNullOrWhiteSpace(request.Signal))
            {
                error = "Name a signal of the file.";
                return null;
            }
            // The name must read back: this catches characters and values the grammar cannot carry.
            if (!Xas2Request.TryParse(request.ToName(), out _, out string parseError))
            {
                error = parseError;
                return null;
            }
            return request;
        }

        /// <summary>The request behind the output port with a display name.</summary>
        public Xas2Request Request(string portName, out string error)
        {
            Xas2Port[] ports = Ports;
            for (int index = 0; index < ports.Length; index++)
                if (ports[index].Name == portName)
                    return Request(index, out error);
            error = $"There is no output port '{portName}'.";
            return null;
        }

        public override bool TryDescribeOutput(int port, out ControlSourceOutput output, out string error)
        {
            output = default;
            error = SingleLaneProblem();
            if (error != null)
                return false;
            Xas2Request request = Request(port, out error);
            if (request == null)
                return false;
            Xas2Port described = Ports[port];
            output = new ControlSourceOutput(request.ToName(), request.Kind, ValueTypeOf(described), CombineOf(described));
            return true;
        }

        /// <summary>The analysis a graph names as its reference, if any.</summary>
        public static Xas2Analysis ReferenceOf(Graph graph)
        {
            foreach (INode node in graph.GetNodes())
            {
                if (node is Xas2ReferenceNode reference && reference.Analysis)
                    return reference.Analysis;
            }
            return null;
        }

        [NonSerialized] private Xas2Analysis _reference;

        public override IEnumerable<UnityEngine.Object> Dependencies
        {
            get
            {
                if (_reference)
                    yield return _reference;
            }
        }

        public override void CollectWarnings(Graph graph, List<string> warnings)
        {
            _reference = ReferenceOf(graph);
            if (!_reference || !_reference.IsValid)
                return;
            Xas2File file = _reference.File;
            if (file == null)
                return;
            Xas2Port[] ports = Ports;
            IReadOnlyList<string> keys = LaneKeys;
            for (int port = 0; port < ports.Length && port < OutputPortCount; port++)
            {
                IPort output = GetOutputPort(port);
                if (output == null || !output.IsConnected)
                    continue;
                int lanes = keys?.Count ?? 1;
                for (int lane = 0; lane < lanes; lane++)
                {
                    Xas2Request request = keys == null ? Request(port, out _) : Request(port, lane, out _);
                    if (request == null)
                        continue;
                    if (Xas2Sampler.Create(request, ValueTypeOf(ports[port]), file, Xas2ClipRange.Whole(file), out string problem) == null)
                        warnings.Add(keys == null
                            ? $"the reference file '{_reference.name}' cannot answer '{ports[port].Name}': {problem}"
                            : $"the reference file '{_reference.name}' cannot answer '{ports[port].Name}' for lane '{keys[lane]}': {problem}");
                }
            }
        }

        // ---- option helpers --------------------------------------------------

        protected static void Text(IOptionDefinitionContext context, string name, string value, string tooltip = null)
        {
            if (tooltip != null)
                context.AddOption<string>(name).WithDefaultValue(value).WithTooltip(tooltip).Delayed();
            else
                context.AddOption<string>(name).WithDefaultValue(value).Delayed();
        }

        /// <summary>
        /// A text option, trimmed. While a lane is described, {i} is
        /// replaced by the lane's key (Phase 10).
        /// </summary>
        protected string ReadText(string name, string fallback = "")
        {
            string text = (ReadOption(name, fallback) ?? string.Empty).Trim();
            if (_laneKey == null || !ControlLaneSet.HasPlaceholder(text))
                return text;
            if (ControlLaneSet.TryFormat(text, _laneKey, out string formatted, out string error))
                return formatted;
            _laneError ??= $"{name}: {error}";
            return text;
        }

        protected bool TryDuration(string option, Xas2Duration fallback, out Xas2Duration duration, ref string error)
        {
            string text = ReadText(option);
            duration = fallback;
            if (text.Length == 0)
                return true;
            if (Xas2Duration.TryParse(text, out duration))
                return true;
            error = $"{option} '{text}' is not a duration. Write seconds (0.25, 250 ms) or a musical length (1/2 beat, 4 bars).";
            return false;
        }

        protected bool TryOffset(string option, Xas2Request request, ref string error)
        {
            string text = ReadText(option);
            if (Xas2Request.TryOffset(text, out request.Offset, out request.OffsetBack))
                return true;
            error = $"{option} '{text}' is not a duration. Write seconds (2, -0.5 s) or a musical length (2 bars, -1 beat).";
            return false;
        }

        protected static string[] List(string text) => Xas2FilterText.List(text);

        protected static bool TryMinimums(string text, out KeyValuePair<string, float>[] minimums, ref string error) =>
            Xas2FilterText.TryMinimums(text, out minimums, ref error);
    }
}
