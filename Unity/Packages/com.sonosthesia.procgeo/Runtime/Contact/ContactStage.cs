using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo
{
    /// <summary>The surface's side of a contact (plan §5.5).</summary>
    [Serializable]
    public struct ContactSurfaceSettings
    {
        [Min(0f), Tooltip("Impulse into the deformation layer per unit of mass times approach speed.")]
        public float strikeGain;
        [Min(0f), Tooltip("Contact time = contact scale x radius x (0.5 + 1.5 x softness) / wave speed: how wide a strike's pulse is.")]
        public float contactScale;
        [Min(0f), Tooltip("Approach speed (units per second) below which a touch rests and does not strike.")]
        public float restSpeed;
        [Range(0f, 1f), Tooltip("Times the sphere's bounciness: the share of the approach speed a free sphere leaves with.")]
        public float restitution;
        [Range(0f, 1f), Tooltip("The share of the sliding speed a bounce takes away.")]
        public float friction;
        [Tooltip("Multiplies the sphere's colour: the colour of the glow.")]
        public Color tint;
        [Min(0f), Tooltip("Glow per unit of the sphere's glow times the impulse.")]
        public float glowGain;
        [Min(0f), Tooltip("The brightest a strike's glow may be.")]
        public float glowLimit;

        public static ContactSurfaceSettings Default => new()
        {
            strikeGain = 0.05f,
            contactScale = 3f,
            restSpeed = 0.05f,
            restitution = 0.8f,
            friction = 0.1f,
            tint = Color.white,
            glowGain = 20f,
            glowLimit = 4f
        };

        public static ContactSurfaceSettings Validate(ContactSurfaceSettings value)
        {
            value.strikeGain = Finite(value.strikeGain, 0f, 1000f);
            value.contactScale = Finite(value.contactScale, 0f, 1000f);
            value.restSpeed = Finite(value.restSpeed, 0f, 1000f);
            value.restitution = Finite(value.restitution, 0f, 1f);
            value.friction = Finite(value.friction, 0f, 1f);
            value.glowGain = Finite(value.glowGain, 0f, 1e6f);
            value.glowLimit = Finite(value.glowLimit, 0f, 1e6f);
            return value;
        }

        internal static float Finite(float value, float minimum, float maximum) =>
            float.IsFinite(value) ? Mathf.Clamp(value, minimum, maximum) : minimum;
    }

    /// <summary>What kind of sphere a slot holds.</summary>
    public enum ContactSphereKind : uint
    {
        Unused = 0,
        /// <summary>Moved by its set's forces; pushed out of the surface and bounced.</summary>
        Free = 1,
        /// <summary>Placed along the line a transform moved (a probe, D11); strikes, is not pushed out.</summary>
        Driven = 2
    }

    /// <summary>Gives a <see cref="ContactStage"/> its sets, surface settings and probe positions at the start of each frame that steps.</summary>
    public interface IContactFrameSource
    {
        void UpdateContact(ContactStage stage, in SimulationFrameContext context);
    }

    /// <summary>The contact counters (D15), read on request.</summary>
    public readonly struct ContactStatus
    {
        public readonly uint Strikes;
        /// <summary>Spheres in contact at the last step.</summary>
        public readonly uint InContact;
        public readonly uint Invalid;
        /// <summary>Sphere-steps at which the speed limit applied.</summary>
        public readonly uint SpeedLimited;
        public readonly uint Steps;
        /// <summary>Spheres resting (in contact without having struck) at the last step.</summary>
        public readonly uint Resting;

        public ContactStatus(uint[] raw)
        {
            Strikes = raw[0];
            InContact = raw[1];
            Invalid = raw[2];
            SpeedLimited = raw[3];
            Steps = raw[4];
            Resting = raw[5];
        }
    }

    /// <summary>
    /// Contact (Reactive Geometry Phase 8, plan §5.3 to §5.6): a fixed number of spheres on the GPU,
    /// in the host's object space, that find the closest triangle of the live surface at every
    /// fixed step (an atomic minimum, D1), are pushed out and bounce, and strike the surface wave.
    /// Five dispatches per step (Advance, then Broad and Resolve twice) and one per frame that
    /// steps for the sphere mesh. Since Phase 9 Resolve also writes a touch record per slot, which
    /// <see cref="TouchReader"/> reads back asynchronously while it has a listener; nothing else
    /// is read back while it runs.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class ContactStage : ISimulationStage, IDisposable
    {
        public const int DefaultCapacity = 64;
        public const int MaximumCapacity = SurfaceWaveStage.MaximumContactStrikes;
        public const int MaximumTriangles = 1 << 17;
        public const int MaximumSets = 8;
        /// <summary>The geodesic frequency of the sphere mesh: 92 vertices a sphere.</summary>
        public const int SphereMeshFrequency = 3;
        private const int StatusCount = 6;
        private const int VertexStride = 40;

        public const uint FlagInContact = 1u;
        public const uint FlagSideKnown = 2u;
        public const uint FlagSideNegative = 4u;
        public const uint FlagHasSurface = 8u;
        public const uint FlagResting = 16u;

        /// <summary>C# twin of <c>SphereProperties</c> in <c>Contact.compute</c>; 64 bytes.</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct SphereProperties
        {
            public Vector3 Start;
            public float Radius;
            public Vector3 Colour;
            public float Mass;
            public float Softness;
            public float Bounciness;
            public float Glow;
            public ContactSphereKind Kind;
            public uint Set;
            public float Range;
            public uint Seed;
            public float Padding;
        }

        /// <summary>C# twin of <c>SphereSet</c>; 48 bytes. The attractor is in the host's object space.</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct SphereSet
        {
            public Vector3 Attractor;
            public float Attraction;
            public Vector3 Gravity;
            public float Drag;
            public float Turbulence;
            public float TurbulenceFrequency;
            public uint AttractToPoint;
            public float Launch;
        }

        /// <summary>C# twin of <c>SphereState</c>; 80 bytes. GPU only, read by tests.</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct SphereState
        {
            public Vector3 Position;
            public uint Flags;
            public Vector3 Velocity;
            public float LastStrike;
            public Vector3 Closest;
            public float Gap;
            public Vector3 Normal;
            public uint Primitive;
            public Vector3 SurfaceVelocity;
            public float Approach;

            public bool InContact => (Flags & FlagInContact) != 0;
            public bool HasSurface => (Flags & FlagHasSurface) != 0;
            public bool Resting => (Flags & FlagResting) != 0;
        }

        /// <summary>
        /// C# twin of <c>TouchRecord</c> in <c>Contact.compute</c>; 80 bytes (plan §5.4). Written
        /// by Resolve: the strike's fields at the strike, the state, depth and slide speed at every
        /// step, the part speed at the step the sphere clears.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct TouchRecord
        {
            public uint Sequence;
            public uint StrikeStep;
            public uint TriangleState;
            public float ApproachSpeed;
            public Vector3 Position;
            public float GrazeSpeed;
            public Vector3 Normal;
            public float SurfaceSpeed;
            public Vector3 RestPosition;
            public float Impulse;
            public float ContactTime;
            public float Depth;
            public float SlideSpeed;
            public float PartSpeed;

            public int Triangle => (int)(TriangleState & 0x3FFFFFFFu);
            public ContactTouchState State => (ContactTouchState)(TriangleState >> 30);
        }

        private static readonly ComputeKernelReference ResetKernel = new("ProcGeo/Contact", "ContactReset");
        private static readonly ComputeKernelReference AdvanceKernel = new("ProcGeo/Contact", "ContactAdvance");
        private static readonly ComputeKernelReference BroadKernel = new("ProcGeo/Contact", "ContactBroad");
        private static readonly ComputeKernelReference ResolveKernel = new("ProcGeo/Contact", "ContactResolve");
        private static readonly ComputeKernelReference MeshKernel = new("ProcGeo/Contact", "ContactSphereMesh");

        [NoAutoStaticsCleanup]
        private static class Ids
        {
            public static readonly int Properties = Shader.PropertyToID("_Properties");
            public static readonly int Sets = Shader.PropertyToID("_Sets");
            public static readonly int DriveFrom = Shader.PropertyToID("_DriveFrom");
            public static readonly int DriveTo = Shader.PropertyToID("_DriveTo");
            public static readonly int States = Shader.PropertyToID("_States");
            public static readonly int Minimum = Shader.PropertyToID("_Minimum");
            public static readonly int Status = Shader.PropertyToID("_ContactStatus");
            public static readonly int Strikes = Shader.PropertyToID("_Strikes");
            public static readonly int Touches = Shader.PropertyToID("_Touches");
            public static readonly int RestPositions = Shader.PropertyToID("_RestPositions");
            public static readonly int Positions = Shader.PropertyToID("_Positions");
            public static readonly int Velocities = Shader.PropertyToID("_Velocities");
            public static readonly int Indices = Shader.PropertyToID("_Indices");
            public static readonly int DeformationWeights = Shader.PropertyToID("_DeformationWeights");
            public static readonly int RestNormals = Shader.PropertyToID("_RestNormals");
            public static readonly int Template = Shader.PropertyToID("_SphereTemplate");
            public static readonly int SphereVertices = Shader.PropertyToID("_SphereVertices");
            public static readonly int SphereCount = Shader.PropertyToID("_SphereCount");
            public static readonly int FirstSphere = Shader.PropertyToID("_FirstSphere");
            public static readonly int ResetCount = Shader.PropertyToID("_ResetCount");
            public static readonly int ClearStatus = Shader.PropertyToID("_ClearStatus");
            public static readonly int TriangleCount = Shader.PropertyToID("_TriangleCount");
            public static readonly int UseDeformationWeights = Shader.PropertyToID("_UseDeformationWeights");
            public static readonly int LastPass = Shader.PropertyToID("_LastPass");
            public static readonly int Step = Shader.PropertyToID("_Step");
            public static readonly int StepInFrame = Shader.PropertyToID("_StepInFrame");
            public static readonly int StepsInFrame = Shader.PropertyToID("_StepsInFrame");
            public static readonly int TemplateVertices = Shader.PropertyToID("_TemplateVertices");
            public static readonly int DeltaTime = Shader.PropertyToID("_DeltaTime");
            public static readonly int Time = Shader.PropertyToID("_Time");
            public static readonly int StrikeGain = Shader.PropertyToID("_StrikeGain");
            public static readonly int ContactScale = Shader.PropertyToID("_ContactScale");
            public static readonly int RestSpeed = Shader.PropertyToID("_RestSpeed");
            public static readonly int Restitution = Shader.PropertyToID("_Restitution");
            public static readonly int Friction = Shader.PropertyToID("_Friction");
            public static readonly int Tint = Shader.PropertyToID("_Tint");
            public static readonly int GlowGain = Shader.PropertyToID("_GlowGain");
            public static readonly int GlowLimit = Shader.PropertyToID("_GlowLimit");
            public static readonly int WaveSpeed = Shader.PropertyToID("_WaveSpeed");
            public static readonly int Strike = Shader.PropertyToID("_Strike");
        }

        private static Vector4[] _template;
        private static int[] _templateTriangles;

        private readonly GeometryResource _resource;
        private readonly SurfaceWaveStage _wave;
        private readonly GeometryCommandScheduler _scheduler;
        private readonly SphereProperties[] _properties;
        private readonly SphereSet[] _sets = new SphereSet[MaximumSets];
        private readonly Vector4[] _driveFrom;
        private readonly Vector4[] _driveTo;
        private readonly uint[] _clearStatus = new uint[StatusCount];
        private readonly GraphicsBuffer _deformationWeights;
        private GraphicsBuffer _propertyBuffer;
        private GraphicsBuffer _setBuffer;
        private GraphicsBuffer _driveFromBuffer;
        private GraphicsBuffer _driveToBuffer;
        private GraphicsBuffer _states;
        private GraphicsBuffer _minimum;
        private GraphicsBuffer _status;
        private GraphicsBuffer _touches;
        private readonly ContactTouchReader _reader;
        private readonly int[] _slotGroup;
        private readonly int[] _slotIndexInGroup;
        private bool _touchGroupsSet;
        private GraphicsBuffer _templateBuffer;
        private GraphicsBuffer _meshVertices;
        private Mesh _mesh;
        private bool _setsDirty = true;
        private bool _drivesDirty = true;
        private float _time;
        private bool _disposed;

        /// <summary>
        /// Allocates contact for <paramref name="resource"/> with room for <paramref name="capacity"/>
        /// spheres (D12), writing its strikes into <paramref name="wave"/> (or nowhere when null).
        /// </summary>
        public ContactStage(GeometryResource resource, SurfaceWaveStage wave, int capacity = DefaultCapacity)
        {
            _resource = resource ?? throw new ArgumentNullException(nameof(resource));
            GeometryLayout layout = resource.Layout;
            if (layout.Topology != PrimitiveTopology.Triangles)
                throw new ArgumentException("Contact needs a triangle mesh.", nameof(resource));
            if (TriangleCountOf(resource) > MaximumTriangles)
                throw new ArgumentException(
                    $"Contact takes at most {MaximumTriangles} triangles; this mesh has {TriangleCountOf(resource)}.",
                    nameof(resource));
            if (capacity < 1 || capacity > MaximumCapacity)
                throw new ArgumentOutOfRangeException(nameof(capacity), $"Between 1 and {MaximumCapacity}.");
            _wave = wave;
            Capacity = capacity;
            Surface = ContactSurfaceSettings.Default;
            string name = layout.Name;
            _properties = new SphereProperties[capacity];
            _driveFrom = new Vector4[capacity];
            _driveTo = new Vector4[capacity];
            _propertyBuffer = GpuBuffers.Structured<SphereProperties>(capacity, $"{name}.ContactProperties", this);
            _setBuffer = GpuBuffers.Structured<SphereSet>(MaximumSets, $"{name}.ContactSets", this);
            _driveFromBuffer = GpuBuffers.Structured<Vector4>(capacity, $"{name}.ContactDriveFrom", this);
            _driveToBuffer = GpuBuffers.Structured<Vector4>(capacity, $"{name}.ContactDriveTo", this);
            _states = GpuBuffers.Structured<SphereState>(capacity, $"{name}.ContactStates", this);
            _minimum = GpuBuffers.Structured<uint>(capacity, $"{name}.ContactMinimum", this);
            _status = GpuBuffers.Structured<uint>(StatusCount, $"{name}.ContactStatus", this);
            _touches = GpuBuffers.Structured<TouchRecord>(capacity, $"{name}.ContactTouches", this);
            _reader = new ContactTouchReader(this, _touches, capacity);
            _slotGroup = new int[capacity];
            _slotIndexInGroup = new int[capacity];
            Array.Fill(_slotGroup, -1);
            EnsureTemplate();
            _templateBuffer = GpuBuffers.Structured<Vector4>(_template.Length, $"{name}.ContactTemplate", this);
            _templateBuffer.SetData(_template);
            _propertyBuffer.SetData(_properties);
            _setBuffer.SetData(_sets);
            _driveFromBuffer.SetData(_driveFrom);
            _driveToBuffer.SetData(_driveTo);
            _status.SetData(_clearStatus);
            _deformationWeights = resource.Attributes.TryGet(AttributeIds.DeformationWeight, out AttributeSet.Entry weights) &&
                weights.Descriptor.Domain == AttributeDomain.Vertex
                ? weights.Buffer
                : null;
            BuildMesh(name);
            _scheduler = new GeometryCommandScheduler($"{name} Contact");
            if (_wave != null)
                _wave.ContactStrikeCount = capacity;
            CommandBuffer command = _scheduler.BeginRecording();
            RecordResetSlots(command, 0, capacity, true);
            RecordMesh(command, 0f);
            _scheduler.ExecuteOnce();
        }

        public int Order => 0;
        public int Capacity { get; }
        public int TriangleCount => TriangleCountOf(_resource);
        public ContactSurfaceSettings Surface { get; set; }
        /// <summary>When set, called at the start of each frame that steps.</summary>
        public IContactFrameSource FrameSource { get; set; }
        /// <summary>One past the highest slot in use: the spheres the kernels walk.</summary>
        public int SphereCount { get; private set; }
        /// <summary>The wave this stage strikes, or null.</summary>
        public SurfaceWaveStage Wave => _wave;
        /// <summary>A geodesic sphere per slot; its vertex buffer is written on each frame that steps.</summary>
        public Mesh SphereMesh => _mesh;
        public GraphicsBuffer States => _states;
        /// <summary>One touch record per slot (plan §5.4).</summary>
        public GraphicsBuffer Touches => _touches;
        /// <summary>Reads the touch records back while it has a listener (plan §5.4).</summary>
        public ContactTouchReader TouchReader => _reader;
        public long DispatchCount { get; private set; }
        public static int VerticesPerSphere
        {
            get
            {
                EnsureTemplate();
                return _template.Length;
            }
        }

        private static int TriangleCountOf(GeometryResource resource) => resource.Layout.IndexCount / 3;

        /// <summary>
        /// Sets slots [<paramref name="first"/>, + <paramref name="count"/>) and returns them to their
        /// start now (one small upload and one dispatch; for a change of layout, not per frame).
        /// </summary>
        public void SetSpheres(int first, SphereProperties[] values, int count)
        {
            ThrowIfDisposed();
            if (first < 0 || count < 0 || first + count > Capacity || values == null || values.Length < count)
                throw new ArgumentOutOfRangeException(nameof(count));
            for (int i = 0; i < count; i++)
            {
                SphereProperties value = values[i];
                value.Set = (uint)Mathf.Clamp((int)value.Set, 0, MaximumSets - 1);
                value.Radius = ContactSurfaceSettings.Finite(value.Radius, 1e-4f, 100f);
                value.Range = Mathf.Max(ContactSurfaceSettings.Finite(value.Range, 0f, 1000f), value.Radius * 2f);
                value.Mass = ContactSurfaceSettings.Finite(value.Mass, 0f, 1e4f);
                value.Softness = ContactSurfaceSettings.Finite(value.Softness, 0f, 1f);
                value.Bounciness = ContactSurfaceSettings.Finite(value.Bounciness, 0f, 1f);
                value.Glow = ContactSurfaceSettings.Finite(value.Glow, 0f, 1e4f);
                _properties[first + i] = value;
                _driveFrom[first + i] = value.Start;
                _driveTo[first + i] = value.Start;
            }
            _drivesDirty = true;
            UpdateSphereCount();
            _propertyBuffer.SetData(_properties, first, first, count);
            CommandBuffer command = _scheduler.BeginRecording();
            command.SetBufferData(_driveFromBuffer, _driveFrom);
            command.SetBufferData(_driveToBuffer, _driveTo);
            _drivesDirty = false;
            RecordResetSlots(command, first, count, false);
            RecordMesh(command, _time);
            _scheduler.ExecuteOnce();
            _reader.ResetSlots(first, count);
        }

        /// <summary>Frees slots [<paramref name="first"/>, + <paramref name="count"/>).</summary>
        public void ClearSpheres(int first, int count)
        {
            ThrowIfDisposed();
            for (int i = first; i < first + count && i < Capacity; i++)
                _properties[i] = default;
            UpdateSphereCount();
            _propertyBuffer.SetData(_properties);
            CommandBuffer command = _scheduler.BeginRecording();
            RecordResetSlots(command, Mathf.Clamp(first, 0, Capacity), Mathf.Clamp(count, 0, Capacity - first), false);
            RecordMesh(command, _time);
            _scheduler.ExecuteOnce();
            _reader.ResetSlots(first, count);
        }

        public SphereProperties GetSphere(int slot) => _properties[slot];

        /// <summary>
        /// The touch group (as <see cref="SetTouchGroups"/> gave them: a sphere set or a probe) that
        /// holds <paramref name="slot"/>, and its index within it; −1 and 0 for a slot in no group.
        /// </summary>
        public int GroupOf(int slot, out int indexInGroup)
        {
            if ((uint)slot >= (uint)Capacity)
            {
                indexInGroup = 0;
                return -1;
            }
            indexInGroup = _slotIndexInGroup[slot];
            return _slotGroup[slot];
        }

        /// <summary>A set's motion, uploaded at the next frame that steps.</summary>
        public void SetSet(int index, in SphereSet value)
        {
            if ((uint)index >= MaximumSets) throw new ArgumentOutOfRangeException(nameof(index));
            _sets[index] = value;
            _setsDirty = true;
        }

        /// <summary>
        /// Where a driven sphere is now, in the host's object space: over this frame's steps it moves
        /// from where it was set at the frame that last stepped to here. Called once per frame that
        /// steps (by the frame source), before the steps.
        /// </summary>
        public void SetDrive(int slot, Vector3 position)
        {
            if ((uint)slot >= (uint)Capacity) throw new ArgumentOutOfRangeException(nameof(slot));
            Vector4 to = position;
            if (_driveFrom[slot] == _driveTo[slot] && _driveTo[slot] == to) return;
            _driveFrom[slot] = _driveTo[slot];
            _driveTo[slot] = to;
            _drivesDirty = true;
        }

        public void BeginFrame(CommandBuffer command, in SimulationFrameContext context)
        {
            ThrowIfDisposed();
            FrameSource?.UpdateContact(this, context);
            if (_setsDirty)
            {
                command.SetBufferData(_setBuffer, _sets);
                _setsDirty = false;
            }
            if (_drivesDirty)
            {
                command.SetBufferData(_driveFromBuffer, _driveFrom);
                command.SetBufferData(_driveToBuffer, _driveTo);
                _drivesDirty = false;
            }
        }

        public void RecordStep(CommandBuffer command, in SimulationStageContext context)
        {
            ThrowIfDisposed();
            if (SphereCount == 0)
                return;
            ContactSurfaceSettings surface = ContactSurfaceSettings.Validate(Surface);
            ComputeShader shader = AdvanceKernel.Shader;
            command.SetComputeIntParam(shader, Ids.SphereCount, SphereCount);
            command.SetComputeIntParam(shader, Ids.TriangleCount, TriangleCount);
            command.SetComputeIntParam(shader, Ids.Step, (int)context.Step);
            command.SetComputeIntParam(shader, Ids.StepInFrame, context.StepInFrame);
            command.SetComputeIntParam(shader, Ids.StepsInFrame, context.StepsInFrame);
            command.SetComputeFloatParam(shader, Ids.DeltaTime, context.FixedDeltaTime);
            command.SetComputeFloatParam(shader, Ids.Time, context.Time);
            command.SetComputeFloatParam(shader, Ids.StrikeGain, surface.strikeGain);
            command.SetComputeFloatParam(shader, Ids.ContactScale, surface.contactScale);
            command.SetComputeFloatParam(shader, Ids.RestSpeed, surface.restSpeed);
            command.SetComputeFloatParam(shader, Ids.Restitution, surface.restitution);
            command.SetComputeFloatParam(shader, Ids.Friction, surface.friction);
            command.SetComputeVectorParam(shader, Ids.Tint, (Vector4)surface.tint);
            command.SetComputeFloatParam(shader, Ids.GlowGain, surface.glowGain);
            command.SetComputeFloatParam(shader, Ids.GlowLimit, surface.glowLimit);
            command.SetComputeFloatParam(shader, Ids.WaveSpeed,
                _wave != null ? Mathf.Max(_wave.Settings.deformation.speed, 1e-3f) : 1f);
            command.SetComputeIntParam(shader, Ids.Strike, _wave != null ? 1 : 0);
            command.SetComputeIntParam(shader, Ids.UseDeformationWeights, _deformationWeights != null ? 1 : 0);
            _time = context.Time;
            int sphereGroups = GeometryCompute.Groups(SphereCount);

            command.BeginSample("ProcGeo.Contact");
            int kernel = AdvanceKernel.Kernel;
            BindSpheres(command, shader, kernel);
            command.SetComputeBufferParam(shader, kernel, Ids.DriveFrom, _driveFromBuffer);
            command.SetComputeBufferParam(shader, kernel, Ids.DriveTo, _driveToBuffer);
            command.DispatchCompute(shader, kernel, sphereGroups, 1, 1);

            // Two passes of search and resolve: a push out of one triangle can put a sphere into
            // the next one where the surface is concave (a dent), and the second pass resolves it
            // against that one. With the deeper dents of a softer inward limit tried at M9, one
            // pass left a sphere of radius 0.05 up to 2.4e-3 inside an icosphere, two 2.8e-4. A sphere cannot strike twice in a step (it is in contact after
            // the first pass); the counters of spheres in contact count on the last pass only.
            for (int pass = 0; pass < ResolvePasses; pass++)
                RecordSearchAndResolve(command, shader, context, sphereGroups, pass == ResolvePasses - 1);
            command.EndSample("ProcGeo.Contact");
            DispatchCount += 1 + 2 * ResolvePasses;
        }

        /// <summary>Search and resolve passes per step (Design §6.4).</summary>
        public const int ResolvePasses = 2;

        private void RecordSearchAndResolve(CommandBuffer command, ComputeShader shader, in SimulationStageContext context,
            int sphereGroups, bool lastPass)
        {
            int kernel = BroadKernel.Kernel;
            command.SetComputeBufferParam(shader, kernel, Ids.Properties, _propertyBuffer);
            command.SetComputeBufferParam(shader, kernel, Ids.States, _states);
            command.SetComputeBufferParam(shader, kernel, Ids.Minimum, _minimum);
            command.SetComputeBufferParam(shader, kernel, Ids.Positions, context.Positions);
            command.SetComputeBufferParam(shader, kernel, Ids.Indices, _resource.Indices);
            command.DispatchCompute(shader, kernel, Math.Max(1, GeometryCompute.Groups(TriangleCount)), 1, 1);

            kernel = ResolveKernel.Kernel;
            BindSpheres(command, shader, kernel);
            command.SetComputeBufferParam(shader, kernel, Ids.Positions, context.Positions);
            command.SetComputeBufferParam(shader, kernel, Ids.Velocities, context.Velocities);
            command.SetComputeBufferParam(shader, kernel, Ids.Indices, _resource.Indices);
            command.SetComputeBufferParam(shader, kernel, Ids.DeformationWeights, _deformationWeights ?? _resource.Neutral);
            command.SetComputeBufferParam(shader, kernel, Ids.RestNormals,
                _resource.Attributes.Require(AttributeIds.RestNormal).Buffer);
            command.SetComputeBufferParam(shader, kernel, Ids.Strikes, _wave != null ? _wave.Strikes : NoStrikes());
            command.SetComputeBufferParam(shader, kernel, Ids.Touches, _touches);
            command.SetComputeBufferParam(shader, kernel, Ids.RestPositions,
                _resource.Attributes.Require(AttributeIds.RestPosition).Buffer);
            command.SetComputeIntParam(shader, Ids.LastPass, lastPass ? 1 : 0);
            command.DispatchCompute(shader, kernel, sphereGroups, 1, 1);
        }

        // With no wave the strike buffer is never written (_Strike is 0); any structured buffer of
        // the right stride would do, so the stage keeps one of its own.
        private GraphicsBuffer _noStrikes;
        private GraphicsBuffer NoStrikes() =>
            _noStrikes ??= GpuBuffers.Structured<SurfaceWaveStage.StrikeRecord>(1, $"{_resource.Layout.Name}.ContactNoStrikes", this);

        private void BindSpheres(CommandBuffer command, ComputeShader shader, int kernel)
        {
            command.SetComputeBufferParam(shader, kernel, Ids.Properties, _propertyBuffer);
            command.SetComputeBufferParam(shader, kernel, Ids.Sets, _setBuffer);
            command.SetComputeBufferParam(shader, kernel, Ids.States, _states);
            command.SetComputeBufferParam(shader, kernel, Ids.Minimum, _minimum);
            command.SetComputeBufferParam(shader, kernel, Ids.Status, _status);
        }

        public void RecordPublish(CommandBuffer command, in SimulationStageContext context)
        {
            ThrowIfDisposed();
            RecordMesh(command, context.Time);
            // After the frame's steps and on the same command buffer, so the snapshot holds them.
            _reader.RecordFrame(command, context);
        }

        public void RecordReset(CommandBuffer command, in SimulationStageContext context)
        {
            ThrowIfDisposed();
            for (int i = 0; i < Capacity; i++)
                _driveFrom[i] = _driveTo[i];
            command.SetBufferData(_driveFromBuffer, _driveFrom);
            _time = 0f;
            RecordResetSlots(command, 0, Capacity, true);
            _reader.Reset();
        }

        private void RecordResetSlots(CommandBuffer command, int first, int count, bool clearStatus)
        {
            if (count <= 0 && !clearStatus) return;
            ComputeShader shader = ResetKernel.Shader;
            int kernel = ResetKernel.Kernel;
            command.SetComputeIntParam(shader, Ids.FirstSphere, first);
            command.SetComputeIntParam(shader, Ids.ResetCount, count);
            command.SetComputeIntParam(shader, Ids.ClearStatus, clearStatus ? 1 : 0);
            command.SetComputeBufferParam(shader, kernel, Ids.Properties, _propertyBuffer);
            command.SetComputeBufferParam(shader, kernel, Ids.States, _states);
            command.SetComputeBufferParam(shader, kernel, Ids.Minimum, _minimum);
            command.SetComputeBufferParam(shader, kernel, Ids.Status, _status);
            command.SetComputeBufferParam(shader, kernel, Ids.Touches, _touches);
            command.DispatchCompute(shader, kernel, Math.Max(1, GeometryCompute.Groups(count)), 1, 1);
            DispatchCount++;
        }

        private void RecordMesh(CommandBuffer command, float time)
        {
            if (_meshVertices == null) return;
            ComputeShader shader = MeshKernel.Shader;
            int kernel = MeshKernel.Kernel;
            command.SetComputeIntParam(shader, Ids.SphereCount, Capacity);
            command.SetComputeIntParam(shader, Ids.TemplateVertices, _template.Length);
            command.SetComputeFloatParam(shader, Ids.Time, time);
            command.SetComputeBufferParam(shader, kernel, Ids.Properties, _propertyBuffer);
            command.SetComputeBufferParam(shader, kernel, Ids.States, _states);
            command.SetComputeBufferParam(shader, kernel, Ids.Template, _templateBuffer);
            command.SetComputeBufferParam(shader, kernel, Ids.SphereVertices, _meshVertices);
            command.DispatchCompute(shader, kernel, Math.Max(1, GeometryCompute.Groups(Capacity * _template.Length)), 1, 1);
            DispatchCount++;
        }

        /// <summary>
        /// The groups a touch names (<see cref="ContactTouch.Group"/>): each (first slot, count),
        /// one per sphere set or probe that holds slots, whether or not it is drawn. Until this is
        /// called, the mesh groups stand for them.
        /// </summary>
        public void SetTouchGroups(IReadOnlyList<Vector2Int> groups)
        {
            ThrowIfDisposed();
            _touchGroupsSet = true;
            FillSlotGroups(groups);
        }

        private void FillSlotGroups(IReadOnlyList<Vector2Int> groups)
        {
            Array.Fill(_slotGroup, -1);
            Array.Clear(_slotIndexInGroup, 0, Capacity);
            for (int g = 0; g < groups.Count; g++)
            {
                int first = Mathf.Clamp(groups[g].x, 0, Capacity);
                int count = Mathf.Clamp(groups[g].y, 0, Capacity - first);
                for (int s = 0; s < count; s++)
                {
                    _slotGroup[first + s] = g;
                    _slotIndexInGroup[first + s] = s;
                }
            }
        }

        /// <summary>
        /// One submesh per group of slots (a sphere set or a probe), so each draws with its own
        /// material. Slots in no group are not drawn.
        /// </summary>
        public void SetMeshGroups(IReadOnlyList<Vector2Int> groups)
        {
            ThrowIfDisposed();
            int perSphere = _templateTriangles.Length;
            int verticesPerSphere = _template.Length;
            if (!_touchGroupsSet)
                FillSlotGroups(groups);
            _mesh.subMeshCount = Math.Max(1, groups.Count);
            if (groups.Count == 0)
            {
                _mesh.SetIndices(Array.Empty<int>(), MeshTopology.Triangles, 0, false);
                RefreshVertexBuffer();
                return;
            }
            for (int g = 0; g < groups.Count; g++)
            {
                int first = Mathf.Clamp(groups[g].x, 0, Capacity);
                int count = Mathf.Clamp(groups[g].y, 0, Capacity - first);
                int[] indices = new int[count * perSphere];
                for (int s = 0; s < count; s++)
                for (int i = 0; i < perSphere; i++)
                    indices[s * perSphere + i] = (first + s) * verticesPerSphere + _templateTriangles[i];
                _mesh.SetIndices(indices, MeshTopology.Triangles, g, false);
            }
            RefreshVertexBuffer();
        }

        // Changing the mesh from the CPU may give it a new vertex buffer: take it again, and
        // write the spheres into it at once.
        private void RefreshVertexBuffer()
        {
            _meshVertices?.Dispose();
            _meshVertices = _mesh.GetVertexBuffer(0);
            CommandBuffer command = _scheduler.BeginRecording();
            RecordMesh(command, _time);
            _scheduler.ExecuteOnce();
        }

        /// <summary>The sphere mesh's bounds, in the host's object space.</summary>
        public void SetMeshBounds(Bounds bounds) => _mesh.bounds = bounds;

        private void BuildMesh(string name)
        {
            _mesh = new Mesh { name = $"{name} Contact Spheres", hideFlags = HideFlags.DontSave };
            _mesh.indexFormat = IndexFormat.UInt32;
            _mesh.vertexBufferTarget |= GraphicsBuffer.Target.Raw;
            int vertices = Capacity * _template.Length;
            _mesh.SetVertexBufferParams(vertices,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4));
            _mesh.SetVertexBufferData(new float[vertices * VertexStride / 4], 0, 0, vertices * VertexStride / 4);
            _mesh.subMeshCount = 1;
            _mesh.SetIndices(Array.Empty<int>(), MeshTopology.Triangles, 0, false);
            _mesh.bounds = _resource.Mesh.bounds;
            _meshVertices = _mesh.GetVertexBuffer(0);
        }

        private void UpdateSphereCount()
        {
            int count = 0;
            for (int i = 0; i < Capacity; i++)
                if (_properties[i].Kind != ContactSphereKind.Unused)
                    count = i + 1;
            SphereCount = count;
        }

        /// <summary>The counters (D15): one readback, for tests and Inspectors, never per frame.</summary>
        public ContactStatus ReadStatus()
        {
            ThrowIfDisposed();
            uint[] raw = new uint[StatusCount];
            _status.GetData(raw);
            return new ContactStatus(raw);
        }

        /// <summary>Every slot's touch record: one readback that waits, for tests and diagnostics.</summary>
        public TouchRecord[] ReadTouches()
        {
            ThrowIfDisposed();
            TouchRecord[] touches = new TouchRecord[Capacity];
            _touches.GetData(touches);
            return touches;
        }

        /// <summary>Every slot's state: one readback, for tests and diagnostics.</summary>
        public SphereState[] ReadStates()
        {
            ThrowIfDisposed();
            SphereState[] states = new SphereState[Capacity];
            _states.GetData(states);
            return states;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_wave != null)
                _wave.ContactStrikeCount = 0;
            _reader.Dispose();
            _scheduler.Dispose();
            GpuBufferRegistry.Release(ref _propertyBuffer);
            GpuBufferRegistry.Release(ref _setBuffer);
            GpuBufferRegistry.Release(ref _driveFromBuffer);
            GpuBufferRegistry.Release(ref _driveToBuffer);
            GpuBufferRegistry.Release(ref _states);
            GpuBufferRegistry.Release(ref _minimum);
            GpuBufferRegistry.Release(ref _status);
            GpuBufferRegistry.Release(ref _touches);
            GpuBufferRegistry.Release(ref _templateBuffer);
            if (_noStrikes != null)
                GpuBufferRegistry.Release(ref _noStrikes);
            _meshVertices?.Dispose();
            _meshVertices = null;
            if (_mesh != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(_mesh);
                else UnityEngine.Object.DestroyImmediate(_mesh);
                _mesh = null;
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(ContactStage));
        }

        /// <summary>A geodesic sphere of frequency <see cref="SphereMeshFrequency"/> (92 vertices), unit radius.</summary>
        private static void EnsureTemplate()
        {
            if (_template != null) return;
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            Vector3[] corners =
            {
                new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
                new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
                new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1)
            };
            int[] faces =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
                1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
                4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1
            };
            const int f = SphereMeshFrequency;
            List<Vector3> vertices = new();
            Dictionary<Vector3Int, int> lookup = new();
            List<int> triangles = new();
            int Vertex(Vector3 p)
            {
                p.Normalize();
                Vector3Int key = new(Mathf.RoundToInt(p.x * 1e4f), Mathf.RoundToInt(p.y * 1e4f), Mathf.RoundToInt(p.z * 1e4f));
                if (!lookup.TryGetValue(key, out int index))
                {
                    index = vertices.Count;
                    vertices.Add(p);
                    lookup.Add(key, index);
                }
                return index;
            }
            for (int face = 0; face < faces.Length; face += 3)
            {
                Vector3 a = corners[faces[face]], b = corners[faces[face + 1]], c = corners[faces[face + 2]];
                Vector3 Point(int i, int j) => a + (b - a) * i / f + (c - a) * j / f;
                for (int i = 0; i < f; i++)
                for (int j = 0; j < f - i; j++)
                {
                    triangles.Add(Vertex(Point(i, j)));
                    triangles.Add(Vertex(Point(i + 1, j)));
                    triangles.Add(Vertex(Point(i, j + 1)));
                    if (j < f - i - 1)
                    {
                        triangles.Add(Vertex(Point(i + 1, j)));
                        triangles.Add(Vertex(Point(i + 1, j + 1)));
                        triangles.Add(Vertex(Point(i, j + 1)));
                    }
                }
            }
            _template = new Vector4[vertices.Count];
            for (int i = 0; i < vertices.Count; i++)
                _template[i] = vertices[i];
            _templateTriangles = triangles.ToArray();
        }
    }
}
