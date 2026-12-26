// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Sonosthesia.Sound.Engine;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// What each parameter of a generator is set to, whether an instance plays or not, kept in step
    /// with the patch that stores it. The three generators hold one each, over their instrument's
    /// <see cref="ParamTable"/>. After a script reload it starts again from the patch.
    /// </summary>
    sealed class ParameterTargets
    {
        readonly ParamTable _table;
        readonly float[] _targets;
        readonly float[] _initial;

        public ParameterTargets(ParamTable table)
        {
            _table = table;
            _targets = new float[table.Count];
            _initial = new float[table.Count];
        }

        /// <summary>Whether <see cref="TryBegin"/> has run: until then the targets hold nothing.</summary>
        public bool Ready { get; private set; }

        public float this[int parameter] => _targets[parameter];

        /// <summary>The values the current instance was created with.</summary>
        public IReadOnlyList<float> Initial => _initial;

        /// <summary>False for a performance value, which no patch stores.</summary>
        public bool Persists(int parameter) => _table[parameter].persist;

        /// <summary>The first time, every target takes its parameter's default, and the caller reads its patch in. True then.</summary>
        public bool TryBegin()
        {
            if (Ready) return false;
            Ready = true;
            for (int p = 0; p < _targets.Length; p++) _targets[p] = _table[p].spec.defaultValue;
            return true;
        }

        /// <summary>The persisted parameters take a patch's resolved values.</summary>
        public void Load(float[] values)
        {
            for (int p = 0; p < _targets.Length; p++)
                if (Persists(p)) _targets[p] = values[p];
        }

        /// <summary>The value, clamped, becomes the target, and the patch's when the parameter is persisted. Allocates nothing once the patch has the entry.</summary>
        public float Set(SynthPatch patch, int parameter, float value)
        {
            ref readonly ParamInfo info = ref _table[parameter];
            float v = info.spec.Clamp(value);
            _targets[parameter] = v;
            if (info.persist) patch.SetEntry(info.id, v);
            return v;
        }

        /// <summary>Whether a patch's resolved value would change a persisted parameter.</summary>
        public bool Differs(int parameter, float[] values) => Persists(parameter) && values[parameter] != _targets[parameter];

        /// <summary>The targets are what a new instance starts with: copied to <paramref name="instance"/> and remembered in <see cref="Initial"/>.</summary>
        public unsafe void BeginInstance(float* instance)
        {
            for (int p = 0; p < _targets.Length; p++) instance[p] = _initial[p] = _targets[p];
        }

        /// <summary>What the instance starts with after all: the targets and what pulls on them.</summary>
        public unsafe void RememberInitial(float* instance)
        {
            for (int p = 0; p < _initial.Length; p++) _initial[p] = instance[p];
        }

        /// <summary>A patch of the targets of every persisted parameter.</summary>
        public SynthPatch Capture(string name, string instrument)
        {
            var patch = new SynthPatch { name = name, instrument = instrument };
            for (int p = 0; p < _targets.Length; p++)
                if (Persists(p)) patch.entries.Add(new PatchEntry(_table[p].id, _targets[p]));
            return patch;
        }
    }
}
