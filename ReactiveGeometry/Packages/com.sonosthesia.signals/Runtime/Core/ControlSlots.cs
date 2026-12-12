using System;
using UnityEngine;

namespace Sonosthesia.Signals
{
    public readonly struct ControlSlotInfo
    {
        public readonly ControlSignalKind Kind;
        public readonly int ValueType;

        public ControlSlotInfo(ControlSignalKind kind, int valueType)
        {
            Kind = kind;
            ValueType = valueType;
        }

        public static ControlSlotInfo Continuous<T>() where T : unmanaged =>
            new(ControlSignalKind.Continuous, ControlValueTypes.IdOf<T>());

        public static ControlSlotInfo Event<T>() where T : unmanaged =>
            new(ControlSignalKind.Event, ControlValueTypes.IdOf<T>());

        public override string ToString() => $"{Kind} {ControlValueTypes.NameOf(ValueType)}";
    }

    /// <summary>
    /// A component that exposes named control slots. Slots are resolved once
    /// per bind; the returned handle is passed back on every write.
    /// </summary>
    public interface IControlSlotTarget
    {
        bool TryGetControlSlot(ControlSignalId id, out int handle, out ControlSlotInfo info);
    }

    /// <summary>Receives continuous values of type <typeparamref name="T"/>.</summary>
    public interface IControlSlotWriter<T> where T : unmanaged
    {
        void Write(int handle, in T value);
    }

    /// <summary>Receives events of type <typeparamref name="T"/>; called once per event, in time order.</summary>
    public interface IControlEventSlotWriter<T> where T : unmanaged
    {
        void WriteEvent(int handle, float timeOffset, in T payload);
    }

    /// <summary>A resolved, typed route from a graph output to a slot.</summary>
    public interface IControlRouteWriter
    {
        void Write(ControlGraphExecutor executor);
    }

    internal sealed class ContinuousRouteWriter<T> : IControlRouteWriter where T : unmanaged
    {
        private readonly IControlSlotWriter<T> _writer;
        private readonly int _handle;
        private readonly int _location;
        private readonly int _width;

        public ContinuousRouteWriter(IControlSlotWriter<T> writer, int handle, int location)
        {
            _writer = writer;
            _handle = handle;
            _location = location;
            _width = ControlValueTypes.Width(ControlValueCodec<T>.Id);
        }

        public void Write(ControlGraphExecutor executor)
        {
            T value = ControlValueCodec<T>.Read(executor.ReadRegisters(_location, _width));
            _writer.Write(_handle, value);
        }
    }

    internal sealed class EventRouteWriter<T> : IControlRouteWriter where T : unmanaged
    {
        private readonly IControlEventSlotWriter<T> _writer;
        private readonly int _handle;
        private readonly int _port;

        public EventRouteWriter(IControlEventSlotWriter<T> writer, int handle, int port, int width)
        {
            _writer = writer;
            _handle = handle;
            _port = port;
        }

        public void Write(ControlGraphExecutor executor)
        {
            int count = executor.EventCount(_port);
            for (int index = 0; index < count; index++)
            {
                ReadOnlySpan<float> payload = executor.EventPayload(_port, index, out float timeOffset);
                T value = ControlValueCodec<T>.Read(payload);
                _writer.WriteEvent(_handle, timeOffset, value);
            }
        }
    }

    /// <summary>Serialized route from a named graph output to a named slot on a component.</summary>
    [Serializable]
    public sealed class ControlRoute
    {
        [SerializeField] private bool enabled = true;
        [SerializeField] private string output;
        [SerializeField] private UnityEngine.Object target;
        [SerializeField] private string slot;

        public ControlRoute()
        {
        }

        public ControlRoute(string output, UnityEngine.Object target, string slot)
        {
            this.output = output;
            this.target = target;
            this.slot = slot;
        }

        public bool Enabled
        {
            get => enabled;
            set => enabled = value;
        }

        public string Output
        {
            get => output;
            set => output = value;
        }

        public UnityEngine.Object Target
        {
            get => target;
            set => target = value;
        }

        public string Slot
        {
            get => slot;
            set => slot = value;
        }
    }

    /// <summary>Where a route group finds its objects.</summary>
    public enum ControlRouteGroupTargets
    {
        /// <summary>The direct children of a parent, in sibling order, that have the slot.</summary>
        Children = 0,
        /// <summary>The objects of a list, in order.</summary>
        List = 1
    }

    /// <summary>
    /// Many routes in one entry (Phase 10): the outputs that fit a name with
    /// <c>{i}</c> go, in order, to the objects of a parent or a list, to one
    /// slot on each. Resolved into ordinary route writers at setup.
    /// </summary>
    [Serializable]
    public sealed class ControlRouteGroup
    {
        [SerializeField] private bool enabled = true;
        [SerializeField] private string output;
        [SerializeField] private string lanes;
        [SerializeField] private ControlRouteGroupTargets targets;
        [SerializeField] private Transform parent;
        [SerializeField] private UnityEngine.Object[] list = Array.Empty<UnityEngine.Object>();
        [SerializeField] private string slot;

        public ControlRouteGroup()
        {
        }

        /// <summary>A group over the children of <paramref name="parent"/>.</summary>
        public ControlRouteGroup(string output, Transform parent, string slot, string lanes = null)
        {
            this.output = output;
            this.parent = parent;
            this.slot = slot;
            this.lanes = lanes;
            targets = ControlRouteGroupTargets.Children;
        }

        /// <summary>A group over the objects of <paramref name="list"/>.</summary>
        public ControlRouteGroup(string output, UnityEngine.Object[] list, string slot, string lanes = null)
        {
            this.output = output;
            this.list = list ?? Array.Empty<UnityEngine.Object>();
            this.slot = slot;
            this.lanes = lanes;
            targets = ControlRouteGroupTargets.List;
        }

        public bool Enabled
        {
            get => enabled;
            set => enabled = value;
        }

        /// <summary>The output names, with <c>{i}</c> where each lane's key goes: spectrum.{i}.height.</summary>
        public string Output
        {
            get => output;
            set => output = value;
        }

        /// <summary>A lane set naming the outputs, or empty for every output that fits <see cref="Output"/>.</summary>
        public string Lanes
        {
            get => lanes;
            set => lanes = value;
        }

        public ControlRouteGroupTargets Targets
        {
            get => targets;
            set => targets = value;
        }

        public Transform Parent
        {
            get => parent;
            set => parent = value;
        }

        public UnityEngine.Object[] List
        {
            get => list;
            set => list = value ?? Array.Empty<UnityEngine.Object>();
        }

        public string Slot
        {
            get => slot;
            set => slot = value;
        }
    }

    /// <summary>
    /// Helper for slot components: a fixed table of named slots, hashed once.
    /// </summary>
    public readonly struct ControlSlotDefinition
    {
        public readonly string Name;
        public readonly ControlSignalId Id;
        public readonly ControlSlotInfo Info;

        public ControlSlotDefinition(string name, ControlSlotInfo info)
        {
            Name = name;
            Id = ControlSignalId.FromString(name);
            Info = info;
        }

        public static bool TryFind(
            ControlSlotDefinition[] slots,
            ControlSignalId id,
            out int handle,
            out ControlSlotInfo info)
        {
            for (int index = 0; index < slots.Length; index++)
            {
                if (slots[index].Id == id)
                {
                    handle = index;
                    info = slots[index].Info;
                    return true;
                }
            }
            handle = -1;
            info = default;
            return false;
        }
    }
}
