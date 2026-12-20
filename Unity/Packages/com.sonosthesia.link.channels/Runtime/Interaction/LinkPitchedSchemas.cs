using Sonosthesia.Channels;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Link.Channels
{
    /// <summary>
    /// The pitched contact schemas (<c>Link/Specs/Channels.md</c> §2): <c>pointer</c>,
    /// <c>collision</c> and <c>touch</c> with a fixed <c>pitch</c> last, the note number of the
    /// stream's target. Since Control Channels Phase 7 they are schemas of the channels core,
    /// registered there from the start (<see cref="ChannelSchemas.PitchedPointer"/> and the
    /// others); this class gives the core's schemas under the names Link has used, and registers
    /// nothing. The core's pointer, collision and touch sources write <c>pitch</c> themselves on a
    /// channel of one of these schemas.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class LinkPitchedSchemas
    {
        public const string PitchedPointerName = ChannelSchemas.PitchedPointerName;
        public const string PitchedCollisionName = ChannelSchemas.PitchedCollisionName;
        public const string PitchedTouchName = ChannelSchemas.PitchedTouchName;
        public const string Pitch = ChannelSchemas.PitchedFields.Pitch;

        public static readonly ChannelSchema PitchedPointer = ChannelSchemas.PitchedPointer;
        public static readonly ChannelSchema PitchedCollision = ChannelSchemas.PitchedCollision;
        public static readonly ChannelSchema PitchedTouch = ChannelSchemas.PitchedTouch;

        /// <summary>Always null: the core registers the schemas, and nothing here can fail.</summary>
        public static string Problem => null;

        /// <summary>A schema with the fields of another, in order, and a fixed float <c>pitch</c> last.</summary>
        public static ChannelSchema Pitched(string name, ChannelSchema plain) => ChannelSchemas.Pitched(name, plain);

        /// <summary>The pitched schema of a plain contact schema's name, or null.</summary>
        public static ChannelSchema PitchedOf(string plainName) => ChannelSchemas.PitchedOf(plainName);

        /// <summary>True: the core holds the three schemas from the start. Kept for Link's callers.</summary>
        public static bool EnsureRegistered() => true;
    }
}
