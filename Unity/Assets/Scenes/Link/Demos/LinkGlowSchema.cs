using Sonosthesia.Channels;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// Phase 3 scene 3: the <c>glow</c> schema, the destination of the scene's loopback route,
    /// registered through the channels core's public call as the MIDI bridge does its
    /// <c>note</c>. A glow is a light on the floor: where, its colour, how bright and how wide.
    /// It shares no field name with <c>collision</c>, so the route copies nothing by default:
    /// every field comes from the mapping.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class LinkGlowSchema
    {
        public const string Name = "glow";

        public static class Fields
        {
            public const string Where = "where";
            public const string Tint = "tint";
            public const string Level = "level";
            public const string Size = "size";
        }

        public static readonly ChannelSchema Schema = ChannelSchema.Create(Name,
            ChannelFieldDefinition.Changing(Fields.Where, ChannelFieldType.Vector3),
            ChannelFieldDefinition.Changing(Fields.Tint, ChannelFieldType.Color),
            ChannelFieldDefinition.Changing(Fields.Level),
            ChannelFieldDefinition.Changing(Fields.Size));

        private static bool s_registered;

        /// <summary>The problem met at registration, or null.</summary>
        public static string Problem { get; private set; }

        /// <summary>
        /// Registers the schema once; a hub enabled before (a scene open as the Editor starts)
        /// is told to build again.
        /// </summary>
        public static bool EnsureRegistered()
        {
            if (s_registered) return Problem == null;
            s_registered = true;
            if (!ChannelSchemas.Register(Schema, out string error))
            {
                Problem = error;
                Debug.LogError($"glow schema: {error}");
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
