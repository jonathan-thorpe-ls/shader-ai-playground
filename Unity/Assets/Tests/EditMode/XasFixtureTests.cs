using System.Linq;
using NUnit.Framework;
using Sonosthesia.Signals.Xas;
using Sonosthesia.Xas;
using UnityEditor;

namespace Sonosthesia.ControlSignals.SceneTests
{
    /// <summary>
    /// What the two analyses the demo scenes play hold. <c>XasFixtures</c> writes them when a scene
    /// is built: change both together.
    /// </summary>
    public sealed class XasFixtureTests
    {
        internal const string SyntheticPath = "Assets/Scenes/ControlSignals/Phase1/Synthetic.xas";
        internal const string PulsePath = "Assets/Scenes/ControlSignals/Phase4/PulseEnvelopes.xas";

        internal static Xas2File Load(string path)
        {
            var analysis = AssetDatabase.LoadAssetAtPath<Xas2Analysis>(path);
            Assert.That(analysis, Is.Not.Null, $"{path} is missing; run the builder of its scene");
            Assert.That(analysis.IsValid, Is.True, analysis.Error);
            return analysis.File;
        }

        [Test]
        public void Synthetic_RisesEvenlyWithPeaksInEveryChannel()
        {
            Xas2File file = Load(SyntheticPath);
            Xas2Component rms = file.GetComponent("mix.rms"), lows = file.GetComponent("mix.lows");
            Xas2Events peaks = file.GetEvents("mix.peaks");

            Assert.That(file.Duration, Is.EqualTo(187 * 512 / 48000.0).Within(1e-9));
            Assert.That(rms.Sample(0), Is.EqualTo(-40).Within(1e-3));
            Assert.That(rms.Sample(file.Duration / 2), Is.EqualTo(-30).Within(1e-3));
            Assert.That(rms.Sample(file.Duration), Is.EqualTo(-20).Within(1e-3));
            Assert.That(lows.Sample(file.Duration), Is.EqualTo(-20).Within(1e-3));
            Assert.That(peaks.Count, Is.EqualTo(16));
            Assert.That(peaks.Info.Channels, Is.EqualTo(new[] { "main", "lows", "mids", "highs" }));
            for (int channel = 0; channel < 4; channel++)
                Assert.That(peaks.Channel.Count(value => value == channel), Is.EqualTo(4), peaks.Info.Channels[channel]);
            Assert.That(peaks.Start[0], Is.EqualTo(0.3).Within(1e-4));
            Assert.That(peaks.Start[4], Is.EqualTo(0.7).Within(1e-4));
        }

        [Test]
        public void Pulses_HoldTheSequenceTheEnvelopesNeed()
        {
            Xas2File file = Load(PulsePath);
            Xas2Events peaks = file.GetEvents("mix.peaks");
            float[] strength = peaks.Attributes[peaks.Info.AttributeIndex("strength")];
            float[] magnitude = peaks.Attributes[peaks.Info.AttributeIndex("magnitude")];

            Assert.That(file.Duration, Is.EqualTo(8).Within(1e-4));
            Assert.That(peaks.Count, Is.EqualTo(12));
            Assert.That(peaks.Channel, Has.All.EqualTo(0), "the main channel only");
            Assert.That(peaks.Start[0], Is.Zero, "a peak at the very start");
            Assert.That(peaks.Start[1], Is.EqualTo(0.5).Within(1e-4));
            Assert.That(strength[1], Is.EqualTo(1f).Within(1e-4f));
            Assert.That(magnitude[3], Is.EqualTo(1.2f).Within(1e-4f));
            Assert.That(peaks.Duration[3], Is.EqualTo(0.4).Within(1e-4));
            Assert.That(peaks.Start[4], Is.EqualTo(2.7).Within(1e-4).And.LessThan(peaks.End(3)), "one starts inside another");
            Assert.That(peaks.Start[6], Is.EqualTo(3.45).Within(1e-4));
            Assert.That(peaks.Start[11], Is.EqualTo(7.25).Within(1e-4));
        }

        [Test]
        public void Pulses_RmsCrossesTheThreshold()
        {
            Xas2Component rms = Load(PulsePath).GetComponent("mix.rms");

            Assert.That(rms.Sample(1), Is.EqualTo(-20).Within(0.1));
            Assert.That(rms.Sample(3), Is.EqualTo(-45).Within(0.1));
            Assert.That(rms.Sample(3.9), Is.LessThan(-32.5));
            Assert.That(rms.Sample(4.1), Is.GreaterThan(-32.5));
        }
    }
}
