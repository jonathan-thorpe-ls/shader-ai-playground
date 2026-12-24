using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace Sonosthesia.XR.UI
{
    /// <summary>
    /// What the panel shows: a header with the mode, undo and redo and the selected object's name,
    /// and below it the page that applies to that object (Design §7). It fills any element, so a test
    /// reads it and presses its buttons with no panel. It writes only when something changed.
    /// </summary>
    public sealed class XRPanelView : IDisposable
    {
        private readonly XRWorkspace _workspace;
        private readonly IReadOnlyList<XRPage> _pages;
        private readonly VisualElement _body;
        private readonly Label _title, _step, _nothing;
        private bool _disposed;

        public XRPanelView(VisualElement root, XRWorkspace workspace, IReadOnlyList<XRPage> pages)
        {
            Root = root;
            _workspace = workspace;
            _pages = pages;
            root.Clear();
            root.AddToClassList("xr-panel");

            VisualElement tools = new();
            tools.AddToClassList("xr-tools");
            Perform = new PressButton("Perform", () => _workspace.SetMode(XRMode.Perform));
            Perform.AddToClassList("xr-mode");
            Edit = new PressButton("Edit", () => _workspace.SetMode(XRMode.Edit));
            Edit.AddToClassList("xr-mode");
            VisualElement space = new();
            space.AddToClassList("xr-space");
            Undo = new PressButton("Undo", () => _workspace.Undo());
            Redo = new PressButton("Redo", () => _workspace.Redo());
            tools.Add(Perform);
            tools.Add(Edit);
            tools.Add(space);
            tools.Add(Undo);
            tools.Add(Redo);
            root.Add(tools);
            _step = new Label();
            _step.AddToClassList("xr-step-name");
            root.Add(_step);
            _title = new Label();
            _title.AddToClassList("xr-title");
            root.Add(_title);
            _body = new VisualElement();
            _body.AddToClassList("xr-body");
            root.Add(_body);
            _nothing = new Label("Point at something and press the trigger: this panel is then about it.");
            _nothing.AddToClassList("xr-note");

            _workspace.ModeChanged += OnMode;
            _workspace.SelectionChanged += OnSelection;
            _workspace.History.Changed += OnHistory;
            OnMode(_workspace.Mode);
            OnHistory();
            OnSelection(_workspace.Selected);
        }

        public VisualElement Root { get; }
        public PressButton Perform { get; }
        public PressButton Edit { get; }
        public PressButton Undo { get; }
        public PressButton Redo { get; }
        public string Title => _title.text;

        /// <summary>What an undo would take back, as it is written.</summary>
        public string NextUndo => _step.text;

        /// <summary>The page shown now, or null when nothing is selected or no page applies.</summary>
        public XRPage Page { get; private set; }

        public VisualElement Body => _body;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _workspace.ModeChanged -= OnMode;
            _workspace.SelectionChanged -= OnSelection;
            _workspace.History.Changed -= OnHistory;
            Turn(null, null);
        }

        private void OnMode(XRMode mode)
        {
            Perform.EnableInClassList("xr-mode--perform", mode == XRMode.Perform);
            Edit.EnableInClassList("xr-mode--edit", mode == XRMode.Edit);
        }

        private void OnHistory()
        {
            IXRStep undo = _workspace.History.NextUndo;
            Undo.SetEnabled(undo != null);
            Redo.SetEnabled(_workspace.History.NextRedo != null);
            string words = undo != null ? "Undo: " + undo.Name : "Nothing to undo";
            if (_step.text != words) _step.text = words;
        }

        private void OnSelection(Selectable selected)
        {
            _title.text = selected != null ? selected.Title : "Nothing selected";
            _title.EnableInClassList("xr-title--none", selected == null);
            XRPage found = null;
            if (selected != null)
                foreach (XRPage page in _pages)
                    if (page != null && page.isActiveAndEnabled && (found == null || page.Priority > found.Priority) && page.AppliesTo(selected))
                        found = page;
            Turn(found, selected);
        }

        private void Turn(XRPage page, Selectable selected)
        {
            if (Page != null) Page.Leave();
            _body.Clear();
            Page = page;
            if (page != null) page.Fill(_body, selected, _workspace);
            else if (selected == null) _body.Add(_nothing);
        }
    }
}
