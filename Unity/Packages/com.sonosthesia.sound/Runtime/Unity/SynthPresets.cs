// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.IO;
using Sonosthesia.Sound.Engine;
using UnityEngine;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// Presets for the <see cref="SubtractiveSynthGenerator"/> on the same object (phase 2 plan
    /// §7.6): factory patches from <see cref="factoryPatches"/>, user patches in
    /// <c>Application.persistentDataPath/Patches/</c>. Loading a patch applies it through
    /// <see cref="SubtractiveSynthGenerator.ApplyPatch"/>: smoothed parameters ramp and notes keep
    /// sounding. <see cref="Modified"/> is set when a stored parameter changes after a load or a
    /// save. Main thread only.
    /// </summary>
    [RequireComponent(typeof(SubtractiveSynthGenerator))]
    public sealed class SynthPresets : MonoBehaviour
    {
        public const string UserFolderName = "Patches";

        [Tooltip("Factory patches (JSON of a SynthPatch), in the order Previous and Next walk them. They cannot be overwritten.")]
        public List<TextAsset> factoryPatches = new List<TextAsset>();
        [Tooltip("Folder for user patches. Empty: Application.persistentDataPath/Patches.")]
        public string userFolderOverride = "";

        SubtractiveSynthGenerator _synth;
        SynthPresetLibrary _library;
        bool _applying;
        bool _subscribed;

        /// <summary>The current entry, its name, or whether it was changed: any of them changed.</summary>
        public event Action Changed;

        public SubtractiveSynthGenerator Synth => _synth != null ? _synth : _synth = GetComponent<SubtractiveSynthGenerator>();

        public string UserFolder => string.IsNullOrEmpty(userFolderOverride)
            ? Path.Combine(Application.persistentDataPath, UserFolderName)
            : userFolderOverride;

        public SynthPresetLibrary Library
        {
            get
            {
                if (_library != null) return _library;
                var json = new List<string>();
                foreach (TextAsset asset in factoryPatches)
                    if (asset != null) json.Add(asset.text);
                _library = new SynthPresetLibrary(UserFolder, json);
                CurrentIndex = _library.IndexOf(Synth.initialPatch != null ? Synth.initialPatch.name : "");
                Subscribe();
                return _library;
            }
        }

        /// <summary>Index in <see cref="SynthPresetLibrary.Entries"/> of the patch loaded or saved last; -1 for none.</summary>
        public int CurrentIndex { get; private set; } = -1;

        /// <summary>The patch name the synthesizer carries.</summary>
        public string CurrentName => Synth.initialPatch != null ? Synth.initialPatch.name : "";

        public bool CurrentIsFactory => CurrentIndex >= 0 && CurrentIndex < Library.Entries.Count && Library.Entries[CurrentIndex].isFactory;

        /// <summary>A stored parameter changed since the patch was loaded or saved.</summary>
        public bool Modified { get; private set; }

        void OnEnable() => Subscribe();

        void OnDisable()
        {
            if (_subscribed && _synth != null) _synth.ParameterChanged -= OnParameterChanged;
            _subscribed = false;
        }

        void Subscribe()
        {
            if (_subscribed || !isActiveAndEnabled) return;
            Synth.ParameterChanged += OnParameterChanged;
            _subscribed = true;
        }

        void OnParameterChanged(SubtractiveParam p, float value)
        {
            if (_applying || Modified || !SubtractiveParameters.Info(p).persist) return;
            Modified = true;
            Changed?.Invoke();
        }

        void Apply(SynthPatch patch, int index)
        {
            _applying = true;
            try { Synth.ApplyPatch(patch); }
            finally { _applying = false; }
            CurrentIndex = index;
            Modified = false;
            Changed?.Invoke();
        }

        /// <summary>Loads and applies an entry. False when it cannot be read.</summary>
        public bool Select(int index)
        {
            SynthPatch patch = Library.Load(index);
            if (patch == null) return false;
            Apply(patch, index);
            return true;
        }

        public bool Next() => Select(Library.Step(CurrentIndex, 1));
        public bool Previous() => Select(Library.Step(CurrentIndex, -1));

        /// <summary>Applies the current entry again, undoing changes made since it was loaded.</summary>
        public bool Revert() => CurrentIndex >= 0 && Select(CurrentIndex);

        /// <summary>Every stored parameter to its default, under the name "Init".</summary>
        public void Initialise()
        {
            SynthPatch patch = SynthPatch.CreateDefault();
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
            SynthPatch patch = Synth.CapturePatch(patchName);
            if (!Library.Save(patch, patchName, out int index, out error)) return false;
            if (Synth.initialPatch != null) Synth.initialPatch.name = Library.Entries[index].name;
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
