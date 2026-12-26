// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 2 plan §7.6; for any instrument's generator, phase 4 plan §5.6, M13).

using System;
using System.Collections.Generic;
using System.IO;
using Sonosthesia.Sound.Engine;
using UnityEngine;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// Presets for the instrument's generator on the same object (phase 2 plan §7.6; since phase
    /// 4, M13, the <see cref="SubtractiveSynthGenerator"/> or the <see cref="ResonatorGenerator"/>):
    /// factory patches from <see cref="factoryPatches"/>, user patches in
    /// <c>Application.persistentDataPath/</c> plus the generator's
    /// <see cref="SynthHostBase.UserPatchFolderName"/> (<c>Patches</c> for the synth,
    /// <c>ResonatorPatches</c> for the resonator). Only the generator's own instrument's patches are
    /// listed and loaded. Loading a patch applies it through
    /// <see cref="SynthHostBase.ApplyPatch"/>: smoothed parameters ramp and notes or contacts
    /// keep sounding. <see cref="Modified"/> is set when a stored parameter changes after a load or
    /// a save. When the generator becomes another instrument (its
    /// <see cref="SynthHostBase.PatchInstrument"/> is another), the presets are that instrument's
    /// from then on, with none of them current (phase 9, M13). Main thread only.
    /// </summary>
    [RequireComponent(typeof(SynthHostBase))]
    [AddComponentMenu("Sonosthesia/Sound/Synth Presets")]
    public sealed class SynthPresets : MonoBehaviour
    {
        /// <summary>The subtractive synth's user folder name.</summary>
        public const string UserFolderName = "Patches";

        [Tooltip("Factory patches (JSON of a SynthPatch), in the order Previous and Next walk them. They cannot be overwritten. Patches for another instrument are left out.")]
        public List<TextAsset> factoryPatches = new List<TextAsset>();
        [Tooltip("Folder for user patches. Empty: Application.persistentDataPath/Patches for the synth, /ResonatorPatches for the resonator.")]
        public string userFolderOverride = "";
        [Tooltip("What the presets are for, when the object has both a generator and effects. Empty: the generator, or the effects when there is none.")]
        public SynthHostBase host;

        SynthHostBase _generator;
        SynthPresetLibrary _library;
        [NonSerialized] string _instrument;
        bool _applying;
        bool _subscribed;

        Action _changed;

        /// <summary>
        /// The current entry, its name, or whether it was changed: any of them changed. Listening
        /// also starts following the generator, which outside Play Mode nothing else does before
        /// <see cref="Library"/> is read (phase 7).
        /// </summary>
        public event Action Changed
        {
            add { _changed += value; Subscribe(); }
            remove => _changed -= value;
        }

        /// <summary>What the presets are for: <see cref="host"/>, or the generator on this object, or what else is there (since phase 8, M5, an effect).</summary>
        public SynthHostBase Generator
        {
            get
            {
                if (_generator != null) return _generator;
                if (host != null) return _generator = host;
                _generator = GetComponent<SynthGeneratorBase>();
                return _generator != null ? _generator : _generator = GetComponent<SynthHostBase>();
            }
        }

        /// <summary>The subtractive synthesizer, or null when the generator is another instrument's.</summary>
        public SubtractiveSynthGenerator Synth => Generator as SubtractiveSynthGenerator;

        /// <summary>The resonator, or null when the generator is another instrument's.</summary>
        public ResonatorGenerator Resonator => Generator as ResonatorGenerator;

        public string UserFolder => string.IsNullOrEmpty(userFolderOverride)
            ? Path.Combine(Application.persistentDataPath, Generator.UserPatchFolderName)
            : userFolderOverride;

        public SynthPresetLibrary Library
        {
            get
            {
                FollowInstrument();
                if (_library != null) return _library;
                var json = new List<string>();
                foreach (TextAsset asset in factoryPatches)
                    if (asset != null) json.Add(asset.text);
                _library = new SynthPresetLibrary(UserFolder, json, Generator.PatchInstrument);
                CurrentIndex = _library.IndexOf(CurrentName);
                Subscribe();
                return _library;
            }
        }

        /// <summary>Index in <see cref="SynthPresetLibrary.Entries"/> of the patch loaded or saved last; -1 for none.</summary>
        public int CurrentIndex { get; private set; } = -1;

        /// <summary>The patch name the generator carries.</summary>
        public string CurrentName => Generator.CurrentPatch != null ? Generator.CurrentPatch.name : "";

        public bool CurrentIsFactory => CurrentIndex >= 0 && CurrentIndex < Library.Entries.Count && Library.Entries[CurrentIndex].isFactory;

        /// <summary>A stored parameter changed since the patch was loaded or saved.</summary>
        public bool Modified { get; private set; }

        void OnEnable() => Subscribe();

        void OnDisable()
        {
            if (_subscribed && _generator != null) _generator.StoredParameterChanged -= OnStoredParameterChanged;
            _subscribed = false;
        }

        void Subscribe()
        {
            if (_subscribed || !isActiveAndEnabled) return;
            FollowInstrument();
            Generator.StoredParameterChanged += OnStoredParameterChanged;
            _subscribed = true;
        }

        /// <summary>Lets go of the library when the generator is another instrument than it was made for. True when it was one before.</summary>
        bool FollowInstrument()
        {
            string now = Generator.PatchInstrument;
            if (_instrument == now) return false;
            bool another = _instrument != null;
            _instrument = now;
            _library = null;
            CurrentIndex = -1;
            Modified = false;
            _category = "";
            return another;
        }

        void OnStoredParameterChanged()
        {
            if (FollowInstrument())
            {
                _changed?.Invoke();
                return;
            }
            if (_applying || Modified) return;
            Modified = true;
            _changed?.Invoke();
        }

        bool Apply(SynthPatch patch, int index)
        {
            bool applied;
            _applying = true;
            try { applied = Generator.ApplyPatch(patch); }
            finally { _applying = false; }
            if (!applied) return false;
            CurrentIndex = index;
            Modified = false;
            _changed?.Invoke();
            return true;
        }

        /// <summary>Loads and applies an entry. False when it cannot be read.</summary>
        public bool Select(int index)
        {
            SynthPatch patch = Library.Load(index);
            return patch != null && Apply(patch, index);
        }

        /// <summary>
        /// The category Previous and Next walk (phase 5, M11): one of the library's
        /// <see cref="SynthPresetLibrary.Categories"/>, or "" for every patch.
        /// </summary>
        public string CategoryFilter
        {
            get => _category;
            set
            {
                string c = value ?? "";
                if (c == _category) return;
                _category = c;
                _changed?.Invoke();
            }
        }

        string _category = "";
        SequenceSynthInput _audition;

        public bool Next() => Select(Library.Step(CurrentIndex, 1, CategoryFilter));
        public bool Previous() => Select(Library.Step(CurrentIndex, -1, CategoryFilter));

        /// <summary>Whether <see cref="Audition"/> can play: the generator plays notes.</summary>
        public bool CanAudition => Generator is NoteSynthGeneratorBase;

        /// <summary>The audition is sending its phrase.</summary>
        public bool Auditioning => _audition != null && _audition.enabled && !_audition.Finished;

        /// <summary>
        /// Plays the current patch's category's phrase once (phase 5 plan §5.10: P4 for a bass, P2 for
        /// a pad, P3 for a pluck or percussion and for a patch with no category, P1 otherwise) through
        /// a <see cref="SequenceSynthInput"/> this component adds, hidden, to its object. Playing it
        /// again restarts it. False when the generator plays no notes.
        /// </summary>
        public bool Audition()
        {
            if (!(Generator is NoteSynthGeneratorBase notes)) return false;
            if (_audition == null)
            {
                _audition = gameObject.AddComponent<SequenceSynthInput>();
                _audition.hideFlags = HideFlags.HideInInspector | HideFlags.DontSave;
                _audition.enabled = false;
            }
            else _audition.enabled = false;
            Phrase phrase = StandardPhrases.ForCategory(Generator.CurrentPatch != null ? Generator.CurrentPatch.Category : "");
            _audition.synth = notes;
            _audition.loop = false;
            _audition.parameters = new List<SequenceParameter>();
            _audition.notes = SequenceOf(phrase, out float seconds);
            _audition.loopSeconds = seconds;
            _audition.enabled = true;
            return true;
        }

        /// <summary>A phrase's notes in seconds from its first note, and its length to the last note's end.</summary>
        public static List<SequenceNote> SequenceOf(Phrase phrase, out float seconds)
        {
            var list = new List<SequenceNote>(phrase.notes.Count);
            long first = long.MaxValue, last = 0;
            foreach (PhraseNote n in phrase.notes)
            {
                first = Math.Min(first, n.start);
                last = Math.Max(last, n.end);
            }
            foreach (PhraseNote n in phrase.notes)
                list.Add(new SequenceNote((n.start - first) / (float)StandardPhrases.Sr, (n.end - n.start) / (float)StandardPhrases.Sr, n.pitch, n.velocity));
            seconds = list.Count > 0 ? (last - first) / (float)StandardPhrases.Sr : 0.1f;
            return list;
        }

        /// <summary>Applies the current entry again, undoing changes made since it was loaded.</summary>
        public bool Revert() => CurrentIndex >= 0 && Select(CurrentIndex);

        /// <summary>Every stored parameter to the instrument's default, under the name "Init".</summary>
        public void Initialise()
        {
            SynthPatch patch = Generator.CreateDefaultPatch();
            Apply(patch, Library.IndexOf(patch.name));
        }

        /// <summary>Saves the current values over the current user patch. Refused for a factory patch or none: use <see cref="SaveAs"/>.</summary>
        public bool Save(out string error)
        {
            if (CurrentIndex < 0 || CurrentIsFactory)
            {
                error = "a factory patch cannot be overwritten: save it under a new name";
                return false;
            }
            return SaveAs(Library.Entries[CurrentIndex].name, out error);
        }

        /// <summary>Saves the current values as a user patch (the name is sanitised) and makes it current.</summary>
        public bool SaveAs(string patchName, out string error)
        {
            SynthPatch patch = Generator.CapturePatch(patchName);
            if (!Library.Save(patch, patchName, out int index, out error)) return false;
            if (Generator.CurrentPatch != null) Generator.CurrentPatch.name = Library.Entries[index].name;
            CurrentIndex = index;
            Modified = false;
            _changed?.Invoke();
            return true;
        }

        /// <summary>Lists the user folder again (after files were added outside).</summary>
        public void Refresh()
        {
            string current = CurrentIndex >= 0 ? Library.Entries[CurrentIndex].name : null;
            Library.Refresh();
            CurrentIndex = current != null ? Library.IndexOf(current) : -1;
            _changed?.Invoke();
        }
    }
}
