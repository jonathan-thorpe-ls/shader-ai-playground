using System;
using System.Linq;
using System.Reflection;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Sonosthesia.Signals.Timeline;
using Sonosthesia.Signals.Timeline.Editor;
using Sonosthesia.Signals.Xas;
using Sonosthesia.Signals.Xas.Editor;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using Unity.Scripting.LifecycleManagement;
using Object = UnityEngine.Object;

namespace Sonosthesia.Editor
{
    /// <summary>Shared helpers for the Control Signals demo scene builders.</summary>
    [NoAutoStaticsCleanup]
    internal static class ControlSignalsDemoUtility
    {
        public const string SceneRoot = "Assets/Scenes/ControlSignals";
        public const string MenuRoot = "Sonosthesia/Control Signals/";

        private static readonly MethodInfo OptionSetter =
            typeof(INodeOption).GetMethod(nameof(INodeOption.TrySetValue));
        private static readonly MethodInfo PortSetter =
            typeof(IPort).GetMethod(nameof(IPort.TrySetValue));

        // ---- Folders and assets ---------------------------------------------

        public static string EnsureFolder(string path)
        {
            string[] parts = path.Split('/');
            string current = parts[0];
            for (int index = 1; index < parts.Length; index++)
            {
                string next = current + "/" + parts[index];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[index]);
                current = next;
            }
            return path;
        }

        public static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null)
                return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        /// <summary>The conformance fixture, copied so that it is an imported asset of the project (Phases 7 and 9).</summary>
        public const string FixtureAnalysisPath = SceneRoot + "/Phase7/Conformance.xas";
        public const string FixtureSource = "Packages/com.sonosthesia.xas/Tests/EditMode/Fixtures/conformance.xas";

        /// <summary>Copies the pipeline's conformance fixture into the project and imports it as an XAS 2 analysis.</summary>
        public static Xas2Analysis ImportFixture()
        {
            EnsureFolder(FixtureAnalysisPath.Substring(0, FixtureAnalysisPath.LastIndexOf('/')));
            System.IO.File.Copy(System.IO.Path.GetFullPath(FixtureSource), System.IO.Path.GetFullPath(FixtureAnalysisPath), true);
            return ImportAnalysis(FixtureAnalysisPath);
        }

        /// <summary>Imports the <c>.xas</c> file at an asset path, and throws when it cannot be played.</summary>
        public static Xas2Analysis ImportAnalysis(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            var analysis = AssetDatabase.LoadAssetAtPath<Xas2Analysis>(path);
            if (analysis == null || !analysis.IsValid)
                throw new InvalidOperationException($"{path} did not import as an XAS analysis: {(analysis != null ? analysis.Error : "no asset")}");
            return analysis;
        }

        // ---- Graph authoring ------------------------------------------------

        public static ControlSignalGraph NewGraph(string path)
        {
            ControlSignalGraph graph = GraphDatabase.LoadGraph<ControlSignalGraph>(path);
            if (graph != null && graph.GetNodes().Any(node => node == null))
            {
                // Nodes whose types no longer exist (pre-Phase 5 graphs) cannot be removed; start afresh.
                AssetDatabase.DeleteAsset(path);
                graph = null;
            }
            graph ??= GraphDatabase.CreateGraph<ControlSignalGraph>(path);
            foreach (INode node in graph.GetNodes().ToArray())
                graph.RemoveNode(node);
            return graph;
        }

        /// <summary>Adds a node, sets its options (option name, value pairs) and redefines its ports.</summary>
        public static T Add<T>(ControlSignalGraph graph, params object[] options) where T : Node, new()
        {
            if (options.Length % 2 != 0)
                throw new ArgumentException("Options are name, value pairs.", nameof(options));
            var node = new T();
            graph.AddNode(node);
            for (int index = 0; index < options.Length; index += 2)
                SetOption(node, (string)options[index], options[index + 1]);
            if (options.Length > 0)
                node.DefineNode();
            return node;
        }

        /// <summary>An XAS Value node that reads a signal of the analysis in its own unit.</summary>
        public static Xas2ValueNode XasValue(ControlSignalGraph graph, string signal) =>
            Add<Xas2ValueNode>(graph, Xas2ValueNode.SignalOption, signal);

        /// <summary>An XAS Events node on the main peaks of a fixture; its Trigger carries the attribute named.</summary>
        public static Xas2EventsNode XasPeaks(ControlSignalGraph graph, string attribute = XasFixtures.Strength) =>
            Add<Xas2EventsNode>(graph,
                Xas2EventNode.StreamOption, XasFixtures.Peaks,
                Xas2EventNode.ChannelOption, XasFixtures.Main,
                Xas2EventsNode.ValueOption, attribute);

        public static ControlInputNode Input(
            ControlSignalGraph graph, string name,
            ControlSignalKind kind = ControlSignalKind.Continuous,
            ControlValueTypeOption type = ControlValueTypeOption.Float,
            ControlCombine combine = ControlCombine.Blend) =>
            Add<ControlInputNode>(graph,
                ControlInputNode.NameOption, name,
                ControlInputNode.KindOption, kind,
                ControlInputNode.TypeOption, type,
                ControlInputNode.CombineOption, combine);

        public static ControlOutputNode Output(
            ControlSignalGraph graph, string name,
            ControlSignalKind kind = ControlSignalKind.Continuous,
            ControlValueTypeOption type = ControlValueTypeOption.Float) =>
            Add<ControlOutputNode>(graph,
                ControlOutputNode.NameOption, name,
                ControlOutputNode.KindOption, kind,
                ControlOutputNode.TypeOption, type);

        public static void SetOption(INode node, string name, object value)
        {
            INodeOption option = node.GetNodeOptionByName(name)
                ?? throw new ArgumentException($"{node.GetType().Name} has no option '{name}'.");
            value = ConvertTo(value, option.DataType);
            var set = (bool)OptionSetter.MakeGenericMethod(value.GetType()).Invoke(option, new[] { value });
            if (!set)
                throw new ArgumentException($"{node.GetType().Name}.{name} rejected a {value.GetType().Name}.");
        }

        private static object ConvertTo(object value, Type type)
        {
            if (type == null || type.IsInstanceOfType(value))
                return value;
            if (type.IsEnum)
                return Enum.ToObject(type, Convert.ToInt32(value));
            if (value is IConvertible && typeof(IConvertible).IsAssignableFrom(type))
                return Convert.ChangeType(value, type);
            return value;
        }

        /// <summary>Sets the embedded value of an unconnected input port.</summary>
        public static void SetPort(INode node, string port, object value)
        {
            IPort input = node.GetInputPortByName(port)
                ?? throw new ArgumentException($"{node.GetType().Name} has no input '{port}'.");
            var set = (bool)PortSetter.MakeGenericMethod(value.GetType()).Invoke(input, new[] { value });
            if (!set)
                throw new ArgumentException($"{node.GetType().Name}.{port} rejected a {value.GetType().Name}.");
        }

        public static void Connect(ControlSignalGraph graph, INode from, string fromPort, INode to, string toPort)
        {
            IPort output = from.GetOutputPortByName(fromPort)
                ?? throw new ArgumentException($"{from.GetType().Name} has no output '{fromPort}'.");
            IPort input = to.GetInputPortByName(toPort)
                ?? throw new ArgumentException($"{to.GetType().Name} has no input '{toPort}'.");
            graph.Connect(output, input);
        }

        /// <summary>Connects the single output of <paramref name="from"/> (named Value or Out by convention).</summary>
        public static void Connect(ControlSignalGraph graph, INode from, INode to, string toPort)
        {
            IPort output = from.GetOutputPorts().FirstOrDefault()
                ?? throw new ArgumentException($"{from.GetType().Name} has no outputs.");
            IPort input = to.GetInputPortByName(toPort)
                ?? throw new ArgumentException($"{to.GetType().Name} has no input '{toPort}'.");
            graph.Connect(output, input);
        }

        /// <summary>Lays out, saves, imports and returns the compiled graph; throws on compiler errors.</summary>
        /// <remarks>Builders never place nodes themselves; see Design.md §15.5.</remarks>
        public static CompiledControlGraph Compile(ControlSignalGraph graph, string path)
        {
            ControlGraphLayout.Apply(graph);
            GraphDatabase.SaveGraph(graph);
            ControlSignalGraphCompilation compilation = ControlSignalGraphCompiler.Compile(graph);
            if (compilation.Errors.Count > 0)
                throw new InvalidOperationException(
                    $"{path} does not compile:\n" + string.Join("\n", compilation.Errors.Select(error => error.Message)));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<CompiledControlGraph>(path)
                   ?? throw new InvalidOperationException($"{path} imported without a compiled graph.");
        }

        // ---- Timeline -------------------------------------------------------

        public static TimelineAsset NewTimeline(string path)
        {
            TimelineAsset timeline = LoadOrCreate<TimelineAsset>(path);
            foreach (TrackAsset track in timeline.GetRootTracks().ToArray())
                timeline.DeleteTrack(track);
            return timeline;
        }

        /// <summary>An XAS 2 track with one clip that plays the whole analysis.</summary>
        public static TimelineClip AddXasClip(TimelineAsset timeline, Xas2Analysis analysis, string trackName = "XAS 2")
        {
            Xas2Track track = timeline.CreateTrack<Xas2Track>(null, trackName);
            TimelineClip clip = track.CreateClip<Xas2Clip>();
            ((Xas2Clip)clip.asset).Analysis = analysis;
            clip.start = 0;
            clip.duration = analysis.Duration;
            clip.displayName = analysis.name;
            return clip;
        }

        public static TimelineClip AddCurveClip(ControlCurveTrack track, string displayName, double start, double duration)
        {
            TimelineClip clip = track.CreateClip<ControlCurveClip>();
            clip.displayName = displayName;
            clip.start = start;
            clip.duration = duration;
            ((ControlCurveClip)clip.asset).SetDuration(duration);
            return clip;
        }

        /// <summary>Adds a channel and sets each component's curve, in clip-local seconds.</summary>
        public static void Channel(TimelineClip clip, string name, ControlValueTypeOption type, params AnimationCurve[] components)
        {
            ((ControlCurveClip)clip.asset).AddChannel(name, type);
            for (int component = 0; component < components.Length; component++)
                ControlCurveClipUtility.SetCurve(clip, name, component, components[component]);
        }

        public static AnimationCurve Curve(params float[] timeValuePairs)
        {
            var keys = new Keyframe[timeValuePairs.Length / 2];
            for (int index = 0; index < keys.Length; index++)
                keys[index] = new Keyframe(timeValuePairs[index * 2], timeValuePairs[index * 2 + 1]);
            var curve = new AnimationCurve(keys);
            for (int index = 0; index < keys.Length; index++)
                AnimationUtility.SetKeyLeftTangentMode(curve, index, AnimationUtility.TangentMode.ClampedAuto);
            for (int index = 0; index < keys.Length; index++)
                AnimationUtility.SetKeyRightTangentMode(curve, index, AnimationUtility.TangentMode.ClampedAuto);
            return curve;
        }

        public static AnimationCurve Constant(float duration, float value) =>
            AnimationCurve.Constant(0f, duration, value);

        // ---- Scenes ---------------------------------------------------------

        public static Scene NewScene(Vector3 cameraPosition, Vector3 lookAt)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Main Camera") { tag = "MainCamera" };
            camera.transform.position = cameraPosition;
            camera.transform.LookAt(lookAt);
            camera.AddComponent<Camera>();
            var light = new GameObject("Directional Light");
            light.transform.rotation = Quaternion.Euler(45, -30, 0);
            light.AddComponent<Light>().type = LightType.Directional;
            return scene;
        }

        public static ControlSignalTarget Target(string name, CompiledControlGraph graph, params ControlRoute[] routes)
        {
            var gameObject = new GameObject(name);
            ControlSignalTarget target = gameObject.AddComponent<ControlSignalTarget>();
            target.SetGraph(graph);
            target.SetRoutes(routes);
            return target;
        }

        public static PlayableDirector Director(string name, TimelineAsset timeline, ControlSignalTarget target, bool loop = true)
        {
            var gameObject = new GameObject(name);
            PlayableDirector director = gameObject.AddComponent<PlayableDirector>();
            director.playableAsset = timeline;
            director.playOnAwake = true;
            director.extrapolationMode = loop ? DirectorWrapMode.Loop : DirectorWrapMode.Hold;
            foreach (PlayableBinding output in timeline.outputs)
                director.SetGenericBinding(output.sourceObject, target);
            return director;
        }

        public static GameObject Primitive(PrimitiveType type, string name, Vector3 position, float scale = 1f)
        {
            GameObject gameObject = GameObject.CreatePrimitive(type);
            gameObject.name = name;
            gameObject.transform.position = position;
            gameObject.transform.localScale = Vector3.one * scale;
            return gameObject;
        }

        public static Material LitMaterial(string path, Color color)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.color = color;
            EditorUtility.SetDirty(material);
            return material;
        }

        public static void Save(Scene scene, string path)
        {
            EditorSceneManager.SaveScene(scene, path);
            AssetDatabase.SaveAssets();
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
        }

        /// <summary>Moves an asset if it still lives at the old path (used to retire the old phase folders).</summary>
        public static void MoveIfPresent(string from, string to)
        {
            if (AssetDatabase.LoadMainAssetAtPath(from) == null || AssetDatabase.LoadMainAssetAtPath(to) != null)
                return;
            EnsureFolder(to.Substring(0, to.LastIndexOf('/')));
            string error = AssetDatabase.MoveAsset(from, to);
            if (!string.IsNullOrEmpty(error))
                Debug.LogError(error);
        }

        public static void Destroy(Object value)
        {
            if (value != null)
                Object.DestroyImmediate(value);
        }
    }
}
