using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Base for the built-in channel effects: plain C# objects that components wrap and
    /// tests use directly. Each computes one scalar per vertex and writes
    /// <see cref="Value"/> times that scalar into the channel's components.
    /// </summary>
    public abstract class ChannelEffectOperation : IChannelEffect
    {
        private static readonly int ValueId = Shader.PropertyToID("_ChannelValue");
        protected const string ShaderPath = "ProcGeo/Channels/ChannelEffects";

        public bool Enabled { get; set; } = true;
        public string Channel { get; set; }
        public ChannelBlend Blend = ChannelBlend.Maximum;
        /// <summary>One factor per channel component: a colour for a three-wide channel.</summary>
        public Vector4 Value = Vector4.one;

        public virtual bool RequiresPaths => false;
        public virtual bool RequiresRegions => false;

        protected abstract ComputeKernelReference Kernel { get; }

        public void Record(CommandBuffer command, in ChannelEffectContext context, in ChannelTarget target)
        {
            ComputeShader shader = Kernel.Shader;
            int kernel = Kernel.Kernel;
            context.BindInputs(command, shader);
            if (!Prepare(command, shader, kernel, context))
                return;
            // Bound last: an effect with a per-sample pass of its own must not
            // leave another kernel's target in the shared shader's constants.
            target.Bind(command, shader, kernel, Blend);
            command.SetComputeVectorParam(shader, ValueId, Value);
            context.Dispatch(command, shader, kernel);
        }

        /// <summary>
        /// Sets the effect's own parameters and buffers, and records any pass that must
        /// run before the per-vertex kernel. Returns false to write nothing this frame.
        /// </summary>
        protected abstract bool Prepare(
            CommandBuffer command, ComputeShader shader, int kernel, in ChannelEffectContext context);
    }

    /// <summary>
    /// A soft band centred on one value of a vertex scalar attribute: with distance
    /// from the root as the attribute, a front that travels from root to tip as
    /// <see cref="Centre"/> goes from 0 to 1.
    /// </summary>
    public sealed class AttributeBandChannelOperation : ChannelEffectOperation
    {
        private static readonly ComputeKernelReference KernelReference = new(ShaderPath, "WriteAttributeBand");
        private static readonly int AttributeId = Shader.PropertyToID("_BandAttribute");
        private static readonly int MinimumId = Shader.PropertyToID("_BandMinimum");
        private static readonly int InverseRangeId = Shader.PropertyToID("_BandInverseRange");
        private static readonly int CentreId = Shader.PropertyToID("_BandCentre");
        private static readonly int WidthId = Shader.PropertyToID("_BandWidth");
        private static readonly int AmplitudeId = Shader.PropertyToID("_BandAmplitude");
        private static readonly int LoopId = Shader.PropertyToID("_BandLoop");

        /// <summary>The vertex scalar the band travels over.</summary>
        public AttributeId Attribute;
        /// <summary>Attribute values mapped to 0 and 1. Equal values mean "use the declared range".</summary>
        public float Minimum;
        public float Maximum;
        /// <summary>Where the band is, in the 0 to 1 range of the attribute.</summary>
        public float Centre;
        /// <summary>Distance from the centre at which the band reaches zero, in the same range.</summary>
        public float Width = 0.15f;
        public float Amplitude = 1f;
        /// <summary>Treat the range as a loop, so a band leaving at 1 enters at 0.</summary>
        public bool Loop;

        protected override ComputeKernelReference Kernel => KernelReference;

        protected override bool Prepare(
            CommandBuffer command, ComputeShader shader, int kernel, in ChannelEffectContext context)
        {
            if (string.IsNullOrEmpty(Attribute.Value) ||
                !context.Geometry.Attributes.TryGet(Attribute, out AttributeSet.Entry entry) ||
                entry.Descriptor.Domain != AttributeDomain.Vertex ||
                entry.Descriptor.Format != AttributeFormat.Float)
                return false;
            float minimum = Minimum;
            float maximum = Maximum;
            if (maximum <= minimum)
            {
                AttributeMetadata metadata = entry.Descriptor.Metadata;
                bool declared = metadata != null && metadata.HasRange;
                minimum = declared ? metadata.Minimum : 0f;
                maximum = declared ? metadata.Maximum : 1f;
            }
            command.SetComputeBufferParam(shader, kernel, AttributeId, entry.Buffer);
            command.SetComputeFloatParam(shader, MinimumId, minimum);
            command.SetComputeFloatParam(shader, InverseRangeId, 1f / Mathf.Max(maximum - minimum, 1e-6f));
            command.SetComputeFloatParam(shader, CentreId, Loop ? Mathf.Repeat(Centre, 1f) : Centre);
            command.SetComputeFloatParam(shader, WidthId, Mathf.Max(0f, Width));
            command.SetComputeFloatParam(shader, AmplitudeId, Amplitude);
            command.SetComputeIntParam(shader, LoopId, Loop ? 1 : 0);
            return true;
        }
    }

    /// <summary>How far each vertex is from its rest position, times a gain.</summary>
    public sealed class DisplacementChannelOperation : ChannelEffectOperation
    {
        private static readonly ComputeKernelReference KernelReference = new(ShaderPath, "WriteDisplacement");
        private static readonly int DynamicVerticesId = Shader.PropertyToID("_ChannelDynamicVertices");
        private static readonly int RestPositionsId = Shader.PropertyToID("_ChannelRestPositions");
        private static readonly int GainId = Shader.PropertyToID("_DisplacementGain");
        private static readonly int MaximumId = Shader.PropertyToID("_DisplacementMaximum");

        public float Gain = 1f;
        /// <summary>Upper limit of the written value, before <see cref="ChannelEffectOperation.Value"/>.</summary>
        public float Maximum = 1f;

        protected override ComputeKernelReference Kernel => KernelReference;

        protected override bool Prepare(
            CommandBuffer command, ComputeShader shader, int kernel, in ChannelEffectContext context)
        {
            GeometryResource geometry = context.Geometry;
            command.SetComputeBufferParam(shader, kernel, DynamicVerticesId, geometry.Live.DynamicVertices);
            command.SetComputeBufferParam(shader, kernel, RestPositionsId,
                geometry.Attributes.Require(AttributeIds.RestPosition).Buffer);
            command.SetComputeFloatParam(shader, GainId, Mathf.Max(0f, Gain));
            command.SetComputeFloatParam(shader, MaximumId, Mathf.Max(0f, Maximum));
            return true;
        }
    }

    /// <summary>What a <see cref="PathSampleChannelOperation"/> measures at each path sample.</summary>
    public enum PathSampleSource
    {
        /// <summary>Distance of the sample from its rest position, inherited motion included.</summary>
        Displacement = 0,
        /// <summary>The sample's own offset from where its parent carries it.</summary>
        OwnOffset = 1
    }

    /// <summary>
    /// A value computed once per path sample and carried to the vertices by the skin's
    /// indices and weights, as positions are: a few hundred evaluations instead of one
    /// per vertex. Needs path-bound geometry.
    /// </summary>
    public sealed class PathSampleChannelOperation : ChannelEffectOperation, IDisposable
    {
        private static readonly ComputeKernelReference SampleKernel = new(ShaderPath, "ComputeSampleValues");
        private static readonly ComputeKernelReference KernelReference = new(ShaderPath, "WriteSkinnedSampleValues");
        private static readonly int RestPositionsId = Shader.PropertyToID("_SampleRestPositions");
        private static readonly int LivePositionsId = Shader.PropertyToID("_SampleLivePositions");
        private static readonly int LiveOffsetsId = Shader.PropertyToID("_SampleLiveOffsets");
        private static readonly int ValuesOutId = Shader.PropertyToID("_SampleValuesOut");
        private static readonly int ValuesId = Shader.PropertyToID("_SampleValues");
        private static readonly int CountId = Shader.PropertyToID("_SampleCount");
        private static readonly int SourceId = Shader.PropertyToID("_SampleSource");
        private static readonly int GainId = Shader.PropertyToID("_SampleGain");
        private static readonly int MaximumId = Shader.PropertyToID("_SampleMaximum");
        private static readonly int SkinIndicesId = Shader.PropertyToID("_SampleSkinIndices");
        private static readonly int SkinWeightsId = Shader.PropertyToID("_SampleSkinWeights");

        private GraphicsBuffer _values;

        public PathSampleSource Source = PathSampleSource.Displacement;
        public float Gain = 1f;
        /// <summary>Upper limit of a sample's value, before <see cref="ChannelEffectOperation.Value"/>.</summary>
        public float Maximum = 1f;

        public override bool RequiresPaths => true;

        protected override ComputeKernelReference Kernel => KernelReference;

        protected override bool Prepare(
            CommandBuffer command, ComputeShader shader, int kernel, in ChannelEffectContext context)
        {
            PathDeformationPipeline pipeline = context.Paths;
            if (pipeline == null)
                return false;
            PathSetResource paths = pipeline.Paths;
            int sampleCount = paths.SampleCount;
            // Allocated on first use and again only if the geometry changes.
            if (_values == null || _values.count != Mathf.Max(1, sampleCount))
            {
                GpuBufferRegistry.Release(ref _values);
                _values = GpuBuffers.Structured<float>(sampleCount, "PathSampleChannel.Values", this);
            }

            int sampleKernel = SampleKernel.Kernel;
            command.SetComputeBufferParam(shader, sampleKernel, RestPositionsId, paths.ReferencePositions);
            command.SetComputeBufferParam(shader, sampleKernel, LivePositionsId, paths.LivePositions);
            command.SetComputeBufferParam(shader, sampleKernel, LiveOffsetsId, paths.LiveOffsets);
            command.SetComputeBufferParam(shader, sampleKernel, ValuesOutId, _values);
            command.SetComputeIntParam(shader, CountId, sampleCount);
            command.SetComputeIntParam(shader, SourceId, (int)Source);
            command.SetComputeFloatParam(shader, GainId, Mathf.Max(0f, Gain));
            command.SetComputeFloatParam(shader, MaximumId, Mathf.Max(0f, Maximum));
            command.DispatchCompute(shader, sampleKernel, (sampleCount + 63) / 64, 1, 1);

            command.SetComputeBufferParam(shader, kernel, SkinIndicesId, pipeline.Skin.Indices);
            command.SetComputeBufferParam(shader, kernel, SkinWeightsId, pipeline.Skin.Weights);
            command.SetComputeBufferParam(shader, kernel, ValuesId, _values);
            return true;
        }

        public void Dispose() => GpuBufferRegistry.Release(ref _values);
    }

    /// <summary>
    /// How strongly the region deformers drove each region this frame, carried to the
    /// vertices of the region: a plate that lifts can glow as it goes. Needs
    /// region-bound geometry.
    /// </summary>
    public sealed class RegionActivityChannelOperation : ChannelEffectOperation
    {
        private static readonly ComputeKernelReference KernelReference = new(ShaderPath, "WriteRegionActivity");
        private static readonly int ActivityId = Shader.PropertyToID("_ChannelRegionActivity");
        private static readonly int VertexRegionsId = Shader.PropertyToID("_ChannelVertexRegions");
        private static readonly int GainId = Shader.PropertyToID("_RegionActivityGain");
        private static readonly int MaximumId = Shader.PropertyToID("_RegionActivityMaximum");

        public float Gain = 1f;
        /// <summary>Upper limit of the written value, before <see cref="ChannelEffectOperation.Value"/>.</summary>
        public float Maximum = 1f;

        public override bool RequiresRegions => true;

        protected override ComputeKernelReference Kernel => KernelReference;

        protected override bool Prepare(
            CommandBuffer command, ComputeShader shader, int kernel, in ChannelEffectContext context)
        {
            RegionDeformationPipeline regions = context.Regions;
            if (regions == null)
                return false;
            command.SetComputeBufferParam(shader, kernel, ActivityId, regions.Buffers.Activity);
            command.SetComputeBufferParam(shader, kernel, VertexRegionsId, regions.Regions.VertexRegions);
            command.SetComputeFloatParam(shader, GainId, Mathf.Max(0f, Gain));
            command.SetComputeFloatParam(shader, MaximumId, Mathf.Max(0f, Maximum));
            return true;
        }
    }
}
