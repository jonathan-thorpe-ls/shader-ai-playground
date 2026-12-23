using System.Collections.Generic;
using Sonosthesia.Channels;

namespace Sonosthesia.Link.Graph
{
    /// <summary>A channel's schema as a graph sees it, with the ranges of <see cref="LinkSchemaRanges"/>.</summary>
    public static class LinkGraphChannelSchemas
    {
        public static LinkGraphSchema Of(ChannelSchema schema, bool ranges = true)
        {
            List<(string, LinkGraphType, LinkGraphMode)> fields = new();
            foreach (ChannelField f in schema.Fields)
                // The two enumerations are numbered as the protocol numbers them (Protocol §16.1).
                fields.Add((f.Name, (LinkGraphType)(byte)f.Type, (LinkGraphMode)(byte)f.Mode));
            LinkGraphSchema plain = new(schema.Name, fields);
            return ranges ? LinkSchemaRanges.Apply(plain) : plain;
        }
    }
}
