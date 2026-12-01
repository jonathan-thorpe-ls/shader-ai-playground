using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Timeline.Experimental
{
    [Serializable]
    public sealed class AnimationCurveControlBehaviour : PlayableBehaviour
    {
        [SerializeField] private ControlCurveBinding[] bindings =
            Array.Empty<ControlCurveBinding>();
        [SerializeField] private AnimationCurve[] curves =
            Array.Empty<AnimationCurve>();

        public ControlCurveBinding[] Bindings => bindings;

        public void Configure(
            ControlCurveBinding[] newBindings,
            AnimationCurve[] newCurves)
        {
            bindings = newBindings ?? Array.Empty<ControlCurveBinding>();
            curves = newCurves ?? Array.Empty<AnimationCurve>();
        }

        public void Sample(
            float time,
            ControlCurveRuntime runtime,
            float weight)
        {
            int count = Math.Min(
                bindings?.Length ?? 0,
                curves?.Length ?? 0);
            for (int index = 0; index < count; index++)
            {
                ControlCurveBinding binding = bindings[index];
                AnimationCurve curve = curves[index];
                if (binding == null || curve == null || !binding.Enabled)
                    continue;
                runtime.Set(binding.Channel, curve.Evaluate(time), weight);
            }
        }
    }

    [Serializable]
    public sealed class AnimationCurveControlPlayableAsset :
        PlayableAsset,
        ITimelineClipAsset
    {
        [SerializeField] private AnimationCurveControlBehaviour template = new();
        [SerializeField, Min(0.001f)] private double clipDuration = 1;

        public ClipCaps clipCaps =>
            ClipCaps.Blending | ClipCaps.Extrapolation | ClipCaps.ClipIn;
        public override double duration => Math.Max(0.001, clipDuration);
        public ControlCurveBinding[] Bindings => template.Bindings;

        public void Configure(
            ControlCurveBinding[] bindings,
            AnimationCurve[] curves)
        {
            template.Configure(bindings, curves);
        }

        public override Playable CreatePlayable(
            PlayableGraph graph,
            GameObject owner)
        {
            return ScriptPlayable<AnimationCurveControlBehaviour>.Create(
                graph,
                template);
        }
    }
}
