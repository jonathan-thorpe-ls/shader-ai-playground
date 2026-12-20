namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// A host that runs a simulation and accepts stage sources (Reactive Geometry Phase 8): the
    /// surface wave and contact components register with it as they do with
    /// <see cref="IPathDeformerHost"/> for deformers.
    /// </summary>
    public interface ISimulationStageHost
    {
        void RegisterStageSource(ISimulationStageSource source);
        void UnregisterStageSource(ISimulationStageSource source);
    }
}
