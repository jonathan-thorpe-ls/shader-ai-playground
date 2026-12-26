using System;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.Channels
{
    /// <summary>One sound a channel can be played with: a patch of the instrument, and the mapping made for it.</summary>
    [Serializable]
    public sealed class PlayedSound
    {
        [Tooltip("The patch, a file in JSON. It must be one of the instrument's.")]
        public TextAsset patch;

        [Tooltip("What each field of the input channel adds to a voice of this patch.")]
        public SoundMapping mapping;

        public PlayedSound() { }

        public PlayedSound(TextAsset patchFile, SoundMapping soundMapping)
        {
            patch = patchFile;
            mapping = soundMapping;
        }

        public string Name => patch != null ? patch.name : "-";

        /// <summary>The patch, read from its file. Allocates.</summary>
        public SynthPatch ReadPatch() => patch != null ? SynthPatch.FromJson(patch.text) : null;
    }

    /// <summary>
    /// Changes the sound of an instrument that a channel plays: its patch and, with it, the mapping of
    /// the <see cref="SoundMap"/> before it. The hub row of the voices needs the fields that any of the
    /// mappings adds (<see cref="SoundMapping.AddedFields"/>). Nothing is changed until <see cref="Use"/>
    /// is called: the map and the instrument start as they are set.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Sound/Sound Switch")]
    public sealed class SoundSwitch : MonoBehaviour
    {
        [Tooltip("The map whose mapping is changed.")]
        [SerializeField] private SoundMap map;

        [Tooltip("The instrument whose patch is changed.")]
        [SerializeField] private SynthHostBase synth;

        [Tooltip("The sounds. The first is the one the map and the instrument are set to.")]
        [SerializeField] private PlayedSound[] sounds = Array.Empty<PlayedSound>();

        [NonSerialized] private int _current;

        public SoundMap Map => map;
        public SynthHostBase Synth => synth;
        public int Count => sounds.Length;
        /// <summary>The sound in use.</summary>
        public int Current => _current;
        public string CurrentName => _current < sounds.Length && sounds[_current] != null ? sounds[_current].Name : "-";

        public PlayedSound SoundAt(int index) => sounds[index];

        /// <summary>Sets the switch; for builders and tests.</summary>
        public void Configure(SoundMap soundMap, SynthHostBase host, params PlayedSound[] played)
        {
            map = soundMap;
            synth = host;
            sounds = played ?? Array.Empty<PlayedSound>();
            _current = 0;
        }

        /// <summary>Plays with another sound from now on. False when there is none at that place, or its patch does not fit.</summary>
        public bool Use(int index)
        {
            if (index < 0 || index >= sounds.Length || sounds[index] == null || synth == null) return false;
            SynthPatch patch = sounds[index].ReadPatch();
            if (patch == null || !synth.ApplyPatch(patch)) return false;
            if (map != null) map.SetMapping(sounds[index].mapping);
            _current = index;
            return true;
        }
    }
}
