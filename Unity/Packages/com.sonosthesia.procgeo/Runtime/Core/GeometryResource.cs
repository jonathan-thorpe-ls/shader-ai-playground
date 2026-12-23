using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo
{
    public sealed class GeometryResource : IDisposable
    {
        /// <summary>Bytes of <c>GeometryHeader</c> and <c>ValidationResult</c> in the shaders.</summary>
        public const int HeaderStride = 48;
        public const int ValidationResultStride = 8;

        private GraphicsBuffer _header;
        private GraphicsBuffer _indices;
        private GraphicsBuffer _drawArgs;
        private GraphicsBuffer _validationResult;
        private GraphicsBuffer _neutral;
        private bool _disposed;

        public GeometryResource(GeometryLayout layout)
        {
            Layout = layout ?? throw new ArgumentNullException(nameof(layout));
            Topology = new TopologyBuffers(layout, this);
            Attributes = new AttributeSet(layout, this);
            _header = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 1, HeaderStride);
            GpuBufferRegistry.Register(_header, $"{layout.Name}.Header", this);
            _drawArgs = new GraphicsBuffer(
                GraphicsBuffer.Target.IndirectArguments | GraphicsBuffer.Target.Raw, 1, 20);
            GpuBufferRegistry.Register(_drawArgs, $"{layout.Name}.DrawArgs", this);
            _validationResult = new GraphicsBuffer(
                GraphicsBuffer.Target.Structured, 1, ValidationResultStride);
            GpuBufferRegistry.Register(_validationResult, $"{layout.Name}.ValidationResult", this);

            if (layout.UseMeshBacking)
            {
                Mesh = new Mesh
                {
                    name = layout.Name,
                    indexFormat = IndexFormat.UInt32,
                    hideFlags = HideFlags.DontSave
                };
                // Streams 0 and 1 are fixed. Channels add up to two more: static
                // channels, written once, then dynamic channels, written every frame.
                ChannelLayout channels = layout.Channels;
                int staticChannelStream = channels.HasStatic ? 2 : -1;
                int dynamicChannelStream = channels.HasDynamic ? (channels.HasStatic ? 3 : 2) : -1;
                VertexAttributeDescriptor[] descriptors = new VertexAttributeDescriptor[
                    4 + channels.StaticSlots.Count + channels.DynamicSlots.Count];
                descriptors[0] = new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3, 0);
                descriptors[1] = new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3, 0);
                descriptors[2] = new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.Float32, 4, 1);
                descriptors[3] = new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2, 1);
                int next = 4;
                foreach (ChannelSlot slot in channels.StaticSlots)
                    descriptors[next++] = new VertexAttributeDescriptor(
                        ChannelLayout.Attribute(slot), VertexAttributeFormat.Float32,
                        ChannelDescriptor.SlotWidth, staticChannelStream);
                foreach (ChannelSlot slot in channels.DynamicSlots)
                    descriptors[next++] = new VertexAttributeDescriptor(
                        ChannelLayout.Attribute(slot), VertexAttributeFormat.Float32,
                        ChannelDescriptor.SlotWidth, dynamicChannelStream);
                // Unity wants attributes in the order of the VertexAttribute enum,
                // whichever stream each is in.
                Array.Sort(descriptors, (a, b) => ((int)a.attribute).CompareTo((int)b.attribute));
                Mesh.SetVertexBufferParams(layout.VertexCount, descriptors);
                Mesh.SetIndexBufferParams(layout.IndexCount, Mesh.indexFormat);
                Mesh.vertexBufferTarget |= GraphicsBuffer.Target.Raw;
                Mesh.indexBufferTarget |= GraphicsBuffer.Target.Raw;
                _indices = Mesh.GetIndexBuffer();
                GpuBufferRegistry.Register(_indices, $"{layout.Name}.MeshIndices", this, false);
                GraphicsBuffer dynamicVertices = Mesh.GetVertexBuffer(0);
                GpuBufferRegistry.Register(dynamicVertices, $"{layout.Name}.MeshDynamicVertices", this, false);
                Live = new LiveStateBuffers(layout, dynamicVertices, this);
                GraphicsBuffer staticVertices = Mesh.GetVertexBuffer(1);
                GpuBufferRegistry.Register(staticVertices, $"{layout.Name}.MeshStaticVertices", this, false);
                StaticVertices = staticVertices;
                if (staticChannelStream >= 0)
                    StaticChannels = ChannelStream(staticChannelStream, channels.StaticStride, "MeshStaticChannels");
                if (dynamicChannelStream >= 0)
                    DynamicChannels = ChannelStream(dynamicChannelStream, channels.DynamicStride, "MeshDynamicChannels");
                Mesh.SetSubMesh(
                    0,
                    new SubMeshDescriptor(0, layout.IndexCount, MeshTopology.Triangles),
                    MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
                Mesh.subMeshCount = 1;
                Mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
            }
            else
            {
                throw new NotSupportedException("Phase 1 resources require mesh backing.");
            }
        }

        public GeometryLayout Layout { get; }
        public GraphicsBuffer Header => _header;
        public GraphicsBuffer Indices => _indices;
        public GraphicsBuffer DrawArgs => _drawArgs;
        public GraphicsBuffer ValidationResult => _validationResult;

        /// <summary>
        /// One float, made on first use: what a kernel binds for a per-element input that its
        /// current settings do not read (an attribute weight of uniform shape, say).
        /// </summary>
        public GraphicsBuffer Neutral =>
            _neutral ??= GpuBuffers.Upload(new[] { 0f }, $"{Layout.Name}.Neutral", this);
        public TopologyBuffers Topology { get; }
        public AttributeSet Attributes { get; }
        public LiveStateBuffers Live { get; }
        public GraphicsBuffer StaticVertices { get; private set; }
        /// <summary>
        /// The mesh stream of static channels, <see cref="ChannelLayout.StaticStride"/> bytes
        /// per vertex, or <c>null</c> when the layout has none.
        /// </summary>
        public GraphicsBuffer StaticChannels { get; private set; }
        /// <summary>
        /// The mesh stream of dynamic channels, <see cref="ChannelLayout.DynamicStride"/> bytes
        /// per vertex, or <c>null</c> when the layout has none.
        /// </summary>
        public GraphicsBuffer DynamicChannels { get; private set; }
        public Mesh Mesh { get; }
        public Bounds LocalBounds
        {
            get => Mesh.bounds;
            set => Mesh.bounds = value;
        }
        public int Version { get; private set; }

        // A channel stream starts at zero, so a channel nothing writes reads as zero.
        private GraphicsBuffer ChannelStream(int stream, int stride, string label)
        {
            GraphicsBuffer buffer = Mesh.GetVertexBuffer(stream);
            GpuBufferRegistry.Register(buffer, $"{Layout.Name}.{label}", this, false);
            buffer.SetData(new float[Layout.VertexCount * (stride / sizeof(float))]);
            return buffer;
        }

        public void MarkUpdated(Bounds bounds)
        {
            LocalBounds = bounds;
            Version++;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            Attributes.Dispose();
            Topology.Dispose();
            Live.Dispose();
            if (StaticVertices != null)
            {
                GpuBufferRegistry.Unregister(StaticVertices);
                StaticVertices.Release();
                StaticVertices = null;
            }
            if (StaticChannels != null)
            {
                GpuBufferRegistry.Unregister(StaticChannels);
                StaticChannels.Release();
                StaticChannels = null;
            }
            if (DynamicChannels != null)
            {
                GpuBufferRegistry.Unregister(DynamicChannels);
                DynamicChannels.Release();
                DynamicChannels = null;
            }
            if (_indices != null)
            {
                GpuBufferRegistry.Unregister(_indices);
                _indices.Release();
                _indices = null;
            }
            GpuBufferRegistry.Release(ref _header);
            GpuBufferRegistry.Release(ref _drawArgs);
            GpuBufferRegistry.Release(ref _validationResult);
            GpuBufferRegistry.Release(ref _neutral);
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(Mesh);
            else
                UnityEngine.Object.DestroyImmediate(Mesh);
        }
    }

    public sealed class LiveStateBuffers : IDisposable
    {
        private GraphicsBuffer _dynamicVertices;
        private GraphicsBuffer _prevPositions;
        private bool _disposed;

        internal LiveStateBuffers(GeometryLayout layout, GraphicsBuffer dynamicVertices, object owner)
        {
            _dynamicVertices = dynamicVertices;
            _prevPositions = new GraphicsBuffer(
                GraphicsBuffer.Target.Structured,
                layout.VertexCount,
                3 * sizeof(float));
            GpuBufferRegistry.Register(_prevPositions, $"{layout.Name}.PrevPositions", owner);
            Simulation = new SimulationState(layout, owner);
        }

        public GraphicsBuffer DynamicVertices => _dynamicVertices;
        // Reserved for motion vectors; Phase 2 refreshes it only on reset.
        public GraphicsBuffer PreviousPositions => _prevPositions;
        public SimulationState Simulation { get; }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Simulation.Dispose();
            GpuBufferRegistry.Unregister(_dynamicVertices);
            _dynamicVertices?.Release();
            _dynamicVertices = null;
            GpuBufferRegistry.Release(ref _prevPositions);
        }
    }
}
