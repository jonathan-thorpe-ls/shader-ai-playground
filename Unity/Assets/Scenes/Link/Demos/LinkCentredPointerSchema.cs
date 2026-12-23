using Sonosthesia.Channels;
using Sonosthesia.Link.Graph;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// <c>centredPointer</c>: the fields of <c>pointer</c>, declared with other ranges (Link Phase 4,
    /// scene <c>3 Curves And Ranges</c>): positions from -1 to 1 around the pad's middle, speeds to 8.
    /// A graph whose remaps take the range the schema declares gives the same picture from a pad of
    /// either schema. Registered with Control Channels and with Link's table of ranges.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class LinkCentredPointerSchema
    {
        public const string Name = "centredPointer";

        public static readonly ChannelSchema Schema = ChannelSchema.Create(Name,
            ChannelFieldDefinition.Fixed(ChannelSchemas.PointerFields.Source, ChannelFieldType.Id),
            ChannelFieldDefinition.Fixed(ChannelSchemas.PointerFields.Pointer, ChannelFieldType.Id),
            ChannelFieldDefinition.Fixed(ChannelSchemas.PointerFields.StartPosition, ChannelFieldType.Vector2),
            ChannelFieldDefinition.Fixed(ChannelSchemas.PointerFields.StartWorld, ChannelFieldType.Vector3),
            ChannelFieldDefinition.Changing(ChannelSchemas.PointerFields.Position, ChannelFieldType.Vector2),
            ChannelFieldDefinition.Changing(ChannelSchemas.PointerFields.World, ChannelFieldType.Vector3),
            ChannelFieldDefinition.Changing(ChannelSchemas.PointerFields.Speed),
            ChannelFieldDefinition.Changing(ChannelSchemas.PointerFields.Pressure));

        /// <summary>The ranges it declares: <c>pointer</c>'s are 0 to 1 for positions and 0 to 4 for the speed.</summary>
        public const float PositionLeast = -1f, PositionMost = 1f, SpeedMost = 8f;

        private static bool s_registered;

        public static string Problem { get; private set; }

        public static bool EnsureRegistered()
        {
            if (s_registered) return Problem == null;
            s_registered = true;
            LinkSchemaRanges.Register(Name, ChannelSchemas.PointerFields.StartPosition, PositionLeast, PositionMost);
            LinkSchemaRanges.Register(Name, ChannelSchemas.PointerFields.Position, PositionLeast, PositionMost);
            LinkSchemaRanges.Register(Name, ChannelSchemas.PointerFields.Speed, 0f, SpeedMost);
            LinkSchemaRanges.Register(Name, ChannelSchemas.PointerFields.Pressure, 0f, 1f);
            if (!ChannelSchemas.Register(Schema, out string error))
            {
                Problem = error;
                Debug.LogError($"centredPointer schema: {error}");
                return false;
            }
            Problem = null;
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
            return true;
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterAtStart() => EnsureRegistered();
    }
}
