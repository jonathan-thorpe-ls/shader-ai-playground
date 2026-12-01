using System.Collections.Generic;
using Sonosthesia.Signals;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Timeline.Experimental
{
    [TrackColor(0.68f, 0.42f, 0.76f)]
    [TrackClipType(typeof(AnimationCurveControlPlayableAsset))]
    [TrackBindingType(typeof(ControlSignalTarget))]
    public sealed class AnimationCurveControlTrack : TrackAsset
    {
        public override Playable CreateTrackMixer(
            PlayableGraph graph,
            GameObject go,
            int inputCount)
        {
            ScriptPlayable<AnimationCurveControlMixerBehaviour> mixer =
                ScriptPlayable<AnimationCurveControlMixerBehaviour>.Create(
                    graph,
                    inputCount);
            mixer.GetBehaviour().Initialize(GetClips());
            return mixer;
        }
    }

    public sealed class AnimationCurveControlMixerBehaviour : PlayableBehaviour
    {
        private ControlCurveRuntime _runtime;
        private ControlSignalTarget _target;

        public string ValidationError => _runtime?.ValidationError;
        public ControlSignalProfile Profile => _runtime?.Profile;

        public void Initialize(IEnumerable<TimelineClip> clips)
        {
            var bindings = new List<ControlCurveBinding>();
            foreach (TimelineClip clip in clips)
            {
                if (clip.asset is not AnimationCurveControlPlayableAsset asset)
                    continue;
                foreach (ControlCurveBinding binding in asset.Bindings)
                {
                    bool exists = false;
                    for (int index = 0; index < bindings.Count; index++)
                    {
                        if (bindings[index].Channel == binding.Channel
                            && bindings[index].SignalName == binding.SignalName)
                        {
                            exists = true;
                            break;
                        }
                    }
                    if (!exists)
                        bindings.Add(binding);
                }
            }

            _runtime = new ControlCurveRuntime();
            if (!_runtime.Initialize(
                    "AnimationCurve Control Fallback",
                    bindings.ToArray()))
            {
                Debug.LogError(_runtime.ValidationError);
            }
        }

        public override void ProcessFrame(
            Playable playable,
            FrameData info,
            object playerData)
        {
            _target ??= playerData as ControlSignalTarget;
            if (_target == null || Profile == null || ValidationError != null)
                return;

            _runtime.ResetFrame();
            for (int inputIndex = 0;
                 inputIndex < playable.GetInputCount();
                 inputIndex++)
            {
                float weight = playable.GetInputWeight(inputIndex);
                if (weight <= 0f)
                    continue;
                Playable input = playable.GetInput(inputIndex);
                var scriptPlayable =
                    (ScriptPlayable<AnimationCurveControlBehaviour>)input;
                AnimationCurveControlBehaviour behaviour =
                    scriptPlayable.GetBehaviour();
                behaviour.Sample((float)input.GetTime(), _runtime, weight);
            }

            _target.Process(_runtime.Finish(playable.GetTime(), info.deltaTime));
        }

        public override void OnGraphStop(Playable playable)
        {
            _target?.ResetEvaluationState();
            _runtime?.ResetEvaluationState();
        }
    }
}
