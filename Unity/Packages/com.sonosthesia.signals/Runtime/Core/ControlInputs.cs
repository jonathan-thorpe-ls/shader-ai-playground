using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Signals
{
    /// <summary>
    /// Code and Inspector source for a <see cref="ControlSignalTarget"/>.
    /// Continuous values persist until changed; events last one evaluation.
    /// Replaces ParameterBank.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/Signals/Control Inputs")]
    public sealed class ControlInputs : MonoBehaviour, IControlFrameContributor
    {
        public const int EventCapacity = 32;

        [Serializable]
        public sealed class Entry
        {
            public string name;
            public ControlSignalKind kind;
            public ControlValueTypeOption type = ControlValueTypeOption.Float;
            [Tooltip("Continuous value. Components beyond the type's width are ignored.")]
            public Vector4 value;
            [Tooltip("Rotation value, used when the type is Quaternion.")]
            public Vector3 euler;
        }

        [SerializeField] private ControlSignalTarget target;
        [SerializeField] private List<Entry> entries = new();

        private ControlInputDescriptor[] _schema = Array.Empty<ControlInputDescriptor>();
        private int[] _offsets = Array.Empty<int>();
        private float[] _values = Array.Empty<float>();
        private ControlSourceBinding _binding;

        private readonly int[] _eventEntries = new int[EventCapacity];
        private readonly float[] _eventPayloads = new float[EventCapacity * ControlValueType.MaximumWidth];
        private int _eventCount;

        public ReadOnlySpan<ControlInputDescriptor> Schema => _schema;
        public ControlSignalTarget Target => target;
        public ControlSourceBinding Binding => _binding;
        public IReadOnlyList<Entry> Entries => entries;
        public int DroppedEvents { get; private set; }

        public void SetTarget(ControlSignalTarget value)
        {
            target = value;
            Rebind();
        }

        /// <summary>Adds or replaces an entry. Use from setup code; it rebuilds the schema.</summary>
        public void Define(string signalName, ControlSignalKind kind, ControlValueTypeOption type)
        {
            Entry entry = entries.Find(candidate => candidate.name == signalName);
            if (entry == null)
            {
                entry = new Entry { name = signalName };
                entries.Add(entry);
            }
            entry.kind = kind;
            entry.type = type;
            RebuildSchema();
        }

        /// <summary>Resolves a name once; pass the handle to <see cref="Set{T}"/> and <see cref="Trigger{T}"/> every frame.</summary>
        public ControlInputHandle Resolve(string signalName)
        {
            ControlSignalId id = ControlSignalId.FromString(signalName);
            for (int index = 0; index < _schema.Length; index++)
            {
                if (_schema[index].Id == id)
                    return new ControlInputHandle(index);
            }
            return default;
        }

        public void Set(ControlInputHandle handle, float value)
        {
            if (!handle.IsValid)
                return;
            RequireType(handle.Entry, ControlValueType.Float);
            _values[_offsets[handle.Entry]] = value;
            StoreSerialized(handle.Entry);
        }

        public void Set<T>(ControlInputHandle handle, in T value) where T : unmanaged
        {
            if (!handle.IsValid)
                return;
            int entry = handle.Entry;
            RequireType(entry, ControlValueCodec<T>.Id);
            ControlValueTypes.Write(value, _values.AsSpan(_offsets[entry], ControlValueTypes.Width(_schema[entry].ValueType)));
            StoreSerialized(entry);
        }

        public T Get<T>(ControlInputHandle handle) where T : unmanaged
        {
            int entry = handle.Entry;
            return ControlValueTypes.Read<T>(_values.AsSpan(_offsets[entry], ControlValueTypes.Width(_schema[entry].ValueType)));
        }

        public void Trigger(ControlInputHandle handle, float payload = 1f)
        {
            Span<float> one = stackalloc float[1];
            one[0] = payload;
            Trigger(handle, one, ControlValueType.Float);
        }

        public void Trigger<T>(ControlInputHandle handle, in T payload) where T : unmanaged
        {
            Span<float> buffer = stackalloc float[ControlValueType.MaximumWidth];
            ControlValueTypes.Write(payload, buffer);
            Trigger(handle, buffer, ControlValueCodec<T>.Id);
        }

        /// <summary>Fires an event entry with its Inspector value (or Euler rotation) as the payload.</summary>
        public void TriggerEntry(int entryIndex)
        {
            if ((uint)entryIndex >= (uint)_schema.Length || _schema[entryIndex].Kind != ControlSignalKind.Event)
                return;
            Entry entry = entries[entryIndex];
            int valueType = _schema[entryIndex].ValueType;
            Span<float> payload = stackalloc float[ControlValueType.MaximumWidth];
            if (valueType == ControlValueType.Quaternion)
                ControlValueTypes.Write(Quaternion.Euler(entry.euler), payload);
            else
                for (int c = 0; c < Math.Min(ControlValueTypes.Width(valueType), 4); c++)
                    payload[c] = entry.value[c];
            Trigger(new ControlInputHandle(entryIndex), payload, valueType);
        }

        private void Trigger(ControlInputHandle handle, ReadOnlySpan<float> payload, int valueType)
        {
            if (!handle.IsValid)
                return;
            int entry = handle.Entry;
            if (_schema[entry].Kind != ControlSignalKind.Event)
                throw new InvalidOperationException($"'{_schema[entry].Name}' is not an event input.");
            RequireType(entry, valueType);
            if (_eventCount == EventCapacity)
            {
                DroppedEvents++;
                return;
            }
            int width = ControlValueTypes.Width(valueType);
            _eventEntries[_eventCount] = entry;
            payload.Slice(0, width).CopyTo(_eventPayloads.AsSpan(_eventCount * ControlValueType.MaximumWidth, width));
            _eventCount++;
            if (target)
                target.RequestEvaluation();
        }

        public void Contribute(ControlSourceBinding binding)
        {
            for (int entry = 0; entry < _schema.Length; entry++)
            {
                if (_schema[entry].Kind != ControlSignalKind.Continuous)
                    continue;
                binding.SetContinuous(
                    new ControlInputHandle(entry),
                    _values.AsSpan(_offsets[entry], ControlValueTypes.Width(_schema[entry].ValueType)));
            }
            for (int index = 0; index < _eventCount; index++)
            {
                int entry = _eventEntries[index];
                binding.AddEvent(
                    new ControlInputHandle(entry),
                    0f,
                    _eventPayloads.AsSpan(index * ControlValueType.MaximumWidth, ControlValueTypes.Width(_schema[entry].ValueType)));
            }
            _eventCount = 0;
        }

        private void RequireType(int entry, int valueType)
        {
            if (_schema[entry].ValueType != valueType)
                throw new InvalidOperationException(
                    $"'{_schema[entry].Name}' is {ControlValueTypes.NameOf(_schema[entry].ValueType)}, not {ControlValueTypes.NameOf(valueType)}.");
        }

        private void StoreSerialized(int entry)
        {
            Entry serialized = entries[entry];
            int width = ControlValueTypes.Width(_schema[entry].ValueType);
            int offset = _offsets[entry];
            if (_schema[entry].ValueType == ControlValueType.Quaternion)
            {
                serialized.euler = new Quaternion(_values[offset], _values[offset + 1], _values[offset + 2], _values[offset + 3]).eulerAngles;
                return;
            }
            Vector4 value = Vector4.zero;
            for (int c = 0; c < Math.Min(width, 4); c++)
                value[c] = _values[offset + c];
            serialized.value = value;
        }

        private void LoadSerialized()
        {
            for (int entry = 0; entry < _schema.Length; entry++)
            {
                int width = ControlValueTypes.Width(_schema[entry].ValueType);
                int offset = _offsets[entry];
                if (_schema[entry].ValueType == ControlValueType.Quaternion)
                {
                    ControlValueTypes.Write(Quaternion.Euler(entries[entry].euler), _values.AsSpan(offset, 4));
                    continue;
                }
                for (int c = 0; c < Math.Min(width, 4); c++)
                    _values[offset + c] = entries[entry].value[c];
            }
        }

        private void RebuildSchema()
        {
            _schema = new ControlInputDescriptor[entries.Count];
            _offsets = new int[entries.Count];
            int total = 0;
            for (int index = 0; index < entries.Count; index++)
            {
                Entry entry = entries[index];
                _schema[index] = new ControlInputDescriptor(entry.name, entry.kind, (int)entry.type);
                _offsets[index] = total;
                total += ControlValueTypes.Width((int)entry.type);
            }
            _values = new float[total];
            _eventCount = 0;
            LoadSerialized();
            _binding?.RefreshSchema();
        }

        private void Rebind()
        {
            _binding?.Dispose();
            _binding = null;
            if (isActiveAndEnabled && target)
                _binding = target.Bind(this);
        }

        private void OnEnable()
        {
            RebuildSchema();
            Rebind();
        }

        private void OnDisable()
        {
            _binding?.Dispose();
            _binding = null;
        }

        private void OnValidate()
        {
            if (!isActiveAndEnabled)
                return;
            if (_binding != null && _binding.Target != target)
            {
                RebuildSchema();
                Rebind();
                return;
            }
            bool schemaChanged = _schema.Length != entries.Count;
            for (int index = 0; !schemaChanged && index < entries.Count; index++)
            {
                schemaChanged = _schema[index].Name != entries[index].name
                                || _schema[index].Kind != entries[index].kind
                                || _schema[index].ValueType != (int)entries[index].type;
            }
            if (schemaChanged)
                RebuildSchema();
            else
                LoadSerialized();
            if (_binding == null)
                Rebind();
            if (target)
                target.RequestEvaluation();
        }
    }
}
