using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Signals.Xas.Editor;
using Sonosthesia.Xas;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Signals.Xas.Tests
{
    /// <summary>
    /// The XAS 2 graph nodes: the request names they write, how they compile
    /// (one graph input per connected port), and the worked examples of
    /// Phase 7 section 10 built from code and played from the fixture.
    /// </summary>
    public sealed class Xas2NodeTests
    {
        private const string GraphPath = "Assets/TestScenes/Xas2NodeFixture.controlgraph";

        private static readonly MethodInfo OptionSetter = typeof(INodeOption).GetMethod(nameof(INodeOption.TrySetValue));
        private static readonly MethodInfo PortSetter = typeof(IPort).GetMethod(nameof(IPort.TrySetValue));

        private ControlSignalGraph _graph;
        private readonly List<Object> _objects = new();

        [SetUp]
        public void SetUp()
        {
            AssetDatabase.DeleteAsset(GraphPath);
            _graph = GraphDatabase.CreateGraph<ControlSignalGraph>(GraphPath);
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(GraphPath);
            foreach (Object value in _objects)
                if (value != null)
                    Object.DestroyImmediate(value);
            _objects.Clear();
        }

        // ---- authoring helpers ---------------------------------------------------

        private T Add<T>(params object[] options) where T : Node, new()
        {
            var node = new T();
            _graph.AddNode(node);
            for (int index = 0; index < options.Length; index += 2)
            {
                INodeOption option = node.GetNodeOptionByName((string)options[index]);
                Assert.That(option, Is.Not.Null, $"{typeof(T).Name} has no option '{options[index]}'");
                object value = options[index + 1];
                Type type = option.DataType;
                if (!type.IsInstanceOfType(value))
                    value = type.IsEnum ? Enum.ToObject(type, Convert.ToInt32(value)) : Convert.ChangeType(value, type);
                Assert.That((bool)OptionSetter.MakeGenericMethod(type).Invoke(option, new[] { value }), Is.True,
                    $"{typeof(T).Name}.{options[index]} rejected {value}");
            }
            node.DefineNode();
            return node;
        }

        private void Connect(INode from, string fromPort, INode to, string toPort)
        {
            IPort output = from.GetOutputPortByName(fromPort);
            IPort input = to.GetInputPortByName(toPort);
            Assert.That(output, Is.Not.Null, $"{from.GetType().Name} has no output '{fromPort}'");
            Assert.That(input, Is.Not.Null, $"{to.GetType().Name} has no input '{toPort}'");
            _graph.Connect(output, input);
        }

        private static void SetPort(INode node, string port, float value)
        {
            IPort input = node.GetInputPortByName(port);
            Assert.That(input, Is.Not.Null, $"{node.GetType().Name} has no input '{port}'");
            Assert.That((bool)PortSetter.MakeGenericMethod(typeof(float)).Invoke(input, new object[] { value }), Is.True);
        }

        private ControlOutputNode Output(string name, INode from, string fromPort,
            ControlSignalKind kind = ControlSignalKind.Continuous, ControlValueTypeOption type = ControlValueTypeOption.Float)
        {
            var output = Add<ControlOutputNode>(
                ControlOutputNode.NameOption, name, ControlOutputNode.KindOption, kind, ControlOutputNode.TypeOption, type);
            Connect(from, fromPort, output, ControlOutputNode.ValuePort);
            return output;
        }

        private ControlSignalGraphCompilation Compile()
        {
            ControlGraphLayout.Apply(_graph);
            return ControlSignalGraphCompiler.Compile(_graph);
        }

        private CompiledControlGraph CompileAsset()
        {
            ControlSignalGraphCompilation compilation = Compile();
            Assert.That(compilation.Succeeded, Is.True, () => string.Join("\n", compilation.Errors.Select(e => e.Message)));
            CompiledControlGraph asset = compilation.Result.CreateAsset();
            _objects.Add(asset);
            return asset;
        }

        private static List<string> InputNames(CompiledControlGraph graph)
        {
            var names = new List<string>();
            for (int index = 0; index < graph.InputCount; index++)
                names.Add(graph.GetInput(index).Name);
            return names;
        }

        private static string Name(Xas2Node node, string port)
        {
            Xas2Request request = node.Request(port, out string error);
            Assert.That(request, Is.Not.Null, error);
            return request.ToName();
        }

        // ---- S2: several outputs, one input per connected port ----------------------

        [Test]
        public void SourceNode_CompilesOneInputPerConnectedPort()
        {
            var events = Add<Xas2EventsNode>(Xas2EventNode.StreamOption, "drums.hits", Xas2EventNode.LabelOption, "kick");
            Assert.That(events.OutputPortCount, Is.EqualTo(7));
            Output("since", events, Xas2EventsNode.SincePort);
            Output("hits", events, Xas2EventsNode.TriggerPort, ControlSignalKind.Event);
            // A node nothing is connected to asks for nothing.
            Add<Xas2SegmentNode>();
            Add<Xas2MusicalTimeNode>();

            CompiledControlGraph graph = CompileAsset();

            Assert.That(InputNames(graph), Is.EquivalentTo(new[]
            {
                "xas:drums.hits;label=kick;op=since",
                "xas:drums.hits;label=kick;op=trigger"
            }));
            for (int index = 0; index < graph.InputCount; index++)
            {
                ControlGraphInput input = graph.GetInput(index);
                bool trigger = input.Name.EndsWith("op=trigger", StringComparison.Ordinal);
                Assert.That(input.Kind, Is.EqualTo(trigger ? ControlSignalKind.Event : ControlSignalKind.Continuous));
                Assert.That(input.ValueType, Is.EqualTo(ControlValueType.Float));
                if (!trigger)
                    Assert.That(input.Combine, Is.EqualTo(ControlCombine.Last), "proximity takes the last clip");
            }
        }

        [Test]
        public void NodesWithTheSameSettings_ShareOneInput()
        {
            var first = Add<Xas2EnvelopeNode>(Xas2EventNode.LabelOption, "kick");
            var second = Add<Xas2EnvelopeNode>(Xas2EventNode.LabelOption, "kick");
            var third = Add<Xas2EnvelopeNode>(Xas2EventNode.LabelOption, "kick", Xas2EnvelopeNode.DecayOption, "1/2 beat");
            Output("a", first, Xas2EnvelopeNode.ValuePort);
            Output("b", second, Xas2EnvelopeNode.ValuePort);
            Output("c", third, Xas2EnvelopeNode.ValuePort);

            CompiledControlGraph graph = CompileAsset();

            Assert.That(graph.InputCount, Is.EqualTo(2), "two responses to one stream are two inputs; equal ones are one");
            Assert.That(graph.OutputCount, Is.EqualTo(3));
        }

        // ---- request names ----------------------------------------------------------

        [Test]
        public void Nodes_WriteCanonicalRequestNames()
        {
            Assert.That(Name(Add<Xas2ValueNode>(), Xas2ValueNode.ValuePort), Is.EqualTo("xas:mix.loudness"));
            Assert.That(Name(Add<Xas2ValueNode>(
                    Xas2ValueNode.SignalOption, "director.tension",
                    Xas2ValueNode.ModeOption, Xas2ValueMode.Normalised,
                    Xas2ValueNode.OffsetOption, "2 bars"), Xas2ValueNode.ValuePort),
                Is.EqualTo(new Xas2Request
                {
                    Signal = "director.tension", Mode = Xas2ValueMode.Normalised, Offset = new Xas2Duration(2, Xas2Unit.Bar)
                }.ToName()));
            Assert.That(Name(Add<Xas2ValueNode>(Xas2ValueNode.OffsetOption, "-0.5 s"), Xas2ValueNode.ValuePort),
                Is.EqualTo(new Xas2Request { Signal = "mix.loudness", Offset = new Xas2Duration(0.5), OffsetBack = true }.ToName()));

            Assert.That(Name(Add<Xas2WindowNode>(
                    Xas2WindowNode.WidthOption, "8 bars",
                    Xas2WindowNode.ShapeOption, Xas2Shape.Gaussian,
                    Xas2WindowNode.StatisticOption, Xas2Statistic.Maximum), Xas2WindowNode.ValuePort),
                Is.EqualTo(new Xas2Request
                {
                    Signal = "mix.loudness", Op = Xas2RequestOp.Window, Width = new Xas2Duration(8, Xas2Unit.Bar),
                    Alignment = Xas2Alignment.Centred, Shape = Xas2Shape.Gaussian, Statistic = Xas2Statistic.Maximum
                }.ToName()));

            var events = Add<Xas2EventsNode>(
                Xas2EventNode.StreamOption, "drums.hits",
                Xas2EventNode.LabelOption, "snare, kick",
                Xas2EventNode.MinimumsOption, "velocity=0.5",
                Xas2EventsNode.ValueOption, "velocity",
                Xas2EventsNode.UnitOption, Xas2Unit.Beat,
                Xas2EventsNode.LeadOption, "40 ms");
            var filtered = new Xas2Request
            {
                Signal = "drums.hits", Labels = new[] { "kick", "snare" },
                Minimums = new[] { new KeyValuePair<string, float>("velocity", 0.5f) }
            };
            filtered.Op = Xas2RequestOp.Trigger;
            filtered.Attribute = "velocity";
            filtered.Lead = new Xas2Duration(0.04);
            Assert.That(Name(events, Xas2EventsNode.TriggerPort), Is.EqualTo(filtered.ToName()));
            filtered.Op = Xas2RequestOp.Until;
            filtered.Unit = Xas2Unit.Beat;
            Assert.That(Name(events, Xas2EventsNode.UntilPort), Is.EqualTo(filtered.ToName()));
            Assert.That(Name(events, Xas2EventsNode.UntilPort), Does.Contain("label=kick|snare").And.Contain("unit=beat"));
            filtered.Op = Xas2RequestOp.Next;
            Assert.That(Name(events, Xas2EventsNode.NextValuePort), Is.EqualTo(filtered.ToName()));

            var segment = Add<Xas2SegmentNode>(Xas2SegmentNode.ValueOption, "cluster", Xas2SegmentNode.UnitOption, Xas2Unit.Bar);
            Assert.That(Name(segment, Xas2SegmentNode.ActivePort), Is.EqualTo("xas:structure.sections;op=active;attr=cluster"));
            Assert.That(Name(segment, Xas2SegmentNode.ValuePort), Is.EqualTo("xas:structure.sections;op=current;attr=cluster"));
            Assert.That(Name(segment, Xas2SegmentNode.RemainingPort), Is.EqualTo("xas:structure.sections;op=remaining;unit=bar"));
            Assert.That(Name(segment, Xas2SegmentNode.IndexPort), Is.EqualTo("xas:structure.sections;op=index"));
            Assert.That(Name(segment, Xas2SegmentNode.EndPort), Is.EqualTo("xas:structure.sections;op=trigger;attr=cluster;edge=end"));

            Assert.That(Name(Add<Xas2EnvelopeNode>(
                    Xas2EventNode.LabelOption, "kick",
                    Xas2EnvelopeNode.ScaleByOption, "velocity"), Xas2EnvelopeNode.ValuePort),
                Is.EqualTo(new Xas2Request
                {
                    Signal = "drums.hits", Labels = new[] { "kick" }, Op = Xas2RequestOp.Envelope,
                    Attack = new Xas2Duration(0.04), Decay = new Xas2Duration(0.3), LeadIsAttack = true,
                    Fall = Xas2Curve.EaseOut, Scale = "velocity"
                }.ToName()));

            Assert.That(Name(Add<Xas2ApproachNode>(), Xas2ApproachNode.ValuePort),
                Is.EqualTo(new Xas2Request
                {
                    Signal = "structure.drops", Op = Xas2RequestOp.Approach, Length = new Xas2Duration(4, Xas2Unit.Bar),
                    Curve = Xas2Curve.EaseIn, Release = new Xas2Duration(1, Xas2Unit.Beat), ReleaseCurve = Xas2Curve.EaseIn
                }.ToName()));

            Assert.That(Name(Add<Xas2RateNode>(Xas2EventNode.ChannelOption, "low", Xas2RateNode.WidthOption, "1 bar"),
                    Xas2RateNode.ValuePort),
                Is.EqualTo(new Xas2Request
                {
                    Signal = "mix.onsets", Channels = new[] { "low" }, Op = Xas2RequestOp.Rate,
                    Width = new Xas2Duration(1, Xas2Unit.Bar), Alignment = Xas2Alignment.Centred
                }.ToName()));

            var time = Add<Xas2MusicalTimeNode>();
            Assert.That(Name(time, Xas2MusicalTimeNode.BeatPositionPort), Is.EqualTo("xas:beat.position"));
            Assert.That(Name(time, Xas2MusicalTimeNode.BarPositionPort), Is.EqualTo("xas:bar.position"));
            Assert.That(Name(time, Xas2MusicalTimeNode.PulseTempoPort), Is.EqualTo("xas:pulse.tempo"));

            Assert.That(Name(Add<Xas2MetadataNode>(), Xas2MetadataNode.ValuePort), Is.EqualTo("xas:metre.tempo;op=metadata"));

            // Another track's namespace.
            Assert.That(Name(Add<Xas2ValueNode>(Xas2Node.SourceOption, "drums"), Xas2ValueNode.ValuePort),
                Is.EqualTo("drums:mix.loudness"));
        }

        [Test]
        public void EveryNodeRequest_ReadsBackAsItself()
        {
            Xas2Node[] nodes =
            {
                Add<Xas2ValueNode>(), Add<Xas2WindowNode>(),
                Add<Xas2EventsNode>(Xas2EventsNode.ValueOption, "velocity"),
                Add<Xas2SegmentNode>(Xas2SegmentNode.ValueOption, "cluster"),
                Add<Xas2EnvelopeNode>(), Add<Xas2ApproachNode>(), Add<Xas2RateNode>(), Add<Xas2MusicalTimeNode>(),
                Add<Xas2MetadataNode>()
            };
            int ports = 0;
            foreach (Xas2Node node in nodes)
            {
                Assert.That(node.OutputPortCount, Is.EqualTo(node.PortCount), node.GetType().Name);
                for (int port = 0; port < node.PortCount; port++, ports++)
                {
                    Xas2Request request = node.Request(port, out string error);
                    Assert.That(request, Is.Not.Null, $"{node.GetType().Name} port {port}: {error}");
                    string name = request.ToName();
                    Assert.That(Xas2Request.TryParse(name, out Xas2Request parsed, out string parseError), Is.True, parseError);
                    Assert.That(parsed.ToName(), Is.EqualTo(name));
                    Assert.That(node.TryDescribeOutput(port, out ControlSourceOutput output, out _), Is.True);
                    Assert.That(output.Name, Is.EqualTo(name));
                    Assert.That(output.Kind, Is.EqualTo(request.Kind));
                }
            }
            Assert.That(ports, Is.EqualTo(1 + 1 + 7 + 10 + 1 + 1 + 1 + 7 + 1));
        }

        [Test]
        public void ValueNode_TakesItsTypeFromItsOptions()
        {
            var colour = Add<Xas2ValueNode>(Xas2ValueNode.SignalOption, "test.colour", Xas2ValueNode.TypeOption, Xas2OutputType.Color);
            Assert.That(colour.GetOutputPortByName(Xas2ValueNode.ValuePort).DataType, Is.EqualTo(typeof(Color)));
            Assert.That(colour.TryDescribeOutput(0, out ControlSourceOutput described, out _), Is.True);
            Assert.That(described.ValueType, Is.EqualTo(ControlValueType.Color));

            var circle = Add<Xas2ValueNode>(Xas2ValueNode.SignalOption, "bar.phase", Xas2ValueNode.ModeOption, Xas2ValueMode.Circle);
            Assert.That(circle.GetOutputPortByName(Xas2ValueNode.ValuePort).DataType, Is.EqualTo(typeof(Vector2)));
            Assert.That(Name(circle, Xas2ValueNode.ValuePort), Is.EqualTo("xas:bar.phase;mode=circle"));

            var position = Add<Xas2ValueNode>(Xas2ValueNode.SignalOption, "bar.position", Xas2ValueNode.CombineOption, ControlCombine.Last);
            Assert.That(position.TryDescribeOutput(0, out described, out _), Is.True);
            Assert.That(described.Combine, Is.EqualTo(ControlCombine.Last));
        }

        // ---- validation -------------------------------------------------------------

        [Test]
        public void InvalidOptions_AreErrorsOnThePort()
        {
            var window = Add<Xas2WindowNode>(Xas2WindowNode.WidthOption, "quite long");
            Output("smooth", window, Xas2WindowNode.ValuePort);
            var events = Add<Xas2EventsNode>(Xas2EventNode.MinimumsOption, "velocity");
            Output("since", events, Xas2EventsNode.SincePort);
            var value = Add<Xas2ValueNode>(Xas2ValueNode.SignalOption, " ");
            Output("nothing", value, Xas2ValueNode.ValuePort);

            ControlSignalGraphCompilation compilation = Compile();

            Assert.That(compilation.Succeeded, Is.False);
            string[] messages = compilation.Errors.Select(e => e.Message).ToArray();
            Assert.That(messages, Has.Some.Contains("'quite long' is not a duration"));
            Assert.That(messages, Has.Some.Contains("attribute=number"));
            Assert.That(messages, Has.Some.Contains("Name a signal"));
            ControlSignalGraphMessage width = compilation.Errors.First(e => e.Message.Contains("quite long"));
            Assert.That(width.Context, Is.SameAs(window.GetOutputPortByName(Xas2WindowNode.ValuePort)), "the error points at the port");
        }

        [Test]
        public void ValueOutputs_NeedAnAttribute()
        {
            var events = Add<Xas2EventsNode>();
            Output("previous", events, Xas2EventsNode.PreviousValuePort);
            Output("since", events, Xas2EventsNode.SincePort);

            ControlSignalGraphCompilation compilation = Compile();

            Assert.That(compilation.Succeeded, Is.False);
            Assert.That(compilation.Errors.Select(e => e.Message).ToArray(),
                Has.Some.Contains("'Previous Value' needs the Value option"));
            // The trigger and the proximity outputs do not.
            Assert.That(events.Request(Xas2EventsNode.TriggerPort, out _), Is.Not.Null);
            Assert.That(events.Request(Xas2EventsNode.SincePort, out _), Is.Not.Null);
        }

        [Test]
        public void InvalidOptionsOnAnUnusedPort_DoNotStopTheGraph()
        {
            // Lead only matters to Trigger; Since is still valid.
            var events = Add<Xas2EventsNode>(Xas2EventsNode.LeadOption, "soon");
            Output("since", events, Xas2EventsNode.SincePort);
            Assert.That(Compile().Succeeded, Is.True);
        }

        [Test]
        public void Reference_WarnsAboutWhatTheFileCannotAnswer()
        {
            Xas2Analysis analysis = Xas2Rig.FixtureAnalysis();
            _objects.Add(analysis);
            Add<Xas2ReferenceNode>(Xas2ReferenceNode.AnalysisOption, analysis);
            Output("a", Add<Xas2ValueNode>(), Xas2ValueNode.ValuePort);
            Output("b", Add<Xas2ValueNode>(Xas2ValueNode.SignalOption, "mix.nothing"), Xas2ValueNode.ValuePort);
            Output("c", Add<Xas2EnvelopeNode>(Xas2EventNode.LabelOption, "cowbell"), Xas2EnvelopeNode.ValuePort);
            Output("d", Add<Xas2EventsNode>(Xas2EventNode.StreamOption, "mix.loudness"), Xas2EventsNode.SincePort);

            ControlSignalGraphCompilation compilation = Compile();

            Assert.That(compilation.Succeeded, Is.True, "a reference is a check, not a binding");
            string[] warnings = compilation.Warnings.Select(w => w.Message).ToArray();
            Assert.That(warnings.Length, Is.EqualTo(3), string.Join("\n", warnings));
            Assert.That(warnings, Has.Some.Contains("no continuous signal 'mix.nothing'"));
            Assert.That(warnings, Has.Some.Contains("no label 'cowbell'").And.Contains("kick, snare, hat"));
            Assert.That(warnings, Has.Some.Contains("is a continuous signal, not an event stream"));
            Assert.That(compilation.Dependencies, Has.Member(analysis), "the graph reimports when the file changes");
        }

        // ---- Phase 9: XAS Glide, XAS Elements and Label Map ------------------------------

        [Test]
        public void GlideNode_WritesOneRequestPerPart()
        {
            var glide = Add<Xas2GlideNode>();
            Assert.That(glide.OutputPortCount, Is.EqualTo(4));
            Xas2Request expected = Xas2Request.NewGlide("structure.sections", "intensity");
            expected.Length = new Xas2Duration(1, Xas2Unit.Beat);
            Assert.That(Name(glide, Xas2GlideNode.ValuePort), Is.EqualTo(expected.ToName()));
            expected.Part = Xas2GlidePart.Mix;
            Assert.That(Name(glide, Xas2GlideNode.MixPort), Is.EqualTo(expected.ToName()));
            Assert.That(Name(glide, Xas2GlideNode.FromPort), Does.EndWith(";part=from"));
            Assert.That(Name(glide, Xas2GlideNode.ToPort), Does.EndWith(";part=to"));

            var chords = Add<Xas2GlideNode>(
                Xas2EventNode.StreamOption, "harmony.chords",
                Xas2GlideNode.ValueOption, "root",
                Xas2GlideNode.LengthOption, "2 bars",
                Xas2GlideNode.CurveOption, Xas2Curve.Linear,
                Xas2GlideNode.PlacementOption, Xas2GlidePlacement.Centre,
                Xas2GlideNode.WrapOption, 12f);
            Assert.That(Name(chords, Xas2GlideNode.ValuePort),
                Is.EqualTo("xas:harmony.chords;op=glide;attr=root;length=2bar;curve=linear;place=centre;wrap=12"));
            for (int port = 0; port < 4; port++)
            {
                Assert.That(chords.TryDescribeOutput(port, out ControlSourceOutput output, out string error), Is.True, error);
                Assert.That(output.Combine, Is.EqualTo(ControlCombine.Last));
                Assert.That(output.Kind, Is.EqualTo(ControlSignalKind.Continuous));
            }

            var empty = Add<Xas2GlideNode>(Xas2GlideNode.ValueOption, "");
            Assert.That(empty.Request(Xas2GlideNode.ValuePort, out string why), Is.Null);
            Assert.That(why, Does.Contain("needs the Value option"));
        }

        [Test]
        public void LabelMap_IsWrittenForThePortsThatReadTheAttribute_AndNeedsAtLabel()
        {
            var roles = Add<Xas2SegmentNode>(
                Xas2EventNode.StreamOption, "structure.roles",
                Xas2SegmentNode.ValueOption, "@label",
                Xas2EventNode.LabelMapOption, "intro=0, peak=1, break=2, outro=3, *=9");
            Assert.That(Name(roles, Xas2SegmentNode.ValuePort),
                Is.EqualTo("xas:structure.roles;op=current;attr=@label;map.break=2;map.intro=0;map.outro=3;map.peak=1;mapelse=9"));
            Assert.That(Name(roles, Xas2SegmentNode.StartPort), Does.Contain("map.peak=1"));
            Assert.That(Name(roles, Xas2SegmentNode.ProgressPort), Is.EqualTo("xas:structure.roles;op=progress"),
                "ports that read no attribute take no map");

            var glide = Add<Xas2GlideNode>(Xas2GlideNode.ValueOption, "@label", Xas2EventNode.LabelMapOption, "A=0, B=1, C=2");
            Assert.That(Name(glide, Xas2GlideNode.ToPort), Does.Contain("map.A=0;map.B=1;map.C=2"));

            var wrong = Add<Xas2EventsNode>(Xas2EventsNode.ValueOption, "velocity", Xas2EventNode.LabelMapOption, "kick=1");
            Output("since", wrong, Xas2EventsNode.SincePort);
            var broken = Add<Xas2SegmentNode>(Xas2SegmentNode.ValueOption, "@label", Xas2EventNode.LabelMapOption, "A");
            Output("value", broken, Xas2SegmentNode.ValuePort);
            ControlSignalGraphCompilation compilation = Compile();
            Assert.That(compilation.Succeeded, Is.False);
            string[] messages = compilation.Errors.Select(e => e.Message).ToArray();
            Assert.That(messages, Has.Some.Contains("Label Map needs Value to be @label"));
            Assert.That(messages, Has.Some.Contains("is not 'label=number'"));
        }

        [Test]
        public void ElementsNode_HasCountOutputs_AndEachReadsItsElement()
        {
            var chroma = Add<Xas2ElementsNode>();
            Assert.That(chroma.OutputPortCount, Is.EqualTo(12));
            Assert.That(Name(chroma, "Out 0"), Is.EqualTo("xas:harmony.chroma"));
            Assert.That(Name(chroma, "Out 11"), Is.EqualTo("xas:harmony.chroma;element=11"));

            var bands = Add<Xas2ElementsNode>(
                Xas2ElementsNode.SignalOption, "mix.spectrum",
                Xas2ElementsNode.FirstOption, 12,
                Xas2ElementsNode.CountOption, 4,
                Xas2ElementsNode.GroupOption, 3,
                Xas2ElementsNode.ModeOption, Xas2ElementMode.Normalised);
            Assert.That(bands.OutputPortCount, Is.EqualTo(4));
            Assert.That(Name(bands, "Out 0"), Is.EqualTo("xas:mix.spectrum;mode=normalised;element=12;span=3"));
            Assert.That(Name(bands, "Out 3"), Is.EqualTo("xas:mix.spectrum;mode=normalised;element=21;span=3"));

            // Played from the fixture (8 spectrum bands): each output is that element, or the mean of its group.
            var eight = Add<Xas2ElementsNode>(Xas2ElementsNode.SignalOption, "mix.spectrum", Xas2ElementsNode.CountOption, 8);
            var four = Add<Xas2ElementsNode>(Xas2ElementsNode.SignalOption, "mix.spectrum", Xas2ElementsNode.CountOption, 4,
                Xas2ElementsNode.GroupOption, 2, Xas2ElementsNode.ModeOption, Xas2ElementMode.Normalised);
            for (int index = 0; index < 8; index++)
                Output("e" + index, eight, Xas2ElementsNode.PortName(index));
            for (int index = 0; index < 4; index++)
                Output("g" + index, four, Xas2ElementsNode.PortName(index));
            CompiledControlGraph graph = CompileAsset();

            using var rig = new Xas2Rig();
            rig.SetGraph(graph);
            rig.AddClip();
            rig.Build();
            Xas2Component spectrum = rig.File.GetComponent("mix.spectrum");
            foreach (double t in new[] { 0.5, 7.25, 19.0, 33.3 })
            {
                rig.Step(t);
                for (int index = 0; index < 8; index++)
                    Assert.That(rig.Output<float>("e" + index), Is.EqualTo(spectrum.Sample(t, index)).Within(1e-5), $"e{index} at {t}");
                for (int index = 0; index < 4; index++)
                {
                    double mean = (spectrum.Sample(t, 2 * index) + spectrum.Sample(t, 2 * index + 1)) / 2;
                    Assert.That(rig.Output<float>("g" + index), Is.EqualTo(spectrum.Normalise(mean)).Within(1e-5), $"g{index} at {t}");
                }
            }
            Assert.That(rig.Target.Problems, Is.Empty, string.Join("\n", rig.Target.Problems));
        }

        /// <summary>Spike K2: Count changes the ports; wires on the ports that remain survive.</summary>
        [Test]
        public void ElementsNode_CountChangesThePorts_AndKeepsTheWiresThatRemain()
        {
            var node = Add<Xas2ElementsNode>(Xas2ElementsNode.SignalOption, "mix.spectrum", Xas2ElementsNode.CountOption, 8);
            Output("low", node, "Out 1");
            Output("high", node, "Out 6");
            Assert.That(node.GetOutputPortByName("Out 1").IsConnected, Is.True);

            Assert.That(node.GetNodeOptionByName(Xas2ElementsNode.CountOption).TrySetValue(4), Is.True);
            node.DefineNode();
            Assert.That(node.OutputPortCount, Is.EqualTo(4));
            Assert.That(node.GetOutputPortByName("Out 1").IsConnected, Is.True, "the wire on a port that remains survives");
            Assert.That(node.GetOutputPortByName("Out 6"), Is.Null);

            Assert.That(node.GetNodeOptionByName(Xas2ElementsNode.FirstOption).TrySetValue(2), Is.True);
            node.DefineNode();
            Assert.That(node.GetOutputPortByName("Out 1").IsConnected, Is.True, "First does not rename the ports");
            Assert.That(Name(node, "Out 1"), Is.EqualTo("xas:mix.spectrum;element=3"));
        }

        [Test]
        public void Reference_WarnsAboutGlidesAndElementsTheFileCannotAnswer()
        {
            Xas2Analysis analysis = Xas2Rig.FixtureAnalysis();
            _objects.Add(analysis);
            Add<Xas2ReferenceNode>(Xas2ReferenceNode.AnalysisOption, analysis);
            Output("a", Add<Xas2GlideNode>(), Xas2GlideNode.ValuePort);
            Output("b", Add<Xas2GlideNode>(Xas2GlideNode.ValueOption, "loudness"), Xas2GlideNode.ValuePort);
            Output("c", Add<Xas2ElementsNode>(Xas2ElementsNode.SignalOption, "mix.spectrum", Xas2ElementsNode.CountOption, 4,
                Xas2ElementsNode.GroupOption, 3), "Out 3");
            Output("d", Add<Xas2ElementsNode>(), "Out 0");

            ControlSignalGraphCompilation compilation = Compile();

            Assert.That(compilation.Succeeded, Is.True);
            string[] warnings = compilation.Warnings.Select(w => w.Message).ToArray();
            Assert.That(warnings.Length, Is.EqualTo(3), string.Join("\n", warnings));
            Assert.That(warnings, Has.Some.Contains("no attribute 'loudness'"));
            Assert.That(warnings, Has.Some.Contains("elements 9 to 11 do not exist"));
            Assert.That(warnings, Has.Some.Contains("no continuous signal 'harmony.chroma'"));
        }

        // ---- Phase 10: lanes ------------------------------------------------------------

        /// <summary>The request names of a node with lanes, lane by lane, for one port.</summary>
        private static string[] LaneNames(Xas2Node node, string port)
        {
            int index = -1;
            for (int candidate = 0; candidate < node.OutputPortCount; candidate++)
                if (node.GetOutputPort(candidate).Name == port)
                    index = candidate;
            Assert.That(index, Is.GreaterThanOrEqualTo(0), port);
            Assert.That(node.LaneKeys, Is.Not.Null, "the node has lanes");
            var names = new string[node.LaneKeys.Count];
            for (int lane = 0; lane < names.Length; lane++)
            {
                Assert.That(node.TryDescribeOutput(index, lane, out ControlSourceOutput output, out string error), Is.True, error);
                names[lane] = output.Name;
            }
            return names;
        }

        private static readonly object[] LaneRows =
        {
            new object[] { "Window: the loudness of every stem", typeof(Xas2WindowNode), Xas2WindowNode.ValuePort,
                new[] { "bass", "drums", "instruments", "melody" }, Xas2WindowNode.SignalOption, "{i}.loudness" },
            new object[] { "Envelope: a punch per drum class", typeof(Xas2EnvelopeNode), Xas2EnvelopeNode.ValuePort,
                new[] { "kick", "snare", "hat" }, Xas2EventNode.LabelOption, "{i}" },
            new object[] { "Envelope: a punch per accent level", typeof(Xas2EnvelopeNode), Xas2EnvelopeNode.ValuePort,
                new[] { "1", "2", "3", "4", "5" }, Xas2EventNode.MinimumsOption, "level={i}" },
            new object[] { "Envelope: onsets per band", typeof(Xas2EnvelopeNode), Xas2EnvelopeNode.ValuePort,
                new[] { "full", "low", "mid", "high" }, Xas2EventNode.ChannelOption, "{i}" },
            new object[] { "Value: the seven bands", typeof(Xas2ValueNode), Xas2ValueNode.ValuePort,
                new[] { "sub", "bass", "lowmid", "mid", "highmid", "presence", "air" }, Xas2ValueNode.SignalOption, "mix.band.{i}" },
            new object[] { "Value: three unrelated signals", typeof(Xas2ValueNode), Xas2ValueNode.ValuePort,
                new[] { "harmony.majorness", "harmony.tension", "harmony.clarity" }, Xas2ValueNode.SignalOption, "{i}" }
        };

        private Xas2Node AddXas(Type type, params object[] options)
        {
            MethodInfo add = typeof(Xas2NodeTests).GetMethod(nameof(Add), BindingFlags.NonPublic | BindingFlags.Instance)
                .MakeGenericMethod(type);
            return (Xas2Node)add.Invoke(this, new object[] { options });
        }

        [TestCaseSource(nameof(LaneRows))]
        public void Lanes_WriteTheRequestsWrittenByHand(string row, Type type, string port, string[] keys, string option, string pattern)
        {
            string stream = type == typeof(Xas2EnvelopeNode) && option != Xas2EventNode.LabelOption
                ? option == Xas2EventNode.MinimumsOption ? "director.accents" : "mix.onsets"
                : "drums.hits";
            object[] Options(string value) => type == typeof(Xas2EnvelopeNode)
                ? new object[] { Xas2EventNode.StreamOption, stream, option, value }
                : new object[] { option, value };

            Xas2Node laned = AddXas(type, Options(pattern).Concat(new object[] { Xas2Node.LanesOption, string.Join(", ", keys) }).ToArray());
            string[] expected = keys.Select(key => Name(AddXas(type, Options(pattern.Replace("{i}", key))), port)).ToArray();
            Assert.That(LaneNames(laned, port), Is.EqualTo(expected), row);
        }

        [Test]
        public void Lanes_CompileToOneInputPerLane_OnOneWire()
        {
            var envelope = Add<Xas2EnvelopeNode>(Xas2EventNode.LabelOption, "{i}", Xas2Node.LanesOption, "kick, snare, hat");
            var events = Add<Xas2EventsNode>(Xas2EventNode.LabelOption, "{i}", Xas2Node.LanesOption, "kick, snare, hat");
            Output("punch.{i}", envelope, Xas2EnvelopeNode.ValuePort);
            Output("since.{i}", events, Xas2EventsNode.SincePort);
            ControlSignalGraphCompilation compilation = Compile();
            Assert.That(compilation.Succeeded, Is.True, () => string.Join("\n", compilation.Errors.Select(e => e.Message)));
            CompiledControlGraph graph = compilation.Result.CreateAsset();
            _objects.Add(graph);
            Assert.That(graph.InputCount, Is.EqualTo(6));
            Assert.That(InputNames(graph), Has.Member("xas:drums.hits;label=snare;op=since"));
            var outputs = new List<string>();
            for (int index = 0; index < graph.OutputCount; index++)
                outputs.Add(graph.GetOutput(index).Name);
            Assert.That(outputs, Is.EquivalentTo(new[]
                { "punch.kick", "punch.snare", "punch.hat", "since.kick", "since.snare", "since.hat" }));

            // ×N on the node's ports.
            _graph.ShowLanes(compilation);
            Assert.That(events.GetOutputPortByName(Xas2EventsNode.SincePort).DisplayName, Is.EqualTo(Xas2EventsNode.SincePort + " ×3"));
            Assert.That(events.GetOutputPortByName(Xas2EventsNode.UntilPort).DisplayName, Is.EqualTo(Xas2EventsNode.UntilPort),
                "an unconnected port carries nothing");
        }

        [Test]
        public void Lanes_WithoutPlaceholder_OrPlaceholderWithoutLanes_AreErrors()
        {
            var same = Add<Xas2ValueNode>(Xas2Node.LanesOption, "a, b");
            var loose = Add<Xas2ValueNode>(Xas2ValueNode.SignalOption, "mix.{i}");
            var bad = Add<Xas2ValueNode>(Xas2ValueNode.SignalOption, "mix.{i}", Xas2Node.LanesOption, "0..x");
            Output("same.{i}", same, Xas2ValueNode.ValuePort);
            Output("loose", loose, Xas2ValueNode.ValuePort);
            Output("bad", bad, Xas2ValueNode.ValuePort);
            ControlSignalGraphCompilation compilation = Compile();
            Assert.That(compilation.Succeeded, Is.False);
            string[] messages = compilation.Errors.Select(e => e.Message).ToArray();
            Assert.That(messages, Has.Some.Contains("no text option holds {i}"));
            Assert.That(messages, Has.Some.Contains("Signal holds {i}, but Lanes is empty"));
            Assert.That(messages, Has.Some.Contains("Lanes '0..x'"));
            Assert.That(compilation.Errors.Select(e => e.Context), Has.Some.SameAs(same.GetOutputPortByName(Xas2ValueNode.ValuePort)),
                "the error is on the port");
        }

        [Test]
        public void ElementsAsLanes_GiveTheNamesItsPortsGive_AndReadUpTo64()
        {
            var ports = Add<Xas2ElementsNode>(Xas2ElementsNode.SignalOption, "mix.spectrum", Xas2ElementsNode.FirstOption, 2,
                Xas2ElementsNode.CountOption, 6, Xas2ElementsNode.GroupOption, 2);
            var lanes = Add<Xas2ElementsNode>(Xas2ElementsNode.SignalOption, "mix.spectrum", Xas2ElementsNode.FirstOption, 2,
                Xas2ElementsNode.CountOption, 6, Xas2ElementsNode.GroupOption, 2,
                Xas2ElementsNode.OutputsOption, Xas2ElementOutputs.Lanes);
            Assert.That(lanes.OutputPortCount, Is.EqualTo(1));
            Assert.That(lanes.LaneKeys, Is.EqualTo(new[] { "0", "1", "2", "3", "4", "5" }));
            Assert.That(LaneNames(lanes, Xas2ElementsNode.LanePort),
                Is.EqualTo(Enumerable.Range(0, 6).Select(k => Name(ports, Xas2ElementsNode.PortName(k))).ToArray()));

            var wide = Add<Xas2ElementsNode>(Xas2ElementsNode.SignalOption, "mix.spectrum", Xas2ElementsNode.CountOption, 64,
                Xas2ElementsNode.OutputsOption, Xas2ElementOutputs.Lanes);
            Assert.That(wide.LaneKeys.Count, Is.EqualTo(64), "Count goes to 64 as lanes");
            Assert.That(ports.Count, Is.LessThanOrEqualTo(Xas2ElementsNode.MaximumCount));

            var spectrum = Add<Xas2ElementsNode>(Xas2ElementsNode.SignalOption, "mix.spectrum", Xas2ElementsNode.CountOption, 24,
                Xas2ElementsNode.OutputsOption, Xas2ElementOutputs.Lanes);
            Output("band.{i}", spectrum, Xas2ElementsNode.LanePort);
            var nested = Add<Xas2ElementsNode>(Xas2ElementsNode.OutputsOption, Xas2ElementOutputs.Lanes, Xas2Node.LanesOption, "a, b");
            Assert.That(nested.LaneKeys, Is.Null, "no lanes within lanes");
            Assert.That(nested.TryDescribeOutput(0, out _, out string nestedError), Is.False);
            Assert.That(nestedError, Does.Contain("Lanes must be empty while Outputs is Lanes"));

            CompiledControlGraph graph = CompileAsset();
            Assert.That(graph.InputCount, Is.EqualTo(24), "24 bands in one node");
            Assert.That(InputNames(graph), Has.Member("xas:mix.spectrum;element=23"));
        }

        [Test]
        public void ElementsAsLanes_PlayTheElements()
        {
            var eight = Add<Xas2ElementsNode>(Xas2ElementsNode.SignalOption, "mix.spectrum", Xas2ElementsNode.CountOption, 8,
                Xas2ElementsNode.OutputsOption, Xas2ElementOutputs.Lanes);
            var remap = Add<RemapNode>();
            Connect(eight, Xas2ElementsNode.LanePort, remap, "In");
            SetPort(remap, "Out Max", 2f);
            Output("e.{i}", remap, "Out");
            CompiledControlGraph graph = CompileAsset();
            Assert.That(graph.OperationCount, Is.EqualTo(8), "one Remap per lane");

            using var rig = new Xas2Rig();
            rig.SetGraph(graph);
            rig.AddClip();
            rig.Build();
            Xas2Component spectrum = rig.File.GetComponent("mix.spectrum");
            foreach (double t in new[] { 0.5, 7.25, 19.0 })
            {
                rig.Step(t);
                for (int index = 0; index < 8; index++)
                    Assert.That(rig.Output<float>("e." + index), Is.EqualTo(2 * spectrum.Sample(t, index)).Within(1e-5), $"e.{index} at {t}");
            }
            Assert.That(rig.Target.Problems, Is.Empty, string.Join("\n", rig.Target.Problems));
        }

        [Test]
        public void Reference_WarningNamesTheLane()
        {
            Xas2Analysis analysis = Xas2Rig.FixtureAnalysis();
            _objects.Add(analysis);
            Add<Xas2ReferenceNode>(Xas2ReferenceNode.AnalysisOption, analysis);
            Output("p.{i}", Add<Xas2EnvelopeNode>(Xas2EventNode.LabelOption, "{i}", Xas2Node.LanesOption, "kick, cowbell"),
                Xas2EnvelopeNode.ValuePort);
            ControlSignalGraphCompilation compilation = Compile();
            Assert.That(compilation.Succeeded, Is.True);
            string[] warnings = compilation.Warnings.Select(w => w.Message).ToArray();
            Assert.That(warnings.Length, Is.EqualTo(1), string.Join("\n", warnings));
            Assert.That(warnings[0], Does.Contain("for lane 'cowbell'").And.Contains("no label 'cowbell'"));
        }

        [Test]
        public void ClipReportAndSelection_ListEveryLane()
        {
            Xas2Analysis analysis = Xas2Rig.FixtureAnalysis();
            _objects.Add(analysis);
            Output("w.{i}", Add<Xas2WindowNode>(Xas2WindowNode.SignalOption, "{i}", Xas2Node.LanesOption, "mix.loudness, director.tension"),
                Xas2WindowNode.ValuePort);
            Output("s.{i}", Add<Xas2EventsNode>(Xas2EventNode.LabelOption, "{i}", Xas2Node.LanesOption, "kick, snare, hat"),
                Xas2EventsNode.SincePort);
            CompiledControlGraph graph = CompileAsset();

            List<Xas2ClipReportRow> rows = Xas2ClipReport.Build(analysis, graph, "xas");
            Assert.That(rows.Count, Is.EqualTo(5), "one row per lane");
            Assert.That(rows.Select(row => row.Request), Has.Member("xas:drums.hits;label=hat;op=since"));

            var names = new List<string>();
            Xas2SelectionWriter.AddGraph(graph, "xas", names);
            Assert.That(names, Is.SupersetOf(new[] { "mix.loudness", "director.tension", "drums.hits" }));
        }

        // ---- shared curves ----------------------------------------------------------

        [Test]
        public void ControlEase_AgreesWithTheReaderCurves()
        {
            foreach (Xas2Curve curve in (Xas2Curve[])Enum.GetValues(typeof(Xas2Curve)))
            {
                var ease = (ControlEaseCurve)(int)curve;
                Assert.That(ease.ToString(), Is.EqualTo(curve.ToString()), "the enums line up by name");
                for (int step = -2; step <= 22; step++)
                {
                    double u = step / 20.0;
                    Assert.That(ControlEase.Rise(u, ease), Is.EqualTo(Xas2Ops.Rise(u, curve)), $"rise {curve} {u}");
                    Assert.That(ControlEase.Fall(u, ease), Is.EqualTo(Xas2Ops.Fall(u, curve)), $"fall {curve} {u}");
                }
            }
        }

        [Test]
        public void PulseShape_AgreesWithTheSourceEnvelope()
        {
            // Kicks are 1 s apart, so only the nearest two shape the value: where the two must agree.
            var kicks = Add<Xas2EventsNode>(Xas2EventNode.StreamOption, "drums.hits", Xas2EventNode.LabelOption, "kick");
            var pulse = Add<PulseShapeNode>("Fall", ControlEaseCurve.EaseOut);
            Connect(kicks, Xas2EventsNode.SincePort, pulse, "Since");
            Connect(kicks, Xas2EventsNode.UntilPort, pulse, "Until");
            SetPort(pulse, "Attack", 0.04f);
            SetPort(pulse, "Hold", 0.05f);
            SetPort(pulse, "Decay", 0.3f);
            Output("pulse", pulse, "Out");
            var envelope = Add<Xas2EnvelopeNode>(
                Xas2EventNode.StreamOption, "drums.hits", Xas2EventNode.LabelOption, "kick",
                Xas2EnvelopeNode.AttackOption, "40 ms", Xas2EnvelopeNode.HoldOption, "50 ms",
                Xas2EnvelopeNode.DecayOption, "300 ms", Xas2EnvelopeNode.LeadOption, "attack",
                Xas2EnvelopeNode.FallOption, Xas2Curve.EaseOut);
            Output("envelope", envelope, Xas2EnvelopeNode.ValuePort);

            using var rig = new Xas2Rig();
            rig.SetGraph(CompileAsset());
            rig.AddClip();
            rig.Build();

            float peak = 0f;
            int shaped = 0;
            for (int frame = 0; frame <= 20 * 120; frame++)
            {
                double t = 0.25 + frame / 120.0;
                rig.Step(t);
                float fromSource = rig.Output<float>("envelope");
                float fromNode = rig.Output<float>("pulse");
                Assert.That(fromNode, Is.EqualTo(fromSource).Within(2e-4f), $"t = {t}");
                peak = Math.Max(peak, fromSource);
                if (fromSource > 0.01f && fromSource < 0.99f)
                    shaped++;
            }
            Assert.That(peak, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(shaped, Is.GreaterThan(400), "the comparison covered attacks and decays");
        }

        // ---- worked examples (Phase 7 section 10) -----------------------------------

        private static readonly Color[] SectionColours =
        {
            new(0.9f, 0.2f, 0.1f, 1f), new(0.1f, 0.5f, 0.9f, 1f), new(0.2f, 0.8f, 0.3f, 1f)
        };

        [Test]
        public void WorkedExamples_CompileLayOutAndPlay()
        {
            // 1. Kick punch that lands on the hit.
            var punch = Add<Xas2EnvelopeNode>(
                Xas2EventNode.StreamOption, "drums.hits", Xas2EventNode.LabelOption, "kick",
                Xas2EnvelopeNode.AttackOption, "40 ms", Xas2EnvelopeNode.LeadOption, "40 ms",
                Xas2EnvelopeNode.DecayOption, "300 ms", Xas2EnvelopeNode.FallOption, Xas2Curve.EaseOut,
                Xas2EnvelopeNode.ScaleByOption, "velocity");
            Output("kick.punch", punch, Xas2EnvelopeNode.ValuePort);

            // 2. The same kicks, another response.
            var glow = Add<Xas2EnvelopeNode>(
                Xas2EventNode.StreamOption, "drums.hits", Xas2EventNode.LabelOption, "kick",
                Xas2EnvelopeNode.DecayOption, "1/2 beat");
            Output("kick.glow", glow, Xas2EnvelopeNode.ValuePort);

            // 3. Build into a drop.
            var build = Add<Xas2ApproachNode>(
                Xas2EventNode.StreamOption, "structure.drops", Xas2ApproachNode.LengthOption, "4 bars",
                Xas2ApproachNode.CurveOption, Xas2Curve.EaseIn, Xas2ApproachNode.ReleaseOption, "1 beat");
            Output("drop.build", build, Xas2ApproachNode.ValuePort);

            // 4. The same, with the length driven from outside the file.
            var drops = Add<Xas2EventsNode>(Xas2EventNode.StreamOption, "structure.drops", Xas2EventsNode.UnitOption, Xas2Unit.Bar);
            var length = Add<ControlInputNode>(ControlInputNode.NameOption, "build.length");
            var driven = Add<RampToNode>("Curve", ControlEaseCurve.EaseIn);
            Connect(drops, Xas2EventsNode.UntilPort, driven, "Until");
            Connect(length, ControlInputNode.ValuePort, driven, "Length");
            Output("drop.driven", driven, "Out");

            // 5. Section colours that blend early.
            var sections = Add<Xas2SegmentNode>(
                Xas2EventNode.StreamOption, "structure.sections", Xas2SegmentNode.ValueOption, "cluster",
                Xas2SegmentNode.UnitOption, Xas2Unit.Bar);
            var current = Add<SelectNNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Color, ControlOpNode.CountOption, 3);
            var next = Add<SelectNNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Color, ControlOpNode.CountOption, 3);
            for (int index = 0; index < SectionColours.Length; index++)
            {
                var colour = Add<ColorConstantNode>(ConstantNodeBase.ValueOption, SectionColours[index]);
                Connect(colour, "Value", current, $"In {index}");
                Connect(colour, "Value", next, $"In {index}");
            }
            Connect(sections, Xas2SegmentNode.ValuePort, current, "Index");
            Connect(sections, Xas2SegmentNode.NextValuePort, next, "Index");
            var early = Add<RampToNode>();
            Connect(sections, Xas2SegmentNode.RemainingPort, early, "Until");
            SetPort(early, "Length", 2f);
            var blend = Add<LerpNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Color);
            Connect(current, "Out", blend, "A");
            Connect(next, "Out", blend, "B");
            Connect(early, "Out", blend, "T");
            Output("section.colour", blend, "Out", ControlSignalKind.Continuous, ControlValueTypeOption.Color);

            // 6. Tempo-locked motion.
            var time = Add<Xas2MusicalTimeNode>();
            var phase = Add<PhaseNode>();
            Connect(time, Xas2MusicalTimeNode.BeatPositionPort, phase, "Position");
            SetPort(phase, "Rate", 0.5f);
            var sine = Add<SinNode>();
            Connect(phase, "Out", sine, "In");
            Output("beat.motion", sine, "Out");

            // 7. Sixteenth-note strobe in the peaks only.
            var grid = Add<GridTriggerNode>();
            Connect(time, Xas2MusicalTimeNode.BeatPositionPort, grid, "Position");
            SetPort(grid, "Division", 0.25f);
            var roles = Add<Xas2SegmentNode>(Xas2EventNode.StreamOption, "structure.roles", Xas2EventNode.LabelOption, "peak");
            var gate = Add<EventGateNode>();
            Connect(grid, "Step", gate, "In");
            Connect(roles, Xas2SegmentNode.ActivePort, gate, "Gate");
            var strobe = Add<EnvelopeNode>("Scale", ControlEnvelopeScale.None, "Attack", 0f, "Decay", 0.05f, "Sustain", 0f, "Release", 0f);
            Connect(gate, "Out", strobe, "Trigger");
            Output("strobe", strobe, "Out");
            Output("strobe.steps", gate, "Out", ControlSignalKind.Event);
            Output("peak", roles, Xas2SegmentNode.ActivePort);

            // 8. Smoothing without lag.
            var smooth = Add<Xas2WindowNode>(
                Xas2WindowNode.SignalOption, "mix.loudness", Xas2WindowNode.WidthOption, "400 ms",
                Xas2WindowNode.AlignmentOption, Xas2Alignment.Centred, Xas2WindowNode.ShapeOption, Xas2Shape.Gaussian);
            Output("loudness.smooth", smooth, Xas2WindowNode.ValuePort);

            // 9. A camera that moves before the music does.
            var tension = Add<Xas2ValueNode>(Xas2ValueNode.SignalOption, "director.tension", Xas2ValueNode.OffsetOption, "2 bars");
            Output("tension.ahead", tension, Xas2ValueNode.ValuePort);

            CompiledControlGraph graph = CompileAsset();
            Assert.That(ControlGraphLayout.Check(_graph), Is.Empty, () => string.Join("\n", ControlGraphLayout.Check(_graph))
                + "\n" + string.Join("\n", _graph.GetNodes().Select((node, index) =>
                    $"#{index} {node.GetType().Name} at {node.Position} size {ControlGraphLayout.EstimateSize(node)}")));
            Assert.That(graph.InputCount, Is.EqualTo(12), string.Join("\n", InputNames(graph)));

            using var rig = new Xas2Rig();
            rig.SetGraph(graph);
            rig.AddClip();
            rig.Build();
            Xas2File file = rig.File;
            Assert.That(rig.Target.Problems, Is.Empty, string.Join("\n", rig.Target.Problems));

            // Pass-through examples equal what their request delivers.
            (string Output, string Input)[] direct =
            {
                ("kick.punch", Name(punch, Xas2EnvelopeNode.ValuePort)),
                ("kick.glow", Name(glow, Xas2EnvelopeNode.ValuePort)),
                ("drop.build", Name(build, Xas2ApproachNode.ValuePort)),
                ("loudness.smooth", Name(smooth, Xas2WindowNode.ValuePort)),
                ("tension.ahead", Name(tension, Xas2ValueNode.ValuePort))
            };

            Xas2EventView sectionView = rig.View("structure.sections");
            int cluster = sectionView.Events.Info.AttributeIndex("cluster");
            Xas2Component beat = file.GetPosition(Xas2Unit.Beat);
            Xas2Component tensionSignal = file.GetComponent("director.tension");
            Xas2Component bar = file.GetPosition(Xas2Unit.Bar);

            int strobeSteps = 0, peakFrames = 0, blended = 0, motionFrames = 0;
            float punchPeak = 0f, buildPeak = 0f, strobePeak = 0f;
            const double step = 1.0 / 60;
            // The clip ends at the file's duration, and its end is exclusive: stop one frame short of it.
            int frames = (int)Math.Ceiling(file.Duration / step) - 1;
            for (int frame = 0; frame <= frames; frame++)
            {
                double t = frame * step;
                rig.Step(t);
                Assert.That(rig.Target.Problems, Is.Empty, string.Join("\n", rig.Target.Problems));

                foreach ((string output, string input) in direct)
                {
                    Assert.That(rig.Target.TryGetInputValue(input, out float delivered), Is.True,
                        () => $"{input} at {t}; inputs:\n{string.Join("\n", InputNames(graph))}");
                    Assert.That(rig.Output<float>(output), Is.EqualTo(delivered), $"{output} at {t}");
                }
                punchPeak = Math.Max(punchPeak, rig.Output<float>("kick.punch"));
                buildPeak = Math.Max(buildPeak, rig.Output<float>("drop.build"));

                // 9: the value two bars ahead.
                double ahead = t + Xas2Ops.Span(bar, t, 2, Xas2Direction.Forward);
                Assert.That(rig.Output<float>("tension.ahead"), Is.EqualTo((float)tensionSignal.Sample(ahead)).Within(1e-5f), $"tension at {t}");

                // 6: a cycle every two beats.
                double cycle = beat.SamplePosition(t) * 0.5;
                double fraction = cycle - Math.Floor(cycle);
                // The phase jumps from 1 to 0 where it wraps; a frame that lands on the wrap may fall on either side
                // (the graph carries the position as a float), so it is not compared.
                if (fraction > 1e-4 && fraction < 1 - 1e-4)
                {
                    Assert.That(rig.Output<float>("beat.motion"), Is.EqualTo(Mathf.Sin((float)fraction)).Within(2e-3f), $"motion at {t}");
                    motionFrames++;
                }

                // 5: this section's colour, blending into the next over the last two bars.
                int index = Xas2Ops.SegmentAt(sectionView, t);
                if (index >= 0 && index + 1 < sectionView.Count && t < sectionView.End(index) - 1e-3)
                {
                    Color from = SectionColours[(int)sectionView.Attribute(index, cluster)];
                    Color to = SectionColours[(int)sectionView.Attribute(index + 1, cluster)];
                    double remaining = Xas2Ops.Distance(file, Xas2Unit.Bar, t, sectionView.End(index));
                    float amount = (float)ControlEase.RampTo(remaining, 2, ControlEaseCurve.Linear);
                    Color expected = Color.Lerp(from, to, amount);
                    Color actual = rig.Output<Color>("section.colour");
                    Assert.That(Vector4.Distance(actual, expected), Is.LessThan(2e-3f), $"colour at {t}: {actual} vs {expected}");
                    if (amount > 0.05f && amount < 0.95f)
                        blended++;
                }

                // 7: steps pass only while a peak section plays.
                bool peak = rig.Output<float>("peak") >= 0.5f;
                int steps = rig.OutputEventCount("strobe.steps");
                if (!peak)
                    Assert.That(steps, Is.EqualTo(0), $"a step outside the peaks at {t}");
                strobeSteps += steps;
                peakFrames += peak ? 1 : 0;
                strobePeak = Math.Max(strobePeak, rig.Output<float>("strobe"));
            }

            Assert.That(punchPeak, Is.GreaterThan(0.3f), "kicks punched");
            Assert.That(buildPeak, Is.GreaterThan(0.9f), "a drop was approached");
            Assert.That(motionFrames, Is.GreaterThan(frames * 9 / 10), "the tempo-locked motion was compared on nearly every frame");
            Assert.That(blended, Is.GreaterThan(100), "section colours blended before the boundaries");
            Assert.That(peakFrames, Is.GreaterThan(60), "the fixture has a peak section");
            Assert.That(strobeSteps, Is.GreaterThan(8), "sixteenths fired in the peaks");
            Assert.That(strobePeak, Is.GreaterThan(0.2f));
        }
    }
}
