using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Signals
{
    /// <summary>
    /// Shared rules of the physics slots. Physics steps at its own rate, so
    /// slots store what the target writes in <c>LateUpdate</c> and act in
    /// <c>FixedUpdate</c>. Outside Play Mode they do nothing: physics does not
    /// simulate there, and gravity written in Edit Mode would change the
    /// project's settings.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ControlPhysics
    {
        /// <summary>
        /// Lets the physics slots act outside Play Mode, for tests and tools
        /// that step physics themselves (<c>Physics.Simulate</c>). Off by default.
        /// </summary>
        public static bool RunInEditMode;

        /// <summary>When 0 or more, the frame number freshness uses instead of <c>Time.frameCount</c>. For tests.</summary>
        public static int FrameOverride = -1;

        // The project enters Play Mode without a domain reload: a test's leftover would change the scene played.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetAtPlay()
        {
            RunInEditMode = false;
            FrameOverride = -1;
        }

        public static bool Active => Application.isPlaying || RunInEditMode;

        public static int Frame => FrameOverride >= 0 ? FrameOverride : Time.frameCount;
    }
}
