using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Sonosthesia.XR
{
    /// <summary>The two modes of a workspace, chosen by the user. Unity's own mode is always "Unity's Edit Mode".</summary>
    public enum XRMode
    {
        /// <summary>The hands play: they touch what sounds, and nothing can be moved.</summary>
        Perform,
        /// <summary>The hands arrange: handles show, movable objects can be held, and nothing sounds.</summary>
        Edit,
    }

    /// <summary>
    /// What a tracked person is doing in a scene (Design §5): the mode, the selected object and the
    /// history. One per scene. It knows no rig and no toolkit: whatever turns a hand into a hold
    /// calls <see cref="BeginHold"/> and <see cref="EndHold"/>, and a test does the same.
    /// </summary>
    [NoAutoStaticsCleanup]
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-200)]
    [AddComponentMenu("Sonosthesia/XR/XR Workspace")]
    public sealed class XRWorkspace : MonoBehaviour
    {
        private static readonly List<XRWorkspace> Enabled = new();

        [Tooltip("The mode when the scene starts.")]
        [SerializeField] private XRMode startMode = XRMode.Perform;

        private readonly HashSet<object> _holds = new();
        [NonSerialized] private bool _started;
        [NonSerialized] private XRMode _mode;
        [NonSerialized] private Selectable _selected;

        /// <summary>Raised after the mode changed.</summary>
        public event Action<XRMode> ModeChanged;

        /// <summary>Raised after another object was selected, or none.</summary>
        public event Action<Selectable> SelectionChanged;

        public XRHistory History { get; } = new();

        public XRMode Mode => _started ? _mode : startMode;

        public bool IsEditing => Mode == XRMode.Edit;

        /// <summary>Whether something is held that keeps the mode as it is.</summary>
        public bool IsHolding => _holds.Count > 0;

        /// <summary>The object the handles and the panel are about, after the hand has let go; null for none.</summary>
        public Selectable Selected => _selected != null ? _selected : null;

        public void Configure(XRMode mode) => startMode = mode;

        /// <summary>Changes the mode; false while something is held, and nothing changes.</summary>
        public bool SetMode(XRMode mode)
        {
            if (Mode == mode) return true;
            if (IsHolding) return false;
            _started = true;
            _mode = mode;
            ModeChanged?.Invoke(mode);
            return true;
        }

        public bool ToggleMode() => SetMode(Mode == XRMode.Perform ? XRMode.Edit : XRMode.Perform);

        /// <summary>Selects an object, or none with null. A press on the panel never calls it.</summary>
        public void Select(Selectable target)
        {
            if (target != null && !target.isActiveAndEnabled) return;
            if (ReferenceEquals(_selected, target)) return;
            _selected = target;
            SelectionChanged?.Invoke(target);
        }

        /// <summary>Says that a holder (one per hand and object) holds something, so that the mode stays.</summary>
        public void BeginHold(object holder)
        {
            if (holder != null) _holds.Add(holder);
        }

        public void EndHold(object holder)
        {
            if (holder != null) _holds.Remove(holder);
        }

        /// <summary>Undoes the last step; not while something is held, whose own step is not made yet.</summary>
        public bool Undo() => !IsHolding && History.Undo();

        /// <summary>Does the last step undone again; not while something is held.</summary>
        public bool Redo() => !IsHolding && History.Redo();

        /// <summary>The workspace of a scene; if it has none, the first enabled anywhere; or null.</summary>
        public static XRWorkspace Of(Scene scene)
        {
            foreach (XRWorkspace workspace in Enabled)
                if (workspace.gameObject.scene == scene) return workspace;
            return Enabled.Count > 0 ? Enabled[0] : null;
        }

        internal void Forget(Selectable gone)
        {
            if (ReferenceEquals(_selected, gone)) Select(null);
        }

        internal static void ForgetEverywhere(Selectable gone)
        {
            for (int i = 0; i < Enabled.Count; i++) Enabled[i].Forget(gone);
        }

        private void OnEnable()
        {
            if (!_started)
            {
                _mode = startMode;
                _started = true;
            }
            if (!Enabled.Contains(this)) Enabled.Add(this);
        }

        private void OnDisable()
        {
            Enabled.Remove(this);
            _holds.Clear();
        }
    }
}
