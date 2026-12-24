using System;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.XR.Toolkit;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.XR.Instrument
{
    /// <summary>
    /// A bar below the front edge of an instrument, there while it is selected in <i>Edit</i>: one
    /// hand or two move the whole by it, and nothing is made again.
    /// </summary>
    [NoAutoStaticsCleanup]
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/XR/Layout Grip")]
    public sealed class LayoutGrip : WhileSelected
    {
        /// <summary>How far below the edge the bar hangs, in metres.</summary>
        public const float Below = 0.05f;

        [Tooltip("Keeps the instrument upright: it turns about the vertical only. Off, it turns with the hand.")]
        [SerializeField] private bool upright = true;
        [Tooltip("An unlit material whose _BaseColor is set; the pipeline's own if empty.")]
        [SerializeField] private Material material;

        [NonSerialized] private PitchedLayout _layout;
        [NonSerialized] private Movable _grip;

        private PitchedLayout Layout => _layout != null ? _layout : _layout = GetComponent<PitchedLayout>();

        /// <summary>What a hand holds, once it has been shown.</summary>
        public Movable Grip => _grip;

        public bool Upright
        {
            get => upright;
            set
            {
                upright = value;
                if (_grip != null) _grip.Rules = Rules;
            }
        }

        private MoveRules Rules
        {
            get
            {
                MoveRules rules = MoveRules.Default;
                rules.turn = upright ? MoveTurn.Upright : MoveTurn.Free;
                return rules;
            }
        }

        public void Configure(Material grip) => material = grip;

        protected override void OnEnable()
        {
            Layout.Rebuilt += Place;
            base.OnEnable();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            Layout.Rebuilt -= Place;
        }

        private void OnDestroy()
        {
            if (_grip != null) Destroy(_grip.gameObject);
        }

        protected override void Show(bool shown)
        {
            if (_grip == null)
            {
                if (!shown) return;
                _grip = GripBar.Make(transform, material, Rules, transform);
            }
            Place(Layout);
            _grip.gameObject.SetActive(shown);
        }

        private void Place(PitchedLayout layout)
        {
            if (_grip != null) _grip.transform.localPosition = FrontEdge() + Vector3.down * Below;
        }

        /// <summary>The middle of the instrument's front edge, at its foot, in its frame: the grip hangs from there.</summary>
        public Vector3 FrontEdge()
        {
            // The slots are not saved with a scene.
            if (Layout.Slots.Count == 0) Layout.Solve();
            if (Layout.Slots.Count == 0) return Vector3.zero;
            Bounds bounds = default;
            bool any = false;
            foreach (LayoutSlot slot in Layout.Slots)
            {
                Vector3 half = slot.Size * 0.5f, reach = Vector3.zero;
                for (int axis = 0; axis < 3; axis++)
                {
                    Vector3 side = Vector3.zero;
                    side[axis] = half[axis];
                    side = slot.Rotation * side;
                    reach += new Vector3(Mathf.Abs(side.x), Mathf.Abs(side.y), Mathf.Abs(side.z));
                }
                Bounds one = new(slot.Position, reach * 2f);
                if (any) bounds.Encapsulate(one);
                else bounds = one;
                any = true;
            }
            return new Vector3(bounds.center.x, bounds.min.y, bounds.min.z);
        }
    }
}
