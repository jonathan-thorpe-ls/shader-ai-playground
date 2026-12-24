using System;
using System.Collections.Generic;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.XR.Toolkit;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Utilities;

namespace Sonosthesia.XR.Instrument
{
    /// <summary>
    /// The objects of an instrument as one thing to hold (Design §6): taking one pulls the
    /// arrangement by it. The instrument's objects are made again as it changes, and this follows
    /// them. What a pull does is <see cref="LayoutEditing"/>'s.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public sealed class LayoutHold : XRHold
    {
        private readonly List<PitchedElement> _elements = new();
        private readonly List<Collider> _now = new(), _parts = new();
        [NonSerialized] private LayoutEditing _editing;
        [NonSerialized] private PitchedLayout _layout;
        [NonSerialized] private HandlePoint _point;
        [NonSerialized] private HandleDrag _drag;
        [NonSerialized] private bool _pressed, _lift;
        [NonSerialized] private Vector3 _place;
        [NonSerialized] private FacingLabel _label;

        /// <summary>What is said beside the hand while an object is held: the value it changes, or why it changes none.</summary>
        public string Said => _label != null && _label.gameObject.activeSelf ? _label.Text : "";

        /// <summary>Looked for when it is needed: added in code, it comes after this one, which it requires.</summary>
        private LayoutEditing Editing => _editing != null ? _editing : _editing = GetComponent<LayoutEditing>();

        public override bool CanHold => base.CanHold && (IsHeld || Editing == null || !Editing.IsPulled);

        protected override void OnEnable()
        {
            _layout = GetComponent<PitchedLayout>();
            _layout.Rebuilt += Follow;
            Follow(_layout);
            base.OnEnable();
        }

        protected override void OnDisable()
        {
            _layout.Rebuilt -= Follow;
            base.OnDisable();
        }

        /// <summary>Takes the colliders of the objects there are now. Mostly they are the same ones, moved.</summary>
        private void Follow(PitchedLayout layout)
        {
            _now.Clear();
            layout.GetElements(_elements);
            foreach (PitchedElement element in _elements)
            {
                if (!element.gameObject.activeSelf) continue;
                element.GetComponentsInChildren(_parts);
                foreach (Collider part in _parts)
                    if (!part.isTrigger) _now.Add(part);
            }
            if (AreTheSame()) return;
            HashSet<Collider> kept = new(_now);
            for (int i = colliders.Count - 1; i >= 0; i--)
                if (colliders[i] == null || !kept.Contains(colliders[i])) UnregisterCollider(colliders[i]);
            foreach (Collider part in colliders) kept.Remove(part);
            foreach (Collider part in _now)
                if (kept.Contains(part)) RegisterCollider(part);
        }

        private bool AreTheSame()
        {
            if (_now.Count != colliders.Count) return false;
            for (int i = 0; i < _now.Count; i++)
                if (!ReferenceEquals(_now[i], colliders[i])) return false;
            return true;
        }

        private Vector3 Hand => transform.InverseTransformPoint(HandPose(0).position);

        protected override void HoldBegan()
        {
            _pressed = _lift = false;
            if (Editing == null || !Editing.isActiveAndEnabled) return;
            Vector3 at = HandPose(0).position;
            if (!XRInteractableUtility.TryGetClosestPointOnCollider(this, at, out var nearest) || nearest.collider == null) return;
            PitchedElement element = nearest.collider.GetComponentInParent<PitchedElement>();
            if (element == null) return;
            if (Editing.TryObject(element.Id, out _point)) _pressed = Editing.PressHandle(_point.Id);
            _place = _pressed ? _point.Position : element.transform.localPosition;
            Say(_pressed ? Editing.DescribeHandle(_point.Id) : Editing.Refusal(element.Id) ?? "");
        }

        protected override void HandsChanged()
        {
            if (_pressed) _drag = HandleDrag.Press(Hand, _place, _point.Constraint, _point.Axis);
        }

        protected override void HoldMoved()
        {
            if (!_pressed) return;
            _place = _drag.At(Hand, _lift);
            Editing.PullHandle(_place, Time.timeAsDouble);
            Say(Editing.DescribeHandle(_point.Id));
        }

        protected override void TriggerChanged(bool pressed)
        {
            // As a handle does: out of its plane while the trigger is held, and left where it was brought.
            if (_pressed && _lift && !pressed) _drag = HandleDrag.Press(Hand, _place, _point.Constraint, _point.Axis);
            _lift = pressed;
        }

        protected override void HoldEnded()
        {
            if (_label != null) _label.gameObject.SetActive(false);
            if (!_pressed) return;
            _pressed = false;
            Editing.ReleaseHandle();
        }

        private void Say(string words)
        {
            if (_label == null) _label = FacingLabel.Make(transform, "Said");
            _label.gameObject.SetActive(words.Length > 0);
            _label.transform.position = HandPose(0).position;
            _label.Say(words, HoldTint.Held);
        }
    }
}
