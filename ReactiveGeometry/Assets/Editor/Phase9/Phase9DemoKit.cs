using System;
using System.Collections.Generic;
using System.Linq;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Signals.Xas;
using Sonosthesia.Signals.Xas.Editor;
using Sonosthesia.Xas;
using TMPro;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using static Sonosthesia.Editor.ControlSignalsDemoUtility;
using Object = UnityEngine.Object;

namespace Sonosthesia.Editor
{
    /// <summary>One argument of a Text Value label: an output of the graph and how it is shown.</summary>
    internal readonly struct TextArg
    {
        public readonly INode Node;
        public readonly string Port;
        public readonly TextValueMode Mode;
        public readonly float Add;
        public readonly float Step;

        public TextArg(INode node, string port, TextValueMode mode = TextValueMode.Number, float add = 0f, float step = 0.1f)
        {
            Node = node;
            Port = port;
            Mode = mode;
            Add = add;
            Step = step;
        }
    }

    /// <summary>
    /// The kit the Phase 9 scene builders are written with: a stage (camera,
    /// light, floor, title, caption, target, director, audio), the graph, and
    /// one helper per kind of element, each of which adds its chain to the
    /// graph, its object to the scene and its route to the target. Builders
    /// are lists of elements and never place a graph node
    /// (<see cref="ControlGraphLayout"/> does, in <see cref="Finish"/>).
    /// </summary>
    internal sealed class Phase9DemoKit
    {
        public const string Root = Phase9DemoTrack.Root;
        public const string SharedTimelinePath = Root + "/DemoTimeline.playable";
        /// <summary>Outputs fed by a node with memory end with this; the scene tests do not compare them across a seek.</summary>
        public const string MemorySuffix = ".mem";
        public const string EmptyLabel = "—";

        public static readonly Color Ink = new(0.92f, 0.92f, 0.95f, 1f);
        public static readonly Color Dim = new(0.6f, 0.62f, 0.7f, 1f);

        private readonly List<ControlRoute> _routes = new();
        private readonly HashSet<string> _outputs = new();
        private readonly List<string> _skipped = new();
        private readonly string _folder;
        private readonly string _name;
        private readonly Scene _scene;
        private int _materials;

        public ControlSignalGraph Graph { get; }
        public Xas2Analysis Analysis { get; }
        public Xas2Catalogue Catalogue => Analysis.File.Catalogue;
        public ControlSignalTarget Target { get; }
        public PlayableDirector Director { get; }
        public string GraphPath => $"{_folder}/{_name}.controlgraph";
        public string ScenePath => $"{_folder}/{_name}.unity";

        private Phase9DemoKit(string folder, string name, Scene scene, Xas2Analysis analysis, ControlSignalTarget target, PlayableDirector director)
        {
            _folder = folder;
            _name = name;
            _scene = scene;
            Analysis = analysis;
            Target = target;
            Director = director;
            Graph = NewGraph(GraphPath);
            // Names the file the graph is written against: what it lacks is an import warning.
            Add<Xas2ReferenceNode>(Graph, Xas2ReferenceNode.AnalysisOption, analysis);
        }

        // ---- Stage ----------------------------------------------------------

        /// <summary>
        /// A new scene with a camera, a light, a floor, a title and a caption
        /// that says what drives what, a target, and a director that plays
        /// <paramref name="timeline"/> into it (and its audio, when given).
        /// </summary>
        public static Phase9DemoKit Stage(string folder, string name, string title, string caption,
            Func<(Xas2Analysis analysis, TimelineAsset timeline, AudioClip audio)> assets,
            Vector3? camera = null, Vector3? lookAt = null, float floorWidth = 21f)
        {
            EnsureFolder(folder);
            Scene scene = NewScene(camera ?? new Vector3(0, 3.3f, -16f), lookAt ?? new Vector3(0, 2.6f, 0));
            // Assets are loaded after the scene exists: creating a scene unloads what nothing refers to.
            (Xas2Analysis analysis, TimelineAsset timeline, AudioClip audio) = assets();

            Camera view = Camera.main;
            if (view != null)
            {
                view.clearFlags = CameraClearFlags.SolidColor;
                view.backgroundColor = new Color(0.07f, 0.075f, 0.09f, 1f);
                view.fieldOfView = 40f;
            }
            GameObject floor = Primitive(PrimitiveType.Cube, "Floor", new Vector3(0, -0.1f, 2.5f));
            floor.transform.localScale = new Vector3(floorWidth, 0.2f, 7f);
            floor.GetComponent<MeshRenderer>().sharedMaterial = Material(folder, name, "Floor", new Color(0.16f, 0.17f, 0.2f));

            TextMeshPro heading = NewLabel(title, new Vector3(0, 7.0f, 2f), 1.0f, Ink, "Title", width: 20f);
            heading.fontStyle = FontStyles.Bold;
            NewLabel(caption, new Vector3(0, 5.9f, 2f), 0.36f, Dim, "Caption", width: 20f);

            ControlSignalTarget target = new GameObject("Control Target").AddComponent<ControlSignalTarget>();
            PlayableDirector director = new GameObject("Timeline").AddComponent<PlayableDirector>();
            director.playableAsset = timeline;
            director.playOnAwake = true;
            director.extrapolationMode = DirectorWrapMode.Loop;
            // Spike K3: the audio clock keeps sound and signals in step.
            director.timeUpdateMode = audio != null ? DirectorUpdateMode.DSPClock : DirectorUpdateMode.GameTime;
            AudioSource source = null;
            if (audio != null)
            {
                source = director.gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
            }
            foreach (PlayableBinding output in timeline.outputs)
            {
                if (output.sourceObject is AudioTrack)
                    director.SetGenericBinding(output.sourceObject, source);
                else if (output.sourceObject is TrackAsset)
                    director.SetGenericBinding(output.sourceObject, target);
            }
            return new Phase9DemoKit(folder, name, scene, analysis, target, director);
        }

        /// <summary>The shared Timeline of the demo track: an XAS 2 track with one clip of the whole analysis, and its audio.</summary>
        public static (Xas2Analysis, TimelineAsset, AudioClip) DemoTrack()
        {
            Phase9DemoTrack.Load(out Xas2Analysis analysis, out AudioClip audio);
            TimelineAsset timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(SharedTimelinePath);
            if (timeline == null || !Plays(timeline, analysis, audio))
                timeline = CreateSharedTimeline(analysis, audio);
            return (analysis, timeline, audio);
        }

        private static bool Plays(TimelineAsset timeline, Xas2Analysis analysis, AudioClip audio)
        {
            bool xas = false, sound = false;
            foreach (TrackAsset track in timeline.GetRootTracks())
                foreach (TimelineClip clip in track.GetClips())
                {
                    xas |= clip.asset is Xas2Clip x && x.Analysis == analysis && Math.Abs(clip.duration - analysis.Duration) < 1e-3;
                    sound |= clip.asset is AudioPlayableAsset a && a.clip == audio;
                }
            return xas && sound;
        }

        public static TimelineAsset CreateSharedTimeline(Xas2Analysis analysis, AudioClip audio)
        {
            EnsureFolder(Root);
            TimelineAsset timeline = NewTimeline(SharedTimelinePath);
            AddXas2Clip(timeline, analysis);
            AudioTrack sound = timeline.CreateTrack<AudioTrack>(null, "Audio");
            TimelineClip clip = sound.CreateClip(audio);
            clip.start = 0;
            clip.duration = Math.Min(audio.length, analysis.Duration);
            EditorUtility.SetDirty(timeline);
            AssetDatabase.SaveAssets();
            return timeline;
        }

        public static void AddXas2Clip(TimelineAsset timeline, Xas2Analysis analysis)
        {
            Xas2Track track = timeline.CreateTrack<Xas2Track>(null, "XAS 2");
            TimelineClip clip = track.CreateClip<Xas2Clip>();
            ((Xas2Clip)clip.asset).Analysis = analysis;
            clip.start = 0;
            clip.duration = analysis.Duration;
            clip.displayName = analysis.name;
        }

        // ---- What the file has -----------------------------------------------

        /// <summary>
        /// True when the file has every signal named. Otherwise the element is
        /// left out, which is logged once when the scene is saved, so that a
        /// generated graph never asks the track for something it lacks.
        /// </summary>
        public bool Has(string element, params string[] signals)
        {
            string[] missing = signals.Where(signal => !Phase9DemoTrack.Has(Catalogue, signal)).ToArray();
            if (missing.Length == 0)
                return true;
            _skipped.Add($"{element} (no {string.Join(", ", missing)})");
            return false;
        }

        public bool HasLabel(string stream, string label) =>
            Array.IndexOf(Phase9DemoTrack.Labels(Catalogue, stream), label) >= 0;

        public bool HasAttribute(string stream, string attribute) =>
            Catalogue.TryGetEvents(stream, out Xas2EventStreamInfo info) && info.AttributeIndex(attribute) >= 0;

        public List<string> Stems => Phase9DemoTrack.Stems(Catalogue);

        // ---- Graph helpers --------------------------------------------------

        public T Node<T>(params object[] options) where T : Node, new() => Add<T>(Graph, options);

        public void Wire(INode from, string fromPort, INode to, string toPort) => Connect(Graph, from, fromPort, to, toPort);

        public Xas2ValueNode Value(string signal, Xas2ValueMode mode = Xas2ValueMode.Normalised, int element = 0,
            string offset = null, ControlValueTypeOption type = ControlValueTypeOption.Float)
        {
            var options = new List<object>
            {
                Xas2ValueNode.SignalOption, signal, Xas2ValueNode.ModeOption, mode,
                Xas2ValueNode.ElementOption, element, Xas2ValueNode.TypeOption, type
            };
            if (offset != null)
                options.AddRange(new object[] { Xas2ValueNode.OffsetOption, offset });
            return Node<Xas2ValueNode>(options.ToArray());
        }

        public Xas2WindowNode Window(string signal, string width = "400 ms", Xas2Alignment alignment = Xas2Alignment.Centred,
            bool normalised = true) =>
            Node<Xas2WindowNode>(
                Xas2WindowNode.SignalOption, signal,
                Xas2WindowNode.WidthOption, width,
                Xas2WindowNode.AlignmentOption, alignment,
                Xas2WindowNode.NormalisedOption, normalised);

        public Xas2EnvelopeNode Punch(string stream, string label = "", string channel = "", string decay = "300 ms",
            string scaleBy = "", string minimums = "", string attack = "30 ms") =>
            Node<Xas2EnvelopeNode>(
                Xas2EventNode.StreamOption, stream,
                Xas2EventNode.LabelOption, label,
                Xas2EventNode.ChannelOption, channel,
                Xas2EventNode.MinimumsOption, minimums,
                Xas2EnvelopeNode.AttackOption, attack,
                Xas2EnvelopeNode.DecayOption, decay,
                Xas2EnvelopeNode.FallOption, Xas2Curve.EaseOut,
                Xas2EnvelopeNode.ScaleByOption, scaleBy);

        public Xas2EventsNode Events(string stream, string value = "", string label = "", string channel = "",
            string minimums = "", Xas2Unit unit = Xas2Unit.Seconds, string labelMap = "") =>
            Node<Xas2EventsNode>(
                Xas2EventNode.StreamOption, stream,
                Xas2EventNode.LabelOption, label,
                Xas2EventNode.ChannelOption, channel,
                Xas2EventNode.MinimumsOption, minimums,
                Xas2EventsNode.ValueOption, value,
                Xas2EventNode.LabelMapOption, labelMap,
                Xas2EventsNode.UnitOption, unit);

        public Xas2SegmentNode Segment(string stream, string value = "", string label = "", Xas2Unit unit = Xas2Unit.Seconds,
            string labelMap = "", string minimums = "") =>
            Node<Xas2SegmentNode>(
                Xas2EventNode.StreamOption, stream,
                Xas2EventNode.LabelOption, label,
                Xas2EventNode.MinimumsOption, minimums,
                Xas2SegmentNode.ValueOption, value,
                Xas2EventNode.LabelMapOption, labelMap,
                Xas2SegmentNode.UnitOption, unit);

        public Xas2GlideNode Glide(string stream, string value, string length, float wrap = 0f,
            Xas2GlidePlacement placement = Xas2GlidePlacement.Before, string labelMap = "", string minimums = "",
            Xas2Curve curve = Xas2Curve.EaseInOut) =>
            Node<Xas2GlideNode>(
                Xas2EventNode.StreamOption, stream,
                Xas2EventNode.MinimumsOption, minimums,
                Xas2GlideNode.ValueOption, value,
                Xas2EventNode.LabelMapOption, labelMap,
                Xas2GlideNode.LengthOption, length,
                Xas2GlideNode.CurveOption, curve,
                Xas2GlideNode.PlacementOption, placement,
                Xas2GlideNode.WrapOption, wrap);

        public Xas2ElementsNode Elements(string signal, int first, int count, int group = 1,
            Xas2ElementMode mode = Xas2ElementMode.Normalised) =>
            Node<Xas2ElementsNode>(
                Xas2ElementsNode.SignalOption, signal,
                Xas2ElementsNode.FirstOption, first,
                Xas2ElementsNode.CountOption, count,
                Xas2ElementsNode.GroupOption, group,
                Xas2ElementsNode.ModeOption, mode);

        public Xas2ApproachNode Approach(string stream, string length = "4 bars", string release = "1 beat") =>
            Node<Xas2ApproachNode>(
                Xas2EventNode.StreamOption, stream,
                Xas2ApproachNode.LengthOption, length,
                Xas2ApproachNode.CurveOption, Xas2Curve.EaseIn,
                Xas2ApproachNode.ReleaseOption, release);

        public Xas2RateNode Rate(string stream, string width = "1 bar", string channel = "", string label = "") =>
            Node<Xas2RateNode>(
                Xas2EventNode.StreamOption, stream,
                Xas2EventNode.ChannelOption, channel,
                Xas2EventNode.LabelOption, label,
                Xas2RateNode.WidthOption, width);

        public Xas2MusicalTimeNode MusicalTime() => Node<Xas2MusicalTimeNode>();

        /// <summary>A float through Remap: (in min..in max) to (out min..out max).</summary>
        public RemapNode Remap(INode node, string port, float inMin, float inMax, float outMin, float outMax)
        {
            var remap = Node<RemapNode>();
            Wire(node, port, remap, "In");
            SetPort(remap, "In Min", inMin);
            SetPort(remap, "In Max", inMax);
            SetPort(remap, "Out Min", outMin);
            SetPort(remap, "Out Max", outMax);
            return remap;
        }

        /// <summary>A float times a constant.</summary>
        public ScaleNode Times(INode node, string port, float factor)
        {
            var scale = Node<ScaleNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Float);
            Wire(node, port, scale, "In");
            SetPort(scale, "Scale", factor);
            return scale;
        }

        /// <summary>A Vector3 times a constant.</summary>
        public ScaleNode Times3(INode node, string port, float factor)
        {
            var scale = Node<ScaleNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Vector3);
            Wire(node, port, scale, "In");
            SetPort(scale, "Scale", factor);
            return scale;
        }

        /// <summary>A hue 0..1 to a colour.</summary>
        public FromHsvNode Hue(INode node, string port, float saturation = 0.75f, float value = 1f)
        {
            var hsv = Node<FromHsvNode>();
            Wire(node, port, hsv, "Hue");
            SetPort(hsv, "Saturation", saturation);
            SetPort(hsv, "Value", value);
            return hsv;
        }

        /// <summary>A colour constant scaled by a float: a lamp's emission.</summary>
        public MultiplyScalarNode Glow(Color colour, INode node, string port)
        {
            var constant = Node<ColorConstantNode>(ConstantNodeBase.ValueOption, colour);
            var scaled = Node<MultiplyScalarNode>();
            Wire(constant, "Value", scaled, "Color");
            Wire(node, port, scaled, "Scale");
            return scaled;
        }

        /// <summary>One of several colours picked by an index.</summary>
        public SelectNNode Palette(Color[] colours, INode index, string port)
        {
            var select = Node<SelectNNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Color, ControlOpNode.CountOption, colours.Length);
            for (int i = 0; i < colours.Length; i++)
            {
                var colour = Node<ColorConstantNode>(ConstantNodeBase.ValueOption, colours[i]);
                Wire(colour, "Value", select, $"In {i}");
            }
            Wire(index, port, select, "Index");
            return select;
        }

        /// <summary>An output of the graph. Returns its name.</summary>
        public string Out(INode node, string port, string name, ControlSignalKind kind = ControlSignalKind.Continuous,
            ControlValueTypeOption type = ControlValueTypeOption.Float, bool memory = false)
        {
            string output = memory ? name + MemorySuffix : name;
            if (!_outputs.Add(output))
                throw new ArgumentException($"Output '{output}' is defined twice in {_name}.");
            var node1 = Output(Graph, output, kind, type);
            Wire(node, port, node1, ControlOutputNode.ValuePort);
            return output;
        }

        public void Route(string output, Object component, string slot) => _routes.Add(new ControlRoute(output, component, slot));

        // ---- Scene elements -------------------------------------------------

        public static TextMeshPro NewLabel(string text, Vector3 position, float size, Color colour, string name = null,
            float width = 6f, TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            var go = new GameObject(name ?? "Label " + text);
            go.transform.position = position;
            TextMeshPro label = go.AddComponent<TextMeshPro>();
            label.text = text;
            label.fontSize = size * 10f;
            label.color = colour;
            label.alignment = alignment;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.rectTransform.sizeDelta = new Vector2(width, size * 2.4f);
            return label;
        }

        /// <summary>A static label: what an element shows.</summary>
        public TextMeshPro Label(string text, Vector3 position, float size = 0.32f, Color? colour = null, float width = 3f) =>
            NewLabel(text, position, size, colour ?? Dim, "Label " + text, width);

        /// <summary>A label that shows a record of a stream (XAS Label Text).</summary>
        public Xas2LabelText StreamLabel(string name, Vector3 position, string stream, string format,
            Xas2TextWhich which = Xas2TextWhich.Current, float size = 0.6f, string label = "", string minimums = "",
            float width = 8f)
        {
            TextMeshPro text = NewLabel(EmptyLabel, position, size, Ink, name, width);
            Xas2LabelText component = text.gameObject.AddComponent<Xas2LabelText>();
            component.Configure(Target, stream, format, which, labels: label, attributeMinimums: minimums);
            component.EmptyText = EmptyLabel;
            return component;
        }

        /// <summary>A label that shows a value of the file's metadata (XAS Metadata Text).</summary>
        public Xas2MetadataText MetadataLabel(string name, Vector3 position, string key, string format, float size = 0.45f,
            float width = 8f)
        {
            TextMeshPro text = NewLabel(EmptyLabel, position, size, Ink, name, width);
            Xas2MetadataText component = text.gameObject.AddComponent<Xas2MetadataText>();
            component.Configure(Target, key, format);
            component.EmptyText = EmptyLabel;
            return component;
        }

        /// <summary>A label that shows up to four outputs through a format (Text Value Control Slot).</summary>
        public TextValueControlSlot ValueLabel(string name, Vector3 position, string format, float size, params TextArg[] args)
        {
            TextMeshPro text = NewLabel(EmptyLabel, position, size, Ink, name, 8f);
            TextValueControlSlot slot = text.gameObject.AddComponent<TextValueControlSlot>();
            slot.Configure(text, format, args.Select(arg => arg.Mode).ToArray());
            string[] slots = { TextValueControlSlot.ValueSlot, TextValueControlSlot.Value1Slot, TextValueControlSlot.Value2Slot, TextValueControlSlot.Value3Slot };
            for (int index = 0; index < args.Length; index++)
            {
                slot.Argument(index).add = args[index].Add;
                slot.Argument(index).step = args[index].Step;
                Route(Out(args[index].Node, args[index].Port, $"{Slug(name)}.{index}"), slot, slots[index]);
            }
            return slot;
        }

        /// <summary>A column whose height follows a 0..1 value, with a static label under it.</summary>
        public TransformControlSlot Bar(string name, Vector3 position, Color colour, INode node, string port,
            float maxHeight = 3f, float inMin = 0f, float inMax = 1f, bool memory = false, float width = 0.6f, bool label = true)
        {
            // A pivot at the foot, scaled on Y: the column grows upwards from the floor.
            var pivot = new GameObject(name);
            pivot.transform.position = position;
            GameObject cube = Primitive(PrimitiveType.Cube, name + " Column", position);
            cube.transform.SetParent(pivot.transform, false);
            cube.transform.localPosition = new Vector3(0, 0.5f, 0);
            cube.transform.localScale = new Vector3(width, 1f, width);
            cube.GetComponent<MeshRenderer>().sharedMaterial = Material(_folder, _name, name, colour);
            TransformControlSlot slot = pivot.AddComponent<TransformControlSlot>();
            slot.Configure(pivot.transform);
            var clamp = Node<ClampNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Float);
            Wire(node, port, clamp, "In");
            SetPort(clamp, "Min", inMin);
            SetPort(clamp, "Max", inMax);
            RemapNode height = Remap(clamp, "Out", inMin, inMax, 0.05f, maxHeight);
            var compose = Node<ComposeNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Vector3);
            SetPort(compose, "X", 1f);
            Wire(height, "Out", compose, "Y");
            SetPort(compose, "Z", 1f);
            Route(Out(compose, "Out", Slug(name) + ".height", type: ControlValueTypeOption.Vector3, memory: memory), slot,
                TransformControlSlot.AxisScaleSlot);
            if (label)
                Label(name, new Vector3(position.x, -0.3f, -1.4f), 0.22f, width: Mathf.Max(2f, width * 2f, name.Length * 0.14f));
            return slot;
        }

        /// <summary>A horizontal bar from the left that follows a 0..1 value.</summary>
        public TransformControlSlot Meter(string name, Vector3 left, Color colour, INode node, string port, float length = 4f,
            bool memory = false)
        {
            var pivot = new GameObject(name);
            pivot.transform.position = left;
            GameObject cube = Primitive(PrimitiveType.Cube, name + " Fill", left);
            cube.transform.SetParent(pivot.transform, false);
            cube.transform.localPosition = new Vector3(0.5f, 0, 0);
            cube.transform.localScale = new Vector3(1f, 0.25f, 0.25f);
            cube.GetComponent<MeshRenderer>().sharedMaterial = Material(_folder, _name, name, colour);
            pivot.transform.localScale = new Vector3(length, 1f, 1f);
            TransformControlSlot slot = pivot.AddComponent<TransformControlSlot>();
            slot.Configure(pivot.transform);
            var clamp = Node<ClampNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Float);
            Wire(node, port, clamp, "In");
            var compose = Node<ComposeNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Vector3);
            Wire(clamp, "Out", compose, "X");
            SetPort(compose, "Y", 1f);
            SetPort(compose, "Z", 1f);
            Route(Out(compose, "Out", Slug(name) + ".fill", type: ControlValueTypeOption.Vector3, memory: memory), slot,
                TransformControlSlot.AxisScaleSlot);
            Label(name, left + new Vector3(-1.7f, 0, 0), 0.24f, width: 3f).alignment = TextAlignmentOptions.Right;
            return slot;
        }

        /// <summary>A sphere whose emission is a colour times a 0..1 value.</summary>
        public MaterialPropertyControlSlot Lamp(string name, Vector3 position, Color colour, INode node, string port,
            float size = 0.6f, float gain = 3f, bool memory = false, bool label = true)
        {
            GameObject sphere = Primitive(PrimitiveType.Sphere, name, position, size);
            MeshRenderer renderer = sphere.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = Material(_folder, _name, name, colour * 0.25f, emissive: true);
            MaterialPropertyControlSlot slot = sphere.AddComponent<MaterialPropertyControlSlot>();
            slot.Configure(renderer, new MaterialPropertyEntry("emission", "_EmissionColor", MaterialPropertyKind.Color, gain));
            Route(Out(Glow(colour, node, port), "Color", Slug(name) + ".glow", type: ControlValueTypeOption.Color, memory: memory),
                slot, MaterialPropertyControlSlot.Prefix + "emission");
            if (label)
                Label(name, position + new Vector3(0, -size * 0.5f - 0.3f, -0.4f), 0.22f, width: 2.6f);
            return slot;
        }

        /// <summary>A shape whose base colour is a colour output.</summary>
        public MaterialPropertyControlSlot Tinted(string name, PrimitiveType shape, Vector3 position, Vector3 scale,
            INode colour, string port, bool emissive = false, float gain = 1f, bool label = true)
        {
            GameObject go = Primitive(shape, name, position);
            go.transform.localScale = scale;
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = Material(_folder, _name, name, Color.white, emissive);
            MaterialPropertyControlSlot slot = go.AddComponent<MaterialPropertyControlSlot>();
            string property = emissive ? "_EmissionColor" : "_BaseColor";
            slot.Configure(renderer, new MaterialPropertyEntry("color", property, MaterialPropertyKind.Color, gain));
            Route(Out(colour, port, Slug(name) + ".color", type: ControlValueTypeOption.Color), slot, MaterialPropertyControlSlot.Prefix + "color");
            if (label)
                Label(name, position + new Vector3(0, -scale.y * 0.5f - 0.3f, -scale.z * 0.5f - 0.1f), 0.24f, width: Mathf.Max(2f, scale.x));
            return slot;
        }

        /// <summary>A point light whose intensity is its rest intensity times a 0..1 value.</summary>
        public LightControlSlot Flash(string name, Vector3 position, Color colour, INode node, string port, float intensity = 8f,
            float range = 8f)
        {
            var go = new GameObject(name);
            go.transform.position = position;
            Light light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = colour;
            light.intensity = intensity;
            light.range = range;
            LightControlSlot slot = go.AddComponent<LightControlSlot>();
            slot.Configure(light);
            Route(Out(node, port, Slug(name) + ".intensity"), slot, LightControlSlot.IntensitySlot);
            return slot;
        }

        /// <summary>A primitive with a material of its own.</summary>
        public GameObject Shape(string name, PrimitiveType type, Vector3 position, Vector3 scale, Color colour, bool emissive = false)
        {
            GameObject go = Primitive(type, name, position);
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = Material(_folder, _name, name, colour, emissive);
            return go;
        }

        private static TransformControlSlot Transforms(GameObject go)
        {
            TransformControlSlot slot = go.GetComponent<TransformControlSlot>();
            if (slot == null)
            {
                slot = go.AddComponent<TransformControlSlot>();
                slot.Configure(go.transform);
            }
            return slot;
        }

        /// <summary>Moves an object by a Vector3 output, from where it was placed.</summary>
        public string DrivePosition(GameObject go, INode node, string port, string name, bool memory = false)
        {
            string output = Out(node, port, name, type: ControlValueTypeOption.Vector3, memory: memory);
            Route(output, Transforms(go), TransformControlSlot.PositionSlot);
            return output;
        }

        /// <summary>Scales an object uniformly by a float output, times its placed scale.</summary>
        public string DriveScale(GameObject go, INode node, string port, string name, bool memory = false)
        {
            string output = Out(node, port, name, memory: memory);
            Route(output, Transforms(go), TransformControlSlot.ScaleSlot);
            return output;
        }

        /// <summary>Turns an object by a rotation output, after its placed rotation.</summary>
        public string DriveRotation(GameObject go, INode node, string port, string name, bool memory = false)
        {
            string output = Out(node, port, name, type: ControlValueTypeOption.Quaternion, memory: memory);
            Route(output, Transforms(go), TransformControlSlot.RotationSlot);
            return output;
        }

        /// <summary>Sets an object's base colour (or emission) from a colour output.</summary>
        public string DriveColour(GameObject go, INode node, string port, string name, bool emissive = false, float gain = 1f,
            bool memory = false)
        {
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (emissive)
                Material(_folder, _name, go.name, renderer.sharedMaterial.color, true);
            MaterialPropertyControlSlot slot = go.AddComponent<MaterialPropertyControlSlot>();
            slot.Configure(renderer, new MaterialPropertyEntry("color", emissive ? "_EmissionColor" : "_BaseColor", MaterialPropertyKind.Color, gain));
            string output = Out(node, port, name, type: ControlValueTypeOption.Color, memory: memory);
            Route(output, slot, MaterialPropertyControlSlot.Prefix + "color");
            return output;
        }

        /// <summary>A float into a Vector3 along one axis: (v·x, v·y, v·z).</summary>
        public ComposeNode Along(INode node, string port, Vector3 axis)
        {
            var compose = Node<ComposeNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Vector3);
            string[] parts = { "X", "Y", "Z" };
            for (int i = 0; i < 3; i++)
            {
                if (axis[i] == 0f)
                    continue;
                Wire(axis[i] == 1f ? node : Times(node, port, axis[i]), axis[i] == 1f ? port : "Out", compose, parts[i]);
            }
            return compose;
        }

        /// <summary>A turn about Z in degrees.</summary>
        public FromEulerNode RollDegrees(INode node, string port)
        {
            var euler = Along(node, port, Vector3.forward);
            var rotation = Node<FromEulerNode>();
            Wire(euler, "Out", rotation, "Euler");
            return rotation;
        }

        public static string Slug(string name) => new string(name.Replace("#", " sharp").ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : '.').ToArray()).Trim('.').Replace("..", ".");

        /// <summary>A Lit material of the scene, made once per name.</summary>
        /// <summary>
        /// A lit material of this colour, shared by every Phase 9 scene: one asset per colour (and
        /// emission), in <c>ControlSignalsPhase9/Materials</c>. Sharing is safe because slots colour
        /// each object through a property block and nothing writes to a material after this.
        /// <paramref name="folder"/>, <paramref name="scene"/> and <paramref name="name"/> are not used.
        /// </summary>
        public static Material Material(string folder, string scene, string name, Color colour, bool emissive = false)
        {
            string materials = EnsureFolder($"{Root}/Materials");
            string key = ColorUtility.ToHtmlStringRGBA(colour) + (emissive ? "_Emissive" : "");
            Material material = LitMaterial($"{materials}/{key}.mat", colour);
            if (emissive)
            {
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                material.SetColor("_EmissionColor", Color.black);
            }
            material.SetFloat("_Smoothness", 0.35f);
            EditorUtility.SetDirty(material);
            return material;
        }

        public Material Material(string name, Color colour, bool emissive = false) => Material(_folder, _name, name, colour, emissive);

        // ---- Finish ---------------------------------------------------------

        /// <summary>Lays out and compiles the graph, gives it and the routes to the target, and saves the scene.</summary>
        public void Finish()
        {
            CompiledControlGraph compiled = Compile(Graph, GraphPath);
            Target.SetGraph(compiled);
            Target.SetRoutes(_routes.ToArray());
            Save(_scene, ScenePath);
            if (_skipped.Count > 0)
                Debug.Log($"{_name}: left out because the demo track lacks them: {string.Join("; ", _skipped)}.");
            if (Target.Problems.Count > 0)
                Debug.LogWarning($"{_name}: the target reports: {string.Join(" | ", Target.Problems)}");
        }
    }
}
