// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8, M12).

using NUnit.Framework;
using Sonosthesia.Sound.Engine;
using Unity.Burst;

namespace Sonosthesia.Sound.Tests
{
    /// <summary>
    /// Every instrument is really compiled. When Burst refuses something an instrument reaches, it
    /// writes an error to the log and the managed code runs in its place: the sound is right, at
    /// twenty times the cost, and no other test fails (phase 8, M12).
    /// </summary>
    public unsafe class CompiledEngineTests
    {
        delegate void Subtractive(SubtractiveSynth* synth, float* left, float* right, int frames);
        delegate void Wavetable(WavetableSynth* synth, float* left, float* right, int frames);
        delegate void SemiModular(SemiModularSynth* synth, float* left, float* right, int frames);
        delegate void Resonator(ScrapedResonator* resonator, float* left, float* right, int frames);
        delegate void Effects(EffectChain* chain, float* left, float* right, int frames);

        static void IsCompiled<T>(T method) where T : class
        {
            // Throws when Burst cannot compile it.
            FunctionPointer<T> compiled = default;
            Assert.DoesNotThrow(() => compiled = BurstCompiler.CompileFunctionPointer(method));
            Assert.That(compiled.IsCreated, Is.True);
        }

        [Test] public void TheSubtractiveSynthIs() => IsCompiled<Subtractive>(SubtractiveSynthBurst.RenderStereo);
        [Test] public void TheWavetableSynthIs() => IsCompiled<Wavetable>(WavetableSynthBurst.RenderStereo);
        [Test] public void TheSemiModularSynthIs() => IsCompiled<SemiModular>(SemiModularSynthBurst.RenderStereo);
        [Test] public void TheResonatorIs() => IsCompiled<Resonator>(ScrapedResonatorBurst.RenderStereo);
        [Test] public void TheEffectsAre() => IsCompiled<Effects>(EffectChainBurst.Process);
    }
}
