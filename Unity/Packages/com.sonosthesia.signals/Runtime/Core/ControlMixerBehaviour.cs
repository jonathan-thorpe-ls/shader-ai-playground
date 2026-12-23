using System;
using UnityEngine.Playables;

namespace Sonosthesia.Signals
{
    /// <summary>
    /// The mixer of a Timeline track bound to a <see cref="ControlSignalTarget"/>: a push source.
    /// It holds the binding to the target, makes the frame header from the mixer's time and
    /// submits what <see cref="Mix"/> writes. It allocates nothing after it is bound.
    /// </summary>
    public abstract class ControlMixerBehaviour : PlayableBehaviour, IControlSource
    {
        private ControlPlaybackTracker _tracker;

        /// <summary>The target this mixer is bound to, or null.</summary>
        protected ControlSignalTarget Target { get; private set; }

        /// <summary>The binding to the target, or null while there is none.</summary>
        public ControlSourceBinding Binding { get; private set; }

        public abstract ReadOnlySpan<ControlInputDescriptor> Schema { get; }

        /// <summary>Setup: the mixer has a new binding. May allocate.</summary>
        protected abstract void OnBound();

        /// <summary>The start of every frame, bound or not, before the frame header is made.</summary>
        protected virtual void OnFrame(Playable playable) { }

        /// <summary>Writes the values and events of the clips that play now to the binding.</summary>
        protected abstract void Mix(Playable playable, in ControlFrameHeader header);

        public sealed override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            var target = playerData as ControlSignalTarget;
            if (target != Target)
                Bind(target);
            OnFrame(playable);
            if (Binding == null)
                return;
            ControlFrameHeader header = _tracker.Advance(playable.GetTime(), info.deltaTime);
            Binding.BeginFrame();
            Mix(playable, header);
            Binding.Submit(header);
        }

        private void Bind(ControlSignalTarget target)
        {
            Binding?.Dispose();
            Binding = null;
            Target = target;
            _tracker.Clear();
            if (target == null)
                return;
            Binding = target.Bind(this);
            OnBound();
        }

        public override void OnGraphStop(Playable playable)
        {
            Binding?.Clear();
            _tracker.Clear();
        }

        public override void OnPlayableDestroy(Playable playable)
        {
            Binding?.Dispose();
            Binding = null;
            Target = null;
        }
    }
}
