using System.Collections.Generic;
using System.Text;
using Sonosthesia.Xas;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Signals.Xas.Editor
{
    /// <summary>
    /// Inspector of the XAS text components (<see cref="Xas2LabelText"/>,
    /// <see cref="Xas2MetadataText"/>): the fields, the text shown now, the
    /// problem, and beside <i>Stream</i> (or <i>Key</i>) a menu of what the
    /// playing file holds, with the chosen stream's labels and attributes
    /// below it.
    /// </summary>
    [CustomEditor(typeof(Xas2TextBehaviour), true)]
    public sealed class Xas2TextBehaviourEditor : UnityEditor.Editor
    {
        public const string ShownName = "xas2-text-shown";
        public const string ProblemName = "xas2-text-problem";
        public const string ChooseName = "xas2-text-choose";
        public const string DetailsName = "xas2-text-details";
        private const string NoFile = "No XAS 2 clip is playing for the target. Scrub or play the Timeline to list what its file holds.";

        private Label _shown;
        private HelpBox _problem;
        private Label _details;
        private string _choiceProperty;

        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            _choiceProperty = target is Xas2LabelText ? "stream" : target is Xas2MetadataText ? "key" : null;
            SerializedProperty property = serializedObject.GetIterator();
            for (bool enter = true; property.NextVisible(enter); enter = false)
            {
                if (property.name == "m_Script")
                    continue;
                var field = new PropertyField(property.Copy());
                if (property.name != _choiceProperty)
                {
                    root.Add(field);
                    continue;
                }
                var row = new VisualElement { style = { flexDirection = FlexDirection.Row } };
                field.style.flexGrow = 1;
                row.Add(field);
                row.Add(new Button(ShowChoices)
                {
                    name = ChooseName,
                    text = "▾",
                    tooltip = target is Xas2LabelText
                        ? "Choose an event stream of the file playing now."
                        : "Choose a path in the metadata of the file playing now."
                });
                root.Add(row);
                _details = new Label { name = DetailsName, style = { whiteSpace = WhiteSpace.Normal, marginLeft = 4, marginBottom = 4, opacity = 0.8f } };
                root.Add(_details);
            }

            _shown = new Label { name = ShownName, style = { whiteSpace = WhiteSpace.Normal, marginTop = 4 } };
            root.Add(_shown);
            _problem = new HelpBox(string.Empty, HelpBoxMessageType.Warning) { name = ProblemName };
            root.Add(_problem);

            root.TrackSerializedObjectValue(serializedObject, _ => Refresh());
            root.schedule.Execute(Refresh).Every(250);
            Refresh();
            return root;
        }

        /// <summary>Brings the read-only parts up to date. Public for tests.</summary>
        public void Refresh()
        {
            if (target == null || _shown == null)
                return;
            var behaviour = (Xas2TextBehaviour)target;
            _shown.text = behaviour.Shown == null ? "Showing: nothing yet." : $"Showing: \"{behaviour.Shown}\"";
            string problem = behaviour.Problem;
            _problem.text = problem ?? string.Empty;
            _problem.style.display = string.IsNullOrEmpty(problem) ? DisplayStyle.None : DisplayStyle.Flex;
            if (_details != null)
            {
                string details = Details(behaviour);
                _details.text = details;
                _details.tooltip = details;
                _details.style.display = string.IsNullOrEmpty(details) ? DisplayStyle.None : DisplayStyle.Flex;
            }
        }

        private static Xas2File PlayingFile(Xas2TextBehaviour behaviour)
        {
            Xas2TrackMixerBehaviour mixer = Xas2TrackMixerBehaviour.Find(behaviour.Target, behaviour.Source);
            if (mixer != null && mixer.TryGetPlayhead(out Xas2Playhead playhead) && playhead.File != null)
                return playhead.File;
            return behaviour.File;
        }

        private static string Details(Xas2TextBehaviour behaviour)
        {
            if (behaviour is not Xas2LabelText label)
                return null;
            Xas2File file = PlayingFile(behaviour);
            if (file == null)
                return NoFile;
            foreach (Xas2EventStreamInfo info in file.Catalogue.EventStreams)
                if (info.Name == label.Stream)
                    return Describe(info);
            return null;
        }

        /// <summary>What a stream offers a format: its kind, labels, channels and attributes.</summary>
        public static string Describe(Xas2EventStreamInfo info)
        {
            var builder = new StringBuilder();
            builder.Append(info.Semantics == Xas2Semantics.Segment ? "Segments" : "Points")
                .Append(", ").Append(info.Count).Append(" records.");
            if (info.Labels.Length > 0)
                builder.Append(" Labels: ").Append(string.Join(", ", info.Labels)).Append('.');
            if (info.Channels.Length > 0)
                builder.Append(" Channels: ").Append(string.Join(", ", info.Channels)).Append('.');
            builder.Append(" Tokens: {label}, {channel}, {number}, {count}, {start}, {duration}");
            foreach (string attribute in info.Attributes)
                builder.Append(", {").Append(attribute).Append('}');
            builder.Append('.');
            return builder.ToString();
        }

        /// <summary>The menu entries for a file: event streams for label text, metadata paths for metadata text.</summary>
        public static List<string> Choices(Xas2File file, bool streams)
        {
            var choices = new List<string>();
            if (file == null)
                return choices;
            if (streams)
            {
                foreach (Xas2EventStreamInfo info in file.Catalogue.EventStreams)
                    choices.Add(info.Name);
            }
            else
            {
                AddPaths(file.Catalogue.Metadata, null, choices);
            }
            choices.Sort(System.StringComparer.Ordinal);
            return choices;
        }

        private static void AddPaths(Xas2JsonValue value, string prefix, List<string> paths)
        {
            if (value.IsObject)
            {
                for (int index = 0; index < value.Count; index++)
                {
                    string name = value.NameAt(index);
                    AddPaths(value[name], prefix == null ? name : prefix + "." + name, paths);
                }
            }
            else if (prefix != null && (value.IsString || value.IsNumber || value.IsBoolean || value.IsArray))
            {
                paths.Add(prefix);
            }
        }

        private void ShowChoices()
        {
            var behaviour = (Xas2TextBehaviour)target;
            Xas2File file = PlayingFile(behaviour);
            var menu = new GenericMenu();
            List<string> choices = Choices(file, _choiceProperty == "stream");
            if (choices.Count == 0)
                menu.AddDisabledItem(new GUIContent(file == null ? NoFile : "The file has none."));
            SerializedProperty property = serializedObject.FindProperty(_choiceProperty);
            foreach (string choice in choices)
            {
                // A '/' in a menu path makes a submenu; keep names flat.
                string value = choice;
                menu.AddItem(new GUIContent(choice.Replace('/', '∕')), property.stringValue == choice, () =>
                {
                    serializedObject.Update();
                    serializedObject.FindProperty(_choiceProperty).stringValue = value;
                    serializedObject.ApplyModifiedProperties();
                });
            }
            menu.ShowAsContext();
        }
    }
}
