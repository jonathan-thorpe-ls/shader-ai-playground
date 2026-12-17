using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Writes one dynamic channel each frame: a per-vertex value the material reads
    /// from a vertex attribute. Effects run in registration order after the frame's
    /// deformation, on a stream the pipeline has cleared to zero.
    /// </summary>
    public interface IChannelEffect
    {
        bool Enabled { get; }
        /// <summary>Name of the dynamic channel to write, as the layout declares it.</summary>
        string Channel { get; }
        /// <summary>True when the effect reads path samples and so needs path-bound geometry.</summary>
        bool RequiresPaths { get; }
        /// <summary>True when the effect reads region transforms and so needs region-bound geometry.</summary>
        bool RequiresRegions { get; }
        void Record(CommandBuffer command, in ChannelEffectContext context, in ChannelTarget target);
    }

    /// <summary>A component that runs a channel pipeline and accepts effect registrations.</summary>
    public interface IChannelEffectHost
    {
        void RegisterChannelEffect(IChannelEffect effect);
        void UnregisterChannelEffect(IChannelEffect effect);
    }

    internal static class ChannelShaderIds
    {
        public static readonly int Stream = Shader.PropertyToID("_ChannelStream");
        public static readonly int Stride = Shader.PropertyToID("_ChannelStride");
        public static readonly int Offset = Shader.PropertyToID("_ChannelOffset");
        public static readonly int Width = Shader.PropertyToID("_ChannelWidth");
        public static readonly int Blend = Shader.PropertyToID("_ChannelBlend");
        public static readonly int VertexCount = Shader.PropertyToID("_ChannelVertexCount");
        public static readonly int Time = Shader.PropertyToID("_ChannelTime");
        public static readonly int DeltaTime = Shader.PropertyToID("_ChannelDeltaTime");
    }

    /// <summary>Where one channel lives in the dynamic channel stream.</summary>
    public readonly struct ChannelTarget
    {
        public ChannelTarget(GraphicsBuffer stream, int stride, int offset, int width)
        {
            Stream = stream;
            Stride = stride;
            Offset = offset;
            Width = width;
        }

        public GraphicsBuffer Stream { get; }
        public int Stride { get; }
        public int Offset { get; }
        public int Width { get; }

        /// <summary>Binds the Channels.hlsl output for a kernel that calls PG_WriteChannel.</summary>
        public void Bind(CommandBuffer command, ComputeShader shader, int kernel, ChannelBlend blend)
        {
            command.SetComputeBufferParam(shader, kernel, ChannelShaderIds.Stream, Stream);
            command.SetComputeIntParam(shader, ChannelShaderIds.Stride, Stride);
            command.SetComputeIntParam(shader, ChannelShaderIds.Offset, Offset);
            command.SetComputeIntParam(shader, ChannelShaderIds.Width, Width);
            command.SetComputeIntParam(shader, ChannelShaderIds.Blend, (int)blend);
        }
    }

    /// <summary>What a channel effect may read while it records.</summary>
    public readonly struct ChannelEffectContext
    {
        public ChannelEffectContext(
            GeometryResource geometry,
            PathDeformationPipeline paths,
            float deltaTime,
            float time,
            RegionDeformationPipeline regions = null)
        {
            Geometry = geometry;
            Paths = paths;
            Regions = regions;
            DeltaTime = deltaTime;
            Time = time;
            VertexThreadGroups = (geometry.Layout.VertexCount + 63) / 64;
        }

        public GeometryResource Geometry { get; }
        /// <summary>The path pipeline of path-bound geometry, or <c>null</c>.</summary>
        public PathDeformationPipeline Paths { get; }
        /// <summary>The region pipeline of region-bound geometry, or <c>null</c>.</summary>
        public RegionDeformationPipeline Regions { get; }
        public float DeltaTime { get; }
        public float Time { get; }
        public int VertexThreadGroups { get; }

        public void BindInputs(CommandBuffer command, ComputeShader shader)
        {
            command.SetComputeIntParam(shader, ChannelShaderIds.VertexCount, Geometry.Layout.VertexCount);
            command.SetComputeFloatParam(shader, ChannelShaderIds.Time, Time);
            command.SetComputeFloatParam(shader, ChannelShaderIds.DeltaTime, DeltaTime);
        }

        public void Dispatch(CommandBuffer command, ComputeShader shader, int kernel) =>
            command.DispatchCompute(shader, kernel, VertexThreadGroups, 1, 1);
    }

    /// <summary>
    /// Clears the dynamic channel stream and runs the channel effects into it. The
    /// stream is the mesh's own vertex buffer, so there is no copy afterwards.
    /// </summary>
    public sealed class ChannelPipeline : IDisposable
    {
        internal static readonly ComputeKernelReference Clear =
            new("ProcGeo/Channels/ChannelEffects", "ClearChannels");

        private readonly GeometryResource _geometry;
        private readonly GeometryCommandScheduler _scheduler;
        private bool _disposed;

        public ChannelPipeline(GeometryResource geometry)
        {
            _geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));
            if (!geometry.Layout.Channels.HasDynamic)
                throw new ArgumentException("The geometry declares no dynamic channel.", nameof(geometry));
            _scheduler = new GeometryCommandScheduler($"{geometry.Layout.Name}.Channels");
            Reset();
        }

        public GeometryResource Geometry => _geometry;

        /// <summary>Clears every dynamic channel.</summary>
        public void Reset() => Execute(Array.Empty<IChannelEffect>(), null, 0f, 0f);

        /// <summary>Records one update into the pipeline's own command buffer and executes it.</summary>
        public void Execute(
            IReadOnlyList<IChannelEffect> effects,
            PathDeformationPipeline paths,
            float deltaTime,
            float time,
            RegionDeformationPipeline regions = null)
        {
            ThrowIfDisposed();
            Record(_scheduler.BeginRecording(), effects, paths, deltaTime, time, regions);
            _scheduler.ExecuteOnce();
        }

        /// <summary>
        /// Records one update into an external command buffer. Allocation free. An
        /// effect that cannot run here (see <see cref="Problem"/>) is skipped.
        /// </summary>
        public void Record(
            CommandBuffer command,
            IReadOnlyList<IChannelEffect> effects,
            PathDeformationPipeline paths,
            float deltaTime,
            float time,
            RegionDeformationPipeline regions = null)
        {
            ThrowIfDisposed();
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (effects == null) throw new ArgumentNullException(nameof(effects));

            ChannelLayout layout = _geometry.Layout.Channels;
            ChannelEffectContext context = new(_geometry, paths, Mathf.Max(0f, deltaTime), time, regions);
            command.BeginSample("ProcGeo.Channels");
            ComputeShader clear = Clear.Shader;
            context.BindInputs(command, clear);
            new ChannelTarget(_geometry.DynamicChannels, layout.DynamicStride, 0, 0)
                .Bind(command, clear, Clear.Kernel, ChannelBlend.Replace);
            context.Dispatch(command, clear, Clear.Kernel);
            // Two passes: effects that read the channels (a trail) run after the ones that write them.
            for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < effects.Count; i++)
            {
                IChannelEffect effect = effects[i];
                if (effect == null || !effect.Enabled || (effect is IChannelReadingEffect) != (pass == 1))
                    continue;
                if (!layout.TryFind(effect.Channel, out ChannelDescriptor channel) ||
                    channel.Rate != ChannelRate.Dynamic ||
                    (effect.RequiresPaths && paths == null) ||
                    (effect.RequiresRegions && regions == null))
                    continue;
                ChannelTarget target = new(
                    _geometry.DynamicChannels, layout.DynamicStride, layout.Offset(channel), channel.Width);
                effect.Record(command, context, target);
            }
            command.EndSample("ProcGeo.Channels");
        }

        /// <summary>
        /// Why <paramref name="effect"/> would be skipped on geometry with this layout,
        /// or <c>null</c> when it can run. For setup-time reporting: it allocates.
        /// </summary>
        public static string Problem(
            ChannelLayout layout, IChannelEffect effect, bool pathBound, bool regionBound = false)
        {
            if (effect == null) throw new ArgumentNullException(nameof(effect));
            layout ??= ChannelLayout.Empty;
            string name = effect.Channel;
            if (string.IsNullOrWhiteSpace(name))
                return $"{Describe(effect)} names no channel.";
            if (!layout.TryFind(name, out ChannelDescriptor channel))
                return $"{Describe(effect)} writes channel '{name}', which the geometry does not declare.";
            if (channel.Rate != ChannelRate.Dynamic)
                return $"{Describe(effect)} writes channel '{name}', which is static.";
            if (effect.RequiresPaths && !pathBound)
                return $"{Describe(effect)} reads path samples, and the geometry is not path-bound.";
            if (effect.RequiresRegions && !regionBound)
                return $"{Describe(effect)} reads region transforms, and the geometry is not region-bound.";
            return null;
        }

        private static string Describe(IChannelEffect effect) =>
            effect is UnityEngine.Object unityObject && unityObject != null
                ? $"{effect.GetType().Name} on '{unityObject.name}'"
                : effect.GetType().Name;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _scheduler.Dispose();
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(ChannelPipeline));
        }
    }
}
