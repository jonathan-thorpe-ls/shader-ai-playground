using System.Text;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Sonosthesia.ProcGeo.Editor
{
    /// <summary>
    /// Default fields, then the clips the host's geometry has (or why nothing plays),
    /// and the control slots.
    /// </summary>
    [CustomEditor(typeof(PathClipPlayer))]
    [CanEditMultipleObjects]
    public sealed class PathClipPlayerEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);

            HelpBox status = new(string.Empty, HelpBoxMessageType.Info);
            root.Add(status);

            Foldout slots = new() { text = "Control Slots", value = false };
            foreach (Sonosthesia.Signals.ControlSlotDefinition slot in
                     ((PathClipPlayer)target).ControlSlotDefinitions)
            {
                Label label = new($"{slot.Name}  ({slot.Info})");
                label.selection.isSelectable = true;
                slots.Add(label);
            }
            slots.Add(new HelpBox(
                "Route a control graph output to one of these slots. A value routed to the time slot " +
                "replaces the player's clock, in seconds into the clip; the others override the fields above.",
                HelpBoxMessageType.None));
            root.Add(slots);

            root.schedule.Execute(UpdateStatus).Every(500);
            UpdateStatus();
            return root;

            void UpdateStatus()
            {
                if (target == null) return;
                PathClipPlayer player = (PathClipPlayer)target;
                if (player.Target is not ProceduralMeshRenderer host)
                {
                    Show("No host found. Put this component on a Procedural Mesh Renderer or one of its children.",
                        HelpBoxMessageType.Warning);
                    return;
                }
                if (!host.IsGenerated)
                {
                    Show("The host has not generated its geometry.", HelpBoxMessageType.Info);
                    return;
                }
                PathClipSetData clips = host.Clips;
                if (clips == null)
                {
                    Show("The host's geometry has no clips. An imported model has them when its " +
                         "armature has actions and the host uses its paths.", HelpBoxMessageType.Warning);
                    return;
                }
                if (!string.IsNullOrEmpty(player.Clip) && clips.Find(player.Clip) < 0)
                {
                    Show($"The geometry has no clip called '{player.Clip}'. {Describe(clips)}",
                        HelpBoxMessageType.Warning);
                    return;
                }
                Show(Describe(clips), HelpBoxMessageType.Info);
            }

            void Show(string text, HelpBoxMessageType type)
            {
                status.text = text;
                status.messageType = type;
            }
        }

        private static string Describe(PathClipSetData clips)
        {
            StringBuilder text = new("Clips: ");
            for (int index = 0; index < clips.ClipCount; index++)
            {
                PathClipData clip = clips.Clips[index];
                if (index > 0)
                    text.Append(", ");
                text.Append($"{clip.Name} ({clip.Duration:0.##} s{(clip.Loops ? ", loops" : string.Empty)})");
            }
            return text.Append('.').ToString();
        }
    }
}
