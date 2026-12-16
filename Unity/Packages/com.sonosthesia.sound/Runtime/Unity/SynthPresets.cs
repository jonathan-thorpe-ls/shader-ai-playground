// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 2 plan §7.6; for any instrument's generator, phase 4 plan §5.6, M13).

using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// Presets for the instrument's generator on the same object (phase 2 plan §7.6; since phase
    /// 4, M13, the <see cref="SubtractiveSynthGenerator"/> or the <see cref="ResonatorGenerator"/>):
    /// factory patches from <see cref="factoryPatches"/>, user patches in
    /// <c>Application.persistentDataPath/</c> plus the generator's
    /// <see cref="SynthGeneratorBase.UserPatchFolderName"/> (<c>Patches</c> for the synth,
    /// <c>ResonatorPatches</c> for the resonator). Only the generator's own instrument's patches are
    /// listed and loaded. Loading a patch applies it through
    /// <see cref="SynthGeneratorBase.ApplyPatch"/>: smoothed parameters ramp and notes or contacts
    /// keep sounding. <see cref="Modified"/> is set when a stored parameter changes after a load or
    /// a save. Main thread only.
    /// </summary>
    [RequireComponent(typeof(SynthGeneratorBase))]
    public sealed class SynthPresets : MonoBehaviour
    {
        /// <summary>The subtractive synth's user folder name.</summary>
        public const string UserFolderName = "Patches";

        [Tooltip("Factory patches (JSON of a SynthPatch), in the order Previous and Next walk them. They cannot be overwritten. Patches for another instrument are left out.")]
        public List<TextAsset> factoryPatches = new List<TextAsset>();
        [Tooltip("Folder for user patches. Empty: Application.persistentDataPath/Patches for the synth, /ResonatorPatches for the resonator.")]
        public string userFolderOverride = "";

        SynthGeneratorBase _generator;
        SynthPresetLibrary _library;
        bool _applying;
        bool _subscribed;

        /// <summary>The current entry, its name, or whether it was changed: any of them changed.</summary>
        public event Action Changed;

        /// <summary>The instrument's generator on this object.</summary>
        public SynthGeneratorBase Generator => _generator != null ? _generator : _generator = GetComponent<SynthGeneratorBase>();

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
            Generator.StoredParameterChanged += OnStoredParameterChanged;
            _subscribed = true;
        }

        void OnStoredParameterChanged()
        {
            if (_applying || Modified) return;
            Modified = true;
            Changed?.Invoke();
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
            Changed?.Invoke();
            return true;
        }

        /// <summary>Loads and applies an entry. False when it cannot be read.</summary>
        public bool Select(int index)
        {
            SynthPatch patch = Library.Load(index);
            return patch != null && Apply(patch, index);
        }

        public bool Next() => Select(Library.Step(CurrentIndex, 1));
        public bool Previous() => Select(Library.Step(CurrentIndex, -1));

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
            Changed?.Invoke();
            return true;
        }

        /// <summary>Lists the user folder again (after files were added outside).</summary>
        public void Refresh()
        {
            string current = CurrentIndex >= 0 ? Library.Entries[CurrentIndex].name : null;
            Library.Refresh();
            CurrentIndex = current != null ? Library.IndexOf(current) : -1;
            Changed?.Invoke();
        }
    }
}
