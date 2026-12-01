using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Signals.Timeline.Tests
{
    public sealed class TransformHeightControlSlotTests
    {
        [Test]
        public void WriteFloat_ChangesHeightAndKeepsBottomGrounded()
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.transform.localPosition = new Vector3(2f, 0.5f, -1f);
            TransformHeightControlSlot slot =
                cube.AddComponent<TransformHeightControlSlot>();
            slot.Configure(cube.transform, 0.1f, 6f);

            slot.WriteFloat(0, 3f);

            Assert.That(slot.LastHeight, Is.EqualTo(3f));
            Assert.That(
                cube.transform.localScale.y,
                Is.EqualTo(3f));
            Assert.That(
                cube.transform.localPosition.y -
                cube.transform.localScale.y * 0.5f,
                Is.EqualTo(0f).Within(1e-5f));
            Object.DestroyImmediate(cube);
        }
    }
}
