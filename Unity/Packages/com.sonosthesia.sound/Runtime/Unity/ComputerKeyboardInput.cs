// SPDX-License-Identifier: MIT

using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// Two rows of the computer keyboard as notes, by physical key position: Z to M (with S, D,
    /// G, H, J as the black keys) from <see cref="baseNote"/>, Q to I (with 2, 3, 5, 6, 7) an
    /// octave higher. A key pressed while a text field of any UI document has the keyboard focus
    /// (a patch name, a macro name) starts no note; a key released still ends its note (phase 5,
    /// M10).
    /// </summary>
    [AddComponentMenu("Sonosthesia/Sound/Computer Keyboard Input")]
    public sealed class ComputerKeyboardInput : MonoBehaviour
    {
        [Tooltip("The note instrument played: the subtractive or the wavetable synthesizer (phase 5, M10).")]
        public NoteSynthGeneratorBase synth;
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
            int typing = -1;
            for (int i = 0; i < _keys.Length; i++)
            {
                KeyControl key = keyboard[_keys[i]];
                if (key.wasPressedThisFrame && _voices[i] < 0)
                {
                    // Looked up once a frame, and only when a key of ours was pressed.
                    if (typing < 0) typing = TextInputHasFocus() ? 1 : 0;
                    if (typing == 1) continue;
                }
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

        /// <summary>Whether a text field of any enabled UI document has the keyboard focus. Allocates (it finds the documents): call on a key press only.</summary>
        public static bool TextInputHasFocus()
        {
            foreach (UIDocument document in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                VisualElement root = document.isActiveAndEnabled ? document.rootVisualElement : null;
                if (root?.panel != null && IsTextInput(root.panel.focusController.focusedElement as VisualElement)) return true;
            }
            return false;
        }

        /// <summary>Whether <paramref name="element"/> is, or is inside, a field that takes typed text.</summary>
        public static bool IsTextInput(VisualElement element)
        {
            for (VisualElement e = element; e != null; e = e.parent)
                if (e is TextField || e is IntegerField || e is FloatField || e is LongField || e is DoubleField) return true;
            return false;
        }
    }
}
