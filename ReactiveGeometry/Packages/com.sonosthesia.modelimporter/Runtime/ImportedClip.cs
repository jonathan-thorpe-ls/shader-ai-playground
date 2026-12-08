using System;
using Sonosthesia.ProcGeo;
using UnityEngine;

namespace Sonosthesia.ModelImporter
{
    /// <summary>
    /// One animation of a model's armature, baked at import to its path samples: for
    /// each frame and sample, a position and a twist about the path. The framework
    /// plays it as a pose that deformers add to.
    /// </summary>
    [Serializable]
    public sealed class ImportedClip
    {
        public string name = string.Empty;
        /// <summary>Frames per second. The frames are evenly spaced over the clip.</summary>
        public float frameRate = 30f;
        public int frameCount;
        /// <summary>The last frame repeats the first.</summary>
        public bool loops;
        /// <summary><see cref="frameCount"/> runs of one value per path sample: position, and twist in w.</summary>
        public Vector4[] frames = Array.Empty<Vector4>();

        /// <summary>Seconds from the first frame to the last.</summary>
        public float Duration => frameCount > 1 && frameRate > 0f ? (frameCount - 1) / frameRate : 0f;

        public PathClipData CreateClip() => new(name, frameRate, frameCount, frames, loops);
    }
}
