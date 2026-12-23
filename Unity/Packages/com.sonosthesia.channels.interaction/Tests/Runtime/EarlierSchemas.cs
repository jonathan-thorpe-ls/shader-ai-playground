using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Channels.Interaction.Tests
{
    /// <summary>
    /// The <c>collision</c> schema as Phase 1 made it and the <c>touch</c> schema as Phase 3 made
    /// it, registered under names of their own, for the tests and measurements of Phase 6 that
    /// compare with them. One instance each, since the registry keeps a schema for the session.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class EarlierSchemas
    {
        public static readonly ChannelSchema Collision = ChannelSchema.Create("collision-phase1",
            ChannelFieldDefinition.Fixed("source", ChannelFieldType.Id),
            ChannelFieldDefinition.Fixed("actor", ChannelFieldType.Id),
            ChannelFieldDefinition.Fixed("point", ChannelFieldType.Vector3),
            ChannelFieldDefinition.Fixed("normal", ChannelFieldType.Vector3),
            ChannelFieldDefinition.Fixed("impulse"),
            ChannelFieldDefinition.Fixed("speed"),
            ChannelFieldDefinition.Changing("relativeVelocity", ChannelFieldType.Vector3),
            ChannelFieldDefinition.Changing("force"));

        public static readonly ChannelSchema Touch = ChannelSchema.Create("touch-phase3",
            ChannelFieldDefinition.Fixed("source", ChannelFieldType.Id),
            ChannelFieldDefinition.Fixed("actor", ChannelFieldType.Id),
            ChannelFieldDefinition.Fixed("startPosition", ChannelFieldType.Vector3),
            ChannelFieldDefinition.Changing("position", ChannelFieldType.Vector3),
            ChannelFieldDefinition.Changing("velocity", ChannelFieldType.Vector3),
            ChannelFieldDefinition.Changing("speed"),
            ChannelFieldDefinition.Changing("distance"),
            ChannelFieldDefinition.Changing("twist"),
            ChannelFieldDefinition.Changing("pinch"),
            ChannelFieldDefinition.Changing("curl"),
            ChannelFieldDefinition.Changing("grip"));

        /// <summary>Registers both; true when the registry holds them.</summary>
        public static bool Register(out string error) =>
            ChannelSchemas.Register(Collision, out error) && ChannelSchemas.Register(Touch, out error);
    }
}
