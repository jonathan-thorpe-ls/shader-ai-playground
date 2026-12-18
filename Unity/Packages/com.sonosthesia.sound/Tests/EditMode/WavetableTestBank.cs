// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.6, M6).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// Factory tables built from their recipes into native memory, in bank slots in the order
    /// named, for the wavetable synthesizer's tests (phase 5, M6). Dispose it: each table holds
    /// about 2.9 MB.
    /// </summary>
    public sealed class WavetableTestBank : IDisposable
    {
        readonly List<WavetableOscillatorTests.Table> _tables = new List<WavetableOscillatorTests.Table>();

        public readonly WavetableDescriptor[] Bank;

        public WavetableTestBank(params string[] names)
        {
            var recipes = new Dictionary<string, WavetableRecipe>();
            foreach (var (_, recipe) in WavetableBuilderTests.FactoryRecipes()) recipes[recipe.name] = recipe;
            Bank = new WavetableDescriptor[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                var table = new WavetableOscillatorTests.Table(names[i], WavetableGenerators.Build(recipes[names[i]]));
                _tables.Add(table);
                Bank[i] = table.descriptor;
            }
        }

        public void Dispose()
        {
            foreach (var t in _tables) t.Dispose();
            _tables.Clear();
        }
    }
}
