using NUnit.Framework;
using Sonosthesia.Testing;
using UnityEngine;
using UnityEngine.VFX;

namespace Sonosthesia.Visuals.Tests
{
    public sealed class VisualControlsTests : VisualsFixture
    {
        private static VisualControls On(VisualEffect effect, params VisualControl[] controls)
        {
            VisualControls made = effect.gameObject.AddComponent<VisualControls>();
            made.Configure(effect, controls);
            return made;
        }

        private static VisualControls On(Renderer surface, params VisualControl[] controls)
        {
            VisualControls made = surface.gameObject.AddComponent<VisualControls>();
            made.Configure(surface, controls);
            return made;
        }

        [Test]
        public void EachTypeReachesAnEffect()
        {
            VisualEffect effect = Effect();
            VisualControls controls = On(effect,
                new VisualControl("amount", "Amount", VisualControlMode.Absolute, 2f),
                new VisualControl("tint", "Tint", Color.red),
                new VisualControl("aim", "Aim", Vector3.up));
            Assert.That(controls.Problems, Is.Empty);
            controls.Write(0, 5f);
            controls.Write(1, new Color(0.1f, 0.2f, 0.3f, 1f));
            controls.Write(2, new Vector3(1f, 2f, 3f));
            controls.Step(0.01f);
            Assert.That(effect.GetFloat("Amount"), Is.EqualTo(5f));
            Vector4 tint = effect.GetVector4("Tint");
            Color expected = new Color(0.1f, 0.2f, 0.3f, 1f);
            Assert.That(Vector4.Distance(tint, expected), Is.LessThan(1e-4f).Or.EqualTo(Vector4.Distance(tint, expected.linear)));
            Assert.That(effect.GetVector3("Aim"), Is.EqualTo(new Vector3(1f, 2f, 3f)));
        }

        [Test]
        public void EachTypeReachesAMaterial_AndTheAssetIsUntouched()
        {
            Renderer surface = Surface();
            VisualControls controls = On(surface,
                new VisualControl("amount", "_Amount", VisualControlMode.Absolute, 2f),
                new VisualControl("tint", "_Tint", Color.red),
                new VisualControl("aim", "_Aim", Vector3.up));
            Assert.That(controls.Problems, Is.Empty);
            controls.Write(0, 5f);
            controls.Write(1, Color.green);
            controls.Write(2, Vector3.right);
            controls.Step(0.01f);
            MaterialPropertyBlock block = BlockOf(surface);
            Assert.That(block.GetFloat("_Amount"), Is.EqualTo(5f));
            Assert.That(block.GetColor("_Tint"), Is.EqualTo(Color.green));
            Assert.That((Vector3)block.GetVector("_Aim"), Is.EqualTo(Vector3.right));
            Assert.That(surface.sharedMaterial.GetFloat("_Amount"), Is.EqualTo(2f));
        }

        [Test]
        public void ElementsOfAnArrayAreControlsOfTheirOwn()
        {
            Renderer surface = Surface();
            VisualControls controls = On(surface,
                new VisualControl("band0", "_Bands", VisualControlMode.Absolute, 0f, 0),
                new VisualControl("band3", "_Bands", VisualControlMode.Absolute, 0f, 3));
            Assert.That(controls.Problems, Is.Empty);
            controls.Write(1, 0.75f);
            controls.Step(0.01f);
            Assert.That(BlockOf(surface).GetFloatArray("_Bands"), Is.EqualTo(new[] { 0f, 0f, 0f, 0.75f }));
        }

        [Test]
        public void TimesRestIsAMultipleOfTheShippedValue()
        {
            VisualEffect effect = Effect();
            VisualControls controls = On(effect, new VisualControl("amount", "Amount", VisualControlMode.TimesRest, 2f));
            controls.Write(0, 1f);
            Assert.That(effect.GetFloat("Amount"), Is.EqualTo(2f));
            controls.Write(0, 1.5f);
            Assert.That(effect.GetFloat("Amount"), Is.EqualTo(3f));
        }

        [TestCase(30)]
        [TestCase(120)]
        public void ARateAddsUpTheSameAtAnyFrameRate(int rate)
        {
            VisualEffect effect = Effect();
            VisualControls controls = On(effect, new VisualControl("amount", "Amount", VisualControlMode.Rate, 0f));
            for (int i = 0; i < rate; i++)
            {
                controls.Write(0, 2f);
                controls.Step(1f / rate);
            }
            for (int i = 0; i < rate; i++)
            {
                controls.Write(0, 0.5f);
                controls.Step(1f / rate);
            }
            Assert.That(effect.GetFloat("Amount"), Is.EqualTo(2.5f).Within(1e-3f));
        }

        [Test]
        public void AControlNobodyWritesLeavesTheEffectAlone()
        {
            VisualEffect effect = Effect();
            effect.SetFloat("Amount", 7f);
            VisualControls controls = On(effect, new VisualControl("amount", "Amount", VisualControlMode.Absolute, 2f));
            controls.Step(0.5f);
            Assert.That(effect.GetFloat("Amount"), Is.EqualTo(7f));
        }

        [Test]
        public void AMissingPropertyIsAProblem_AndTheOthersWork()
        {
            VisualEffect effect = Effect();
            VisualControls controls = On(effect,
                new VisualControl("nothing", "Nothing", VisualControlMode.Absolute, 0f),
                new VisualControl("amount", "Amount", VisualControlMode.Absolute, 2f));
            Assert.That(controls.Problems, Has.Count.EqualTo(1));
            Assert.That(controls.Problems[0], Does.Contain("Nothing"));
            controls.Write(0, 1f);
            controls.Write(1, 4f);
            Assert.That(effect.GetFloat("Amount"), Is.EqualTo(4f));
        }

        [Test]
        public void ReturningToRestEndsAtTheRestValue()
        {
            VisualEffect effect = Effect();
            VisualControls controls = On(effect, new VisualControl("amount", "Amount", VisualControlMode.Absolute, 2f));
            controls.Write(0, 6f);
            controls.ReturnToRest();
            // Outside Play Mode there are no frames to return over: it is at rest at once.
            Assert.That(effect.GetFloat("Amount"), Is.EqualTo(2f).Within(1e-5f));
            controls.Write(0, 3f);
            Assert.That(effect.GetFloat("Amount"), Is.EqualTo(3f));
        }

        [Test]
        public void SteadyWritesAllocateNothing()
        {
            Renderer surface = Surface();
            VisualControls bands = On(surface, new VisualControl("a", "_Amount", VisualControlMode.TimesRest, 2f), new VisualControl("b", "_Bands", VisualControlMode.Absolute, 0f, 2));
            VisualEffect effect = Effect();
            VisualControls amounts = On(effect, new VisualControl("a", "Amount", VisualControlMode.Rate, 1f), new VisualControl("t", "Tint", Color.red));
            long allocated = AllocationProbe.SteadyAllocation(() =>
            {
                for (int i = 0; i < 100; i++)
                {
                    bands.Write(0, i);
                    bands.Write(1, i);
                    amounts.Write(0, i);
                    amounts.Write(1, Color.white);
                    bands.Step(0.01f);
                    amounts.Step(0.01f);
                }
            });
            Assert.That(allocated, Is.Zero);
        }
    }
}
