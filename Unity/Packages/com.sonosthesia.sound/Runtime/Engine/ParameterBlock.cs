// SPDX-License-Identifier: MIT

using Sonosthesia.Sound.Dsp;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// An engine's global parameters: their current values and what smooths them. Which parameters
    /// there are, and their ranges, is the instrument's; it clamps a value before it gives it here.
    /// </summary>
    public unsafe struct ParameterBlock
    {
        LinearSmoother* _smoothers;
        float* _values;
        /// <summary>The indices of the smoothed parameters: only they advance at each global update.</summary>
        int* _smoothed;
        int _smoothedCount;
        float _updateRate;

        /// <summary>The current values, by parameter index. The address holds until <see cref="Free"/>.</summary>
        public float* Values => _values;

        /// <summary>Bytes of native memory <paramref name="count"/> parameters take.</summary>
        public static long BytesFor(int count) => (long)count * (sizeof(float) + sizeof(LinearSmoother) + sizeof(int));

        /// <summary>Allocates; each parameter is then given its <see cref="Define"/>.</summary>
        public void Allocate(int count, float updateRate)
        {
            _smoothers = EngineMemory.Alloc<LinearSmoother>(count);
            _values = EngineMemory.Alloc<float>(count);
            _smoothed = EngineMemory.Alloc<int>(count);
            _smoothedCount = 0;
            _updateRate = updateRate;
        }

        public void Free()
        {
            EngineMemory.Free(_smoothers);
            EngineMemory.Free(_values);
            EngineMemory.Free(_smoothed);
        }

        /// <summary>
        /// Gives parameter <paramref name="p"/> its default value and its smoothing. Once per parameter;
        /// <paramref name="changes"/> for one whose meaning may be changed by <see cref="Redefine"/>.
        /// </summary>
        public void Define(int p, in ParamSpec spec, bool changes = false)
        {
            _smoothers[p].Init(_updateRate, spec.smoothingSeconds, spec.defaultValue);
            _values[p] = spec.defaultValue;
            if (spec.smoothingSeconds > 0f || changes) _smoothed[_smoothedCount++] = p;
        }

        /// <summary>The parameter means something else from now on (phase 8): its default at once, and its smoothing.</summary>
        public void Redefine(int p, in ParamSpec spec)
        {
            _smoothers[p].Init(_updateRate, spec.smoothingSeconds, spec.defaultValue);
            _values[p] = spec.defaultValue;
        }

        public float Target(int p) => _smoothers[p].Target;

        /// <summary>Value and target at once, without smoothing.</summary>
        public void Initialise(int p, float value)
        {
            _smoothers[p].Reset(value);
            _values[p] = value;
        }

        /// <summary>
        /// A new target: over the parameter's own smoothing time, or, with <paramref name="rampUpdates"/>
        /// above 0, over that many updates. A parameter that is not smoothed (a choice, a toggle, a
        /// count, a time) changes at once either way.
        /// </summary>
        public void Set(int p, in ParamSpec spec, float value, int rampUpdates = 0)
        {
            if (rampUpdates <= 0 || spec.smoothingSeconds <= 0f) _smoothers[p].SetTarget(value);
            else _smoothers[p].SetTargetOver(value, rampUpdates);
            _values[p] = _smoothers[p].Value;
        }

        /// <summary>One global update.</summary>
        public void Advance()
        {
            for (int k = 0; k < _smoothedCount; k++)
            {
                int p = _smoothed[k];
                _values[p] = _smoothers[p].Next();
            }
        }
    }
}
