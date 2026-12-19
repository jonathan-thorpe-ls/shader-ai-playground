using System.Collections.Generic;
using Sonosthesia.Channels;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Link.Channels
{
    /// <summary>
    /// The pitched contact schemas of Link (<c>Link/Specs/Channels.md</c> §2): <c>pointer</c>,
    /// <c>collision</c> and <c>touch</c> with a fixed <c>pitch</c> last, the note number of the
    /// stream's target. Registered through the channels core's public call, once, as the MIDI
    /// bridge registers <c>note</c>; a hub enabled before is told to build again.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class LinkPitchedSchemas
    {
        public const string PitchedPointerName = "pitchedPointer";
        public const string PitchedCollisionName = "pitchedCollision";
        public const string PitchedTouchName = "pitchedTouch";
        public const string Pitch = "pitch";

        public static readonly ChannelSchema PitchedPointer = Pitched(PitchedPointerName, ChannelSchemas.Pointer);
        public static readonly ChannelSchema PitchedCollision = Pitched(PitchedCollisionName, ChannelSchemas.Collision);
        public static readonly ChannelSchema PitchedTouch = Pitched(PitchedTouchName, ChannelSchemas.Touch);

        /// <summary>The problem met at registration, or null.</summary>
        public static string Problem { get; private set; }

        private static bool s_registered;

        /// <summary>A schema with the fields of another, in order, and a fixed float <c>pitch</c> last.</summary>
        public static ChannelSchema Pitched(string name, ChannelSchema plain)
        {
            List<ChannelFieldDefinition> fields = new();
            foreach (ChannelField f in plain.Fields)
                fields.Add(new ChannelFieldDefinition(f.Name, f.Type, f.Mode));
            fields.Add(ChannelFieldDefinition.Fixed(Pitch));
            return ChannelSchema.Create(name, fields.ToArray());
        }

        /// <summary>The pitched schema of a plain contact schema's name, or null.</summary>
        public static ChannelSchema PitchedOf(string plainName) => plainName switch
        {
            ChannelSchemas.PointerName => PitchedPointer,
            ChannelSchemas.CollisionName => PitchedCollision,
            ChannelSchemas.TouchName => PitchedTouch,
            _ => null,
        };

        public static bool EnsureRegistered()
        {
            if (s_registered) return Problem == null;
            s_registered = true;
            Problem = null;
            foreach (ChannelSchema s in new[] { PitchedPointer, PitchedCollision, PitchedTouch })
            {
                if (!ChannelSchemas.Register(s, out string error))
                {
                    Problem = error;
                    Debug.LogError($"{s.Name} schema: {error}");
                }
            }
            if (Problem != null) return false;
            foreach (ControlChannelHub hub in Object.FindObjectsByType<ControlChannelHub>(FindObjectsInactive.Exclude))
            {
                foreach (ChannelDeclaration row in hub.Declarations)
                {
                    string schema = row?.schema?.Trim();
                    if (schema != PitchedPointerName && schema != PitchedCollisionName && schema != PitchedTouchName) continue;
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
