// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.4, M6).

using System.Threading;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Audio;
using static UnityEngine.Audio.ProcessorInstance;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>Where a send goes and how much of it, from the main thread to the audio thread.</summary>
    internal unsafe struct SendTarget
    {
        public SendLink* link;
        public int sender;
        /// <summary>Counts the changes of link, so that the control part knows which the audio thread has taken.</summary>
        public int change;
        public float gain;
    }

    /// <summary>Asks the control part to let go of the buses the audio thread has left. Handled once there is none left to let go of.</summary>
    internal struct SendSettle { }

    [BurstCompile(CompileSynchronously = true)]
    public unsafe struct SoundSendRealtime : EffectInstance.IRealtime
    {
        internal SendTarget target;
        /// <summary>The last change taken, read by the control part before it lets go of what came before.</summary>
        internal int* taken;
        internal float gain;
        ulong _next;

        public void Update(UpdatedDataContext context, Pipe pipe)
        {
            foreach (var element in pipe.GetAvailableData(context))
            {
                if (!element.TryGetData(out SendTarget t)) continue;
                // Another bus: its part begins from nothing, and not with a step.
                if (t.link != target.link) gain = 0f;
                target = t;
                if (taken != null) Volatile.Write(ref *taken, t.change);
            }
        }

        public EffectInstance.Result Process(in RealtimeContext context, ChannelBuffer input, ChannelBuffer output, EffectInstance.Arguments args)
        {
            int frames = math.min(input.frameCount, output.frameCount), channelsIn = input.channelCount;
            // It was switched off, or its source stopped: what it sends fades in again over a block.
            if (context.dspTime != _next) gain = 0f;
            _next = context.dspTime + (ulong)frames;
            bool sends = target.link != null && target.sender >= 0 && channelsIn > 0 && frames <= SendLink.MaxFrames && (gain != 0f || target.gain != 0f);
            if (sends)
            {
                float* left = target.link->Channel(target.sender, 0);
                float* right = target.link->Channel(target.sender, 1);
                float step = (target.gain - gain) / math.max(1, frames);
                for (int i = 0; i < frames; i++)
                {
                    float g = gain + step * (i + 1), l = input[0, i], r = channelsIn > 1 ? input[1, i] : l;
                    left[i] = math.isfinite(l) ? l * g : 0f;
                    right[i] = math.isfinite(r) ? r * g : 0f;
                }
                target.link->Stamp(target.sender, context.dspTime);
            }
            gain = target.gain;
            for (int c = 0; c < output.channelCount; c++)
                for (int i = 0; i < frames; i++) output[c, i] = c < channelsIn ? input[c, i] : 0f;
            return default;
        }
    }

    internal unsafe struct SoundSendControl : EffectInstance.IControl<SoundSendRealtime>
    {
        /// <summary>Links the audio thread may still be writing to: let go once it has taken a later one.</summary>
        const int MaxWaiting = 4;

        internal SendTarget current;
        fixed long _waiting[MaxWaiting];
        fixed int _waitingSender[MaxWaiting], _waitingFor[MaxWaiting];
        int* _taken;

        public void Configure(ControlContext context, ref SoundSendRealtime realtime, in AudioConfiguration configuration, out EffectInstance.Setup setup)
        {
            if (_taken == null)
            {
                _taken = (int*)UnsafeUtility.Malloc(sizeof(int), 4, Allocator.Persistent);
                *_taken = 0;
                realtime.target = current;
                realtime.gain = 0f;
            }
            realtime.taken = _taken;
            setup = default;
        }

        static void LetGo(SendLink* link, int sender)
        {
            if (link == null) return;
            link->GiveBack(sender);
            SendLink.Release(link);
        }

        void LetGoOfTaken(bool all)
        {
            int taken = _taken != null ? Volatile.Read(ref *_taken) : int.MaxValue;
            for (int i = 0; i < MaxWaiting; i++)
            {
                if (_waiting[i] == 0 || !all && taken < _waitingFor[i]) continue;
                LetGo((SendLink*)_waiting[i], _waitingSender[i]);
                _waiting[i] = 0;
            }
        }

        public void Update(ControlContext context, Pipe pipe) { }

        public Response OnMessage(ControlContext context, Pipe pipe, Message message)
        {
            if (message.Is<SendSettle>())
            {
                LetGoOfTaken(false);
                for (int i = 0; i < MaxWaiting; i++)
                    if (_waiting[i] != 0) return Response.Unhandled;
                return Response.Handled;
            }
            if (!message.Is<SendTarget>()) return Response.Unhandled;
            SendTarget wanted = message.Get<SendTarget>();
            wanted.change = current.change;
            if (wanted.link == current.link) wanted.sender = current.sender;
            else
            {
                LetGoOfTaken(false);
                int free = -1;
                for (int i = 0; i < MaxWaiting; i++)
                    if (_waiting[i] == 0) free = i;
                // More changes of bus than the audio thread has had blocks for: asked again next frame.
                if (free < 0) return Response.Unhandled;
                wanted.sender = -1;
                if (wanted.link != null)
                {
                    wanted.sender = wanted.link->Take();
                    if (wanted.sender < 0) return Response.Unhandled;
                    SendLink.AddRef(wanted.link);
                }
                wanted.change++;
                if (!pipe.SendData(context, wanted))
                {
                    LetGo(wanted.link, wanted.sender);
                    return Response.Unhandled;
                }
                if (current.link != null)
                {
                    _waiting[free] = (long)current.link;
                    _waitingSender[free] = current.sender;
                    _waitingFor[free] = wanted.change;
                }
                current = wanted;
                return Response.Handled;
            }
            if (!pipe.SendData(context, wanted)) return Response.Unhandled;
            current = wanted;
            return Response.Handled;
        }

        public void Dispose(ControlContext context, ref SoundSendRealtime realtime)
        {
            realtime.target = default;
            realtime.taken = null;
            LetGoOfTaken(true);
            LetGo(current.link, current.sender);
            current = default;
            if (_taken != null) UnsafeUtility.Free(_taken, Allocator.Persistent);
            _taken = null;
        }
    }

    /// <summary>
    /// Sends a copy of the sound of the <see cref="AudioSource"/> beside it to a
    /// <see cref="SoundBus"/> (phase 8 plan §5.4), as an auxiliary send of a mixer does, and lets the
    /// sound itself pass unchanged. Several sources that send to one bus share its effects: one
    /// reverb, one space.
    /// <para>
    /// The copy is of what is heard, after the source's volume, pan and distance, so a source that is
    /// turned down is turned down in the reverb too. With distance it can send more of it: in a room
    /// a far sound is mostly reverberation. <see cref="farLevelDb"/> is added at
    /// <see cref="farDistance"/> from the listener, and part of it on the way there; for a 2D source it
    /// does nothing.
    /// </para>
    /// Effects above it on the object are in the copy; those below are not.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    [AddComponentMenu("Sonosthesia/Sound/Sound Send")]
    public sealed class SoundSend : MonoBehaviour, IAudioEffect
    {
        public const float MinLevelDb = -60f, MaxLevelDb = 24f;

        [Tooltip("The bus the copy goes to. None: nothing is sent.")]
        public SoundBus bus;
        [Tooltip("How much is sent, in decibels, against what is heard of the source. At -60 nothing is.")]
        [Range(MinLevelDb, 12f)] public float levelDb;
        [Header("With distance from the listener (3D sources)")]
        [Tooltip("Up to this distance the level is as above.")]
        [Min(0f)] public float nearDistance = 1f;
        [Tooltip("From this distance on, Far Level is added in full.")]
        [Min(0f)] public float farDistance = 20f;
        [Tooltip("Added to the level at the far distance, in decibels: above 0, a far source is more reverberant than a near one.")]
        [Range(-24f, 24f)] public float farLevelDb = 6f;

        [System.NonSerialized] AudioSource _source;
        [System.NonSerialized] AudioListener _listener;
        [System.NonSerialized] SoundBus _sentTo;
        [System.NonSerialized] float _sent = -1f;
        [System.NonSerialized] bool _refused, _settling;

        public AudioSource Source => _source != null ? _source : _source = GetComponent<AudioSource>();

        ProcessorInstance Instance => Source.GetEffectInstance(this);

        /// <summary>The level sent at a distance from the listener, in decibels. A level at the least stays there: no distance opens a send that is shut.</summary>
        public float LevelAt(float distance, float spatialBlend = 1f)
        {
            if (levelDb <= MinLevelDb) return MinLevelDb;
            float far = math.saturate(math.unlerp(nearDistance, math.max(farDistance, nearDistance + 1e-3f), distance));
            return math.clamp(levelDb + far * farLevelDb * spatialBlend, MinLevelDb, MaxLevelDb);
        }

        /// <summary>The gain sent now, linear.</summary>
        public float CurrentGain
        {
            get
            {
                float db = levelDb;
                if (Source.spatialBlend > 0f)
                {
                    if (_listener == null || !_listener.isActiveAndEnabled) _listener = FindAnyObjectByType<AudioListener>();
                    if (_listener != null) db = LevelAt(Vector3.Distance(_listener.transform.position, transform.position), Source.spatialBlend);
                }
                return db <= MinLevelDb ? 0f : math.pow(10f, 0.05f * db);
            }
        }

        /// <summary>Whether the copy reaches the bus: there is one, it is on, and it had a place for this source.</summary>
        public bool Sending => _sentTo != null && _sentTo == bus && ControlContext.builtIn.Exists(Instance);

        public EffectInstance CreateInstance(ControlContext context, AudioFormat? nestedFormat, EffectInstance.CreationParameters creationParameters)
        {
            // The first Update after this hands the instance its bus.
            _sentTo = null;
            _sent = -1f;
            return context.AllocateEffect(new SoundSendRealtime(), new SoundSendControl(), nestedFormat, creationParameters);
        }

        void OnDisable()
        {
            // Bypassed, it writes nothing: the bus hears silence. What it held it keeps until it is destroyed.
            _sent = -1f;
        }

        unsafe void LateUpdate()
        {
            ProcessorInstance instance = Instance;
            if (!ControlContext.builtIn.Exists(instance))
            {
                _sentTo = null;
                return;
            }
            // Unity calls an effect's control part only when it is spoken to.
            if (_settling)
            {
                var settle = new SendSettle();
                _settling = ControlContext.builtIn.SendMessage(instance, ref settle) != Response.Handled;
            }
            SoundBus to = bus != null && bus.isActiveAndEnabled ? bus : null;
            float gain = to != null ? CurrentGain : 0f;
            // A few thousandths of a decibel are not worth a message.
            if (to == _sentTo && math.abs(gain - _sent) <= 3e-4f * _sent) return;
            var target = new SendTarget { link = to != null ? to.Link : null, gain = gain };
            if (ControlContext.builtIn.SendMessage(instance, ref target) == Response.Handled)
            {
                _settling |= to != _sentTo;
                _sentTo = to;
                _sent = gain;
                _refused = false;
            }
            else if (!_refused && to != null && to.Senders >= SendLink.MaxSenders)
            {
                _refused = true;
                Debug.LogWarning($"SoundSend: {to.name} takes {SendLink.MaxSenders} sources and has them; {name} is not heard in it.", this);
            }
        }
    }
}
