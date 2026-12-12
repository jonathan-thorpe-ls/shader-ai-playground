using System;
using System.Collections.Generic;
using System.Linq;
using Sonosthesia.ControlSignals.Showcase;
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
        /// <summary>The scenes' background; the showcase's fade has the same colour (Showcase.uss).</summary>
        public static readonly Color Background = new(0.07f, 0.075f, 0.09f, 1f);
        public static readonly Vector3 CameraPosition = new(0, 3.3f, -16f);
        public static readonly Vector3 CameraLookAt = new(0, 2.6f, 0);
        public const float FieldOfView = 40f;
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

        private Phase9DemoKit(string folder, string name, Scene scene, Xas2Analysis analysis, ControlSignalTarget target, PlayableDirector director,
            Transform root, Transform content)
        {
            _root = root;
            _content = content;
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
            Scene scene = NewScene(camera ?? CameraPosition, lookAt ?? CameraLookAt);
            // Assets are loaded after the scene exists: creating a scene unloads what nothing refers to.
            (Xas2Analysis analysis, TimelineAsset timeline, AudioClip audio) = assets();

            Camera view = Camera.main;
            if (view != null)
            {
                view.clearFlags = CameraClearFlags.SolidColor;
                view.backgroundColor = Background;
                view.fieldOfView = FieldOfView;
            }
            GameObject floor = Primitive(PrimitiveType.Cube, "Floor", new Vector3(0, -0.1f, 2.5f));
            floor.transform.localScale = new Vector3(floorWidth, 0.2f, 7f);
            floor.GetComponent<MeshRenderer>().sharedMaterial = Material(folder, name, "Floor", new Color(0.16f, 0.17f, 0.2f));

            TextMeshPro heading = NewLabel(title, new Vector3(0, 7.0f, 2f), 1.0f, Ink, "Title", width: 20f);
            heading.fontStyle = FontStyles.Bold;
            NewLabel(caption, new Vector3(0, 5.9f, 2f), 0.36f, Dim, "Caption", width: 20f);

            // Spike A1: the Phase 9 scenes had no AudioListener, so they were silent in Play Mode.
            if (view != null && view.GetComponent<AudioListener>() == null)
                view.gameObject.AddComponent<AudioListener>();

            ControlSignalTarget target = new GameObject("Control Target").AddComponent<ControlSignalTarget>();
            PlayableDirector director = new GameObject("Timeline").AddComponent<PlayableDirector>();
            director.playableAsset = timeline;
            // Plan §9.2: the scene's Showcase View starts the director, on its own or in the master scene.
            director.playOnAwake = false;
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

            // Plan §8.1: one root named after the scene, with Stage, Playback and Content.
            var root = new GameObject(name).transform;
            Transform stage = NewGroup(root, StageGroup);
            Transform playback = NewGroup(root, PlaybackGroup);
            Transform content = NewGroup(root, ContentGroup);
            foreach (GameObject go in scene.GetRootGameObjects())
            {
                if (go.transform == root)
                    continue;
                bool playing = go == target.gameObject || go == director.gameObject;
                go.transform.SetParent(playing ? playback : stage, true);
            }
            root.gameObject.AddComponent<ShowcaseView>().Configure(director, target, source, view, stage);
            return new Phase9DemoKit(folder, name, scene, analysis, target, director, root, content);
        }

        // ---- Hierarchy (plan §8.1) ------------------------------------------

        public const string StageGroup = "Stage";
        public const string PlaybackGroup = "Playback";
        public const string ContentGroup = "Content";
        public const string LabelsGroup = "Labels";

        private readonly Transform _root;
        private readonly Transform _content;
        private readonly Stack<Transform> _groups = new();

        /// <summary>The scene's one root.</summary>
        public Transform RootObject => _root;

        /// <summary>The group the kit puts new objects in now: the innermost open <see cref="Group"/>, or Content.</summary>
        public Transform CurrentGroup => _groups.Count > 0 ? _groups.Peek() : _content;

        private static Transform NewGroup(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            return go.transform;
        }

        /// <summary>The child of <paramref name="parent"/> named <paramref name="name"/>, made if missing.</summary>
        private static Transform Child(Transform parent, string name)
        {
            Transform found = parent.Find(name);
            return found != null ? found : NewGroup(parent, name);
        }

        /// <summary>
        /// A group under the current one (Content outside any scope). Every object made at the scene's root
        /// while the scope is open becomes a child of the group when it closes; static labels go in the
        /// group's <c>Labels</c>. Scopes nest, and a name already open under the same parent is reused.
        /// Groups sit at the origin with an identity transform, so nothing moves in the world. With
        /// <paramref name="underContent"/>, the group is a child of Content wherever the scope opens: the
        /// physics scenes gather their walls, bodies and fields that way from inside any family.
        /// </summary>
        public IDisposable Group(string name, bool underContent = false)
        {
            Transform parent = underContent ? _content : CurrentGroup;
            bool existed = parent.Find(name) != null;
            Transform group = Child(parent, name);
            var before = new HashSet<GameObject>(_scene.GetRootGameObjects());
            _groups.Push(group);
            return new GroupScope(this, group, before, existed);
        }

        private sealed class GroupScope : IDisposable
        {
            private readonly Phase9DemoKit _kit;
            private readonly Transform _group;
            private readonly HashSet<GameObject> _before;
            private readonly bool _existed;
            private bool _closed;

            public GroupScope(Phase9DemoKit kit, Transform group, HashSet<GameObject> before, bool existed)
            {
                _kit = kit;
                _group = group;
                _before = before;
                _existed = existed;
            }

            public void Dispose()
            {
                if (_closed)
                    return;
                _closed = true;
                if (_kit._groups.Count == 0 || _kit._groups.Peek() != _group)
                    throw new InvalidOperationException($"Group '{_group.name}' closed out of order.");
                _kit._groups.Pop();
                // The same group may still be open further out (a name reused from inside itself).
                if (_kit._groups.Contains(_group))
                    return;
                _kit.Sweep(_group, _before);
                // A family the track lacks leaves no empty group behind.
                if (!_existed && _group.childCount == 0)
                    Object.DestroyImmediate(_group.gameObject);
            }
        }

        /// <summary>Moves every root not in <paramref name="before"/> (all but the scene's root when null) into <paramref name="group"/>.</summary>
        private void Sweep(Transform group, HashSet<GameObject> before)
        {
            foreach (GameObject go in _scene.GetRootGameObjects())
            {
                if (go.transform == _root || (before != null && before.Contains(go)))
                    continue;
                Transform parent = IsStaticLabel(go) && group.name != LabelsGroup ? Child(group, LabelsGroup) : group;
                go.transform.SetParent(parent, true);
            }
            // The labels of a family come after its elements.
            Transform labels = group.Find(LabelsGroup);
            if (labels != null)
                labels.SetAsLastSibling();
        }

        /// <summary>A label nothing writes to: a TextMeshPro and no other behaviour.</summary>
        private static bool IsStaticLabel(GameObject go) =>
            go.GetComponent<TextMeshPro>() != null && go.GetComponents<MonoBehaviour>().All(component => component is TMP_Text);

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
            TransformControlSlot slot = BarObject(name, position, colour, width, label);
            Route(Out(Height(node, port, maxHeight, inMin, inMax), "Out", Slug(name) + ".height", type: ControlValueTypeOption.Vector3,
                memory: memory), slot, TransformControlSlot.AxisScaleSlot);
            return slot;
        }

        /// <summary>A bar's object: a pivot at the foot, scaled on Y, so the column grows upwards from the floor.</summary>
        private TransformControlSlot BarObject(string name, Vector3 position, Color colour, float width, bool label)
        {
            var pivot = new GameObject(name);
            pivot.transform.position = position;
            GameObject cube = Primitive(PrimitiveType.Cube, name + " Column", position);
            cube.transform.SetParent(pivot.transform, false);
            cube.transform.localPosition = new Vector3(0, 0.5f, 0);
            cube.transform.localScale = new Vector3(width, 1f, width);
            cube.GetComponent<MeshRenderer>().sharedMaterial = Material(_folder, _name, name, colour);
            TransformControlSlot slot = pivot.AddComponent<TransformControlSlot>();
            slot.Configure(pivot.transform);
            if (label)
                Label(name, new Vector3(position.x, -0.3f, -1.4f), 0.22f, width: Mathf.Max(2f, width * 2f, name.Length * 0.14f));
            return slot;
        }

        /// <summary>A bar's chain: the value clamped to in min..in max, onto a height, as an axis scale (1, h, 1).</summary>
        private ComposeNode Height(INode node, string port, float maxHeight, float inMin, float inMax)
        {
            var clamp = Node<ClampNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Float);
            Wire(node, port, clamp, "In");
            SetPort(clamp, "Min", inMin);
            SetPort(clamp, "Max", inMax);
            RemapNode height = Remap(clamp, "Out", inMin, inMax, 0.05f, maxHeight);
            var compose = Node<ComposeNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Vector3);
            SetPort(compose, "X", 1f);
            Wire(height, "Out", compose, "Y");
            SetPort(compose, "Z", 1f);
            return compose;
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
            MaterialPropertyControlSlot slot = LampObject(name, position, colour, size, gain, label);
            Route(Out(Glow(colour, node, port), "Color", Slug(name) + ".glow", type: ControlValueTypeOption.Color, memory: memory),
                slot, LampSlot);
            return slot;
        }

        private const string LampSlot = MaterialPropertyControlSlot.Prefix + "emission";

        /// <summary>A lamp's object: a sphere whose emission a colour output sets.</summary>
        private MaterialPropertyControlSlot LampObject(string name, Vector3 position, Color colour, float size, float gain, bool label)
        {
            GameObject sphere = Primitive(PrimitiveType.Sphere, name, position, size);
            MeshRenderer renderer = sphere.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = Material(_folder, _name, name, colour * 0.25f, emissive: true);
            MaterialPropertyControlSlot slot = sphere.AddComponent<MaterialPropertyControlSlot>();
            slot.Configure(renderer, new MaterialPropertyEntry("emission", "_EmissionColor", MaterialPropertyKind.Color, gain));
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
            MaterialPropertyControlSlot slot = Colourable(go, go.GetComponent<MeshRenderer>(), emissive, gain);
            string output = Out(node, port, name, type: ControlValueTypeOption.Color, memory: memory);
            Route(output, slot, ColourSlot);
            return output;
        }

        private const string ColourSlot = MaterialPropertyControlSlot.Prefix + "color";

        /// <summary>A material property slot on <paramref name="go"/> for the colour of <paramref name="renderer"/>.</summary>
        private MaterialPropertyControlSlot Colourable(GameObject go, MeshRenderer renderer, bool emissive, float gain)
        {
            if (emissive)
                Material(_folder, _name, renderer.gameObject.name, renderer.sharedMaterial.color, true);
            MaterialPropertyControlSlot slot = go.AddComponent<MaterialPropertyControlSlot>();
            slot.Configure(renderer, new MaterialPropertyEntry("color", emissive ? "_EmissionColor" : "_BaseColor", MaterialPropertyKind.Color, gain));
            return slot;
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

        // ---- Lanes (plan §8.2) ----------------------------------------------

        private readonly List<ControlRouteGroup> _routeGroups = new();

        /// <summary>One object of a row: its name, where it stands and its colour.</summary>
        public readonly struct Element
        {
            public readonly string Name;
            public readonly Vector3 Position;
            public readonly Color Colour;

            public Element(string name, Vector3 position, Color colour = default)
            {
                Name = name;
                Position = position;
                Colour = colour;
            }
        }

        /// <summary>Keys as the text of a Lanes option: <c>kick, snare, hat</c>.</summary>
        public static string LaneText(IEnumerable<string> keys) => string.Join(", ", keys);

        /// <summary>The keys <c>0</c> .. <paramref name="count"/>−1.</summary>
        public static string[] Range(int count) => ControlLaneSet.Range(count);

        /// <summary>
        /// Gives an XAS 2 node lanes: the node makes one request per key, with <c>{i}</c> in its text
        /// options replaced by the key, and its outputs carry one lane per key.
        /// </summary>
        public T WithLanes<T>(T node, IReadOnlyList<string> keys) where T : Xas2Node
        {
            SetOption(node, Xas2Node.LanesOption, LaneText(keys));
            node.DefineNode();
            return node;
        }

        /// <summary>XAS Elements with its elements as the lanes of one wire (<see cref="Xas2ElementsNode.LanePort"/>), keyed 0 .. count−1.</summary>
        public Xas2ElementsNode ElementLanes(string signal, int first, int count, int group = 1,
            Xas2ElementMode mode = Xas2ElementMode.Normalised) =>
            Node<Xas2ElementsNode>(
                Xas2ElementsNode.OutputsOption, Xas2ElementOutputs.Lanes,
                Xas2ElementsNode.SignalOption, signal,
                Xas2ElementsNode.FirstOption, first,
                Xas2ElementsNode.CountOption, count,
                Xas2ElementsNode.GroupOption, group,
                Xas2ElementsNode.ModeOption, mode);

        /// <summary>A wire of colour constants, one lane per key (a Lanes node).</summary>
        public LanesNode ColourWire(IReadOnlyList<Color> colours, IReadOnlyList<string> keys)
        {
            var lanes = Node<LanesNode>(
                ControlLaneNode.KindOption, ControlSignalKind.Continuous,
                ControlLaneNode.TypeOption, ControlValueTypeOption.Color,
                ControlLaneNode.CountOption, colours.Count,
                ControlLaneNode.KeysOption, LaneText(keys));
            for (int index = 0; index < colours.Count; index++)
                Wire(Node<ColorConstantNode>(ConstantNodeBase.ValueOption, colours[index]), "Value", lanes, $"In {index}");
            return lanes;
        }

        /// <summary>
        /// A colour per lane times a value per lane (see <see cref="Glow"/>). Its output is <c>Color</c>. The colours come
        /// first, so the lanes take their keys (a single colour leaves them to the values).
        /// </summary>
        public MultiplyScalarNode GlowLanes(INode colours, string coloursPort, INode node, string port)
        {
            var scaled = Node<MultiplyScalarNode>();
            Wire(colours, coloursPort, scaled, "Color");
            Wire(node, port, scaled, "Scale");
            return scaled;
        }

        /// <summary>The lanes of <paramref name="keys"/> split by a value per lane, in lane order: a request option that cannot vary by lane.</summary>
        public static List<(string value, List<string> keys)> Partition(IReadOnlyList<string> keys, Func<string, string> value)
        {
            var parts = new List<(string, List<string>)>();
            foreach (string key in keys)
            {
                string v = value(key);
                int index = parts.FindIndex(part => part.Item1 == v);
                if (index < 0)
                    parts.Add((v, new List<string> { key }));
                else
                    parts[index].Item2.Add(key);
            }
            return parts;
        }

        /// <summary>From one colour to another across the lanes: Lane Numbers (Fraction) into Lerp. Its output is <c>Out</c>.</summary>
        public LerpNode ColourRamp(Color from, Color to, IReadOnlyList<string> keys)
        {
            var numbers = Node<LaneNumbersNode>(ControlLaneNode.LanesOption, LaneText(keys), ControlLaneNode.ValueOption, ControlLaneNumber.Fraction);
            var lerp = Node<LerpNode>(ControlOpNode.TypeOption, ControlValueTypeOption.Color);
            SetPort(lerp, "A", from);
            SetPort(lerp, "B", to);
            Wire(numbers, "Out", lerp, "T");
            return lerp;
        }

        /// <summary>
        /// An Output whose name holds <c>{i}</c>: one output per lane of the wire. The wire carries
        /// <paramref name="keys"/>; the outputs take <paramref name="names"/> (the keys when null). When the
        /// two differ (D8: <c>c.sharp</c> for lane 1), the Output lists the names in its own Lanes.
        /// </summary>
        public string LaneOut(INode node, string port, string pattern, IReadOnlyList<string> keys, IReadOnlyList<string> names = null,
            ControlSignalKind kind = ControlSignalKind.Continuous, ControlValueTypeOption type = ControlValueTypeOption.Float,
            bool memory = false)
        {
            string output = memory ? pattern + MemorySuffix : pattern;
            names ??= keys;
            foreach (string key in names)
            {
                if (!ControlLaneSet.TryFormat(output, key, out string name, out string error))
                    throw new ArgumentException(error);
                if (!_outputs.Add(name))
                    throw new ArgumentException($"Output '{name}' is defined twice in {_name}.");
            }
            ControlOutputNode outputNode = Output(Graph, output, kind, type);
            // One lane names nothing by itself: an Output with {i} on a single lane needs keys of its own.
            if (names.Count == 1 || !names.SequenceEqual(keys))
            {
                SetOption(outputNode, ControlOutputNode.LanesOption, LaneText(names));
                outputNode.DefineNode();
            }
            Wire(node, port, outputNode, ControlOutputNode.ValuePort);
            return output;
        }

        /// <summary>A lane group: a child of the current group that holds the objects of one row, in lane order, and nothing else.</summary>
        public Transform LaneGroup(string name, IEnumerable<GameObject> objects)
        {
            Transform group = Child(CurrentGroup, name);
            foreach (GameObject go in objects)
                go.transform.SetParent(group, true);
            return group;
        }

        /// <summary>
        /// One route group from <paramref name="output"/> to <paramref name="slot"/> on each object, lane by lane. When the
        /// objects are exactly the children of their parent, the group targets the children (a lane group); otherwise it
        /// lists them (plucked links of a rope, a row some of whose objects lack the signal).
        /// </summary>
        public void RouteLanes(string output, IReadOnlyList<GameObject> objects, string slot, IReadOnlyList<string> names)
        {
            Transform parent = objects.Count > 0 ? objects[0].transform.parent : null;
            bool children = parent != null && parent.childCount == objects.Count;
            for (int index = 0; children && index < objects.Count; index++)
                children = parent.GetChild(index) == objects[index].transform;
            _routeGroups.Add(children
                ? new ControlRouteGroup(output, parent, slot, LaneText(names))
                : new ControlRouteGroup(output, objects.Cast<Object>().ToArray(), slot, LaneText(names)));
        }

        /// <summary>A row of bars (see <see cref="Bar"/>) in the lane group <paramref name="group"/>, from a wire of lanes. Outputs <c>pattern.height</c>.</summary>
        public List<GameObject> Bars(string group, IReadOnlyList<string> keys, INode node, string port, string pattern, Func<int, Element> element,
            float maxHeight = 3f, float inMin = 0f, float inMax = 1f, bool memory = false, float width = 0.6f, bool label = true,
            IReadOnlyList<string> names = null)
        {
            string output = LaneOut(Height(node, port, maxHeight, inMin, inMax), "Out", pattern + ".height", keys, names,
                type: ControlValueTypeOption.Vector3, memory: memory);
            var objects = new List<GameObject>();
            for (int lane = 0; lane < keys.Count; lane++)
            {
                Element e = element(lane);
                objects.Add(BarObject(e.Name, e.Position, e.Colour, width, label).gameObject);
            }
            LaneGroup(group, objects);
            RouteLanes(output, objects, TransformControlSlot.AxisScaleSlot, names ?? keys);
            return objects;
        }

        /// <summary>
        /// A row of lamps (see <see cref="Lamp"/>) in the lane group <paramref name="group"/>: each lane's emission is its colour
        /// (a lane of <paramref name="colours"/>, or one colour for all) times its value. Outputs <c>pattern.glow</c>.
        /// </summary>
        public List<GameObject> Lamps(string group, IReadOnlyList<string> keys, INode colours, string coloursPort, INode node, string port,
            string pattern, Func<int, Element> element, float size = 0.6f, float gain = 3f, bool memory = false, bool label = true,
            IReadOnlyList<string> names = null)
        {
            string output = LaneOut(GlowLanes(colours, coloursPort, node, port), "Color", pattern + ".glow", keys, names,
                type: ControlValueTypeOption.Color, memory: memory);
            var objects = new List<GameObject>();
            for (int lane = 0; lane < keys.Count; lane++)
            {
                Element e = element(lane);
                objects.Add(LampObject(e.Name, e.Position, e.Colour, size, gain, label).gameObject);
            }
            LaneGroup(group, objects);
            RouteLanes(output, objects, LampSlot, names ?? keys);
            return objects;
        }

        /// <summary>A row of Text Value labels of one argument each, in the lane group <paramref name="group"/>. Outputs <c>pattern.0</c>.</summary>
        public List<GameObject> ValueLabels(string group, IReadOnlyList<string> keys, INode node, string port, string pattern, string format,
            float size, Func<int, Element> element, TextValueMode mode = TextValueMode.Number, float add = 0f, float step = 0.1f,
            IReadOnlyList<string> names = null)
        {
            string output = LaneOut(node, port, pattern + ".0", keys, names);
            var objects = new List<GameObject>();
            for (int lane = 0; lane < keys.Count; lane++)
            {
                Element e = element(lane);
                TextMeshPro text = NewLabel(EmptyLabel, e.Position, size, Ink, e.Name, 8f);
                TextValueControlSlot slot = text.gameObject.AddComponent<TextValueControlSlot>();
                slot.Configure(text, format, new[] { mode });
                slot.Argument(0).add = add;
                slot.Argument(0).step = step;
                objects.Add(text.gameObject);
            }
            LaneGroup(group, objects);
            RouteLanes(output, objects, TextValueControlSlot.ValueSlot, names ?? keys);
            return objects;
        }

        /// <summary>Scales each object uniformly by its lane (see <see cref="DriveScale"/>).</summary>
        public string DriveScales(IReadOnlyList<GameObject> objects, INode node, string port, string pattern, IReadOnlyList<string> keys,
            IReadOnlyList<string> names = null, bool memory = false)
        {
            string output = LaneOut(node, port, pattern, keys, names, memory: memory);
            foreach (GameObject go in objects)
                Transforms(go);
            RouteLanes(output, objects, TransformControlSlot.ScaleSlot, names ?? keys);
            return output;
        }

        /// <summary>Moves each object by its lane (see <see cref="DrivePosition"/>).</summary>
        public string DrivePositions(IReadOnlyList<GameObject> objects, INode node, string port, string pattern, IReadOnlyList<string> keys,
            IReadOnlyList<string> names = null, bool memory = false)
        {
            string output = LaneOut(node, port, pattern, keys, names, type: ControlValueTypeOption.Vector3, memory: memory);
            foreach (GameObject go in objects)
                Transforms(go);
            RouteLanes(output, objects, TransformControlSlot.PositionSlot, names ?? keys);
            return output;
        }

        /// <summary>
        /// Sets each object's base colour (or emission) from its lane (see <see cref="DriveColour"/>). The slot goes on the
        /// object itself and colours its first renderer, which may be a child (the column of a bar).
        /// </summary>
        public string DriveColours(IReadOnlyList<GameObject> objects, INode node, string port, string pattern, IReadOnlyList<string> keys,
            IReadOnlyList<string> names = null, bool emissive = false, float gain = 1f, bool memory = false)
        {
            string output = LaneOut(node, port, pattern, keys, names, type: ControlValueTypeOption.Color, memory: memory);
            foreach (GameObject go in objects)
                Colourable(go, go.GetComponentInChildren<MeshRenderer>(), emissive, gain);
            RouteLanes(output, objects, ColourSlot, names ?? keys);
            return output;
        }

        // ---- Finish ---------------------------------------------------------

        /// <summary>Lays out and compiles the graph, gives it and the routes to the target, and saves the scene.</summary>
        public void Finish()
        {
            if (_groups.Count > 0)
                throw new InvalidOperationException($"{_name}: group '{_groups.Peek().name}' is still open at Finish.");
            // What no family took goes straight into Content.
            Sweep(_content, null);
            if (_scene.rootCount != 1)
                throw new InvalidOperationException($"{_name}: the scene has {_scene.rootCount} roots, not one.");
            // A group whose objects all moved to a lane group elsewhere is left empty.
            foreach (Transform t in _content.GetComponentsInChildren<Transform>(true).Reverse())
                if (t != _content && t.childCount == 0 && t.GetComponents<Component>().Length == 1)
                    Object.DestroyImmediate(t.gameObject);
            CompiledControlGraph compiled = Compile(Graph, GraphPath);
            Target.SetGraph(compiled);
            Target.SetRoutes(_routes.ToArray());
            Target.SetRouteGroups(_routeGroups.ToArray());
            Save(_scene, ScenePath);
            if (_skipped.Count > 0)
                Debug.Log($"{_name}: left out because the demo track lacks them: {string.Join("; ", _skipped)}.");
            if (Target.Problems.Count > 0)
                Debug.LogWarning($"{_name}: the target reports: {string.Join(" | ", Target.Problems)}");
        }
    }
}
