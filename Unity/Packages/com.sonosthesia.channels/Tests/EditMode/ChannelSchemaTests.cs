using System;
using NUnit.Framework;

namespace Sonosthesia.Channels.Tests
{
    public sealed class ChannelSchemaTests
    {
        [Test]
        public void FieldsArePlacedInOrderWithTheirWidths()
        {
            ChannelSchema schema = ChannelSchema.Create("test",
                ChannelFieldDefinition.Fixed("pitch"),
                ChannelFieldDefinition.Changing("where", ChannelFieldType.Vector3),
                ChannelFieldDefinition.Changing("turn", ChannelFieldType.Quaternion),
                ChannelFieldDefinition.Final("tint", ChannelFieldType.Color),
                ChannelFieldDefinition.Fixed("who", ChannelFieldType.Id),
                ChannelFieldDefinition.Changing("uv", ChannelFieldType.Vector2));
            Assert.That(schema.FieldCount, Is.EqualTo(6));
            Assert.That(schema.Width, Is.EqualTo(1 + 3 + 4 + 4 + 1 + 2));
            Assert.That(schema.GetHandle("where").Offset, Is.EqualTo(1));
            Assert.That(schema.GetHandle("turn").Offset, Is.EqualTo(4));
            Assert.That(schema.GetHandle("tint").Offset, Is.EqualTo(8));
            Assert.That(schema.GetHandle("who").Offset, Is.EqualTo(12));
            Assert.That(schema.GetHandle("uv").Offset, Is.EqualTo(13));
            Assert.That(schema.GetHandle("tint").Mode, Is.EqualTo(ChannelFieldMode.Final));
            Assert.That(schema.GetHandle("missing").IsValid, Is.False);
            Assert.That(default(ChannelFieldHandle).IsValid, Is.False);
            Assert.That(schema.TryGetHandle("pitch", ChannelFieldType.Vector3, out _), Is.False, "Wrong type.");
            Assert.That(schema.TryGetHandle("pitch", ChannelFieldType.Float, out _), Is.True);
        }

        [TestCase("gate")]
        [TestCase("age")]
        [TestCase("begun")]
        [TestCase("count")]
        [TestCase("refused")]
        public void ReservedNamesAreRefused(string name)
        {
            Assert.That(ChannelSchema.TryCreate("test", new[] { ChannelFieldDefinition.Changing(name) }, out _, out string error), Is.False);
            Assert.That(error, Does.Contain("reserved"));
        }

        [TestCase("")]
        [TestCase("2fast")]
        [TestCase("a.b")]
        [TestCase("with space")]
        public void InvalidNamesAreRefused(string name)
        {
            Assert.That(ChannelSchema.TryCreate("test", new[] { ChannelFieldDefinition.Changing(name) }, out _, out string error), Is.False);
            Assert.That(error, Does.Contain("not a valid field name"));
        }

        [Test]
        public void DuplicateNamesAreRefused()
        {
            Assert.That(ChannelSchema.TryCreate("test",
                new[] { ChannelFieldDefinition.Changing("level"), ChannelFieldDefinition.Fixed("level") },
                out _, out string error), Is.False);
            Assert.That(error, Does.Contain("twice"));
        }

        [Test]
        public void AnUnknownTypeIsRefused()
        {
            Assert.That(ChannelSchema.TryCreate("test",
                new[] { new ChannelFieldDefinition("level", (ChannelFieldType)42, ChannelFieldMode.Changing) },
                out _, out string error), Is.False);
            Assert.That(error, Does.Contain("unknown type"));
            Assert.Throws<ArgumentException>(() => ChannelSchema.Create("test", ChannelFieldDefinition.Changing("end")));
        }

        [Test]
        public void TheTextOfAddedFieldsParses()
        {
            ChannelSchema extended = ChannelSchema.Extend(ChannelSchemas.Pointer, "level, hue:color, key:float:fixed velocity:final");
            Assert.That(extended.FieldCount, Is.EqualTo(ChannelSchemas.Pointer.FieldCount + 4));
            Assert.That(extended.GetHandle("level").Type, Is.EqualTo(ChannelFieldType.Float));
            Assert.That(extended.GetHandle("level").Mode, Is.EqualTo(ChannelFieldMode.Changing));
            Assert.That(extended.GetHandle("hue").Type, Is.EqualTo(ChannelFieldType.Color));
            Assert.That(extended.GetHandle("key").Mode, Is.EqualTo(ChannelFieldMode.Fixed));
            Assert.That(extended.GetHandle("velocity").Mode, Is.EqualTo(ChannelFieldMode.Final));
            Assert.That(extended.Width, Is.EqualTo(ChannelSchemas.Pointer.Width + 1 + 4 + 1 + 1));

            // The fields of the base keep their places, so the base's handles are valid on the extension.
            Assert.That(extended.GetHandle("world"), Is.EqualTo(ChannelSchemas.Pointer.GetHandle("world")));
            Assert.That(ChannelSchema.Extend(ChannelSchemas.Pointer, "  "), Is.SameAs(ChannelSchemas.Pointer));
        }

        [TestCase("level:banana", "not a type")]
        [TestCase("level:float:float", "given twice")]
        [TestCase("age", "reserved")]
        [TestCase("2x", "not a valid field name")]
        [TestCase("level, level", "given twice")]
        [TestCase("world:vector3", "already a field")]
        public void TextThatDoesNotParseIsReported(string text, string expected)
        {
            Assert.That(ChannelSchema.TryExtend(ChannelSchemas.Pointer, text, out _, out string error), Is.False);
            Assert.That(error, Does.Contain(expected));
        }

        [Test]
        public void TheRegistryHasTheStandardSchemasAndRefusesAClash()
        {
            Assert.That(ChannelSchemas.TryGet("pointer", out ChannelSchema pointer), Is.True);
            Assert.That(pointer.GetHandle("startWorld").Mode, Is.EqualTo(ChannelFieldMode.Fixed));
            Assert.That(ChannelSchemas.TryGet("collision", out ChannelSchema collision), Is.True);
            Assert.That(collision.GetHandle("relativeVelocity").Type, Is.EqualTo(ChannelFieldType.Vector3));
            Assert.That(ChannelSchemas.TryGet("empty", out ChannelSchema empty), Is.True);
            Assert.That(empty.FieldCount, Is.Zero);
            Assert.That(ChannelSchemas.TryGet("nothing-of-the-sort", out _), Is.False);

            ChannelSchema clash = ChannelSchema.Create("pointer", ChannelFieldDefinition.Changing("x"));
            Assert.That(ChannelSchemas.Register(clash, out string error), Is.False);
            Assert.That(error, Does.Contain("already registered"));
            Assert.That(ChannelSchemas.Register(ChannelSchemas.Pointer, out _), Is.True, "The same schema again is accepted.");

            // The registry outlives a test run (no domain reload between runs): a name of its own each run.
            string ownName = "test-schema-registry-" + System.Guid.NewGuid().ToString("N");
            ChannelSchema own = ChannelSchema.Create(ownName, ChannelFieldDefinition.Fixed("pitch"));
            Assert.That(ChannelSchemas.Register(own, out _), Is.True);
            Assert.That(ChannelSchemas.TryGet(ownName, out ChannelSchema found), Is.True);
            Assert.That(found, Is.SameAs(own));
        }

        [TestCase("pad", true)]
        [TestCase("pad-2_b", true)]
        [TestCase("pad.x", false)]
        [TestCase("", false)]
        [TestCase("a b", false)]
        public void ChannelNames(string name, bool valid)
        {
            Assert.That(ChannelSchema.IsValidChannelName(name), Is.EqualTo(valid));
        }

        /// <summary>Phase 7 (D5, plan §5.2): each pitched schema is its plain schema, field for field, then a fixed float <c>pitch</c>.</summary>
        [TestCase(ChannelSchemas.PitchedPointerName, ChannelSchemas.PointerName)]
        [TestCase(ChannelSchemas.PitchedCollisionName, ChannelSchemas.CollisionName)]
        [TestCase(ChannelSchemas.PitchedTouchName, ChannelSchemas.TouchName)]
        public void APitchedSchemaIsItsPlainSchemaWithAFixedPitchLast(string pitchedName, string plainName)
        {
            Assert.That(ChannelSchemas.TryGet(pitchedName, out ChannelSchema pitched), Is.True, "registered from the start");
            Assert.That(ChannelSchemas.TryGet(plainName, out ChannelSchema plain), Is.True);
            Assert.That(ChannelSchemas.PitchedOf(plainName), Is.SameAs(pitched));
            Assert.That(pitched.FieldCount, Is.EqualTo(plain.FieldCount + 1));
            for (int i = 0; i < plain.FieldCount; i++)
            {
                Assert.That(pitched[i].ToString(), Is.EqualTo(plain[i].ToString()), $"{pitchedName}: field {i}");
                Assert.That(pitched[i].Offset, Is.EqualTo(plain[i].Offset), $"{pitchedName}: field {i} keeps its place in the row");
            }
            ChannelField pitch = pitched[plain.FieldCount];
            Assert.That(pitch.Name, Is.EqualTo(ChannelSchemas.PitchedFields.Pitch));
            Assert.That(pitch.Type, Is.EqualTo(ChannelFieldType.Float));
            Assert.That(pitch.Mode, Is.EqualTo(ChannelFieldMode.Fixed));
            Assert.That(pitched.Width, Is.EqualTo(plain.Width + 1));
            Assert.That(plain.HasField(ChannelSchemas.PitchedFields.Pitch), Is.False, "the plain schema is unchanged");
            Assert.That(ChannelSchemas.Register(ChannelSchemas.Pitched(pitchedName, plain), out string error), Is.False,
                "a second schema of the name is refused");
            Assert.That(error, Does.Contain(pitchedName));
        }

        [Test]
        public void OnlyTheContactSchemasHaveAPitchedSchema()
        {
            Assert.That(ChannelSchemas.PitchedOf(ChannelSchemas.EmptyName), Is.Null);
            Assert.That(ChannelSchemas.PitchedOf("note"), Is.Null);
            Assert.That(ChannelSchemas.PitchedOf(null), Is.Null);
            Assert.Throws<ArgumentException>(() => ChannelSchemas.Pitched("twice", ChannelSchemas.PitchedTouch),
                "a schema that has a pitch already");
        }
    }
}
