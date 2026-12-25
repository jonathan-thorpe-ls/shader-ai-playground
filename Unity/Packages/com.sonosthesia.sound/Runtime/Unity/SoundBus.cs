// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.4, M6), in the form the spike S2 chose: a root output.

using Unity.Burst;
using Unity.Jobs;
using Unity.Mathematics;
using Sonosthesia.Sound.Engine;
using UnityEngine;
using UnityEngine.Audio;
using static UnityEngine.Audio.ProcessorInstance;

namespace Sonosthesia.Sound.Unity
{
    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct SoundBusRealtime : RootOutputInstance.IRealtime
    {
        internal EffectRealtimeCore effects;
        internal SendLink* link;

        public void Update(UpdatedDataContext context, Pipe pipe) => effects.Update(context, pipe);

        public JobHandle EarlyProcessing(in RealtimeContext context, Pipe pipe) => default;

        public void Process(in RealtimeContext context, Pipe pipe, JobHandle input) => input.Complete();

        /// <summary>After every source of the block (measured, Design §4.9): what they sent, through the chain, onto the output.</summary>
        public void EndProcessing(in RealtimeContext context, Pipe pipe, ChannelBuffer output)
        {
            if (link == null || !effects.Ready) return;
            int frames = output.frameCount, channels = output.channelCount;
            effects.Begin(context.dspTime, frames);
            float* left = effects.core.scratch;
            float* right = effects.core.scratchRight;
            for (int done = 0; done < frames;)
            {
                int n = math.min(SynthRealtimeCore.ScratchFrames, frames - done);
                for (int i = 0; i < n; i++) left[i] = right[i] = 0f;
                if (frames <= SendLink.MaxFrames)
                    for (int s = 0; s < SendLink.MaxSenders; s++)
                    {
                        if (!link->IsOf(s, context.dspTime)) continue;
                        float* l = link->Channel(s, 0) + done;
                        float* r = link->Channel(s, 1) + done;
                        for (int i = 0; i < n; i++)
                        {
                            left[i] += l[i];
                            right[i] += r[i];
                        }
                    }
                // With no effect in it there is nothing to add: the sources are heard already.
                bool heard = effects.Run(n);
                for (int i = 0; i < n; i++)
                {
                    float l = heard ? left[i] : 0f, r = heard ? right[i] : 0f, mid = 0.5f * (l + r);
                    if (channels == 1) output[0, done + i] += mid;
                    else if (channels > 1)
                    {
                        output[0, done + i] += l;
                        output[1, done + i] += r;
                    }
                    left[i] = mid;
                }
                effects.Meter(n);
                done += n;
            }
            effects.End(frames);
        }

        public void RemovedFromProcessing() { }
    }

    internal unsafe struct SoundBusControl : RootOutputInstance.IControl<SoundBusRealtime>
    {
        internal EffectControlCore effects;
        /// <summary>One reference to the bus's link, dropped in <see cref="Dispose"/>.</summary>
        internal SendLink* link;

        public JobHandle Configure(ControlContext context, ref SoundBusRealtime realtime, in AudioFormat format)
        {
            effects.Configure(ref realtime.effects, format);
            realtime.link = link;
            return default;
        }

        public void Update(ControlContext context, Pipe pipe) => effects.Update();
        public Response OnMessage(ControlContext context, Pipe pipe, Message message) => effects.OnMessage(context, pipe, message);

        public void Dispose(ControlContext context, ref SoundBusRealtime realtime)
        {
            realtime.link = null;
            effects.Dispose(ref realtime.effects);
            SendLink.Release(link);
            link = null;
        }
    }

    /// <summary>
    /// Four effects that several sources share (phase 8 plan §5.4): each has a
    /// <see cref="SoundSend"/> that names this bus, and the bus adds what its effects make of the
    /// sum to what is heard. It has no <see cref="AudioSource"/> and no place: it is a root output, which
    /// runs after every source of a block, so it hears them with no delay. It does not obey the
    /// listener's volume, and nothing on the listener hears it: it adds to the output itself.
    /// <para>
    /// The sources are heard already, so here an effect is best at a mix of 100 %, which is what a
    /// module put in a slot of a bus starts with: with less, the bus gives the dry sound a second
    /// time. An empty bus is silent.
    /// </para>
    /// </summary>
    [AddComponentMenu("Sonosthesia/Sound/Sound Bus")]
    public sealed class SoundBus : EffectHostBase
    {
        RootOutputInstance _instance;
        unsafe SendLink* _link;
#if UNITY_EDITOR
        [System.NonSerialized] bool _hooked;
#endif

        protected override ProcessorInstance Instance => _instance;

        protected override float StartMix(ModuleType module) => 1f;

        /// <summary>Where sources write what they send; made when first asked for.</summary>
        internal unsafe SendLink* Link => _link != null ? _link : _link = SendLink.Create();

        /// <summary>How many sources have a place in it.</summary>
        public unsafe int Senders => _link != null ? _link->Senders : 0;

        protected override void OnEnable()
        {
            base.OnEnable();
#if UNITY_EDITOR
            if (!_hooked) UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += LetGo;
            _hooked = true;
#endif
            AudioSettings.OnAudioConfigurationChanged += OnAudioConfigurationChanged;
            Begin();
        }

        unsafe void Begin()
        {
            if (ControlContext.builtIn.Exists(_instance)) return;
            SendLink* link = Link;
            SendLink.AddRef(link);
            _instance = ControlContext.builtIn.AllocateRootOutput(new SoundBusRealtime(), new SoundBusControl { effects = BeginChain(), link = link });
        }

        void End()
        {
            if (ControlContext.builtIn.Exists(_instance)) ControlContext.builtIn.Destroy(_instance);
            _instance = default;
        }

        protected override void OnDisable()
        {
            AudioSettings.OnAudioConfigurationChanged -= OnAudioConfigurationChanged;
            End();
            base.OnDisable();
        }

        /// <summary>A reset of the audio settings disposes every instance; a source plays again by itself, and a bus begins again here.</summary>
        void OnAudioConfigurationChanged(bool deviceWasChanged)
        {
            if (isActiveAndEnabled) Begin();
        }

        unsafe void LetGo()
        {
            End();
            SendLink.Release(_link);
            _link = null;
        }

        protected override void OnDestroy()
        {
#if UNITY_EDITOR
            if (_hooked) UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= LetGo;
            _hooked = false;
#endif
            LetGo();
            base.OnDestroy();
        }
    }
}
