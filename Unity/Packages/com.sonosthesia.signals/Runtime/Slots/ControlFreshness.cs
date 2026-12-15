using UnityEngine;

namespace Sonosthesia.Signals
{
    /// <summary>
    /// Shared rules of the physics slots. Physics steps at its own rate, so
    /// slots store what the target writes in <c>LateUpdate</c> and act in
    /// <c>FixedUpdate</c>. Outside Play Mode they do nothing: physics does not
    /// simulate there, and gravity written in Edit Mode would change the
    /// project's settings.
    /// </summary>
    public static class ControlPhysics
    {
        /// <summary>
        /// Lets the physics slots act outside Play Mode, for tests and tools
        /// that step physics themselves (<c>Physics.Simulate</c>). Off by default.
        /// </summary>
        public static bool RunInEditMode;

        /// <summary>When 0 or more, the frame number freshness uses instead of <c>Time.frameCount</c>. For tests.</summary>
        public static int FrameOverride = -1;

        public static bool Active => Application.isPlaying || RunInEditMode;

        public static int Frame => FrameOverride >= 0 ? FrameOverride : Time.frameCount;
    }

    /// <summary>
    /// Whether a continuous value was written recently enough to act on: in
    /// the current frame or the one before. A force stops when the Timeline
    /// that drives it stops writing.
    /// </summary>
    public struct ControlFreshness
    {
        private int _frame;
        private bool _written;

        public void Mark()
        {
            _frame = ControlPhysics.Frame;
            _written = true;
        }

        public void Clear() => _written = false;

        public bool IsFresh
        {
            get
            {
                if (!_written)
                    return false;
                int age = ControlPhysics.Frame - _frame;
                return age >= 0 && age <= 1;
            }
        }
    }
}
