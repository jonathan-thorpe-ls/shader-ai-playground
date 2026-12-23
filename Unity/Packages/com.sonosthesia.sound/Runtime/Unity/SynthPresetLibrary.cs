// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 2 plan §7.6; the instrument filter, phase 4 plan §5.6, M13).

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>One patch the library can load: a factory patch (read-only text) or a user patch (a file).</summary>
    public readonly struct PresetEntry
    {
        public readonly string name;
        public readonly bool isFactory;
        /// <summary>The JSON of a factory patch; null for a user patch.</summary>
        public readonly string factoryJson;
        /// <summary>The file of a user patch; null for a factory patch.</summary>
        public readonly string path;
        /// <summary>The patch's category tag (phase 5, M11); "" when it has none.</summary>
        public readonly string category;

        public PresetEntry(string name, bool isFactory, string factoryJson, string path, string category = "")
        {
            this.name = name;
            this.isFactory = isFactory;
            this.factoryJson = factoryJson;
            this.path = path;
            this.category = category ?? "";
        }
    }

    /// <summary>
    /// Factory and user patches (phase 2 plan §7.6). A patch file is the JSON of a
    /// <see cref="SynthPatch"/>, one file per patch, named after the patch. Factory patches come
    /// from text the caller supplies and cannot be overwritten: a user patch may not take a
    /// factory patch's name. User patches live in <see cref="UserFolder"/>. <see cref="Entries"/>
    /// lists the factory patches in the order given, then the user patches by name. Main thread only.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class SynthPresetLibrary
    {
        public const string Extension = ".json";
        public const int MaxNameLength = 64;

        readonly List<(string name, string json, string category)> _factory = new List<(string, string, string)>();
        readonly List<PresetEntry> _entries = new List<PresetEntry>();
        readonly List<string> _categories = new List<string>();

        /// <summary>
        /// The categories of the listed patches (phase 5, M11), in <see cref="SynthPatch.Categories"/>
        /// order; empty when no patch has one, and then a preset bar shows no chooser.
        /// </summary>
        public IReadOnlyList<string> Categories => _categories;

        public string UserFolder { get; }
        public IReadOnlyList<PresetEntry> Entries => _entries;
        /// <summary>
        /// The <see cref="SynthPatch.instrument"/> every patch must have (phase 4, M13): factory
        /// patches for another instrument are left out, and a user patch for another instrument
        /// does not load. Null accepts any.
        /// </summary>
        public string Instrument { get; }

        public SynthPresetLibrary(string userFolder, IEnumerable<string> factoryJson = null, string instrument = null)
        {
            UserFolder = userFolder ?? throw new ArgumentNullException(nameof(userFolder));
            Instrument = instrument;
            if (factoryJson != null)
                foreach (string json in factoryJson)
                {
                    if (string.IsNullOrEmpty(json)) continue;
                    SynthPatch patch = SynthPatch.FromJson(json);
                    if (patch == null || string.IsNullOrEmpty(patch.name) || IndexOfFactory(patch.name) >= 0 || !Fits(patch)) continue;
                    _factory.Add((patch.name, json, patch.Category));
                }
            Refresh();
        }

        bool Fits(SynthPatch patch) => Instrument == null || (patch.instrument ?? "") == Instrument;

        int IndexOfFactory(string name)
        {
            for (int i = 0; i < _factory.Count; i++)
                if (string.Equals(_factory[i].name, name, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        public bool IsFactoryName(string name) => IndexOfFactory(name) >= 0;

        /// <summary>Lists the factory patches, then the user folder's patch files by name (each read once for its category).</summary>
        public void Refresh()
        {
            _entries.Clear();
            foreach (var (name, json, category) in _factory) _entries.Add(new PresetEntry(name, true, json, null, category));
            if (Directory.Exists(UserFolder))
            {
                var user = new List<string>(Directory.GetFiles(UserFolder, "*" + Extension));
                user.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (string path in user)
                {
                    string name = Path.GetFileNameWithoutExtension(path);
                    if (IsFactoryName(name)) continue;
                    _entries.Add(new PresetEntry(name, false, null, path, ReadCategory(path)));
                }
            }
            _categories.Clear();
            foreach (string c in SynthPatch.Categories)
                foreach (PresetEntry e in _entries)
                    if (e.category == c)
                    {
                        _categories.Add(c);
                        break;
                    }
        }

        static string ReadCategory(string path)
        {
            try { return SynthPatch.FromJson(File.ReadAllText(path, Encoding.UTF8))?.Category ?? ""; }
            catch (IOException) { return ""; }
            catch (UnauthorizedAccessException) { return ""; }
            catch (ArgumentException) { return ""; }
        }

        /// <summary>
        /// The entry after (<paramref name="step"/> 1) or before (-1) an index among those of
        /// <paramref name="category"/> (null or empty: every entry), wrapping; -1 when there is none.
        /// </summary>
        public int Step(int index, int step, string category)
        {
            if (string.IsNullOrEmpty(category)) return Step(index, step);
            int n = _entries.Count;
            int i = index;
            for (int k = 0; k < n; k++)
            {
                i = Step(i, step);
                if (i >= 0 && _entries[i].category == category) return i;
            }
            return -1;
        }

        /// <summary>Index of the entry with this name (case ignored); -1 when there is none.</summary>
        public int IndexOf(string name)
        {
            for (int i = 0; i < _entries.Count; i++)
                if (string.Equals(_entries[i].name, name, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        /// <summary>The patch of an entry; its name is the entry's. Null when the file cannot be read or parsed.</summary>
        public SynthPatch Load(int index)
        {
            if (index < 0 || index >= _entries.Count) return null;
            PresetEntry entry = _entries[index];
            string json;
            try
            {
                json = entry.isFactory ? entry.factoryJson : File.ReadAllText(entry.path, Encoding.UTF8);
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            SynthPatch patch;
            try { patch = SynthPatch.FromJson(json); }
            catch (ArgumentException) { return null; }
            if (patch == null || !Fits(patch)) return null;
            patch.name = entry.name;
            return patch;
        }

        /// <summary>The entry after (<paramref name="step"/> 1) or before (-1) an index, wrapping; -1 when the library is empty.</summary>
        public int Step(int index, int step)
        {
            int n = _entries.Count;
            if (n == 0) return -1;
            if (index < 0 || index >= n) return step >= 0 ? 0 : n - 1;
            return ((index + step) % n + n) % n;
        }

        static readonly string[] ReservedNames =
        {
            "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        };

        /// <summary>
        /// A patch name usable as a file name on every platform: characters other than letters,
        /// digits, space, '.', '-', '_', '(' and ')' become '_'; spaces and dots are trimmed at both
        /// ends; at most <see cref="MaxNameLength"/> characters. Null when nothing usable is left or
        /// the name is reserved by Windows.
        /// </summary>
        public static string SanitiseName(string name)
        {
            if (name == null) return null;
            var b = new StringBuilder(name.Length);
            foreach (char c in name)
                b.Append(char.IsLetterOrDigit(c) || c == ' ' || c == '.' || c == '-' || c == '_' || c == '(' || c == ')' ? c : '_');
            string s = b.ToString().Trim(' ', '.');
            if (s.Length > MaxNameLength) s = s.Substring(0, MaxNameLength).TrimEnd(' ', '.');
            if (s.Length == 0 || s.Trim('_').Length == 0) return null;
            foreach (string reserved in ReservedNames)
                if (string.Equals(s, reserved, StringComparison.OrdinalIgnoreCase)) return null;
            return s;
        }

        /// <summary>
        /// Writes a user patch under the sanitised name (the patch's own name is set to it), replacing
        /// a user patch of that name. Refused, with a reason, when the name is not usable or is a
        /// factory patch's. On success <paramref name="index"/> is the new entry's index.
        /// </summary>
        public bool Save(SynthPatch patch, string name, out int index, out string error)
        {
            index = -1;
            if (patch == null) { error = "no patch"; return false; }
            string safe = SanitiseName(name);
            if (safe == null) { error = $"\"{name}\" cannot be used as a patch name"; return false; }
            if (IsFactoryName(safe)) { error = $"\"{safe}\" is a factory patch and cannot be overwritten"; return false; }
            SynthPatch copy = patch.Clone();
            copy.name = safe;
            copy.formatVersion = SynthPatch.CurrentFormatVersion;
            try
            {
                Directory.CreateDirectory(UserFolder);
                File.WriteAllText(Path.Combine(UserFolder, safe + Extension), copy.ToJson(), new UTF8Encoding(false));
            }
            catch (IOException e) { error = e.Message; return false; }
            catch (UnauthorizedAccessException e) { error = e.Message; return false; }
            Refresh();
            index = IndexOf(safe);
            error = null;
            return true;
        }
    }
}
