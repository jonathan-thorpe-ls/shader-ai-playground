// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.14, M19: an arc of the Storm environment).

using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// One of <see cref="Storm"/>'s pool of arc emitters: a wavetable emitter that plays an arc,
    /// placed at the arc's middle, and the line that draws it. The note starts on the frame of the
    /// discharge and ends with the arc.
    /// </summary>
    public sealed class StormArc : MonoBehaviour
    {
        public SoundEmitter emitter;
        public LineRenderer line;

        /// <summary>The offsets last streamed on the arc's voice.</summary>
        public struct Offsets
        {
            public float pitch, position, warp, level, insert, feedback;
        }

        public WavetableSynthGenerator Synth => emitter != null ? emitter.generator as WavetableSynthGenerator : null;

        public bool Active { get; internal set; }
        /// <summary>The electrodes it joins.</summary>
        public int A { get; internal set; } = -1;
        public int B { get; internal set; } = -1;
        public int VoiceId { get; internal set; }
        public float BaseNote { get; internal set; }
        /// <summary>The current at the discharge, 0..1, and now.</summary>
        public float StartCurrent { get; internal set; }
        public float Current { get; internal set; }
        public float Duration { get; internal set; }
        public float Elapsed { get; internal set; }
        public float Length { get; internal set; }
        public float Jitter { get; internal set; }
        /// <summary>The engine frames its note was started and ended at.</summary>
        public long StartFrame { get; internal set; } = -1;
        public long EndFrame { get; internal set; } = -1;
        /// <summary>The rendered frame (<c>Time.frameCount</c>) of the discharge.</summary>
        public int StartRenderedFrame { get; internal set; }
        public int Starts { get; internal set; }
        public Offsets Sent { get; internal set; }
        public float VoicePeak { get; internal set; }

        internal Vector3[] points = new Vector3[0];
        internal Vector3[] previous = new Vector3[0];

        /// <summary>A note's start or release as the emitter's instrument published it.</summary>
        public struct Published
        {
            public int voiceId;
            public long frame;
        }

        public const int PublishedHeld = 32;
        readonly Published[] _started = new Published[PublishedHeld], _released = new Published[PublishedHeld];
        public int StartedCount { get; private set; }
        public int ReleasedCount { get; private set; }
        NoteSynthState _state;

        /// <summary>The engine frame at which the instrument published the start (or the release) of <paramref name="voiceId"/>, if among the last held.</summary>
        public bool TryPublished(int voiceId, bool release, out long frame)
        {
            Published[] ring = release ? _released : _started;
            int count = Mathf.Min(release ? ReleasedCount : StartedCount, PublishedHeld);
            for (int i = 0; i < count; i++)
            {
                if (ring[i].voiceId != voiceId) continue;
                frame = ring[i].frame;
                return true;
            }
            frame = -1;
            return false;
        }

        void Awake() => _state = GetComponent<NoteSynthState>();

        void OnEnable()
        {
            if (_state == null) return;
            _state.VoiceStarted += OnStarted;
            _state.VoiceReleased += OnReleased;
        }

        void OnDisable()
        {
            if (_state == null) return;
            _state.VoiceStarted -= OnStarted;
            _state.VoiceReleased -= OnReleased;
        }

        void OnStarted(Sonosthesia.Sound.Engine.VoiceEvent e)
        {
            _started[StartedCount % PublishedHeld] = new Published { voiceId = e.voiceId, frame = e.frame };
            StartedCount++;
        }

        void OnReleased(Sonosthesia.Sound.Engine.VoiceEvent e)
        {
            _released[ReleasedCount % PublishedHeld] = new Published { voiceId = e.voiceId, frame = e.frame };
            ReleasedCount++;
        }
    }
}
