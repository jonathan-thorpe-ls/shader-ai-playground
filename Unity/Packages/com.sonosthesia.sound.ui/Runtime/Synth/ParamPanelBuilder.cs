// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.11, M13).

using System;
using System.Collections.Generic;
using System.Globalization;
using Sonosthesia.Sound.Engine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Synth
{
    /// <summary>
    /// One section of a generated page (phase 5 plan §5.11): a title, then the controls of
    /// <see cref="parameters"/>, then a table of <see cref="rows"/>, then whatever
    /// <see cref="custom"/> builds. A custom element that stands for parameters it does not carry
    /// in its name (an envelope editor stands for 28) lists them in <see cref="claims"/>, so that
    /// the builder's accounting finds them placed.
    /// </summary>
    public sealed class ParamSection
    {
        public string name;
        public string title;
        /// <summary>One control each, in a flow.</summary>
        public readonly List<int> parameters = new List<int>();
        /// <summary>A table: each row's parameters, in columns, under <see cref="headings"/>.</summary>
        public readonly List<int[]> rows = new List<int[]>();
        /// <summary>The headings of the table's columns (the row index column first, often empty); null: none.</summary>
        public string[] headings;
        /// <summary>The number shown on the first row (a table split over two sections goes on counting).</summary>
        public int firstRow = 1;
        /// <summary>Builds extra elements after the controls and the table; it may call <see cref="ParamPanelBuilder.Control"/>.</summary>
        public Func<ParamPanelBuilder, VisualElement> custom;
        /// <summary>Parameters a custom element stands for without naming them.</summary>
        public readonly List<int> claims = new List<int>();

        public ParamSection(string name, string title)
        {
            this.name = name;
            this.title = title;
        }

        public ParamSection Add(params int[] ps)
        {
            parameters.AddRange(ps);
            return this;
        }
    }

    /// <summary>A page of a generated panel: a tab with its sections.</summary>
    public sealed class ParamPage
    {
        public string name;
        public string title;
        public readonly List<ParamSection> sections = new List<ParamSection>();

        public ParamPage(string name, string title)
        {
            this.name = name;
            this.title = title;
        }

        public ParamSection Section(string sectionName, string sectionTitle)
        {
            var s = new ParamSection(sectionName, sectionTitle);
            sections.Add(s);
            return s;
        }
    }

    /// <summary>The pages of a generated panel, in order.</summary>
    public sealed class ParamLayout
    {
        public readonly List<ParamPage> pages = new List<ParamPage>();
        /// <summary>Sections built apart from the pages (a strip the panel places itself), in <see cref="ParamPanel.Loose"/>; counted as placed.</summary>
        public readonly List<ParamSection> loose = new List<ParamSection>();
        /// <summary>Labels that replace a parameter's own on its control (shorter, where the section names the rest).</summary>
        public readonly Dictionary<int, string> labels = new Dictionary<int, string>();
        /// <summary>Choices shown as a drop-down whatever their number (long choice names).</summary>
        public readonly HashSet<int> dropdowns = new HashSet<int>();

        public ParamPage Page(string name, string title)
        {
            var p = new ParamPage(name, title);
            pages.Add(p);
            return p;
        }
    }

    /// <summary>What <see cref="ParamPanelBuilder.Build"/> made: the tabs, and where each parameter went.</summary>
    public sealed class ParamPanel
    {
        /// <summary>The tabs, one per page.</summary>
        public TabView Root { get; internal set; }
        /// <summary>Each parameter placed, once per placement, in the order found (a parameter placed twice appears twice).</summary>
        public List<int> Placed { get; } = new List<int>();
        /// <summary>The stored parameters the layout did not name, now in the last section, <see cref="ParamPanelBuilder.OtherSectionName"/>.</summary>
        public List<int> Other { get; } = new List<int>();
        /// <summary>The sections of <see cref="ParamLayout.loose"/>, by name, not yet in any tree.</summary>
        public Dictionary<string, VisualElement> Loose { get; } = new Dictionary<string, VisualElement>();
        /// <summary>The section named <paramref name="name"/>, or null.</summary>
        public VisualElement Section(string name) => Root?.Q(name);
    }

    /// <summary>
    /// Builds the element tree of a panel from a <see cref="ParamLayout"/> and the parameters'
    /// <see cref="ParamInfo"/> (phase 5 plan §5.11). It knows no instrument: a continuous
    /// parameter becomes a <see cref="Knob"/>, a choice a <see cref="ToggleButtonGroup"/> when it
    /// has <see cref="MaxButtonChoices"/> choices or fewer and a <see cref="DropdownField"/>
    /// otherwise, an on and off parameter a <see cref="Toggle"/>; in a table row a continuous one
    /// is a <see cref="Slider"/> with a readout, and a choice always a drop-down. Each control is
    /// named by the parameter's id and carries <see cref="ParamControlBinder.ParameterUssClassName"/>,
    /// so a binding finds it by name as in the hand-written panels. A stored parameter the layout
    /// does not place goes to a last section, <see cref="OtherSectionName"/>, on the last page.
    /// Main thread only.
    /// </summary>
    public sealed class ParamPanelBuilder
    {
        public const int MaxButtonChoices = 4;
        public const string OtherSectionName = "other";
        public const string PagesUssClassName = "param-pages";
        public const string PageUssClassName = "param-page";
        public const string PageBodyUssClassName = "param-page__body";
        public const string SectionUssClassName = "param-section";
        public const string SectionTitleUssClassName = "param-section__title";
        public const string SectionBodyUssClassName = "param-section__body";
        public const string RowsUssClassName = "param-rows";
        public const string RowUssClassName = "param-rows__row";
        public const string HeadingsUssClassName = "param-rows__headings";
        public const string RowIndexUssClassName = "param-rows__index";
        public const string ChoiceUssClassName = "param-choice";
        public const string DropdownUssClassName = "param-dropdown";
        public const string ToggleUssClassName = "param-toggle";
        public const string SliderUssClassName = "param-slider";
        public const string CustomUssClassName = "param-section__custom";

        readonly Func<int, ParamInfo> _info;
        readonly int _count;
        readonly Dictionary<string, int> _ids = new Dictionary<string, int>();
        readonly ParamInfo[] _infos;
        ParamLayout _layout;

        /// <param name="info">A parameter's description.</param>
        /// <param name="count">The number of parameters, 0 to count - 1.</param>
        public ParamPanelBuilder(Func<int, ParamInfo> info, int count)
        {
            _info = info ?? throw new ArgumentNullException(nameof(info));
            _count = count;
            _infos = new ParamInfo[count];
            for (int p = 0; p < count; p++)
            {
                _infos[p] = info(p);
                _ids[_infos[p].id] = p;
            }
        }

        public ParamInfo Info(int p) => _infos[p];

        /// <summary>The label a control of <paramref name="p"/> shows: the layout's, else the parameter's.</summary>
        public string LabelOf(int p) => _layout != null && _layout.labels.TryGetValue(p, out string label) ? label : _infos[p].label;

        /// <summary>The parameter a control's name stands for, or -1.</summary>
        public int ParameterOf(string id) => id != null && _ids.TryGetValue(id, out int p) ? p : -1;

        /// <summary>The control of a parameter, named by its id; <paramref name="inRow"/>: the form of a table row.</summary>
        public VisualElement Control(int p, bool inRow = false)
        {
            ParamInfo info = _infos[p];
            VisualElement control;
            switch (info.kind)
            {
                case ParamKind.Choice:
                    int choices = info.choices != null ? info.choices.Length : 0;
                    bool buttons = !inRow && choices > 0 && choices <= MaxButtonChoices && (_layout == null || !_layout.dropdowns.Contains(p));
                    if (buttons)
                    {
                        var group = new ToggleButtonGroup { label = LabelOf(p) };
                        group.AddToClassList(ChoiceUssClassName);
                        group.AddToClassList("synth-choice");
                        control = group;
                    }
                    else
                    {
                        var dropdown = new DropdownField();
                        if (!inRow) dropdown.label = LabelOf(p);
                        dropdown.AddToClassList(DropdownUssClassName);
                        control = dropdown;
                    }
                    break;
                case ParamKind.Toggle:
                    var toggle = new Toggle { label = inRow ? null : LabelOf(p) };
                    toggle.AddToClassList(ToggleUssClassName);
                    control = toggle;
                    break;
                default:
                    if (inRow)
                    {
                        var slider = new Slider();
                        slider.AddToClassList(SliderUssClassName);
                        control = slider;
                    }
                    else control = new Knob { label = LabelOf(p) };
                    break;
            }
            control.name = info.id;
            control.AddToClassList(ParamControlBinder.ParameterUssClassName);
            return control;
        }

        /// <summary>Builds the tabs of a layout; the parameters' placements in <see cref="ParamPanel.Placed"/>, the unplaced stored ones in <see cref="ParamPanel.Other"/>.</summary>
        public ParamPanel Build(ParamLayout layout)
        {
            _layout = layout ?? throw new ArgumentNullException(nameof(layout));
            try
            {
                return BuildLayout(layout);
            }
            finally
            {
                _layout = null;
            }
        }

        ParamPanel BuildLayout(ParamLayout layout)
        {
            var panel = new ParamPanel();
            var tabs = new TabView { name = "pages" };
            tabs.AddToClassList(PagesUssClassName);
            panel.Root = tabs;
            VisualElement lastBody = null;
            foreach (ParamPage page in layout.pages)
            {
                var tab = new Tab(page.title) { name = page.name };
                var scroll = new ScrollView(ScrollViewMode.Vertical);
                scroll.AddToClassList(PageUssClassName);
                var body = new VisualElement();
                body.AddToClassList(PageBodyUssClassName);
                scroll.Add(body);
                tab.Add(scroll);
                tabs.Add(tab);
                foreach (ParamSection section in page.sections) body.Add(BuildSection(section, panel));
                lastBody = body;
            }

            foreach (ParamSection section in layout.loose) panel.Loose[section.name] = BuildSection(section, panel);

            // Count what was placed: every bound-class element that names a parameter, and the claims.
            var counts = new int[_count];
            void Count(VisualElement root) => root.Query(className: ParamControlBinder.ParameterUssClassName).ForEach(e =>
            {
                int p = ParameterOf(e.name);
                if (p < 0) return;
                counts[p]++;
                panel.Placed.Add(p);
            });
            void Claim(ParamSection section)
            {
                foreach (int p in section.claims)
                {
                    counts[p]++;
                    panel.Placed.Add(p);
                }
            }
            Count(tabs);
            foreach (VisualElement strip in panel.Loose.Values) Count(strip);
            foreach (ParamPage page in layout.pages)
            foreach (ParamSection section in page.sections)
                Claim(section);
            foreach (ParamSection section in layout.loose) Claim(section);

            var other = new ParamSection(OtherSectionName, "Other");
            for (int p = 0; p < _count; p++)
                if (_infos[p].persist && counts[p] == 0) other.parameters.Add(p);
            if (other.parameters.Count > 0)
            {
                if (lastBody == null)
                {
                    var tab = new Tab("Other") { name = "otherPage" };
                    lastBody = new VisualElement();
                    lastBody.AddToClassList(PageBodyUssClassName);
                    tab.Add(lastBody);
                    tabs.Add(tab);
                }
                lastBody.Add(BuildSection(other, panel));
                panel.Other.AddRange(other.parameters);
                panel.Placed.AddRange(other.parameters);
            }
            return panel;
        }

        VisualElement BuildSection(ParamSection section, ParamPanel panel)
        {
            var root = new VisualElement { name = section.name };
            root.AddToClassList(SectionUssClassName);
            root.AddToClassList("synth-section");
            if (!string.IsNullOrEmpty(section.title))
            {
                var title = new Label(section.title);
                title.AddToClassList(SectionTitleUssClassName);
                title.AddToClassList("synth-section__title");
                root.Add(title);
            }
            if (section.parameters.Count > 0)
            {
                var body = new VisualElement();
                body.AddToClassList(SectionBodyUssClassName);
                foreach (int p in section.parameters) body.Add(Control(p));
                root.Add(body);
            }
            if (section.rows.Count > 0) root.Add(BuildRows(section));
            if (section.custom != null)
            {
                VisualElement custom = section.custom(this);
                if (custom != null)
                {
                    custom.AddToClassList(CustomUssClassName);
                    root.Add(custom);
                }
            }
            return root;
        }

        VisualElement BuildRows(ParamSection section)
        {
            var table = new VisualElement();
            table.AddToClassList(RowsUssClassName);
            if (section.headings != null)
            {
                var headings = new VisualElement();
                headings.AddToClassList(RowUssClassName);
                headings.AddToClassList(HeadingsUssClassName);
                for (int i = 0; i < section.headings.Length; i++)
                {
                    var label = new Label(section.headings[i]);
                    label.AddToClassList(i == 0 ? RowIndexUssClassName : ColumnUssClassName(i - 1));
                    headings.Add(label);
                }
                table.Add(headings);
            }
            for (int r = 0; r < section.rows.Count; r++)
            {
                var row = new VisualElement();
                row.AddToClassList(RowUssClassName);
                var index = new Label((section.firstRow + r).ToString(CultureInfo.InvariantCulture));
                index.AddToClassList(RowIndexUssClassName);
                row.Add(index);
                int[] ps = section.rows[r];
                for (int c = 0; c < ps.Length; c++)
                {
                    VisualElement control = Control(ps[c], inRow: true);
                    control.AddToClassList(ColumnUssClassName(c));
                    row.Add(control);
                    if (control is Slider)
                    {
                        var readout = new Label();
                        readout.AddToClassList(ParamControlBinder.ReadoutUssClassName);
                        row.Add(readout);
                    }
                }
                table.Add(row);
            }
            return table;
        }

        /// <summary>The class of a table's column <paramref name="column"/> (0-based, after the index), for its width.</summary>
        public static string ColumnUssClassName(int column) => "param-rows__column-" + column.ToString(CultureInfo.InvariantCulture);
    }
}
