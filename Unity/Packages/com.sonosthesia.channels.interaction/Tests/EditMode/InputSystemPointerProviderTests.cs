using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Sonosthesia.Channels.Interaction.Tests
{
    /// <summary>
    /// The Input System provider's mapping from devices to samples (plan §5.7, M7), with the
    /// Input System's own test fixture: devices are made by the test, not read from the machine.
    /// </summary>
    public sealed class InputSystemPointerProviderTests : InputTestFixture
    {
        private readonly List<Object> _made = new();
        private InputSystemPointerProvider _provider;
        private readonly PointerSample[] _samples = new PointerSample[16];

        public override void Setup()
        {
            base.Setup();
            GameObject holder = new("pointers");
            _made.Add(holder);
            _provider = holder.AddComponent<InputSystemPointerProvider>();
        }

        public override void TearDown()
        {
            foreach (Object made in _made)
                if (made != null)
                    Object.DestroyImmediate(made);
            _made.Clear();
            base.TearDown();
        }

        private int Fill(double now = 1.0) => _provider.Fill(_samples, now);

        [Test]
        public void TheMouseIsAPointerWhileItsLeftButtonIsPressed()
        {
            Mouse mouse = InputSystem.AddDevice<Mouse>();
            mouse.MakeCurrent();
            Set(mouse.position, new Vector2(120, 80));
            Assert.That(Fill(), Is.EqualTo(0), "not pressed: no sample");

            Press(mouse.leftButton);
            Assert.That(Fill(2.5), Is.EqualTo(1));
            Assert.That(_samples[0].Id, Is.EqualTo(InputSystemPointerProvider.MouseId));
            Assert.That(_samples[0].ScreenPosition, Is.EqualTo(new Vector2(120, 80)));
            Assert.That(_samples[0].Pressed, Is.True);
            Assert.That(_samples[0].Pressure, Is.EqualTo(1f));
            Assert.That(_samples[0].Time, Is.EqualTo(2.5));

            Release(mouse.leftButton);
            Assert.That(Fill(), Is.EqualTo(0));
        }

        [Test]
        public void ThePenGivesItsPressure()
        {
            Pen pen = InputSystem.AddDevice<Pen>();
            pen.MakeCurrent();
            Set(pen.position, new Vector2(10, 20));
            Set(pen.pressure, 0.4f);
            Press(pen.tip);
            Assert.That(Fill(), Is.EqualTo(1));
            Assert.That(_samples[0].Id, Is.EqualTo(InputSystemPointerProvider.PenId));
            Assert.That(_samples[0].ScreenPosition, Is.EqualTo(new Vector2(10, 20)));
            Assert.That(_samples[0].Pressure, Is.EqualTo(0.4f).Within(1e-6f));
        }

        [Test]
        public void EachFingerIsAPointerOfItsOwn()
        {
            Touchscreen screen = InputSystem.AddDevice<Touchscreen>();
            screen.MakeCurrent();
            BeginTouch(4, new Vector2(100, 100));
            BeginTouch(9, new Vector2(300, 50));
            Assert.That(Fill(), Is.EqualTo(2));
            HashSet<int> ids = new() { _samples[0].Id, _samples[1].Id };
            Assert.That(ids, Is.EquivalentTo(new[] { InputSystemPointerProvider.TouchBase + 4, InputSystemPointerProvider.TouchBase + 9 }));

            MoveTouch(4, new Vector2(110, 120));
            Fill();
            PointerSample four = _samples[0].Id == InputSystemPointerProvider.TouchBase + 4 ? _samples[0] : _samples[1];
            Assert.That(four.ScreenPosition, Is.EqualTo(new Vector2(110, 120)));

            EndTouch(4, new Vector2(110, 120));
            Assert.That(Fill(), Is.EqualTo(1));
            Assert.That(_samples[0].Id, Is.EqualTo(InputSystemPointerProvider.TouchBase + 9));
        }

        [Test]
        public void DevicesCanBeLeftOut()
        {
            Mouse mouse = InputSystem.AddDevice<Mouse>();
            mouse.MakeCurrent();
            Press(mouse.leftButton);
            _provider.Configure(false, true, true);
            Assert.That(Fill(), Is.EqualTo(0));
        }

        [Test]
        public void AMouseOnAScreenPadIsAStream_AndTheScriptWaitsWhileItIsPressed()
        {
            GameObject root = new("hub");
            _made.Add(root);
            ControlChannelHub hub = root.AddComponent<ControlChannelHub>();
            hub.Configure(ChannelClockMode.Manual, false, new ChannelDeclaration("pointer", ChannelSchemas.PointerName));
            hub.TryGetChannel("pointer", out ControlChannel channel);

            GameObject eye = new("camera");
            _made.Add(eye);
            Camera camera = eye.AddComponent<Camera>();
            camera.enabled = false;
            RenderTexture texture = new(200, 100, 0);
            _made.Add(texture);
            camera.targetTexture = texture;

            GameObject sourceObject = new("source");
            sourceObject.transform.SetParent(root.transform, false);
            InputSystemPointerProvider live = sourceObject.AddComponent<InputSystemPointerProvider>();
            ScriptedPointerProvider script = sourceObject.AddComponent<ScriptedPointerProvider>();
            script.Configure(new[] { new ScriptedStroke(1000, 0f, 10f, new Vector2(0.25f, 0.5f)) }, 0f, true, camera, live, 2f);
            PointerChannelSource source = sourceObject.AddComponent<PointerChannelSource>();
            source.ConfigureScreen("pointer", new Rect(0, 0, 1, 1), camera, script);

            void Frame(double time)
            {
                hub.ManualTime = time;
                source.Tick();
                hub.StepManual(time);
            }

            ChannelFieldHandle pointer = channel.Schema.GetHandle("pointer");
            ChannelFieldHandle position = channel.Schema.GetHandle("position");

            Frame(0.0);
            Assert.That(script.UsingLive, Is.False);
            Assert.That(channel.InUse, Is.EqualTo(1), "no one touches: the script plays");
            Assert.That(channel.View(channel.ActiveStrands[0]).GetId(pointer), Is.EqualTo(1000));

            Mouse mouse = InputSystem.AddDevice<Mouse>();
            mouse.MakeCurrent();
            Set(mouse.position, new Vector2(150, 25));
            Press(mouse.leftButton);
            Frame(0.1);
            Assert.That(script.UsingLive, Is.True);
            Assert.That(channel.Ended.Length, Is.EqualTo(1), "the scripted pointer is gone");
            StreamView view = channel.View(channel.ActiveStrands[0]);
            Assert.That(view.GetId(pointer), Is.EqualTo(InputSystemPointerProvider.MouseId));
            Assert.That(view.GetVector2(position), Is.EqualTo(new Vector2(0.75f, 0.25f)));

            Release(mouse.leftButton);
            Frame(0.2);
            Assert.That(channel.InUse, Is.EqualTo(0));
            Frame(1.5);
            Assert.That(channel.InUse, Is.EqualTo(0), "the script waits two seconds after the last press");
            Frame(2.2);
            Assert.That(channel.InUse, Is.EqualTo(1));
            Assert.That(channel.View(channel.ActiveStrands[0]).GetId(pointer), Is.EqualTo(1000));
        }
    }
}
