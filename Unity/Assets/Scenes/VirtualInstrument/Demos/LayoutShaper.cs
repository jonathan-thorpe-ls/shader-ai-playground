using System;
using System.Text;
using Sonosthesia.Instrument.Layout;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Sonosthesia.VirtualInstrument.Demos
{
    /// <summary>
    /// The scenes of Virtual Instrument Phase 3: gives a layout on curves another shape while the
    /// scene plays, through <see cref="PitchedLayout.Change"/>, the call a run-time tool would make.
    /// Space bends the curve into the next of a list, gliding there, so that the layout is made
    /// again at every step; C changes the shape of the objects, W their width, and between two
    /// curves F fills the room between them or leaves it. The curve also changes by itself when
    /// the player or the dropper rests between two runs; A turns that on or off.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Virtual Instrument/Demos/Layout Shaper")]
    [NoAutoStaticsCleanup]
    public sealed class LayoutShaper : MonoBehaviour, IDemoStatus
    {
        [Serializable]
        public sealed class CurveChoice
        {
            public string title = "";
            public CurveShape curve = new();
        }

        /// <summary>Seconds the curve takes from one shape to the next.</summary>
        public const float Glide = 0.7f;

        private static readonly TemplateShape[] Shapes = { TemplateShape.Cube, TemplateShape.Cylinder };

        [SerializeField] private PitchedLayout layout;
        [Tooltip("What plays: a Layout Dropper or a Layout Player. Its status is shown, and the curve changes when it rests.")]
        [SerializeField] private MonoBehaviour player;
        [Tooltip("The curves turned through, for a layout along one.")]
        [SerializeField] private CurveChoice[] curves = Array.Empty<CurveChoice>();
        [Tooltip("The widths turned through, in metres.")]
        [SerializeField] private float[] widths = Array.Empty<float>();
        [Tooltip("Change the curve when the player rests.")]
        [SerializeField] private bool automatic = true;

        private int _curve, _width, _shape;
        private float _gliding = -1f;
        private CurveShape _from;
        private bool _wasResting;

        public PitchedLayout Layout => layout;
        public int Changes { get; private set; }
        public bool Gliding => _gliding >= 0f;
        public bool Automatic
        {
            get => automatic;
            set => automatic = value;
        }
        public CurveChoice Curve => curves.Length > 0 ? curves[_curve] : null;

        public void Configure(PitchedLayout changed, MonoBehaviour playing, CurveChoice[] choices, float[] sizes, bool byItself)
        {
            layout = changed;
            player = playing;
            curves = choices ?? Array.Empty<CurveChoice>();
            widths = sizes ?? Array.Empty<float>();
            automatic = byItself;
        }

        private void OnEnable()
        {
            _curve = _width = _shape = 0;
            _gliding = -1f;
            _wasResting = false;
        }

        public void NextCurve()
        {
            if (layout == null || curves.Length == 0) return;
            CurveShape now = layout.Definition.curve;
            _from = new CurveShape(now.start, now.startHandle, now.end, now.endHandle);
            _curve = (_curve + 1) % curves.Length;
            _gliding = 0f;
            Changes++;
        }

        public void NextShape()
        {
            if (layout == null) return;
            _shape = (_shape + 1) % Shapes.Length;
            layout.Change(d => d.Template(d.defaultTemplate).shape = Shapes[_shape]);
            Changes++;
        }

        public void NextWidth()
        {
            if (layout == null || widths.Length == 0) return;
            _width = (_width + 1) % widths.Length;
            layout.Change(d => d.Template(d.defaultTemplate).size.x = widths[_width]);
            Changes++;
        }

        public void ToggleFill()
        {
            if (layout == null || layout.Definition.arrangement != ArrangementKind.TwoCurves) return;
            layout.Change(d => d.twoCurves.width = d.twoCurves.width == SpanWidth.Fill ? SpanWidth.Template : SpanWidth.Fill);
            Changes++;
        }

        private bool Resting => player is LayoutDropper dropper ? dropper.Resting : player is LayoutPlayer sweeping && sweeping.Resting;

        private void FixedUpdate() => Step(Time.fixedDeltaTime);

        /// <summary>Moves the curve on its way to the next by a step of time: the physics step, or a test.</summary>
        public void Step(float dt)
        {
            bool resting = Resting;
            if (automatic && resting && !_wasResting) NextCurve();
            _wasResting = resting;
            if (!Gliding) return;
            _gliding += dt;
            float t = Mathf.SmoothStep(0f, 1f, _gliding / Glide);
            CurveShape to = curves[_curve].curve;
            layout.Change(d =>
            {
                d.curve.start = Vector3.Lerp(_from.start, to.start, t);
                d.curve.startHandle = Vector3.Lerp(_from.startHandle, to.startHandle, t);
                d.curve.end = Vector3.Lerp(_from.end, to.end, t);
                d.curve.endHandle = Vector3.Lerp(_from.endHandle, to.endHandle, t);
            });
            if (_gliding >= Glide) _gliding = -1f;
        }

#if ENABLE_INPUT_SYSTEM
        private void Update()
        {
            Keyboard keys = Keyboard.current;
            if (keys == null) return;
            if (keys.spaceKey.wasPressedThisFrame) NextCurve();
            if (keys.cKey.wasPressedThisFrame) NextShape();
            if (keys.wKey.wasPressedThisFrame) NextWidth();
            if (keys.fKey.wasPressedThisFrame) ToggleFill();
            if (keys.aKey.wasPressedThisFrame) automatic = !automatic;
        }
#endif

        public string Status
        {
            get
            {
                StringBuilder s = new();
                if (layout != null)
                {
                    LayoutDefinition d = layout.Definition;
                    ElementTemplate template = d.Template(d.defaultTemplate);
                    if (curves.Length > 0) s.Append("Curve: ").Append(Curve.title).Append(" (Space)   ").Append(automatic ? "changing by itself (A to stop)" : "still (A to change by itself)").AppendLine();
                    s.Append(layout.name).Append(": ").Append(template.shape).Append(" (C)   ").Append(Arrangements.Millimetres(template.size.x)).Append(" wide (W)");
                    if (d.arrangement == ArrangementKind.TwoCurves) s.Append("   ").Append(d.twoCurves.width == SpanWidth.Fill ? "filling the room" : "the template's width").Append(" (F)");
                    s.AppendLine();
                }
                if (player is IDemoStatus status) s.Append(status.Status);
                return s.ToString();
            }
        }
    }
}
