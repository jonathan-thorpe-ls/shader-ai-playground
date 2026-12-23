using System;
using System.Collections.Generic;
using System.Linq;
using Sonosthesia.Channels;
using Sonosthesia.Link.Graph;
using UnityEngine.UIElements;

namespace Sonosthesia.Link.Channels.Editor
{
    /// <summary>
    /// The fields added to a channel, one row each (plan of Phase 5, D11): a name, a type and a mode
    /// chosen from their lists, and a range when it is declared. It writes the text a channel hub's
    /// row takes, so that nobody has to know how that is spelled.
    /// </summary>
    public sealed class LinkFieldEditor : VisualElement
    {
        public sealed class Field
        {
            public string Name = "";
            public ChannelFieldType Type = ChannelFieldType.Float;
            public ChannelFieldMode Mode = ChannelFieldMode.Changing;
            public bool HasRange;
            public float Least, Most = 1f;
        }

        public readonly List<Field> Fields = new();

        /// <summary>A field was added, removed or changed.</summary>
        public event Action Changed;

        private readonly VisualElement _rows = new() { name = "field-rows" };

        public LinkFieldEditor()
        {
            Add(_rows);
            Add(new Button(() => AddField(new Field())) { text = "Add field", name = "field-add" }.Left());
        }

        /// <summary>The added fields as a channel hub's row spells them: <c>x:fixed, tint:color</c>. A float and a changing field say neither.</summary>
        public string Text => string.Join(", ", Fields.Where(f => !string.IsNullOrWhiteSpace(f.Name)).Select(f =>
            f.Name.Trim() + (f.Type != ChannelFieldType.Float ? ":" + f.Type.TextName() : "") + (f.Mode != ChannelFieldMode.Changing ? ":" + ModeName(f.Mode) : "")));

        /// <summary>The ranges declared, as rows of <see cref="LinkFieldRanges"/> for a channel.</summary>
        public LinkFieldRanges.Row[] RangesFor(string channel) =>
            Fields.Where(f => f.HasRange && !string.IsNullOrWhiteSpace(f.Name)).Select(f => new LinkFieldRanges.Row(channel, f.Name.Trim(), f.Least, f.Most)).ToArray();

        public static string ModeName(ChannelFieldMode m) => m switch { ChannelFieldMode.Fixed => "fixed", ChannelFieldMode.Final => "final", _ => "changing" };

        public void Reset()
        {
            Fields.Clear();
            Rebuild();
        }

        public void AddField(Field f)
        {
            Fields.Add(f);
            Rebuild();
        }

        private void Rebuild()
        {
            _rows.Clear();
            foreach (Field f in Fields) _rows.Add(Row(f));
            Changed?.Invoke();
        }

        private VisualElement Row(Field f)
        {
            VisualElement row = LinkUi.Row();
            void Edit<T>(BaseField<T> e, Action<T> set, float width)
            {
                e.style.width = width;
                e.RegisterValueChangedCallback(c =>
                {
                    set(c.newValue);
                    Changed?.Invoke();
                });
                row.Add(e);
            }
            Edit(new TextField { value = f.Name, tooltip = "The field's name: a letter, then letters, digits or '_'." }, v => f.Name = v, 110);
            Edit(new DropdownField(Enum.GetValues(typeof(ChannelFieldType)).Cast<ChannelFieldType>().Select(t => t.TextName()).ToList(), (int)f.Type) { tooltip = "What the field holds." },
                v => f.Type = Enum.GetValues(typeof(ChannelFieldType)).Cast<ChannelFieldType>().First(t => t.TextName() == v), 90);
            Edit(new DropdownField(new List<string> { "fixed", "changing", "final" }, (int)f.Mode) { tooltip = "fixed: set when a stream begins. changing: at any time. final: when it ends." },
                v => f.Mode = v switch { "fixed" => ChannelFieldMode.Fixed, "final" => ChannelFieldMode.Final, _ => ChannelFieldMode.Changing }, 80);
            Toggle range = new("range") { value = f.HasRange, tooltip = "Declare the values expected, for a graph's 'declared' and for the bars. Not declared: 0 to 1." };
            range.labelElement.style.minWidth = 0;
            FloatField least = new() { value = f.Least }, most = new() { value = f.Most };
            Edit(range, v =>
            {
                f.HasRange = v;
                least.SetEnabled(v);
                most.SetEnabled(v);
            }, 64);
            Edit(least, v => f.Least = v, 48);
            Edit(most, v => f.Most = v, 48);
            least.SetEnabled(f.HasRange);
            most.SetEnabled(f.HasRange);
            row.Add(new Button(() =>
            {
                Fields.Remove(f);
                Rebuild();
            }) { text = "−", tooltip = "Remove the field" }.Narrow());
            return row;
        }
    }
}
