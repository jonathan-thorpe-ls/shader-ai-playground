// SPDX-License-Identifier: MIT
// Origin: written for this project (Virtual Instrument phase 4, Checkpoint 4a).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using UnityEngine;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// Where the macros and the mod wheel take each parameter through the routes, for the control
    /// that shows it: now, and at most. A binding calls <see cref="Begin"/>, <see cref="Add"/> for
    /// every parameter a route moves, then <see cref="End"/>. Sums as the voice does: in octaves for
    /// what moves by octaves, else in the parameter's own unit. It allocates nothing once warm.
    /// </summary>
    sealed class SharedReach
    {
        readonly float[] _now, _low, _high;
        readonly bool[] _octaves, _marked;
        readonly List<int> _moved = new List<int>(), _shown = new List<int>();
        readonly Func<int, float> _rest;
        readonly Func<int, ParamInfo> _info;
        readonly Action<int, float, float, float> _show;

        /// <param name="show">Shows a parameter's reach, normalised: where it is now, the lowest and the highest; NaN for none.</param>
        public SharedReach(int parameters, Func<int, float> rest, Func<int, ParamInfo> info, Action<int, float, float, float> show)
        {
            _now = new float[parameters];
            _low = new float[parameters];
            _high = new float[parameters];
            _octaves = new bool[parameters];
            _marked = new bool[parameters];
            _rest = rest;
            _info = info;
            _show = show;
        }

        public void Begin()
        {
            foreach (int p in _moved) _marked[p] = false;
            _moved.Clear();
        }

        /// <summary>A route that moves <paramref name="parameter"/> by <paramref name="whole"/> for a source of 1.</summary>
        /// <param name="source">The source's value now, times the scale's.</param>
        /// <param name="lowest">The least the source can be: -1 for a macro, 0 for the wheel. The most is 1.</param>
        public void Add(int parameter, float whole, bool octaves, float source, float lowest)
        {
            if (!_marked[parameter])
            {
                _marked[parameter] = true;
                _moved.Add(parameter);
                _now[parameter] = _low[parameter] = _high[parameter] = 0f;
            }
            _octaves[parameter] = octaves;
            _now[parameter] += whole * source;
            _low[parameter] += Mathf.Min(whole, whole * lowest);
            _high[parameter] += Mathf.Max(whole, whole * lowest);
        }

        public void End()
        {
            foreach (int p in _shown)
                if (!_marked[p]) _show(p, float.NaN, float.NaN, float.NaN);
            _shown.Clear();
            foreach (int p in _moved)
            {
                ParamInfo info = _info(p);
                float rest = _rest(p);
                _show(p, At(info, p, rest, _now[p]), At(info, p, rest, _low[p]), At(info, p, rest, _high[p]));
                _shown.Add(p);
            }
        }

        float At(in ParamInfo info, int p, float rest, float amount) =>
            info.ToNormalised(_octaves[p] ? rest * Mathf.Pow(2f, amount) : rest + amount);
    }
}
