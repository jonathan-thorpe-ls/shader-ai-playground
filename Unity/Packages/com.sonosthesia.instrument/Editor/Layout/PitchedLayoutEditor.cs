using System.Collections.Generic;
using System.Linq;
using Sonosthesia.Instrument.Pitch;
using Sonosthesia.Pitch;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Instrument.Layout.Editor
{
    /// <summary>
    /// The Inspector of a <see cref="PitchedLayout"/> (plan §5.10), in UI Toolkit: the sections
    /// Pitches, Arrangement, Elements and Channels; a pitch table with a row per slot, whose
    /// pitch field writes an override; and the problems. Every field writes the definition, and
    /// the layout is made again in the next Editor update, in the same undo step.
    /// </summary>
    [CustomEditor(typeof(PitchedLayout))]
    public sealed class PitchedLayoutEditor : UnityEditor.Editor
    {
        private static readonly Color ProblemColor = new(1f, 0.6f, 0.45f);
        private static readonly string[] BlockOf =
        {
            "definition.line", "definition.keyboard", "definition.grid", "definition.ring",
            "definition.spiral", "definition.dome", "definition.free",
        };

        private PitchedLayout Layout => (PitchedLayout)target;

        private readonly List<LayoutSlot> _rows = new();
        private readonly List<LibraryEntry> _entries = new();
        private Button _tuningButton, _scaleButton, _addChannels;
        private Label _summary, _overrides;
        private HelpBox _problems, _channelProblems;
        private VisualElement _block, _byStep, _byPitch;
        private MultiColumnListView _table;
        private ArrangementKind _shownKind = (ArrangementKind)(-1);

        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            root.Add(Field("library"));

            // ---------------------------------------------------------------- pitches
            Foldout pitches = Section("Pitches");
            root.Add(pitches);
            _tuningButton = LibraryButton(pitches, "Tuning", OpenTunings);
            _scaleButton = LibraryButton(pitches, "Scale", OpenScales);
            pitches.Add(Field("definition.pitches.root"));
            pitches.Add(Field("definition.pitches.referenceA4", "Reference A4 (Hz)"));
            pitches.Add(Field("definition.pitches.middleCOctave", "Octave Of Middle C"));
            pitches.Add(Field("definition.pitches.rangeMode", "Range"));
            _byStep = new VisualElement();
            _byStep.Add(Field("definition.pitches.firstStep"));
            _byStep.Add(Field("definition.pitches.stepCount"));
            _byPitch = new VisualElement();
            _byPitch.Add(Field("definition.pitches.lowest"));
            _byPitch.Add(Field("definition.pitches.highest"));
            pitches.Add(_byStep);
            pitches.Add(_byPitch);
            _summary = new Label { style = { marginTop = 4, marginBottom = 2, whiteSpace = WhiteSpace.Normal } };
            pitches.Add(_summary);
            pitches.Add(MakeTable());

            // ---------------------------------------------------------------- arrangement
            Foldout arrangement = Section("Arrangement");
            root.Add(arrangement);
            arrangement.Add(Field("definition.arrangement", "Kind"));
            _block = new VisualElement { style = { marginLeft = 8 } };
            arrangement.Add(_block);
            arrangement.Add(Field("definition.order"));
            arrangement.Add(Field("definition.sizeByPitch", "Size By Pitch"));

            // ---------------------------------------------------------------- elements
            Foldout elements = Section("Elements");
            root.Add(elements);
            elements.Add(Field("definition.templates"));
            VisualElement templateRow = Row();
            templateRow.Add(new Label("Add A Shipped Template") { style = { flexGrow = 1, unityTextAlign = TextAnchor.MiddleLeft } });
            foreach (string shipped in ElementTemplates.Names)
            {
                string name = shipped;
                templateRow.Add(new Button(() => AddShippedTemplate(name)) { text = name, tooltip = $"Add a copy of the shipped '{name}' template (a primitive, its contact and profile)" });
            }
            elements.Add(templateRow);
            elements.Add(Field("definition.defaultTemplate"));
            elements.Add(Field("definition.classTemplates", "Templates By Class"));
            elements.Add(Field("definition.colors"));
            VisualElement overrideRow = Row();
            _overrides = new Label { style = { flexGrow = 1, unityTextAlign = TextAnchor.MiddleLeft } };
            overrideRow.Add(_overrides);
            overrideRow.Add(new Button(() => LayoutEditorHooks.ClearOverrides(Layout)) { text = "Clear Overrides" });
            overrideRow.Add(new Button(DetachWithConfirmation) { text = "Detach", tooltip = "Keep the objects as they are and remove the layout that manages them" });
            elements.Add(overrideRow);
            elements.Add(Field("definition.overrides"));

            // ---------------------------------------------------------------- channels
            Foldout channels = Section("Channels");
            root.Add(channels);
            channels.Add(Field("definition.channels"));
            _channelProblems = new HelpBox("", HelpBoxMessageType.Warning);
            channels.Add(_channelProblems);
            _addChannels = new Button(() =>
            {
                LayoutEditorHooks.AddMissingChannels(Layout);
                Refresh();
            }) { text = "Add The Missing Channels To The Hub" };
            channels.Add(_addChannels);

            // ---------------------------------------------------------------- problems
            _problems = new HelpBox("", HelpBoxMessageType.Warning) { style = { marginTop = 6 } };
            root.Add(_problems);

            root.TrackSerializedObjectValue(serializedObject, _ => Refresh());
            root.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                Layout.Rebuilt += OnRebuilt;
                Refresh();
            });
            root.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                if (target != null) Layout.Rebuilt -= OnRebuilt;
            });
            return root;
        }

        private void OnRebuilt(PitchedLayout _) => Refresh();

        // ------------------------------------------------------------------ building blocks

        /// <summary>Adds a copy of a shipped template, renamed if the layout has one of that name: one undo step.</summary>
        private void AddShippedTemplate(string shipped)
        {
            LayoutEditorHooks.Change(Layout, $"Add Template {shipped}", d =>
            {
                ElementTemplate made = ElementTemplates.Make(shipped);
                string name = made.name;
                for (int n = 2; d.Template(name) != null; n++) name = $"{made.name} {n}";
                made.name = name;
                d.templates.Add(made);
            });
        }

        private static Foldout Section(string title) => new() { text = title, value = true, style = { marginTop = 6 } };

        private static VisualElement Row() => new() { style = { flexDirection = FlexDirection.Row, marginTop = 2 } };

        private PropertyField Field(string path, string label = null)
        {
            SerializedProperty property = serializedObject.FindProperty(path);
            PropertyField field = label == null ? new PropertyField(property) : new PropertyField(property, label);
            return field;
        }

        private static Button LibraryButton(VisualElement parent, string label, System.Action open)
        {
            VisualElement row = Row();
            row.AddToClassList(BaseField<string>.ussClassName);
            Label name = new(label) { style = { minWidth = 120, unityTextAlign = TextAnchor.MiddleLeft } };
            name.AddToClassList(BaseField<string>.labelUssClassName);
            Button button = new(open) { style = { flexGrow = 1, unityTextAlign = TextAnchor.MiddleLeft } };
            row.Add(name);
            row.Add(button);
            parent.Add(row);
            return button;
        }

        private void SetString(string path, string value)
        {
            serializedObject.Update();
            serializedObject.FindProperty(path).stringValue = value;
            serializedObject.ApplyModifiedProperties();
        }

        private void OpenTunings()
        {
            PitchLibrary library = Layout.Library;
            if (library == null) return;
            library.TuningEntries(_entries);
            new LibraryDropdown("Tunings", new List<LibraryEntry>(_entries), 0, false,
                (entry, _) => SetString("definition.pitches.tuning", entry.Id)).Show(_tuningButton.worldBound);
        }

        private void OpenScales()
        {
            PitchLibrary library = Layout.Library;
            if (library == null) return;
            library.ScaleEntries(_entries);
            int size = (Layout.PitchSet ?? Layout.Solve()).Tuning.Size;
            new LibraryDropdown("Scales", new List<LibraryEntry>(_entries), size, true, (entry, none) =>
            {
                serializedObject.Update();
                serializedObject.FindProperty("definition.pitches.scale").stringValue = none ? "" : entry.Id;
                // A scale of another size brings its own tuning.
                if (!none && entry.Size != size && library.TryGetScale(entry.Id, out Pitch.Scale scale, out _))
                    serializedObject.FindProperty("definition.pitches.tuning").stringValue = scale.DefaultTuning;
                serializedObject.ApplyModifiedProperties();
            }).Show(_scaleButton.worldBound);
        }

        private void DetachWithConfirmation()
        {
            if (EditorUtility.DisplayDialog("Detach the layout",
                    $"Keep the {Layout.transform.childCount} objects of '{Layout.name}' as they are and remove the layout that manages them? Undo brings it back.",
                    "Detach", "Cancel"))
                LayoutEditorHooks.Detach(Layout);
        }

        // ------------------------------------------------------------------ the pitch table

        private VisualElement MakeTable()
        {
            _table = new MultiColumnListView
            {
                itemsSource = _rows,
                fixedItemHeight = 20,
                showAlternatingRowBackgrounds = AlternatingRowBackground.ContentOnly,
                selectionType = SelectionType.Single,
                style = { maxHeight = 260, marginTop = 2 },
            };
            AddColumn("Slot", 40, () => new Label(), (e, s) => ((Label)e).text = s.Id.ToString());
            AddColumn("Label", 80, () => new Label(), (e, s) => ((Label)e).text = s.Ghost ? $"({s.Label})" : s.Label);
            AddColumn("Pitch", 80, MakePitchCell, BindPitchCell);
            AddColumn("Note", 60, () => new Label(), (e, s) => ((Label)e).text = s.Pitch.ToString("0.00"));
            AddColumn("Hz", 64, () => new Label(), (e, s) => ((Label)e).text = PitchNotation.FormatFrequency(NoteFrequency.OfNote(s.Pitch)));
            AddColumn("±12", 48, () => new Label(), (e, s) =>
            {
                double cents = PitchNotation.CentsFromEqual(s.Pitch);
                ((Label)e).text = System.Math.Abs(cents) < 0.05 ? "0" : cents.ToString("+0.0;-0.0");
            });
            AddColumn("Pin", 34, MakePinCell, BindPinCell);
            _table.selectionChanged += chosen =>
            {
                foreach (object o in chosen)
                    if (o is LayoutSlot slot && Layout.ElementOf(slot.Id) is PitchedElement element)
                    {
                        EditorGUIUtility.PingObject(element.gameObject);
                        SceneView.lastActiveSceneView?.Repaint();
                    }
            };
            return _table;
        }

        private void AddColumn(string title, float width, System.Func<VisualElement> make, System.Action<VisualElement, LayoutSlot> bind)
        {
            _table.columns.Add(new Column
            {
                title = title,
                width = width,
                stretchable = title == "Pitch",
                makeCell = make,
                bindCell = (e, i) =>
                {
                    if (i >= 0 && i < _rows.Count) bind(e, _rows[i]);
                },
            });
        }

        private VisualElement MakePitchCell()
        {
            TextField field = new() { isDelayed = true, tooltip = TypedPitchDrawer.Hint + ". Empty: the slot's own pitch again." };
            field.RegisterValueChangedCallback(e =>
            {
                if (field.userData is not int id) return;
                string text = e.newValue?.Trim() ?? "";
                LayoutEditorHooks.Change(Layout, "Pitch Of A Slot", d =>
                {
                    if (text.Length == 0)
                    {
                        d.ClearOverride(id, OverrideParts.Pitch);
                        return;
                    }
                    SlotOverride entry = d.OverrideOrNew(id);
                    entry.parts |= OverrideParts.Pitch;
                    entry.pitch = new TypedPitch(text, entry.pitch?.note ?? 60f);
                });
            });
            return field;
        }

        private static void BindPitchCell(VisualElement cell, LayoutSlot slot)
        {
            TextField field = (TextField)cell;
            field.userData = slot.Id;
            field.SetValueWithoutNotify((slot.Overridden & OverrideParts.Pitch) != 0 ? slot.PitchText : "");
            field.textEdition.placeholder = slot.PitchText;
            field.style.unityFontStyleAndWeight = (slot.Overridden & OverrideParts.Pitch) != 0 ? FontStyle.Bold : FontStyle.Normal;
        }

        private VisualElement MakePinCell()
        {
            Toggle toggle = new() { tooltip = "Pinned: the slot keeps the pose it was given. Clear to let the arrangement place it again." };
            toggle.RegisterValueChangedCallback(e =>
            {
                if (toggle.userData is not int id) return;
                PitchedElement element = Layout.ElementOf(id);
                if (e.newValue && element != null)
                    LayoutEditorHooks.SetPose(Layout, id, element.transform.localPosition, element.transform.localRotation);
                else if (!e.newValue)
                    LayoutEditorHooks.Change(Layout, "Unpin", d => d.ClearOverride(id, OverrideParts.Pose));
            });
            return toggle;
        }

        private static void BindPinCell(VisualElement cell, LayoutSlot slot)
        {
            Toggle toggle = (Toggle)cell;
            toggle.userData = slot.Id;
            toggle.SetValueWithoutNotify(slot.Pinned);
        }

        // ------------------------------------------------------------------ refresh

        private void Refresh()
        {
            if (target == null || _table == null) return;
            PitchedLayout layout = Layout;
            serializedObject.Update();
            PitchSet set = layout.Solve();
            LayoutDefinition d = layout.Definition;

            _tuningButton.text = $"{set.Tuning.Name}  ({set.Tuning.Id}: {set.Tuning.Size} in {set.Tuning.PeriodText})";
            _scaleButton.text = set.Scale != null ? $"{set.Scale.Name}  ({set.Scale.Id}: {set.Scale.Count} degrees)" : "None: every degree of the tuning";
            _byStep.style.display = d.pitches.rangeMode == RangeMode.Steps ? DisplayStyle.Flex : DisplayStyle.None;
            _byPitch.style.display = d.pitches.rangeMode == RangeMode.Pitches ? DisplayStyle.Flex : DisplayStyle.None;

            _rows.Clear();
            _rows.AddRange(layout.Slots);
            _rows.Sort((a, b) => a.Pitch.CompareTo(b.Pitch));
            _table.RefreshItems();
            int ghosts = _rows.Count(s => s.Ghost);
            _summary.text = $"{_rows.Count} slots{(ghosts > 0 ? $", {ghosts} of them ghosts" : "")}, from {Describe(_rows.FirstOrDefault())} to {Describe(_rows.LastOrDefault())}. The root is {PitchNotation.Describe(set.Root, d.pitches.middleCOctave, d.pitches.referenceA4)}.";
            _overrides.text = d.overrides.Count == 0 ? "No overrides" : $"{d.overrides.Count} slot{(d.overrides.Count == 1 ? " has an override" : "s have overrides")}";

            if (_shownKind != d.arrangement)
            {
                _shownKind = d.arrangement;
                _block.Clear();
                SerializedProperty block = serializedObject.FindProperty(BlockOf[(int)d.arrangement]);
                if (block != null)
                {
                    SerializedProperty end = block.GetEndProperty();
                    SerializedProperty child = block.Copy();
                    for (bool enter = true; child.NextVisible(enter) && !SerializedProperty.EqualContents(child, end); enter = false)
                    {
                        PropertyField field = new(child.Copy());
                        field.Bind(serializedObject);
                        _block.Add(field);
                    }
                }
            }

            List<string> channelProblems = new();
            layout.CheckChannels(layout.FindHub(), channelProblems);
            _channelProblems.text = string.Join("\n", channelProblems);
            _channelProblems.style.display = channelProblems.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _addChannels.style.display = layout.WithMissingChannels(layout.FindHub()) != null ? DisplayStyle.Flex : DisplayStyle.None;

            IReadOnlyList<string> problems = layout.Problems;
            _problems.text = problems.Count == 0 ? "" : string.Join("\n", problems);
            _problems.style.display = problems.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private string Describe(LayoutSlot slot) =>
            slot.Label == null ? "nothing" : $"{slot.Label} ({PitchNotation.NoteName(slot.Pitch, Layout.Definition.pitches.middleCOctave, Layout.Definition.pitches.referenceA4)})";
    }
}
