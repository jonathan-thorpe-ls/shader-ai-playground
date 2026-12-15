// SPDX-License-Identifier: MIT

using System;
using System.Globalization;
using System.Threading;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using P = Sonosthesia.Sound.Engine.SubtractiveParam;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>Parameter metadata (phase 2 plan §7.1, M2).</summary>
    public class ParameterInfoTests
    {
        static P[] All() => (P[])Enum.GetValues(typeof(P));

        [Test]
        public void CountEqualsTheEnumNumberedWithoutGaps()
        {
            P[] all = All();
            Assert.That(all.Length, Is.EqualTo(SubtractiveParameters.Count));
            for (int i = 0; i < all.Length; i++) Assert.That((int)all[i], Is.EqualTo(i), $"{all[i]}");
        }

        [Test]
        public void EveryParameterHasMetadata()
        {
            foreach (P p in All())
            {
                ParamInfo info = SubtractiveParameters.Info(p);
                Assert.That(info.id, Is.EqualTo(p.ToString()));
                Assert.That(info.label, Is.Not.Null.And.Not.Empty, $"{p}");
                Assert.That(Enum.IsDefined(typeof(ParamGroup), info.group), $"{p}");
                Assert.That(info.spec.max, Is.GreaterThan(info.spec.min), $"{p}");
                Assert.That(info.spec.defaultValue, Is.InRange(info.spec.min, info.spec.max), $"{p}");
                if (info.taper == ParamTaper.Exponential) Assert.That(info.spec.min, Is.GreaterThan(0f), $"{p}");
                if (info.kind == ParamKind.Choice)
                {
                    Assert.That(info.spec.min, Is.EqualTo(0f), $"{p}");
                    Assert.That(info.choices, Has.Length.EqualTo((int)info.spec.max + 1), $"{p}");
                }
                Assert.That(SubtractiveParameters.TryParse(info.id, out P parsed) && parsed == p, $"{p}");
            }
        }

        [Test]
        public void OnlyPerformanceWheelsAreNotPersisted()
        {
            // Pitch bend and, since phase 2 stage D, the modulation wheel: a patch stores neither.
            foreach (P p in All())
                Assert.That(SubtractiveParameters.Info(p).persist, Is.EqualTo(p != P.PitchBendSemitones && p != P.ModWheel), $"{p}");
        }

        [Test]
        public void NormalisedMappingRoundTripsAndIsMonotonic()
        {
            foreach (P p in All())
            {
                ParamInfo info = SubtractiveParameters.Info(p);
                if (info.kind != ParamKind.Continuous)
                {
                    for (int v = (int)info.spec.min; v <= (int)info.spec.max; v++)
                    {
                        float t = info.ToNormalised(v);
                        Assert.That(info.FromNormalised(t), Is.EqualTo((float)v), $"{p} {v}");
                        if (v > info.spec.min) Assert.That(t, Is.GreaterThan(info.ToNormalised(v - 1)), $"{p} {v}");
                    }
                    continue;
                }
                float previous = float.NegativeInfinity;
                for (int i = 0; i <= 1000; i++)
                {
                    float t = i / 1000f;
                    float value = info.FromNormalised(t);
                    Assert.That(info.ToNormalised(value), Is.EqualTo(t).Within(1e-5f), $"{p} t {t}");
                    Assert.That(value, Is.GreaterThan(previous), $"{p} not increasing at t {t}");
                    previous = value;
                }
                Assert.That(info.FromNormalised(0f), Is.EqualTo(info.spec.min), $"{p}");
                Assert.That(info.FromNormalised(1f), Is.EqualTo(info.spec.max).Within(info.spec.max * 1e-6f), $"{p}");
                Assert.That(info.ToNormalised(info.spec.min - 1f), Is.EqualTo(0f), $"{p} below the range");
                Assert.That(info.ToNormalised(info.spec.max + 1f), Is.EqualTo(1f), $"{p} above the range");
            }
        }

        [Test]
        public void FormatUsesAPointWhateverTheCulture()
        {
            CultureInfo saved = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("fr-FR");
                string F(P p, float v) => SubtractiveParameters.Info(p).Format(v);
                Assert.That(F(P.CutoffHz, 4000f), Is.EqualTo("4.00 kHz"));
                Assert.That(F(P.CutoffHz, 12500f), Is.EqualTo("12.5 kHz"));
                Assert.That(F(P.CutoffHz, 440f), Is.EqualTo("440 Hz"));
                Assert.That(F(P.LfoRateHz, 5f), Is.EqualTo("5.00 Hz"));
                Assert.That(F(P.LfoRateHz, 12.5f), Is.EqualTo("12.5 Hz"));
                Assert.That(F(P.AmpDecay, 0.2f), Is.EqualTo("200 ms"));
                Assert.That(F(P.AmpAttack, 0.005f), Is.EqualTo("5.0 ms"));
                Assert.That(F(P.AmpRelease, 1.5f), Is.EqualTo("1.50 s"));
                Assert.That(F(P.MasterGainDb, -12f), Is.EqualTo("-12.0 dB"));
                Assert.That(F(P.Osc2DetuneCents, 5f), Is.EqualTo("+5 ct"));
                Assert.That(F(P.Osc2Semitones, -7f), Is.EqualTo("-7 st"));
                Assert.That(F(P.FilterEnvOctaves, 2.3f), Is.EqualTo("+2.3 oct"));
                Assert.That(F(P.PulseWidth, 0.5f), Is.EqualTo("50 %"));
                Assert.That(F(P.FilterType, 3f), Is.EqualTo("Ladder"));
                Assert.That(F(P.Osc1Shape, 1f), Is.EqualTo("Pulse"));
                foreach (P p in All())
                {
                    ParamInfo info = SubtractiveParameters.Info(p);
                    for (int i = 0; i <= 20; i++)
                        Assert.That(info.Format(info.FromNormalised(i / 20f)), Does.Not.Contain(","), $"{p}");
                }
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = saved;
            }
        }
    }
}
