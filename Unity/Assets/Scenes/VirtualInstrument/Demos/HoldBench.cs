using System;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Unity;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Sonosthesia.VirtualInstrument.Demos
{
    /// <summary>What a held gesture of the hold bench moves (plan §5.5, scene 2).</summary>
    public enum HoldKind
    {
        /// <summary>Pressed lightly, pressed to the full depth and back, with no other movement.</summary>
        Press,
        /// <summary>Held at a middle depth and slid along the pad and back.</summary>
        Slide,
        /// <summary>Held at a middle depth and turned a quarter turn each way.</summary>
        Twist,
        /// <summary>The three at once.</summary>
        Together,
    }

    /// <summary>One held gesture of the bench: everything about it follows from its index.</summary>
    public readonly struct HoldPlan
    {
        public readonly int Index;
        /// <summary>Which of the bench's responses plays it.</summary>
        public readonly int Response;
        public readonly HoldKind Kind;
        /// <summary>The speed at which the body is lifted off the pad, m/s.</summary>
        public readonly float LiftSpeed;

        public HoldPlan(int index, int response, HoldKind kind, float liftSpeed)
        {
            Index = index;
            Response = response;
            Kind = kind;
            LiftSpeed = liftSpeed;
        }

        public bool Swells => Kind is HoldKind.Press or HoldKind.Together;
        public bool Slides => Kind is HoldKind.Slide or HoldKind.Together;
        public bool Twists => Kind is HoldKind.Twist or HoldKind.Together;
    }

    /// <summary>Where a held gesture is.</summary>
    public enum HoldPhase
    {
        Waiting,
        Descending,
        Holding,
        Lifting,
        Returning,
        /// <summary>Between the passes of two responses, so that the last release ends before the patch changes.</summary>
        Resting,
    }

    /// <summary>
    /// Scene 2, <c>2 Hold And Twist</c> (plan §5.5): a body (a touch actor) is pressed onto a pad
    /// (a touch volume) and held there through four gestures, each lifted off faster than the one
    /// before: a press that swells to the full depth and back, a slide along the pad and back, a
    /// turn a quarter turn each way, then the three at once. After the four the bench rests, so the
    /// last release ends, and plays them again through the next response (the bowed glass, then the
    /// breath). The body's place is a function of the fixed time since the scene started, after a
    /// lead-in of a second for the audio engine to start, so every pass is the same.
    /// <para>
    /// The mouse takes over (with the Input System): press on the pad to put the body down where
    /// the pointer is, drag to slide it, hold Shift to press deeper, Q and E (or the wheel) to turn
    /// it; let go to lift it, with Space held to lift it fast. 1 and 2 choose the patch, P switches
    /// the streamed values between ramped and predicted, R gives the body back to the script.
    /// </para>
    /// </summary>
    [AddComponentMenu("Sonosthesia/Virtual Instrument/Demos/Hold Bench")]
    [DefaultExecutionOrder(-50)]
    public sealed class HoldBench : MonoBehaviour, IDemoStatus
    {
        public static readonly int KindCount = Enum.GetValues(typeof(HoldKind)).Length;
        /// <summary>The lift speed of each kind, m/s, in the order the kinds are played: slower to faster.</summary>
        public static readonly float[] LiftSpeeds = { 0.06f, 0.3f, 0.8f, 2f };

        // In the pad's frame (its position and rotation, not its scale), metres.
        public const float StartX = -0.4f, PressX = -0.25f, Above = 0.2f;
        public const float RestDepth = 0.005f, HoldDepth = 0.015f, DeepDepth = 0.03f;
        public const float SlideLength = 0.5f, TwistDegrees = 90f;
        /// <summary>How far the body rises at its lift speed: past the depth, so it leaves the pad at that speed.</summary>
        public const float LiftDistance = 0.06f;

        // The times of a gesture, seconds from its start.
        public const float WaitEnd = 0.4f, DescendEnd = 0.7f, HoldEnd = 4.2f;

        // The mouse.
        public const float HoverHeight = 0.04f, MouseDepth = 0.012f, MouseDeepDepth = 0.03f;
        public const float MouseSlideSpeed = 1.5f, MouseDescent = 0.6f, MousePress = 0.08f;
        public const float MouseLift = 0.4f, MouseFastLift = 2f, MouseTurnRate = 150f;

        [SerializeField] private Transform body;
        [SerializeField] private Transform pad;
        [Tooltip("The height of the pad's top above its centre, metres.")]
        [SerializeField] private float top = 0.04f;
        [Tooltip("The body's half height: its centre is this far above its lowest point.")]
        [SerializeField] private float halfHeight = 0.02f;
        [SerializeField] private GestureVoices voices;
        [SerializeField] private GestureResponse[] responses = Array.Empty<GestureResponse>();
        [SerializeField] private Camera view;
        [Tooltip("Seconds of one gesture.")]
        [Min(4.6f)] [SerializeField] private float period = 5.5f;
        [Tooltip("Seconds of rest after the gestures of one response.")]
        [Min(0f)] [SerializeField] private float rest = 3.5f;
        [Tooltip("Seconds before the first gesture, for the audio engine to start.")]
        [Min(0f)] [SerializeField] private float leadIn = 1f;

        private double _origin = double.NaN;
        private bool _restart;
        private int _index = -1;
        private int _response = -1;
        private float _gestureTime;
        private HoldPhase _phase = HoldPhase.Waiting;

        // The mouse's state, read in Update and applied in FixedUpdate.
        private bool _manual, _held, _deep, _fastLift;
        private Vector3 _pointer;
        private float _turn, _angle;
        private Vector3 _manualPlace;

        public float Period => period;
        public float Rest => rest;
        public float LeadIn => leadIn;
        public float PassLength => KindCount * period + rest;
        public int ResponseCount => responses.Length;
        public GestureResponse ResponseAt(int i) => responses[i];
        public GestureVoices Voices => voices;
        public HoldPlan Current => PlanOf(Math.Max(0, _index), responses.Length);
        /// <summary>Gestures begun by the script.</summary>
        public int Gestures => _index + 1;
        /// <summary>Seconds into the current gesture.</summary>
        public float GestureTime => _gestureTime;
        public HoldPhase Phase => _phase;
        /// <summary>The mouse has the body.</summary>
        public bool Manual => _manual;
        public float PadTop => top;
        public float BodyHalfHeight => halfHeight;

        public void Configure(Transform actor, Transform padFrame, float padTop, float actorHalfHeight, GestureVoices consumer,
            GestureResponse[] played, Camera camera)
        {
            body = actor;
            pad = padFrame;
            top = padTop;
            halfHeight = actorHalfHeight;
            voices = consumer;
            responses = played ?? Array.Empty<GestureResponse>();
            view = camera;
        }

        /// <summary>The gesture of index <paramref name="index"/>.</summary>
        public static HoldPlan PlanOf(int index, int responseCount)
        {
            HoldKind kind = (HoldKind)(index % KindCount);
            int response = responseCount > 0 ? index / KindCount % responseCount : 0;
            return new HoldPlan(index, response, kind, LiftSpeeds[(int)kind]);
        }

        /// <summary>The time at which the lift of a plan ends, seconds from the gesture's start.</summary>
        public static float LiftEnd(in HoldPlan plan) => HoldEnd + LiftDistance / plan.LiftSpeed;

        public static HoldPhase PhaseAt(in HoldPlan plan, float t) =>
            t < WaitEnd ? HoldPhase.Waiting
            : t < DescendEnd ? HoldPhase.Descending
            : t < HoldEnd ? HoldPhase.Holding
            : t < LiftEnd(plan) ? HoldPhase.Lifting
            : HoldPhase.Returning;

        /// <summary>The depth a plan holds the body at when its hold starts and ends, metres.</summary>
        public static float StartDepth(in HoldPlan plan) => plan.Swells ? RestDepth : HoldDepth;

        /// <summary>Where the hold is, 0..1, at a time of the gesture; clamped.</summary>
        public static float HoldAmount(float t) => Mathf.Clamp01((t - DescendEnd) / (HoldEnd - DescendEnd));

        /// <summary>The depth, slide (metres along the pad from the press point) and turn (degrees) of a plan at a point of its hold.</summary>
        public static (float depth, float slide, float angle) HoldAt(in HoldPlan plan, float u)
        {
            float wave = Mathf.Sin(Mathf.PI * u);
            float depth = plan.Swells ? RestDepth + (DeepDepth - RestDepth) * wave * wave : HoldDepth;
            float slide = plan.Slides ? SlideLength * 0.5f * (1f - Mathf.Cos(2f * Mathf.PI * u)) : 0f;
            float angle = plan.Twists ? TwistDegrees * Mathf.Sin(2f * Mathf.PI * u) : 0f;
            return (depth, slide, angle);
        }

        /// <summary>The body's place and turn at a time of a gesture, in the pad's frame.</summary>
        public (Vector3 Position, float Angle) LocalAt(in HoldPlan plan, float t)
        {
            Vector3 start = new(StartX, Above, 0f);
            float pressedY = top + halfHeight - StartDepth(plan);
            Vector3 pressed = new(PressX, pressedY, 0f);
            Vector3 lifted = new(PressX, pressedY + LiftDistance, 0f);
            float liftEnd = LiftEnd(plan);
            if (t < WaitEnd) return (start, 0f);
            if (t < DescendEnd) return (Vector3.Lerp(start, pressed, (t - WaitEnd) / (DescendEnd - WaitEnd)), 0f);
            if (t < HoldEnd)
            {
                (float depth, float slide, float angle) = HoldAt(plan, HoldAmount(t));
                return (new Vector3(PressX + slide, top + halfHeight - depth, 0f), angle);
            }
            if (t < liftEnd) return (pressed + new Vector3(0f, plan.LiftSpeed * (t - HoldEnd), 0f), 0f);
            float back = period > liftEnd ? Mathf.Clamp01((t - liftEnd) / (period - liftEnd)) : 1f;
            return (Vector3.Lerp(lifted, start, back), 0f);
        }

        private void Place(Vector3 local, float angle)
        {
            if (body == null) return;
            Quaternion frame = pad != null ? pad.rotation : Quaternion.identity;
            Vector3 origin = pad != null ? pad.position : Vector3.zero;
            body.SetPositionAndRotation(origin + frame * local, frame * Quaternion.AngleAxis(angle, Vector3.up));
        }

        private void OnEnable()
        {
            _origin = double.NaN;
            _index = -1;
            _response = -1;
            _manual = false;
            _held = false;
        }

        private void Use(int response)
        {
            if (response == _response || response >= responses.Length || voices == null) return;
            _response = response;
            voices.SetResponse(responses[response], applyPatch: true);
        }

        private void FixedUpdate()
        {
            if (body == null) return;
            double now = Time.fixedTimeAsDouble;
            if (double.IsNaN(_origin)) _origin = now + leadIn;
            if (_restart)
            {
                _restart = false;
                _origin = now;
                _index = -1;
            }
            if (_manual)
            {
                StepManual(Time.fixedDeltaTime);
                return;
            }
            double t = now - _origin;
            if (t < 0)
            {
                Place(LocalAt(PlanOf(0, responses.Length), 0f).Position, 0f);
                return;
            }
            int pass = (int)Math.Floor(t / PassLength + 1e-9);
            double within = t - pass * PassLength;
            int kind = (int)Math.Floor(within / period + 1e-9);
            if (kind >= KindCount)
            {
                _phase = HoldPhase.Resting;
                _gestureTime = (float)(within - KindCount * period);
                Place(new Vector3(StartX, Above, 0f), 0f);
                return;
            }
            int index = pass * KindCount + kind;
            HoldPlan plan = PlanOf(index, responses.Length);
            if (index != _index)
            {
                _index = index;
                Use(plan.Response);
            }
            _gestureTime = (float)(within - kind * period);
            _phase = PhaseAt(plan, _gestureTime);
            (Vector3 local, float angle) = LocalAt(plan, _gestureTime);
            Place(local, angle);
        }

        private void StepManual(float dt)
        {
            Vector3 place = _manualPlace;
            Vector3 aim = _pointer;
            Vector2 across = Vector2.MoveTowards(new Vector2(place.x, place.z), new Vector2(aim.x, aim.z), MouseSlideSpeed * dt);
            float contactY = top + halfHeight;
            float y;
            if (_held)
            {
                float target = contactY - (_deep ? MouseDeepDepth : MouseDepth);
                // Down quickly through the air, slowly once in the pad, so the pressure moves smoothly.
                float speed = place.y > contactY ? MouseDescent : MousePress;
                y = Mathf.MoveTowards(place.y, target, speed * dt);
                _angle = Mathf.Clamp(_angle + _turn * dt, -180f, 180f);
            }
            else
                y = Mathf.MoveTowards(place.y, contactY + HoverHeight, (_fastLift ? MouseFastLift : MouseLift) * dt);
            _manualPlace = new Vector3(across.x, y, across.y);
            _phase = _held ? (y > contactY ? HoldPhase.Descending : HoldPhase.Holding) : (y < contactY ? HoldPhase.Lifting : HoldPhase.Waiting);
            Place(_manualPlace, _angle);
        }

        private void TakeOver()
        {
            if (_manual) return;
            _manual = true;
            _angle = 0f;
            Quaternion inverse = Quaternion.Inverse(pad != null ? pad.rotation : Quaternion.identity);
            Vector3 origin = pad != null ? pad.position : Vector3.zero;
            _manualPlace = inverse * (body.position - origin);
            if (_manualPlace.y < top + halfHeight) _manualPlace.y = top + halfHeight + HoverHeight;
        }

#if ENABLE_INPUT_SYSTEM
        private void Update()
        {
            Keyboard keys = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (keys != null)
            {
                if (keys.rKey.wasPressedThisFrame)
                {
                    _manual = false;
                    _held = false;
                    _restart = true;
                }
                if (keys.digit1Key.wasPressedThisFrame) { TakeOverIfBody(); Use(0); }
                if (keys.digit2Key.wasPressedThisFrame) { TakeOverIfBody(); Use(1); }
                if (keys.pKey.wasPressedThisFrame && voices != null)
                    voices.StreamMode = voices.StreamMode == StreamMode.Ramp ? StreamMode.Predict : StreamMode.Ramp;
                _deep = keys.shiftKey.isPressed;
                _fastLift = keys.spaceKey.isPressed;
            }
            if (mouse == null || view == null || pad == null || body == null) return;
            Ray ray = view.ScreenPointToRay(mouse.position.ReadValue());
            Plane plane = new(pad.up, pad.position + pad.up * top);
            if (plane.Raycast(ray, out float distance))
            {
                Vector3 local = Quaternion.Inverse(pad.rotation) * (ray.GetPoint(distance) - pad.position);
                Vector3 half = 0.5f * pad.lossyScale;
                bool onPad = Mathf.Abs(local.x) < half.x && Mathf.Abs(local.z) < half.z;
                if (mouse.leftButton.wasPressedThisFrame && onPad)
                {
                    TakeOver();
                    _held = true;
                }
                if (_manual)
                    _pointer = new Vector3(Mathf.Clamp(local.x, -half.x + 0.05f, half.x - 0.05f), 0f, Mathf.Clamp(local.z, -half.z + 0.05f, half.z - 0.05f));
            }
            if (!mouse.leftButton.isPressed) _held = false;
            float turn = 0f;
            if (keys != null)
            {
                if (keys.qKey.isPressed) turn -= MouseTurnRate;
                if (keys.eKey.isPressed) turn += MouseTurnRate;
            }
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f && Time.deltaTime > 0f) turn += Mathf.Sign(scroll) * 10f / Time.deltaTime;
            _turn = turn;
        }

        private void TakeOverIfBody()
        {
            if (body != null) TakeOver();
        }
#endif

        public string Status
        {
            get
            {
                string mode = voices != null ? voices.StreamMode == StreamMode.Ramp ? "ramped" : "predicted" : "-";
                string patch = _response >= 0 && _response < responses.Length && responses[_response] != null ? responses[_response].name : "-";
                string line;
                if (_manual)
                    line = $"Patch: {patch}, played with the mouse ({_phase.ToString().ToLowerInvariant()})";
                else if (_index < 0)
                    line = "Starting";
                else if (_phase == HoldPhase.Resting)
                    line = $"Patch: {patch}, resting before the next patch";
                else
                {
                    HoldPlan p = Current;
                    line = $"Patch: {patch}, gesture {p.Kind} ({(int)p.Kind + 1}/{KindCount}), {_phase.ToString().ToLowerInvariant()}, lift at {p.LiftSpeed:0.00} m/s";
                }
                return line + $"\nStreamed values: {mode}\n" +
                       "Mouse: press on the pad to play; Shift deeper, Q/E turn, Space while letting go lifts fast; 1/2 patch, P ramped/predicted, R script";
            }
        }
    }
}
