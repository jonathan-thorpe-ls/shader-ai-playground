using System;

namespace Sonosthesia.Channels
{
    /// <summary>
    /// The type of a field (Design §4.1). The section's own: the core knows no other library's
    /// value types. Every value is held as floats.
    /// </summary>
    public enum ChannelFieldType : byte
    {
        Float,
        Vector2,
        Vector3,
        Quaternion,
        Color,
        /// <summary>An identifier, a whole number held exactly in a float (up to 16,777,216).</summary>
        Id
    }

    /// <summary>When a field may be set (Design §4.1).</summary>
    public enum ChannelFieldMode : byte
    {
        /// <summary>In the frame the stream begins. Later writes are ignored and counted.</summary>
        Fixed,
        /// <summary>At any time while the stream lives, and during its tail. The last write of a frame wins.</summary>
        Changing,
        /// <summary>When the stream ends. Reads as the type's default before.</summary>
        Final
    }

    public static class ChannelFieldTypes
    {
        /// <summary>The largest whole number a float holds exactly: the range of an <see cref="ChannelFieldType.Id"/>.</summary>
        public const int MaximumId = 16_777_216;

        public static int Width(this ChannelFieldType type) => type switch
        {
            ChannelFieldType.Float => 1,
            ChannelFieldType.Vector2 => 2,
            ChannelFieldType.Vector3 => 3,
            ChannelFieldType.Quaternion => 4,
            ChannelFieldType.Color => 4,
            ChannelFieldType.Id => 1,
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
        };

        /// <summary>Writes the default value of the type: zero, an identity quaternion.</summary>
        public static void WriteDefault(this ChannelFieldType type, Span<float> destination)
        {
            destination.Clear();
            if (type == ChannelFieldType.Quaternion && destination.Length >= 4)
                destination[3] = 1f;
        }

        /// <summary>The type's name as the text of a hub row spells it.</summary>
        public static string TextName(this ChannelFieldType type) => type switch
        {
            ChannelFieldType.Float => "float",
            ChannelFieldType.Vector2 => "vector2",
            ChannelFieldType.Vector3 => "vector3",
            ChannelFieldType.Quaternion => "quaternion",
            ChannelFieldType.Color => "color",
            ChannelFieldType.Id => "id",
            _ => type.ToString()
        };

        /// <summary>Reads a type name, case ignored (<c>colour</c> is accepted for <c>color</c>).</summary>
        public static bool TryParse(string text, out ChannelFieldType type)
        {
            switch (text?.Trim().ToLowerInvariant())
            {
                case "float": type = ChannelFieldType.Float; return true;
                case "vector2": type = ChannelFieldType.Vector2; return true;
                case "vector3": type = ChannelFieldType.Vector3; return true;
                case "quaternion": type = ChannelFieldType.Quaternion; return true;
                case "color":
                case "colour": type = ChannelFieldType.Color; return true;
                case "id": type = ChannelFieldType.Id; return true;
                default: type = default; return false;
            }
        }

        /// <summary>Reads a mode name, case ignored.</summary>
        public static bool TryParseMode(string text, out ChannelFieldMode mode)
        {
            switch (text?.Trim().ToLowerInvariant())
            {
                case "fixed": mode = ChannelFieldMode.Fixed; return true;
                case "changing": mode = ChannelFieldMode.Changing; return true;
                case "final": mode = ChannelFieldMode.Final; return true;
                default: mode = default; return false;
            }
        }

        public static string TextName(this ChannelFieldMode mode) => mode switch
        {
            ChannelFieldMode.Fixed => "fixed",
            ChannelFieldMode.Changing => "changing",
            ChannelFieldMode.Final => "final",
            _ => mode.ToString()
        };
    }
}
