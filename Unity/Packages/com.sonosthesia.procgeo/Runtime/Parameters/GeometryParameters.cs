using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>What a controllable parameter takes: a number, a vector or a stream of events.</summary>
    public enum GeometryParameterKind
    {
        Float,
        Vector3,
        Event
    }

    /// <summary>
    /// A parameter that something outside procgeo may drive: a full name
    /// (<c>procgeo.&lt;component&gt;.&lt;parameter&gt;</c>, for example <c>procgeo.pathBend.angle</c>)
    /// and a kind. A component lists its parameters in a fixed order; the index in that list is
    /// how values reach it.
    /// </summary>
    public readonly struct GeometryParameter
    {
        public readonly string Name;
        public readonly GeometryParameterKind Kind;

        public GeometryParameter(string name, GeometryParameterKind kind)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Kind = kind;
        }

        public override string ToString() => $"{Name} ({Kind})";
    }

    /// <summary>
    /// A component whose parameters can be driven from outside, without procgeo knowing by what.
    /// A set value overrides the serialized one until <see cref="ClearOverrides"/> or until the
    /// component is disabled; it never changes serialized data. A value that is not finite is
    /// ignored. An index out of range, or of another kind than the call, throws
    /// <see cref="ArgumentOutOfRangeException"/>: whoever drives the component checks the kinds once,
    /// when it binds, so this is a programming error.
    /// <para>
    /// Control Signals reaches these through the bridge package
    /// <c>com.sonosthesia.procgeo.signals</c> (its <c>GeometryControlSlots</c> component);
    /// procgeo itself does not depend on Control Signals.
    /// </para>
    /// </summary>
    public interface IGeometryParameterTarget
    {
        /// <summary>The parameters, in index order. The list does not change while the component lives.</summary>
        IReadOnlyList<GeometryParameter> Parameters { get; }

        void SetFloat(int index, float value);
        void SetVector3(int index, Vector3 value);

        /// <summary>One event, <paramref name="timeOffset"/> seconds (≤ 0) before now.</summary>
        void RaiseEvent(int index, float timeOffset, float payload);

        /// <summary>Returns every parameter to its serialized value.</summary>
        void ClearOverrides();
    }

    public static class GeometryParameterTargetExtensions
    {
        /// <summary>The index of the parameter named <paramref name="name"/>, or -1.</summary>
        public static int IndexOf(this IGeometryParameterTarget target, string name)
        {
            IReadOnlyList<GeometryParameter> parameters = target.Parameters;
            for (int i = 0; i < parameters.Count; i++)
                if (string.Equals(parameters[i].Name, name, StringComparison.Ordinal))
                    return i;
            return -1;
        }

        /// <summary>The exception a target throws for an index out of range or of another kind.</summary>
        public static ArgumentOutOfRangeException NoSuchParameter(
            object target, int index, GeometryParameterKind kind) =>
            new(nameof(index), $"{target.GetType().Name} has no {kind} parameter {index}.");
    }
}
