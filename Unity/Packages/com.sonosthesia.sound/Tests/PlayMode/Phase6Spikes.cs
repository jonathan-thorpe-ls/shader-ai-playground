// SPDX-License-Identifier: MIT
// Origin: written for this project (sound phase 6 plan §5.4: M1's spike S1).

using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Sound.Editor;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using D = Sonosthesia.Sound.Engine.WavetableDestination;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// Spike S1 (sound phase 6): what stage factors do to the factory wavetable patches. For each,
    /// envelope 4's structure (which segment is the attack, how many are decay, whether a release
    /// exists), and the attack and release measured on a held note at −3, 0 and +3 octaves of both
    /// factors. Explicit: about a minute. Written into Design.md.
    /// </summary>
    [Explicit, Category("P6Spike")]
    public class Phase6Spikes
    {
        const int Sr = PatchRenderer.SampleRate;
        const long Held = 2 * Sr;
        const int Frames = 14 * Sr;

        static string Inv(FormattableString s) => FormattableString.Invariant(s);

        WavetableSet _set;

        [OneTimeSetUp]
        public void LoadSet() => _set = FactoryWavetables.CreateInMemory();

        [OneTimeTearDown]
        public void FreeSet()
        {
            if (_set != null) Object.DestroyImmediate(_set);
        }

        static string Structure(float[] v, out bool hasRelease)
        {
            int points = (int)v[(int)WavetableParameters.EnvelopeBase(3)];
            // The parameters count from 1, 0 for none (as the voice reads them).
            int sustain = (int)v[(int)WavetableParam.Env4Sustain] - 1;
            int loopStart = (int)v[(int)WavetableParam.Env4LoopStart] - 1, loopEnd = (int)v[(int)WavetableParam.Env4LoopEnd] - 1;
            bool looped = loopStart >= 0 && loopEnd > loopStart && loopEnd < points;
            bool sustained = sustain >= 0 && sustain < points;
            hasRelease = (sustained || looped) && points > Math.Max(sustained ? sustain : 0, looped ? loopEnd : 0) + 1;
            var b = new StringBuilder();
            b.Append(Inv($"{points} points"));
            for (int p = 1; p < points; p++)
            {
                int t = (int)WavetableParameters.PointTime(3, p);
                b.Append(Inv($" {(p == 1 ? "A" : sustained && p > sustain || looped && !sustained && p > loopEnd ? "R" : "D")}{v[t] * 1000:F0}ms"));
            }
            b.Append(sustained ? Inv($", sustain at point {sustain}") : ", no sustain");
            if (looped) b.Append(Inv($", loop {loopStart}-{loopEnd}"));
            return b.ToString();
        }

        SoundDescription Render(SynthPatch patch, float octaves)
        {
            var events = new List<SynthEvent> { SynthEvent.NoteOn(0, 1, 57f, 0.9f) };
            if (octaves != 0f)
            {
                events.Add(WavetableEvents.Voice(0, 1, D.Env4Attack, octaves, 0));
                events.Add(WavetableEvents.Voice(0, 1, D.Env4Release, octaves, 0));
            }
            events.Add(SynthEvent.NoteOff(Held, 1));
            var notes = new[] { new PhraseNote(1, 0, Held, 57f, 0.9f) };
            return PatchRenderer.Wavetable(patch, _set, "S1", events, Frames, notes).description;
        }

        [Test]
        public void S1_FactorsOnTheFactoryWavetablePatches()
        {
            var lines = new List<string>();
            int patches = 0, attacksFollow = 0, attacksMeasured = 0, releasesFollow = 0, releasesMeasured = 0;
            long nonFinite = 0;
            foreach (var (_, patch) in FactoryWavetables.FactoryPatches(SynthPatch.WavetableInstrument))
            {
                patches++;
                float[] v = patch.ResolveWavetable(_set, out _, out _);
                string structure = Structure(v, out bool hasRelease);
                SoundDescription down = Render(patch, -3f), plain = Render(patch, 0f), up = Render(patch, 3f);
                nonFinite += down.nonFinite + plain.nonFinite + up.nonFinite;
                lines.Add(Inv($"{patch.name} [{patch.Category}] {structure}: attack {down.attackMs:F0} / {plain.attackMs:F0} / {up.attackMs:F0} ms, release {down.releaseMs:F0} / {plain.releaseMs:F0} / {up.releaseMs:F0} ms (-3 / 0 / +3 octaves)"));
                // An attack long enough to measure (over 20 ms) should follow the factor: shorter down, longer up.
                if (plain.attackMs > 20)
                {
                    attacksMeasured++;
                    if (down.attackMs < plain.attackMs && up.attackMs > plain.attackMs) attacksFollow++;
                }
                if (hasRelease && plain.releaseMs > 20 && down.releaseMs > 0 && up.releaseMs > 0)
                {
                    releasesMeasured++;
                    if (down.releaseMs < plain.releaseMs && up.releaseMs > plain.releaseMs) releasesFollow++;
                }
            }
            lines.Insert(0, Inv($"P6 S1: {patches} factory wavetable patches; attacks over 20 ms that follow the factor both ways {attacksFollow} of {attacksMeasured}; releases {releasesFollow} of {releasesMeasured}"));
            foreach (string l in lines) Debug.Log("P6 S1 " + l);
            Assert.That(patches, Is.EqualTo(32));
            Assert.That(nonFinite, Is.Zero);
        }
    }
}
