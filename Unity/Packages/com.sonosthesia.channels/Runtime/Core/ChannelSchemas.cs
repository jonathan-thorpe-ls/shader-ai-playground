using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Channels
{
    /// <summary>
    /// The registry of schemas by name (Design §4.1), with the standard schemas of Phase 1
    /// registered from the start: <c>empty</c> (no field; a hub row adds what it needs),
    /// <c>pointer</c> and <c>collision</c>. Schemas are immutable, so the registry keeps them
    /// across Play sessions on purpose.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ChannelSchemas
    {
        public const string EmptyName = "empty";
        public const string PointerName = "pointer";
        public const string CollisionName = "collision";

        /// <summary>Field names of the <c>pointer</c> schema.</summary>
        public static class PointerFields
        {
            public const string Source = "source";
            public const string Pointer = "pointer";
            public const string StartPosition = "startPosition";
            public const string StartWorld = "startWorld";
            public const string Position = "position";
            public const string World = "world";
            public const string Speed = "speed";
            public const string Pressure = "pressure";
        }

        /// <summary>Field names of the <c>collision</c> schema.</summary>
        public static class CollisionFields
        {
            public const string Source = "source";
            public const string Actor = "actor";
            public const string Point = "point";
            public const string Normal = "normal";
            public const string Impulse = "impulse";
            public const string Speed = "speed";
            public const string RelativeVelocity = "relativeVelocity";
            public const string Force = "force";
        }

        /// <summary>No field. A hub row adds the fields it needs (<c>pitch:fixed, level</c>).</summary>
        public static readonly ChannelSchema Empty = ChannelSchema.Create(EmptyName);

        /// <summary>A pointer on a pad (Design §4.1, plan §5.7).</summary>
        public static readonly ChannelSchema Pointer = ChannelSchema.Create(PointerName,
            ChannelFieldDefinition.Fixed(PointerFields.Source, ChannelFieldType.Id),
            ChannelFieldDefinition.Fixed(PointerFields.Pointer, ChannelFieldType.Id),
            ChannelFieldDefinition.Fixed(PointerFields.StartPosition, ChannelFieldType.Vector2),
            ChannelFieldDefinition.Fixed(PointerFields.StartWorld, ChannelFieldType.Vector3),
            ChannelFieldDefinition.Changing(PointerFields.Position, ChannelFieldType.Vector2),
            ChannelFieldDefinition.Changing(PointerFields.World, ChannelFieldType.Vector3),
            ChannelFieldDefinition.Changing(PointerFields.Speed),
            ChannelFieldDefinition.Changing(PointerFields.Pressure));

        /// <summary>A collision of two bodies (Design §4.1, plan §5.8).</summary>
        public static readonly ChannelSchema Collision = ChannelSchema.Create(CollisionName,
            ChannelFieldDefinition.Fixed(CollisionFields.Source, ChannelFieldType.Id),
            ChannelFieldDefinition.Fixed(CollisionFields.Actor, ChannelFieldType.Id),
            ChannelFieldDefinition.Fixed(CollisionFields.Point, ChannelFieldType.Vector3),
            ChannelFieldDefinition.Fixed(CollisionFields.Normal, ChannelFieldType.Vector3),
            ChannelFieldDefinition.Fixed(CollisionFields.Impulse),
            ChannelFieldDefinition.Fixed(CollisionFields.Speed),
            ChannelFieldDefinition.Changing(CollisionFields.RelativeVelocity, ChannelFieldType.Vector3),
            ChannelFieldDefinition.Changing(CollisionFields.Force));

        private static readonly Dictionary<string, ChannelSchema> Registered = new(StringComparer.Ordinal)
        {
            { EmptyName, Empty },
            { PointerName, Pointer },
            { CollisionName, Collision },
        };

        /// <summary>
        /// Registers a schema under its name. Registering the same schema again is accepted; a
        /// different schema under a name already taken is refused, with the reason.
        /// </summary>
        public static bool Register(ChannelSchema schema, out string error)
        {
            if (schema == null)
            {
                error = "No schema.";
                return false;
            }
            if (Registered.TryGetValue(schema.Name, out ChannelSchema existing) && !ReferenceEquals(existing, schema))
            {
                error = $"A different schema is already registered as '{schema.Name}'.";
                return false;
            }
            Registered[schema.Name] = schema;
            error = null;
            return true;
        }

        public static bool TryGet(string name, out ChannelSchema schema)
        {
            if (name != null && Registered.TryGetValue(name.Trim(), out schema))
                return true;
            schema = null;
            return false;
        }

        /// <summary>The registered names, sorted, for problem messages.</summary>
        public static string[] Names()
        {
            string[] names = new string[Registered.Count];
            Registered.Keys.CopyTo(names, 0);
            Array.Sort(names, StringComparer.Ordinal);
            return names;
        }
    }
}
