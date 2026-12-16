using System;
using UnityEngine;

namespace Sonosthesia.Channels
{
    /// <summary>The clock of a hub (Design §6).</summary>
    public enum ChannelClockMode
    {
        /// <summary><c>Time.timeAsDouble</c>; in <c>FixedUpdate</c> and physics callbacks, the fixed time.</summary>
        Game,
        /// <summary>Unscaled time; the fixed unscaled time inside the physics step.</summary>
        Unscaled,
        /// <summary>Set by hand: the hub steps only when <see cref="ControlChannelHub.StepManual"/> is called.</summary>
        Manual
    }

    /// <summary>One row of a hub: a channel (Design §8).</summary>
    [Serializable]
    public class ChannelDeclaration
    {
        [Tooltip("The channel's name in this hub: letters, digits, '_' and '-'.")]
        public string name = "channel";

        [Tooltip("The name of a registered schema: empty, pointer, collision, or one registered in code.")]
        public string schema = ChannelSchemas.EmptyName;

        [Tooltip("Fields added to the schema for this channel: 'level, hue:color, key:float:fixed'. A field is a changing float unless it says otherwise.")]
        public string addedFields = "";

        [Tooltip("The strands allocated at start.")]
        [Min(1)] public int initialStrands = ChannelSettings.DefaultInitialStrands;

        [Tooltip("The most strands the table may grow to (at most 65,536).")]
        [Min(1)] public int maximumStrands = ChannelSettings.DefaultMaximumStrands;

        [Tooltip("At the maximum, with no released strand to take: refuse the begin, or steal a live strand.")]
        public ChannelFullPolicy whenFull = ChannelFullPolicy.Refuse;

        [Tooltip("The float field Steal Lowest ranks streams by.")]
        public string rankingField = "";

        [Tooltip("Seconds a strand stays released after its stream ends.")]
        [Min(0)] public float tail;

        public ChannelDeclaration() { }

        public ChannelDeclaration(string name, string schema = ChannelSchemas.EmptyName, string addedFields = "",
            int initialStrands = ChannelSettings.DefaultInitialStrands,
            int maximumStrands = ChannelSettings.DefaultMaximumStrands,
            ChannelFullPolicy whenFull = ChannelFullPolicy.Refuse, string rankingField = "", float tail = 0f)
        {
            this.name = name;
            this.schema = schema;
            this.addedFields = addedFields ?? "";
            this.initialStrands = initialStrands;
            this.maximumStrands = maximumStrands;
            this.whenFull = whenFull;
            this.rankingField = rankingField ?? "";
            this.tail = tail;
        }

        public ChannelSettings ToSettings() =>
            new(initialStrands, maximumStrands, whenFull, rankingField, tail);

        public ChannelDeclaration Clone() => (ChannelDeclaration)MemberwiseClone();

        /// <summary>True when the two rows would make the same channel.</summary>
        public bool SameAs(ChannelDeclaration other) =>
            other != null &&
            string.Equals(name?.Trim(), other.name?.Trim(), StringComparison.Ordinal) &&
            string.Equals(schema?.Trim(), other.schema?.Trim(), StringComparison.Ordinal) &&
            string.Equals(addedFields ?? "", other.addedFields ?? "", StringComparison.Ordinal) &&
            initialStrands == other.initialStrands &&
            maximumStrands == other.maximumStrands &&
            whenFull == other.whenFull &&
            string.Equals(rankingField ?? "", other.rankingField ?? "", StringComparison.Ordinal) &&
            tail.Equals(other.tail);
    }
}
