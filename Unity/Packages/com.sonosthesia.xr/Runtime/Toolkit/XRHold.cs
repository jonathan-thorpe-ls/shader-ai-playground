using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Sonosthesia.XR.Toolkit
{
    /// <summary>
    /// What a hand can hold, on the Toolkit's base class (Design §6). It can be held in <i>Edit</i>
    /// only, by the near-and-far interactor of a controller and never by a fingertip. In both modes
    /// pointing at it and pressing the trigger selects its <see cref="Selectable"/>, if it has one.
    /// <para>
    /// This class turns the Toolkit's events into calls and holds no other logic: what a hold does is
    /// worked out in the core, where a test needs no rig.
    /// </para>
    /// </summary>
    public abstract class XRHold : XRBaseInteractable
    {
        [NonSerialized] private XRWorkspace _workspace;
        [NonSerialized] private Selectable _selectable;
        [NonSerialized] private bool _began;

        /// <summary>The workspace of this object's scene, or null: it can then always be held.</summary>
        public XRWorkspace Workspace => _workspace != null ? _workspace : _workspace = XRWorkspace.Of(gameObject.scene);

        /// <summary>What a hold or a press selects: this object's, or that of the object it is a part of.</summary>
        public Selectable Selectable
        {
            get => _selectable != null ? _selectable : _selectable = GetComponentInParent<Selectable>();
            set => _selectable = value;
        }

        /// <summary>Whether a hand could take it now.</summary>
        public virtual bool CanHold => Workspace == null || Workspace.IsEditing;

        public bool IsHeld => _began;

        /// <summary>Raised when it is taken, let go, pointed at or no longer pointed at.</summary>
        public event Action StateChanged;

        public override bool IsHoverableBy(IXRHoverInteractor interactor) =>
            base.IsHoverableBy(interactor) && interactor is not XRPokeInteractor && (CanHold || Selectable != null);

        public override bool IsSelectableBy(IXRSelectInteractor interactor) =>
            base.IsSelectableBy(interactor) && interactor is not XRPokeInteractor && (CanHold || interactorsSelecting.Contains(interactor));

        protected override void Awake()
        {
            base.Awake();
            // How near a thing is to a hand is told from its surface: one made of many objects has no useful middle.
            distanceCalculationMode = DistanceCalculationMode.ColliderVolume;
        }

        /// <summary>A first hand took it.</summary>
        protected abstract void HoldBegan();

        /// <summary>The hands that hold it are others: one joined, or one of two left. Called after <see cref="HoldBegan"/> too.</summary>
        protected abstract void HandsChanged();

        /// <summary>A frame in which it is held, after the hands have moved.</summary>
        protected abstract void HoldMoved();

        /// <summary>The last hand let go, was lost, or the object is being switched off.</summary>
        protected abstract void HoldEnded();

        /// <summary>The trigger of a hand that holds it.</summary>
        protected virtual void TriggerChanged(bool pressed) { }

        /// <summary>Where a hand holds: at the controller when near, on the ray where it hit when far.</summary>
        protected Pose HandPose(int index)
        {
            Transform attach = interactorsSelecting[index].GetAttachTransform(this);
            return new Pose(attach.position, attach.rotation);
        }

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            if (!_began)
            {
                _began = true;
                if (Workspace != null)
                {
                    Workspace.BeginHold(this);
                    if (Selectable != null) Workspace.Select(Selectable);
                }
                HoldBegan();
            }
            HandsChanged();
            StateChanged?.Invoke();
        }

        protected override void OnSelectExited(SelectExitEventArgs args)
        {
            base.OnSelectExited(args);
            if (interactorsSelecting.Count > 0) HandsChanged();
            else End();
            StateChanged?.Invoke();
        }

        protected override void OnHoverEntered(HoverEnterEventArgs args)
        {
            base.OnHoverEntered(args);
            StateChanged?.Invoke();
        }

        protected override void OnHoverExited(HoverExitEventArgs args)
        {
            base.OnHoverExited(args);
            StateChanged?.Invoke();
        }

        protected override void OnActivated(ActivateEventArgs args)
        {
            base.OnActivated(args);
            if (_began) TriggerChanged(true);
            else if (Workspace != null && Selectable != null) Workspace.Select(Selectable);
        }

        protected override void OnDeactivated(DeactivateEventArgs args)
        {
            base.OnDeactivated(args);
            if (_began) TriggerChanged(false);
        }

        public override void ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase updatePhase)
        {
            base.ProcessInteractable(updatePhase);
            if (_began && updatePhase == XRInteractionUpdateOrder.UpdatePhase.Dynamic && interactorsSelecting.Count > 0) HoldMoved();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            End();
        }

        private void End()
        {
            if (!_began) return;
            _began = false;
            HoldEnded();
            // Not the property: at the end of a scene the workspace may be gone already.
            if (_workspace != null) _workspace.EndHold(this);
        }
    }
}
