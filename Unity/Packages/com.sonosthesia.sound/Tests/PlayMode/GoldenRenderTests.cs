// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Tests;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// Phase 2 rule 1 (plan §3, M10): with every new feature at its neutral setting the output is
    /// bit-identical to phase 1. The hashes were recorded from the phase 1 engine on 2026-12-13,
    /// before any stage C change, on x64 Windows; they pass on arm64 macOS too (phase 7). They are tied
    /// to the Burst version: if a Burst or Unity upgrade changes them while every other test passes, record
    /// them again from the commit before the change, not from the changed engine.
    /// </summary>
    [NoAutoStaticsCleanup]
    public unsafe class GoldenRenderTests
    {
        const int Sr = 48000;

        /// <summary>FNV-1a over the bits of every sample.</summary>
        public static ulong Hash(float[] samples)
        {
            ulong h = 14695981039346656037UL;
            foreach (float s in samples)
            {
                uint bits = (uint)BitConverter.SingleToInt32Bits(s);
                for (int b = 0; b < 4; b++)
                {
                    h ^= (bits >> (8 * b)) & 0xFF;
                    h *= 1099511628211UL;
                }
            }
            return h;
        }

        static List<SynthEvent> SequenceInputEvents()
        {
            var go = new GameObject("Sequence");
            go.SetActive(false);
            try { return SynthPatchTests.LoopEvents(go.AddComponent<SequenceSynthInput>(), Sr); }
            finally { Object.DestroyImmediate(go); }
        }

        /// <summary>Renders both channels; the golden values are the phase 1 mono signal, which each channel must equal at centre pan.</summary>
        public static (float[] left, float[] right) RenderStereo(List<SynthEvent> events, int frames, int hostBlock = 256) =>
            OfflineRenderer.RenderStereo(events, frames, hostBlock);

        static void AssertGolden(string what, float[] samples, ulong hash, (int frame, float value)[] probes)
        {
            foreach (var (frame, value) in probes)
                Assert.That(BitConverter.SingleToInt32Bits(samples[frame]), Is.EqualTo(BitConverter.SingleToInt32Bits(value)),
                    $"{what}: sample {frame} is {samples[frame]:R}, golden {value:R}");
            Assert.That(Hash(samples), Is.EqualTo(hash), $"{what}: rendered {Describe(samples)}");
        }

        static readonly int[] ProbeFrames = { 1000, 30017, 61111, 99999, 150500, 200001 };

        static string Describe(float[] s)
        {
            var parts = new List<string>();
            foreach (int f in ProbeFrames) if (f < s.Length) parts.Add(FormattableString.Invariant($"({f}, {s[f]:R}f)"));
            return $"0x{Hash(s):X16}UL, {{ {string.Join(", ", parts)} }}";
        }

        // Recorded on 2026-12-13 from commit ebb8bdf (the phase 1 engine), Burst 2.0.0 as resolved in 6000.7.0f1, x64 Windows:
        // engine 0x706442A4928C0968UL, input 0xED8137506AA64ACCUL. Recorded again on 2026-12-16 for phase 3, M11 (the spare
        // slot: a note started at full polyphony no longer waits 5 ms for the stolen note's fade), after
        // CompareWithSavedRenders showed both sequences bit-identical up to their first steal (engine frame 150195; input
        // frame 144000, first difference 144001). Probes at 150500 and 200001 changed; the earlier ones did not.
        // M11's values: engine 0x94A2450217381DF0UL, input 0x9C1D4C12C2DCF246UL. Recorded again on 2026-12-16 for phase 3,
        // M13 (the four-sample PolyBLEP on saw and pulse): every note changes from its first step; CompareWithSavedRenders
        // gave a largest difference of 3.097E-002 (engine, frame 28744) and 3.636E-003 (input, frame 104074).
        const ulong EngineSequenceHash = 0x9A0782B2ECF69C2AUL;
        static readonly (int, float)[] EngineSequenceProbes =
            { (1000, -0.028754456f), (30017, -0.0351537168f), (61111, -0.0575534254f), (99999, -0.04878597f), (150500, -0.0610070154f), (200001, -0.189135715f) };
        const ulong InputSequenceHash = 0xD8C41194C7063C93UL;
        static readonly (int, float)[] InputSequenceProbes =
            { (1000, -0.0818809345f), (30017, -0.200099379f), (61111, -0.1581862f), (99999, 0.0125603406f), (150500, 0.110701539f), (200001, 0f) };

        // ---------------------------------------------------------------- rule 4 of the phase 3 plan

        /// <summary>Where <see cref="SaveRenders"/> writes and <see cref="CompareWithSavedRenders"/> reads (the project's Temp folder).</summary>
        const string SavedFolder = "Temp/SoundGolden";

        static IEnumerable<(string name, List<SynthEvent> events, int frames)> GoldenCases()
        {
            yield return ("engine", SubtractiveSynthTests.Sequence(), 5 * Sr);
            yield return ("input", SequenceInputEvents(), Sr * 9 / 2);
        }

        static void Save(string path, float[] samples)
        {
            var bytes = new byte[samples.Length * 4];
            Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
            System.IO.File.WriteAllBytes(path, bytes);
        }

        static float[] Load(string path)
        {
            byte[] bytes = System.IO.File.ReadAllBytes(path);
            var samples = new float[bytes.Length / 4];
            Buffer.BlockCopy(bytes, 0, samples, 0, bytes.Length);
            return samples;
        }

        /// <summary>
        /// Before an engine change that alters the golden renders (phase 3 plan §3, rule 4): saves
        /// both golden sequences as rendered by the current engine.
        /// </summary>
        [Test, Explicit, Category("SoundGolden")]
        public void SaveRenders()
        {
            System.IO.Directory.CreateDirectory(SavedFolder);
            foreach (var (name, events, frames) in GoldenCases())
            {
                var (left, right) = RenderStereo(events, frames);
                Save($"{SavedFolder}/{name}-left.f32", left);
                Save($"{SavedFolder}/{name}-right.f32", right);
                Debug.Log($"Golden saved: {name}, {Describe(left)}");
            }
        }

        /// <summary>
        /// After the change: where the current engine first differs from the saved renders, the
        /// largest difference, and the engine's first steal at full polyphony (frame, or -1).
        /// Logged only (M13, M14: the change touches every note).
        /// </summary>
        [Test, Explicit, Category("SoundGolden")]
        public void CompareWithSavedRenders() => Compare(false);

        /// <summary>As <see cref="CompareWithSavedRenders"/>, and no difference before the first steal (M11).</summary>
        [Test, Explicit, Category("SoundGolden")]
        public void CompareWithSavedRendersFromTheFirstSteal() => Compare(true);

        void Compare(bool fromFirstSteal)
        {
            foreach (var (name, events, frames) in GoldenCases())
            {
                SubtractiveSynth* synth = SubtractiveSynth.Create(Sr);
                long firstSteal;
                var left = new float[frames];
                var right = new float[frames];
                try
                {
                    fixed (float* l = left)
                    fixed (float* r = right)
                        OfflineRenderer.RenderStereo(synth, events, l, r, frames, 256);
                    firstSteal = synth->FirstStealFrame;
                }
                finally { SubtractiveSynth.Destroy(synth); }
                foreach (var (channel, now) in new[] { ("left", left), ("right", right) })
                {
                    float[] before = Load($"{SavedFolder}/{name}-{channel}.f32");
                    int first = -1;
                    double largest = 0;
                    int at = -1;
                    for (int i = 0; i < Math.Min(before.Length, now.Length); i++)
                    {
                        if (BitConverter.SingleToInt32Bits(before[i]) == BitConverter.SingleToInt32Bits(now[i])) continue;
                        if (first < 0) first = i;
                        double d = Math.Abs(before[i] - now[i]);
                        if (d > largest) { largest = d; at = i; }
                    }
                    Debug.Log(FormattableString.Invariant($"Golden {name} {channel}: first difference at frame {first}, largest {largest:E3} at frame {at}; first steal at frame {firstSteal}; new {Describe(now)}"));
                    if (fromFirstSteal && first >= 0) Assert.That(first, Is.GreaterThanOrEqualTo(firstSteal), $"{name} {channel}: a difference before the first steal");
                }
            }
        }

        [Test]
        public void BlockInvarianceSequenceMatchesPhase1([Values(256, 37)] int hostBlock)
        {
            var (left, right) = RenderStereo(SubtractiveSynthTests.Sequence(), 5 * Sr, hostBlock);
            Debug.Log("Golden engine sequence: " + Describe(left));
            AssertGolden("left", left, EngineSequenceHash, EngineSequenceProbes);
            AssertGolden("right", right, EngineSequenceHash, EngineSequenceProbes);
        }

        // The scraped resonator (phase 5 plan §3, rule 3): four contacts streaming, strikes and a tune
        // ramp, two seconds, reverb 0.2, limiter off (OfflineRenderer's default). Same hash at host blocks of 256 and 37. Recorded on 2026-12-18 at phase 5's M0, from commit
        // 171e8cc (the resonator as phase 4 left it), Burst as resolved in 6000.7.0f1, x64 Windows.
        const ulong ResonatorHash = 0x97FCEE17B71B78E9UL;
        static readonly (int, float)[] ResonatorProbes = { (1000, -0.004119486f), (30017, 0.0144595f), (61111, -0.0290484577f) };

        /// <summary>The resonator's render of <see cref="ScrapedResonatorTests.Performance"/>, at a host block size.</summary>
        public static (float[] left, float[] right) RenderResonator(int hostBlock)
        {
            var events = new List<SynthEvent> { ResonatorEvents.Set(0, ResonatorParam.ReverbMix, 0.2f) };
            events.AddRange(ScrapedResonatorTests.Performance(2 * Sr));
            return OfflineRenderer.RenderResonator(events, 2 * Sr, hostBlock);
        }

        [Test]
        public void ResonatorMatchesPhase4([Values(256, 37)] int hostBlock)
        {
            var (left, right) = RenderResonator(hostBlock);
            Debug.Log("Golden resonator: left " + Describe(left) + "; right " + Describe(right));
            AssertGolden("resonator left", left, ResonatorHash, ResonatorProbes);
            Assert.That(Hash(right), Is.Not.EqualTo(Hash(left)), "the resonator is stereo");
        }

        // The wavetable synthesizer (phase 5 plan D13): WavetableSynthTests.Sequence (twelve notes with
        // steals, a position ramp, filter type and cutoff moves, a comb, a bend) over SequenceSetup
        // (two oscillators, sync warp, noise, unison 2 with position spread; from M7 every audio-rate
        // modulation, feedback and both inserts; from M8 modulators, routes, offsets and an expression; from M9 every effect and the EQ), tables Basics, Vowels
        // and Harmonic Sweep in slots 0 to 2, two seconds, master gain 0 dB, limiter off. Same hash
        // at host blocks of 256 and 37. Recorded at M6 (2026-12-18), Burst as resolved in
        // 6000.7.0f1, x64 Windows; recorded again at M7, M8 and M9 as the voice grows, then frozen.
        // M6's values: left 0xE6E1D6DE2B17E919UL, right 0x99B339B459FE73D8UL (the sequence is silent from about frame 50000).
        // M7 (2026-12-18): the setup gained every audio-rate modulation, feedback and both inserts, and the
        // sequence a position-modulation ramp, so the hash changed; M6's held until then, with the M7 code in.
        // M7's values: left 0x6FE32D7D3DA75E3AUL, right 0xA17006702C863EC5UL.
        // M8 (2026-12-18): the setup gained two modulators, envelope 1 and six routes (two scaled), and the
        // sequence offsets, an expression, a macro ramp and the mod wheel, so the hash changed; M7's held
        // with the M8 code in (no route, no offset). M8's values: left 0x084A1B6D3EC2F096UL, right 0x91E9696FF5C1440CUL.
        // M9 (2026-12-18): the setup gained every effect and the EQ, so the hash changed; M8's still holds
        // with them off (WavetableWithoutEffectsMatchesItsGolden). M9's values: left 0xC0EEA057D45431E1UL,
        // right 0xC333A526D829A893UL. **Frozen from M9 (plan D13): a change that needs a new hash stops and
        // asks the owner.**
        // Phase 7, M7 (2026-12-24), on the owner's word after hearing the pairs: Drive and Fold inserts run at twice the
        // rate and Sync is capped (M6), recorded on arm64 macOS. 47 of the 53 factory patches, which use neither nor the
        // triangle, rendered the same to the bit before and after. Right 0x46F0DB1AE8032174UL.
        const ulong WavetableHash = 0xB917648774699046UL;
        static readonly (int, float)[] WavetableProbes = { (1000, -0.170422167f), (30017, 1.85836411f), (61111, 0.185087129f) };

        /// <summary>
        /// The same render with chorus, delay, reverb and the EQ switched off has a golden of its own (M8's
        /// until phase 7): a change here is in the voice, one in the other alone is in the effects.
        /// </summary>
        [Test]
        public void WavetableWithoutEffectsMatchesItsGolden()
        {
            using (var bank = new WavetableTestBank("Basics", "Vowels", "Harmonic Sweep"))
            {
                WavetableSynthTests.Render r = WavetableSynthTests.Run(bank.Bank, WavetableEffectTests.NoEffects(WavetableSynthTests.SequenceSetup()),
                    WavetableSynthTests.Sequence(Sr), 2 * Sr);
                Debug.Log("Golden wavetable without effects: left " + Describe(r.left));
                AssertGolden("wavetable without effects", r.left, 0xFCE265227EE0B15CUL, new[] { (1000, -0.234546944f), (30017, 0.5746607f) });
            }
        }

        [Test]
        public void WavetableMatchesItsGolden([Values(256, 37)] int hostBlock)
        {
            using (var bank = new WavetableTestBank("Basics", "Vowels", "Harmonic Sweep"))
            {
                WavetableSynthTests.Render r = WavetableSynthTests.Run(bank.Bank, WavetableSynthTests.SequenceSetup(),
                    WavetableSynthTests.Sequence(Sr), 2 * Sr, hostBlock);
                Debug.Log("Golden wavetable: left " + Describe(r.left) + "; right " + Describe(r.right));
                AssertGolden("wavetable left", r.left, WavetableHash, WavetableProbes);
            }
        }

        [Test]
        public void SequenceInputMatchesPhase1()
        {
            var (left, right) = RenderStereo(SequenceInputEvents(), Sr * 9 / 2);
            Debug.Log("Golden input sequence: " + Describe(left));
            AssertGolden("left", left, InputSequenceHash, InputSequenceProbes);
            AssertGolden("right", right, InputSequenceHash, InputSequenceProbes);
        }
    }
}
