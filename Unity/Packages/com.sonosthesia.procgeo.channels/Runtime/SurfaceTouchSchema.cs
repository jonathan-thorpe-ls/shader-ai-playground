using Sonosthesia.Channels;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Channels
{
    /// <summary>
    /// The <c>surfaceTouch</c> schema (Reactive Geometry Phase 9, D17): a touch of a contact
    /// surface by a simulated sphere or a probe, registered by this package through the public
    /// registration call of the channels core, as the MIDI bridge registers <c>note</c>. Lengths,
    /// points and speeds are in the world. Fields that mean what a field of <c>collision</c> or
    /// <c>touch</c> means take its name. It has no <c>source</c> and no <c>actor</c>: those name
    /// interaction endpoints in the core's schemas. 29 floats.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class SurfaceTouchSchema
    {
        public const string Name = "surfaceTouch";

        public static class Fields
        {
            /// <summary>The sphere set or probe, by its index on the surface (<see cref="ContactSurface.TouchOwner"/>): fixed, an id.</summary>
            public const string Set = "set";
            /// <summary>The slot of the sphere: fixed, an id.</summary>
            public const string Sphere = "sphere";
            /// <summary>Where the strike was, in the world.</summary>
            public const string Point = "point";
            /// <summary>From the surface to the sphere, in the world.</summary>
            public const string Normal = "normal";
            /// <summary>The rest point over the surface's rest bounds, each axis from −1 to 1.</summary>
            public const string Place = "place";
            /// <summary>0 grazing to 1 perpendicular, as in <c>collision</c>.</summary>
            public const string Incidence = "incidence";
            public const string ApproachSpeed = "approachSpeed";
            public const string GrazeSpeed = "grazeSpeed";
            /// <summary>The surface's own speed towards the sphere at the strike.</summary>
            public const string SurfaceSpeed = "surfaceSpeed";
            public const string Mass = "mass";
            /// <summary><c>mass × approachSpeed</c>.</summary>
            public const string Momentum = "momentum";
            /// <summary>As given to the wave: what the surface felt, after its strike gain and its weight there.</summary>
            public const string Impulse = "impulse";
            public const string Radius = "radius";
            /// <summary>0 hard to 1 soft.</summary>
            public const string Softness = "softness";
            /// <summary>0 to 1.</summary>
            public const string Bounciness = "bounciness";
            /// <summary>The glow's colour: the sphere's times the surface's tint.</summary>
            public const string Colour = "colour";
            /// <summary>How far in, now: changing.</summary>
            public const string Depth = "depth";
            /// <summary>The speed along the surface, now: changing, as in <c>touch</c>.</summary>
            public const string SlideSpeed = "slideSpeed";
            /// <summary>The speed it left at: final, as in <c>collision</c>.</summary>
            public const string PartSpeed = "partSpeed";
            /// <summary>A note number, fractions allowed: fixed, last, as in the pitched schemas of the core.</summary>
            public const string Pitch = "pitch";
        }

        public static readonly ChannelSchema Schema = ChannelSchema.Create(Name,
            ChannelFieldDefinition.Fixed(Fields.Set, ChannelFieldType.Id),
            ChannelFieldDefinition.Fixed(Fields.Sphere, ChannelFieldType.Id),
            ChannelFieldDefinition.Fixed(Fields.Point, ChannelFieldType.Vector3),
            ChannelFieldDefinition.Fixed(Fields.Normal, ChannelFieldType.Vector3),
            ChannelFieldDefinition.Fixed(Fields.Place, ChannelFieldType.Vector3),
            ChannelFieldDefinition.Fixed(Fields.Incidence),
            ChannelFieldDefinition.Fixed(Fields.ApproachSpeed),
            ChannelFieldDefinition.Fixed(Fields.GrazeSpeed),
            ChannelFieldDefinition.Fixed(Fields.SurfaceSpeed),
            ChannelFieldDefinition.Fixed(Fields.Mass),
            ChannelFieldDefinition.Fixed(Fields.Momentum),
            ChannelFieldDefinition.Fixed(Fields.Impulse),
            ChannelFieldDefinition.Fixed(Fields.Radius),
            ChannelFieldDefinition.Fixed(Fields.Softness),
            ChannelFieldDefinition.Fixed(Fields.Bounciness),
            ChannelFieldDefinition.Fixed(Fields.Colour, ChannelFieldType.Color),
            ChannelFieldDefinition.Changing(Fields.Depth),
            ChannelFieldDefinition.Changing(Fields.SlideSpeed),
            ChannelFieldDefinition.Final(Fields.PartSpeed),
            ChannelFieldDefinition.Fixed(Fields.Pitch));

        private static bool s_registered;

        /// <summary>The problem met at registration, or null.</summary>
        public static string Problem { get; private set; }

        /// <summary>
        /// Registers the schema once. A hub enabled before it was registered (a scene opened as
        /// the Editor starts) reported its <c>surfaceTouch</c> rows as unknown; each such hub is
        /// told to build again. Every component of this package calls it when enabled.
        /// </summary>
        public static bool EnsureRegistered()
        {
            if (s_registered) return Problem == null;
            s_registered = true;
            if (!ChannelSchemas.Register(Schema, out string error))
            {
                Problem = error;
                Debug.LogError($"Surface touch schema: {error}");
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
                foreach (Sonosthesia.Channels.ChannelDeclaration row in hub.Declarations)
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
