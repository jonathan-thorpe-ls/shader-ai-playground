using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Channels.Interaction.Editor
{
    /// <summary>
    /// The drawer of <see cref="InteractionLayers"/> (plan D3): a mask field with the names of the
    /// first <see cref="InteractionLayerSettings"/> asset in the project, or the default names.
    /// Only the Editor reads layer names; at run time a layer is a bit.
    /// </summary>
    [CustomPropertyDrawer(typeof(InteractionLayers))]
    public sealed class InteractionLayersDrawer : PropertyDrawer
    {
        /// <summary>The settings asset the drawer reads: the first in the project, or null.</summary>
        public static InteractionLayerSettings FindSettings()
        {
            string[] guids = AssetDatabase.FindAssets("t:" + nameof(InteractionLayerSettings));
            return guids.Length == 0
                ? null
                : AssetDatabase.LoadAssetAtPath<InteractionLayerSettings>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        /// <summary>The 32 names the drawer shows, in order.</summary>
        public static string[] LayerNames()
        {
            InteractionLayerSettings settings = FindSettings();
            string[] names = new string[InteractionLayers.Count];
            for (int i = 0; i < names.Length; i++)
                names[i] = settings != null ? settings.NameOf(i) : InteractionLayerSettings.DefaultName(i);
            return names;
        }

        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            SerializedProperty mask = property.FindPropertyRelative("mask");
            MaskField field = new(property.displayName, new System.Collections.Generic.List<string>(LayerNames()), mask.intValue);
            field.AddToClassList(BaseField<int>.alignedFieldUssClassName);
            field.BindProperty(mask);
            return field;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            SerializedProperty mask = property.FindPropertyRelative("mask");
            EditorGUI.BeginProperty(position, label, property);
            EditorGUI.BeginChangeCheck();
            int value = EditorGUI.MaskField(position, label, mask.intValue, LayerNames());
            if (EditorGUI.EndChangeCheck())
                mask.intValue = value;
            EditorGUI.EndProperty();
        }
    }
}
