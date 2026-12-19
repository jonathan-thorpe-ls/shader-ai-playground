using Sonosthesia.Channels;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Instrument
{
    /// <summary>
    /// One value of a gesture, as the mapping writes it and a response reads it (Design §5):
    /// the ten fields of the <c>gesture</c> schema, with <c>position</c> as its two components.
    /// </summary>
    public enum GestureField
    {
        Pitch,
        Energy,
        Hardness,
        Brightness,
        Pressure,
        Motion,
        Twist,
        Damping,
        PositionX,
        PositionY,
        Lift,
    }

    /// <summary>
    /// The <c>gesture</c> schema (Design §5), registered by this package through the public
    /// registration call of the channels core. A gesture is a stream: it begins when two things
    /// meet and ends when they part. It speaks of the meeting, never of a synthesizer.
    /// <list type="table">
    /// <item><term>pitch</term><description>Fixed. A note number, fractions allowed: the pitch of the object hit.</description></item>
    /// <item><term>energy, hardness, brightness</term><description>Fixed, 0..1, neutral 0.5: how much went in, how abrupt the onset, how much edge it has.</description></item>
    /// <item><term>pressure, motion, damping</term><description>Changing, 0..1, neutral 0: how hard the bodies are held, how fast one slides on the other, how much the striker mutes the note.</description></item>
    /// <item><term>twist</term><description>Changing, −1..1, neutral 0: the relative turn about the normal.</description></item>
    /// <item><term>position</term><description>Changing, two values −1..1, neutral 0: where on the object, from its centre.</description></item>
    /// <item><term>lift</term><description>Final, 0..1, neutral 0: how fast the bodies part.</description></item>
    /// </list>
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class GestureSchema
    {
        public const string Name = "gesture";

        /// <summary>The number of <see cref="GestureField"/> values.</summary>
        public const int FieldCount = 11;

        public static class Fields
        {
            public const string Pitch = "pitch";
            public const string Energy = "energy";
            public const string Hardness = "hardness";
            public const string Brightness = "brightness";
            public const string Pressure = "pressure";
            public const string Motion = "motion";
            public const string Twist = "twist";
            public const string Damping = "damping";
            public const string Position = "position";
            public const string Lift = "lift";
        }

        /// <summary>The pitch of a gesture whose object carries none and whose map has no default.</summary>
        public const float DefaultPitch = 60f;

        public static readonly ChannelSchema Schema = ChannelSchema.Create(Name,
            ChannelFieldDefinition.Fixed(Fields.Pitch),
            ChannelFieldDefinition.Fixed(Fields.Energy),
            ChannelFieldDefinition.Fixed(Fields.Hardness),
            ChannelFieldDefinition.Fixed(Fields.Brightness),
            ChannelFieldDefinition.Changing(Fields.Pressure),
            ChannelFieldDefinition.Changing(Fields.Motion),
            ChannelFieldDefinition.Changing(Fields.Twist),
            ChannelFieldDefinition.Changing(Fields.Damping),
            ChannelFieldDefinition.Changing(Fields.Position, ChannelFieldType.Vector2),
            ChannelFieldDefinition.Final(Fields.Lift));

        /// <summary>The schema field a gesture field is written to, and the component (−1 for a float field).</summary>
        public static string FieldName(GestureField field, out int component)
        {
            component = field == GestureField.PositionX ? 0 : field == GestureField.PositionY ? 1 : -1;
            return field switch
            {
                GestureField.Pitch => Fields.Pitch,
                GestureField.Energy => Fields.Energy,
                GestureField.Hardness => Fields.Hardness,
                GestureField.Brightness => Fields.Brightness,
                GestureField.Pressure => Fields.Pressure,
                GestureField.Motion => Fields.Motion,
                GestureField.Twist => Fields.Twist,
                GestureField.Damping => Fields.Damping,
                GestureField.PositionX or GestureField.PositionY => Fields.Position,
                _ => Fields.Lift,
            };
        }

        /// <summary>When the field is known: fixed at the begin, changing while it lasts, final at the end.</summary>
        public static ChannelFieldMode ModeOf(GestureField field) => field switch
        {
            GestureField.Pitch or GestureField.Energy or GestureField.Hardness or GestureField.Brightness => ChannelFieldMode.Fixed,
            GestureField.Lift => ChannelFieldMode.Final,
            _ => ChannelFieldMode.Changing,
        };

        /// <summary>The range a field is clamped to. Pitch is a note number, 0..127.</summary>
        public static void RangeOf(GestureField field, out float min, out float max)
        {
            switch (field)
            {
                case GestureField.Pitch: min = 0f; max = 127f; break;
                case GestureField.Twist:
                case GestureField.PositionX:
                case GestureField.PositionY: min = -1f; max = 1f; break;
                default: min = 0f; max = 1f; break;
            }
        }

        /// <summary>
        /// The value at which a patch sounds as it does from a keyboard at a medium velocity (D4):
        /// 0.5 for energy, hardness and brightness, 0 for the others, <see cref="DefaultPitch"/> for the pitch.
        /// </summary>
        public static float NeutralOf(GestureField field) => field switch
        {
            GestureField.Pitch => DefaultPitch,
            GestureField.Energy or GestureField.Hardness or GestureField.Brightness => 0.5f,
            _ => 0f,
        };

        /// <summary>A field's value brought to 0..1 over its range (pitch over 0..127).</summary>
        public static float Normalised(GestureField field, float value)
        {
            RangeOf(field, out float min, out float max);
            return Mathf.Clamp01((value - min) / (max - min));
        }

        /// <summary>The handle of each gesture field in a schema that has the <c>gesture</c> fields, for reading.</summary>
        public static void Resolve(ChannelSchema schema, ChannelFieldHandle[] handles, int[] components)
        {
            for (int f = 0; f < FieldCount; f++)
            {
                string name = FieldName((GestureField)f, out int component);
                handles[f] = schema != null && schema.TryGetHandle(name, out ChannelFieldHandle handle) ? handle : default;
                components[f] = component;
            }
        }

        /// <summary>A gesture field's value from a stream; its neutral value when the stream has no such field.</summary>
        public static float Read(in StreamView view, ChannelFieldHandle handle, int component, GestureField field)
        {
            if (!handle.IsValid) return NeutralOf(field);
            if (component < 0) return view.GetFloat(handle);
            System.ReadOnlySpan<float> values = view.Field(handle);
            return component < values.Length ? values[component] : NeutralOf(field);
        }

        private static bool s_registered;

        /// <summary>The problem met at registration, or null.</summary>
        public static string Problem { get; private set; }

        /// <summary>
        /// Registers the schema once. A hub enabled before it was registered (a scene opened as the
        /// Editor starts) reported its <c>gesture</c> rows as unknown; each such hub is told to build
        /// again. Every component of this package calls it when enabled.
        /// </summary>
        public static bool EnsureRegistered()
        {
            if (s_registered) return Problem == null;
            s_registered = true;
            if (!ChannelSchemas.Register(Schema, out string error))
            {
                Problem = error;
                Debug.LogError($"Gesture schema: {error}");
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
