// SPDX-License-Identifier: MIT

using System;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>One table per instrument says what its parameters are: the engine's specs and the enum's names must be what it holds.</summary>
    public class ParamTableTests
    {
        public enum Instrument { Subtractive, Wavetable, Resonator }

        static (ParamTable table, Type parameters, Func<int, ParamSpec> spec) Of(Instrument instrument)
        {
            switch (instrument)
            {
                case Instrument.Subtractive: return (SubtractiveParameters.Table, typeof(SubtractiveParam), p => SubtractiveParameters.Spec((SubtractiveParam)p));
                case Instrument.Wavetable: return (WavetableParameters.Table, typeof(WavetableParam), p => WavetableParameters.Spec((WavetableParam)p));
                default: return (ResonatorParameters.Table, typeof(ResonatorParam), p => ResonatorParameters.Spec((ResonatorParam)p));
            }
        }

        [Test]
        public void HoldsEveryParameterUnderItsNameWithTheEnginesSpec([Values] Instrument instrument)
        {
            (ParamTable table, Type parameters, Func<int, ParamSpec> spec) = Of(instrument);
            Assert.That(table.Count, Is.EqualTo(Enum.GetValues(parameters).Length));
            for (int p = 0; p < table.Count; p++)
            {
                Assert.That(table[p].id, Is.EqualTo(Enum.GetName(parameters, p)));
                Assert.That(table[p].spec, Is.EqualTo(spec(p)));
                Assert.That(table.TryFind(table[p].id, out int found), Is.True);
                Assert.That(found, Is.EqualTo(p));
            }
        }

        [Test]
        public void FindsNothingUnderAnotherName([Values] Instrument instrument)
        {
            ParamTable table = Of(instrument).table;
            foreach (string id in new[] { null, "", "Nothing", table[0].id.ToLowerInvariant() })
            {
                Assert.That(table.TryFind(id, out int found), Is.False, id);
                Assert.That(found, Is.EqualTo(-1));
            }
        }
    }
}
