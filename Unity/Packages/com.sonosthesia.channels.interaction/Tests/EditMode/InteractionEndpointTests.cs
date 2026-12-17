using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Channels.Interaction.Tests
{
    /// <summary>Endpoints, layers, the registry and the <c>touch</c> schema (Phase 3 §5.2, M3).</summary>
    public sealed class InteractionEndpointTests
    {
        private readonly List<Object> _made = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _made)
                if (made != null)
                    Object.DestroyImmediate(made);
            _made.Clear();
        }

        private InteractionEndpoint Endpoint(string name, Transform parent = null)
        {
            GameObject go = new(name);
            _made.Add(go);
            if (parent != null) go.transform.SetParent(parent, false);
            return go.AddComponent<InteractionEndpoint>();
        }

        [Test]
        public void IdentifiersAreIssuedOnceAndNeverReused()
        {
            InteractionEndpoint a = Endpoint("a");
            int first = a.Id;
            Assert.That(first, Is.GreaterThan(0));
            Assert.That(a.Id, Is.EqualTo(first), "kept for the object's life");
            Object.DestroyImmediate(a.gameObject);

            InteractionEndpoint b = Endpoint("b");
            Assert.That(b.Id, Is.GreaterThan(first), "a destroyed endpoint's identifier is not issued again");
            Assert.That(InteractionEndpoints.TryGet(first, out _), Is.False, "the destroyed endpoint is forgotten");
            Assert.That(InteractionEndpoints.LastIssued, Is.GreaterThanOrEqualTo(b.Id));
        }

        [Test]
        public void TheRegistryFindsEnabledEndpointsAndForgetsDisabledOnes()
        {
            InteractionEndpoint a = Endpoint("a");
            int count = InteractionEndpoints.Count;
            Assert.That(InteractionEndpoints.TryGet(a.Id, out InteractionEndpoint found) && found == a, Is.True);

            a.enabled = false;
            Assert.That(InteractionEndpoints.TryGet(a.Id, out _), Is.False);
            Assert.That(InteractionEndpoints.Count, Is.EqualTo(count - 1));

            a.enabled = true;
            Assert.That(InteractionEndpoints.TryGet(a.Id, out found) && found == a, Is.True, "found again, same identifier");
            Assert.That(InteractionEndpoints.Count, Is.EqualTo(count));

            a.gameObject.SetActive(false);
            Assert.That(InteractionEndpoints.TryGet(a.Id, out _), Is.False, "an inactive object is forgotten too");
            Assert.That(InteractionEndpoints.TryGet(0, out _), Is.False);
            Assert.That(InteractionEndpoints.TryGet(-3, out _), Is.False);
            Assert.That(InteractionEndpoints.TryGet(int.MaxValue, out _), Is.False);
        }

        [Test]
        public void IdOfFindsTheEnabledEndpointOnTheObjectOrAbove()
        {
            InteractionEndpoint root = Endpoint("root");
            GameObject child = new("child");
            _made.Add(child);
            child.transform.SetParent(root.transform, false);
            BoxCollider collider = child.AddComponent<BoxCollider>();
            Assert.That(InteractionEndpoint.IdOf(collider), Is.EqualTo(root.Id), "the endpoint above");

            InteractionEndpoint own = child.AddComponent<InteractionEndpoint>();
            Assert.That(InteractionEndpoint.IdOf(collider), Is.EqualTo(own.Id), "the nearest one");

            own.enabled = false;
            Assert.That(InteractionEndpoint.IdOf(collider), Is.EqualTo(root.Id), "a disabled endpoint is passed over");

            GameObject alone = new("alone");
            _made.Add(alone);
            Assert.That(InteractionEndpoint.IdOf(alone.transform), Is.Zero, "no endpoint: 0");
            Assert.That(InteractionEndpoint.IdOf(null), Is.Zero);
        }

        [Test]
        public void LayersMustIntersectAndDomainsAgree()
        {
            InteractionLayers one = InteractionLayers.Layer(1);
            InteractionLayers two = InteractionLayers.Layer(2);
            Assert.That(InteractionEndpoints.CanInteract("", one, "", one), Is.True);
            Assert.That(InteractionEndpoints.CanInteract("", one, "", two), Is.False, "layers that do not intersect");
            Assert.That(InteractionEndpoints.CanInteract("", one.With(2), "", two), Is.True, "one layer in common is enough");
            Assert.That(InteractionEndpoints.CanInteract("", InteractionLayers.Nothing, "", InteractionLayers.Everything), Is.False);
            Assert.That(InteractionEndpoints.CanInteract("music", one, "music", one), Is.True);
            Assert.That(InteractionEndpoints.CanInteract("music", one, "light", one), Is.False, "two different domains");
            Assert.That(InteractionEndpoints.CanInteract("music", one, "", one), Is.True, "an empty domain interacts with every domain");
            Assert.That(InteractionEndpoints.CanInteract("", one, "light", one), Is.True);
            Assert.That(InteractionEndpoints.CanInteract("music", one, "light", two), Is.False);

            InteractionEndpoint a = Endpoint("a");
            InteractionEndpoint b = Endpoint("b");
            Assert.That(a.CanInteractWith(b), Is.True, "defaults: every layer, no domain");
            a.Configure("music", one);
            b.Configure("", two);
            Assert.That(a.CanInteractWith(b), Is.False);
            b.Configure("", two.With(1));
            Assert.That(a.CanInteractWith(b), Is.True);
            Assert.That(a.CanInteractWith(null), Is.False);
        }

        [Test]
        public void LayerMasksAndNames()
        {
            Assert.That(InteractionLayers.Everything.Contains(31), Is.True);
            Assert.That(InteractionLayers.Nothing.IsNothing, Is.True);
            Assert.That(InteractionLayers.Layer(5).Mask, Is.EqualTo(1 << 5));
            Assert.That(InteractionLayers.Layer(5).Contains(5), Is.True);
            Assert.That(InteractionLayers.Layer(5).Contains(4), Is.False);
            Assert.That(InteractionLayers.Layer(40).IsNothing, Is.True, "out of range: no layer");
            Assert.That((InteractionLayers.Layer(1) | InteractionLayers.Layer(3)).Mask, Is.EqualTo(0b1010));

            InteractionLayerSettings settings = ScriptableObject.CreateInstance<InteractionLayerSettings>();
            _made.Add(settings);
            Assert.That(settings.NameOf(0), Is.EqualTo("Default"));
            Assert.That(settings.NameOf(7), Is.EqualTo("Layer 7"));
            settings.SetName(7, "Hands");
            Assert.That(settings.NameOf(7), Is.EqualTo("Hands"));
            Assert.That(settings.IndexOf("Hands"), Is.EqualTo(7));
            Assert.That(settings.IndexOf("nothing of the sort"), Is.EqualTo(-1));
            settings.SetName(7, "");
            Assert.That(settings.NameOf(7), Is.EqualTo("Layer 7"), "an empty name falls back to the default");
        }

        [Test]
        public void TheTouchSchemaIsRegistered()
        {
            Assert.That(ChannelSchemas.TryGet(ChannelSchemas.TouchName, out ChannelSchema touch), Is.True);
            Assert.That(touch, Is.SameAs(ChannelSchemas.Touch));
            (string name, ChannelFieldType type, ChannelFieldMode mode)[] expected =
            {
                ("source", ChannelFieldType.Id, ChannelFieldMode.Fixed),
                ("actor", ChannelFieldType.Id, ChannelFieldMode.Fixed),
                ("startPosition", ChannelFieldType.Vector3, ChannelFieldMode.Fixed),
                ("position", ChannelFieldType.Vector3, ChannelFieldMode.Changing),
                ("velocity", ChannelFieldType.Vector3, ChannelFieldMode.Changing),
                ("speed", ChannelFieldType.Float, ChannelFieldMode.Changing),
                ("distance", ChannelFieldType.Float, ChannelFieldMode.Changing),
                ("twist", ChannelFieldType.Float, ChannelFieldMode.Changing),
                ("pinch", ChannelFieldType.Float, ChannelFieldMode.Changing),
                ("curl", ChannelFieldType.Float, ChannelFieldMode.Changing),
                ("grip", ChannelFieldType.Float, ChannelFieldMode.Changing),
            };
            foreach ((string name, ChannelFieldType type, ChannelFieldMode mode) in expected)
            {
                Assert.That(touch.TryGetHandle(name, type, out ChannelFieldHandle handle), Is.True, name);
                Assert.That(touch.TryGetField(handle, out ChannelField field) && field.Mode == mode, Is.True, name);
            }
        }
    }
}
