using System;
using System.Collections.Generic;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// The items registered with a host, a list for each thing an item can do, in the order they
    /// were registered; the stage sources in the order they attach. They stay when the geometry
    /// is generated again.
    /// </summary>
    public sealed class GeometryHostItems
    {
        private readonly List<IPathDeformer> _pathDeformers = new();
        private readonly List<IVertexDeformer> _vertexDeformers = new();
        private readonly List<IRegionDeformer> _regionDeformers = new();
        private readonly List<IPathPoseDriver> _poseDrivers = new();
        private readonly List<IShapeDriver> _shapeDrivers = new();
        private readonly List<IChannelEffect> _channelEffects = new();
        private readonly List<ISimulationStageSource> _stageSources = new();

        // Lists and not interfaces: the stages go through them at every update.
        public List<IPathDeformer> PathDeformers => _pathDeformers;
        public List<IVertexDeformer> VertexDeformers => _vertexDeformers;
        public List<IRegionDeformer> RegionDeformers => _regionDeformers;
        public List<IPathPoseDriver> PoseDrivers => _poseDrivers;
        public List<IShapeDriver> ShapeDrivers => _shapeDrivers;
        public List<IChannelEffect> ChannelEffects => _channelEffects;
        public List<ISimulationStageSource> StageSources => _stageSources;

        /// <summary>Adds the item to the list of each thing it does.</summary>
        /// <param name="stageIndex">Where it was put among the stage sources, or -1.</param>
        /// <param name="channel">Whether it was added as a channel effect.</param>
        public void Add(IGeometryHostItem item, out int stageIndex, out bool channel)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
            Add(_pathDeformers, item);
            Add(_vertexDeformers, item);
            Add(_regionDeformers, item);
            Add(_poseDrivers, item);
            Add(_shapeDrivers, item);
            channel = Add(_channelEffects, item);
            stageIndex = -1;
            if (item is not ISimulationStageSource source || _stageSources.Contains(source)) return;
            // Sorted by attach order, stable: a source that needs another's stages comes after it.
            stageIndex = _stageSources.Count;
            while (stageIndex > 0 && _stageSources[stageIndex - 1].AttachOrder > source.AttachOrder)
                stageIndex--;
            _stageSources.Insert(stageIndex, source);
        }

        /// <summary>Takes the item from every list it is in.</summary>
        /// <param name="stageIndex">Where it was among the stage sources, or -1.</param>
        /// <param name="channel">Whether it was a channel effect.</param>
        public void Remove(IGeometryHostItem item, out int stageIndex, out bool channel)
        {
            Remove(_pathDeformers, item);
            Remove(_vertexDeformers, item);
            Remove(_regionDeformers, item);
            Remove(_poseDrivers, item);
            Remove(_shapeDrivers, item);
            channel = Remove(_channelEffects, item);
            stageIndex = item is ISimulationStageSource source ? _stageSources.IndexOf(source) : -1;
            if (stageIndex >= 0) _stageSources.RemoveAt(stageIndex);
        }

        private static bool Add<T>(List<T> list, IGeometryHostItem item) where T : class, IGeometryHostItem
        {
            if (item is not T typed || list.Contains(typed)) return false;
            list.Add(typed);
            return true;
        }

        private static bool Remove<T>(List<T> list, IGeometryHostItem item) where T : class, IGeometryHostItem =>
            item is T typed && list.Remove(typed);
    }
}
