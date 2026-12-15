using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Sonosthesia.ProcGeo.Editor
{
    /// <summary>Shows only the parametric settings that the selected shape uses.</summary>
    public sealed class ParametricGeneratorSettingsSection : GeneratorSettingsSection
    {
        private static readonly string[] FieldNames =
        {
            "uSegments", "vSegments", "width", "depth", "height", "radius",
            "tubeRadius", "minorRadius", "frequency", "phase", "twist",
            "knotP", "knotQ", "curveLength", "lissajousFrequency"
        };

        private readonly Dictionary<string, PropertyField> _fields = new();

        public override Type SettingsType => typeof(ParametricGeneratorSettings);

        public override void Build(VisualElement container, SerializedProperty generator)
        {
            _fields.Clear();
            SerializedProperty end = generator.GetEndProperty();
            SerializedProperty child = generator.Copy();
            bool enter = true;
            while (child.NextVisible(enter) && !SerializedProperty.EqualContents(child, end))
            {
                enter = false;
                if (child.name != "settings")
                {
                    container.Add(new PropertyField(child.Copy()));
                    continue;
                }
                Foldout foldout = new() { text = "Parametric Settings" };
                foreach (string name in FieldNames)
                {
                    PropertyField field = new(child.FindPropertyRelative(name));
                    _fields.Add(name, field);
                    foldout.Add(field);
                }
                container.Add(foldout);
            }
            container.Add(new HelpBox(
                "Parametric settings are bounded at 256 by 128 segments.",
                HelpBoxMessageType.Info));
        }

        public override void Refresh(GeometryGeneratorSettings current)
        {
            if (current is not ParametricGeneratorSettings parametric) return;
            HashSet<string> visible = VisibleParametricSettings(parametric.type);
            foreach (KeyValuePair<string, PropertyField> field in _fields)
                SetVisible(field.Value, visible.Contains(field.Key));
        }

        private static HashSet<string> VisibleParametricSettings(
            ParametricGeometryType type)
        {
            HashSet<string> fields = new()
            {
                "uSegments",
                "vSegments"
            };

            switch (type)
            {
                case ParametricGeometryType.Plane:
                    fields.UnionWith(new[] { "width", "depth" });
                    break;
                case ParametricGeometryType.Sine:
                    fields.UnionWith(new[]
                    {
                        "width",
                        "depth",
                        "height",
                        "frequency",
                        "phase"
                    });
                    break;
                case ParametricGeometryType.Saddle:
                    fields.UnionWith(new[] { "width", "depth", "height" });
                    break;
                case ParametricGeometryType.Twist:
                    fields.UnionWith(new[] { "width", "depth", "twist" });
                    break;
                case ParametricGeometryType.Cylinder:
                    fields.UnionWith(new[] { "radius", "depth" });
                    break;
                case ParametricGeometryType.Torus:
                    fields.UnionWith(new[] { "radius", "minorRadius" });
                    break;
                case ParametricGeometryType.Mobius:
                    fields.UnionWith(new[] { "width", "radius" });
                    break;
                case ParametricGeometryType.LineTube:
                    fields.UnionWith(new[] { "tubeRadius", "curveLength" });
                    break;
                case ParametricGeometryType.CircleTube:
                    fields.UnionWith(new[] { "tubeRadius", "radius" });
                    break;
                case ParametricGeometryType.HelixTube:
                    fields.UnionWith(new[]
                    {
                        "tubeRadius",
                        "radius",
                        "curveLength"
                    });
                    break;
                case ParametricGeometryType.LissajousTube:
                    fields.UnionWith(new[]
                    {
                        "tubeRadius",
                        "radius",
                        "phase",
                        "lissajousFrequency"
                    });
                    break;
                case ParametricGeometryType.TorusKnotTube:
                    fields.UnionWith(new[]
                    {
                        "tubeRadius",
                        "radius",
                        "minorRadius",
                        "knotP",
                        "knotQ"
                    });
                    break;
            }

            return fields;
        }
    }
}
