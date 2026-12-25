// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.13, M16).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// The moods and the energy of an environment (phase 5 plan §5.13).
    /// <para>
    /// <b>Moods.</b> <see cref="SetMood"/> applies the mood's patch to the emitters of each role
    /// (<c>ApplyPatch</c>: sounding notes carry on) and eases the scene's values
    /// (<see cref="Value"/>) and colours from the mood left to the new one over
    /// <see cref="easeSeconds"/>.
    /// </para>
    /// <para>
    /// <b>Energy.</b> One value from 0 to 1 (<see cref="energy"/>, the band's slider). Left alone it
    /// breathes slowly round its setting (<see cref="breatheDepth"/> over
    /// <see cref="breatheSeconds"/>); <see cref="EffectiveEnergy"/> is what is applied. Each frame
    /// the director streams each mood macro (<see cref="MoodMacro"/>) to the emitters of its role,
    /// and the scene reads its values at that energy. Only macros within 0 to 1 are streamed (rule
    /// 6); a mood that names another parameter is reported in <see cref="Problems"/> and that range
    /// is left out.
    /// </para>
    /// <para>
    /// <b>The reverb.</b> With a <see cref="bus"/>, the emitters that have a <see cref="SoundSend"/> to
    /// it share its reverb (phase 8 plan §5.8): each patch is applied without its own, at the level
    /// its mix left the dry sound, and the emitter sends at that mix (<see cref="EnvironmentReverb"/>).
    /// The reverb's decay and damping are values of the mood and ease with the others.
    /// </para>
    /// </summary>
    public sealed class EnvironmentDirector : MonoBehaviour
    {
        public List<EnvironmentMood> moods = new List<EnvironmentMood>();
        public List<SoundEmitter> emitters = new List<SoundEmitter>();
        [Tooltip("The bus whose reverb the emitters share. None: each patch keeps its own.")]
        public SoundBus bus;
        public int startMood;
        [Range(0f, 1f)] public float energy = 0.5f;
        [Tooltip("How far the energy breathes either side of its setting.")]
        public float breatheDepth = 0.06f;
        [Tooltip("Seconds of one breath.")]
        public float breatheSeconds = 40f;
        [Tooltip("Seconds over which values and colours ease from one mood to the next.")]
        public float easeSeconds = 2f;

        struct BoundMacro
        {
            public SoundEmitter emitter;
            public int index;
            public MoodMacro macro;
        }

        readonly List<BoundMacro> _macros = new List<BoundMacro>();
        readonly Dictionary<TextAsset, SynthPatch> _patches = new Dictionary<TextAsset, SynthPatch>();
        readonly Dictionary<TextAsset, EnvironmentReverb> _dry = new Dictionary<TextAsset, EnvironmentReverb>();
        readonly List<string> _problems = new List<string>();
        int _mood = -1, _previous = -1;
        float _changedAt = float.NegativeInfinity;
        double _breath;
        float _decay = -1f, _damping = -1f;

        /// <summary>The mood in force; -1 before the first.</summary>
        public int MoodIndex => _mood;
        public EnvironmentMood Mood => _mood >= 0 && _mood < moods.Count ? moods[_mood] : null;
        /// <summary>The energy applied this frame: the setting and its breath, within 0 to 1.</summary>
        public float EffectiveEnergy { get; private set; }
        /// <summary>From 0 just after a mood change to 1 once eased (smoothed).</summary>
        public float EaseProgress
        {
            get
            {
                if (_previous < 0 || easeSeconds <= 0f) return 1f;
                float t = Mathf.Clamp01((Time.time - _changedAt) / easeSeconds);
                return t * t * (3f - 2f * t);
            }
        }
        /// <summary>What the moods asked for and could not have (an unknown role's macro, a parameter that is not a macro).</summary>
        public IReadOnlyList<string> Problems => _problems;
        /// <summary>Raised after a mood is applied, with its index.</summary>
        public event Action<int> MoodChanged;

        void Start()
        {
            EffectiveEnergy = Mathf.Clamp01(energy);
            if (_mood < 0 && moods.Count > 0) SetMood(startMood);
        }

        /// <summary>Applies mood <paramref name="index"/> (wrapped into the list).</summary>
        public void SetMood(int index)
        {
            if (moods.Count == 0) return;
            index = ((index % moods.Count) + moods.Count) % moods.Count;
            _previous = _mood;
            _mood = index;
            _changedAt = Time.time;
            EnvironmentMood mood = moods[index];
            foreach (SoundEmitter emitter in emitters)
            {
                if (emitter == null || emitter.generator == null) continue;
                TextAsset patchAsset = mood.PatchFor(emitter.role);
                if (patchAsset == null) continue;
                if (!_patches.TryGetValue(patchAsset, out SynthPatch patch))
                {
                    patch = SynthPatch.FromJson(patchAsset.text);
                    _patches[patchAsset] = patch;
                }
                if (bus != null && emitter.Send != null && emitter.Send.bus == bus)
                {
                    if (!_dry.TryGetValue(patchAsset, out EnvironmentReverb dry))
                    {
                        dry = EnvironmentReverb.TakeFrom(patch);
                        _dry[patchAsset] = dry;
                    }
                    patch = dry.patch;
                    emitter.Send.levelDb = dry.sendDb;
                    emitter.ReverbTrimDb = dry.trimDb;
                }
                else emitter.ReverbTrimDb = 0f;
                if (!emitter.generator.ApplyPatch(patch)) Report($"{mood.name}: the patch {patchAsset.name} is not for {emitter.name}'s instrument");
            }
            BindMacros(mood);
            MoodChanged?.Invoke(index);
        }

        /// <summary>Steps through the moods: +1 the next, -1 the one before.</summary>
        public void Step(int step) => SetMood((_mood < 0 ? 0 : _mood) + step);

        void BindMacros(EnvironmentMood mood)
        {
            _macros.Clear();
            foreach (MoodMacro m in mood.macros)
            {
                bool any = false;
                foreach (SoundEmitter emitter in emitters)
                {
                    if (emitter == null || emitter.role != m.role) continue;
                    any = true;
                    if (m.parameter == null || !m.parameter.StartsWith("Macro", StringComparison.Ordinal) || !emitter.TryParameter(m.parameter, out int index))
                    {
                        Report($"{mood.name}: {m.parameter} of {m.role} is not a macro of {emitter.name}'s instrument; left out");
                        continue;
                    }
                    _macros.Add(new BoundMacro { emitter = emitter, index = index, macro = m });
                }
                if (!any) Report($"{mood.name}: no emitter has the role {m.role}");
            }
        }

        void Report(string problem)
        {
            if (_problems.Contains(problem)) return;
            _problems.Add(problem);
            Debug.LogWarning("EnvironmentDirector (" + name + "): " + problem);
        }

        /// <summary>A value of the scene at the energy, eased from the mood left; <paramref name="fallback"/> when the mood has none.</summary>
        public float Value(string valueName, float fallback = 0f) => ValueAt(valueName, EffectiveEnergy, fallback);

        /// <summary>A value of the scene at <paramref name="energy"/> rather than the energy applied (a scene that shapes its own curve), eased from the mood left.</summary>
        public float ValueAt(string valueName, float energy, float fallback = 0f)
        {
            EnvironmentMood mood = Mood;
            if (mood == null || !mood.TryValue(valueName, energy, out float current)) return fallback;
            float ease = EaseProgress;
            if (ease >= 1f || _previous < 0 || _previous >= moods.Count || !moods[_previous].TryValue(valueName, energy, out float before))
                return current;
            return Mathf.LerpUnclamped(before, current, ease);
        }

        /// <summary>Colour <paramref name="index"/> of the palette, eased from the mood left.</summary>
        public Color Colour(int index)
        {
            EnvironmentMood mood = Mood;
            if (mood == null) return Color.white;
            Color current = mood.Colour(index);
            float ease = EaseProgress;
            if (ease >= 1f || _previous < 0 || _previous >= moods.Count) return current;
            return Color.Lerp(moods[_previous].Colour(index), current, ease);
        }

        /// <summary>The MIDI note of a degree of the mood's scale.</summary>
        public int Note(int degree) => Mood != null ? Mood.Note(degree) : 60 + degree;

        /// <summary>The mood's decay and damping to the bus's reverb, while they change.</summary>
        void StreamReverb()
        {
            if (bus == null) return;
            float decay = Value(EnvironmentReverb.DecayValue, -1f), damping = Value(EnvironmentReverb.DampingValue, -1f);
            if (decay >= 0f && decay != _decay) bus.StreamParameter(EffectChainParameters.Cell(EnvironmentReverb.Slot, EnvironmentReverb.DecayCell), decay);
            if (damping >= 0f && damping != _damping) bus.StreamParameter(EffectChainParameters.Cell(EnvironmentReverb.Slot, EnvironmentReverb.DampingCell), damping);
            _decay = decay;
            _damping = damping;
        }

        void Update()
        {
            StreamReverb();
            if (breatheSeconds > 0f) _breath += Time.deltaTime / breatheSeconds;
            if (_breath > 1.0) _breath -= Math.Floor(_breath);
            EffectiveEnergy = Mathf.Clamp01(energy + breatheDepth * Mathf.Sin(2f * Mathf.PI * (float)_breath));
            for (int i = 0; i < _macros.Count; i++)
            {
                BoundMacro b = _macros[i];
                if (b.emitter == null) continue;
                b.emitter.StreamParameter(b.index, b.macro.At(EffectiveEnergy));
            }
        }
    }
}
