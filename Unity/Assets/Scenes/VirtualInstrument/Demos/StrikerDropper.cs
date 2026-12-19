using System;
using Sonosthesia.Instrument;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Sonosthesia.VirtualInstrument.Demos
{
    /// <summary>One drop of the dropper: which striker, onto which bar, where along it.</summary>
    public readonly struct DropPlan
    {
        public readonly int Index;
        public readonly int Striker;
        public readonly int Bar;
        /// <summary>Metres along the bar from its centre.</summary>
        public readonly float Along;

        public DropPlan(int index, int striker, int bar, float along)
        {
            Index = index;
            Striker = striker;
            Bar = bar;
            Along = along;
        }
    }

    /// <summary>
    /// Scene 3, <c>3 Bars And Strikers</c> (plan §5.5, D16): a row of pitched bars and four
    /// strikers (a nail, a palm, a heavy one and a light one) under gravity. The dropper lets one
    /// striker fall onto one bar every period, in turn, along a short melody, from a height, so
    /// every drop is the same each time it comes round; what they do after the first strike
    /// (rebounds, a roll onto another bar) is physics. The mouse picks a striker up and throws it:
    /// press on it, drag, and let go; while held it follows the pointer through a spring, with no
    /// gravity, and the dropper passes over it. 1 and 2 choose the struck bar or the plucked
    /// string; R puts every striker back on the dropper.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Virtual Instrument/Demos/Striker Dropper")]
    public sealed class StrikerDropper : MonoBehaviour, IDemoStatus
    {
        /// <summary>The bars dropped on, in turn: a short melody over five bars.</summary>
        public static readonly int[] Melody = { 0, 2, 4, 3, 1, 2, 4, 0, 3, 4, 2, 1 };
        /// <summary>Where along a bar, metres from its centre, in turn.</summary>
        public static readonly float[] Places = { 0f, 0.06f, -0.06f };

        public const float DropHeight = 0.3f;
        /// <summary>The spring that pulls a held striker to the pointer: the fraction of the gap closed per step, and the fastest it moves.</summary>
        public const float PullFraction = 0.5f, MaximumSpeed = 6f;
        /// <summary>A held striker moves on a plane this high above the bars' tops.</summary>
        public const float HoldHeight = 0.15f;

        [SerializeField] private Rigidbody[] strikers = Array.Empty<Rigidbody>();
        [SerializeField] private string[] names = Array.Empty<string>();
        [SerializeField] private Collider[] bars = Array.Empty<Collider>();
        [SerializeField] private GestureVoices voices;
        [SerializeField] private GestureResponse[] responses = Array.Empty<GestureResponse>();
        [SerializeField] private Camera view;
        [Tooltip("Seconds between two drops.")]
        [Min(0.2f)] [SerializeField] private float period = 0.6f;
        [Tooltip("Seconds before the first drop, for the audio engine to start.")]
        [Min(0f)] [SerializeField] private float leadIn = 1f;

        private double _start = double.NaN;
        private int _index = -1;
        private int _response;
        private int _held = -1;
        private Vector3 _pointer;
        private bool _restart;

        public float Period => period;
        public float LeadIn => leadIn;
        public int Drops => _index + 1;
        public DropPlan Current => PlanOf(Math.Max(0, _index), strikers.Length);
        public int StrikerCount => strikers.Length;
        public Rigidbody StrikerAt(int i) => strikers[i];
        public string NameOf(int i) => i < names.Length ? names[i] : $"striker {i + 1}";
        public int BarCount => bars.Length;
        public Collider BarAt(int i) => bars[i];
        public int Held => _held;

        public void Configure(Rigidbody[] bodies, string[] labels, Collider[] targets, GestureVoices consumer, GestureResponse[] played, Camera camera)
        {
            strikers = bodies ?? Array.Empty<Rigidbody>();
            names = labels ?? Array.Empty<string>();
            bars = targets ?? Array.Empty<Collider>();
            voices = consumer;
            responses = played ?? Array.Empty<GestureResponse>();
            view = camera;
        }

        /// <summary>The drop of index <paramref name="index"/>.</summary>
        public static DropPlan PlanOf(int index, int strikerCount) =>
            new(index, strikerCount > 0 ? index % strikerCount : 0, Melody[index % Melody.Length], Places[index % Places.Length]);

        /// <summary>Where a plan lets its striker go from, in the world.</summary>
        public Vector3 DropPoint(in DropPlan plan)
        {
            Collider bar = bars[plan.Bar];
            Bounds b = bar.bounds;
            Vector3 along = bar.transform.forward * plan.Along;
            return new Vector3(b.center.x, b.max.y + DropHeight, b.center.z) + along;
        }

        private void OnEnable()
        {
            _start = double.NaN;
            _index = -1;
            _held = -1;
        }

        private void Use(int response)
        {
            if (response < 0 || response >= responses.Length || voices == null) return;
            _response = response;
            voices.SetResponse(responses[response], applyPatch: true);
        }

        private void FixedUpdate()
        {
            if (strikers.Length == 0 || bars.Length == 0) return;
            double now = Time.fixedTimeAsDouble;
            if (double.IsNaN(_start) || _restart)
            {
                _start = _restart ? now - leadIn : now;
                _index = -1;
                _restart = false;
            }
            if (_held >= 0) Pull(strikers[_held], Time.fixedDeltaTime);
            double t = now - _start - leadIn;
            if (t < 0) return;
            int index = (int)Math.Floor(t / period + 1e-9);
            if (index == _index) return;
            _index = index;
            DropPlan plan = PlanOf(index, strikers.Length);
            if (plan.Striker == _held) return;
            Drop(strikers[plan.Striker], DropPoint(plan));
        }

        private static void Drop(Rigidbody body, Vector3 at)
        {
            body.isKinematic = false;
            body.useGravity = true;
            body.position = at;
            body.transform.position = at;
            body.rotation = Quaternion.identity;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        private void Pull(Rigidbody body, float dt)
        {
            Vector3 velocity = (_pointer - body.position) * (PullFraction / dt);
            body.linearVelocity = Vector3.ClampMagnitude(velocity, MaximumSpeed);
            body.angularVelocity = Vector3.zero;
        }

        private float HoldPlane()
        {
            float top = float.MinValue;
            foreach (Collider bar in bars) if (bar != null) top = Mathf.Max(top, bar.bounds.max.y);
            return (top > float.MinValue ? top : 0f) + HoldHeight;
        }

#if ENABLE_INPUT_SYSTEM
        private void Update()
        {
            Keyboard keys = Keyboard.current;
            if (keys != null)
            {
                if (keys.digit1Key.wasPressedThisFrame) Use(0);
                if (keys.digit2Key.wasPressedThisFrame) Use(1);
                if (keys.rKey.wasPressedThisFrame)
                {
                    Release();
                    _restart = true;
                }
            }
            Mouse mouse = Mouse.current;
            if (mouse == null || view == null) return;
            Ray ray = view.ScreenPointToRay(mouse.position.ReadValue());
            if (mouse.leftButton.wasPressedThisFrame && Physics.Raycast(ray, out RaycastHit hit, 20f))
            {
                int found = Array.IndexOf(strikers, hit.rigidbody);
                if (found >= 0)
                {
                    _held = found;
                    strikers[found].isKinematic = false;
                    strikers[found].useGravity = false;
                }
            }
            if (_held >= 0 && new Plane(Vector3.up, new Vector3(0f, HoldPlane(), 0f)).Raycast(ray, out float distance))
                _pointer = ray.GetPoint(distance);
            if (_held >= 0 && !mouse.leftButton.isPressed) Release();
        }
#endif

        /// <summary>Lets go of a held striker, which keeps its velocity: thrown.</summary>
        private void Release()
        {
            if (_held < 0) return;
            strikers[_held].useGravity = true;
            _held = -1;
        }

        public string Status
        {
            get
            {
                string patch = _response < responses.Length && responses[_response] != null ? responses[_response].name : "-";
                string line = _index < 0
                    ? "Starting"
                    : $"Drop {_index + 1}: {NameOf(Current.Striker)} onto bar {Current.Bar + 1}" + (_held >= 0 ? $"   (holding {NameOf(_held)})" : "");
                return $"Patch: {patch}\n{line}\nMouse: press on a striker, drag and let go to throw it; 1/2 bar or string, R back to the dropper";
            }
        }
    }
}
