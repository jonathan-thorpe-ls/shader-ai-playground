using System;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Signals
{
    /// <summary>When a signal has a value: every frame, or at discrete moments.</summary>
    public enum ControlSignalKind : byte
    {
        Continuous = 0,
        Event = 1
    }

    public enum ControlBlendRule : byte
    {
        /// <summary>Component-wise weighted mean.</summary>
        WeightedMean = 0,
        /// <summary>Weighted normalised lerp with hemisphere alignment to the first contributor.</summary>
        QuaternionNlerp = 1
    }

    /// <summary>How the target combines contributions from several sources for one input.</summary>
    public enum ControlCombine : byte
    {
        Blend = 0,
        Max = 1,
        Sum = 2,
        Last = 3
    }

    /// <summary>
    /// Built-in value type ids. Ids are serialized into compiled graphs; they
    /// are append-only and never reused. Custom types register ids from
    /// <see cref="FirstCustom"/> upwards.
    /// </summary>
    public static class ControlValueType
    {
        public const int None = 0;
        public const int Float = 1;
        public const int Vector2 = 2;
        public const int Vector3 = 3;
        public const int Quaternion = 4;
        public const int Color = 5;
        public const int FirstCustom = 32;
        public const int MaximumId = 63;
        public const int MaximumWidth = 16;
    }

    /// <summary>Authoring choice of the built-in types, for node and Inspector options.</summary>
    public enum ControlValueTypeOption
    {
        Float = ControlValueType.Float,
        Vector2 = ControlValueType.Vector2,
        Vector3 = ControlValueType.Vector3,
        Quaternion = ControlValueType.Quaternion,
        Color = ControlValueType.Color
    }

    public sealed class ControlValueTypeInfo
    {
        private readonly float[] _default;

        internal ControlValueTypeInfo(
            int id,
            string name,
            Type clrType,
            int width,
            ControlBlendRule blend,
            float[] defaultValue,
            bool arithmetic)
        {
            Id = id;
            Name = name;
            ClrType = clrType;
            Width = width;
            Blend = blend;
            Arithmetic = arithmetic;
            _default = defaultValue;
        }

        public int Id { get; }
        public string Name { get; }
        public Type ClrType { get; }
        public int Width { get; }
        public ControlBlendRule Blend { get; }
        /// <summary>Component-wise arithmetic (add, scale, remap, filters) is meaningful.</summary>
        public bool Arithmetic { get; }
        public ReadOnlySpan<float> Default => _default;

        internal Func<IControlSlotTarget, int, int, int, ControlSignalKind, IControlRouteWriter> RouteWriterFactory;
    }

    /// <summary>Per-type codec used to move typed values in and out of float registers without boxing.</summary>
    [NoAutoStaticsCleanup]
    public static class ControlValueCodec<T> where T : unmanaged
    {
        public delegate void WriteFunction(in T value, Span<float> destination);
        public delegate T ReadFunction(ReadOnlySpan<float> source);

        internal static int Id;
        internal static WriteFunction Write;
        internal static ReadFunction Read;
    }

    /// <summary>
    /// Registry of control value types. Adding a type means registering it
    /// here, adding any type-specific opcodes, and implementing
    /// <see cref="IControlSlotWriter{T}"/> on the slots that accept it.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class ControlValueTypes
    {
        private static readonly ControlValueTypeInfo[] Types =
            new ControlValueTypeInfo[ControlValueType.MaximumId + 1];

        static ControlValueTypes()
        {
            Register<float>(
                ControlValueType.Float, "float", 1, ControlBlendRule.WeightedMean, new[] { 0f }, true,
                (in float value, Span<float> destination) => destination[0] = value,
                source => source[0]);
            Register<Vector2>(
                ControlValueType.Vector2, "Vector2", 2, ControlBlendRule.WeightedMean, new[] { 0f, 0f }, true,
                (in Vector2 value, Span<float> destination) =>
                {
                    destination[0] = value.x;
                    destination[1] = value.y;
                },
                source => new Vector2(source[0], source[1]));
            Register<Vector3>(
                ControlValueType.Vector3, "Vector3", 3, ControlBlendRule.WeightedMean, new[] { 0f, 0f, 0f }, true,
                (in Vector3 value, Span<float> destination) =>
                {
                    destination[0] = value.x;
                    destination[1] = value.y;
                    destination[2] = value.z;
                },
                source => new Vector3(source[0], source[1], source[2]));
            Register<Quaternion>(
                ControlValueType.Quaternion, "Quaternion", 4, ControlBlendRule.QuaternionNlerp,
                new[] { 0f, 0f, 0f, 1f }, false,
                (in Quaternion value, Span<float> destination) =>
                {
                    destination[0] = value.x;
                    destination[1] = value.y;
                    destination[2] = value.z;
                    destination[3] = value.w;
                },
                source => new Quaternion(source[0], source[1], source[2], source[3]));
            Register<Color>(
                ControlValueType.Color, "Color", 4, ControlBlendRule.WeightedMean, new[] { 0f, 0f, 0f, 1f }, true,
                (in Color value, Span<float> destination) =>
                {
                    destination[0] = value.r;
                    destination[1] = value.g;
                    destination[2] = value.b;
                    destination[3] = value.a;
                },
                source => new Color(source[0], source[1], source[2], source[3]));
        }

        public static void Register<T>(
            int id,
            string name,
            int width,
            ControlBlendRule blend,
            float[] defaultValue,
            bool arithmetic,
            ControlValueCodec<T>.WriteFunction write,
            ControlValueCodec<T>.ReadFunction read)
            where T : unmanaged
        {
            if (id <= ControlValueType.None || id > ControlValueType.MaximumId)
                throw new ArgumentOutOfRangeException(nameof(id));
            if (width < 1 || width > ControlValueType.MaximumWidth)
                throw new ArgumentOutOfRangeException(nameof(width));
            if (defaultValue == null || defaultValue.Length != width)
                throw new ArgumentException("The default value must have one float per component.", nameof(defaultValue));
            if (Types[id] != null && Types[id].ClrType != typeof(T))
                throw new InvalidOperationException($"Control value type id {id} is already registered as {Types[id].Name}.");
            if (ControlValueCodec<T>.Id != 0 && ControlValueCodec<T>.Id != id)
                throw new InvalidOperationException($"{typeof(T).Name} is already registered with id {ControlValueCodec<T>.Id}.");

            var info = new ControlValueTypeInfo(id, name, typeof(T), width, blend, (float[])defaultValue.Clone(), arithmetic)
            {
                RouteWriterFactory = (slot, handle, location, valueWidth, kind) =>
                    kind == ControlSignalKind.Continuous
                        ? slot is IControlSlotWriter<T> writer
                            ? new ContinuousRouteWriter<T>(writer, handle, location)
                            : null
                        : slot is IControlEventSlotWriter<T> eventWriter
                            ? new EventRouteWriter<T>(eventWriter, handle, location, valueWidth)
                            : null
            };
            Types[id] = info;
            ControlValueCodec<T>.Id = id;
            ControlValueCodec<T>.Write = write ?? throw new ArgumentNullException(nameof(write));
            ControlValueCodec<T>.Read = read ?? throw new ArgumentNullException(nameof(read));
        }

        public static bool TryGet(int id, out ControlValueTypeInfo info)
        {
            info = (uint)id < (uint)Types.Length ? Types[id] : null;
            return info != null;
        }

        public static ControlValueTypeInfo Get(int id)
        {
            if (!TryGet(id, out ControlValueTypeInfo info))
                throw new ArgumentOutOfRangeException(nameof(id), $"Unknown control value type {id}.");
            return info;
        }

        public static int Width(int id) => TryGet(id, out ControlValueTypeInfo info) ? info.Width : 0;

        public static string NameOf(int id) => TryGet(id, out ControlValueTypeInfo info) ? info.Name : $"<unknown {id}>";

        public static int IdOf<T>() where T : unmanaged => ControlValueCodec<T>.Id;

        public static int IdOf(Type clrType)
        {
            for (int index = 0; index < Types.Length; index++)
            {
                if (Types[index] != null && Types[index].ClrType == clrType)
                    return index;
            }
            return ControlValueType.None;
        }

        public static void Write<T>(in T value, Span<float> destination) where T : unmanaged
        {
            if (ControlValueCodec<T>.Id == 0)
                throw new InvalidOperationException($"{typeof(T).Name} is not a registered control value type.");
            ControlValueCodec<T>.Write(value, destination);
        }

        public static T Read<T>(ReadOnlySpan<float> source) where T : unmanaged
        {
            if (ControlValueCodec<T>.Id == 0)
                throw new InvalidOperationException($"{typeof(T).Name} is not a registered control value type.");
            return ControlValueCodec<T>.Read(source);
        }

        /// <summary>True when every component is finite and, for rotations, the value is normalised.</summary>
        public static bool IsValid(int id, ReadOnlySpan<float> value)
        {
            for (int index = 0; index < value.Length; index++)
            {
                if (!float.IsFinite(value[index]))
                    return false;
            }
            if (TryGet(id, out ControlValueTypeInfo info) && info.Blend == ControlBlendRule.QuaternionNlerp)
            {
                float lengthSquared = 0f;
                for (int index = 0; index < value.Length; index++)
                    lengthSquared += value[index] * value[index];
                return Mathf.Abs(lengthSquared - 1f) < 1e-3f;
            }
            return true;
        }

        internal static IControlRouteWriter CreateRouteWriter(
            int id,
            IControlSlotTarget slot,
            int handle,
            int location,
            ControlSignalKind kind)
        {
            return TryGet(id, out ControlValueTypeInfo info)
                ? info.RouteWriterFactory(slot, handle, location, info.Width, kind)
                : null;
        }
    }
}
