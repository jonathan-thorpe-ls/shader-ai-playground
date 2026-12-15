using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Plays clips of a path set as its pose: the shape path deformers and the resolve
    /// stage start from, in place of the rest shape. Up to two layers are blended, each
    /// a clip at a time with a weight, which is enough for one clip and for a
    /// cross-fade between two. With no layer the stage does nothing and the path set
    /// is at rest.
    ///
    /// Drivers set the layers each update (<see cref="ClearLayers"/>, then
    /// <see cref="AddLayer"/>); the path pipeline records the stage before its deformers.
    /// </summary>
    public sealed class PathPoseStage : IDisposable
    {
        public const int LayerCount = 2;

        private static readonly int ClipFramesId = Shader.PropertyToID("_ClipFrames");
        private static readonly int PosePositionsId = Shader.PropertyToID("_PosePositions");
        private static readonly int PoseTwistsId = Shader.PropertyToID("_PoseTwists");
        private static readonly int PoseTangentsId = Shader.PropertyToID("_PoseTangents");
        private static readonly int PoseNormalsId = Shader.PropertyToID("_PoseNormals");
        private static readonly int PoseBinormalsId = Shader.PropertyToID("_PoseBinormals");
        private static readonly int FrameA0Id = Shader.PropertyToID("_PoseFrameA0");
        private static readonly int FrameA1Id = Shader.PropertyToID("_PoseFrameA1");
        private static readonly int FrameB0Id = Shader.PropertyToID("_PoseFrameB0");
        private static readonly int FrameB1Id = Shader.PropertyToID("_PoseFrameB1");
        private static readonly int BlendId = Shader.PropertyToID("_PoseBlend");
        private static readonly int PathRangeStartId = Shader.PropertyToID("_PathRangeStart");
        private static readonly int PathRangeCountId = Shader.PropertyToID("_PathRangeCount");

        private readonly PathSetResource _paths;
        private readonly ComputeShader _shader;
        private readonly int _blendKernel;
        private readonly int _framesKernel;
        private readonly int[] _clipOffsets;
        private readonly Layer[] _layers = new Layer[LayerCount];
        private GraphicsBuffer _frames;
        private int _layerCount;
        private bool _disposed;

        private struct Layer
        {
            public int Frame0;
            public int Frame1;
            public float Blend;
            public float Weight;
        }

        public PathPoseStage(PathSetResource paths, PathClipSetData clips, string name = null)
        {
            _paths = paths ?? throw new ArgumentNullException(nameof(paths));
            Clips = clips ?? throw new ArgumentNullException(nameof(clips));
            if (clips.SampleCount != paths.SampleCount)
                throw new ArgumentException(
                    $"The clips have {clips.SampleCount} samples per frame; the path set has {paths.SampleCount}.",
                    nameof(clips));
            _shader = Resources.Load<ComputeShader>("ProcGeo/PathPose")
                ?? throw new InvalidOperationException("ProcGeo/PathPose.compute was not found.");
            _blendKernel = _shader.FindKernel("BlendPose");
            _framesKernel = _shader.FindKernel("BuildPoseFrames");

            // Every clip's frames end to end; a layer addresses a frame by its element offset.
            Vector4[] all = new Vector4[clips.FrameTotal * clips.SampleCount];
            _clipOffsets = new int[clips.ClipCount];
            int offset = 0;
            for (int index = 0; index < clips.ClipCount; index++)
            {
                Vector4[] frames = clips.Clips[index].Frames;
                _clipOffsets[index] = offset;
                Array.Copy(frames, 0, all, offset, frames.Length);
                offset += frames.Length;
            }
            _frames = GpuBuffers.Upload(all, $"{name ?? paths.Name}.ClipFrames", this);
            paths.EnablePose();
        }

        public PathClipSetData Clips { get; }
        /// <summary>True when a layer with weight is set: the next update is posed.</summary>
        public bool Active => _layerCount > 0;
        /// <summary>Dispatches a posed update adds to the pipeline's own.</summary>
        public int DispatchCount => 1 + _paths.Data.DepthRanges.Length;

        public void ClearLayers() => _layerCount = 0;

        /// <summary>
        /// Adds a clip to the pose of the next update. Layers add up: the pose is rest
        /// plus each layer's difference from rest times its weight.
        /// </summary>
        /// <param name="time">Seconds from the clip's first frame.</param>
        /// <param name="loop">Wrap the time round the clip; otherwise it holds the first or last frame.</param>
        /// <returns>False when the layer was not added: no weight, or both layers taken.</returns>
        public bool AddLayer(int clip, float time, float weight, bool loop)
        {
            ThrowIfDisposed();
            if (clip < 0 || clip >= Clips.ClipCount)
                throw new ArgumentOutOfRangeException(nameof(clip));
            if (weight == 0f || float.IsNaN(weight) || float.IsInfinity(weight) ||
                float.IsNaN(time) || float.IsInfinity(time) || _layerCount >= LayerCount)
                return false;
            PathClipData data = Clips.Clips[clip];
            float duration = data.Duration;
            if (loop)
            {
                time %= duration;
                if (time < 0f)
                    time += duration;
            }
            float position = Mathf.Clamp(time, 0f, duration) * data.FrameRate;
            int frame = Mathf.Min((int)position, data.FrameCount - 2);
            int samples = Clips.SampleCount;
            _layers[_layerCount++] = new Layer
            {
                Frame0 = _clipOffsets[clip] + frame * samples,
                Frame1 = _clipOffsets[clip] + (frame + 1) * samples,
                Blend = Mathf.Clamp01(position - frame),
                Weight = weight
            };
            return true;
        }

        /// <summary>
        /// Records the pose for this update, or marks the path set as unposed when no
        /// layer is set. Allocation free.
        /// </summary>
        internal bool Record(CommandBuffer command)
        {
            ThrowIfDisposed();
            if (_layerCount == 0)
            {
                _paths.PoseActive = false;
                return false;
            }
            Layer a = _layers[0];
            Layer b = _layerCount > 1 ? _layers[1] : default;
            command.BeginSample("ProcGeo.Paths.Pose");
            command.SetComputeIntParam(_shader, PathShaderIds.PathSampleCount, _paths.SampleCount);
            command.SetComputeFloatParam(_shader, PathShaderIds.Epsilon, 1e-6f);
            command.SetComputeIntParam(_shader, FrameA0Id, a.Frame0);
            command.SetComputeIntParam(_shader, FrameA1Id, a.Frame1);
            command.SetComputeIntParam(_shader, FrameB0Id, b.Frame0);
            command.SetComputeIntParam(_shader, FrameB1Id, b.Frame1);
            command.SetComputeVectorParam(_shader, BlendId, new Vector4(a.Blend, a.Weight, b.Blend, b.Weight));

            int blend = _blendKernel;
            command.SetComputeBufferParam(_shader, blend, PathShaderIds.RestPathPositions, _paths.RestPositions);
            command.SetComputeBufferParam(_shader, blend, ClipFramesId, _frames);
            command.SetComputeBufferParam(_shader, blend, PosePositionsId, _paths.PosePositions);
            command.SetComputeBufferParam(_shader, blend, PoseTwistsId, _paths.PoseTwists);
            command.DispatchCompute(_shader, blend, (_paths.SampleCount + 63) / 64, 1, 1);

            int frames = _framesKernel;
            command.SetComputeBufferParam(_shader, frames, PathShaderIds.PathHeaders, _paths.Headers);
            command.SetComputeBufferParam(_shader, frames, PathShaderIds.RestPathTangents, _paths.RestTangents);
            command.SetComputeBufferParam(_shader, frames, PathShaderIds.RestPathNormals, _paths.RestNormals);
            command.SetComputeBufferParam(_shader, frames, PathShaderIds.RestPathBinormals, _paths.RestBinormals);
            command.SetComputeBufferParam(_shader, frames, PosePositionsId, _paths.PosePositions);
            command.SetComputeBufferParam(_shader, frames, PoseTwistsId, _paths.PoseTwists);
            command.SetComputeBufferParam(_shader, frames, PoseTangentsId, _paths.PoseTangents);
            command.SetComputeBufferParam(_shader, frames, PoseNormalsId, _paths.PoseNormals);
            command.SetComputeBufferParam(_shader, frames, PoseBinormalsId, _paths.PoseBinormals);
            PathRange[] ranges = _paths.Data.DepthRanges;
            for (int depth = 0; depth < ranges.Length; depth++)
            {
                PathRange range = ranges[depth];
                if (range.Count == 0)
                    continue;
                command.SetComputeIntParam(_shader, PathRangeStartId, range.Start);
                command.SetComputeIntParam(_shader, PathRangeCountId, range.Count);
                command.DispatchCompute(_shader, frames, (range.Count + 63) / 64, 1, 1);
            }
            command.EndSample("ProcGeo.Paths.Pose");
            _paths.PoseActive = true;
            return true;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _paths.PoseActive = false;
            GpuBufferRegistry.Release(ref _frames);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(PathPoseStage));
        }
    }

    /// <summary>
    /// Sets the pose layers of a path-bound host each update: a clip player, or
    /// anything else that decides which clips show.
    /// </summary>
    public interface IPathPoseDriver
    {
        bool Enabled { get; }
        /// <summary>Called once per update, before the path pipeline runs, with the layers cleared.</summary>
        void Drive(PathPoseStage pose, float deltaTime);
    }

    /// <summary>A host that runs registered pose drivers when its geometry has clips.</summary>
    public interface IPathPoseHost
    {
        void RegisterPoseDriver(IPathPoseDriver driver);
        void UnregisterPoseDriver(IPathPoseDriver driver);
    }
}
