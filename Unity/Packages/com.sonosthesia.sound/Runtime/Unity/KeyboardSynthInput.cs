// SPDX-License-Identifier: MIT

using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// Two rows of the computer keyboard as notes, by physical key position: Z to M (with S, D,
    /// G, H, J as the black keys) from <see cref="baseNote"/>, Q to I (with 2, 3, 5, 6, 7) an
    /// octave higher.
    /// </summary>
    public sealed class KeyboardSynthInput : MonoBehaviour
    {
        public SubtractiveSynthGenerator synth;
        public int baseNote = 48;
        [Range(0f, 1f)] public float velocity = 0.8f;

        // Instance fields, not static: Enter Play Mode runs without a domain reload in this project.
        readonly Key[] _keys =
        {
            Key.Z, Key.S, Key.X, Key.D, Key.C, Key.V, Key.G, Key.B, Key.H, Key.N, Key.J, Key.M, Key.Comma,
            Key.Q, Key.Digit2, Key.W, Key.Digit3, Key.E, Key.R, Key.Digit5, Key.T, Key.Digit6, Key.Y, Key.Digit7, Key.U, Key.I,
        };

        readonly int[] _offsets =
        {
            0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12,
            12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24,
        };

        readonly int[] _voices = new int[26];

        void OnEnable()
        {
            for (int i = 0; i < _voices.Length; i++) _voices[i] = -1;
        }

        void OnDisable()
        {
            for (int i = 0; i < _voices.Length; i++)
            {
                if (_voices[i] >= 0 && synth != null) synth.NoteOff(_voices[i]);
                _voices[i] = -1;
            }
        }

        void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || synth == null) return;
            // The keyboard's last event this update stands for the key's arrival (phase 3, M7).
            long arrival = SynthArrival.FromInputSystemTimeThisFrame(keyboard.lastUpdateTime);
            for (int i = 0; i < _keys.Length; i++)
            {
                KeyControl key = keyboard[_keys[i]];
                if (key.wasPressedThisFrame && _voices[i] < 0)
                {
                    _voices[i] = synth.NoteOn(baseNote + _offsets[i], velocity, arrival);
                }
                else if (key.wasReleasedThisFrame && _voices[i] >= 0)
                {
                    synth.NoteOff(_voices[i], arrival);
                    _voices[i] = -1;
                }
            }
        }
    }
}
