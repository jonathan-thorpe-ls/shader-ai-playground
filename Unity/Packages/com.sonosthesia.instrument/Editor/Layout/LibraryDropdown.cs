using System;
using System.Collections.Generic;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout.Editor
{
    /// <summary>
    /// A searchable choice of a tuning or a scale of a library, grouped by family (plan §5.10).
    /// Scales written for another size of tuning are in a group of their own; choosing one
    /// tells the caller, which takes the scale's own tuning too.
    /// </summary>
    public sealed class LibraryDropdown : AdvancedDropdown
    {
        private sealed class Item : AdvancedDropdownItem
        {
            public readonly LibraryEntry Entry;
            public readonly bool None;
            public Item(string label, LibraryEntry entry, bool none = false) : base(label)
            {
                Entry = entry;
                None = none;
            }
        }

        private readonly string _title;
        private readonly List<LibraryEntry> _entries;
        private readonly int _tuningSize;
        private readonly bool _offerNone;
        private readonly Action<LibraryEntry, bool> _chosen;

        /// <param name="tuningSize">For scales: the size of the tuning in use, or 0 for tunings.</param>
        /// <param name="chosen">The entry, and true for "no scale".</param>
        public LibraryDropdown(string title, List<LibraryEntry> entries, int tuningSize, bool offerNone, Action<LibraryEntry, bool> chosen)
            : base(new AdvancedDropdownState())
        {
            _title = title;
            _entries = entries;
            _tuningSize = tuningSize;
            _offerNone = offerNone;
            _chosen = chosen;
            minimumSize = new Vector2(320f, 420f);
        }

        protected override AdvancedDropdownItem BuildRoot()
        {
            AdvancedDropdownItem root = new(_title);
            if (_offerNone) root.AddChild(new Item("None: every degree of the tuning", default, true));
            Dictionary<string, AdvancedDropdownItem> families = new();
            AdvancedDropdownItem other = null;
            foreach (LibraryEntry entry in _entries)
            {
                AdvancedDropdownItem parent;
                if (_tuningSize > 0 && entry.Size != _tuningSize)
                {
                    other ??= new AdvancedDropdownItem($"For other tunings (its own is taken)");
                    parent = other;
                }
                else
                {
                    string family = string.IsNullOrEmpty(entry.Family) ? "Other" : entry.Family;
                    if (!families.TryGetValue(family, out parent))
                    {
                        parent = new AdvancedDropdownItem(family);
                        families[family] = parent;
                        root.AddChild(parent);
                    }
                }
                parent.AddChild(new Item($"{entry.Name}  ({entry.Id}, {entry.Size})", entry));
            }
            if (other != null) root.AddChild(other);
            return root;
        }

        protected override void ItemSelected(AdvancedDropdownItem item)
        {
            if (item is Item chosen) _chosen?.Invoke(chosen.Entry, chosen.None);
        }
    }
}
