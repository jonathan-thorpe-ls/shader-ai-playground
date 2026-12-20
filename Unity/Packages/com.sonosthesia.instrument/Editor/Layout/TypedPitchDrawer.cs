using Sonosthesia.Instrument.Pitch;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Instrument.Layout.Editor
{
    /// <summary>
    /// The pitch field (plan §5.10): one text field for every notation of a pitch, and beside it
    /// what the text resolves to, as a note number, a note name and a frequency, or the problem.
    /// The text is read when it is committed (Enter or leaving the field), in the context of the
    /// layout it belongs to: its pitch set and root, its reference and its octave of middle C.
    /// A text that resolves to nothing keeps the last number, and says why.
    /// </summary>
    [CustomPropertyDrawer(typeof(TypedPitch))]
    public sealed class TypedPitchDrawer : PropertyDrawer
    {
        public const string Hint = "A note number (61.5), a note name (C#4, Bb3, C4 +14c), a frequency (440Hz), a ratio (3/2) or cents (+702c) above the root, a step (@5), a degree name (komal Re, Ga', Ni,) or a drum name (Snare)";

        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            SerializedProperty text = property.FindPropertyRelative("text");
            VisualElement row = new();
            row.AddToClassList(BaseField<string>.alignedFieldUssClassName);
            TextField field = new(property.displayName) { isDelayed = true, tooltip = Hint };
            field.AddToClassList(BaseField<string>.alignedFieldUssClassName);
            field.BindProperty(text);
            Label reading = new() { style = { marginLeft = 3, unityFontStyleAndWeight = FontStyle.Italic, whiteSpace = WhiteSpace.Normal } };
            row.Add(field);
            row.Add(reading);

            string path = property.propertyPath;
            Object owner = property.serializedObject.targetObject;
            void Show()
            {
                SerializedObject so = new(owner);
                SerializedProperty p = so.FindProperty(path);
                if (p == null) return;
                ResolvedPitch r = PitchNotation.Resolve(p.FindPropertyRelative("text").stringValue, ContextOf(owner, path));
                PitchContext c = ContextOf(owner, path);
                reading.text = r.IsValid ? PitchNotation.Describe(r.Note, c.MiddleCOctave, c.ReferenceA4) : r.Problem;
                reading.style.color = r.IsValid ? new StyleColor(StyleKeyword.Null) : new StyleColor(new Color(1f, 0.55f, 0.4f));
            }
            field.RegisterValueChangedCallback(e =>
            {
                ResolvedPitch r = PitchNotation.Resolve(e.newValue, ContextOf(owner, path));
                if (r.IsValid)
                {
                    SerializedObject so = new(owner);
                    SerializedProperty note = so.FindProperty(path + ".note");
                    if (note != null && !Mathf.Approximately(note.floatValue, (float)r.Note))
                    {
                        note.floatValue = (float)r.Note;
                        so.ApplyModifiedProperties();
                    }
                }
                Show();
            });
            row.RegisterCallback<AttachToPanelEvent>(_ => Show());
            return row;
        }

        /// <summary>
        /// The context a pitch of an object is read in: for a layout, its pitch set (without a
        /// root for the root itself); for anything else, the defaults.
        /// </summary>
        public static PitchContext ContextOf(Object owner, string path)
        {
            if (owner is not PitchedLayout layout || layout.Definition == null) return PitchContext.Default;
            PitchSetDefinition p = layout.Definition.pitches;
            if (path.EndsWith("pitches.root")) return LayoutSolver.Context(p, null);
            PitchSet set = layout.PitchSet ?? layout.Solve();
            return LayoutSolver.Context(p, set);
        }
    }
}
