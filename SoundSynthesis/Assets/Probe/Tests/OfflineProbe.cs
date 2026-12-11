// SPDX-License-Identifier: MIT

using System;
using Sonosthesia.Sound.Dsp;
using Unity.Burst;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace Sonosthesia.Sound.Probe.Tests
{
    /// <summary>Renders the probe generator offline under a manual control context.</summary>
    public static class OfflineProbe
    {
        /// <param name="configure">Applied to the generator component before the instance is created.</param>
        /// <param name="inspect">Called with the manual context and the instance after rendering, before destruction.</param>
        public static float[] Render(float frequency, float gainDb, int sampleRate, int frames, int blockSize,
            Action<ProbeGenerator> configure = null, Action<ControlContext, GeneratorInstance> inspect = null)
        {
            var go = new GameObject("OfflineProbe");
            try
            {
                var probe = go.AddComponent<ProbeGenerator>();
                probe.frequency = frequency;
                probe.gainDb = gainDb;
                configure?.Invoke(probe);
                var format = new AudioFormat(AudioSpeakerMode.Mono, sampleRate, blockSize);
                ControlContext.Manual manual = ControlContext.CreateManualControlContext(format);
                try
                {
                    GeneratorInstance instance = probe.CreateInstance(manual.context, null, default);
                    manual.Update();
                    var output = new float[frames];
                    var block = new float[blockSize];
                    var mix = new float[blockSize * format.channelCount];
                    ulong tick = 0;
                    for (int offset = 0; offset < frames; offset += blockSize)
                    {
                        RealtimeContext? realtime = manual.BeginMix(tick);
                        if (!realtime.HasValue) throw new InvalidOperationException("BeginMix returned no context");
                        Array.Clear(block, 0, block.Length);
                        var buffer = new ChannelBuffer(block, 1);
                        GeneratorInstance.Result result = realtime.Value.Process(instance, buffer, default);
                        if (result.processedFrames != blockSize)
                            throw new InvalidOperationException($"processed {result.processedFrames} of {blockSize}");
                        manual.EndMix(new ChannelBuffer(mix, format.channelCount));
                        manual.Update();
                        int n = Math.Min(blockSize, frames - offset);
                        Array.Copy(block, 0, output, offset, n);
                        tick += (ulong)blockSize;
                    }
                    inspect?.Invoke(manual.context, instance);
                    manual.context.Destroy(instance);
                    manual.Update();
                    return output;
                }
                finally
                {
                    manual.Dispose();
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }

    /// <summary>The M1 oscillator called directly, compiled by Burst like the probe's real-time part.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public static unsafe class DirectSine
    {
        [BurstCompile(CompileSynchronously = true)]
        public static void Render(float* output, int frames, float sampleRate, float frequency, float gain)
        {
            var oscillator = new SineOscillator();
            oscillator.Init(sampleRate);
            oscillator.SetFrequency(frequency);
            for (int i = 0; i < frames; i++)
                output[i] = oscillator.Next() * gain;
        }

        /// <summary>The same loop without Burst.</summary>
        public static void RenderManaged(float* output, int frames, float sampleRate, float frequency, float gain)
        {
            var oscillator = new SineOscillator();
            oscillator.Init(sampleRate);
            oscillator.SetFrequency(frequency);
            for (int i = 0; i < frames; i++)
                output[i] = oscillator.Next() * gain;
        }
    }
}
