using Sonosthesia.Channels;
using Sonosthesia.Sound.Engine;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Sound.Channels
{
    /// <summary>
    /// The <c>soundVoice</c> schema (Virtual Instrument Design §15): a stream is one voice of a
    /// synthesizer. Every field but the first two is an offset from what the patch gives, 0 meaning
    /// "as the patch".
    /// <list type="table">
    /// <item><term>pitch, velocity</term><description>Fixed. A note number (<see cref="DefaultPitch"/>) and 0 to 1 (<see cref="DefaultVelocity"/>). Whoever writes the stream always writes these two.</description></item>
    /// <item><term>attackTime</term><description>Fixed. Octaves of the amplitude's attack time.</description></item>
    /// <item><term>bend</term><description>Changing. Semitones.</description></item>
    /// <item><term>level, pan</term><description>Changing, −1 to 1: silence to twice the gain; left to right.</description></item>
    /// <item><term>decayTime</term><description>Changing. Octaves of the amplitude's decay time.</description></item>
    /// <item><term>brightness, grit, motion, air, body, ring</term><description>Changing, −1 to 1: the common words (<see cref="SoundWords"/>), for this voice only.</description></item>
    /// <item><term>releaseTime</term><description>Final. Octaves of the amplitude's release time.</description></item>
    /// </list>
    /// A hub row adds the fields that one synthesizer alone has, each named as its voice destination
    /// and in its real unit: <c>Osc1Position, Env2Attack:fixed</c>.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class SoundVoiceSchema
    {
        public const string Name = "soundVoice";
        public const float DefaultPitch = ChannelPitch.Default;
        public const float DefaultVelocity = 0.7f;

        public static class Fields
        {
            public const string Pitch = "pitch";
            public const string Velocity = "velocity";
            public const string AttackTime = "attackTime";
            public const string Bend = "bend";
            public const string Level = "level";
            public const string Pan = "pan";
            public const string DecayTime = "decayTime";
            public const string ReleaseTime = "releaseTime";
        }

        public static readonly ChannelSchema Schema = ChannelSchema.Create(Name,
            ChannelFieldDefinition.Fixed(Fields.Pitch),
            ChannelFieldDefinition.Fixed(Fields.Velocity),
            ChannelFieldDefinition.Fixed(Fields.AttackTime),
            ChannelFieldDefinition.Changing(Fields.Bend),
            ChannelFieldDefinition.Changing(Fields.Level),
            ChannelFieldDefinition.Changing(Fields.Pan),
            ChannelFieldDefinition.Changing(Fields.DecayTime),
            ChannelFieldDefinition.Changing(SoundWords.Brightness),
            ChannelFieldDefinition.Changing(SoundWords.Grit),
            ChannelFieldDefinition.Changing(SoundWords.Motion),
            ChannelFieldDefinition.Changing(SoundWords.Air),
            ChannelFieldDefinition.Changing(SoundWords.Body),
            ChannelFieldDefinition.Changing(SoundWords.Ring),
            ChannelFieldDefinition.Final(Fields.ReleaseTime));

        /// <summary>The value of a field that changes nothing: 0 for all but the pitch and the velocity.</summary>
        public static float NeutralOf(string field) =>
            field == Fields.Pitch ? DefaultPitch : field == Fields.Velocity ? DefaultVelocity : 0f;

        /// <summary>The problem met at registration, or null.</summary>
        public static string Problem => s_registration.Problem;

        private static readonly SchemaRegistration s_registration = new(Schema);

        /// <summary>Registers the schema once; the hubs hear of it (<see cref="ChannelSchemas.Version"/>).</summary>
        public static bool EnsureRegistered() => s_registration.Ensure();

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterAtStart() => EnsureRegistered();
    }

    /// <summary>
    /// The <c>soundShared</c> schema (Virtual Instrument Design §15): a stream is one contributor
    /// to what all the voices of a synthesizer share, or to a chain of effects. Streams add up; at 0,
    /// and once every stream is gone, everything is as the patch has it.
    /// <list type="table">
    /// <item><term>level</term><description>Changing. Decibels on the master or output gain.</description></item>
    /// <item><term>bend</term><description>Changing. Semitones on every voice.</description></item>
    /// <item><term>brightness, grit, motion, air, body, ring, space</term><description>Changing, −1 to 1: the common words (<see cref="SoundWords"/>), for every voice.</description></item>
    /// </list>
    /// A hub row adds the parameters that one instrument alone has, each named by its identifier with
    /// a dot written <c>_</c>: <c>DelayFeedback, O2_Decay</c>. They add in fractions of their control's
    /// travel, a gain in decibels.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class SoundSharedSchema
    {
        public const string Name = "soundShared";

        public static class Fields
        {
            public const string Level = "level";
            public const string Bend = "bend";
        }

        public static readonly ChannelSchema Schema = ChannelSchema.Create(Name,
            ChannelFieldDefinition.Changing(Fields.Level),
            ChannelFieldDefinition.Changing(Fields.Bend),
            ChannelFieldDefinition.Changing(SoundWords.Brightness),
            ChannelFieldDefinition.Changing(SoundWords.Grit),
            ChannelFieldDefinition.Changing(SoundWords.Motion),
            ChannelFieldDefinition.Changing(SoundWords.Air),
            ChannelFieldDefinition.Changing(SoundWords.Body),
            ChannelFieldDefinition.Changing(SoundWords.Ring),
            ChannelFieldDefinition.Changing(SoundWords.Space));

        /// <summary>The problem met at registration, or null.</summary>
        public static string Problem => s_registration.Problem;

        private static readonly SchemaRegistration s_registration = new(Schema);

        /// <summary>Registers the schema once; the hubs hear of it (<see cref="ChannelSchemas.Version"/>).</summary>
        public static bool EnsureRegistered() => s_registration.Ensure();

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterAtStart() => EnsureRegistered();
    }

    internal sealed class SchemaRegistration
    {
        private readonly ChannelSchema _schema;
        private bool _done;

        public string Problem { get; private set; }

        public SchemaRegistration(ChannelSchema schema) => _schema = schema;

        public bool Ensure()
        {
            if (_done) return Problem == null;
            _done = true;
            if (!ChannelSchemas.Register(_schema, out string error))
            {
                Problem = error;
                Debug.LogError($"Schema '{_schema.Name}': {error}");
            }
            return Problem == null;
        }
    }
}
