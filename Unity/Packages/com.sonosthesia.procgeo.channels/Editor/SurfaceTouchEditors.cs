using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.ProcGeo.Channels.Editor
{
    /// <summary>Default fields, the problem if any, and the source's counters, refreshed twice a second.</summary>
    [CustomEditor(typeof(SurfaceTouchSource))]
    public sealed class SurfaceTouchSourceEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);
            HelpBox status = new(string.Empty, HelpBoxMessageType.Info);
            root.Add(status);
            root.schedule.Execute(Update).Every(500);
            Update();
            return root;

            void Update()
            {
                if (target == null) return;
                SurfaceTouchSource source = (SurfaceTouchSource)target;
                string problem = source.Problem;
                status.messageType = problem != null ? HelpBoxMessageType.Warning : HelpBoxMessageType.Info;
                status.text = problem ?? Counters(source);
            }
        }

        /// <summary>The source's counters in one sentence.</summary>
        public static string Counters(SurfaceTouchSource source) =>
            $"{source.Begun} streams begun, {source.Ended} ended ({source.TimedOut} timed out); {source.LiveCount} live, " +
            $"{source.PendingCount} waiting. Touches filtered {source.Filtered}, late {source.Late}, dropped {source.Dropped}, " +
            $"refused by the channel {source.Refused}.";
    }

    /// <summary>Default fields, the scale as note names, and the note last given.</summary>
    [CustomEditor(typeof(SurfaceTouchPitch))]
    public sealed class SurfaceTouchPitchEditor : UnityEditor.Editor
    {
        private static readonly string[] Names = { "C", "C♯", "D", "D♯", "E", "F", "F♯", "G", "G♯", "A", "A♯", "B" };

        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);
            Label scale = new() { style = { whiteSpace = WhiteSpace.Normal, marginTop = 4 } };
            Label last = new();
            root.Add(scale);
            root.Add(last);
            root.schedule.Execute(Update).Every(500);
            Update();
            return root;

            void Update()
            {
                if (target == null) return;
                SurfaceTouchPitch pitch = (SurfaceTouchPitch)target;
                scale.text = pitch.Problem ?? $"Scale: {ScaleText(pitch)}";
                last.text = pitch.LastIndex < 0
                    ? "No note given yet."
                    : $"Last note: {NoteName(pitch.LastPitch)} (index {pitch.LastIndex}), {pitch.Given} given.";
            }
        }

        /// <summary>The scale as note names, "C4 D4 E4 …".</summary>
        public static string ScaleText(SurfaceTouchPitch pitch)
        {
            System.Text.StringBuilder text = new();
            foreach (float note in pitch.Scale)
            {
                if (text.Length > 0) text.Append(' ');
                text.Append(NoteName(note));
            }
            return text.ToString();
        }

        /// <summary>A note number as a name with its octave (60 is C4), and the cents off the nearest key when not whole.</summary>
        public static string NoteName(float note)
        {
            int key = Mathf.RoundToInt(note);
            int cents = Mathf.RoundToInt((note - key) * 100f);
            string name = $"{Names[((key % 12) + 12) % 12]}{Mathf.FloorToInt(key / 12f) - 1}";
            return cents == 0 ? name : $"{name}{(cents > 0 ? "+" : "")}{cents}¢";
        }
    }
}
