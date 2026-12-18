// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.14, M17: a lantern of the Drift scene).

using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// A lantern of <c>Drift</c>: a body floating on the swell with its own wavetable instrument
    /// (a <see cref="SoundEmitter"/> on the same object), holding one long note of the mood's
    /// scale. The scene moves it, plays it and streams its offsets; this holds what the scene
    /// last did, for the visuals and for tests.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class DriftLantern : MonoBehaviour
    {
        public SoundEmitter emitter;
        [Tooltip("The renderer whose emission shows the voice's level and colour.")]
        public Renderer glow;

        /// <summary>The four offsets sent this frame, in the destinations' units.</summary>
        public struct Offsets
        {
            public float position, cutoff, phase, level;
        }

        public Rigidbody Body { get; private set; }
        public WavetableSynthGenerator Synth => emitter != null ? emitter.generator as WavetableSynthGenerator : null;

        /// <summary>The note held, or 0; when it will be released (Time.time); its pitch.</summary>
        public int VoiceId { get; internal set; }
        public float ReleaseAt { get; internal set; }
        public float Pitch { get; internal set; }
        /// <summary>Notes started and released.</summary>
        public int Notes { get; internal set; }
        /// <summary>What the offsets were computed from this frame, and the offsets sent.</summary>
        public float Height { get; internal set; }
        public float WaterHeight { get; internal set; }
        public float Speed { get; internal set; }
        public float Nearest { get; internal set; }
        public Offsets Sent { get; internal set; }
        /// <summary>The voice's published output peak and table position, read back each frame.</summary>
        public float VoicePeak { get; internal set; }
        public float VoicePosition { get; internal set; }

        void Awake() => Body = GetComponent<Rigidbody>();
    }
}
