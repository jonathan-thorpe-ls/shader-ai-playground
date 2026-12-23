using System;
using UnityEngine;

namespace Sonosthesia.Signals.Tests
{
    /// <summary>A source that offers a schema and nothing else: the test writes through its binding.</summary>
    internal sealed class TestSource : IControlSource
    {
        private readonly ControlInputDescriptor[] _schema;
        public TestSource(params ControlInputDescriptor[] schema) => _schema = schema;
        public ReadOnlySpan<ControlInputDescriptor> Schema => _schema;
    }

    /// <summary>A float slot named <c>value</c> that keeps what was written; NaN until then.</summary>
    internal sealed class FloatSlot : MonoBehaviour, IControlSlotTarget, IControlSlotWriter<float>
    {
        public float Value = float.NaN;
        public int Writes;

        public bool TryGetControlSlot(ControlSignalId id, out int handle, out ControlSlotInfo info)
        {
            handle = 0;
            info = ControlSlotInfo.Continuous<float>();
            return id == ControlSignalId.FromString("value");
        }

        public void Write(int handle, in float value)
        {
            Value = value;
            Writes++;
        }
    }
}
