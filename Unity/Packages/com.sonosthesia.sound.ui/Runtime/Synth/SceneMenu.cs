// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.8, M16).

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>A scene the menu offers: the scene's name (as in the Build Settings), a title and one line about it.</summary>
    [Serializable]
    public struct SceneMenuEntry
    {
        public string scene;
        public string title;
        [TextArea] public string description;

        public SceneMenuEntry(string scene, string title, string description)
        {
            this.scene = scene;
            this.title = title;
            this.description = description;
        }
    }

    /// <summary>
    /// The scene menu (phase 4 plan §5.8): put it beside the <see cref="PanelRenderer"/> of a scene's
    /// band or panel. At each load of the document it puts a <b>Scenes</b> button in the element named
    /// <c>bandButtons</c> (where the document has one) and a full-screen list of <see cref="entries"/>
    /// over the document, hidden until the button is pressed. Choosing a row loads that scene, which
    /// ends this one and its sound; the current scene's row only closes the list. Close, or Back
    /// (Escape), closes it. Its look is <c>SceneMenu.uss</c>, which the documents with a
    /// <c>bandButtons</c> slot include. The scene builders write the same list in every scene.
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    [AddComponentMenu("Sonosthesia/Sound/Scene Menu")]
    public sealed class SceneMenu : MonoBehaviour
    {
        public const string SlotName = "bandButtons";
        public const string OpenButtonName = "scenesButton";
        public const string MenuUssClassName = "scene-menu";
        public const string HiddenUssClassName = "scene-menu--hidden";
        public const string RowUssClassName = "scene-menu__row";
        public const string CurrentRowUssClassName = "scene-menu__row--current";
        /// <summary>On the element that holds the button's slot (the band or the header).</summary>
        public const string HostUssClassName = "scene-menu__host";

        [Tooltip("The scenes offered, in order; each must be in the Build Settings to be loaded.")]
        public List<SceneMenuEntry> entries = new List<SceneMenuEntry>();
        [Tooltip("Back (Escape) also opens the list when it is closed. For scenes whose panel has no overlay of its own to close on Back, and whose band is too small to tap on a phone.")]
        public bool backOpens;

        PanelRenderer _renderer;
        Button _open;
        VisualElement _menu;
        Label _message;
        readonly List<Button> _rows = new List<Button>();

        public IReadOnlyList<SceneMenuEntry> Entries => entries;
        /// <summary>The Scenes button, once the document has a slot for it.</summary>
        public Button OpenButton => _open;
        /// <summary>The full-screen list.</summary>
        public VisualElement Menu => _menu;
        /// <summary>The list's rows, one per entry.</summary>
        public IReadOnlyList<Button> Rows => _rows;
        public bool IsOpen => _menu != null && !_menu.ClassListContains(HiddenUssClassName);
        /// <summary>The scene a row last asked to load, for tests; empty until then.</summary>
        public string LastRequested { get; private set; } = "";

        void Awake()
        {
            _renderer = GetComponent<PanelRenderer>();
            _renderer.RegisterUIReloadCallback(OnReload);
        }

        void OnDestroy()
        {
            if (_renderer != null) _renderer.UnregisterUIReloadCallback(OnReload);
            Detach();
        }

        void Detach()
        {
            if (_open != null)
            {
                _open.clicked -= Open;
                _open.parent?.parent?.RemoveFromClassList(HostUssClassName);
                _open.RemoveFromHierarchy();
            }
            _menu?.RemoveFromHierarchy();
            _open = null;
            _menu = null;
            _message = null;
            _rows.Clear();
        }

        void OnReload(PanelRenderer renderer, VisualElement root, int version)
        {
            Detach();
            VisualElement slot = root.Q(SlotName);
            if (slot == null) return;
            _open = new Button(Open) { name = OpenButtonName, text = "Scenes" };
            _open.AddToClassList("scene-menu__open");
            // The button takes the look of the buttons beside it.
            if (slot.ClassListContains("synth-band__buttons")) _open.AddToClassList("synth-band__button");
            else if (slot.ClassListContains("synth-compact__buttons")) _open.AddToClassList("synth-compact__band-button");
            slot.Add(_open);
            // The band (or header) holding the button: a layout short of room styles its other items by this.
            slot.parent?.AddToClassList(HostUssClassName);

            // The list goes over everything in the document: on the root's first child (the
            // document's top element, which carries the theme's classes) when there is one.
            VisualElement host = root.childCount > 0 ? root[0] : root;
            _menu = new VisualElement { name = "sceneMenu", pickingMode = PickingMode.Position };
            _menu.AddToClassList(MenuUssClassName);
            _menu.AddToClassList(HiddenUssClassName);
            var header = new VisualElement();
            header.AddToClassList("scene-menu__header");
            var title = new Label("Scenes");
            title.AddToClassList("scene-menu__title");
            var close = new Button(Close) { name = "sceneMenuClose", text = "Close" };
            close.AddToClassList("scene-menu__close");
            header.Add(title);
            header.Add(close);
            _menu.Add(header);
            _message = new Label { name = "sceneMenuMessage" };
            _message.AddToClassList("scene-menu__message");
            _message.style.display = DisplayStyle.None;
            _menu.Add(_message);
            var list = new ScrollView(ScrollViewMode.Vertical) { name = "sceneMenuList" };
            list.AddToClassList("scene-menu__list");
            string current = SceneManager.GetActiveScene().name;
            for (int i = 0; i < entries.Count; i++)
            {
                int index = i;
                SceneMenuEntry entry = entries[i];
                var row = new Button(() => Choose(index)) { name = "sceneRow" + i, text = "" };
                row.AddToClassList(RowUssClassName);
                if (entry.scene == current) row.AddToClassList(CurrentRowUssClassName);
                var rowTitle = new Label(string.IsNullOrEmpty(entry.title) ? entry.scene : entry.title);
                rowTitle.AddToClassList("scene-menu__row-title");
                rowTitle.pickingMode = PickingMode.Ignore;
                row.Add(rowTitle);
                if (!string.IsNullOrEmpty(entry.description))
                {
                    var text = new Label(entry.description);
                    text.AddToClassList("scene-menu__row-text");
                    text.pickingMode = PickingMode.Ignore;
                    row.Add(text);
                }
                list.Add(row);
                _rows.Add(row);
            }
            _menu.Add(list);
            host.Add(_menu);
        }

        public void Open()
        {
            if (_menu == null) return;
            _menu.RemoveFromClassList(HiddenUssClassName);
            _menu.BringToFront();
        }

        public void Close() => _menu?.AddToClassList(HiddenUssClassName);

        /// <summary>Android Back (Escape): closes the list. False when it was not open.</summary>
        public bool Back()
        {
            if (!IsOpen) return false;
            Close();
            return true;
        }

        /// <summary>
        /// Loads the scene of entry <paramref name="index"/> in place of this one; the current scene's
        /// entry only closes the list. False (with a message in the list) when the scene is not in the
        /// Build Settings.
        /// </summary>
        public bool Choose(int index)
        {
            if (index < 0 || index >= entries.Count) return false;
            string scene = entries[index].scene;
            if (scene == SceneManager.GetActiveScene().name)
            {
                Close();
                return true;
            }
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                if (_message != null)
                {
                    _message.text = "\"" + scene + "\" is not in the Build Settings.";
                    _message.style.display = DisplayStyle.Flex;
                }
                Debug.LogWarning("SceneMenu: the scene \"" + scene + "\" is not in the Build Settings.");
                return false;
            }
            LastRequested = scene;
            SceneManager.LoadScene(scene, LoadSceneMode.Single);
            return true;
        }

        void Update()
        {
            // Android reports its Back button as the Escape key. The panels close their own
            // overlays on it too; the list lies over them, so while it is open it is what Back closes.
            Keyboard keys = Keyboard.current;
            if (keys == null || !keys.escapeKey.wasPressedThisFrame) return;
            if (!Back() && backOpens) Open();
        }
    }
}
