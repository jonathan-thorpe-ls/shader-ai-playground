// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.14, M18: an impact emitter of the Orbits environment).

using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// A resonator emitter of <see cref="Orbits"/> that waits for a collision: the scene moves it to
    /// the contact and strikes it. It records the engine frame of each <c>Struck</c> event its
    /// resonator publishes, and flashes then.
    /// </summary>
    public sealed class OrbitImpact : MonoBehaviour
    {
        public SoundEmitter emitter;
        public Renderer glow;

        /// <summary>The flash, from 1 at a Struck event down to 0; set by the scene.</summary>
        [System.NonSerialized] public float flash;

        public int Flashes { get; private set; }
        /// <summary>Where the scene last moved it, and the place it moves to with the next strike sent.</summary>
        public Vector3 Pending { get; internal set; }
        public bool HasPending { get; internal set; }

        public const int StruckHeld = 64;
        readonly long[] _struck = new long[StruckHeld];
        ResonatorState _state;

        public ResonatorGenerator Resonator => emitter != null ? emitter.generator as ResonatorGenerator : null;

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
