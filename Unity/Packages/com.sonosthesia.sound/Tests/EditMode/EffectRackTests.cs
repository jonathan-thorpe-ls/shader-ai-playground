// SPDX-License-Identifier: MIT

using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>The effect rack finds its parameters by their place after <c>ChorusOn</c>, so both instruments must list them in its order.</summary>
    [NoAutoStaticsCleanup]
    public class EffectRackTests
    {
        static readonly (string name, int offset)[] Order =
        {
            (nameof(EffectRack.ChorusOn), EffectRack.ChorusOn), (nameof(EffectRack.ChorusRateHz), EffectRack.ChorusRateHz),
            (nameof(EffectRack.ChorusDepth), EffectRack.ChorusDepth), (nameof(EffectRack.ChorusMix), EffectRack.ChorusMix),
            (nameof(EffectRack.DelayOn), EffectRack.DelayOn), (nameof(EffectRack.DelayTimeSeconds), EffectRack.DelayTimeSeconds),
            (nameof(EffectRack.DelayFeedback), EffectRack.DelayFeedback), (nameof(EffectRack.DelayMix), EffectRack.DelayMix),
            (nameof(EffectRack.ReverbOn), EffectRack.ReverbOn), (nameof(EffectRack.ReverbDecaySeconds), EffectRack.ReverbDecaySeconds),
            (nameof(EffectRack.ReverbDamping), EffectRack.ReverbDamping), (nameof(EffectRack.ReverbMix), EffectRack.ReverbMix),
        };

        [Test]
        public void TheSubtractiveSynthListsThemInTheRacksOrder()
        {
            foreach ((string name, int offset) in Order)
                Assert.That((SubtractiveParam.ChorusOn + offset).ToString(), Is.EqualTo(name));
        }

        [Test]
        public void TheWavetableSynthListsThemInTheRacksOrder()
        {
            foreach ((string name, int offset) in Order)
                Assert.That((WavetableParam.ChorusOn + offset).ToString(), Is.EqualTo(name));
        }
    }
}
