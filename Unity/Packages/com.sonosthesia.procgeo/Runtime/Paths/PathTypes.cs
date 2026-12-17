using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo
{
    /// <summary>Single-path data emitted by tube generators (Phase 5 binding form).</summary>
    public sealed class PathGeometryData
    {
        public PathGeometryData(
            Vector3[] positions,
            Vector3[] tangents,
            Vector3[] normals,
            Vector3[] binormals,
            float[] distances,
            bool closed,
            uint[] vertexPathIndices,
            float[] vertexPathBlends,
            Vector2[] crossSectionPositions)
        {
            Positions = positions ?? throw new ArgumentNullException(nameof(positions));
            Tangents = tangents ?? throw new ArgumentNullException(nameof(tangents));
            Normals = normals ?? throw new ArgumentNullException(nameof(normals));
            Binormals = binormals ?? throw new ArgumentNullException(nameof(binormals));
            Distances = distances ?? throw new ArgumentNullException(nameof(distances));
            VertexPathIndices = vertexPathIndices ??
                throw new ArgumentNullException(nameof(vertexPathIndices));
            VertexPathBlends = vertexPathBlends ??
                throw new ArgumentNullException(nameof(vertexPathBlends));
            CrossSectionPositions = crossSectionPositions ??
                throw new ArgumentNullException(nameof(crossSectionPositions));
            if (positions.Length < 2)
                throw new ArgumentException("A path requires at least two samples.");
            if (tangents.Length != positions.Length ||
                normals.Length != positions.Length ||
                binormals.Length != positions.Length ||
                distances.Length != positions.Length)
            {
                throw new ArgumentException("All path buffers must have matching sample counts.");
            }
            if (vertexPathBlends.Length != vertexPathIndices.Length ||
                crossSectionPositions.Length != vertexPathIndices.Length)
            {
                throw new ArgumentException("All path binding buffers must match vertex count.");
            }
            Closed = closed;
        }

        public Vector3[] Positions { get; }
        public Vector3[] Tangents { get; }
        public Vector3[] Normals { get; }
        public Vector3[] Binormals { get; }
        public float[] Distances { get; }
        public bool Closed { get; }
        public uint[] VertexPathIndices { get; }
        public float[] VertexPathBlends { get; }
        public Vector2[] CrossSectionPositions { get; }
    }

    /// <summary>
    /// A compute kernel in a Resources shader, loaded on first use and cached.
    /// </summary>
    public sealed class ComputeKernelReference
    {
        private readonly string _resourcePath;
        private readonly string _kernelName;
        private ComputeShader _shader;
        private int _kernel = -1;

        public ComputeKernelReference(string resourcePath, string kernelName)
        {
            _resourcePath = resourcePath;
            _kernelName = kernelName;
        }

        public ComputeShader Shader
        {
            get
            {
                if (_shader == null)
                {
                    _shader = Resources.Load<ComputeShader>(_resourcePath) ??
                        throw new InvalidOperationException($"{_resourcePath}.compute was not found.");
                    _kernel = _shader.FindKernel(_kernelName);
                }
                return _shader;
            }
        }

        public int Kernel
        {
            get
            {
                if (_shader == null)
                    _ = Shader;
                return _kernel;
            }
        }
    }

    /// <summary>Binds a <see cref="SpatialSourceParameters"/> to SpatialFalloff.hlsl.</summary>
    public static class SpatialSourceBinding
    {
        private static readonly int SourceCenter = UnityEngine.Shader.PropertyToID("_SourceCenter");
        private static readonly int InnerRadius = UnityEngine.Shader.PropertyToID("_InnerRadius");
        private static readonly int OuterRadius = UnityEngine.Shader.PropertyToID("_OuterRadius");
        private static readonly int SourceWeight = UnityEngine.Shader.PropertyToID("_SourceWeight");
        private static readonly int FalloffMode = UnityEngine.Shader.PropertyToID("_FalloffMode");
        private static readonly int SourceEnabled = UnityEngine.Shader.PropertyToID("_SourceEnabled");

        /// <summary>Binds a source whose localCenter is already in geometry local space.</summary>
        public static void Bind(
            CommandBuffer command,
            ComputeShader shader,
            in SpatialSourceParameters source)
        {
            bool enabled = source.enabled && source.outerRadius > 0f && source.weight != 0f;
            command.SetComputeIntParam(shader, SourceEnabled, enabled ? 1 : 0);
            command.SetComputeVectorParam(shader, SourceCenter, source.localCenter);
            command.SetComputeFloatParam(shader, InnerRadius, Mathf.Max(0f, source.innerRadius));
            command.SetComputeFloatParam(
                shader, OuterRadius, Mathf.Max(source.outerRadius, source.innerRadius));
            command.SetComputeFloatParam(shader, SourceWeight, source.weight);
            command.SetComputeIntParam(shader, FalloffMode, (int)source.falloff);
        }

        public static void BindUniform(CommandBuffer command, ComputeShader shader)
        {
            command.SetComputeIntParam(shader, SourceEnabled, 0);
            command.SetComputeFloatParam(shader, SourceWeight, 1f);
        }
    }

    /// <summary>Shader property IDs shared by the path pipeline and its deformers.</summary>
    public static class PathShaderIds
    {
        public static readonly int PathHeaders = Shader.PropertyToID("_PathHeaders");
        public static readonly int PathIds = Shader.PropertyToID("_PathIds");
        public static readonly int RestPathPositions = Shader.PropertyToID("_RestPathPositions");
        public static readonly int RestPathDistances = Shader.PropertyToID("_RestPathDistances");
        public static readonly int RestPathTangents = Shader.PropertyToID("_RestPathTangents");
        public static readonly int RestPathNormals = Shader.PropertyToID("_RestPathNormals");
        public static readonly int RestPathBinormals = Shader.PropertyToID("_RestPathBinormals");
        public static readonly int PathResponses = Shader.PropertyToID("_PathResponses");
        public static readonly int PathContributions = Shader.PropertyToID("_PathContributions");
        public static readonly int PathTwists = Shader.PropertyToID("_PathTwists");
        public static readonly int PathForces = Shader.PropertyToID("_PathForces");
        public static readonly int LivePathPositions = Shader.PropertyToID("_LivePathPositions");
        public static readonly int LivePathTangents = Shader.PropertyToID("_LivePathTangents");
        public static readonly int LivePathNormals = Shader.PropertyToID("_LivePathNormals");
        public static readonly int LivePathBinormals = Shader.PropertyToID("_LivePathBinormals");
        public static readonly int LivePathOffsets = Shader.PropertyToID("_LivePathOffsets");
        public static readonly int LivePathVelocities = Shader.PropertyToID("_LivePathVelocities");
        public static readonly int PathIdentity = Shader.PropertyToID("_PathIdentity");
        public static readonly int PathSampleCount = Shader.PropertyToID("_PathSampleCount");
        public static readonly int PathCount = Shader.PropertyToID("_PathCount");
        public static readonly int Time = Shader.PropertyToID("_DeformTime");
        public static readonly int DeltaTime = Shader.PropertyToID("_DeformDeltaTime");
        public static readonly int Epsilon = Shader.PropertyToID("_Epsilon");

        public static readonly int VertexCount = Shader.PropertyToID("_VertexCount");
        public static readonly int BasePositions = Shader.PropertyToID("_BasePositions");
        public static readonly int BaseNormals = Shader.PropertyToID("_BaseNormals");
        public static readonly int BaseTangents = Shader.PropertyToID("_BaseTangents");
        public static readonly int VertexOffsets = Shader.PropertyToID("_VertexOffsets");
    }

    /// <summary>
    /// What a path deformer sees: the path set, its contribution buffers and the clock.
    /// Deformers dispatch one thread per sample and bind inputs with <see cref="BindInputs"/>.
    /// </summary>
    public readonly struct PathDeformerContext
    {
        public PathDeformerContext(
            PathSetResource paths,
            PathDeformationBuffers buffers,
            float deltaTime,
            float time)
        {
            Paths = paths;
            Buffers = buffers;
            DeltaTime = deltaTime;
            Time = time;
            SampleThreadGroups = (paths.SampleCount + 63) / 64;
        }

        public PathSetResource Paths { get; }
        public PathDeformationBuffers Buffers { get; }
        public float DeltaTime { get; }
        public float Time { get; }
        public int SampleThreadGroups { get; }

        /// <summary>
        /// Binds the PathSet.hlsl inputs and outputs for a deformer kernel. The rest
        /// buffers a kernel sees are the pose while a clip plays, so a deformer adds to
        /// the animated shape without knowing about it.
        /// </summary>
        public void BindInputs(CommandBuffer command, ComputeShader shader, int kernel)
        {
            command.SetComputeIntParam(shader, PathShaderIds.PathSampleCount, Paths.SampleCount);
            command.SetComputeIntParam(shader, PathShaderIds.PathCount, Paths.PathCount);
            command.SetComputeFloatParam(shader, PathShaderIds.Time, Time);
            command.SetComputeFloatParam(shader, PathShaderIds.DeltaTime, DeltaTime);
            command.SetComputeFloatParam(shader, PathShaderIds.Epsilon, 1e-6f);
            command.SetComputeBufferParam(shader, kernel, PathShaderIds.PathHeaders, Paths.Headers);
            command.SetComputeBufferParam(shader, kernel, PathShaderIds.PathIds, Paths.PathIds);
            command.SetComputeBufferParam(shader, kernel, PathShaderIds.RestPathPositions, Paths.ReferencePositions);
            command.SetComputeBufferParam(shader, kernel, PathShaderIds.RestPathDistances, Paths.RestDistances);
            command.SetComputeBufferParam(shader, kernel, PathShaderIds.RestPathTangents, Paths.ReferenceTangents);
            command.SetComputeBufferParam(shader, kernel, PathShaderIds.RestPathNormals, Paths.ReferenceNormals);
            command.SetComputeBufferParam(shader, kernel, PathShaderIds.RestPathBinormals, Paths.ReferenceBinormals);
            command.SetComputeBufferParam(shader, kernel, PathShaderIds.PathContributions, Buffers.PathContributions);
            command.SetComputeBufferParam(shader, kernel, PathShaderIds.PathTwists, Buffers.PathTwists);
            command.SetComputeBufferParam(shader, kernel, PathShaderIds.PathForces, Buffers.PathForces);
            command.SetComputeBufferParam(shader, kernel, PathShaderIds.LivePathPositions, Paths.LivePositions);
            command.SetComputeBufferParam(shader, kernel, PathShaderIds.LivePathOffsets, Paths.LiveOffsets);
        }

        public void Dispatch(CommandBuffer command, ComputeShader shader, int kernel) =>
            command.DispatchCompute(shader, kernel, SampleThreadGroups, 1, 1);
    }

    /// <summary>
    /// What a vertex deformer sees: the base pose and the vertex offset buffer. On
    /// path-bound geometry the base is the path-skinned pose; on the surface stage it is
    /// the rest surface (plus any shape offsets), and <see cref="Paths"/> and
    /// <see cref="Buffers"/> are null.
    /// </summary>
    public readonly struct VertexDeformerContext
    {
        public VertexDeformerContext(
            GeometryResource geometry,
            PathSetResource paths,
            PathDeformationBuffers buffers,
            float deltaTime,
            float time)
            : this(geometry, buffers.BasePositions, buffers.BaseNormals, buffers.BaseTangents,
                buffers.VertexOffsets, deltaTime, time)
        {
            Paths = paths;
            Buffers = buffers;
        }

        /// <summary>A context on explicit buffers, for a stage without paths.</summary>
        public VertexDeformerContext(
            GeometryResource geometry,
            GraphicsBuffer basePositions,
            GraphicsBuffer baseNormals,
            GraphicsBuffer baseTangents,
            GraphicsBuffer vertexOffsets,
            float deltaTime,
            float time)
        {
            Geometry = geometry;
            Paths = null;
            Buffers = null;
            BasePositions = basePositions;
            BaseNormals = baseNormals;
            BaseTangents = baseTangents;
            VertexOffsets = vertexOffsets;
            DeltaTime = deltaTime;
            Time = time;
            VertexThreadGroups = (geometry.Layout.VertexCount + 63) / 64;
        }

        public GeometryResource Geometry { get; }
        /// <summary>The path set, or null on the surface stage.</summary>
        public PathSetResource Paths { get; }
        /// <summary>The path pipeline's buffers, or null on the surface stage.</summary>
        public PathDeformationBuffers Buffers { get; }
        public GraphicsBuffer BasePositions { get; }
        public GraphicsBuffer BaseNormals { get; }
        public GraphicsBuffer BaseTangents { get; }
        public GraphicsBuffer VertexOffsets { get; }
        public float DeltaTime { get; }
        public float Time { get; }
        public int VertexThreadGroups { get; }

        /// <summary>Binds the VertexDeformer.hlsl inputs and outputs for a deformer kernel.</summary>
        public void BindInputs(CommandBuffer command, ComputeShader shader, int kernel)
        {
            command.SetComputeIntParam(shader, PathShaderIds.VertexCount, Geometry.Layout.VertexCount);
            command.SetComputeFloatParam(shader, PathShaderIds.Time, Time);
            command.SetComputeFloatParam(shader, PathShaderIds.DeltaTime, DeltaTime);
            command.SetComputeFloatParam(shader, PathShaderIds.Epsilon, 1e-6f);
            command.SetComputeBufferParam(shader, kernel, PathShaderIds.BasePositions, BasePositions);
            command.SetComputeBufferParam(shader, kernel, PathShaderIds.BaseNormals, BaseNormals);
            command.SetComputeBufferParam(shader, kernel, PathShaderIds.BaseTangents, BaseTangents);
            command.SetComputeBufferParam(shader, kernel, PathShaderIds.VertexOffsets, VertexOffsets);
        }

        public void Dispatch(CommandBuffer command, ComputeShader shader, int kernel) =>
            command.DispatchCompute(shader, kernel, VertexThreadGroups, 1, 1);
    }

    /// <summary>
    /// Adds a bounded contribution to path samples before hierarchy resolution and frame
    /// reconstruction. Works on any path set: single tubes, cables and branch graphs.
    /// </summary>
    public interface IPathDeformer
    {
        bool Enabled { get; }
        /// <summary>True when the deformer writes forces for the dynamic path integrator.</summary>
        bool IsDynamic { get; }
        void Record(CommandBuffer command, in PathDeformerContext context);
    }

    /// <summary>Adds a bounded offset to vertices after path skinning.</summary>
    public interface IVertexDeformer
    {
        bool Enabled { get; }
        void Record(CommandBuffer command, in VertexDeformerContext context);
    }

    /// <summary>A component that runs a path pipeline and accepts deformer registrations.</summary>
    public interface IPathDeformerHost
    {
        Transform transform { get; }
        void RegisterPathDeformer(IPathDeformer deformer);
        void UnregisterPathDeformer(IPathDeformer deformer);
        void RegisterVertexDeformer(IVertexDeformer deformer);
        void UnregisterVertexDeformer(IVertexDeformer deformer);
        void ResetPathDeformation();
        /// <summary>Re-registers deformer components found on the host's GameObject.</summary>
        void RefreshDeformers();
    }
}
