using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo
{
    /// <summary>Limits on how far the region pipeline may move a region.</summary>
    [Serializable]
    public struct RegionDeformationSettings
    {
        [Min(0f), Tooltip("Longest distance a region may be moved from its rest place.")]
        public float maximumOffset;
        [Min(1f), Tooltip("Largest factor a region may be scaled by about its centre.")]
        public float maximumScale;
        [Min(0.001f)] public float maximumDeltaTime;

        public static RegionDeformationSettings Default => new()
        {
            maximumOffset = 4f,
            maximumScale = 2f,
            maximumDeltaTime = 1f / 30f
        };

        public static RegionDeformationSettings Validate(RegionDeformationSettings value)
        {
            if (value.maximumDeltaTime <= 0f)
                return Default;
            value.maximumOffset = Mathf.Max(0f, value.maximumOffset);
            value.maximumScale = Mathf.Max(1f, value.maximumScale);
            return value;
        }
    }

    /// <summary>
    /// Adds to the frame's per-region transforms. Deformers run in registration order
    /// on buffers the pipeline has cleared, so each frame is built from rest.
    /// </summary>
    public interface IRegionDeformer
    {
        bool Enabled { get; }
        void Record(CommandBuffer command, in RegionDeformerContext context);
    }

    /// <summary>A component that runs a region pipeline and accepts deformer registrations.</summary>
    public interface IRegionDeformerHost
    {
        void RegisterRegionDeformer(IRegionDeformer deformer);
        void UnregisterRegionDeformer(IRegionDeformer deformer);
    }

    internal static class RegionShaderIds
    {
        public static readonly int RegionCount = Shader.PropertyToID("_RegionCount");
        public static readonly int Time = Shader.PropertyToID("_RegionTime");
        public static readonly int DeltaTime = Shader.PropertyToID("_RegionDeltaTime");
        public static readonly int Centres = Shader.PropertyToID("_RegionCentres");
        public static readonly int Axes = Shader.PropertyToID("_RegionAxes");
        public static readonly int Offsets = Shader.PropertyToID("_RegionOffsets");
        public static readonly int Rotations = Shader.PropertyToID("_RegionRotations");
        public static readonly int Scales = Shader.PropertyToID("_RegionScales");
        public static readonly int Activity = Shader.PropertyToID("_RegionActivity");
        public static readonly int VertexRegions = Shader.PropertyToID("_VertexRegions");
        public static readonly int VertexCount = Shader.PropertyToID("_RegionVertexCount");
        public static readonly int RestPositions = Shader.PropertyToID("_RegionRestPositions");
        public static readonly int RestNormals = Shader.PropertyToID("_RegionRestNormals");
        public static readonly int RestTangents = Shader.PropertyToID("_RegionRestTangents");
        public static readonly int DynamicVertices = Shader.PropertyToID("_DynamicVertices");
        public static readonly int StaticVertices = Shader.PropertyToID("_StaticVertices");
        public static readonly int MaximumOffset = Shader.PropertyToID("_RegionMaximumOffset");
        public static readonly int MaximumScale = Shader.PropertyToID("_RegionMaximumScale");
    }

    /// <summary>
    /// What a region deformer sees: the regions and the frame's transform buffers.
    /// Deformers dispatch one thread per region and bind inputs with <see cref="BindInputs"/>.
    /// </summary>
    public readonly struct RegionDeformerContext
    {
        public RegionDeformerContext(
            GeometryResource geometry,
            RegionBindingResource regions,
            RegionDeformationBuffers buffers,
            float deltaTime,
            float time)
        {
            Geometry = geometry;
            Regions = regions;
            Buffers = buffers;
            DeltaTime = deltaTime;
            Time = time;
            RegionThreadGroups = (regions.RegionCount + 63) / 64;
        }

        public GeometryResource Geometry { get; }
        public RegionBindingResource Regions { get; }
        public RegionDeformationBuffers Buffers { get; }
        public float DeltaTime { get; }
        public float Time { get; }
        public int RegionThreadGroups { get; }

        /// <summary>Binds the RegionSet.hlsl inputs and outputs for a deformer kernel.</summary>
        public void BindInputs(CommandBuffer command, ComputeShader shader, int kernel)
        {
            command.SetComputeIntParam(shader, RegionShaderIds.RegionCount, Regions.RegionCount);
            command.SetComputeFloatParam(shader, RegionShaderIds.Time, Time);
            command.SetComputeFloatParam(shader, RegionShaderIds.DeltaTime, DeltaTime);
            command.SetComputeBufferParam(shader, kernel, RegionShaderIds.Centres, Regions.Centres);
            command.SetComputeBufferParam(shader, kernel, RegionShaderIds.Axes, Regions.Axes);
            command.SetComputeBufferParam(shader, kernel, RegionShaderIds.Offsets, Buffers.Offsets);
            command.SetComputeBufferParam(shader, kernel, RegionShaderIds.Rotations, Buffers.Rotations);
            command.SetComputeBufferParam(shader, kernel, RegionShaderIds.Scales, Buffers.Scales);
            command.SetComputeBufferParam(shader, kernel, RegionShaderIds.Activity, Buffers.Activity);
        }

        public void Dispatch(CommandBuffer command, ComputeShader shader, int kernel) =>
            command.DispatchCompute(shader, kernel, RegionThreadGroups, 1, 1);
    }

    /// <summary>
    /// Moves a mesh as rigid pieces. Each frame every region gets a transform about its
    /// own centre (an offset, a rotation and a scale), built by the region deformers,
    /// and every vertex is placed by the transform of its region. Nothing is carried
    /// from one frame to the next, so the result depends only on the deformers'
    /// parameters, and a scrubbed timeline shows the same thing as a played one.
    /// </summary>
    public sealed class RegionDeformationPipeline : IDisposable
    {
        private static readonly ComputeKernelReference Clear = new("ProcGeo/RegionPipeline", "ClearRegions");
        private static readonly ComputeKernelReference Apply = new("ProcGeo/RegionPipeline", "ApplyRegions");

        private readonly GeometryResource _geometry;
        private readonly RegionBindingResource _regions;
        private readonly GeometryCommandScheduler _scheduler;
        private RegionDeformationSettings _settings;
        private bool _disposed;

        public RegionDeformationPipeline(
            GeometryResource geometry,
            RegionBindingData data,
            RegionDeformationSettings settings)
        {
            _geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (data.VertexCount != geometry.Layout.VertexCount)
                throw new ArgumentException("The region binding does not match the geometry.", nameof(data));
            _settings = RegionDeformationSettings.Validate(settings);
            string name = geometry.Layout.Name;
            _regions = new RegionBindingResource(name, data);
            Buffers = new RegionDeformationBuffers(data.RegionCount, name, this);
            _scheduler = new GeometryCommandScheduler($"{name}.RegionDeformation");
            Reset();
        }

        public RegionDeformationPipeline(GeometryResource geometry, RegionBindingData data)
            : this(geometry, data, RegionDeformationSettings.Default)
        {
        }

        public GeometryResource Geometry => _geometry;
        public RegionBindingResource Regions => _regions;
        public RegionDeformationBuffers Buffers { get; }
        public RegionDeformationSettings Settings
        {
            get => _settings;
            set => _settings = RegionDeformationSettings.Validate(value);
        }

        /// <summary>Fixed per-update dispatch count excluding deformers.</summary>
        public int CoreDispatchCount => 2;

        /// <summary>
        /// How far a vertex can be from its rest place with these settings: the margin
        /// a host adds round the rest bounds.
        /// </summary>
        public float MaximumReach =>
            _settings.maximumOffset + _regions.Data.MaximumRadius * (1f + _settings.maximumScale);

        /// <summary>Returns every region to rest.</summary>
        public void Reset() => Execute(Array.Empty<IRegionDeformer>(), 0f, 0f);

        /// <summary>Records one update into the pipeline's own command buffer and executes it.</summary>
        public void Execute(IReadOnlyList<IRegionDeformer> deformers, float deltaTime, float time)
        {
            ThrowIfDisposed();
            Record(_scheduler.BeginRecording(), deformers, deltaTime, time);
            _scheduler.ExecuteOnce();
        }

        /// <summary>Records one update into an external command buffer. Allocation free.</summary>
        public void Record(
            CommandBuffer command, IReadOnlyList<IRegionDeformer> deformers, float deltaTime, float time)
        {
            ThrowIfDisposed();
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (deformers == null) throw new ArgumentNullException(nameof(deformers));

            float clampedDelta = Mathf.Clamp(deltaTime, 0f, _settings.maximumDeltaTime);
            RegionDeformerContext context = new(_geometry, _regions, Buffers, clampedDelta, time);

            command.BeginSample("ProcGeo.Regions.Deformers");
            ComputeShader clear = Clear.Shader;
            context.BindInputs(command, clear, Clear.Kernel);
            context.Dispatch(command, clear, Clear.Kernel);
            for (int i = 0; i < deformers.Count; i++)
            {
                IRegionDeformer deformer = deformers[i];
                if (deformer != null && deformer.Enabled)
                    deformer.Record(command, context);
            }
            command.EndSample("ProcGeo.Regions.Deformers");

            command.BeginSample("ProcGeo.Regions.Apply");
            ComputeShader apply = Apply.Shader;
            int kernel = Apply.Kernel;
            // Several pipelines share one ComputeShader object, so every binding is
            // recorded on each update rather than set once.
            context.BindInputs(command, apply, kernel);
            AttributeSet attributes = _geometry.Attributes;
            int vertexCount = _geometry.Layout.VertexCount;
            command.SetComputeIntParam(apply, RegionShaderIds.VertexCount, vertexCount);
            command.SetComputeFloatParam(apply, RegionShaderIds.MaximumOffset, _settings.maximumOffset);
            command.SetComputeFloatParam(apply, RegionShaderIds.MaximumScale, _settings.maximumScale);
            command.SetComputeBufferParam(apply, kernel, RegionShaderIds.VertexRegions, _regions.VertexRegions);
            command.SetComputeBufferParam(apply, kernel, RegionShaderIds.RestPositions,
                attributes.Require(AttributeIds.RestPosition).Buffer);
            command.SetComputeBufferParam(apply, kernel, RegionShaderIds.RestNormals,
                attributes.Require(AttributeIds.RestNormal).Buffer);
            command.SetComputeBufferParam(apply, kernel, RegionShaderIds.RestTangents,
                attributes.Require(AttributeIds.RestTangent).Buffer);
            command.SetComputeBufferParam(apply, kernel, RegionShaderIds.DynamicVertices,
                _geometry.Live.DynamicVertices);
            command.SetComputeBufferParam(apply, kernel, RegionShaderIds.StaticVertices, _geometry.StaticVertices);
            command.DispatchCompute(apply, kernel, (vertexCount + 63) / 64, 1, 1);
            command.EndSample("ProcGeo.Regions.Apply");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _scheduler.Dispose();
            Buffers.Dispose();
            _regions.Dispose();
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(RegionDeformationPipeline));
        }
    }

    /// <summary>The frame's transform of every region, and how strongly each was driven.</summary>
    public sealed class RegionDeformationBuffers : IDisposable
    {
        private GraphicsBuffer _offsets;
        private GraphicsBuffer _rotations;
        private GraphicsBuffer _scales;
        private GraphicsBuffer _activity;
        private GraphicsBuffer _neutral;
        private bool _disposed;

        internal RegionDeformationBuffers(int regionCount, string name, object owner)
        {
            _offsets = GpuBuffers.Structured<Vector3>(regionCount, $"{name}.RegionOffsets", owner);
            _rotations = GpuBuffers.Structured<Vector4>(regionCount, $"{name}.RegionRotations", owner);
            _scales = GpuBuffers.Structured<float>(regionCount, $"{name}.RegionScales", owner);
            _activity = GpuBuffers.Structured<float>(regionCount, $"{name}.RegionActivity", owner);
            _neutral = GpuBuffers.Upload(new[] { 0f }, $"{name}.RegionNeutral", owner);
        }

        /// <summary>Translation of each region, added after rotation and scale.</summary>
        public GraphicsBuffer Offsets => _offsets;
        /// <summary>Rotation of each region about its centre, as a quaternion (x, y, z, w).</summary>
        public GraphicsBuffer Rotations => _rotations;
        /// <summary>Scale of each region about its centre.</summary>
        public GraphicsBuffer Scales => _scales;
        /// <summary>
        /// The largest weight a deformer gave each region this frame, from 0 (untouched)
        /// upward. Channel effects carry it to the vertices.
        /// </summary>
        public GraphicsBuffer Activity => _activity;
        /// <summary>One zero, for a kernel input that a deformer's current settings do not read.</summary>
        public GraphicsBuffer Neutral => _neutral;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            GpuBufferRegistry.Release(ref _offsets);
            GpuBufferRegistry.Release(ref _rotations);
            GpuBufferRegistry.Release(ref _scales);
            GpuBufferRegistry.Release(ref _activity);
            GpuBufferRegistry.Release(ref _neutral);
        }
    }
}
