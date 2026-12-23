using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>Limits of the surface stage, and how it finishes the surface.</summary>
    [Serializable]
    public struct SurfaceDeformationSettings
    {
        [Min(0f), Tooltip("Longest distance a vertex deformer may move a vertex from rest. Also the margin " +
                          "round the rest bounds.")]
        public float maximumDisplacement;
        [Min(0.001f)] public float maximumDeltaTime;
        [Tooltip("Recomputed: from the faces around each vertex, after the deformers; follows their change of " +
                 "shape. Skinned: the model's own normals, unchanged; cheaper, and blind to the deformers.")]
        public PathNormalMode normals;

        public static SurfaceDeformationSettings Default => new()
        {
            maximumDisplacement = 1f,
            maximumDeltaTime = 1f / 30f,
            normals = PathNormalMode.Recomputed
        };

        public static SurfaceDeformationSettings Validate(SurfaceDeformationSettings value)
        {
            if (value.maximumDeltaTime <= 0f)
                return Default;
            value.maximumDisplacement = Mathf.Max(0f, value.maximumDisplacement);
            return value;
        }
    }

    /// <summary>
    /// Runs vertex deformers on geometry that has neither paths nor regions (model
    /// importer phase 2, §1.1): a fourth way to move geometry beside paths, regions and
    /// the simulation. Each update starts from the rest surface, the deformers add their
    /// offsets, and the surface is published with its normals recomputed or kept. Nothing
    /// is carried from one frame to the next, so a scrubbed timeline shows what a played
    /// one does. The deformers are the path pipeline's (<see cref="IVertexDeformer"/>),
    /// unchanged: their context has no paths.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class SurfaceDeformationPipeline : IDisposable
    {
        private const string ShaderPath = "ProcGeo/SurfacePipeline";
        private static readonly ComputeKernelReference Prepare = new(ShaderPath, "PrepareSurface");
        private static readonly ComputeKernelReference Compose = new(ShaderPath, "ComposeSurface");
        private static readonly ComputeKernelReference PublishRecomputed = new(ShaderPath, "PublishSurfaceRecomputed");
        private static readonly ComputeKernelReference PublishKept = new(ShaderPath, "PublishSurfaceRest");
        private static readonly ComputeKernelReference PublishRest = new(ShaderPath, "PublishRest");

        private static readonly int RestPositionsId = Shader.PropertyToID("_RestPositions");
        private static readonly int RestNormalsId = Shader.PropertyToID("_RestNormals");
        private static readonly int RestTangentsId = Shader.PropertyToID("_RestTangents");
        private static readonly int FinalPositionsId = Shader.PropertyToID("_FinalPositions");
        private static readonly int IndicesId = Shader.PropertyToID("_Indices");
        private static readonly int VertexFaceOffsetsId = Shader.PropertyToID("_VertexFaceOffsets");
        private static readonly int VertexFacesId = Shader.PropertyToID("_VertexFaces");
        private static readonly int DynamicVerticesId = Shader.PropertyToID("_DynamicVertices");
        private static readonly int StaticVerticesId = Shader.PropertyToID("_StaticVertices");
        private static readonly int MaximumDisplacementId = Shader.PropertyToID("_SurfaceMaximumDisplacement");
        private static readonly int ShapeOffsetsId = Shader.PropertyToID("_ShapeOffsets");
        private static readonly int ShapeActiveId = Shader.PropertyToID("_ShapeActive");

        private readonly GeometryResource _geometry;
        private readonly GeometryCommandScheduler _scheduler;
        private GraphicsBuffer _basePositions;
        private GraphicsBuffer _baseNormals;
        private GraphicsBuffer _baseTangents;
        private GraphicsBuffer _vertexOffsets;
        private GraphicsBuffer _finalPositions;
        private GraphicsBuffer _noShapes;
        private SurfaceDeformationSettings _settings;
        private int _dispatches;
        private bool _disposed;

        public SurfaceDeformationPipeline(GeometryResource geometry, SurfaceDeformationSettings settings)
            : this(geometry, settings, null)
        {
        }

        /// <param name="shapes">Shapes added to the rest surface before the deformers, or null (model importer phase 2, M13).</param>
        public SurfaceDeformationPipeline(
            GeometryResource geometry, SurfaceDeformationSettings settings, ShapeSetData shapes)
        {
            _geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));
            AttributeSet attributes = geometry.Attributes;
            RequireVertex(attributes, AttributeIds.RestPosition, AttributeFormat.Float3);
            RequireVertex(attributes, AttributeIds.RestNormal, AttributeFormat.Float3);
            RequireVertex(attributes, AttributeIds.RestTangent, AttributeFormat.Float4);
            _settings = SurfaceDeformationSettings.Validate(settings);
            string name = geometry.Layout.Name;
            int count = geometry.Layout.VertexCount;
            if (shapes != null && shapes.Count > 0 && shapes.VertexCount != count)
                throw new ArgumentException(
                    $"The shapes have {shapes.VertexCount} vertices; the geometry has {count}.", nameof(shapes));
            _basePositions = GpuBuffers.Structured<Vector3>(count, $"{name}.SurfaceBasePositions", this);
            _baseNormals = GpuBuffers.Structured<Vector3>(count, $"{name}.SurfaceBaseNormals", this);
            _baseTangents = GpuBuffers.Structured<Vector3>(count, $"{name}.SurfaceBaseTangents", this);
            _vertexOffsets = GpuBuffers.Structured<Vector3>(count, $"{name}.SurfaceVertexOffsets", this);
            _finalPositions = GpuBuffers.Structured<Vector3>(count, $"{name}.SurfaceFinalPositions", this);
            _noShapes = GpuBuffers.Structured<Vector3>(1, $"{name}.SurfaceNoShapes", this);
            if (shapes != null && shapes.Count > 0)
                Shapes = new ShapeStage(shapes, null, name);
            _scheduler = new GeometryCommandScheduler($"{name}.SurfaceDeformation");
            Reset();
        }

        public SurfaceDeformationPipeline(GeometryResource geometry)
            : this(geometry, SurfaceDeformationSettings.Default)
        {
        }

        public GeometryResource Geometry => _geometry;
        /// <summary>The shape pass, or null when the geometry has no shapes.</summary>
        public ShapeStage Shapes { get; }
        public SurfaceDeformationSettings Settings
        {
            get => _settings;
            set => _settings = SurfaceDeformationSettings.Validate(value);
        }

        /// <summary>The base the deformers read: the rest positions, after the last update with a deformer.</summary>
        public GraphicsBuffer BasePositions => _basePositions;
        /// <summary>The deformers' summed offsets of the last update with a deformer, before the clamp.</summary>
        public GraphicsBuffer VertexOffsets => _vertexOffsets;

        /// <summary>
        /// Dispatches of the last update, excluding the deformers' and the shapes' own: 1 with
        /// neither deformer nor shape, 3 with recomputed normals and 2 with kept ones.
        /// </summary>
        public int CoreDispatchCount => _dispatches;

        /// <summary>How far a vertex can be from rest: the margin a host adds round the rest bounds.</summary>
        public float MaximumReach => _settings.maximumDisplacement;

        /// <summary>Publishes the rest surface: no deformer, and no shape.</summary>
        public void Reset()
        {
            Shapes?.ClearLayers();
            Execute(Array.Empty<IVertexDeformer>(), 0f, 0f);
        }

        /// <summary>Records one update into the pipeline's own command buffer and executes it.</summary>
        public void Execute(IReadOnlyList<IVertexDeformer> deformers, float deltaTime, float time)
        {
            ThrowIfDisposed();
            Record(_scheduler.BeginRecording(), deformers, deltaTime, time);
            _scheduler.ExecuteOnce();
        }

        /// <summary>Records one update into an external command buffer. Allocation free.</summary>
        public void Record(
            CommandBuffer command, IReadOnlyList<IVertexDeformer> deformers, float deltaTime, float time)
        {
            ThrowIfDisposed();
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (deformers == null) throw new ArgumentNullException(nameof(deformers));

            bool deforming = false;
            for (int i = 0; i < deformers.Count; i++)
            {
                IVertexDeformer deformer = deformers[i];
                deforming |= deformer != null && deformer.Enabled;
            }
            int vertexCount = _geometry.Layout.VertexCount;
            int groups = GeometryCompute.Groups(vertexCount);
            bool shaped = Shapes != null && Shapes.Record(command, _geometry);

            if (!deforming && !shaped)
            {
                command.BeginSample("ProcGeo.Surface.Publish");
                ComputeShader rest = PublishRest.Shader;
                BindCommon(command, rest, PublishRest.Kernel);
                command.DispatchCompute(rest, PublishRest.Kernel, groups, 1, 1);
                command.EndSample("ProcGeo.Surface.Publish");
                _dispatches = 1;
                return;
            }

            float clampedDelta = Mathf.Clamp(deltaTime, 0f, _settings.maximumDeltaTime);
            command.BeginSample("ProcGeo.Surface.Deformers");
            ComputeShader prepare = Prepare.Shader;
            BindCommon(command, prepare, Prepare.Kernel);
            BindBase(command, prepare, Prepare.Kernel);
            command.SetComputeBufferParam(prepare, Prepare.Kernel, ShapeOffsetsId, shaped ? Shapes.Offsets : _noShapes);
            command.SetComputeIntParam(prepare, ShapeActiveId, shaped ? 1 : 0);
            command.DispatchCompute(prepare, Prepare.Kernel, groups, 1, 1);
            VertexDeformerContext context = new(
                _geometry, _basePositions, _baseNormals, _baseTangents, _vertexOffsets, clampedDelta, time);
            for (int i = 0; i < deformers.Count; i++)
            {
                IVertexDeformer deformer = deformers[i];
                if (deformer != null && deformer.Enabled)
                    deformer.Record(command, context);
            }
            command.EndSample("ProcGeo.Surface.Deformers");

            command.BeginSample("ProcGeo.Surface.Publish");
            if (_settings.normals == PathNormalMode.Recomputed)
            {
                ComputeShader compose = Compose.Shader;
                BindCommon(command, compose, Compose.Kernel);
                BindBase(command, compose, Compose.Kernel);
                command.DispatchCompute(compose, Compose.Kernel, groups, 1, 1);
                ComputeShader publish = PublishRecomputed.Shader;
                int kernel = PublishRecomputed.Kernel;
                BindCommon(command, publish, kernel);
                BindBase(command, publish, kernel);
                command.SetComputeBufferParam(publish, kernel, IndicesId, _geometry.Indices);
                command.SetComputeBufferParam(publish, kernel, VertexFaceOffsetsId,
                    _geometry.Topology.VertexFaceOffsets);
                command.SetComputeBufferParam(publish, kernel, VertexFacesId, _geometry.Topology.VertexFaces);
                command.DispatchCompute(publish, kernel, groups, 1, 1);
                _dispatches = 3;
            }
            else
            {
                ComputeShader publish = PublishKept.Shader;
                BindCommon(command, publish, PublishKept.Kernel);
                BindBase(command, publish, PublishKept.Kernel);
                command.DispatchCompute(publish, PublishKept.Kernel, groups, 1, 1);
                _dispatches = 2;
            }
            command.EndSample("ProcGeo.Surface.Publish");
        }

        // Several pipelines share one ComputeShader object, so every binding is recorded
        // on each update rather than set once.
        private void BindCommon(CommandBuffer command, ComputeShader shader, int kernel)
        {
            AttributeSet attributes = _geometry.Attributes;
            command.SetComputeIntParam(shader, PathShaderIds.VertexCount, _geometry.Layout.VertexCount);
            command.SetComputeFloatParam(shader, PathShaderIds.Epsilon, 1e-6f);
            command.SetComputeFloatParam(shader, MaximumDisplacementId, _settings.maximumDisplacement);
            command.SetComputeBufferParam(shader, kernel, RestPositionsId,
                attributes.Require(AttributeIds.RestPosition).Buffer);
            command.SetComputeBufferParam(shader, kernel, RestNormalsId,
                attributes.Require(AttributeIds.RestNormal).Buffer);
            command.SetComputeBufferParam(shader, kernel, RestTangentsId,
                attributes.Require(AttributeIds.RestTangent).Buffer);
            command.SetComputeBufferParam(shader, kernel, DynamicVerticesId, _geometry.Live.DynamicVertices);
            command.SetComputeBufferParam(shader, kernel, StaticVerticesId, _geometry.StaticVertices);
        }

        private void BindBase(CommandBuffer command, ComputeShader shader, int kernel)
        {
            command.SetComputeBufferParam(shader, kernel, PathShaderIds.BasePositions, _basePositions);
            command.SetComputeBufferParam(shader, kernel, PathShaderIds.BaseNormals, _baseNormals);
            command.SetComputeBufferParam(shader, kernel, PathShaderIds.BaseTangents, _baseTangents);
            command.SetComputeBufferParam(shader, kernel, PathShaderIds.VertexOffsets, _vertexOffsets);
            command.SetComputeBufferParam(shader, kernel, FinalPositionsId, _finalPositions);
        }

        private static void RequireVertex(AttributeSet attributes, AttributeId id, AttributeFormat format)
        {
            if (!attributes.TryGet(id, out AttributeSet.Entry entry) ||
                entry.Descriptor.Domain != AttributeDomain.Vertex || entry.Descriptor.Format != format)
                throw new ArgumentException(
                    $"The surface stage needs the per-vertex attribute {id.Value} ({format}).", nameof(attributes));
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _scheduler.Dispose();
            GpuBufferRegistry.Release(ref _basePositions);
            GpuBufferRegistry.Release(ref _baseNormals);
            GpuBufferRegistry.Release(ref _baseTangents);
            GpuBufferRegistry.Release(ref _vertexOffsets);
            GpuBufferRegistry.Release(ref _finalPositions);
            GpuBufferRegistry.Release(ref _noShapes);
            Shapes?.Dispose();
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(SurfaceDeformationPipeline));
        }
    }
}
