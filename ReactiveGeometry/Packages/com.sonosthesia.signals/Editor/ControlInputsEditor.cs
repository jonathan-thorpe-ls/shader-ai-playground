using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Signals.Editor
{
    [CustomEditor(typeof(ControlInputs))]
    public sealed class ControlInputsEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var inputs = (ControlInputs)target;
            bool any = false;
            for (int index = 0; index < inputs.Entries.Count; index++)
            {
                ControlInputs.Entry entry = inputs.Entries[index];
                if (entry.kind != ControlSignalKind.Event)
                    continue;
                if (!any)
                {
                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField("Events", EditorStyles.boldLabel);
                    any = true;
                }
                if (GUILayout.Button($"Trigger '{entry.name}'"))
                    inputs.TriggerEntry(index);
            }
            if (any && inputs.Target == null)
                EditorGUILayout.HelpBox("Assign a target to deliver events.", MessageType.Info);
        }
    }
}
