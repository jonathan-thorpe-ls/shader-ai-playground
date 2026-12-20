using System;
using System.Collections.Generic;
using Sonosthesia.Instrument.Pitch;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout
{
    /// <summary>One entry of a library's list: an identifier, a name, a family and the size of tuning it is written for.</summary>
    public readonly struct LibraryEntry
    {
        public readonly string Id, Name, Family, Source;
        public readonly int Size;

        public LibraryEntry(string id, string name, string family, string source, int size)
        {
            Id = id;
            Name = name;
            Family = family;
            Source = source;
            Size = size;
        }

        public override string ToString() => $"{Name} ({Id})";
    }

    /// <summary>
    /// The tunings and scales a layout chooses from (plan §5.5), as an asset that a scene refers
    /// to, so that it can browse them while it runs. The package's own lists every file of its
    /// <c>PitchLibrary</c> folder (written by <i>Write Pitch Library</i> in the Editor) and the 72
    /// melakarta, made by rule. 12 equal steps is always there, even in an empty library.
    /// </summary>
    [NoAutoStaticsCleanup]
    [CreateAssetMenu(menuName = "Sonosthesia/Instrument/Pitch Library", fileName = "PitchLibrary")]
    public sealed class PitchLibrary : ScriptableObject
    {
        /// <summary>Where the package keeps its library.</summary>
        public const string DefaultPath = "Packages/com.sonosthesia.instrument/PitchLibrary/PitchLibrary.asset";
        public const string EqualTwelve = "12-edo";

        [SerializeField] private List<TuningAsset> tunings = new();
        [SerializeField] private List<ScaleAsset> scales = new();
        [Tooltip("Lists the 72 melakarta of Carnatic music, made by rule, as melakarta-01 to melakarta-72.")]
        [SerializeField] private bool melakarta = true;

        private static Tuning _equalTwelve;

        public IReadOnlyList<TuningAsset> Tunings => tunings;
        public IReadOnlyList<ScaleAsset> Scales => scales;
        public bool Melakarta => melakarta;

        /// <summary>12 equal steps of the octave, which every library has.</summary>
        public static Tuning EqualTwelveTuning => _equalTwelve ??= Tuning.Equal(12, 1200.0, EqualTwelve, "12 equal steps of the octave");

        /// <summary>For the Editor's writer and tests.</summary>
        public void Set(IEnumerable<TuningAsset> tuningAssets, IEnumerable<ScaleAsset> scaleAssets, bool withMelakarta = true)
        {
            tunings = new List<TuningAsset>(tuningAssets);
            scales = new List<ScaleAsset>(scaleAssets);
            melakarta = withMelakarta;
        }

        public bool TryGetTuning(string id, out Tuning tuning, out string problem)
        {
            problem = null;
            tuning = null;
            id = id?.Trim() ?? "";
            foreach (TuningAsset asset in tunings)
            {
                if (asset == null || asset.Id != id) continue;
                tuning = asset.Tuning;
                problem = asset.Problem;
                return tuning != null;
            }
            if (id == EqualTwelve)
            {
                tuning = EqualTwelveTuning;
                return true;
            }
            problem = $"No tuning '{id}' in the library '{name}'.";
            return false;
        }

        public bool TryGetScale(string id, out Scale scale, out string problem)
        {
            problem = null;
            scale = null;
            id = id?.Trim() ?? "";
            foreach (ScaleAsset asset in scales)
            {
                if (asset == null || asset.Id != id) continue;
                scale = asset.Scale;
                problem = asset.Problem;
                return scale != null;
            }
            if (melakarta && Pitch.Melakarta.TryParseId(id, out int m))
            {
                scale = Pitch.Melakarta.Make(m);
                return true;
            }
            problem = $"No scale '{id}' in the library '{name}'.";
            return false;
        }

        /// <summary>Every tuning, in the order of the list.</summary>
        public void TuningEntries(List<LibraryEntry> entries)
        {
            entries.Clear();
            bool twelve = false;
            foreach (TuningAsset asset in tunings)
            {
                Tuning t = asset != null ? asset.Tuning : null;
                if (t == null) continue;
                twelve |= t.Id == EqualTwelve;
                entries.Add(new LibraryEntry(t.Id, t.Name, PeriodFamily(t), t.Source, t.Size));
            }
            if (!twelve) entries.Insert(0, new LibraryEntry(EqualTwelve, EqualTwelveTuning.Name, "Equal", EqualTwelveTuning.Source, 12));
        }

        /// <summary>Every scale, the melakarta last.</summary>
        public void ScaleEntries(List<LibraryEntry> entries)
        {
            entries.Clear();
            foreach (ScaleAsset asset in scales)
            {
                Scale s = asset != null ? asset.Scale : null;
                if (s != null) entries.Add(new LibraryEntry(s.Id, s.Name, s.Family, s.Source, s.TuningSize));
            }
            if (!melakarta) return;
            for (int m = 1; m <= Pitch.Melakarta.Count; m++)
                entries.Add(new LibraryEntry(Pitch.Melakarta.Id(m), $"{m} {Pitch.Melakarta.Names[m - 1]}", Pitch.Melakarta.Family, Pitch.Melakarta.Source, 12));
        }

        private static string PeriodFamily(Tuning t) => t.Id.Contains("edo") || t.Id.Contains("ed3") ? "Equal" : t.Id.StartsWith("slendro", StringComparison.Ordinal) || t.Id.StartsWith("pelog", StringComparison.Ordinal) ? "Measured" : "Ratios";
    }
}
