// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// The parameters of one instrument, described once: what each is, its range, and its number by
    /// its id (the enum name, which patches store). Every instrument has one
    /// (<see cref="SubtractiveParameters.Table"/>, <see cref="WavetableParameters.Table"/>,
    /// <see cref="ResonatorParameters.Table"/>), so code that only needs a number and a name works for
    /// all of them. Control side only: the engines read the static <c>Spec</c>. The entries are
    /// shared, <see cref="ParamInfo.choices"/> with them: read them, do not write them.
    /// </summary>
    public sealed class ParamTable
    {
        readonly ParamInfo[] _infos;
        readonly Dictionary<string, int> _byId;

        public ParamTable(int count, Func<int, ParamInfo> describe)
        {
            _infos = new ParamInfo[count];
            _byId = new Dictionary<string, int>(count, StringComparer.Ordinal);
            for (int p = 0; p < count; p++)
            {
                _infos[p] = describe(p);
                _byId.Add(_infos[p].id, p);
            }
        }

        public int Count => _infos.Length;

        public ref readonly ParamInfo this[int parameter] => ref _infos[parameter];

        /// <summary>The number of the parameter whose <see cref="ParamInfo.id"/> is <paramref name="id"/> (ordinal, case-sensitive); -1 and false when there is none.</summary>
        public bool TryFind(string id, out int parameter)
        {
            if (id != null && _byId.TryGetValue(id, out parameter)) return true;
            parameter = -1;
            return false;
        }
    }
}
