using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo
{
    /// <summary>Bounds for direct and dynamic path state.</summary>
    [Serializable]
    public struct PathDeformationSettings
    {
        [Min(0f)] public float maximumDisplacement;
        [Min(0f)] public float restoring;
        [Min(0f)] public float damping;
        [Min(0f)] public float maximumVelocity;
        [Min(0f)] public float maximumForce;
        [Min(0.001f)] public float maximumDeltaTime;

        public static PathDeformationSettings Default => new()
        {
            maximumDisplacement = 2f,
            restoring = 24f,
            damping = 6f,
            maximumVelocity = 12f,
            maximumForce = 100f,
            maximumDeltaTime = 1f / 30f
        };

        public static PathDeformationSettings Validate(PathDeformationSettings value)
        {
            PathDeformationSettings defaults = Default;
            if (value.maximumDeltaTime <= 0f)
                return defaults;
            value.maximumDisplacement = Mathf.Max(0f, value.maximumDisplacement);
            value.restoring = Mathf.Max(0f, value.restoring);
            value.damping = Mathf.Max(0f, value.damping);
            value.maximumVelocity = Mathf.Max(0f, value.maximumVelocity);
            value.maximumForce = Mathf.Max(0f, value.maximumForce);
            return value;
        }
    }

    /// <summary>
    /// Deforms a path set and skins geometry to it. The same pipeline runs single
    /// tubes and branch graphs: paths resolve root first, one dispatch per depth,
    /// so attached paths follow their parent's live attachment frame.
    /// </summary>
    public sealed class PathDeformationPipeline : IDisposable
    {
        private static readonly int PathResponsesId = Shader.PropertyToID("_PathResponses");
        private static readonly int PathRangeStartId = Shader.PropertyToID("_PathRangeStart");
        private static readonly int PathRangeCountId = Shader.PropertyToID("_PathRangeCount");
        private static readonly int PathDynamicId = Shader.PropertyToID("_PathDynamic");
        private static readonly int MaximumDisplacementId = Shader.PropertyToID("_PathMaximumDisplacement");
        private static readonly int RestoringId = Shader.PropertyToID("_PathRestoring");
        private static readonly int DampingId = Shader.PropertyToID("_PathDamping");
        private static readonly int MaximumVelocityId = Shader.PropertyToID("_PathMaximumVelocity");
        private static readonly int MaximumForceId = Shader.PropertyToID("_PathMaximumForce");
        private static readonly int SkinIndicesId = Shader.PropertyToID("_SkinIndices");
        private static readonly int SkinWeightsId = Shader.PropertyToID("_SkinWeights");
        private static readonly int SkinOffsetsId = Shader.PropertyToID("_SkinOffsets");
        private static readonly int SkinNormalsId = Shader.PropertyToID("_SkinNormals");
        private static readonly int FinalPositionsId = Shader.PropertyToID("_FinalPositions");
        private static readonly int FinalNormalsId = Shader.PropertyToID("_FinalNormals");
        private static readonly int IndicesId = Shader.PropertyToID("_Indices");
        private static readonly int VertexFaceOffsetsId = Shader.PropertyToID("_VertexFaceOffsets");
        private static readonly int VertexFacesId = Shader.PropertyToID("_VertexFaces");
        private static readonly int DynamicVerticesId = Shader.PropertyToID("_DynamicVertices");
        private static readonly int StaticVerticesId = Shader.PropertyToID("_StaticVertices");

        private readonly GeometryResource _geometry;
        private readonly PathSetResource _paths;
        private readonly SkinBindingResource _skin;
        private readonly ComputeShader _shader;
        private readonly GeometryCommandScheduler _scheduler;
        private static readonly ComputeKernelReference ClearPath = new("ProcGeo/PathClear", "ClearPath");
        private readonly int _resolveKernel;
        private readonly int _skinKernel;
        private readonly int _clearVertexKernel;
        private readonly int _composeKernel;
        private readonly int _finalNormalsKernel;
        private readonly int _publishKernel;
        private PathDeformationSettings _settings;
        private bool _disposed;

        public PathDeformationPipeline(
            GeometryResource geometry,
            PathGeometryData pathData,
            ComputeShader shader = null)
            : this(geometry, PathSkinningData.FromTube(pathData ??
                throw new ArgumentNullException(nameof(pathData))),
                PathDeformationSettings.Default, shader)
        {
        }

        public PathDeformationPipeline(
            GeometryResource geometry,
            PathSkinningData data,
            PathDeformationSettings settings,
            ComputeShader shader = null)
        {
            _geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (data.Skin.VertexCount != geometry.Layout.VertexCount)
                throw new ArgumentException("The skin binding does not match the geometry.", nameof(data));
            data.Skin.ValidateAgainst(data.Paths);
            _settings = PathDeformationSettings.Validate(settings);
            string name = geometry.Layout.Name;
            _paths = new PathSetResource($"{name}.Paths", data.Paths);
            _skin = new SkinBindingResource(name, data.Skin);
            Buffers = new PathDeformationBuffers(geometry.Layout, _paths.SampleCount, name, this);
            _shader = shader != null
                ? shader
                : Resources.Load<ComputeShader>("ProcGeo/PathPipeline")
                    ?? throw new InvalidOperationException("ProcGeo/PathPipeline.compute was not found.");
            _resolveKernel = _shader.FindKernel("ResolvePaths");
            _skinKernel = _shader.FindKernel("SkinGeometry");
            _clearVertexKernel = _shader.FindKernel("ClearVertexOffsets");
            _composeKernel = _shader.FindKernel("ComposeVertexPositions");
            _finalNormalsKernel = _shader.FindKernel("RecomputeFinalNormals");
            _publishKernel = _shader.FindKernel("PublishGeometry");
            _scheduler = new GeometryCommandScheduler($"{name}.PathDeformation");
            Reset();
        }

        public PathSetResource Paths => _paths;
        public SkinBindingResource Skin => _skin;
        public PathDeformationBuffers Buffers { get; }
        public GeometryResource Geometry => _geometry;
        public PathDeformationSettings Settings
        {
            get => _settings;
            set => _settings = PathDeformationSettings.Validate(value);
        }

        /// <summary>Fixed per-update dispatch count excluding deformers.</summary>
        public int CoreDispatchCount => 6 + _paths.Data.DepthRanges.Length;

        public void Reset() => Execute(
            Array.Empty<IPathDeformer>(), Array.Empty<IVertexDeformer>(), 0f, 0f);

        /// <summary>Records one update into the pipeline's own command buffer and executes it.</summary>
        public void Execute(
            IReadOnlyList<IPathDeformer> pathDeformers,
            IReadOnlyList<IVertexDeformer> vertexDeformers,
            float deltaTime,
            float time)
        {
            ThrowIfDisposed();
            Record(_scheduler.BeginRecording(), pathDeformers, vertexDeformers, deltaTime, time);
            _scheduler.ExecuteOnce();
        }

        /// <summary>Phase 5 name for <see cref="Execute"/>.</summary>
        public void Record(
            IReadOnlyList<IPathDeformer> pathDeformers,
            IReadOnlyList<IVertexDeformer> vertexDeformers,
            float deltaTime,
            float time) =>
            Execute(pathDeformers, vertexDeformers, deltaTime, time);

        /// <summary>Records one update into an external command buffer. Allocation free.</summary>
        public void Record(
            CommandBuffer command,
            IReadOnlyList<IPathDeformer> pathDeformers,
            IReadOnlyList<IVertexDeformer> vertexDeformers,
            float deltaTime,
            float time)
        {
            ThrowIfDisposed();
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (pathDeformers == null) throw new ArgumentNullException(nameof(pathDeformers));
            if (vertexDeformers == null) throw new ArgumentNullException(nameof(vertexDeformers));

            bool dynamic = false;
            for (int i = 0; i < pathDeformers.Count; i++)
            {
                IPathDeformer deformer = pathDeformers[i];
                dynamic |= deformer != null && deformer.Enabled && deformer.IsDynamic;
            }
            float clampedDelta = Mathf.Clamp(deltaTime, 0f, _settings.maximumDeltaTime);

            BindPipelineBuffers(command);
            command.BeginSample("ProcGeo.Paths.Deformers");
            PathDeformerContext pathContext = new(_paths, Buffers, clampedDelta, time);
            pathContext.BindInputs(command, ClearPath.Shader, ClearPath.Kernel);
            pathContext.Dispatch(command, ClearPath.Shader, ClearPath.Kernel);
            for (int i = 0; i < pathDeformers.Count; i++)
            {
                IPathDeformer deformer = pathDeformers[i];
                if (deformer != null && deformer.Enabled)
                    deformer.Record(command, pathContext);
            }
            command.EndSample("ProcGeo.Paths.Deformers");

            command.BeginSample("ProcGeo.Paths.Resolve");
            pathContext.BindInputs(command, _shader, _resolveKernel);
            command.SetComputeIntParam(_shader, PathDynamicId, dynamic ? 1 : 0);
            command.SetComputeFloatParam(_shader, MaximumDisplacementId, _settings.maximumDisplacement);
            command.SetComputeFloatParam(_shader, RestoringId, _settings.restoring);
            command.SetComputeFloatParam(_shader, DampingId, _settings.damping);
            command.SetComputeFloatParam(_shader, MaximumVelocityId, _settings.maximumVelocity);
            command.SetComputeFloatParam(_shader, MaximumForceId, _settings.maximumForce);
            PathRange[] ranges = _paths.Data.DepthRanges;
            for (int depth = 0; depth < ranges.Length; depth++)
            {
                PathRange range = ranges[depth];
                if (range.Count == 0)
                    continue;
                command.SetComputeIntParam(_shader, PathRangeStartId, range.Start);
                command.SetComputeIntParam(_shader, PathRangeCountId, range.Count);
                command.DispatchCompute(_shader, _resolveKernel, (range.Count + 63) / 64, 1, 1);
            }
            command.EndSample("ProcGeo.Paths.Resolve");

            command.BeginSample("ProcGeo.Paths.Skin");
            int vertexGroups = (_geometry.Layout.VertexCount + 63) / 64;
            command.SetComputeIntParam(_shader, PathShaderIds.VertexCount, _geometry.Layout.VertexCount);
            command.DispatchCompute(_shader, _skinKernel, vertexGroups, 1, 1);
            command.DispatchCompute(_shader, _clearVertexKernel, vertexGroups, 1, 1);
            command.EndSample("ProcGeo.Paths.Skin");

            command.BeginSample("ProcGeo.Paths.VertexDeformers");
            VertexDeformerContext vertexContext = new(
                _geometry, _paths, Buffers, clampedDelta, time);
            for (int i = 0; i < vertexDeformers.Count; i++)
            {
                IVertexDeformer deformer = vertexDeformers[i];
                if (deformer != null && deformer.Enabled)
                    deformer.Record(command, vertexContext);
            }
            command.EndSample("ProcGeo.Paths.VertexDeformers");

            command.BeginSample("ProcGeo.Paths.Publish");
            command.SetComputeIntParam(_shader, PathShaderIds.VertexCount, _geometry.Layout.VertexCount);
            command.SetComputeFloatParam(_shader, PathShaderIds.Epsilon, 1e-6f);
            command.DispatchCompute(_shader, _composeKernel, vertexGroups, 1, 1);
            command.DispatchCompute(_shader, _finalNormalsKernel, vertexGroups, 1, 1);
            command.DispatchCompute(_shader, _publishKernel, vertexGroups, 1, 1);
            command.EndSample("ProcGeo.Paths.Publish");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _scheduler.Dispose();
            Buffers.Dispose();
            _skin.Dispose();
            _paths.Dispose();
        }

        // Several pipelines share one ComputeShader object, so every binding is
        // recorded into the command buffer on each update rather than set once.
        private void BindPipelineBuffers(CommandBuffer command)
        {
            int resolve = _resolveKernel;
            Set(command, resolve, PathResponsesId, _paths.Responses);
            Set(command, resolve, PathShaderIds.LivePathPositions, _paths.LivePositions);
            Set(command, resolve, PathShaderIds.LivePathTangents, _paths.LiveTangents);
            Set(command, resolve, PathShaderIds.LivePathNormals, _paths.LiveNormals);
            Set(command, resolve, PathShaderIds.LivePathBinormals, _paths.LiveBinormals);
            Set(command, resolve, PathShaderIds.LivePathOffsets, _paths.LiveOffsets);
            Set(command, resolve, PathShaderIds.LivePathVelocities, _paths.LiveVelocities);
            Set(command, resolve, PathShaderIds.PathIdentity, _paths.PathIdentity);

            int skin = _skinKernel;
            Set(command, skin, SkinIndicesId, _skin.Indices);
            Set(command, skin, SkinWeightsId, _skin.Weights);
            Set(command, skin, SkinOffsetsId, _skin.Offsets);
            Set(command, skin, SkinNormalsId, _skin.Normals);
            Set(command, skin, PathShaderIds.LivePathPositions, _paths.LivePositions);
            Set(command, skin, PathShaderIds.LivePathTangents, _paths.LiveTangents);
            Set(command, skin, PathShaderIds.LivePathNormals, _paths.LiveNormals);
            Set(command, skin, PathShaderIds.BasePositions, Buffers.BasePositions);
            Set(command, skin, PathShaderIds.BaseNormals, Buffers.BaseNormals);
            Set(command, skin, PathShaderIds.BaseTangents, Buffers.BaseTangents);

            Set(command, _clearVertexKernel, PathShaderIds.VertexOffsets, Buffers.VertexOffsets);

            int compose = _composeKernel;
            Set(command, compose, PathShaderIds.BasePositions, Buffers.BasePositions);
            Set(command, compose, PathShaderIds.VertexOffsets, Buffers.VertexOffsets);
            Set(command, compose, FinalPositionsId, Buffers.FinalPositions);

            int normals = _finalNormalsKernel;
            Set(command, normals, FinalPositionsId, Buffers.FinalPositions);
            Set(command, normals, FinalNormalsId, Buffers.FinalNormals);
            Set(command, normals, PathShaderIds.BaseNormals, Buffers.BaseNormals);
            Set(command, normals, IndicesId, _geometry.Indices);
            Set(command, normals, VertexFaceOffsetsId, _geometry.Topology.VertexFaceOffsets);
            Set(command, normals, VertexFacesId, _geometry.Topology.VertexFaces);

            int publish = _publishKernel;
            Set(command, publish, FinalPositionsId, Buffers.FinalPositions);
            Set(command, publish, FinalNormalsId, Buffers.FinalNormals);
            Set(command, publish, PathShaderIds.BaseTangents, Buffers.BaseTangents);
            Set(command, publish, DynamicVerticesId, _geometry.Live.DynamicVertices);
            Set(command, publish, StaticVerticesId, _geometry.StaticVertices);
        }

        private void Set(CommandBuffer command, int kernel, int id, GraphicsBuffer buffer) =>
            command.SetComputeBufferParam(_shader, kernel, id, buffer);

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(PathDeformationPipeline));
        }
    }

    /// <summary>Per-update path contributions and per-vertex skinning stages.</summary>
    public sealed class PathDeformationBuffers : IDisposable
    {
        private GraphicsBuffer _pathContributions;
        private GraphicsBuffer _pathTwists;
        private GraphicsBuffer _pathForces;
        private GraphicsBuffer _basePositions;
        private GraphicsBuffer _baseNormals;
        private GraphicsBuffer _baseTangents;
        private GraphicsBuffer _vertexOffsets;
        private GraphicsBuffer _finalPositions;
        private GraphicsBuffer _finalNormals;
        private bool _disposed;

        internal PathDeformationBuffers(
            GeometryLayout layout,
            int pathSampleCount,
            string name,
            object owner)
        {
            _pathContributions = GpuBuffers.Structured<Vector3>(
                pathSampleCount, $"{name}.PathContributions", owner);
            _pathTwists = GpuBuffers.Structured<float>(
                pathSampleCount, $"{name}.PathTwists", owner);
            _pathForces = GpuBuffers.Structured<Vector3>(
                pathSampleCount, $"{name}.PathForces", owner);
            _basePositions = GpuBuffers.Structured<Vector3>(
                layout.VertexCount, $"{name}.BasePositions", owner);
            _baseNormals = GpuBuffers.Structured<Vector3>(
                layout.VertexCount, $"{name}.BaseNormals", owner);
            _baseTangents = GpuBuffers.Structured<Vector3>(
                layout.VertexCount, $"{name}.BaseTangents", owner);
            _vertexOffsets = GpuBuffers.Structured<Vector3>(
                layout.VertexCount, $"{name}.VertexOffsets", owner);
            _finalPositions = GpuBuffers.Structured<Vector3>(
                layout.VertexCount, $"{name}.FinalPositions", owner);
            _finalNormals = GpuBuffers.Structured<Vector3>(
                layout.VertexCount, $"{name}.FinalNormals", owner);
        }

        public GraphicsBuffer PathContributions => _pathContributions;
        public GraphicsBuffer PathTwists => _pathTwists;
        public GraphicsBuffer PathForces => _pathForces;
        public GraphicsBuffer BasePositions => _basePositions;
        public GraphicsBuffer BaseNormals => _baseNormals;
        public GraphicsBuffer BaseTangents => _baseTangents;
        public GraphicsBuffer VertexOffsets => _vertexOffsets;
        public GraphicsBuffer FinalPositions => _finalPositions;
        public GraphicsBuffer FinalNormals => _finalNormals;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            GpuBufferRegistry.Release(ref _pathContributions);
            GpuBufferRegistry.Release(ref _pathTwists);
            GpuBufferRegistry.Release(ref _pathForces);
            GpuBufferRegistry.Release(ref _basePositions);
            GpuBufferRegistry.Release(ref _baseNormals);
            GpuBufferRegistry.Release(ref _baseTangents);
            GpuBufferRegistry.Release(ref _vertexOffsets);
            GpuBufferRegistry.Release(ref _finalPositions);
            GpuBufferRegistry.Release(ref _finalNormals);
        }
    }
}
