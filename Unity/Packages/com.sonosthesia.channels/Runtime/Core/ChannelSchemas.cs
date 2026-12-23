using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Channels
{
    /// <summary>
    /// The registry of schemas by name (Design §4.1), with the standard schemas of Phase 1
    /// registered from the start: <c>empty</c> (no field; a hub row adds what it needs),
    /// <c>pointer</c> and <c>collision</c>, since Phase 3 <c>touch</c>, and since Phase 7 the pitched contact
    /// schemas <c>pitchedPointer</c>, <c>pitchedCollision</c> and <c>pitchedTouch</c>. Schemas are immutable, so
    /// the registry keeps them across Play sessions on purpose.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ChannelSchemas
    {
        public const string EmptyName = "empty";
        public const string PointerName = "pointer";
        public const string CollisionName = "collision";
        public const string TouchName = "touch";
        public const string PitchedPointerName = "pitchedPointer";
        public const string PitchedCollisionName = "pitchedCollision";
        public const string PitchedTouchName = "pitchedTouch";

        /// <summary>The field the pitched contact schemas add, last, to the fields of their plain schema (Phase 7).</summary>
        public static class PitchedFields
        {
            /// <summary>The note number of the stream's target, fractions allowed (60 is middle C): fixed, a float.</summary>
            public const string Pitch = "pitch";
        }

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

            // Phase 6 (contact detail).
            public const string Incidence = "incidence";
            public const string ApproachSpeed = "approachSpeed";
            public const string GrazeSpeed = "grazeSpeed";
            public const string Tangent = "tangent";
            public const string Mass = "mass";
            public const string Momentum = "momentum";
            public const string SourceSharpness = "sourceSharpness";
            public const string SourceHardness = "sourceHardness";
            public const string ActorSharpness = "actorSharpness";
            public const string ActorHardness = "actorHardness";
            public const string Contacts = "contacts";
            public const string SlideSpeed = "slideSpeed";
            public const string Slide = "slide";
            public const string TwistRate = "twistRate";
            public const string Twist = "twist";
            public const string PartSpeed = "partSpeed";
        }

        /// <summary>Field names of the <c>touch</c> schema.</summary>
        public static class TouchFields
        {
            public const string Source = "source";
            public const string Actor = "actor";
            public const string StartPosition = "startPosition";
            public const string Position = "position";
            public const string Velocity = "velocity";
            public const string Speed = "speed";
            public const string Distance = "distance";
            public const string Twist = "twist";
            public const string Pinch = "pinch";
            public const string Curl = "curl";
            public const string Grip = "grip";

            // Phase 6 (contact detail).
            public const string Incidence = "incidence";
            public const string ApproachSpeed = "approachSpeed";
            public const string GrazeSpeed = "grazeSpeed";
            public const string Mass = "mass";
            public const string Momentum = "momentum";
            public const string SourceSharpness = "sourceSharpness";
            public const string SourceHardness = "sourceHardness";
            public const string ActorSharpness = "actorSharpness";
            public const string ActorHardness = "actorHardness";
            public const string Depth = "depth";
            public const string Normal = "normal";
            public const string SlideSpeed = "slideSpeed";
            public const string Slide = "slide";
            public const string Rotation = "rotation";
            public const string TwistRate = "twistRate";
            public const string PartSpeed = "partSpeed";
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

        /// <summary>
        /// A collision of two bodies (Design §4.1, Phase 1 §5.8). Since Phase 6 (§5.2) it also says how
        /// the contact came in (fixed: <c>incidence</c> 0 grazing to 1 perpendicular, the speeds along
        /// and across the normal, the <c>tangent</c>, the pair's effective <c>mass</c> and its
        /// <c>momentum</c>, both bodies' authored sharpness and hardness), how it goes on (changing:
        /// the number of <c>contacts</c>, <c>slideSpeed</c> and <c>slide</c> across the normal,
        /// <c>twistRate</c> and <c>twist</c> about it) and how the bodies part (final:
        /// <c>partSpeed</c>). Metres, kilograms, seconds and degrees, in the world. The fields of
        /// Phase 1 come first and keep their places.
        /// </summary>
        public static readonly ChannelSchema Collision = ChannelSchema.Create(CollisionName,
            ChannelFieldDefinition.Fixed(CollisionFields.Source, ChannelFieldType.Id),
            ChannelFieldDefinition.Fixed(CollisionFields.Actor, ChannelFieldType.Id),
            ChannelFieldDefinition.Fixed(CollisionFields.Point, ChannelFieldType.Vector3),
            ChannelFieldDefinition.Fixed(CollisionFields.Normal, ChannelFieldType.Vector3),
            ChannelFieldDefinition.Fixed(CollisionFields.Impulse),
            ChannelFieldDefinition.Fixed(CollisionFields.Speed),
            ChannelFieldDefinition.Changing(CollisionFields.RelativeVelocity, ChannelFieldType.Vector3),
            ChannelFieldDefinition.Changing(CollisionFields.Force),
            ChannelFieldDefinition.Fixed(CollisionFields.Incidence),
            ChannelFieldDefinition.Fixed(CollisionFields.ApproachSpeed),
            ChannelFieldDefinition.Fixed(CollisionFields.GrazeSpeed),
            ChannelFieldDefinition.Fixed(CollisionFields.Tangent, ChannelFieldType.Vector3),
            ChannelFieldDefinition.Fixed(CollisionFields.Mass),
            ChannelFieldDefinition.Fixed(CollisionFields.Momentum),
            ChannelFieldDefinition.Fixed(CollisionFields.SourceSharpness),
            ChannelFieldDefinition.Fixed(CollisionFields.SourceHardness),
            ChannelFieldDefinition.Fixed(CollisionFields.ActorSharpness),
            ChannelFieldDefinition.Fixed(CollisionFields.ActorHardness),
            ChannelFieldDefinition.Changing(CollisionFields.Contacts),
            ChannelFieldDefinition.Changing(CollisionFields.SlideSpeed),
            ChannelFieldDefinition.Changing(CollisionFields.Slide),
            ChannelFieldDefinition.Changing(CollisionFields.TwistRate),
            ChannelFieldDefinition.Changing(CollisionFields.Twist),
            ChannelFieldDefinition.Final(CollisionFields.PartSpeed));

        /// <summary>
        /// An actor in a touch volume (Design §4.1, Phase 3 §5.2, D4): endpoint identifiers, then the
        /// raw values in the volume's frame (metres, metres per second, degrees). One schema for
        /// physics actors and hands: <c>pinch</c>, <c>curl</c> and <c>grip</c> read 0 for an actor that
        /// is not a hand. Since Phase 6 (§5.3) it also says how the actor came in, as a collision does
        /// (fixed: <c>incidence</c>, the speeds along and across the overlap's normal, the actor's
        /// <c>mass</c> and <c>momentum</c>, both profiles), how it stays (changing: <c>depth</c>,
        /// <c>normal</c>, <c>slideSpeed</c>, <c>slide</c>, <c>rotation</c> since the begin and
        /// <c>twistRate</c>) and how it leaves (final: <c>partSpeed</c>). The fields of Phase 3 come
        /// first and keep their places.
        /// </summary>
        public static readonly ChannelSchema Touch = ChannelSchema.Create(TouchName,
            ChannelFieldDefinition.Fixed(TouchFields.Source, ChannelFieldType.Id),
            ChannelFieldDefinition.Fixed(TouchFields.Actor, ChannelFieldType.Id),
            ChannelFieldDefinition.Fixed(TouchFields.StartPosition, ChannelFieldType.Vector3),
            ChannelFieldDefinition.Changing(TouchFields.Position, ChannelFieldType.Vector3),
            ChannelFieldDefinition.Changing(TouchFields.Velocity, ChannelFieldType.Vector3),
            ChannelFieldDefinition.Changing(TouchFields.Speed),
            ChannelFieldDefinition.Changing(TouchFields.Distance),
            ChannelFieldDefinition.Changing(TouchFields.Twist),
            ChannelFieldDefinition.Changing(TouchFields.Pinch),
            ChannelFieldDefinition.Changing(TouchFields.Curl),
            ChannelFieldDefinition.Changing(TouchFields.Grip),
            ChannelFieldDefinition.Fixed(TouchFields.Incidence),
            ChannelFieldDefinition.Fixed(TouchFields.ApproachSpeed),
            ChannelFieldDefinition.Fixed(TouchFields.GrazeSpeed),
            ChannelFieldDefinition.Fixed(TouchFields.Mass),
            ChannelFieldDefinition.Fixed(TouchFields.Momentum),
            ChannelFieldDefinition.Fixed(TouchFields.SourceSharpness),
            ChannelFieldDefinition.Fixed(TouchFields.SourceHardness),
            ChannelFieldDefinition.Fixed(TouchFields.ActorSharpness),
            ChannelFieldDefinition.Fixed(TouchFields.ActorHardness),
            ChannelFieldDefinition.Changing(TouchFields.Depth),
            ChannelFieldDefinition.Changing(TouchFields.Normal, ChannelFieldType.Vector3),
            ChannelFieldDefinition.Changing(TouchFields.SlideSpeed),
            ChannelFieldDefinition.Changing(TouchFields.Slide),
            ChannelFieldDefinition.Changing(TouchFields.Rotation, ChannelFieldType.Quaternion),
            ChannelFieldDefinition.Changing(TouchFields.TwistRate),
            ChannelFieldDefinition.Final(TouchFields.PartSpeed));

        /// <summary>
        /// <c>pointer</c> with a fixed float <c>pitch</c> last (Phase 7, <c>Link/Specs/Channels.md</c> §2): the
        /// note number of the pad. Built from <see cref="Pointer"/>, so a field added to it is here too.
        /// </summary>
        public static readonly ChannelSchema PitchedPointer = Pitched(PitchedPointerName, Pointer);

        /// <summary><c>collision</c> with a fixed float <c>pitch</c> last: the note number of the body that carries the source.</summary>
        public static readonly ChannelSchema PitchedCollision = Pitched(PitchedCollisionName, Collision);

        /// <summary><c>touch</c> with a fixed float <c>pitch</c> last: the note number of the touch volume.</summary>
        public static readonly ChannelSchema PitchedTouch = Pitched(PitchedTouchName, Touch);

        private static readonly Dictionary<string, ChannelSchema> Registered = new(StringComparer.Ordinal)
        {
            { EmptyName, Empty },
            { PointerName, Pointer },
            { CollisionName, Collision },
            { TouchName, Touch },
            { PitchedPointerName, PitchedPointer },
            { PitchedCollisionName, PitchedCollision },
            { PitchedTouchName, PitchedTouch },
        };

        /// <summary>
        /// A schema with every field of <paramref name="plain"/>, in its order, and a fixed float
        /// <c>pitch</c> last (Phase 7, D5). Throws when the plain schema already has a <c>pitch</c>.
        /// </summary>
        public static ChannelSchema Pitched(string name, ChannelSchema plain)
        {
            if (plain == null) throw new ArgumentNullException(nameof(plain));
            ChannelFieldDefinition[] fields = new ChannelFieldDefinition[plain.FieldCount + 1];
            for (int i = 0; i < plain.FieldCount; i++)
            {
                ChannelField field = plain[i];
                fields[i] = new ChannelFieldDefinition(field.Name, field.Type, field.Mode);
            }
            fields[plain.FieldCount] = ChannelFieldDefinition.Fixed(PitchedFields.Pitch);
            return ChannelSchema.Create(name, fields);
        }

        /// <summary>The pitched schema of a plain contact schema's name (<c>pointer</c>, <c>collision</c>, <c>touch</c>), or null.</summary>
        public static ChannelSchema PitchedOf(string plainName) => plainName switch
        {
            PointerName => PitchedPointer,
            CollisionName => PitchedCollision,
            TouchName => PitchedTouch,
            _ => null,
        };

        /// <summary>
        /// Raised when a schema is registered. <see cref="ControlChannelHub"/> compares it, so a hub
        /// that met a name before its schema was registered (a scene opened as the Editor starts)
        /// builds that channel once the schema is there.
        /// </summary>
        public static int Version { get; private set; }

        /// <summary>
        /// Registers a schema under its name. Registering the same schema again is accepted; a
        /// different schema under a name already taken is refused, with the reason. Hubs hear of it
        /// through <see cref="Version"/>: a package that brings a schema only calls this.
        /// </summary>
        public static bool Register(ChannelSchema schema, out string error)
        {
            if (schema == null)
            {
                error = "No schema.";
                return false;
            }
            error = null;
            if (Registered.TryGetValue(schema.Name, out ChannelSchema existing))
            {
                if (ReferenceEquals(existing, schema)) return true;
                error = $"A different schema is already registered as '{schema.Name}'.";
                return false;
            }
            Registered.Add(schema.Name, schema);
            Version++;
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
