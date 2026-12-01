using System;
using System.Collections.Generic;
using Sonosthesia.Signals;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Timeline.Experimental
{
    [TrackColor(0.82f, 0.54f, 0.22f)]
    [TrackClipType(typeof(FixedControlCurvePlayableAsset))]
    [TrackBindingType(typeof(ControlSignalTarget))]
    public sealed class FixedControlCurveTrack : TrackAsset
    {
        public override Playable CreateTrackMixer(
            PlayableGraph graph,
            GameObject go,
            int inputCount)
        {
            ScriptPlayable<FixedControlCurveMixerBehaviour> mixer =
                ScriptPlayable<FixedControlCurveMixerBehaviour>.Create(
                    graph,
                    inputCount);
            mixer.GetBehaviour().Initialize(GetClips(), inputCount);
            return mixer;
        }
    }

    public sealed class FixedControlCurveMixerBehaviour : PlayableBehaviour
    {
        private ControlCurveRuntime _runtime;
        private ControlSignalTarget _target;
        private ControlCurveBinding[] _bindings;
        private ControlCurveBinding[][] _clipBindings;

        public ControlSignalProfile Profile => _runtime?.Profile;
        public string ValidationError => _runtime?.ValidationError;

        public void Initialize(
            IEnumerable<TimelineClip> clips,
            int inputCount)
        {
            var bindings = new List<ControlCurveBinding>();
            _clipBindings = new ControlCurveBinding[inputCount][];
            int clipIndex = 0;
            foreach (TimelineClip clip in clips)
            {
                if (clip.asset is not FixedControlCurvePlayableAsset asset)
                {
                    clipIndex++;
                    continue;
                }
                if (clipIndex < _clipBindings.Length)
                    _clipBindings[clipIndex] = asset.Bindings;
                foreach (ControlCurveBinding binding in asset.Bindings)
                {
                    if (binding != null && binding.Enabled
                        && !ContainsSignal(bindings, binding.SignalName))
                    {
                        bindings.Add(binding);
                    }
                }
                clipIndex++;
            }

            _bindings = bindings.ToArray();
            _runtime = new ControlCurveRuntime();
            if (!_runtime.Initialize("Fixed Timeline Control Curves", _bindings))
                Debug.LogError(_runtime.ValidationError);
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
            int inputCount = playable.GetInputCount();
            for (int inputIndex = 0; inputIndex < inputCount; inputIndex++)
            {
                float weight = playable.GetInputWeight(inputIndex);
                if (weight <= 0f)
                    continue;
                var input =
                    (ScriptPlayable<FixedControlCurveBehaviour>)playable.GetInput(
                        inputIndex);
                _runtime.Add(
                    input.GetBehaviour(),
                    _clipBindings[inputIndex],
                    weight);
            }

            _target.Process(_runtime.Finish(playable.GetTime(), info.deltaTime));
        }

        public override void OnGraphStop(Playable playable)
        {
            _target?.ResetEvaluationState();
            _runtime?.ResetEvaluationState();
        }

        private static bool ContainsSignal(
            List<ControlCurveBinding> bindings,
            string signalName)
        {
            for (int index = 0; index < bindings.Count; index++)
            {
                if (string.Equals(
                        bindings[index].SignalName,
                        signalName,
                        StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
