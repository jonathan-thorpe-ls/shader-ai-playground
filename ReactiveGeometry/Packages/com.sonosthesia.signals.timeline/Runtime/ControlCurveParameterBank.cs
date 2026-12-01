using System;
using Sonosthesia.Signals;
using UnityEngine;
using UnityEngine.Playables;

namespace Sonosthesia.Signals.Timeline.Experimental
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class ControlCurveParameterBank :
        MonoBehaviour,
        IControlCurveValueSource
    {
        [SerializeField] private float channel00;
        [SerializeField] private float channel01;
        [SerializeField] private float channel02;
        [SerializeField] private float channel03;
        [SerializeField] private float channel04;
        [SerializeField] private float channel05;
        [SerializeField] private float channel06;
        [SerializeField] private float channel07;
        [SerializeField] private float channel08;
        [SerializeField] private float channel09;
        [SerializeField] private float channel10;
        [SerializeField] private float channel11;
        [SerializeField] private float channel12;
        [SerializeField] private float channel13;
        [SerializeField] private float channel14;
        [SerializeField] private float channel15;
        [SerializeField] private ControlCurveBinding[] bindings =
            Array.Empty<ControlCurveBinding>();
        [SerializeField] private ControlSignalTarget target;
        [SerializeField] private PlayableDirector director;
        [SerializeField] private bool autoSubmit;

        private ControlCurveRuntime _runtime;
        private bool _bindingsDirty = true;
        private double _previousAutoSubmitTime = double.NaN;

        public ControlCurveBinding[] Bindings => bindings;
        public ControlSignalProfile Profile => _runtime?.Profile;
        public string ValidationError => _runtime?.ValidationError;

        public void Configure(
            ControlCurveBinding[] newBindings,
            ControlSignalTarget newTarget = null,
            bool newAutoSubmit = false,
            PlayableDirector newDirector = null)
        {
            bindings = newBindings ?? Array.Empty<ControlCurveBinding>();
            for (int index = 0; index < bindings.Length; index++)
            {
                ControlCurveBinding binding = bindings[index];
                if (binding != null && binding.Enabled)
                    TrySet(
                        binding.Channel,
                        binding.DefaultValue);
            }
            if (newTarget != null)
                target = newTarget;
            if (newDirector != null)
                director = newDirector;
            autoSubmit = newAutoSubmit;
            _bindingsDirty = true;
            Rebuild();
        }

        public bool TrySubmit(
            ControlSignalTarget destination,
            double timelineTime,
            double deltaTime)
        {
            if (destination == null)
                return false;
            if (!EnsureRuntime())
                return false;

            _runtime.ResetFrame();
            _runtime.Add(this, 1f);
            destination.Process(_runtime.Finish(timelineTime, deltaTime));
            return true;
        }

        public void ResetEvaluationState()
        {
            _runtime?.ResetEvaluationState();
            _previousAutoSubmitTime = double.NaN;
            target?.ResetEvaluationState();
        }

        private void OnEnable()
        {
            Rebuild();
        }

        private void OnDisable()
        {
            ResetEvaluationState();
        }

        private void OnValidate()
        {
            _bindingsDirty = true;
            if (isActiveAndEnabled)
                Rebuild();
        }

        private void LateUpdate()
        {
            if (!autoSubmit || target == null
                || (director != null
                    && director.state != PlayState.Playing))
            {
                return;
            }
            double time = director != null ? director.time : Time.timeAsDouble;
            TryAutoSubmit(time, Time.deltaTime);
        }

        private void OnDidApplyAnimationProperties()
        {
            if (!autoSubmit || target == null)
                return;
            double time = director != null ? director.time : Time.timeAsDouble;
            TryAutoSubmit(time, Time.deltaTime);
        }

        public void Rebuild()
        {
            _runtime = new ControlCurveRuntime();
            if (!_runtime.Initialize("Control Curve Parameter Bank", bindings))
            {
                Debug.LogError(_runtime.ValidationError, this);
                _bindingsDirty = true;
                return;
            }
            _bindingsDirty = false;
        }

        private bool EnsureRuntime()
        {
            if (_runtime == null || _bindingsDirty)
                Rebuild();
            return _runtime?.Profile != null
                   && _runtime.ValidationError == null;
        }

        private void TryAutoSubmit(double timelineTime, double deltaTime)
        {
            if (!double.IsNaN(_previousAutoSubmitTime)
                && Math.Abs(timelineTime - _previousAutoSubmitTime) < 1e-9)
            {
                return;
            }
            _previousAutoSubmitTime = timelineTime;
            TrySubmit(target, timelineTime, deltaTime);
        }

        public bool TryGet(int channel, out float value)
        {
            switch (channel)
            {
                case 0: value = channel00; return true;
                case 1: value = channel01; return true;
                case 2: value = channel02; return true;
                case 3: value = channel03; return true;
                case 4: value = channel04; return true;
                case 5: value = channel05; return true;
                case 6: value = channel06; return true;
                case 7: value = channel07; return true;
                case 8: value = channel08; return true;
                case 9: value = channel09; return true;
                case 10: value = channel10; return true;
                case 11: value = channel11; return true;
                case 12: value = channel12; return true;
                case 13: value = channel13; return true;
                case 14: value = channel14; return true;
                case 15: value = channel15; return true;
                default: value = 0f; return false;
            }
        }

        public bool TrySet(int channel, float value)
        {
            switch (channel)
            {
                case 0: channel00 = value; return true;
                case 1: channel01 = value; return true;
                case 2: channel02 = value; return true;
                case 3: channel03 = value; return true;
                case 4: channel04 = value; return true;
                case 5: channel05 = value; return true;
                case 6: channel06 = value; return true;
                case 7: channel07 = value; return true;
                case 8: channel08 = value; return true;
                case 9: channel09 = value; return true;
                case 10: channel10 = value; return true;
                case 11: channel11 = value; return true;
                case 12: channel12 = value; return true;
                case 13: channel13 = value; return true;
                case 14: channel14 = value; return true;
                case 15: channel15 = value; return true;
                default: return false;
            }
        }
    }
}
