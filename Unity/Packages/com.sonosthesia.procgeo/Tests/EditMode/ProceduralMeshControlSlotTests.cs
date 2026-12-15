using NUnit.Framework;
using Sonosthesia.Signals;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    public sealed class ProceduralMeshControlSlotTests
    {
        [Test]
        public void Adapter_ExposesStableFloatAndEventSlots()
        {
            var gameObject = new GameObject("Procedural Mesh Controls");
            ProceduralMeshControlSlots adapter =
                gameObject.AddComponent<ProceduralMeshControlSlots>();

            Assert.That(adapter.ControlSlotCount, Is.EqualTo(5));
            Assert.That(
                adapter.TryGetControlSlot(
                    ControlSignalId.FromString("procgeo.field.pulseAmplitude"),
                    out _,
                    out ControlSlotInfo amplitude),
                Is.True);
            Assert.That(amplitude.Kind, Is.EqualTo(ControlSignalKind.Continuous));
            Assert.That(amplitude.ValueType, Is.EqualTo(ControlValueType.Float));
            Assert.That(
                adapter.TryGetControlSlot(
                    ControlSignalId.FromString("procgeo.impulse.trigger"),
                    out _,
                    out ControlSlotInfo impulse),
                Is.True);
            Assert.That(impulse.Kind, Is.EqualTo(ControlSignalKind.Event));
            Assert.That(impulse.ValueType, Is.EqualTo(ControlValueType.Float));

            Object.DestroyImmediate(gameObject);
        }

        [Test]
        public void Adapter_RejectsUnknownAndMismatchedSlots()
        {
            var gameObject = new GameObject("Procedural Mesh Controls");
            ProceduralMeshControlSlots adapter =
                gameObject.AddComponent<ProceduralMeshControlSlots>();

            Assert.That(
                adapter.TryGetControlSlot(
                    ControlSignalId.FromString("procgeo.unknown"),
                    out _,
                    out _),
                Is.False);
            Assert.Throws<System.ArgumentOutOfRangeException>(() =>
                adapter.Write(4, 1f));
            Assert.Throws<System.ArgumentOutOfRangeException>(() =>
                adapter.WriteEvent(0, 0f, 1f));

            Object.DestroyImmediate(gameObject);
        }
    }
}
