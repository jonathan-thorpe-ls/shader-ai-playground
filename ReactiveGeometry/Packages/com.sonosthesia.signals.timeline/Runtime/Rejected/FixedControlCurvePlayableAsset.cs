using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Timeline.Experimental
{
    [Serializable]
    public sealed class FixedControlCurvePlayableAsset :
        PlayableAsset,
        ITimelineClipAsset
    {
        [SerializeField] private FixedControlCurveBehaviour template = new();
        [SerializeField] private ControlCurveBinding[] bindings =
            Array.Empty<ControlCurveBinding>();
        [SerializeField, Min(0.001f)] private double clipDuration = 1;

        public ClipCaps clipCaps =>
            ClipCaps.Blending | ClipCaps.Extrapolation | ClipCaps.ClipIn;
        public override double duration => Math.Max(0.001, clipDuration);
        public ControlCurveBinding[] Bindings => bindings;

        public void Configure(ControlCurveBinding[] newBindings)
        {
            bindings = newBindings ?? Array.Empty<ControlCurveBinding>();
            ApplyDefaults();
        }

        public void SetChannelDefault(int channel, float value)
        {
            if (!template.TrySet(channel, value))
                throw new ArgumentOutOfRangeException(nameof(channel));
        }

        public override Playable CreatePlayable(
            PlayableGraph graph,
            GameObject owner)
        {
            return ScriptPlayable<FixedControlCurveBehaviour>.Create(
                graph,
                template);
        }

        private void ApplyDefaults()
        {
            for (int index = 0; index < bindings.Length; index++)
            {
                ControlCurveBinding binding = bindings[index];
                if (binding != null && binding.Enabled)
                    template.TrySet(
                        binding.Channel,
                        binding.DefaultValue);
            }
        }
    }
}
