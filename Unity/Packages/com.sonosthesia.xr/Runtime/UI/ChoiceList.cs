using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.XR.UI
{
    /// <summary>One line of a <see cref="ChoiceList"/>: a heading, or something that can be chosen.</summary>
    public readonly struct Choice
    {
        /// <summary>What it is known by; null for a heading.</summary>
        public readonly string Id;
        public readonly string Text, Detail;

        public Choice(string id, string text, string detail = "")
        {
            Id = id;
            Text = text;
            Detail = detail;
        }

        public bool IsHeading => Id == null;

        public static Choice Heading(string text) => new(null, text);
    }

    /// <summary>
    /// A long list to choose from, in place of a page and not in a window of its own: headings, the
    /// one in use marked, a way back, and two buttons that turn it by a page, for a hand that would
    /// rather press than drag. It stays open after a choice, so that several can be tried.
    /// </summary>
    public sealed class ChoiceList : VisualElement
    {
        public const float RowHeight = 38f;

        private sealed class Row : PressButton
        {
            public readonly Label Mark, Words, Detail;
            public int Index = -1;

            public Row(Action<Row> pressed) : base("", null)
            {
                clicked += () => pressed(this);
                AddToClassList("xr-choice");
                Mark = Part("xr-choice__mark");
                Words = Part("xr-choice__text");
                Detail = Part("xr-choice__detail");
            }

            private Label Part(string style)
            {
                Label label = new() { pickingMode = PickingMode.Ignore };
                label.AddToClassList(style);
                Add(label);
                return label;
            }
        }

        private readonly Label _title;
        private readonly ListView _list;
        private readonly List<Choice> _choices = new();
        private Action<string> _chosen;
        private string _current;

        public ChoiceList(Action back)
        {
            AddToClassList("xr-list");
            VisualElement head = new();
            head.AddToClassList("xr-list__head");
            Back = new PressButton("‹  Back", back);
            Back.AddToClassList("xr-list__back");
            head.Add(Back);
            _title = new Label();
            _title.AddToClassList("xr-list__title");
            head.Add(_title);
            Up = new PressButton("Up", () => Turn(-1));
            Up.AddToClassList("xr-list__turn");
            head.Add(Up);
            Down = new PressButton("Down", () => Turn(1));
            Down.AddToClassList("xr-list__turn");
            head.Add(Down);
            Add(head);
            _list = new ListView
            {
                itemsSource = _choices,
                fixedItemHeight = RowHeight,
                selectionType = SelectionType.None,
                focusable = false,
                makeItem = () => new Row(Chosen),
                bindItem = Bind,
            };
            _list.AddToClassList("xr-list__items");
            Add(_list);
        }

        public PressButton Back { get; }
        public PressButton Up { get; }
        public PressButton Down { get; }
        public ListView Items => _list;
        public IReadOnlyList<Choice> Choices => _choices;
        public string Title => _title.text;
        public string Current => _current;

        /// <summary>Fills it and shows the one in use.</summary>
        public void Open(string title, IEnumerable<Choice> choices, string current, Action<string> chosen)
        {
            _title.text = title;
            _choices.Clear();
            _choices.AddRange(choices);
            _chosen = chosen;
            _current = current;
            _list.RefreshItems();
            int at = _choices.FindIndex(c => c.Id != null && c.Id == current);
            // Once it has been laid out: before that it has no height to scroll in.
            if (at >= 0) _list.schedule.Execute(() => _list.ScrollToItem(at));
        }

        /// <summary>Marks another as the one in use, and leaves the list where it is.</summary>
        public void Mark(string current)
        {
            if (_current == current) return;
            _current = current;
            _list.RefreshItems();
        }

        /// <summary>What a press on a line does.</summary>
        public void Choose(string id) => _chosen?.Invoke(id);

        /// <summary>The line of a choice as it is drawn now, or null when it is not all in sight.</summary>
        public VisualElement LineOf(string id)
        {
            VisualElement found = null;
            Rect sight = _list.Q<ScrollView>().contentViewport.worldBound;
            _list.Query<Row>().ForEach(row =>
            {
                if (row.Index >= 0 && row.Index < _choices.Count && _choices[row.Index].Id == id && sight.yMin <= row.worldBound.yMin + 1e-3f && row.worldBound.yMax <= sight.yMax + 1e-3f) found = row;
            });
            return found;
        }

        private void Turn(int by)
        {
            ScrollView scroll = _list.Q<ScrollView>();
            float height = scroll.contentViewport.layout.height;
            if (float.IsNaN(height)) return;
            // Whole lines, one of them kept in sight.
            float far = Mathf.Max(1f, Mathf.Floor(height / RowHeight) - 1f) * RowHeight;
            float most = Mathf.Max(0f, _choices.Count * RowHeight - height);
            scroll.scrollOffset = new Vector2(0f, Mathf.Clamp(scroll.scrollOffset.y + by * far, 0f, most));
        }

        private void Chosen(Row row)
        {
            if (row.Index < 0 || row.Index >= _choices.Count || _choices[row.Index].IsHeading) return;
            Choose(_choices[row.Index].Id);
        }

        private void Bind(VisualElement element, int index)
        {
            Row row = (Row)element;
            Choice choice = _choices[index];
            row.Index = index;
            row.Words.text = choice.Text;
            row.Detail.text = choice.Detail;
            bool current = !choice.IsHeading && choice.Id == _current;
            row.Mark.text = current ? "•" : "";
            row.EnableInClassList("xr-choice--heading", choice.IsHeading);
            row.EnableInClassList("xr-choice--current", current);
            row.SetEnabled(!choice.IsHeading);
        }
    }
}
