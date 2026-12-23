using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Something a geometry host runs while it is registered. What it does there is said by the
    /// interfaces it implements, and it does all of them: <see cref="IPathDeformer"/>,
    /// <see cref="IVertexDeformer"/>, <see cref="IRegionDeformer"/>, <see cref="IPathPoseDriver"/>,
    /// <see cref="IShapeDriver"/>, <see cref="ISimulationStageSource"/>,
    /// <see cref="IChannelEffect"/>. One whose stage the geometry does not have waits there and
    /// does nothing.
    /// </summary>
    public interface IGeometryHostItem
    {
    }

    /// <summary>
    /// A component that generates a geometry and moves it: what deformers, drivers, effects and
    /// stage sources register with, and what they may read of it.
    /// </summary>
    public interface IGeometryHost
    {
        Transform transform { get; }

        bool IsGenerated { get; }

        /// <summary>The generated geometry, or null.</summary>
        GeometryResource Resource { get; }

        /// <summary>The bounds of the geometry at rest, in object space, without a margin for motion.</summary>
        Bounds RestBounds { get; }

        /// <summary>Whether geometry that nothing else moves is simulated.</summary>
        bool SimulationEnabled { get; }

        /// <summary>The simulation of the geometry, or null when something else moves it.</summary>
        NeighbourSimulation Simulation { get; }

        /// <summary>The checked parameters of the simulation.</summary>
        SimulationParameters Parameters { get; }

        /// <summary>The shape pass of the geometry, or null when it has no shapes or its stage takes none.</summary>
        ShapeStage Shapes { get; }

        /// <summary>The components that add stages to the simulation, in the order they attach.</summary>
        IReadOnlyList<ISimulationStageSource> StageSources { get; }

        /// <summary>Runs the item from the next update on. Registering it again does nothing.</summary>
        void Register(IGeometryHostItem item);

        /// <summary>Does nothing for an item that is not registered, or null.</summary>
        void Unregister(IGeometryHostItem item);

        /// <summary>Says again which channel effects cannot run, after one changed its channel.</summary>
        void RefreshChannelProblems();
    }
}
