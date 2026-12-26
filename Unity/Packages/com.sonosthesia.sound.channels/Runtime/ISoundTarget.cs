using System.Collections.Generic;
using Sonosthesia.Sound.Unity;

namespace Sonosthesia.Sound.Channels
{
    /// <summary>
    /// One thing a field moves: a voice destination or a shared parameter by its number, and how far
    /// it goes at 1 and at −1. Between them it goes straight, so a field at half moves it half as far.
    /// </summary>
    public readonly struct SoundReach
    {
        public readonly int Target;
        /// <summary>The amount at 1, and the amount the other way at −1.</summary>
        public readonly float Up, Down;
        /// <summary>The value is the thing's own and not an offset, so 0 is sent too (the resonator's contacts).</summary>
        public readonly bool Absolute;

        public SoundReach(int target, float up, float down, bool absolute = false)
        {
            Target = target;
            Up = up;
            Down = down;
            Absolute = absolute;
        }

        public SoundReach(int target, float scale) : this(target, scale, scale) { }

        public float Amount(float value) => value >= 0f ? value * Up : value * Down;
    }

    /// <summary>
    /// What a host offers to a channel (Virtual Instrument Design §15): which fields it has and what
    /// each moves. The players know no instrument by name; <see cref="SoundTargets.For"/> gives the
    /// one of a host. Names are looked up at setup and again when <see cref="RefreshVersion"/>
    /// changes; what a host lacks is said in words and is no error.
    /// </summary>
    public interface ISoundTarget
    {
        SynthHostBase Host { get; }

        /// <summary>Goes up when a name may reach something else: another patch or module, or a switch the tables look at. Asked once per step.</summary>
        int RefreshVersion();

        /// <summary>What its voices are played on; null for a host without voices.</summary>
        IVoiceTarget Voices { get; }

        /// <summary>The voice destination of the amplitude's release time, in octaves; 0 when it has none.</summary>
        int ReleaseDestination { get; }

        /// <summary>How long a voice sounds at most after its end with the patch of now, in seconds.</summary>
        float ReleaseSeconds { get; }

        /// <summary>Whether the patch of now has a mistake that touches the names; null when not.</summary>
        string PatchProblem { get; }

        /// <summary>
        /// What a field moves on one voice. False, with the reason in <paramref name="lack"/>, when the
        /// host has nothing for it. A pitch and a velocity are true and reach nothing: the note takes them.
        /// </summary>
        bool TryReachVoice(string field, List<SoundReach> reach, out string lack);

        /// <summary>What a field moves for all voices, by the host's shared parameters and in the unit of a contribution.</summary>
        bool TryReachShared(string field, List<SoundReach> reach, out string lack);

        /// <summary>Adds the names of its voice destinations: what a hub row can add to a voice channel. For Inspectors; it allocates.</summary>
        void ListVoiceNames(List<string> names);

        /// <summary>What a voice destination is called: a macro by the patch's name for it; null when it has no name.</summary>
        string VoiceName(int destination);
    }
}
