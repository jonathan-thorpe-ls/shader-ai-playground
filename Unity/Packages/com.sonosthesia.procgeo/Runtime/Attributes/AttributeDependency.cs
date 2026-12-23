namespace Sonosthesia.ProcGeo
{
    /// <summary>An attribute a stage needs: its id, domain and format.</summary>
    public readonly struct AttributeDependency
    {
        public AttributeDependency(
            AttributeId id,
            AttributeDomain domain,
            AttributeFormat format)
        {
            Id = id;
            Domain = domain;
            Format = format;
        }

        public AttributeId Id { get; }
        public AttributeDomain Domain { get; }
        public AttributeFormat Format { get; }
    }
}
