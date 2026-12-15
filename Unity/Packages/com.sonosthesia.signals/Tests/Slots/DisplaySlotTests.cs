using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Sonosthesia.Signals.Slots.Tests
{
    /// <summary>Phase 9 M3: the Text Value, Light and Material Property slots.</summary>
    public sealed class DisplaySlotTests
    {
        private readonly List<Object> _objects = new();

        private T Keep<T>(T value) where T : Object
        {
            _objects.Add(value);
            return value;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object value in _objects)
                if (value != null)
                    Object.DestroyImmediate(value);
            _objects.Clear();
        }

        internal static int Handle(IControlSlotTarget target, string slot)
        {
            Assert.That(target.TryGetControlSlot(ControlSignalId.FromString(slot), out int handle, out _), Is.True, slot);
            return handle;
        }

        private TextValueControlSlot TextSlot(string format, params TextValueMode[] modes)
        {
            var go = Keep(new GameObject("Text"));
            TextMeshPro text = go.AddComponent<TextMeshPro>();
            TextValueControlSlot slot = go.AddComponent<TextValueControlSlot>();
            slot.Configure(text, format, modes);
            return slot;
        }

        private static string Show(TextValueControlSlot slot, float value, string name = TextValueControlSlot.ValueSlot)
        {
            slot.Write(Handle(slot, name), value);
            slot.Flush();
            return slot.Shown;
        }

        [TestCase(TextValueMode.Number, "{0:0.0}", 1.234f, "1.2")]
        [TestCase(TextValueMode.Number, "{0:0.0}", -0.06f, "-0.1")]
        [TestCase(TextValueMode.Integer, "{0}", 2.7f, "2")]
        [TestCase(TextValueMode.NoteName, "{0}", 60f, "C4")]
        [TestCase(TextValueMode.NoteName, "{0}", 61.4f, "C#4")]
        [TestCase(TextValueMode.NoteName, "{0}", 69f, "A4")]
        [TestCase(TextValueMode.NoteName, "{0}", 21f, "A0")]
        [TestCase(TextValueMode.PitchClass, "{0}", 7f, "G")]
        [TestCase(TextValueMode.PitchClass, "{0}", 11.2f, "B")]
        [TestCase(TextValueMode.PitchClass, "{0}", -1f, "–")]
        [TestCase(TextValueMode.Time, "{0}", 125.9f, "2:05")]
        [TestCase(TextValueMode.Time, "{0}", 59f, "0:59")]
        public void TextValue_EachMode(TextValueMode mode, string format, float value, string expected)
        {
            TextValueControlSlot slot = TextSlot(format, mode);
            Assert.That(Show(slot, value), Is.EqualTo(expected));
            Assert.That(slot.GetComponent<TMP_Text>().text, Is.EqualTo(expected));
        }

        [Test]
        public void TextValue_IntegerAdd_TurnsAnIndexIntoACount()
        {
            TextValueControlSlot slot = TextSlot("beat {0}", TextValueMode.Integer);
            slot.Argument(0).add = 1;
            slot.Invalidate();
            Assert.That(Show(slot, 0f), Is.EqualTo("beat 1"));
            Assert.That(Show(slot, 3f), Is.EqualTo("beat 4"));
        }

        [Test]
        public void TextValue_FourArguments()
        {
            TextValueControlSlot slot = TextSlot("bar {0} · beat {1} · {2:0} BPM · {3}",
                TextValueMode.Integer, TextValueMode.Integer, TextValueMode.Number, TextValueMode.NoteName);
            slot.Write(Handle(slot, TextValueControlSlot.ValueSlot), 12f);
            slot.Write(Handle(slot, TextValueControlSlot.Value1Slot), 3f);
            slot.Write(Handle(slot, TextValueControlSlot.Value2Slot), 127.6f);
            slot.Write(Handle(slot, TextValueControlSlot.Value3Slot), 43f);
            slot.Flush();
            Assert.That(slot.Shown, Is.EqualTo("bar 12 · beat 3 · 128 BPM · G2"));
        }

        [Test]
        public void TextValue_BelowStep_FormatsNothing_AndAllocatesNothing()
        {
            TextValueControlSlot slot = TextSlot("{0:0.0}", TextValueMode.Number);
            int handle = Handle(slot, TextValueControlSlot.ValueSlot);
            Assert.That(Show(slot, 1.21f), Is.EqualTo("1.2"));
            int formats = slot.FormatCount;
            slot.Write(handle, 1.24f);
            slot.Write(handle, 1.16f);
            slot.Flush();
            Assert.That(slot.FormatCount, Is.EqualTo(formats), "1.24 and 1.16 both show as 1.2");
            Assert.That(Show(slot, 1.26f), Is.EqualTo("1.3"));
            Assert.That(slot.FormatCount, Is.EqualTo(formats + 1));

            slot.Write(handle, float.NaN);
            slot.Flush();
            Assert.That(slot.Shown, Is.EqualTo("1.3"), "non-finite values are ignored");

            int color = Handle(slot, TextValueControlSlot.ColorSlot);
            slot.Write(color, Color.red);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int frame = 0; frame < 300; frame++)
            {
                slot.Write(handle, 1.26f + (frame % 10) * 0.001f);
                slot.Write(color, Color.red);
                slot.Flush();
            }
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0));
        }

        [Test]
        public void TextValue_ColorAndAlpha()
        {
            TextValueControlSlot slot = TextSlot("{0}");
            TMP_Text text = slot.GetComponent<TMP_Text>();
            var colour = new Color(0.2f, 0.4f, 0.6f, 1f);
            slot.Write(Handle(slot, TextValueControlSlot.ColorSlot), colour);
            Assert.That(text.color, Is.EqualTo(colour));
            slot.Write(Handle(slot, TextValueControlSlot.AlphaSlot), 0.25f);
            Assert.That(text.alpha, Is.EqualTo(0.25f).Within(1e-6f));
        }

        [Test]
        public void TextValue_BadFormat_WarnsOnce()
        {
            TextValueControlSlot slot = TextSlot("{0");
            LogAssert.Expect(LogType.Warning, new Regex("is not a .NET composite format"));
            Show(slot, 1f);
            slot.Invalidate();
            Show(slot, 2f);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Light_ScalesItsRestValues_AndSetsItsColour()
        {
            var go = Keep(new GameObject("Lamp"));
            Light light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.intensity = 2f;
            light.range = 8f;
            LightControlSlot slot = go.AddComponent<LightControlSlot>();
            slot.Configure(light);

            slot.Write(Handle(slot, LightControlSlot.IntensitySlot), 0.5f);
            slot.Write(Handle(slot, LightControlSlot.RangeSlot), 1.5f);
            slot.Write(Handle(slot, LightControlSlot.ColorSlot), Color.green);
            Assert.That(light.intensity, Is.EqualTo(1f).Within(1e-6f));
            Assert.That(light.range, Is.EqualTo(12f).Within(1e-6f));
            Assert.That(light.color, Is.EqualTo(Color.green));

            // A second write scales the rest value, not the last one.
            slot.Write(Handle(slot, LightControlSlot.IntensitySlot), 0.5f);
            Assert.That(light.intensity, Is.EqualTo(1f).Within(1e-6f));

            light.intensity = 4f;
            slot.CaptureRest();
            slot.Write(Handle(slot, LightControlSlot.IntensitySlot), 0.5f);
            Assert.That(light.intensity, Is.EqualTo(2f).Within(1e-6f));
            slot.Write(Handle(slot, LightControlSlot.IntensitySlot), float.PositiveInfinity);
            Assert.That(light.intensity, Is.EqualTo(2f).Within(1e-6f));
        }

        private MeshRenderer Renderer()
        {
            GameObject go = Keep(GameObject.CreatePrimitive(PrimitiveType.Sphere));
            var material = Keep(new Material(Shader.Find("Universal Render Pipeline/Lit")));
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        [Test]
        public void MaterialProperty_EachType_ThroughTheBlock()
        {
            MeshRenderer renderer = Renderer();
            MaterialPropertyControlSlot slot = renderer.gameObject.AddComponent<MaterialPropertyControlSlot>();
            slot.Configure(renderer,
                new MaterialPropertyEntry("emission", "_EmissionColor", MaterialPropertyKind.Color, 2f),
                new MaterialPropertyEntry("smoothness", "_Smoothness", MaterialPropertyKind.Float),
                new MaterialPropertyEntry("tiling", "_BaseMap_ST", MaterialPropertyKind.Vector, 3f));

            Assert.That(slot.TryGetControlSlot(ControlSignalId.FromString("material.emission"), out int emission, out ControlSlotInfo info), Is.True);
            Assert.That(info.ValueType, Is.EqualTo(ControlValueType.Color));
            slot.Write(emission, new Color(0.5f, 0.25f, 1f, 1f));
            slot.Write(Handle(slot, "material.smoothness"), 0.7f);
            slot.Write(Handle(slot, "material.tiling"), new Vector3(1, 2, 0.5f));

            Assert.That(slot.TryReadBlock("material.emission", out Vector4 e), Is.True);
            // The block holds colours in the project's (linear) colour space.
            Color expected = new Color(1f, 0.5f, 2f, 1f);
            if (QualitySettings.activeColorSpace == ColorSpace.Linear)
                expected = expected.linear;
            Assert.That(Vector3.Distance(e, (Vector4)expected), Is.LessThan(1e-4f), $"gain 2 on the colour: {e}");
            Assert.That(slot.TryReadBlock("material.smoothness", out Vector4 s), Is.True);
            Assert.That(s.x, Is.EqualTo(0.7f).Within(1e-6f));
            Assert.That(slot.TryReadBlock("material.tiling", out Vector4 t), Is.True);
            Assert.That((Vector3)t, Is.EqualTo(new Vector3(3, 6, 1.5f)));
            Assert.That(renderer.sharedMaterial.GetFloat("_Smoothness"), Is.Not.EqualTo(0.7f).Within(1e-6f), "the material asset is untouched");

            // A value of the wrong type for an entry is ignored.
            slot.Write(Handle(slot, "material.smoothness"), Color.white);
            Assert.That(slot.TryReadBlock("material.smoothness", out s), Is.True);
            Assert.That(s.x, Is.EqualTo(0.7f).Within(1e-6f));

            int smoothness = Handle(slot, "material.smoothness");
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int frame = 0; frame < 300; frame++)
            {
                slot.Write(emission, new Color(frame / 300f, 0, 0, 1));
                slot.Write(smoothness, frame / 300f);
            }
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0));
        }

        [Test]
        public void MaterialProperty_MissingProperty_IsAWarningAndIgnored()
        {
            MeshRenderer renderer = Renderer();
            MaterialPropertyControlSlot slot = renderer.gameObject.AddComponent<MaterialPropertyControlSlot>();
            LogAssert.Expect(LogType.Warning, new Regex("has no property '_Nope' for slot 'material.nope'"));
            slot.Configure(renderer, new MaterialPropertyEntry("nope", "_Nope", MaterialPropertyKind.Float));
            slot.Write(Handle(slot, "material.nope"), 1f);
            Assert.That(slot.TryReadBlock("material.nope", out Vector4 value), Is.True);
            Assert.That(value.x, Is.EqualTo(0f));
        }
    }
}
