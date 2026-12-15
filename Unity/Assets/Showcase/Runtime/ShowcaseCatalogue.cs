using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.ControlSignals.Showcase
{
    /// <summary>
    /// The views of the master scene, in order: each a scene that plays the demo track, with its
    /// group (<c>Display</c> or <c>Physics</c>) and title. Written by the Phase 10 builder.
    /// </summary>
    public sealed class ShowcaseCatalogue : ScriptableObject
    {
        /// <summary>One view: a scene, and how the panel names it.</summary>
        [Serializable]
        public struct Entry
        {
            [Tooltip("Display or Physics: the folder the scene's builder writes to.")]
            public string Group;

            [Tooltip("The scene's title, as its builder gives it.")]
            public string Title;

            [Tooltip("The scene's path in the project, loaded by path (Build Settings are not needed in the Editor).")]
            public string ScenePath;

            public Entry(string group, string title, string scenePath)
            {
                Group = group;
                Title = title;
                ScenePath = scenePath;
            }

            /// <summary>What the list of views shows: <c>Display · Structure</c>.</summary>
            public string Label => $"{Group} · {Title}";
        }

        [SerializeField, Tooltip("The views, in the order of the list and of the Previous and Next buttons.")]
        private Entry[] _entries = Array.Empty<Entry>();

        public IReadOnlyList<Entry> Entries => _entries;
        public int Count => _entries.Length;
        public Entry this[int index] => _entries[index];

        /// <summary>The index of the entry whose scene path is <paramref name="scenePath"/>, or -1.</summary>
        public int IndexOf(string scenePath)
        {
            for (int index = 0; index < _entries.Length; index++)
                if (string.Equals(_entries[index].ScenePath, scenePath, StringComparison.Ordinal))
                    return index;
            return -1;
        }

        /// <summary>Replaces every entry (the builder).</summary>
        public void SetEntries(IEnumerable<Entry> entries)
        {
            _entries = new List<Entry>(entries).ToArray();
        }
    }
}
