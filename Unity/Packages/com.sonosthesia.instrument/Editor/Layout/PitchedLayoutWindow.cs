using System.Collections.Generic;
using System.Linq;
using Sonosthesia.Instrument.Pitch;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Scale = Sonosthesia.Instrument.Pitch.Scale;

namespace Sonosthesia.Instrument.Layout.Editor
{
    /// <summary>
    /// The window of pitched layouts (plan §5.10), menu *Sonosthesia > Virtual Instrument >
    /// Pitched Layouts > Window*. Two pages:
    /// <list type="bullet">
    /// <item><b>Library</b>: the tunings and scales with a search and a filter by family, the
    /// source and description of each, and a ruler that draws the degrees of the chosen tuning
    /// and scale against 12 equal steps, with the cents of each; the choice can be given to the
    /// selected layout.</item>
    /// <item><b>Presets</b>: the presets of the project, a button that makes a layout from one in
    /// the open scene, and one that saves the selected layout as a preset.</item>
    /// </list>
    /// Everything it computes comes from the runtime assemblies; it only shows and calls (rule 4).
    /// </summary>
    public sealed class PitchedLayoutWindow : EditorWindow
    {
        private const string AllFamilies = "All families";
        private const float RulerHeight = 132f;

        private static readonly Color Background = new(0.16f, 0.16f, 0.17f);
        private static readonly Color TwelveColor = new(0.45f, 0.45f, 0.48f);
        private static readonly Color TuningColor = new(0.55f, 0.75f, 0.95f);
        private static readonly Color ScaleColor = new(1f, 0.8f, 0.45f);

        private readonly List<LibraryEntry> _allTunings = new();
        private readonly List<LibraryEntry> _allScales = new();
        private readonly List<LibraryEntry> _tunings = new();
        private readonly List<LibraryEntry> _scales = new();
        private List<LayoutPreset> _presets = new();

        private PitchLibrary _library;
        private string _tuningId = PitchLibrary.EqualTwelve, _scaleId = "ionian";
        private Tuning _tuning;
        private Scale _scale;

        private VisualElement _libraryPage, _presetPage;
        private ToolbarToggle _libraryTab, _presetTab;
        private TextField _search;
        private DropdownField _family;
        private ListView _tuningList, _scaleList, _presetList;
        private Label _title, _meta, _source, _description, _use;
        private Label _presetTitle, _presetMeta, _presetDescription;
        private IMGUIContainer _ruler;
        private Button _useButton, _makeButton, _saveButton;

        public PitchLibrary Library => _library;
        public IReadOnlyList<LibraryEntry> ShownTunings => _tunings;
        public IReadOnlyList<LibraryEntry> ShownScales => _scales;
        public IReadOnlyList<LayoutPreset> Presets => _presets;
        public Tuning ChosenTuning => _tuning;
        public Scale ChosenScale => _scale;

        [MenuItem("Sonosthesia/Virtual Instrument/Pitched Layouts/Window", priority = 0)]
        public static PitchedLayoutWindow Open()
        {
            PitchedLayoutWindow window = GetWindow<PitchedLayoutWindow>();
            window.titleContent = new GUIContent("Pitched Layouts");
            window.minSize = new Vector2(560f, 420f);
            window.Show();
            return window;
        }

        private void OnEnable()
        {
            Selection.selectionChanged += OnSelection;
            EditorApplication.projectChanged += OnProject;
        }

        private void OnDisable()
        {
            Selection.selectionChanged -= OnSelection;
            EditorApplication.projectChanged -= OnProject;
        }

        public void CreateGUI()
        {
            _library = AssetDatabase.LoadAssetAtPath<PitchLibrary>(PitchLibrary.DefaultPath);
            VisualElement root = rootVisualElement;
            root.Clear();

            Toolbar toolbar = new();
            _libraryTab = new ToolbarToggle { text = "Library", value = true };
            _presetTab = new ToolbarToggle { text = "Presets" };
            _libraryTab.RegisterValueChangedCallback(e => ShowPage(e.newValue ? 0 : 1));
            _presetTab.RegisterValueChangedCallback(e => ShowPage(e.newValue ? 1 : 0));
            toolbar.Add(_libraryTab);
            toolbar.Add(_presetTab);
            root.Add(toolbar);

            _libraryPage = MakeLibraryPage();
            _presetPage = MakePresetPage();
            root.Add(_libraryPage);
            root.Add(_presetPage);

            Reload();
            ShowPage(0);
        }

        /// <summary>0 for the library, 1 for the presets.</summary>
        public void ShowPage(int page)
        {
            if (_libraryPage == null) return;
            _libraryPage.style.display = page == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _presetPage.style.display = page == 1 ? DisplayStyle.Flex : DisplayStyle.None;
            _libraryTab.SetValueWithoutNotify(page == 0);
            _presetTab.SetValueWithoutNotify(page == 1);
        }

        // ------------------------------------------------------------------ library

        private VisualElement MakeLibraryPage()
        {
            VisualElement page = new() { style = { flexGrow = 1, paddingLeft = 4, paddingRight = 4, paddingTop = 4 } };
            VisualElement filters = new() { style = { flexDirection = FlexDirection.Row, flexShrink = 0, minHeight = 22 } };
            _search = new TextField { style = { flexGrow = 1 } };
            _search.textEdition.placeholder = "Search tunings and scales";
            _search.RegisterValueChangedCallback(_ => Filter());
            _family = new DropdownField(new List<string> { AllFamilies }, 0) { style = { width = 160 } };
            _family.RegisterValueChangedCallback(_ => Filter());
            filters.Add(_search);
            filters.Add(_family);
            page.Add(filters);

            TwoPaneSplitView split = new(0, 250f, TwoPaneSplitViewOrientation.Horizontal) { style = { flexGrow = 1, marginTop = 4 } };
            VisualElement lists = new() { style = { minWidth = 180, flexGrow = 1 } };
            lists.Add(Heading("Tunings"));
            _tuningList = EntryList(_tunings, ChooseTuning);
            _tuningList.style.height = 150;
            _tuningList.style.flexShrink = 0;
            lists.Add(_tuningList);
            lists.Add(Heading("Scales"));
            _scaleList = EntryList(_scales, ChooseScale);
            _scaleList.style.flexGrow = 1;
            lists.Add(_scaleList);

            ScrollView details = new() { style = { paddingLeft = 8 } };
            _title = new Label { style = { unityFontStyleAndWeight = FontStyle.Bold, fontSize = 14, whiteSpace = WhiteSpace.Normal } };
            _meta = Wrapped();
            _source = Wrapped();
            _description = Wrapped();
            _ruler = new IMGUIContainer(DrawRuler) { style = { height = RulerHeight, marginTop = 6, marginBottom = 6 } };
            _use = Wrapped();
            _useButton = new Button(UseOnSelection) { text = "Use On The Selected Layout" };
            details.Add(_title);
            details.Add(_meta);
            details.Add(_ruler);
            details.Add(_source);
            details.Add(_description);
            details.Add(_use);
            details.Add(_useButton);

            split.Add(lists);
            split.Add(details);
            page.Add(split);
            return page;
        }

        private static Label Heading(string text) => new(text) { style = { unityFontStyleAndWeight = FontStyle.Bold, marginTop = 4, marginBottom = 2 } };

        private static Label Wrapped() => new() { style = { whiteSpace = WhiteSpace.Normal, marginTop = 3 } };

        private static ListView EntryList(List<LibraryEntry> source, System.Action<LibraryEntry> chosen)
        {
            ListView list = new(source, 18f, () => new Label { style = { unityTextAlign = TextAnchor.MiddleLeft, paddingLeft = 4 } },
                (element, i) =>
                {
                    LibraryEntry e = source[i];
                    ((Label)element).text = $"{e.Name}   <color=#999>{e.Family}, {e.Size}</color>";
                    element.tooltip = e.Source;
                })
            { selectionType = SelectionType.Single };
            list.selectionChanged += items =>
            {
                foreach (object item in items)
                    if (item is LibraryEntry entry) chosen(entry);
            };
            return list;
        }

        private void Reload()
        {
            _allTunings.Clear();
            _allScales.Clear();
            if (_library != null)
            {
                _library.TuningEntries(_allTunings);
                _library.ScaleEntries(_allScales);
            }
            List<string> families = new() { AllFamilies };
            families.AddRange(_allTunings.Concat(_allScales).Select(e => e.Family).Where(f => !string.IsNullOrEmpty(f)).Distinct().OrderBy(f => f));
            _family.choices = families;
            if (!families.Contains(_family.value)) _family.SetValueWithoutNotify(AllFamilies);
            Filter();
            ReloadPresets();
            Choose(_tuningId, _scaleId);
        }

        /// <summary>Shows the entries whose name, id, family or source contains the search, of the family chosen.</summary>
        public void Filter(string search = null, string family = null)
        {
            if (search != null) _search.SetValueWithoutNotify(search);
            if (family != null) _family.SetValueWithoutNotify(family);
            string text = (_search.value ?? "").Trim();
            string chosenFamily = _family.value;
            bool Keep(LibraryEntry e) =>
                (chosenFamily == AllFamilies || e.Family == chosenFamily) &&
                (text.Length == 0 || Contains(e.Name, text) || Contains(e.Id, text) || Contains(e.Family, text) || Contains(e.Source, text));
            _tunings.Clear();
            _tunings.AddRange(_allTunings.Where(Keep));
            _scales.Clear();
            _scales.AddRange(_allScales.Where(Keep));
            _tuningList.RefreshItems();
            _scaleList.RefreshItems();
        }

        private static bool Contains(string where, string what) => where != null && where.IndexOf(what, System.StringComparison.OrdinalIgnoreCase) >= 0;

        private void ChooseTuning(LibraryEntry entry) => Choose(entry.Id, _scale != null && _scale.TuningSize == entry.Size ? _scaleId : "");

        private void ChooseScale(LibraryEntry entry)
        {
            string tuning = _tuningId;
            if (_library != null && _library.TryGetScale(entry.Id, out Scale scale, out _) &&
                (_tuning == null || _tuning.Size != scale.TuningSize))
                tuning = string.IsNullOrEmpty(scale.DefaultTuning) ? PitchLibrary.EqualTwelve : scale.DefaultTuning;
            Choose(tuning, entry.Id);
        }

        /// <summary>
        /// Chooses a tuning and a scale (empty for none) and shows them: the scale's text when
        /// one is chosen, else the tuning's. A scale of another size than the tuning is set aside.
        /// </summary>
        public void Choose(string tuningId, string scaleId)
        {
            _tuningId = tuningId;
            _scaleId = scaleId ?? "";
            _tuning = null;
            _scale = null;
            string problem = null;
            if (_library != null)
            {
                if (!_library.TryGetTuning(_tuningId, out _tuning, out problem)) _tuning = null;
                if (!string.IsNullOrEmpty(_scaleId))
                {
                    if (_library.TryGetScale(_scaleId, out Scale scale, out string scaleProblem))
                    {
                        if (_tuning == null || scale.TuningSize == _tuning.Size) _scale = scale;
                        else problem = $"{scale.Name} is written for {scale.TuningSize} degrees, and {_tuning.Name} has {_tuning.Size}.";
                    }
                    else problem = scaleProblem;
                }
            }

            if (_scale != null)
            {
                _title.text = _scale.Name;
                _meta.text = $"Scale {_scale.Id}: {_scale.Count} of {_scale.TuningSize} degrees, {_scale.Family}; on {_tuning?.Name ?? _tuningId}";
                _source.text = "Source: " + _scale.Source;
                _description.text = _scale.Description;
            }
            else if (_tuning != null)
            {
                _title.text = _tuning.Name;
                _meta.text = $"Tuning {_tuning.Id}: {_tuning.Size} degrees in {_tuning.PeriodText}";
                _source.text = "Source: " + _tuning.Source;
                _description.text = _tuning.Description;
            }
            else
            {
                _title.text = "Nothing chosen";
                _meta.text = _source.text = _description.text = "";
            }
            if (problem != null) _description.text = problem;
            UpdateUse();
            _ruler.MarkDirtyRepaint();
        }

        /// <summary>
        /// The ruler: one period, left to right. Above, every hundred cents (grey): the twelve
        /// equal steps of an octave. In the middle, every degree of the tuning (blue). Below,
        /// the degrees of the scale (orange), each with its name, its cents above the root and
        /// how far it is from the nearest of the twelve.
        /// </summary>
        private void DrawRuler()
        {
            Rect area = GUILayoutUtility.GetRect(10f, RulerHeight, GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Repaint) return;
            EditorGUI.DrawRect(area, Background);
            if (_tuning == null) return;
            Rect line = new(area.x + 16f, area.y, area.width - 48f, area.height);
            double period = _tuning.PeriodCents;
            float X(double cents) => line.x + (float)(cents / period) * line.width;
            GUIStyle small = new(EditorStyles.miniLabel) { alignment = TextAnchor.UpperCenter, normal = { textColor = TwelveColor } };

            // The axis.
            EditorGUI.DrawRect(new Rect(line.x, area.y + 52f, line.width, 1f), new Color(0.6f, 0.6f, 0.6f));

            // Every hundred cents up to the period: the twelve steps of an octave, or their run across another period.
            for (int i = 0; i * 100.0 <= period + 1e-6; i++)
                {
                    float x = X(i * 100.0);
                    EditorGUI.DrawRect(new Rect(x, area.y + 18f, 1f, 34f), TwelveColor);
                    GUI.Label(new Rect(x - 20f, area.y + 2f, 40f, 16f), (i * 100).ToString(), small);
                }

            for (int d = 0; d <= _tuning.Size; d++)
            {
                double cents = d == _tuning.Size ? period : _tuning.DegreeCents(d);
                EditorGUI.DrawRect(new Rect(X(cents), area.y + 40f, 2f, 24f), TuningColor);
            }

            if (_scale == null) return;
            GUIStyle name = new(EditorStyles.miniBoldLabel) { alignment = TextAnchor.UpperCenter, normal = { textColor = ScaleColor } };
            GUIStyle centsStyle = new(EditorStyles.miniLabel) { alignment = TextAnchor.UpperCenter, normal = { textColor = new Color(0.85f, 0.85f, 0.85f) } };
            for (int i = 0; i < _scale.Count; i++)
            {
                double c = _tuning.DegreeCents(_scale.Degree(i));
                float x = X(c);
                EditorGUI.DrawRect(new Rect(x - 1f, area.y + 52f, 3f, 22f), ScaleColor);
                // Alternate rows of labels so that close degrees do not overlap.
                float y = area.y + 76f + (i % 2) * 26f;
                GUI.Label(new Rect(x - 40f, y, 80f, 14f), _scale.DegreeName(i), name);
                double off = PitchNotation.CentsFromEqual(c / 100.0);
                GUI.Label(new Rect(x - 40f, y + 12f, 80f, 14f), $"{c:0} ({(off >= 0 ? "+" : "")}{off:0})", centsStyle);
            }
        }

        private PitchedLayout SelectedLayout()
        {
            GameObject chosen = Selection.activeGameObject;
            return chosen == null ? null : chosen.GetComponentInParent<PitchedLayout>();
        }

        private void OnSelection()
        {
            UpdateUse();
            UpdatePresetButtons();
        }

        private void OnProject()
        {
            if (_libraryPage == null) return;
            Reload();
        }

        private void UpdateUse()
        {
            if (_use == null) return;
            PitchedLayout layout = SelectedLayout();
            _use.text = layout == null
                ? "Select a layout to give it this tuning and scale."
                : $"{layout.name}: {layout.Definition.pitches.tuning}, {(string.IsNullOrEmpty(layout.Definition.pitches.scale) ? "no scale" : layout.Definition.pitches.scale)}.";
            _useButton.SetEnabled(layout != null && _tuning != null);
        }

        /// <summary>Gives the chosen tuning and scale to the selected layout: one undo step.</summary>
        public void UseOnSelection()
        {
            PitchedLayout layout = SelectedLayout();
            if (layout == null || _tuning == null) return;
            string tuning = _tuningId, scale = _scale != null ? _scaleId : "";
            LayoutEditorHooks.Change(layout, "Change Tuning And Scale", d =>
            {
                d.pitches.tuning = tuning;
                d.pitches.scale = scale;
            });
            UpdateUse();
        }

        // ------------------------------------------------------------------ presets

        private VisualElement MakePresetPage()
        {
            VisualElement page = new() { style = { flexGrow = 1, paddingLeft = 4, paddingRight = 4, paddingTop = 4 } };
            TwoPaneSplitView split = new(0, 220f, TwoPaneSplitViewOrientation.Horizontal) { style = { flexGrow = 1 } };
            _presetList = new ListView(_presets, 20f, () => new Label { style = { unityTextAlign = TextAnchor.MiddleLeft, paddingLeft = 4 } },
                (element, i) => ((Label)element).text = _presets[i].Title);
            _presetList.selectionType = SelectionType.Single;
            _presetList.selectionChanged += _ => ShowPreset();
            VisualElement details = new() { style = { paddingLeft = 8 } };
            _presetTitle = new Label { style = { unityFontStyleAndWeight = FontStyle.Bold, fontSize = 14 } };
            _presetMeta = Wrapped();
            _presetDescription = Wrapped();
            _makeButton = new Button(() => MakeSelectedPreset()) { text = "Make In The Open Scene", style = { marginTop = 8 } };
            _saveButton = new Button(SaveSelection) { text = "Save The Selected Layout As A Preset…" };
            details.Add(_presetTitle);
            details.Add(_presetMeta);
            details.Add(_presetDescription);
            details.Add(_makeButton);
            details.Add(new Label("A layout is made under the selected object (or at the root), at the Scene view's pivot; its channels are added to its hub if it has one.")
                { style = { whiteSpace = WhiteSpace.Normal, marginTop = 4, color = new Color(0.65f, 0.65f, 0.65f) } });
            details.Add(_saveButton);
            split.Add(_presetList);
            split.Add(details);
            page.Add(split);
            return page;
        }

        private void ReloadPresets()
        {
            _presets = LayoutPresetWriter.FindAll();
            _presetList.itemsSource = _presets;
            _presetList.RefreshItems();
            if (_presetList.selectedIndex < 0 && _presets.Count > 0) _presetList.SetSelection(0);
            ShowPreset();
        }

        private LayoutPreset SelectedPreset => _presetList != null && _presetList.selectedIndex >= 0 && _presetList.selectedIndex < _presets.Count
            ? _presets[_presetList.selectedIndex] : null;

        private void ShowPreset()
        {
            LayoutPreset preset = SelectedPreset;
            if (preset == null)
            {
                _presetTitle.text = "No preset";
                _presetMeta.text = _presetDescription.text = "";
            }
            else
            {
                LayoutDefinition d = preset.NewDefinition();
                List<LayoutSlot> slots = new();
                List<string> problems = new();
                LayoutSolver.Solve(d, _library, slots, problems);
                _presetTitle.text = preset.Title;
                _presetMeta.text = $"{d.arrangement}, {slots.Count} elements; {d.pitches.tuning}{(string.IsNullOrEmpty(d.pitches.scale) ? "" : ", " + d.pitches.scale)}; " +
                                   $"templates {string.Join(", ", d.templates.Select(t => t.name))}" +
                                   (problems.Count > 0 ? $"\n{problems.Count} problem(s): {problems[0]}" : "");
                _presetDescription.text = preset.Description;
            }
            UpdatePresetButtons();
        }

        private void UpdatePresetButtons()
        {
            if (_makeButton == null) return;
            _makeButton.SetEnabled(SelectedPreset != null);
            _saveButton.SetEnabled(SelectedLayout() != null);
        }

        /// <summary>Chooses a preset of the list by its asset's name.</summary>
        public bool SelectPreset(string assetName)
        {
            int i = _presets.FindIndex(p => p.name == assetName);
            if (i < 0) return false;
            _presetList.SetSelection(i);
            ShowPreset();
            return true;
        }

        public PitchedLayout MakeSelectedPreset()
        {
            LayoutPreset preset = SelectedPreset;
            if (preset == null) return null;
            Transform parent = Selection.activeTransform;
            if (parent != null && EditorUtility.IsPersistent(parent)) parent = null;
            Vector3 place = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
            PitchedLayout made = LayoutPresetWriter.Make(preset, parent, place);
            if (made != null) Selection.activeGameObject = made.gameObject;
            return made;
        }

        private void SaveSelection()
        {
            PitchedLayout layout = SelectedLayout();
            if (layout == null) return;
            string path = EditorUtility.SaveFilePanelInProject("Save Layout As Preset", layout.name, "asset", "Where to save the preset");
            if (string.IsNullOrEmpty(path)) return;
            LayoutPresetWriter.Save(layout, path, layout.name, $"Saved from {layout.name}.");
            ReloadPresets();
        }
    }
}
