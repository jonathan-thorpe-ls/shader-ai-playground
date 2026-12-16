using UnityEngine.UIElements;

namespace Sonosthesia.ProcGeo.Editor
{
    /// <summary>
    /// The <i>Controllable parameters</i> foldout of the procgeo Inspectors: the component's
    /// parameters (<see cref="IGeometryParameterTarget"/>) with their kinds, what a set value
    /// does, and how to drive them from a control graph.
    /// </summary>
    public static class GeometryParameterFoldout
    {
        public const string BridgeHelp =
            "Add a Geometry Control Slots component (package com.sonosthesia.procgeo.signals) " +
            "to route a control graph to these.";

        public static Foldout Create(IGeometryParameterTarget target, string behaviour)
        {
            Foldout foldout = new() { text = "Controllable parameters", value = false };
            foreach (GeometryParameter parameter in target.Parameters)
            {
                Label label = new($"{parameter.Name}  ({parameter.Kind})");
                label.selection.isSelectable = true;
                foldout.Add(label);
            }
            foldout.Add(new HelpBox(behaviour + " " + BridgeHelp, HelpBoxMessageType.None));
            return foldout;
        }
    }
}
