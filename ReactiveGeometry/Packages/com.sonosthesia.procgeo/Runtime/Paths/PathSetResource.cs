using System;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// GPU state of a path set: immutable rest samples and headers, plus the live
    /// positions, transported frames and dynamic state written by the path pipeline.
    /// </summary>
    public sealed class PathSetResource : IDisposable
    {
        private GraphicsBuffer _headers;
        private GraphicsBuffer _pathIds;
        private GraphicsBuffer _restPositions;
        private GraphicsBuffer _restDistances;
        private GraphicsBuffer _restTangents;
        private GraphicsBuffer _restNormals;
        private GraphicsBuffer _restBinormals;
        private GraphicsBuffer _responses;
        private GraphicsBuffer _livePositions;
        private GraphicsBuffer _liveTangents;
        private GraphicsBuffer _liveNormals;
        private GraphicsBuffer _liveBinormals;
        private GraphicsBuffer _liveOffsets;
        private GraphicsBuffer _liveVelocities;
        private GraphicsBuffer _pathIdentity;
        private GraphicsBuffer _posePositions;
        private GraphicsBuffer _poseTwists;
        private GraphicsBuffer _poseTangents;
        private GraphicsBuffer _poseNormals;
        private GraphicsBuffer _poseBinormals;
        private bool _disposed;

        public PathSetResource(string name, PathSetData data)
        {
            Data = data ?? throw new ArgumentNullException(nameof(data));
            Name = string.IsNullOrWhiteSpace(name) ? "Paths" : name;
            int samples = data.SampleCount;
            _headers = GpuBuffers.Upload(data.Paths, $"{Name}.Headers", this);
            _pathIds = GpuBuffers.Upload(data.PathIds, $"{Name}.PathIds", this);
            _restPositions = GpuBuffers.Upload(data.Positions, $"{Name}.RestPositions", this);
            _restDistances = GpuBuffers.Upload(data.Distances, $"{Name}.RestDistances", this);
            _restTangents = GpuBuffers.Upload(data.Tangents, $"{Name}.RestTangents", this);
            _restNormals = GpuBuffers.Upload(data.Normals, $"{Name}.RestNormals", this);
            _restBinormals = GpuBuffers.Upload(data.Binormals, $"{Name}.RestBinormals", this);
            _responses = GpuBuffers.Upload(data.Responses, $"{Name}.Responses", this);
            _livePositions = GpuBuffers.Structured<Vector3>(samples, $"{Name}.LivePositions", this);
            _liveTangents = GpuBuffers.Structured<Vector3>(samples, $"{Name}.LiveTangents", this);
            _liveNormals = GpuBuffers.Structured<Vector3>(samples, $"{Name}.LiveNormals", this);
            _liveBinormals = GpuBuffers.Structured<Vector3>(samples, $"{Name}.LiveBinormals", this);
            _liveOffsets = GpuBuffers.Structured<Vector3>(samples, $"{Name}.LiveOffsets", this);
            _liveVelocities = GpuBuffers.Structured<Vector3>(samples, $"{Name}.LiveVelocities", this);
            _pathIdentity = GpuBuffers.Structured<uint>(data.PathCount, $"{Name}.PathIdentity", this);
            _liveOffsets.SetData(new Vector3[samples]);
            _liveVelocities.SetData(new Vector3[samples]);
        }

        public string Name { get; }
        public PathSetData Data { get; }
        public int PathCount => Data.PathCount;
        public int SampleCount => Data.SampleCount;
        public int MaximumDepth => Data.MaximumDepth;
        public GraphicsBuffer Headers => _headers;
        public GraphicsBuffer PathIds => _pathIds;
        public GraphicsBuffer RestPositions => _restPositions;
        public GraphicsBuffer RestDistances => _restDistances;
        public GraphicsBuffer RestTangents => _restTangents;
        public GraphicsBuffer RestNormals => _restNormals;
        public GraphicsBuffer RestBinormals => _restBinormals;
        public GraphicsBuffer Responses => _responses;
        public GraphicsBuffer LivePositions => _livePositions;
        public GraphicsBuffer LiveTangents => _liveTangents;
        public GraphicsBuffer LiveNormals => _liveNormals;
        public GraphicsBuffer LiveBinormals => _liveBinormals;
        public GraphicsBuffer LiveOffsets => _liveOffsets;
        public GraphicsBuffer LiveVelocities => _liveVelocities;
        public GraphicsBuffer PathIdentity => _pathIdentity;

        /// <summary>
        /// True while a pose stage has written this update's pose. Deformers and the
        /// resolve stage then start from the pose where they otherwise start from rest.
        /// </summary>
        public bool PoseActive { get; internal set; }
        public bool HasPose => _posePositions != null;
        public GraphicsBuffer PosePositions => _posePositions;
        public GraphicsBuffer PoseTwists => _poseTwists;
        public GraphicsBuffer PoseTangents => _poseTangents;
        public GraphicsBuffer PoseNormals => _poseNormals;
        public GraphicsBuffer PoseBinormals => _poseBinormals;

        /// <summary>The pose while one is active, otherwise the rest samples. Bind these as a path's reference shape.</summary>
        public GraphicsBuffer ReferencePositions => PoseActive ? _posePositions : _restPositions;
        public GraphicsBuffer ReferenceTangents => PoseActive ? _poseTangents : _restTangents;
        public GraphicsBuffer ReferenceNormals => PoseActive ? _poseNormals : _restNormals;
        public GraphicsBuffer ReferenceBinormals => PoseActive ? _poseBinormals : _restBinormals;

        /// <summary>Allocates the pose buffers. Called by a pose stage; a path set without one never pays for them.</summary>
        internal void EnablePose()
        {
            if (_posePositions != null)
                return;
            int samples = SampleCount;
            _posePositions = GpuBuffers.Structured<Vector3>(samples, $"{Name}.PosePositions", this);
            _poseTwists = GpuBuffers.Structured<float>(samples, $"{Name}.PoseTwists", this);
            _poseTangents = GpuBuffers.Structured<Vector3>(samples, $"{Name}.PoseTangents", this);
            _poseNormals = GpuBuffers.Structured<Vector3>(samples, $"{Name}.PoseNormals", this);
            _poseBinormals = GpuBuffers.Structured<Vector3>(samples, $"{Name}.PoseBinormals", this);
        }

        /// <summary>Explicit diagnostic readback; never called per frame.</summary>
        public Vector3[] ReadLivePositionsOnce()
        {
            Vector3[] values = new Vector3[SampleCount];
            _livePositions.GetData(values);
            return values;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            GpuBufferRegistry.Release(ref _headers);
            GpuBufferRegistry.Release(ref _pathIds);
            GpuBufferRegistry.Release(ref _restPositions);
            GpuBufferRegistry.Release(ref _restDistances);
            GpuBufferRegistry.Release(ref _restTangents);
            GpuBufferRegistry.Release(ref _restNormals);
            GpuBufferRegistry.Release(ref _restBinormals);
            GpuBufferRegistry.Release(ref _responses);
            GpuBufferRegistry.Release(ref _livePositions);
            GpuBufferRegistry.Release(ref _liveTangents);
            GpuBufferRegistry.Release(ref _liveNormals);
            GpuBufferRegistry.Release(ref _liveBinormals);
            GpuBufferRegistry.Release(ref _liveOffsets);
            GpuBufferRegistry.Release(ref _liveVelocities);
            GpuBufferRegistry.Release(ref _pathIdentity);
            GpuBufferRegistry.Release(ref _posePositions);
            GpuBufferRegistry.Release(ref _poseTwists);
            GpuBufferRegistry.Release(ref _poseTangents);
            GpuBufferRegistry.Release(ref _poseNormals);
            GpuBufferRegistry.Release(ref _poseBinormals);
        }
    }

    /// <summary>GPU copy of a <see cref="SkinBindingData"/>.</summary>
    public sealed class SkinBindingResource : IDisposable
    {
        private GraphicsBuffer _indices;
        private GraphicsBuffer _weights;
        private GraphicsBuffer _offsets;
        private GraphicsBuffer _normals;
        private bool _disposed;

        public SkinBindingResource(string name, SkinBindingData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            VertexCount = data.VertexCount;
            _indices = GpuBuffers.Upload(data.Indices, $"{name}.SkinIndices", this);
            _weights = GpuBuffers.Upload(data.Weights, $"{name}.SkinWeights", this);
            _offsets = GpuBuffers.Upload(data.Offsets, $"{name}.SkinOffsets", this);
            _normals = GpuBuffers.Upload(data.Normals, $"{name}.SkinNormals", this);
        }

        public int VertexCount { get; }
        public GraphicsBuffer Indices => _indices;
        public GraphicsBuffer Weights => _weights;
        public GraphicsBuffer Offsets => _offsets;
        public GraphicsBuffer Normals => _normals;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            GpuBufferRegistry.Release(ref _indices);
            GpuBufferRegistry.Release(ref _weights);
            GpuBufferRegistry.Release(ref _offsets);
            GpuBufferRegistry.Release(ref _normals);
        }
    }
}
