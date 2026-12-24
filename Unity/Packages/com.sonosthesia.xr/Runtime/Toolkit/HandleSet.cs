using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.XR.Toolkit
{
    /// <summary>
    /// Shows the handles of the <see cref="IHandleTarget"/> beside it, while its object is the
    /// selected one in <i>Edit</i>. It makes as many as there are points and uses them again.
    /// </summary>
    [NoAutoStaticsCleanup]
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/XR/Handle Set")]
    public sealed class HandleSet : WhileSelected
    {
        [Tooltip("An unlit material whose _BaseColor is set; the pipeline's own if empty.")]
        [SerializeField] private Material material;

        private readonly List<HandlePoint> _points = new();
        private readonly List<HandleHold> _handles = new();
        [NonSerialized] private IHandleTarget _target;
        [NonSerialized] private GameObject _root;
        [NonSerialized] private bool _arranging;

        public void Configure(Material handles) => material = handles;

        /// <summary>The handle of a point as it is shown now, or null.</summary>
        public HandleHold Handle(string id)
        {
            if (IsShown)
                foreach (HandleHold handle in _handles)
                    if (handle.gameObject.activeSelf && handle.Id == id) return handle;
            return null;
        }

        /// <summary>How many are shown now.</summary>
        public int Count => IsShown ? _points.Count : 0;

        protected override void OnEnable()
        {
            Follow(GetComponent<IHandleTarget>());
            base.OnEnable();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            Follow(null);
        }

        /// <summary>
        /// Shows the handles of a target. One that requires this component calls it as it is switched on:
        /// added in code, it does not exist yet when this one is.
        /// </summary>
        public void Follow(IHandleTarget target)
        {
            if (ReferenceEquals(target, _target)) return;
            if (_target != null) _target.HandlesChanged -= OnChanged;
            _target = target;
            if (_target == null) return;
            _target.HandlesChanged += OnChanged;
            if (IsShown) Show(true);
        }

        private void OnDestroy()
        {
            if (_root != null) Destroy(_root);
        }

        protected override void Show(bool shown)
        {
            if (_target == null || !shown && _root == null) return;
            if (_root == null)
            {
                _root = new GameObject("Handles") { hideFlags = HideFlags.DontSave };
                _root.transform.SetParent(_target.Frame, false);
                if (material == null) material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            }
            if (shown) Arrange();
            // Switched off, a handle that is held lets go.
            _root.SetActive(shown);
        }

        private void OnChanged()
        {
            if (IsShown) Arrange();
        }

        private void Arrange()
        {
            // A handle that lets go below makes its target say so again.
            if (_arranging) return;
            _arranging = true;
            _points.Clear();
            _target.CollectHandles(_points);
            for (int i = 0; i < _points.Count; i++)
            {
                if (i == _handles.Count) _handles.Add(HandleHold.Make(_root.transform, _target, material));
                HandleHold handle = _handles[i];
                // Held, and now another point's: the arrangement changed under the hand.
                if (handle.IsHeld && handle.Id != _points[i].Id) handle.gameObject.SetActive(false);
                handle.Place(_points[i]);
                if (!handle.gameObject.activeSelf) handle.gameObject.SetActive(true);
            }
            for (int i = _points.Count; i < _handles.Count; i++)
                if (_handles[i].gameObject.activeSelf) _handles[i].gameObject.SetActive(false);
            _arranging = false;
        }
    }
}
