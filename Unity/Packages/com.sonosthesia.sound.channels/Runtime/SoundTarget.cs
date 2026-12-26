using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;

namespace Sonosthesia.Sound.Channels
{
    /// <summary>The target of each kind of host.</summary>
    public static class SoundTargets
    {
        /// <summary>Makes the target of a host: its own, or one that offers what every note instrument has. Null for no host.</summary>
        public static ISoundTarget For(SynthHostBase host) => host switch
        {
            null => null,
            SubtractiveSynthGenerator synth => new SubtractiveSoundTarget(synth),
            WavetableSynthGenerator synth => new WavetableSoundTarget(synth),
            SemiModularSynthGenerator synth => new SemiModularSoundTarget(synth),
            NoteSynthGeneratorBase synth => new NoteSoundTarget(synth),
            ResonatorGenerator resonator => new ResonatorSoundTarget(resonator),
            EffectHostBase effects => new EffectSoundTarget(effects),
            _ => new SharedSoundTarget(host),
        };
    }

    /// <summary>
    /// What every host has in common: the shared fields. A word is the macro of that name in the
    /// patch, whatever its slot, and otherwise what the host's table says (<see cref="TryWord"/>);
    /// any other name is a parameter's identifier.
    /// </summary>
    internal class SharedSoundTarget : ISoundTarget
    {
        private readonly float[] _watched;
        private int _changes;

        public SharedSoundTarget(SynthHostBase host, int watched = 0)
        {
            Host = host;
            _watched = new float[watched];
            for (int i = 0; i < watched; i++) _watched[i] = float.NaN;
        }

        public SynthHostBase Host { get; }
        public virtual IVoiceTarget Voices => null;
        public virtual int ReleaseDestination => 0;
        public virtual float ReleaseSeconds => 0f;

        /// <summary>A value that a table looks at (a switch, a time): when it changes, names are looked up again.</summary>
        protected virtual float Watched(int index) => 0f;

        public int RefreshVersion()
        {
            for (int i = 0; i < _watched.Length; i++)
            {
                float now = Watched(i);
                if (now == _watched[i]) continue;
                _watched[i] = now;
                _changes++;
            }
            return Host.NamesVersion + _changes;
        }

        public string PatchProblem
        {
            get
            {
                string twice = SoundWords.FindDuplicate(Host.MacroCount, Host.GetMacroName);
                return twice == null ? null : $"{PatchName} names two macros '{twice}': the first is used.";
            }
        }

        protected string PatchName
        {
            get
            {
                string name = Host.CurrentPatch?.name;
                return string.IsNullOrEmpty(name) ? "The patch" : $"The patch '{name}'";
            }
        }

        protected virtual string GainId => "MasterGainDb";

        /// <summary>The common field itself, by the letter: 'Brightness' is a parameter of the resonator and no word.</summary>
        protected static bool IsWordField(string field)
        {
            foreach (string word in SoundWords.All)
                if (string.Equals(word, field, StringComparison.Ordinal)) return true;
            return false;
        }

        protected int Macro(string word) => SoundWords.Find(word, Host.MacroCount, Host.GetMacroName);

        /// <summary>Why a word reaches nothing: there is no macro of that name and no table.</summary>
        protected string NoWord(string word) =>
            Host.MacroCount > 0 ? $"'{word}': {Lower(PatchName)} has no macro of that name." : $"'{word}': this instrument has nothing for it.";

        protected static string Lower(string sentence) => char.ToLowerInvariant(sentence[0]) + sentence.Substring(1);

        public virtual bool TryReachVoice(string field, List<SoundReach> reach, out string lack)
        {
            lack = $"'{field}': there are no voices here.";
            return false;
        }

        public bool TryReachShared(string field, List<SoundReach> reach, out string lack)
        {
            lack = null;
            if (field == SoundSharedSchema.Fields.Level) return Reach(GainId, 1f, reach, field, out lack);
            if (field == SoundSharedSchema.Fields.Bend)
            {
                if (Host.TryGetSharedBend(out int bend, out float perSemitone))
                {
                    reach.Add(new SoundReach(bend, perSemitone));
                    return true;
                }
                lack = $"'{field}': {Lower(PatchName)} has nothing to bend.";
                return false;
            }
            if (IsWordField(field))
            {
                int macro = Macro(field);
                if (macro < 0) return TryWord(field, reach, out lack);
                reach.Add(new SoundReach(Host.MacroParameter(macro), 1f));
                return true;
            }
            return Reach(field, 1f, reach, field, out lack);
        }

        public virtual void ListVoiceNames(List<string> names) { }

        public virtual string VoiceName(int destination) => null;

        /// <summary>What stands for a word where the patch has no macro of that name; one table per host.</summary>
        protected virtual bool TryWord(string word, List<SoundReach> reach, out string lack)
        {
            lack = NoWord(word);
            return false;
        }

        /// <summary>A parameter by its identifier, a dot written '.' or '_'.</summary>
        protected bool Reach(string id, float amount, List<SoundReach> reach, string field, out string lack)
        {
            int parameter = Host.FindSharedParameter(id);
            if (parameter < 0)
            {
                // Only the first '_' stands for the dot after a slot's name.
                int dot = id.IndexOf('_');
                if (dot > 0) parameter = Host.FindSharedParameter(id.Substring(0, dot) + "." + id.Substring(dot + 1));
            }
            if (parameter < 0)
            {
                lack = $"'{field}': {Lower(PatchName)} has no parameter '{id}' now.";
                return false;
            }
            if (!Host.CanContribute(parameter))
            {
                lack = $"'{field}': '{id}' is a switch, a choice or a count, which nothing can pull on.";
                return false;
            }
            reach.Add(new SoundReach(parameter, amount));
            lack = null;
            return true;
        }
    }

    /// <summary>A note instrument: its voices, by the destinations every one has names for, and each word by the note's own amount of its macro.</summary>
    internal class NoteSoundTarget : SharedSoundTarget
    {
        private readonly SynthVoiceTarget _voices;

        public NoteSoundTarget(NoteSynthGeneratorBase synth, int watched = 0) : base(synth, watched)
        {
            Synth = synth;
            _voices = new SynthVoiceTarget(synth);
        }

        protected NoteSynthGeneratorBase Synth { get; }
        public override IVoiceTarget Voices => _voices;
        public override int ReleaseDestination => Synth.VoiceDestination(ModDestination.AmpRelease);
        public override float ReleaseSeconds => 0.5f;

        public override bool TryReachVoice(string field, List<SoundReach> reach, out string lack)
        {
            lack = null;
            switch (field)
            {
                case SoundVoiceSchema.Fields.Pitch:
                case SoundVoiceSchema.Fields.Velocity: return true;
                case SoundVoiceSchema.Fields.AttackTime: return Neutral(ModDestination.AmpAttack, 1f, reach, field, out lack);
                case SoundVoiceSchema.Fields.Bend: return Neutral(ModDestination.Pitch, 1f, reach, field, out lack);
                case SoundVoiceSchema.Fields.Level: return Neutral(ModDestination.Level, 1f, reach, field, out lack);
                case SoundVoiceSchema.Fields.Pan: return TryPan(reach, out lack);
                case SoundVoiceSchema.Fields.DecayTime: return Neutral(ModDestination.AmpDecay, 1f, reach, field, out lack);
                case SoundVoiceSchema.Fields.ReleaseTime: return Neutral(ModDestination.AmpRelease, 1f, reach, field, out lack);
                case SoundWords.Space:
                    lack = $"'{field}': all voices share the room; it is a field of '{SoundSharedSchema.Name}'.";
                    return false;
            }
            if (IsWordField(field))
            {
                int macro = Macro(field);
                if (macro < 0) return TryVoiceWord(field, reach, out lack);
                reach.Add(new SoundReach(Synth.VoiceMacroDestination(macro), 1f));
                return true;
            }
            int destination = FindDestination(field);
            if (destination <= 0 || destination > Synth.VoiceDestinationCount)
            {
                lack = $"'{field}': no voice destination of this instrument has that name.";
                return false;
            }
            reach.Add(new SoundReach(destination, 1f));
            return true;
        }

        protected bool Neutral(ModDestination destination, float amount, List<SoundReach> reach, string field, out string lack)
        {
            int d = Synth.VoiceDestination(destination);
            lack = d > 0 ? null : $"'{field}': this instrument has nothing for it on a voice.";
            if (d > 0) reach.Add(new SoundReach(d, amount));
            return d > 0;
        }

        protected virtual bool TryPan(List<SoundReach> reach, out string lack) =>
            Neutral(ModDestination.Pan, 1f, reach, SoundVoiceSchema.Fields.Pan, out lack);

        /// <summary>What stands for a word on one voice where the patch has no macro of that name.</summary>
        protected virtual bool TryVoiceWord(string word, List<SoundReach> reach, out string lack)
        {
            lack = NoWord(word);
            return false;
        }

        /// <summary>The enum whose names and numbers are the instrument's voice destinations; null when it has no names for them.</summary>
        protected virtual Type Destinations => null;

        /// <summary>The number of a destination by its name in the instrument; 0 when it has none. A number written as text is no name.</summary>
        private int FindDestination(string name) =>
            Destinations != null && Enum.IsDefined(Destinations, name) ? Convert.ToInt32(Enum.Parse(Destinations, name)) : 0;

        public override void ListVoiceNames(List<string> names)
        {
            if (Destinations == null) return;
            foreach (object value in Enum.GetValues(Destinations))
            {
                int destination = Convert.ToInt32(value);
                if (destination > 0 && destination <= Synth.VoiceDestinationCount) names.Add(Enum.GetName(Destinations, value));
            }
        }

        public override string VoiceName(int destination)
        {
            for (int m = 0; m < Synth.MacroCount; m++)
                if (Synth.VoiceMacroDestination(m) == destination) return $"macro '{Synth.GetMacroName(m)}'";
            return Destinations == null ? null : Enum.GetName(Destinations, destination);
        }
    }

    internal sealed class WavetableSoundTarget : NoteSoundTarget
    {
        private readonly WavetableSynthGenerator _synth;

        public WavetableSoundTarget(WavetableSynthGenerator synth) : base(synth) => _synth = synth;

        protected override Type Destinations => typeof(WavetableDestination);

        public override float ReleaseSeconds
        {
            get
            {
                float sum = 0f;
                int points = (int)_synth.GetRest((int)WavetableParam.Env4Points);
                int stride = WavetableParam.Env4Point2Time - WavetableParam.Env4Point1Time;
                for (int k = 0; k < points && k < 8; k++) sum += _synth.GetRest((int)WavetableParam.Env4Point1Time + k * stride);
                return sum;
            }
        }
    }

    internal sealed class SemiModularSoundTarget : NoteSoundTarget
    {
        private readonly SemiModularSynthGenerator _synth;

        public SemiModularSoundTarget(SemiModularSynthGenerator synth) : base(synth) => _synth = synth;

        protected override Type Destinations => typeof(SemiModularDestination);

        /// <summary>A note's three channels have a place each, and move together.</summary>
        protected override bool TryPan(List<SoundReach> reach, out string lack)
        {
            for (int c = 0; c < SemiModularParameters.Channels; c++)
                reach.Add(new SoundReach((int)SemiModularDestination.PanA + c, 1f));
            lack = null;
            return true;
        }

        public override float ReleaseSeconds
        {
            get
            {
                float longest = 0f;
                for (int c = 0; c < SemiModularParameters.Channels; c++)
                {
                    if (_synth.GetRest(SemiModularParameters.Of(c, SemiModularParameters.Type)) <= 0f) continue;
                    longest = Math.Max(longest, EnvelopeSeconds(_synth.GetEnvelope(c), _synth.GetRest(SemiModularParameters.Tempo)));
                }
                return longest;
            }
        }

        private static unsafe float EnvelopeSeconds(EnvelopeShape envelope, float tempo)
        {
            float sum = 0f;
            for (int i = 0; i < envelope.count; i++) sum += envelope.time[i];
            return envelope.beats ? sum * 60f / Math.Max(1f, tempo) : sum;
        }
    }

    /// <summary>
    /// The subtractive synth, whose patches name no macro. Its table (plan §5.4) was settled from what
    /// every parameter does to each word on its factory patches.
    /// </summary>
    internal sealed class SubtractiveSoundTarget : NoteSoundTarget
    {
        private const float CutoffTravel = 0.2f, MotionTravel = 0.15f, NoiseTravel = 0.25f, ReleaseTravel = 0.25f, ResonanceTravel = 0.15f, MixTravel = 0.25f;

        private static readonly (SubtractiveParam on, string mix)[] Rooms =
        {
            (SubtractiveParam.ReverbOn, nameof(SubtractiveParam.ReverbMix)),
            (SubtractiveParam.DelayOn, nameof(SubtractiveParam.DelayMix)),
            (SubtractiveParam.ChorusOn, nameof(SubtractiveParam.ChorusMix)),
        };

        public SubtractiveSoundTarget(SubtractiveSynthGenerator synth) : base(synth, Rooms.Length + 1) { }

        // The release is looked at because a voice's is in octaves of it.
        protected override float Watched(int index) =>
            Host.GetRest(index < Rooms.Length ? (int)Rooms[index].on : (int)SubtractiveParam.AmpRelease);

        public override float ReleaseSeconds => Host.GetSoundingValue((int)SubtractiveParam.AmpRelease);

        protected override Type Destinations => typeof(ModDestination);

        protected override bool TryWord(string word, List<SoundReach> reach, out string lack)
        {
            switch (word)
            {
                case SoundWords.Brightness: return Reach(nameof(SubtractiveParam.CutoffHz), CutoffTravel, reach, word, out lack);
                case SoundWords.Motion: return Reach(nameof(SubtractiveParam.LfoToCutoffOctaves), MotionTravel, reach, word, out lack);
                case SoundWords.Air: return Reach(nameof(SubtractiveParam.NoiseLevel), NoiseTravel, reach, word, out lack);
                case SoundWords.Ring:
                    return Reach(nameof(SubtractiveParam.AmpRelease), ReleaseTravel, reach, word, out lack) &&
                           Reach(nameof(SubtractiveParam.Resonance), ResonanceTravel, reach, word, out lack);
                case SoundWords.Space:
                    foreach ((SubtractiveParam on, string mix) in Rooms)
                        if (Host.GetRest((int)on) > 0.5f) return Reach(mix, MixTravel, reach, word, out lack);
                    lack = $"'{word}': {Lower(PatchName)} has its reverb, delay and chorus switched off.";
                    return false;
            }
            lack = $"'{word}': nothing in this synth does it.";
            return false;
        }

        protected override bool TryVoiceWord(string word, List<SoundReach> reach, out string lack)
        {
            switch (word)
            {
                case SoundWords.Brightness:
                {
                    ParamSpec cutoff = SubtractiveParameters.Spec(SubtractiveParam.CutoffHz);
                    return Neutral(ModDestination.Cutoff, CutoffTravel * (float)Math.Log(cutoff.max / cutoff.min, 2), reach, word, out lack);
                }
                case SoundWords.Air: return Neutral(ModDestination.NoiseLevel, NoiseTravel, reach, word, out lack);
                case SoundWords.Ring:
                {
                    int release = ReleaseDestination;
                    reach.Add(new SoundReach(release, ReleaseOctaves(ReleaseTravel), -ReleaseOctaves(-ReleaseTravel)));
                    return Neutral(ModDestination.Resonance, ResonanceTravel, reach, word, out lack);
                }
                case SoundWords.Motion:
                    lack = $"'{word}': a voice of this synth has no movement of its own; it is offered in '{SoundSharedSchema.Name}'.";
                    return false;
            }
            lack = $"'{word}': nothing in this synth does it.";
            return false;
        }

        /// <summary>The octaves of time that a fraction of the release knob's travel makes from where it rests.</summary>
        private float ReleaseOctaves(float travel)
        {
            const int parameter = (int)SubtractiveParam.AmpRelease;
            Synth.VoiceOffsetLimits(ReleaseDestination, out float shortest, out float longest);
            float rest = Host.GetRest(parameter);
            if (!Host.TryGetSharedParameter(parameter, out ParamInfo info) || rest <= 0f) return travel >= 0f ? 1f : -1f;
            float moved = info.FromNormalised(info.ToNormalised(rest) + travel);
            return moved <= 0f ? shortest : Math.Clamp((float)Math.Log(moved / rest, 2), shortest, longest);
        }
    }

    /// <summary>
    /// The resonator: a voice is a strike and, where the channel has a field for a contact, a contact.
    /// The body is one for all, so a voice has no pitch and no words.
    /// </summary>
    internal sealed class ResonatorSoundTarget : SharedSoundTarget
    {
        private readonly ResonatorVoiceTarget _voices;

        public ResonatorSoundTarget(ResonatorGenerator resonator) : base(resonator) => _voices = new ResonatorVoiceTarget(resonator);

        public override IVoiceTarget Voices => _voices;
        public override float ReleaseSeconds => Host.GetSoundingValue((int)ResonatorParam.DecaySeconds);

        public override bool TryReachVoice(string field, List<SoundReach> reach, out string lack)
        {
            lack = null;
            if (field == SoundVoiceSchema.Fields.Velocity) return true;
            if (Enum.IsDefined(typeof(ContactParam), field))
            {
                reach.Add(new SoundReach(ResonatorVoiceTarget.DestinationOf(Enum.Parse<ContactParam>(field)), 1f, 1f, true));
                return true;
            }
            lack = field == SoundVoiceSchema.Fields.Pitch
                ? $"'{field}': all strikes share one body, which has one pitch (its Tune)."
                : $"'{field}': all strikes share one body; a contact has Speed, Pressure and Position.";
            return false;
        }

        public override void ListVoiceNames(List<string> names) => names.AddRange(Enum.GetNames(typeof(ContactParam)));

        public override string VoiceName(int destination)
        {
            foreach (ContactParam contact in (ContactParam[])Enum.GetValues(typeof(ContactParam)))
                if (ResonatorVoiceTarget.DestinationOf(contact) == destination) return contact.ToString();
            return null;
        }

        protected override bool TryWord(string word, List<SoundReach> reach, out string lack)
        {
            switch (word)
            {
                case SoundWords.Brightness: return Reach(nameof(ResonatorParam.Brightness), 0.2f, reach, word, out lack);
                case SoundWords.Grit: return Reach(nameof(ResonatorParam.Roughness), 0.25f, reach, word, out lack);
                case SoundWords.Body: return Reach(nameof(ResonatorParam.Hardness), -0.25f, reach, word, out lack);
                case SoundWords.Ring: return Reach(nameof(ResonatorParam.DecaySeconds), 0.2f, reach, word, out lack);
                case SoundWords.Space:
                    return Reach(nameof(ResonatorParam.ReverbMix), 0.2f, reach, word, out lack) &&
                           Reach(nameof(ResonatorParam.Width), 0.15f, reach, word, out lack);
            }
            lack = $"'{word}': nothing in this instrument does it.";
            return false;
        }
    }

    /// <summary>A chain of effects, on a source or on a bus. It has the words whose module it holds and has switched on.</summary>
    internal sealed class EffectSoundTarget : SharedSoundTarget
    {
        private readonly EffectHostBase _effects;

        public EffectSoundTarget(EffectHostBase effects) : base(effects, EffectChainParameters.Slots) => _effects = effects;

        protected override string GainId => "OutputGain";

        protected override float Watched(int slot) => IsOn(slot) ? 1f : 0f;

        private bool IsOn(int slot) => _effects.GetParameterTarget(EffectChainParameters.Of(slot, EffectChainParameters.On)) > 0.5f;

        protected override bool TryWord(string word, List<SoundReach> reach, out string lack)
        {
            string missing = null;
            bool off = false;
            for (int slot = 0; slot < EffectChainParameters.Slots; slot++)
            {
                if (!Moves(word, _effects.ModuleIn(slot), out string cell, out float amount, out missing)) continue;
                if (IsOn(slot)) return Reach($"Slot{slot + 1}.{cell}", amount, reach, word, out lack);
                off = true;
            }
            lack = missing == null ? $"'{word}': no effect does it."
                : off ? $"'{word}': {missing} is switched off."
                : $"'{word}': there is no {missing} in the chain.";
            return false;
        }

        /// <summary>What a module moves for a word, if it does; <paramref name="needs"/> names the modules that do, null for a word that none does.</summary>
        private static bool Moves(string word, ModuleType module, out string cell, out float amount, out string needs)
        {
            cell = "Mix";
            amount = 0.25f;
            needs = null;
            switch (word)
            {
                case SoundWords.Brightness:
                case SoundWords.Body:
                    needs = "equaliser";
                    cell = word == SoundWords.Body ? "Low" : "High";
                    amount = 6f;
                    return module == ModuleType.Equaliser;
                case SoundWords.Motion:
                    needs = "phaser, flanger, chorus or grain delay";
                    return module is ModuleType.Phaser or ModuleType.Flanger or ModuleType.Chorus or ModuleType.GrainDelay;
                case SoundWords.Ring:
                    needs = "comb bank, bodies, plate or reverb";
                    cell = module == ModuleType.CombBank ? "Feedback" : "Decay";
                    if (module == ModuleType.CombBank) amount = 0.1f;
                    return module is ModuleType.CombBank or ModuleType.Bodies or ModuleType.Plate or ModuleType.Reverb;
                case SoundWords.Space:
                    needs = "reverb, plate, echoes or delay";
                    return module is ModuleType.Reverb or ModuleType.Plate or ModuleType.Echoes or ModuleType.Delay;
            }
            return false;
        }
    }
}
