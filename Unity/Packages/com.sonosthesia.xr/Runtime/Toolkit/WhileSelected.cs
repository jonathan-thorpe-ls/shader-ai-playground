using System;
using UnityEngine;

namespace Sonosthesia.XR.Toolkit
{
    /// <summary>
    /// Something shown while its object is the selected one in <i>Edit</i>, and at no other time:
    /// its handles, its grip. It is told of a change and looks at nothing in between.
    /// </summary>
    public abstract class WhileSelected : MonoBehaviour
    {
        [NonSerialized] private XRWorkspace _workspace;
        [NonSerialized] private Selectable _selectable;

        public bool IsShown { get; private set; }

        protected XRWorkspace Workspace => _workspace;

        protected virtual void OnEnable()
        {
            _selectable = GetComponentInParent<Selectable>();
            _workspace = XRWorkspace.Of(gameObject.scene);
            if (_workspace != null)
            {
                _workspace.ModeChanged += OnMode;
                _workspace.SelectionChanged += OnSelection;
            }
            Look();
        }

        protected virtual void OnDisable()
        {
            if (_workspace != null)
            {
                _workspace.ModeChanged -= OnMode;
                _workspace.SelectionChanged -= OnSelection;
            }
            if (IsShown) Show(IsShown = false);
        }

        /// <summary>Shows or hides it.</summary>
        protected abstract void Show(bool shown);

        private void OnMode(XRMode mode) => Look();
        private void OnSelection(Selectable selected) => Look();

        private void Look()
        {
            bool shown = _workspace == null || _workspace.IsEditing && _selectable != null && _workspace.Selected == _selectable;
            if (shown != IsShown) Show(IsShown = shown);
        }
    }
}
