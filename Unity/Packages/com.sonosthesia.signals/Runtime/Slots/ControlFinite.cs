using UnityEngine;

namespace Sonosthesia.Signals
{
    /// <summary>Whether every component of a value is a number: slots ignore a write that is not.</summary>
    internal static class ControlFinite
    {
        public static bool Is(in Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);

        public static bool Is(in Color c) =>
            float.IsFinite(c.r) && float.IsFinite(c.g) && float.IsFinite(c.b) && float.IsFinite(c.a);
    }
}
