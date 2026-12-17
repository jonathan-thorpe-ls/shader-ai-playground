using System.Linq;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Channels.Signals;
using Sonosthesia.Channels.Signals.Editor;
using Sonosthesia.ControlChannels.Demos;
using Sonosthesia.ProcGeo;
using Sonosthesia.ProcGeo.Signals;
using Sonosthesia.Signals;
using Sonosthesia.Signals.Editor;
using Unity.GraphToolkit.Editor;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using ChannelDeclaration = Sonosthesia.Channels.ChannelDeclaration;
using static Sonosthesia.ControlChannels.Editor.ControlChannelsDemoUtility;
using B = Sonosthesia.ControlChannels.Editor.ControlChannelsPhase3Builder;
using CS = Sonosthesia.Editor.ControlSignalsDemoUtility;

namespace Sonosthesia.ControlChannels.Bridge
{
    /// <summary>
    /// Builds scenes 4 and 5 of Control Channels Phase 3 (plan §5.6), which use the bridge, and
    /// holds the menu that builds all seven. Their signal graphs are built from code with the
    /// Control Signals builders' helpers, which are called and never changed; that is why this
    /// builder has no assembly definition (as <c>ControlChannelsBridgeBuilder</c>). Scene 5 also
    /// uses procedural geometry and its bridge, <c>com.sonosthesia.procgeo.signals</c>.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ControlChannelsPhase3BridgeBuilder
    {
        [MenuItem(B.Menu + "Create All")]
        public static void CreateAll()
        {
            B.CreateChannelScenes();
            CreateDragAndTorque();
            CreateDeform();
        }

        private static ControlSignalGraph NewGraph(string name)
        {
            Folder(B.Phase, "Graphs");
            return CS.NewGraph(B.GraphPath(name));
        }

        private static T Channel<T>(ControlSignalGraph graph, string channel, string schema, string fields, params object[] options)
            where T : ChannelSchemaNode, new()
        {
            object[] all = { ChannelSchemaNode.SchemaOption, schema, ChannelSchemaNode.FieldsOption, fields };
            if (channel != null) all = all.Concat(new object[] { ChannelNodeBase.ChannelOption, channel }).ToArray();
            return CS.Add<T>(graph, all.Concat(options).ToArray());
        }

        private static RemapNode Remap(ControlSignalGraph graph, INode from, string port, Vector2 input, Vector2 output)
        {
            RemapNode remap = CS.Add<RemapNode>(graph);
            CS.SetPort(remap, "In Min", input.x);
            CS.SetPort(remap, "In Max", input.y);
            CS.SetPort(remap, "Out Min", output.x);
            CS.SetPort(remap, "Out Max", output.y);
            CS.Connect(graph, from, port, remap, "In");
            return remap;
        }

        private static void ToOutput(ControlSignalGraph graph, INode from, string port, string name,
            ControlValueTypeOption type = ControlValueTypeOption.Float)
        {
            ControlOutputNode output = CS.Output(graph, name, ControlSignalKind.Continuous, type);
            CS.Connect(graph, from, port, output, ControlOutputNode.ValuePort);
        }

        // ---------------------------------------------------------------- 4 Drag And Torque

        /// <summary>The pad summarised: the <c>twist</c> of the latest touch, as a torque about the wheel's up axis.</summary>
        public static CompiledControlGraph TorqueGraphAsset()
        {
            ControlSignalGraph graph = NewGraph(B.TorqueGraph);
            ChannelSummaryNode summary = Channel<ChannelSummaryNode>(graph, "touch", ChannelSchemas.TouchName, "",
                ChannelSummaryNode.ReduceOption, ChannelReduce.Latest);
            ToOutput(graph, summary, ChannelSchemas.TouchFields.Twist, B.TwistOutput);
            RemapNode torque = Remap(graph, summary, ChannelSchemas.TouchFields.Twist, B.TwistRange, B.TorqueRange);
            ComposeNode vector = CS.Add<ComposeNode>(graph);
            CS.Connect(graph, torque, "Out", vector, "Y");
            ToOutput(graph, vector, "Out", B.TorqueOutput, ControlValueTypeOption.Vector3);
            return CS.Compile(graph, B.GraphPath(B.TorqueGraph));
        }

        [MenuItem(B.Menu + B.DragAndTorque)]
        public static void CreateDragAndTorque()
        {
            CompiledControlGraph graph = TorqueGraphAsset();
            Scene scene = NewScene();
            string folder = Folder(B.Phase);
            Stage(new Vector3(0.1f, 1.2f, -1.45f), B.PadCameraEuler);
            Material padMaterial = Lit(folder, "Pad", new Color(0.2f, 0.21f, 0.25f), smoothness: 0.2f);
            Material actorMaterial = Lit(folder, "Actor", new Color(0.85f, 0.6f, 0.3f), smoothness: 0.6f);
            Material wheelMaterial = Lit(folder, "Wheel", new Color(0.55f, 0.58f, 0.65f), smoothness: 0.6f);
            Material notch = Lit(folder, "Notch", new Color(1f, 0.62f, 0.25f), smoothness: 0.6f);
            Material lines = Lines(folder, "Line");

            Hub(new ChannelDeclaration("touch", ChannelSchemas.TouchName, initialStrands: 8, maximumStrands: 16, tail: B.TouchTail));
            B.Pad("Pad", B.TorquePad, B.TorquePadSize, padMaterial);
            GameObject actors = new("Actors");
            for (int i = 0; i < B.TorqueActors.Length; i++)
            {
                var a = B.TorqueActors[i];
                // A box shows the turn that twist measures.
                TouchMover mover = B.Actor($"Actor {i + 1}", B.ActorRadius, actorMaterial, B.TorquePad + a.offset, a.size, a.cycles, a.phase,
                    a.spin, actors.transform);
                GameObject mark = Shape(PrimitiveType.Cube, "Mark", notch, mover.transform);
                mark.transform.localPosition = new Vector3(0f, 0f, 0.6f);
                mark.transform.localScale = new Vector3(0.3f, 0.3f, 1.2f);
            }

            GameObject prefab = new("Line");
            LineRenderer line = prefab.AddComponent<LineRenderer>();
            line.sharedMaterial = lines;
            line.startColor = new Color(0.3f, 0.85f, 1f, 0.3f);
            line.endColor = new Color(0.3f, 0.85f, 1f, 1f);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.numCapVertices = 2;
            line.enabled = false;
            prefab.AddComponent<TouchLine>().Configure(line, 0.012f);
            new GameObject("Lines").AddComponent<StreamPool>().Configure("touch", Prefab(prefab, folder, "Line"), null, 4);

            GameObject wheel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            wheel.name = "Wheel";
            wheel.transform.position = B.Wheel;
            wheel.transform.localScale = new Vector3(0.5f, 0.03f, 0.5f);
            wheel.GetComponent<Renderer>().sharedMaterial = wheelMaterial;
            Object.DestroyImmediate(wheel.GetComponent<Collider>());
            GameObject spoke = Shape(PrimitiveType.Cube, "Spoke", notch, wheel.transform);
            spoke.transform.localPosition = new Vector3(0f, 1f, 0.25f);
            spoke.transform.localScale = new Vector3(0.08f, 0.5f, 0.5f);
            Rigidbody body = wheel.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.mass = 0.5f;
            body.angularDamping = 1.5f;
            body.maxAngularVelocity = 20f;
            // No collider, so Unity would take an inertia of 1 on each axis and the wheel would
            // barely turn (0.2 rad/s in the first capture): a disc of radius 25 cm instead.
            body.automaticInertiaTensor = false;
            float discInertia = 0.5f * body.mass * 0.25f * 0.25f;
            body.inertiaTensor = new Vector3(discInertia * 0.5f, discInertia, discInertia * 0.5f);
            body.inertiaTensorRotation = Quaternion.identity;
            body.constraints = RigidbodyConstraints.FreezePosition | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            RigidbodyControlSlot slot = wheel.AddComponent<RigidbodyControlSlot>();
            slot.Configure(body, Vector3.up);
            Label("Turned by the twist of the latest touch", B.Wheel + new Vector3(-0.28f, 0.05f, 0.32f), 0.012f);

            ControlSignalTarget target = CS.Target("Signals", graph, new ControlRoute(B.TorqueOutput, slot, RigidbodyControlSlot.TorqueSlot));
            target.gameObject.AddComponent<ChannelSignals>();

            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("4 Drag And Torque: a line per stream between the pad and the actor, through the endpoint registry; the wheel turns with the twist of the latest touch, through Channel Signals",
                    true, "touch");
            Save(scene, B.ScenePath(B.DragAndTorque));
        }

        // ---------------------------------------------------------------- 5 Deform

        /// <summary>The graph each pooled deformer runs on its own touch stream: the amplitude from the speed.</summary>
        public static CompiledControlGraph DeformGraphAsset()
        {
            ControlSignalGraph graph = NewGraph(B.DeformGraph);
            StreamNode stream = Channel<StreamNode>(graph, null, ChannelSchemas.TouchName, "");
            RemapNode amplitude = Remap(graph, stream, ChannelSchemas.TouchFields.Speed, B.SpeedRange, B.AmplitudeRange);
            ToOutput(graph, amplitude, "Out", B.AmplitudeOutput);
            return CS.Compile(graph, B.GraphPath(B.DeformGraph));
        }

        [MenuItem(B.Menu + B.Deform)]
        public static void CreateDeform()
        {
            CompiledControlGraph graph = DeformGraphAsset();
            Scene scene = NewScene();
            string folder = Folder(B.Phase);
            Stage(new Vector3(0f, 1.15f, -1.35f), B.PadCameraEuler);
            Material actorMaterial = Lit(folder, "Actor", new Color(0.85f, 0.6f, 0.3f), smoothness: 0.6f);

            Hub(new ChannelDeclaration("touch", ChannelSchemas.TouchName, initialStrands: 4, maximumStrands: 8, tail: 0.6f));

            B.Floor(folder);

            // A tube, bound to its centre path, so the host runs vertex deformers (B.DeformTube).
            GameObject surface = new("Surface");
            surface.SetActive(false);
            surface.transform.position = B.DeformTube;
            ParametricGeometrySettings tube = ParametricGeometrySettings.Default;
            tube.uSegments = 128;
            tube.vSegments = 48;
            tube.curveLength = B.DeformTubeLength;
            tube.tubeRadius = B.DeformTubeRadius;
            ProceduralMeshRenderer host = surface.AddComponent<ProceduralMeshRenderer>();
            host.SetGeneratorSettings(new ParametricGeneratorSettings(ParametricGeometryType.LineTube, tube));
            surface.SetActive(true);

            // The touch volume: a box around the tube, seen through.
            GameObject volume = new("Touch Volume");
            volume.transform.position = B.DeformTube;
            BoxCollider box = volume.AddComponent<BoxCollider>();
            box.size = B.DeformVolumeSize;
            volume.AddComponent<TouchSource>().Configure("touch", box);

            GameObject actors = new("Actors");
            for (int i = 0; i < B.DeformActors.Length; i++)
            {
                var a = B.DeformActors[i];
                B.Actor($"Actor {i + 1}", B.ActorRadius, actorMaterial, a.centre, a.size, a.cycles, a.phase, 0f, actors.transform);
            }

            // A deformer per stream, under the surface's host: placed at the touch, its amplitude
            // from the stream's speed through the stream graph and the deformer's slots.
            GameObject prefab = new("Deformer");
            prefab.AddComponent<TouchMarker>().Configure(ChannelSchemas.TouchFields.Position, "", 0f, 0f);
            VertexNormalOffsetDeformer deformer = prefab.AddComponent<VertexNormalOffsetDeformer>();
            deformer.SpatialSource = new SpatialSourceParameters
            {
                enabled = true,
                localCenter = Vector3.zero,
                localForward = Vector3.forward,
                innerRadius = 0.04f,
                outerRadius = 0.3f,
                weight = 1f,
                falloff = SpatialFalloffMode.Smoothstep
            };
            GeometryControlSlots slots = GeometryControlSlots.AddFor(deformer);
            ControlSignalTarget target = prefab.AddComponent<ControlSignalTarget>();
            target.SetGraph(graph);
            target.SetRoutes(new ControlRoute(B.AmplitudeOutput, slots, "procgeo.vertexNormalOffset.amplitude"));
            prefab.AddComponent<StreamSignals>().Configure(ChannelSchemas.TouchName, "");
            new GameObject("Deformers").AddComponent<StreamPool>().Configure("touch", Prefab(prefab, folder, "Deformer"), surface.transform, 8);

            new GameObject("Status").AddComponent<ChannelStatusOverlay>()
                .Configure("5 Deform: a deformer per touch stream ripples the surface where the actor is, as strongly as it moves, through Stream Signals and the deformer's slots",
                    true, "touch");
            Save(scene, B.ScenePath(B.Deform));
        }
    }
}
