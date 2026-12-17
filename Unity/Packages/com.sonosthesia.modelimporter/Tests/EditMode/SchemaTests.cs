using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Sonosthesia.ModelImporter.Format;
using Sonosthesia.ProcGeo;
using UnityEngine;

namespace Sonosthesia.ModelImporter.Tests
{
    /// <summary>
    /// The Blender package and this importer share one list of attribute ids,
    /// <c>Blender/sonosthesia_rgeo/schema.json</c>. These tests fail when the two
    /// sides drift apart.
    /// </summary>
    public sealed class SchemaTests
    {
        private static string SchemaPath =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Blender", "sonosthesia_rgeo", "schema.json"));

        private static JObject LoadSchema()
        {
            Assume.That(File.Exists(SchemaPath), $"The Blender package is not beside this project ({SchemaPath}).");
            return JObject.Parse(File.ReadAllText(SchemaPath));
        }

        [Test]
        public void ProfileMatchesTheReader()
        {
            Assert.That((int)LoadSchema()["profile"], Is.EqualTo(ModelReader.SupportedProfile));
        }

        [Test]
        public void ShapeRuleMatchesTheReader()
        {
            JObject shapes = (JObject)LoadSchema()["shapes"];
            Assert.That(shapes, Is.Not.Null);
            Assert.That((string)shapes["id_prefix"], Is.EqualTo(ModelReader.ShapeIdPrefix));
            Assert.That((string)shapes["file_prefix"], Is.EqualTo(ModelReader.ShapeFilePrefix));
            Assert.That((string)shapes["role"], Is.EqualTo(ModelRoles.Shape));
            Assert.That((string)shapes["domain"], Is.EqualTo("Vertex"));
            Assert.That((string)shapes["format"], Is.EqualTo("Float3"));
            Assert.That((string)shapes["kind"], Is.EqualTo("displacement"));
        }

        [Test]
        public void FrameworkIdsExistInAttributeIds()
        {
            HashSet<string> known = typeof(AttributeIds)
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .Select(field => ((AttributeId)field.GetValue(null)).Value)
                .ToHashSet();
            foreach (JProperty entry in ((JObject)LoadSchema()["attributes"]).Properties())
            {
                if ((bool?)entry.Value["framework"] == true)
                    Assert.That(known, Does.Contain(entry.Name), $"{entry.Name} is marked as a framework id.");
            }
        }

        [Test]
        public void EveryEntryUsesNamesTheImporterUnderstands()
        {
            string[] roles =
            {
                ModelRoles.PointId, ModelRoles.RegionId, ModelRoles.Mass, ModelRoles.DeformationWeight,
                ModelRoles.PathId, ModelRoles.PathParameter
            };
            foreach (JProperty entry in ((JObject)LoadSchema()["attributes"]).Properties())
            {
                string format = (string)entry.Value["format"];
                Assert.That(Enum.TryParse(format, out AttributeFormat _), Is.True, $"{entry.Name}: format {format}");
                string domain = (string)entry.Value["domain"];
                Assert.That(new[] { "Vertex", "Primitive", "Region" }, Does.Contain(domain), entry.Name);
                Assert.That(Enum.TryParse(domain, out AttributeDomain _), Is.True);
                string interpolation = (string)entry.Value["interpolation"] ?? "Smooth";
                Assert.That(Enum.TryParse(interpolation, out AttributeInterpolation _), Is.True, entry.Name);
                string role = (string)entry.Value["role"];
                if (role != null)
                    Assert.That(roles, Does.Contain(role), entry.Name);
                if (format is "Float3" or "Float4")
                    Assert.That(new[] { "direction", "position", "displacement", "data" }, Does.Contain((string)entry.Value["kind"]), entry.Name);
            }
        }
    }
}
