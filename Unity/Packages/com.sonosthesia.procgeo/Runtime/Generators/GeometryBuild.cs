namespace Sonosthesia.ProcGeo
{
    /// <summary>What makes a resource ready to draw and to deform: the generator's buffers, then the topology and the attributes derived from them.</summary>
    public static class GeometryBuild
    {
        /// <summary>
        /// Runs a generator into a resource made from its plan, and reads back what the validator
        /// found. Throws when the topology cannot be built; whether validation errors are fatal is
        /// the caller's decision.
        /// </summary>
        public static ValidationResult Run(string name, IGeometryGenerator generator, GeometryResource resource)
        {
            TopologyBuilder topology = new();
            AttributeProcessor attributes = new();
            GeometryValidator validator = new();
            using GeometryCommandScheduler scheduler = new(name);
            scheduler.Record(command =>
            {
                generator.Record(command, resource);
                topology.Record(command, resource);
                attributes.Record(command, resource);
                validator.Record(command, resource);
            });
            scheduler.ExecuteOnce();

            uint[] failure = new uint[1];
            resource.Topology.Scratch.Failure.GetData(failure);
            if (failure[0] != 0)
                throw new GeometryGenerationException("The topology builder reported a generation failure.");
            ValidationResult[] validation = new ValidationResult[1];
            resource.ValidationResult.GetData(validation);
            return validation[0];
        }
    }
}
