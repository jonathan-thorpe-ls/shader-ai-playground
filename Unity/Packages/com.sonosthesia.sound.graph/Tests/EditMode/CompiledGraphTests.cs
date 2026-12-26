// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M3), after CompiledEngineTests of the sound package.

using NUnit.Framework;
using Unity.Burst;

namespace Sonosthesia.Sound.Graph.Tests
{
    /// <summary>The graph's engine is really compiled: what Burst refuses runs as managed code, right and twenty times as dear.</summary>
    public unsafe class CompiledGraphTests
    {
        delegate void Engine(GraphEngine* engine, float* left, float* right, int frames);
        delegate void Player(GraphPlayer* player, float* left, float* right, int frames);

        static void IsCompiled<T>(T method) where T : class
        {
            FunctionPointer<T> compiled = default;
            Assert.DoesNotThrow(() => compiled = BurstCompiler.CompileFunctionPointer(method));
            Assert.That(compiled.IsCreated, Is.True);
        }

        [Test] public void TheEngineIs() => IsCompiled<Engine>(GraphEngineBurst.Render);
        [Test] public void ThePlayerIs() => IsCompiled<Player>(GraphPlayerBurst.Render);
    }
}
