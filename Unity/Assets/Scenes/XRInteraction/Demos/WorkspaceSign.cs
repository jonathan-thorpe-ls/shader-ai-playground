using System;
using Sonosthesia.XR;
using Sonosthesia.XR.Toolkit;
using TMPro;
using UnityEngine;

namespace Sonosthesia.XRInteraction.Demos
{
    /// <summary>
    /// A line in the scene that says the mode, what is selected and what an undo would take back,
    /// until there is a panel for it, what the scene is showing when it plays by itself,
    /// and why a headset did not start.
    /// </summary>
    [AddComponentMenu("Sonosthesia/XR Interaction/Demos/Workspace Sign")]
    public sealed class WorkspaceSign : MonoBehaviour
    {
        [SerializeField] private TMP_Text text;
        [SerializeField] private SimulationDirector director;

        [NonSerialized] private XRWorkspace _workspace;
        [NonSerialized] private XRSession _session;
        [NonSerialized] private string _shown;

        public string Text => text != null ? text.text : "";

        public void Configure(TMP_Text target, SimulationDirector theDirector)
        {
            text = target;
            director = theDirector;
        }

        private void OnEnable()
        {
            _workspace = XRWorkspace.Of(gameObject.scene);
            _session = FindAnyObjectByType<XRSession>();
            if (_workspace == null) return;
            _workspace.ModeChanged += OnMode;
            _workspace.SelectionChanged += OnSelection;
            _workspace.History.Changed += Write;
            Write();
        }

        private void OnDisable()
        {
            if (_workspace == null) return;
            _workspace.ModeChanged -= OnMode;
            _workspace.SelectionChanged -= OnSelection;
            _workspace.History.Changed -= Write;
        }

        private void Update()
        {
            string now = director != null && director.IsShowing ? director.Show.Now
                : _session != null ? _session.Problem : "";
            if (now == _shown) return;
            _shown = now;
            Write();
        }

        private void OnMode(XRMode mode) => Write();
        private void OnSelection(Selectable selected) => Write();

        private void Write()
        {
            if (text == null || _workspace == null) return;
            string mode = _workspace.IsEditing ? "<color=#FF9E26>EDIT</color>" : "<color=#7FD1FF>PERFORM</color>";
            string selected = _workspace.Selected != null ? _workspace.Selected.Title : "nothing";
            string undo = _workspace.History.NextUndo != null ? _workspace.History.NextUndo.Name : "nothing";
            text.text = $"{mode}    selected: {selected}    undo: {undo}\n<size=80%><color=#9AA4B2>{_shown}</color></size>";
        }
    }
}
