// SPDX-License-Identifier: MIT

using System;
using NUnit.Framework;

namespace Sonosthesia.Sound.UI.Tests
{
    /// <summary>Scope trigger, meter ballistics and voice lamps (phase 2 plan M6).</summary>
    public class MonitorControlTests
    {
        static float[] Sine(int count, double cyclesPerSample, double phase)
        {
            var s = new float[count];
            for (int i = 0; i < count; i++) s[i] = (float)Math.Sin(2 * Math.PI * (i * cyclesPerSample + phase));
            return s;
        }

        [Test]
        public void ScopeStartsAtTheLatestRisingZeroCrossingThatLeavesAWindow()
        {
            // 100 samples per cycle, starting 0.255 cycle in: rising crossings between 74 and 75, 174 and 175...
            float[] s = Sine(1000, 0.01, 0.255);
            int trigger = Scope.TriggerIndex(s, s.Length, 300);
            Assert.That(trigger, Is.EqualTo(675));
            Assert.That(s[trigger - 1], Is.LessThan(0f));
            Assert.That(s[trigger], Is.GreaterThanOrEqualTo(0f));

            var scope = new Scope { windowSamples = 300 };
            scope.SetSamples(s, s.Length);
            Assert.That((scope.DrawStart, scope.DrawCount), Is.EqualTo((675, 300)));
            s[0] = 99f;
            scope.SetSamples(s, 500);
            Assert.That(scope.DrawStart, Is.EqualTo(175), "only the samples given count");
        }

        [Test]
        public void ScopeWithoutACrossingDrawsTheLatestSamples()
        {
            var flat = new float[600];
            for (int i = 0; i < flat.Length; i++) flat[i] = 0.5f;
            Assert.That(Scope.TriggerIndex(flat, flat.Length, 256), Is.EqualTo(-1));
            var scope = new Scope { windowSamples = 256 };
            scope.SetSamples(flat, flat.Length);
            Assert.That((scope.DrawStart, scope.DrawCount), Is.EqualTo((344, 256)));
            scope.SetSamples(flat, 100);
            Assert.That((scope.DrawStart, scope.DrawCount), Is.EqualTo((0, 100)), "fewer samples than the window");
            scope.SetSamples(null, 10);
            Assert.That(scope.DrawCount, Is.Zero);
        }

        [Test]
        public void MeterRisesAtOnceFallsAtItsRateAndHolds()
        {
            var m = new MeterModel();
            m.Feed(0.5f, 0.25f, 0, 0.016f);
            float half = 20f * (float)Math.Log10(0.5);
            Assert.That(m.LevelDb(0), Is.EqualTo(half).Within(1e-4f));
            Assert.That(m.LevelDb(1), Is.EqualTo(20f * (float)Math.Log10(0.25)).Within(1e-4f));
            Assert.That(m.HoldDb(0), Is.EqualTo(half).Within(1e-4f));

            m.Feed(0f, 0f, 0, 0.5f);
            Assert.That(m.LevelDb(0), Is.EqualTo(half - 12f).Within(1e-4f), "24 dB/s for 0.5 s");
            Assert.That(m.HoldDb(0), Is.EqualTo(half).Within(1e-4f), "the hold stays");
            m.Feed(0f, 0f, 0, 1.1f);
            Assert.That(m.HoldDb(0), Is.LessThan(half), "after 1.5 s the hold falls");
            Assert.That(m.HoldDb(0), Is.GreaterThanOrEqualTo(m.LevelDb(0)));
            for (int i = 0; i < 20; i++) m.Feed(0f, 0f, 0, 0.5f);
            Assert.That((m.LevelDb(0), m.HoldDb(0)), Is.EqualTo((MeterModel.FloorDb, MeterModel.FloorDb)));
            Assert.That(m.Clip, Is.False);
        }

        [Test]
        public void ClipLampLatchesUntilReset()
        {
            var m = new MeterModel();
            m.Feed(0.1f, 0.1f, 40, 0.016f);
            Assert.That(m.Clip, Is.False, "the first feed learns the count");
            m.Feed(0.1f, 0.1f, 40, 0.016f);
            Assert.That(m.Clip, Is.False);
            m.Feed(0.1f, 0.1f, 41, 0.016f);
            Assert.That(m.Clip, Is.True, "the clamp count rose");
            m.Feed(0.1f, 0.1f, 41, 0.016f);
            Assert.That(m.Clip, Is.True, "it stays lit");
            m.ResetClip();
            Assert.That(m.Clip, Is.False);
            m.Feed(1f, 0.1f, 41, 0.016f);
            Assert.That(m.Clip, Is.True, "a full-scale peak");
            Assert.That(MeterModel.Position(0f), Is.EqualTo(1f));
            Assert.That(MeterModel.Position(-30f), Is.EqualTo(0.5f));
            Assert.That(MeterModel.Position(-90f), Is.Zero);
        }

        [Test]
        public void VoiceLampsBrightnessFollowsStateAndLevel()
        {
            Assert.That(VoiceLamps.Brightness(VoiceLampState.Free, 1f), Is.Zero);
            Assert.That(VoiceLamps.Brightness(VoiceLampState.Sounding, 0f), Is.EqualTo(VoiceLamps.MinimumBrightness));
            Assert.That(VoiceLamps.Brightness(VoiceLampState.Sounding, 1f), Is.EqualTo(1f));
            Assert.That(VoiceLamps.Brightness(VoiceLampState.Released, 0.5f), Is.EqualTo(0.65f).Within(1e-6f));
            Assert.That(VoiceLamps.Brightness(VoiceLampState.Stolen, 0f), Is.EqualTo(1f));

            var lamps = new VoiceLamps { count = 4 };
            lamps.SetLamp(2, VoiceLampState.Sounding, 2f);
            lamps.SetLamp(9, VoiceLampState.Stolen, 1f);
            Assert.That((lamps.State(2), lamps.Level(2)), Is.EqualTo((VoiceLampState.Sounding, 1f)));
            Assert.That(lamps.State(0), Is.EqualTo(VoiceLampState.Free));
        }
    }
}
