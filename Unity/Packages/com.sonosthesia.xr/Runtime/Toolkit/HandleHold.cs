using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Sonosthesia.XR.Toolkit
{
    /// <summary>
    /// One handle a hand can pull (Design §6): a ball, its line, and its label, which gives the
    /// value while it is held. It turns the hand into calls to the <see cref="IHandleTarget"/>;
    /// where the handle may go is <see cref="HandleDrag"/>'s, and what a pull does the target's.
    /// Made by <see cref="HandleSet"/>.
    /// </summary>
    [NoAutoStaticsCleanup]
    [AddComponentMenu("")]
    public sealed class HandleHold : XRHold
    {
        /// <summary>The ball's radius, and how near a hand takes it, in metres.</summary>
        public const float Radius = 0.01f, Reach = 0.04f;

        private static readonly Color First = new(0.35f, 0.9f, 1f), Second = new(1f, 0.55f, 0.95f), Words = new(0.8f, 0.86f, 0.93f);

        [NonSerialized] private IHandleTarget _target;
        [NonSerialized] private HandlePoint _point;
        [NonSerialized] private HandleDrag _drag;
        [NonSerialized] private bool _pressed, _lift;
        [NonSerialized] private Vector3 _place, _aside;
        [NonSerialized] private LineRenderer _line;
        [NonSerialized] private FacingLabel _label;
        [NonSerialized] private HoldTint _tint;
        [NonSerialized] private Renderer _ball;

        public string Id => _point.Id;
        public string Label => _label != null ? _label.Text : "";

        /// <summary>One pull at a time: while another handle is pulled, this one cannot be taken.</summary>
        public override bool CanHold => base.CanHold && _target != null && (_pressed || !_target.IsPulled);

        /// <summary>Makes one, switched off, under a root that has the frame of the target.</summary>
        internal static HandleHold Make(Transform root, IHandleTarget target, Material material)
        {
            GameObject made = new("Handle");
            made.SetActive(false);
            made.transform.SetParent(root, false);
            SphereCollider reach = made.AddComponent<SphereCollider>();
            reach.radius = Reach;
            // Solid, as the rays pass through triggers, and in the way of nothing that physics moves.
            reach.excludeLayers = ~0;

            GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name = "Ball";
            ball.GetComponent<Collider>().enabled = false;
            Destroy(ball.GetComponent<Collider>());
            ball.transform.SetParent(made.transform, false);
            ball.transform.localScale = Vector3.one * (Radius * 2f);
            Renderer look = ball.GetComponent<Renderer>();
            look.sharedMaterial = material;
            look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            HandleHold handle = made.AddComponent<HandleHold>();
            handle._target = target;
            handle.colliders.Clear();
            handle.colliders.Add(reach);
            handle._tint = made.AddComponent<HoldTint>();
            handle._ball = look;
            handle._label = FacingLabel.Make(made.transform);

            GameObject line = new("Line");
            line.transform.SetParent(made.transform, false);
            handle._line = line.AddComponent<LineRenderer>();
            handle._line.sharedMaterial = material;
            handle._line.useWorldSpace = false;
            handle._line.widthMultiplier = 0.002f;
            handle._line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            handle._line.receiveShadows = false;
            return handle;
        }

        /// <summary>Puts it where a point is. One that is held stays with the hand.</summary>
        internal void Place(in HandlePoint point)
        {
            _point = point;
            name = "Handle " + point.Id;
            Color color = point.Group == 0 ? First : Second;
            _tint.Configure(_ball, color);
            _line.startColor = _line.endColor = color;
            if (!_pressed)
            {
                _place = point.Position;
                _aside = point.Stand - point.Position;
            }
            Draw();
        }

        private void Draw()
        {
            transform.localPosition = _place + _aside;
            // From where the value is counted, to the point, to the ball beside it.
            _line.enabled = _point.HasLine || _aside.sqrMagnitude > 1e-8f;
            if (_line.enabled)
            {
                _line.positionCount = 3;
                _line.SetPosition(0, (_point.HasLine ? _point.From : _place) - transform.localPosition);
                _line.SetPosition(1, -_aside);
                _line.SetPosition(2, Vector3.zero);
            }
            if (_pressed) _label.Say(_target.DescribeHandle(_point.Id), HoldTint.Held);
            // While something is pulled only its value is said: names would lie over it.
            else _label.Say(_target.IsPulled ? "" : _point.Label, Words);
        }

        /// <summary>
        /// Before anything else while the hand is in its reach: a point often stands at an object, and could not be taken
        /// otherwise. Beyond its reach the nearest counts, so that a hand on an object takes the object.
        /// </summary>
        public override float GetDistanceSqrToInteractor(IXRInteractor interactor)
        {
            float distance = base.GetDistanceSqrToInteractor(interactor);
            return distance < 1e-8f ? -1f : distance;
        }

        private Vector3 Hand => _target.Frame.InverseTransformPoint(HandPose(0).position);

        protected override void HoldBegan()
        {
            _lift = false;
            _pressed = _target.PressHandle(_point.Id);
        }

        protected override void HandsChanged()
        {
            if (!_pressed) return;
            _drag = HandleDrag.Press(Hand, _place, _point.Constraint, _point.Axis);
            Draw();
        }

        protected override void HoldMoved()
        {
            if (!_pressed) return;
            _place = _drag.At(Hand, _lift);
            _target.PullHandle(_place, Time.timeAsDouble);
            Draw();
        }

        protected override void TriggerChanged(bool pressed)
        {
            // It leaves its plane while the trigger is held, and goes on in the plane it was brought to: letting go of the
            // trigger a moment before the grip must not drop it.
            if (_pressed && _lift && !pressed) _drag = HandleDrag.Press(Hand, _place, _point.Constraint, _point.Axis);
            _lift = pressed;
        }

        protected override void HoldEnded()
        {
            if (!_pressed) return;
            _pressed = false;
            // The target says where the handle is now, through HandlesChanged.
            _target.ReleaseHandle();
        }
    }
}
