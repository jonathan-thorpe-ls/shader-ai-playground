// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.3, M5).

using Unity.Burst;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Audio;
using static UnityEngine.Audio.ProcessorInstance;

namespace Sonosthesia.Sound.Unity
{
    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct SoundEffectsRealtime : EffectInstance.IRealtime
    {
        internal EffectRealtimeCore effects;

        public void Update(UpdatedDataContext context, Pipe pipe) => effects.Update(context, pipe);

        public EffectInstance.Result Process(in RealtimeContext context, ChannelBuffer input, ChannelBuffer output, EffectInstance.Arguments args)
        {
            int frames = math.min(input.frameCount, output.frameCount), channelsIn = input.channelCount, channelsOut = output.channelCount;
            if (channelsIn == 0)
            {
                output.Clear();
                return default;
            }
            if (!effects.Ready)
            {
                for (int c = 0; c < channelsOut; c++)
                    for (int i = 0; i < frames; i++) output[c, i] = c < channelsIn ? input[c, i] : 0f;
                return default;
            }
            effects.Begin(context.dspTime, frames);
            float* left = effects.core.scratch;
            float* right = effects.core.scratchRight;
            for (int done = 0; done < frames;)
            {
                int n = math.min(SynthRealtimeCore.ScratchFrames, frames - done);
                for (int i = 0; i < n; i++)
                {
                    // What a source hands over that is not finite would stay in every line of the chain.
                    float l = input[0, done + i], r = channelsIn > 1 ? input[1, done + i] : l;
                    left[i] = math.isfinite(l) ? l : 0f;
                    right[i] = math.isfinite(r) ? r : 0f;
                }
                effects.Run(n);
                for (int i = 0; i < n; i++)
                {
                    float mid = 0.5f * (left[i] + right[i]);
                    if (channelsOut == 1) output[0, done + i] = mid;
                    else
                    {
                        output[0, done + i] = left[i];
                        output[1, done + i] = right[i];
                        for (int c = 2; c < channelsOut; c++) output[c, done + i] = c < channelsIn ? input[c, done + i] : 0f;
                    }
                    left[i] = mid;
                }
                effects.Meter(n);
                done += n;
            }
            effects.End(frames);
            return default;
        }
    }

    internal unsafe struct SoundEffectsControl : EffectInstance.IControl<SoundEffectsRealtime>
    {
        internal EffectControlCore effects;

        public void Configure(ControlContext context, ref SoundEffectsRealtime realtime, in AudioConfiguration configuration, out EffectInstance.Setup setup)
        {
            effects.Configure(ref realtime.effects, new AudioFormat(configuration));
            setup = default;
        }

        public void Update(ControlContext context, Pipe pipe) => effects.Update();
        public Response OnMessage(ControlContext context, Pipe pipe, Message message) => effects.OnMessage(context, pipe, message);
        public void Dispose(ControlContext context, ref SoundEffectsRealtime realtime) => effects.Dispose(ref realtime.effects);
    }

    /// <summary>
    /// Four effects in a row on the sound of the <see cref="AudioSource"/> beside it, whatever plays
    /// there: an instrument or a clip (phase 8 plan §5.3). With every slot off or empty and both gains
    /// at 0 dB the sound passes bit for bit.
    /// <para>
    /// The source hands it two channels, after its volume, its pan and its place (measured: Design
    /// §4.9): a compressor's threshold is against what is heard, and a tail stays where its sound was.
    /// It stops with its source, tail and all: use a <see cref="SoundSend"/> to a
    /// <see cref="SoundBus"/> for a tail that outlasts a clip. It runs after the effects above it on
    /// the same object. Switched off, it lets the sound pass.
    /// </para>
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    [AddComponentMenu("Sonosthesia/Sound/Sound Effects")]
    public sealed class SoundEffects : EffectHostBase, IAudioEffect
    {
        protected override ProcessorInstance Instance => Source.GetEffectInstance(this);

        public EffectInstance CreateInstance(ControlContext context, AudioFormat? nestedFormat, EffectInstance.CreationParameters creationParameters) =>
            context.AllocateEffect(new SoundEffectsRealtime(), new SoundEffectsControl { effects = BeginChain() }, nestedFormat, creationParameters);
    }
}
