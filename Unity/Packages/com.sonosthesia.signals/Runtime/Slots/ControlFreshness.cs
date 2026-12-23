using UnityEngine;

namespace Sonosthesia.Signals
{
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
