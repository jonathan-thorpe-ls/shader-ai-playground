using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Sonosthesia.Signals.Editor
{
    /// <summary>
    /// One route group in the target's Inspector (Phase 10): Parent shows for
    /// Children, the object list for List, and under the group a line with
    /// what it resolved to at the last rebuild.
    /// </summary>
    [CustomPropertyDrawer(typeof(ControlRouteGroup))]
    public sealed class ControlRouteGroupDrawer : PropertyDrawer
    {
        public const string ResolvedName = "route-group-resolved";
        public const string ParentName = "route-group-parent";
        public const string ListName = "route-group-list";

        private static readonly Regex Index = new(@"\.data\[(\d+)\]$");

        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            var root = new Foldout { value = true };
            SerializedProperty output = property.FindPropertyRelative("output");
            SerializedProperty targets = property.FindPropertyRelative("targets");

            root.Add(Field(property, "enabled", "Enabled", "Off: the group makes no routes."));
            root.Add(Field(property, "output", "Output",
                "The output names with {i} where each lane's key goes, such as spectrum.{i}.height."));
            root.Add(Field(property, "lanes", "Lanes",
                "Empty: every output of the graph that fits Output, in the graph's order. Otherwise a lane set, " +
                "such as 0..23 or kick, snare, hat, naming the outputs one by one."));
            root.Add(Field(property, "targets", "Targets",
                "Children: the direct children of Parent that have the slot, in sibling order. List: the objects of the list, in order."));
            PropertyField parent = Field(property, "parent", "Parent",
                "The object whose direct children receive the outputs, the first child the first output.");
            parent.name = ParentName;
            root.Add(parent);
            PropertyField list = Field(property, "list", "List", "The objects that receive the outputs, in order.");
            list.name = ListName;
            root.Add(list);
            root.Add(Field(property, "slot", "Slot", "The slot each object receives its output on, such as transform.scale3."));

            var resolved = new Label { name = ResolvedName, style = { whiteSpace = WhiteSpace.Normal, opacity = 0.8f } };
            root.Add(resolved);

            void ShowTargets()
            {
                bool children = targets.enumValueIndex == (int)ControlRouteGroupTargets.Children;
                parent.style.display = children ? DisplayStyle.Flex : DisplayStyle.None;
                list.style.display = children ? DisplayStyle.None : DisplayStyle.Flex;
                root.text = string.IsNullOrEmpty(output.stringValue) ? "Route group" : output.stringValue;
            }

            void ShowResolved()
            {
                resolved.text = ResolvedText(property);
            }

            ShowTargets();
            ShowResolved();
            root.TrackPropertyValue(property, _ => ShowTargets());
            root.schedule.Execute(ShowResolved).Every(250);
            return root;
        }

        private static PropertyField Field(SerializedProperty group, string name, string label, string tooltip) =>
            new(group.FindPropertyRelative(name), label) { tooltip = tooltip };

        /// <summary>What the group resolved to at the target's last rebuild.</summary>
        public static string ResolvedText(SerializedProperty property)
        {
            if (property.serializedObject.targetObject is not ControlSignalTarget target)
                return string.Empty;
            Match match = Index.Match(property.propertyPath);
            if (!match.Success || !int.TryParse(match.Groups[1].Value, out int index))
                return string.Empty;
            return index < target.RouteGroupSummaries.Count
                ? "Resolved: " + target.RouteGroupSummaries[index]
                : "Resolved: not yet (press Rebuild and Reset)";
        }
    }
}
