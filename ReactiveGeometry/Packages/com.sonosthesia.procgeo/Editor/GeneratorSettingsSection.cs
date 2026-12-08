using System;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Sonosthesia.ProcGeo.Editor
{
    /// <summary>
    /// Inspector section for one <see cref="GeometryGeneratorSettings"/> type, shown by the
    /// host Inspector under its generator menu. Subclasses need a default constructor and
    /// are found by type, so they can live in the assembly that defines the settings.
    /// Settings without a section get one property field per serialized child.
    /// </summary>
    public abstract class GeneratorSettingsSection
    {
        public abstract Type SettingsType { get; }

        /// <summary>Adds fields for the managed reference <paramref name="generator"/>.</summary>
        public abstract void Build(VisualElement container, SerializedProperty generator);

        /// <summary>Called after a build and whenever the serialized object changes.</summary>
        public virtual void Refresh(GeometryGeneratorSettings current)
        {
        }

        /// <summary>One property field per visible child of <paramref name="generator"/>.</summary>
        public static void AddDefaultFields(VisualElement container, SerializedProperty generator)
        {
            SerializedProperty end = generator.GetEndProperty();
            SerializedProperty child = generator.Copy();
            bool enter = true;
            while (child.NextVisible(enter) && !SerializedProperty.EqualContents(child, end))
            {
                enter = false;
                container.Add(new PropertyField(child.Copy()));
            }
        }

        public static void SetVisible(VisualElement element, bool visible)
        {
            element.style.display = visible
                ? DisplayStyle.Flex
                : DisplayStyle.None;
        }
    }
}
