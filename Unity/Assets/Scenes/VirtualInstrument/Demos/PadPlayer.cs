using System;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Sonosthesia.VirtualInstrument.Demos
{
    /// <summary>One press of a script: which pad, from when, for how long and how hard at most.</summary>
    [Serializable]
    public struct PadStep
    {
        public int pad;
        public float start, seconds;
        [Range(0f, 1f)] public float strength;

        public PadStep(int index, float from, float length, float hard = 1f)
        {
            pad = index;
            start = from;
            seconds = length;
            strength = hard;
        }

        /// <summary>The pressure at a time of the loop: up over <see cref="PadPlayer.Rise"/>, held, then nothing.</summary>
        public float At(double time)
        {
            double inside = time - start;
            return inside < 0 || inside >= seconds ? 0f : strength * Mathf.SmoothStep(0.1f, 1f, (float)(inside / PadPlayer.Rise));
        }
    }

    /// <summary>
    /// Presses the pads of a scene: by a script that is a function of the time and loops, or by hand,
    /// with the mouse (press and hold, across the pad for its place) or the keys 1, 2, 3...
    /// A hand stops the script, which starts again from its beginning when no hand has touched for a while.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Virtual Instrument/Demos/Pad Player")]
    public sealed class PadPlayer : MonoBehaviour
    {
        /// <summary>Seconds from a touch to the whole of its pressure.</summary>
        public const float Rise = 0.6f;
        /// <summary>Seconds without a hand before the script plays again.</summary>
        public const float HandSeconds = 8f;

        [SerializeField] private PressPad[] pads = Array.Empty<PressPad>();
        [SerializeField] private PadStep[] steps = Array.Empty<PadStep>();
        [SerializeField] private float loop = 20f;
        [SerializeField] private Camera view;

        private double _start = double.NaN, _hand = double.NegativeInfinity;
        private float[] _pressures = Array.Empty<float>();
        private GUIStyle _style;

        public int PadCount => pads.Length;
        public PressPad PadAt(int i) => pads[i];
        public float Loop => loop;
        public PadStep[] Steps => steps;
        /// <summary>Seconds into the script's loop; −1 while a hand plays.</summary>
        public double LoopTime { get; private set; } = -1;
        public bool ByHand => LoopTime < 0;

        public void Configure(PressPad[] played, PadStep[] script, float seconds, Camera camera)
        {
            pads = played;
            steps = script;
            loop = seconds;
            view = camera;
        }

        /// <summary>A hand has touched something: the script waits.</summary>
        public void TouchedByHand() => _hand = Time.timeAsDouble;

        private void OnEnable() => _start = double.NaN;

        private void Update()
        {
            if (_pressures.Length != pads.Length) _pressures = new float[pads.Length];
            double now = Time.timeAsDouble;
            int mouse = Hands(out Vector2 at, out int keys);
            if (mouse >= 0 || keys != 0) _hand = now;
            if (now - _hand < HandSeconds)
            {
                LoopTime = -1;
                _start = double.NaN;
                for (int p = 0; p < pads.Length; p++)
                {
                    bool held = p == mouse || (keys & (1 << p)) != 0;
                    _pressures[p] = held ? Mathf.Clamp(_pressures[p] + Time.deltaTime / Rise, 0.05f, 1f) : 0f;
                    if (pads[p] != null) pads[p].Press(_pressures[p], p == mouse ? at : Vector2.zero);
                }
                return;
            }
            if (double.IsNaN(_start)) _start = now;
            LoopTime = (now - _start) % Mathf.Max(1f, loop);
            Array.Clear(_pressures, 0, _pressures.Length);
            foreach (PadStep step in steps)
                if (step.pad >= 0 && step.pad < pads.Length) _pressures[step.pad] = Mathf.Max(_pressures[step.pad], step.At(LoopTime));
            for (int p = 0; p < pads.Length; p++)
                if (pads[p] != null) pads[p].Press(_pressures[p], Vector2.zero);
        }

        /// <summary>The pad under a pressed mouse and where on it, and the pads whose keys are down.</summary>
        private int Hands(out Vector2 at, out int keys)
        {
            at = Vector2.zero;
            keys = 0;
#if ENABLE_INPUT_SYSTEM
            Keyboard board = Keyboard.current;
            if (board != null)
                for (int p = 0; p < pads.Length && p < 9; p++)
                    if (board[Key.Digit1 + p].isPressed) keys |= 1 << p;
            Mouse mouse = Mouse.current;
            if (mouse == null || view == null || !mouse.leftButton.isPressed) return -1;
            if (!Physics.Raycast(view.ScreenPointToRay(mouse.position.ReadValue()), out RaycastHit hit, 50f)) return -1;
            for (int p = 0; p < pads.Length; p++)
            {
                if (pads[p] == null || hit.collider.gameObject != pads[p].gameObject) continue;
                Vector3 local = pads[p].transform.InverseTransformPoint(hit.point);
                at = new Vector2(Mathf.Clamp(2f * local.x, -1f, 1f), Mathf.Clamp(2f * local.z, -1f, 1f));
                return p;
            }
#endif
            return -1;
        }

        private void OnGUI()
        {
            if (view == null) return;
            _style ??= new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.UpperCenter, normal = { textColor = Color.white } };
            for (int p = 0; p < pads.Length; p++)
            {
                if (pads[p] == null) continue;
                Vector3 screen = view.WorldToScreenPoint(pads[p].transform.position - 0.62f * pads[p].transform.localScale.z * Vector3.forward);
                GUI.Label(new Rect(screen.x - 90f, Screen.height - screen.y, 180f, 40f), $"{p + 1}  {pads[p].Label}", _style);
            }
        }
    }
}
