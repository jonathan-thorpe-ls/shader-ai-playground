using NUnit.Framework;
using Sonosthesia.Testing;
using UnityEditor;
using UnityEngine;
using UnityEngine.VFX;

namespace Sonosthesia.Visuals.Tests
{
    /// <summary>An effect and a material with a float, a colour, a vector, points and an event, and what the tests make.</summary>
    public abstract class VisualsFixture
    {
        private const string Folder = "Packages/com.sonosthesia.visuals/Tests/EditMode/Fixtures/";
        private readonly OwnedObjects _owned = new();

        [TearDown]
        public void DestroyMade() => _owned.DestroyAll();

        protected GameObject Made(string name)
        {
            GameObject made = new(name);
            _owned.Add(made);
            return made;
        }

        protected T Owned<T>(T made) where T : Object
        {
            _owned.Add(made);
            return made;
        }

        protected VisualEffect Effect()
        {
            VisualEffect effect = Made("effect").AddComponent<VisualEffect>();
            effect.visualEffectAsset = AssetDatabase.LoadAssetAtPath<VisualEffectAsset>(Folder + "VisualFixture.vfx");
            Assert.That(effect.visualEffectAsset, Is.Not.Null);
            return effect;
        }

        protected Renderer Surface()
        {
            MeshRenderer surface = Made("surface").AddComponent<MeshRenderer>();
            surface.sharedMaterial = Owned(new Material(AssetDatabase.LoadAssetAtPath<Shader>(Folder + "VisualFixture.shader")));
            return surface;
        }

        protected static MaterialPropertyBlock BlockOf(Renderer surface)
        {
            MaterialPropertyBlock block = new();
            surface.GetPropertyBlock(block);
            return block;
        }
    }
}
