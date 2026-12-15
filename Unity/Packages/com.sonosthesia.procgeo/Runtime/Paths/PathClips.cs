using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// One animation of a path set, sampled at a fixed rate. Each frame holds, for
    /// every path sample, its position and its twist: the turn about the tangent
    /// that the frame carried along the path does not account for.
    /// </summary>
    public sealed class PathClipData
    {
        /// <param name="frames">
        /// <paramref name="frameCount"/> runs of one <see cref="Vector4"/> per sample:
        /// position in x, y, z and twist in radians in w.
        /// </param>
        public PathClipData(string name, float frameRate, int frameCount, Vector4[] frames, bool loops)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("A clip needs a name.", nameof(name));
            if (!(frameRate > 0f) || float.IsInfinity(frameRate))
                throw new ArgumentOutOfRangeException(nameof(frameRate));
            if (frameCount < 2)
                throw new ArgumentOutOfRangeException(nameof(frameCount), "A clip needs at least two frames.");
            if (frames == null) throw new ArgumentNullException(nameof(frames));
            if (frames.Length == 0 || frames.Length % frameCount != 0)
                throw new ArgumentException("The frames do not divide into the frame count.", nameof(frames));
            Name = name;
            FrameRate = frameRate;
            FrameCount = frameCount;
            Frames = frames;
            Loops = loops;
        }

        public string Name { get; }
        public float FrameRate { get; }
        public int FrameCount { get; }
        public Vector4[] Frames { get; }
        /// <summary>The last frame repeats the first, so the clip can play round.</summary>
        public bool Loops { get; }
        public int SampleCount => Frames.Length / FrameCount;
        /// <summary>Seconds from the first frame to the last.</summary>
        public float Duration => (FrameCount - 1) / FrameRate;
    }

    /// <summary>The clips of one path set.</summary>
    public sealed class PathClipSetData
    {
        private readonly PathClipData[] _clips;

        public PathClipSetData(int sampleCount, IReadOnlyList<PathClipData> clips)
        {
            if (sampleCount <= 0) throw new ArgumentOutOfRangeException(nameof(sampleCount));
            if (clips == null) throw new ArgumentNullException(nameof(clips));
            if (clips.Count == 0)
                throw new ArgumentException("A clip set needs at least one clip.", nameof(clips));
            _clips = new PathClipData[clips.Count];
            Vector3 minimum = Vector3.positiveInfinity;
            Vector3 maximum = Vector3.negativeInfinity;
            for (int index = 0; index < clips.Count; index++)
            {
                PathClipData clip = clips[index] ?? throw new ArgumentException("A clip is null.", nameof(clips));
                if (clip.SampleCount != sampleCount)
                    throw new ArgumentException(
                        $"Clip '{clip.Name}' has {clip.SampleCount} samples per frame; the path set has {sampleCount}.",
                        nameof(clips));
                for (int earlier = 0; earlier < index; earlier++)
                {
                    if (_clips[earlier].Name == clip.Name)
                        throw new ArgumentException($"Two clips are called '{clip.Name}'.", nameof(clips));
                }
                foreach (Vector4 value in clip.Frames)
                {
                    if (float.IsNaN(value.x + value.y + value.z + value.w) ||
                        float.IsInfinity(value.x + value.y + value.z + value.w))
                        throw new ArgumentException($"Clip '{clip.Name}' holds a value that is not finite.", nameof(clips));
                    Vector3 position = value;
                    minimum = Vector3.Min(minimum, position);
                    maximum = Vector3.Max(maximum, position);
                }
                _clips[index] = clip;
                FrameTotal += clip.FrameCount;
            }
            SampleCount = sampleCount;
            Bounds bounds = default;
            bounds.SetMinMax(minimum, maximum);
            SampleBounds = bounds;
        }

        public int SampleCount { get; }
        public IReadOnlyList<PathClipData> Clips => _clips;
        public int ClipCount => _clips.Length;
        /// <summary>Frames of every clip together.</summary>
        public int FrameTotal { get; }
        /// <summary>Encloses every sample position of every frame.</summary>
        public Bounds SampleBounds { get; }

        /// <summary>Index of the clip called <paramref name="name"/>, or -1.</summary>
        public int Find(string name)
        {
            for (int index = 0; index < _clips.Length; index++)
            {
                if (_clips[index].Name == name)
                    return index;
            }
            return -1;
        }
    }
}
