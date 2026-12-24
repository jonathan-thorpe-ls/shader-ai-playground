using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Sonosthesia.XR.Toolkit
{
    /// <summary>
    /// An object that one hand or two can move and turn in <i>Edit</i> (Design §6), near or at the
    /// end of the ray. It writes its transform and nothing else: it needs no rigidbody, and one that
    /// physics moves is held still for the time of the hold. From the first hand to the last is one
    /// step of the history. It never changes size.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/XR/Movable")]
    public sealed class Movable : XRHold
    {
        [SerializeField] private MoveRules rules = MoveRules.Default;

        [Tooltip("What moves; this object if empty. A grip moves the instrument it belongs to.")]
        [SerializeField] private Transform target;

        [Tooltip("For a tool, such as the panel, and not for what is worked on: it can be held in Perform too, and moving it is no step of the history.")]
        [SerializeField] private bool isTool;

        [NonSerialized] private MoveDrag _drag;
        [NonSerialized] private Pose _before;
        [NonSerialized] private Rigidbody _body;
        [NonSerialized] private bool _wasKinematic;
        [NonSerialized] private RigidbodyInterpolation _interpolation;

        public MoveRules Rules
        {
            get => rules;
            set
            {
                rules = value;
                if (IsHeld) HandsChanged();
            }
        }

        /// <summary>A tool can be held in both modes, and moving it is no step of the history.</summary>
        public bool IsTool
        {
            get => isTool;
            set => isTool = value;
        }

        public override bool CanHold => isTool || base.CanHold;

        public Transform Target
        {
            get => target != null ? target : transform;
            set => target = value;
        }

        public void Configure(MoveRules moveRules, Transform moved = null)
        {
            rules = moveRules;
            target = moved;
        }

        protected override void Awake()
        {
            base.Awake();
            selectMode = InteractableSelectMode.Multiple;
        }

        protected override void HoldBegan()
        {
            Transform moved = Target;
            _before = new Pose(moved.localPosition, moved.localRotation);
            if (!moved.TryGetComponent(out _body)) return;
            _wasKinematic = _body.isKinematic;
            _interpolation = _body.interpolation;
            _body.isKinematic = true;
            _body.interpolation = RigidbodyInterpolation.None;
        }

        protected override void HandsChanged()
        {
            Transform moved = Target;
            Pose now = new(moved.position, moved.rotation);
            _drag = interactorsSelecting.Count > 1 ? MoveDrag.Press(now, HandPose(0), HandPose(1)) : MoveDrag.Press(now, HandPose(0));
        }

        protected override void HoldMoved()
        {
            Transform moved = Target;
            Pose first = HandPose(0);
            Pose pose = _drag.At(first, _drag.TwoHands ? HandPose(1) : first, rules, moved.parent);
            moved.SetPositionAndRotation(pose.position, pose.rotation);
        }

        protected override void HoldEnded()
        {
            if (_body != null)
            {
                _body.isKinematic = _wasKinematic;
                _body.interpolation = _interpolation;
                _body = null;
            }
            Transform moved = Target;
            if (moved == null || isTool || Workspace == null) return;
            Pose after = new(moved.localPosition, moved.localRotation);
            if (PoseStep.Differ(_before, after))
                Workspace.History.Record(new PoseStep("Move " + (Selectable != null ? Selectable.Title : moved.name), moved, _before, after));
        }
    }
}
