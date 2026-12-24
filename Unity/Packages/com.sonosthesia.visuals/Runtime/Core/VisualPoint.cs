using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.VFX;

namespace Sonosthesia.Visuals
{
    /// <summary>
    /// Something present in the scene that an effect or a material reads: a finger, the ring that
    /// spreads from a strike (Design §5). Twelve floats; <c>VisualPoints.hlsl</c> declares the same
    /// struct for shaders, and a graph of Visual Effect Graph can sample a buffer of it by this type.
    /// </summary>
    [VFXType(VFXTypeAttribute.Usage.GraphicsBuffer, "Visual Point")]
    [StructLayout(LayoutKind.Sequential)]
    public struct VisualPoint
    {
        /// <summary>The size of a point in bytes.</summary>
        public const int Stride = 48;

        /// <summary>In the world.</summary>
        public Vector3 position;
        /// <summary>0 to 1: pressure, impulse, a pulse's payload.</summary>
        public float strength;
        /// <summary>The surface's normal, or how the point moves.</summary>
        public Vector3 direction;
        /// <summary>Seconds since the point began.</summary>
        public float age;
        /// <summary>Seconds since it ended; −1 while it lives.</summary>
        public float release;
        /// <summary>Free: a pitch, a hue, an index.</summary>
        public float value;
        /// <summary>0 to 1, constant for the point's life.</summary>
        public float seed;
        /// <summary>Metres.</summary>
        public float radius;
    }
}
