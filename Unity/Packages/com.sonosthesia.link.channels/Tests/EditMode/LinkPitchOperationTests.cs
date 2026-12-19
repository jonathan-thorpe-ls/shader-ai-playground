using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Link.Channels.Tests
{
    /// <summary>
    /// The pitch of a contact's target (Docs/Link/Design.md §24.9): the pitched schemas as
    /// <c>Link/Specs/Channels.md</c> §2 says, and the operation that writes them.
    /// </summary>
    public sealed class LinkPitchOperationTests
    {
        private GameObject _root;
        private ControlChannelHub _hub;
        private LinkPitchOperation _op;
        private double _time;

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
        }

        private void Rig(string plain, string pitched, float fallback = 60f)
        {
            Assert.That(LinkPitchedSchemas.EnsureRegistered(), Is.True, LinkPitchedSchemas.Problem);
            _root = new GameObject("Pitch rig");
            _root.SetActive(false);
            _hub = _root.AddComponent<ControlChannelHub>();
            _hub.Configure(ChannelClockMode.Manual, false, new[]
            {
                new ChannelDeclaration("contacts", plain, "", 8, 64),
                new ChannelDeclaration("pitched", pitched, "", 8, 64)
            });
            _op = _root.AddComponent<LinkPitchOperation>();
            _op.Configure("contacts", "pitched", fallback);
            _root.SetActive(true);
            _time = 1.0;
        }

        private static InteractionEndpoint Target(string name, float? pitch, Transform parent = null)
        {
            GameObject go = new(name);
            if (parent != null) go.transform.SetParent(parent);
            if (pitch.HasValue) go.AddComponent<LinkPitch>().Configure(pitch.Value);
            return go.AddComponent<InteractionEndpoint>();
        }

        private ControlChannel Channel(string name) => _hub.TryGetChannel(name, out ControlChannel c) ? c : null;

        private void Step()
        {
            _time += 1.0 / 60.0;
            _hub.ManualTime = _time;
            _hub.StepManual(_time);
        }

        private float[] Pitches()
        {
            ControlChannel pitched = Channel("pitched");
            ChannelFieldHandle h = pitched.Schema.GetHandle(LinkPitchedSchemas.Pitch);
            return pitched.ActiveStrands.ToArray().Select(s => pitched.View(s).GetFloat(h)).OrderBy(p => p).ToArray();
        }

        [Test]
        public void ThePitchedSchemasAreThePlainOnesWithAFixedPitchLast()
        {
            foreach ((ChannelSchema pitched, ChannelSchema plain) in new[]
                     {
                         (LinkPitchedSchemas.PitchedPointer, ChannelSchemas.Pointer),
                         (LinkPitchedSchemas.PitchedCollision, ChannelSchemas.Collision),
                         (LinkPitchedSchemas.PitchedTouch, ChannelSchemas.Touch),
                     })
            {
                Assert.That(pitched.FieldCount, Is.EqualTo(plain.FieldCount + 1), pitched.Name);
                for (int i = 0; i < plain.FieldCount; i++)
                    Assert.That(pitched.Fields[i].ToString(), Is.EqualTo(plain.Fields[i].ToString()), pitched.Name);
                ChannelField last = pitched.Fields[pitched.FieldCount - 1];
                Assert.That((last.Name, last.Type, last.Mode), Is.EqualTo(("pitch", ChannelFieldType.Float, ChannelFieldMode.Fixed)));
            }
        }

        [Test]
        public void TheSpecificationListsThePitchedSchemasThisWay()
        {
            string spec = File.ReadAllText(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Link", "Specs", "Channels.md")));
            StringAssert.Contains("**`pitchedPointer`**, **`pitchedCollision`**, **`pitchedTouch`**", spec);
            StringAssert.Contains("| `pitch` | float | fixed |", spec);
        }

        [Test]
        public void EachStrikeTakesThePitchOfItsTargetAndTheRestIsCopied()
        {
            Rig(ChannelSchemas.CollisionName, LinkPitchedSchemas.PitchedCollisionName);
            InteractionEndpoint low = Target("Low bar", 48f, _root.transform);
            Transform bar = new GameObject("High bar").transform;
            bar.SetParent(_root.transform);
            bar.gameObject.AddComponent<LinkPitch>().Configure(72.5f);
            InteractionEndpoint high = Target("Its collider", null, bar);
            ControlChannel contacts = Channel("contacts");
            ChannelWriter w = contacts.CreateWriter(this);
            ChannelFieldHandle source = contacts.Schema.GetHandle("source");
            ChannelFieldHandle impulse = contacts.Schema.GetHandle("impulse");
            StreamId a = w.Begin();
            w.SetId(a, source, InteractionEndpoint.IdOf(low));
            w.Set(a, impulse, 0.75f);
            StreamId b = w.Begin();
            w.SetId(b, source, InteractionEndpoint.IdOf(high));
            Step();
            Assert.That(Pitches(), Is.EqualTo(new[] { 48f, 72.5f }), "a pitch on the target or above it");
            ControlChannel pitched = Channel("pitched");
            ChannelFieldHandle copied = pitched.Schema.GetHandle("impulse");
            Assert.That(pitched.ActiveStrands.ToArray().Select(s => pitched.View(s).GetFloat(copied)), Has.Member(0.75f), "the other fields copied");
            Assert.That(_op.Defaulted, Is.Zero);
            w.End(a);
            w.End(b);
            Step();
            Assert.That(pitched.LiveCount, Is.Zero, "the ends follow");
        }

        [Test]
        public void ATargetWithNoPitchTakesTheDefaultAndIsCounted()
        {
            Rig(ChannelSchemas.TouchName, LinkPitchedSchemas.PitchedTouchName, fallback: 55f);
            InteractionEndpoint plain = Target("Plain volume", null, _root.transform);
            ControlChannel contacts = Channel("contacts");
            ChannelWriter w = contacts.CreateWriter(this);
            StreamId a = w.Begin();
            w.SetId(a, contacts.Schema.GetHandle("source"), InteractionEndpoint.IdOf(plain));
            StreamId b = w.Begin();
            Step();
            Assert.That(Pitches(), Is.EqualTo(new[] { 55f, 55f }), "no pitch on the target, and no target at all");
            Assert.That(_op.Defaulted, Is.EqualTo(2));
        }

        [Test]
        public void APitchedChannelOfTheWrongSchemaIsAProblemOfTheOperation()
        {
            Rig(ChannelSchemas.PointerName, ChannelSchemas.PointerName);
            Assert.That(string.Join("; ", _op.Problems), Does.Contain("pitch"));
        }
    }
}
