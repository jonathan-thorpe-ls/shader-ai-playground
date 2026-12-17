using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// The shape pass (model importer phase 2, M13): blends a geometry's shapes into one
    /// offset per vertex, <c>Σ weight × mask × delta</c> over the layers set for the update,
    /// which the path pipeline adds to each vertex's rest offset before the skin and the
    /// surface stage adds to the rest position. Vertex deformers then act on the shaped
    /// surface.
    /// <para>
    /// Drivers set the layers each update (<see cref="ClearLayers"/>, then
    /// <see cref="AddLayer"/>), as clip players set the pose; each layer is one dispatch.
    /// With no layer the stage dispatches nothing and the pipelines read no offset.
    /// </para>
    /// </summary>
    public sealed class ShapeStage : IDisposable
    {
        private const string ShaderPath = "ProcGeo/Shapes";
        private static readonly ComputeKernelReference Accumulate = new(ShaderPath, "AccumulateShape");
        private static readonly int DeltasId = Shader.PropertyToID("_ShapeDeltas");
        private static readonly int OffsetsId = Shader.PropertyToID("_ShapeOffsets");
        private static readonly int StartId = Shader.PropertyToID("_ShapeStart");
        private static readonly int WeightId = Shader.PropertyToID("_ShapeWeight");
        private static readonly int FirstId = Shader.PropertyToID("_ShapeFirst");

        // A layer without a mask: uniform, amount 1. Never configured, so never changed.
        private static readonly AttributeWeight Unmasked = new();

        private readonly List<Layer> _layers = new(8);
        private GraphicsBuffer _deltas;
        private GraphicsBuffer _offsets;
        private int _dispatches;
        private float _reach;
        private bool _disposed;

        private struct Layer
        {
            public int Shape;
            public float Weight;
            public AttributeWeight Mask;
        }

        /// <param name="shapes">The shapes, in the geometry's space: what components refer to by name.</param>
        /// <param name="deltas">
        /// What the GPU applies, one per vertex per shape: the shapes' own deltas for the surface
        /// stage, or the same carried into the rest frames of a path binding
        /// (<see cref="ShapeSetData.DeltasInRestFrames"/>). Null uses the shapes' own.
        /// </param>
        public ShapeStage(ShapeSetData shapes, Vector3[] deltas = null, string name = null)
        {
            Shapes = shapes ?? throw new ArgumentNullException(nameof(shapes));
            if (shapes.Count == 0)
                throw new ArgumentException("A shape stage needs at least one shape.", nameof(shapes));
            Vector3[] uploaded = deltas ?? shapes.AllDeltas.ToArray();
            if (uploaded.Length != shapes.Count * shapes.VertexCount)
                throw new ArgumentException("The deltas do not match the shapes.", nameof(deltas));
            name ??= "Shapes";
            _deltas = GpuBuffers.Upload(uploaded, $"{name}.ShapeDeltas", this);
            _offsets = GpuBuffers.Structured<Vector3>(Mathf.Max(1, shapes.VertexCount), $"{name}.ShapeOffsets", this);
        }

        public ShapeSetData Shapes { get; }
        /// <summary>The blended offsets of the last update that had a layer, one per vertex.</summary>
        public GraphicsBuffer Offsets => _offsets;
        /// <summary>True when a layer is set: the next update is shaped.</summary>
        public bool Active => _layers.Count > 0;
        /// <summary>Layers set for the next update.</summary>
        public int LayerCount => _layers.Count;
        /// <summary>Dispatches of the last update: one per layer.</summary>
        public int DispatchCount => _dispatches;

        /// <summary>
        /// How far the layers set can move a vertex from where it would be without them: the sum,
        /// over layers, of |weight × mask amount| × the shape's longest delta. What a host pads its
        /// bounds by.
        /// </summary>
        public float Reach => _reach;

        public void ClearLayers()
        {
            _layers.Clear();
            _reach = 0f;
        }

        /// <summary>
        /// Adds a shape to the next update. Layers add up; several may use the same shape with
        /// different masks.
        /// </summary>
        /// <param name="mask">Where the shape applies; null applies it everywhere. Read when the update is recorded.</param>
        /// <returns>False when nothing was added: a weight of zero or not finite.</returns>
        public bool AddLayer(int shape, float weight, AttributeWeight mask = null)
        {
            ThrowIfDisposed();
            if ((uint)shape >= (uint)Shapes.Count)
                throw new ArgumentOutOfRangeException(nameof(shape));
            if (weight == 0f || float.IsNaN(weight) || float.IsInfinity(weight))
                return false;
            mask ??= Unmasked;
            float amount = float.IsNaN(mask.Amount) || float.IsInfinity(mask.Amount) ? 0f : Mathf.Abs(mask.Amount);
            if (amount == 0f)
                return false;
            _layers.Add(new Layer { Shape = shape, Weight = weight, Mask = mask });
            _reach += Mathf.Abs(weight) * amount * Shapes.Largest[shape];
            return true;
        }

        /// <summary>
        /// Records the shape pass for this update, or nothing when no layer is set. Allocation free.
        /// </summary>
        /// <returns>True when <see cref="Offsets"/> holds this update's offsets.</returns>
        public bool Record(CommandBuffer command, GeometryResource geometry)
        {
            ThrowIfDisposed();
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (geometry == null) throw new ArgumentNullException(nameof(geometry));
            _dispatches = 0;
            if (_layers.Count == 0)
                return false;
            int vertexCount = Shapes.VertexCount;
            if (geometry.Layout.VertexCount != vertexCount)
                throw new InvalidOperationException(
                    $"The shapes have {vertexCount} vertices; the geometry has {geometry.Layout.VertexCount}.");
            ComputeShader shader = Accumulate.Shader;
            int kernel = Accumulate.Kernel;
            int groups = (vertexCount + 63) / 64;
            command.BeginSample("ProcGeo.Shapes");
            command.SetComputeIntParam(shader, PathShaderIds.VertexCount, vertexCount);
            command.SetComputeBufferParam(shader, kernel, DeltasId, _deltas);
            command.SetComputeBufferParam(shader, kernel, OffsetsId, _offsets);
            for (int index = 0; index < _layers.Count; index++)
            {
                Layer layer = _layers[index];
                layer.Mask.Bind(command, shader, kernel, geometry, AttributeDomain.Vertex);
                command.SetComputeIntParam(shader, StartId, layer.Shape * vertexCount);
                command.SetComputeFloatParam(shader, WeightId, layer.Weight);
                command.SetComputeIntParam(shader, FirstId, index == 0 ? 1 : 0);
                command.DispatchCompute(shader, kernel, groups, 1, 1);
            }
            command.EndSample("ProcGeo.Shapes");
            _dispatches = _layers.Count;
            return true;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _layers.Clear();
            GpuBufferRegistry.Release(ref _deltas);
            GpuBufferRegistry.Release(ref _offsets);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(ShapeStage));
        }
    }

    /// <summary>
    /// Sets the shape layers of a host each update: a shape key deformer, or anything else
    /// that decides which shapes show.
    /// </summary>
    public interface IShapeDriver
    {
        bool Enabled { get; }
        /// <summary>
        /// Called once per update, before the deformation stage runs, with the layers cleared.
        /// <paramref name="time"/> is the stage's clock (path or surface deformation time).
        /// </summary>
        void Drive(ShapeStage shapes, float time);
    }

    /// <summary>A host that runs registered shape drivers when its geometry has shapes.</summary>
    public interface IShapeHost
    {
        void RegisterShapeDriver(IShapeDriver driver);
        void UnregisterShapeDriver(IShapeDriver driver);
        /// <summary>The shape pass of the current geometry, or null when it has no shapes or its stage takes none.</summary>
        ShapeStage Shapes { get; }
    }
}
