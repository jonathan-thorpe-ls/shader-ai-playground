using Sonosthesia.Channels;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Midi.Channels
{
    /// <summary>
    /// The <c>note</c> schema (Design §6, D9), registered by this package through the public
    /// registration call of the channels core. A note is a stream: it begins at the note-on and
    /// ends at the note-off.
    /// <list type="table">
    /// <item><term>pitch</term><description>A note number with a fraction, changing: a note from MIDI keeps its key; a pad may glide.</description></item>
    /// <item><term>velocity</term><description>0 to 1, fixed at the begin.</description></item>
    /// <item><term>bend</term><description>Semitones, apart from the pitch, changing.</description></item>
    /// <item><term>pressure, slide</term><description>0 to 1, changing.</description></item>
    /// <item><term>channel</term><description>The MIDI channel the note came on, 1 to 16 (0 when it came from no channel), fixed.</description></item>
    /// <item><term>releaseVelocity</term><description>0 to 1, written at the end.</description></item>
    /// </list>
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class MidiNoteSchema
    {
        public const string Name = "note";

        public static class Fields
        {
            public const string Pitch = "pitch";
            public const string Velocity = "velocity";
            public const string Bend = "bend";
            public const string Pressure = "pressure";
            public const string Slide = "slide";
            public const string Channel = "channel";
            public const string ReleaseVelocity = "releaseVelocity";
        }

        public static readonly ChannelSchema Schema = ChannelSchema.Create(Name,
            ChannelFieldDefinition.Changing(Fields.Pitch),
            ChannelFieldDefinition.Fixed(Fields.Velocity),
            ChannelFieldDefinition.Changing(Fields.Bend),
            ChannelFieldDefinition.Changing(Fields.Pressure),
            ChannelFieldDefinition.Changing(Fields.Slide),
            ChannelFieldDefinition.Fixed(Fields.Channel, ChannelFieldType.Id),
            ChannelFieldDefinition.Final(Fields.ReleaseVelocity));

        private static bool s_registered;

        /// <summary>The problem met at registration, or null.</summary>
        public static string Problem { get; private set; }

        /// <summary>
        /// Registers the schema once. A hub enabled before it was registered (when a scene is
        /// opened as the Editor starts) reported its <c>note</c> rows as unknown; each such hub is
        /// told to build again. Every component of this package calls it when enabled.
        /// </summary>
        public static bool EnsureRegistered()
        {
            if (s_registered) return Problem == null;
            s_registered = true;
            if (!ChannelSchemas.Register(Schema, out string error))
            {
                Problem = error;
                Debug.LogError($"MIDI note schema: {error}");
                return false;
            }
            Problem = null;
            RebuildHubsThatMissedIt();
            return true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterAtStart() => EnsureRegistered();

        private static void RebuildHubsThatMissedIt()
        {
            foreach (ControlChannelHub hub in Object.FindObjectsByType<ControlChannelHub>(FindObjectsInactive.Exclude))
            {
                foreach (ChannelDeclaration row in hub.Declarations)
                {
                    if (row == null || row.schema?.Trim() != Name) continue;
                    if (hub.TryGetChannel(row.name?.Trim(), out _)) continue;
                    hub.MarkChanged();
                    break;
                }
            }
        }
    }
}
