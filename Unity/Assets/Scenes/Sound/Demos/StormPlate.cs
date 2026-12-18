// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.14, M19: a plate of the Storm environment).

using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// A plate of <see cref="Storm"/> that the debris strikes: a resonator emitter on the plate's
    /// collider. The floor plate is also scraped by the balls rolling on it. It records the engine
    /// frame of each <c>Struck</c> event its resonator publishes, and flashes then.
    /// </summary>
    public sealed class StormPlate : MonoBehaviour
    {
        public SoundEmitter emitter;
        public Collider surface;
        public Renderer glow;
        [Tooltip("The floor: struck by landings and scraped by rolling balls.")]
        public bool floor;

        [System.NonSerialized] public int index;
        /// <summary>The flash, from 1 at a Struck event down to 0; set by the scene.</summary>
        [System.NonSerialized] public float flash;

        public int Flashes { get; private set; }
        public int Strikes { get; internal set; }

        public const int StruckHeld = 64;
        readonly long[] _struck = new long[StruckHeld];
        ResonatorState _state;

        public ResonatorGenerator Resonator => emitter != null ? emitter.generator as ResonatorGenerator : null;
        public ResonatorState State => _state;

        /// <summary>The engine frame of the <paramref name="back"/>-th latest Struck event (0 the latest).</summary>
        public long StruckFrame(int back) => _struck[((Flashes - 1 - back) % StruckHeld + StruckHeld) % StruckHeld];

        /// <summary>Whether a Struck event was published for <paramref name="frame"/> among the last held.</summary>
        public bool StruckAt(long frame)
        {
            int held = Mathf.Min(Flashes, StruckHeld);
            for (int back = 0; back < held; back++)
                if (StruckFrame(back) == frame) return true;
            return false;
        }

        void Awake() => _state = GetComponent<ResonatorState>();

        void OnEnable()
        {
            if (_state != null) _state.Struck += OnStruck;
        }

        void OnDisable()
        {
            if (_state != null) _state.Struck -= OnStruck;
        }

        void OnStruck(VoiceEvent e)
        {
            _struck[Flashes % StruckHeld] = e.frame;
            Flashes++;
            flash = 1f;
        }
    }
}
