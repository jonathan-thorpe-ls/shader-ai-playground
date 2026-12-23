using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor.PackageManager;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// What C# and HLSL must agree on, read from the shader files: the size and the field offsets
    /// of each struct written on both sides, the constants spelled on both sides; and the rule that
    /// a function that returns a value has one <c>return</c> (Metal, Design §11).
    /// </summary>
    public sealed class ShaderContractTests
    {
        private static string PackageRoot =>
            PackageInfo.FindForAssembly(typeof(HostBoundComponent).Assembly).resolvedPath;

        private static string[] ShaderFiles()
        {
            string[] extensions = { ".compute", ".hlsl", ".shader" };
            return Directory.GetFiles(PackageRoot, "*.*", SearchOption.AllDirectories)
                .Where(f => extensions.Contains(Path.GetExtension(f))).OrderBy(f => f).ToArray();
        }

        private static string File_(string name) => ShaderFiles().Single(f => Path.GetFileName(f) == name);

        /// <summary>The text with its comments blanked, line breaks kept so that line numbers hold.</summary>
        private static string WithoutComments(string text) =>
            Regex.Replace(text, @"//[^\n]*|/\*.*?\*/", m => Regex.Replace(m.Value, @"[^\n]", " "), RegexOptions.Singleline);

        private static string Source(string name) => WithoutComments(File.ReadAllText(File_(name)));

        // ---- Structs -------------------------------------------------------------------

        private readonly struct Field
        {
            public readonly string Name;
            public readonly int Offset;

            public Field(string name, int offset)
            {
                Name = name;
                Offset = offset;
            }
        }

        private static List<Field> HlslFields(string file, string structName, out int size)
        {
            Match body = Regex.Match(Source(file), $@"\bstruct\s+{structName}\s*\{{(?<body>[^}}]*)\}}");
            Assert.That(body.Success, Is.True, $"{file} declares no struct {structName}");
            List<Field> fields = new();
            size = 0;
            foreach (string declaration in body.Groups["body"].Value.Split(';').Select(d => d.Trim()).Where(d => d.Length > 0))
            {
                Match field = Regex.Match(declaration, @"^(?<type>float|uint|int)(?<width>[2-4])?\s+(?<names>[\w\s,]+)$");
                Assert.That(field.Success, Is.True, $"{structName}: '{declaration}' is not a field this test reads");
                int width = field.Groups["width"].Success ? int.Parse(field.Groups["width"].Value) : 1;
                foreach (string name in field.Groups["names"].Value.Split(','))
                {
                    fields.Add(new Field(name.Trim(), size));
                    size += 4 * width;
                }
            }
            return fields;
        }

        private static string Plain(string name) => name.Replace("_", string.Empty).ToLowerInvariant();

        /// <summary>The same size, and each HLSL field at the offset of the C# field of its name.</summary>
        private static void AssertTwin(Type type, string file, string structName, int expected, Dictionary<string, string> renamed = null)
        {
            List<Field> hlsl = HlslFields(file, structName, out int size);
            Assert.That(size, Is.EqualTo(expected), $"{structName} in {file}");
            Assert.That(Marshal.SizeOf(type), Is.EqualTo(expected), type.Name);
            Dictionary<string, int> managed = type
                .GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                .ToDictionary(f => Plain(f.Name), f => (int)Marshal.OffsetOf(type, f.Name));
            foreach (Field field in hlsl)
            {
                string name = renamed != null && renamed.TryGetValue(field.Name, out string other) ? other : field.Name;
                Assert.That(managed.ContainsKey(Plain(name)), Is.True, $"{type.Name} has no field for {structName}.{field.Name}");
                Assert.That(managed[Plain(name)], Is.EqualTo(field.Offset), $"the offset of {structName}.{field.Name}");
            }
        }

        [Test]
        public void TheContactStructsMatch()
        {
            AssertTwin(typeof(ContactStage.SphereProperties), "Contact.compute", "SphereProperties", 64);
            AssertTwin(typeof(ContactStage.SphereSet), "Contact.compute", "SphereSet", 48);
            AssertTwin(typeof(ContactStage.SphereState), "Contact.compute", "SphereState", 80);
            AssertTwin(typeof(ContactStage.TouchRecord), "Contact.compute", "TouchRecord", 80);
        }

        [Test]
        public void TheStrikeRecordMatches() =>
            AssertTwin(typeof(SurfaceWaveStage.StrikeRecord), "SurfaceWave.hlsl", "PG_StrikeRecord", SurfaceWaveStage.StrikeRecordStride,
                new Dictionary<string, string> { { "vertices", "VertexA" } });

        [Test]
        public void TheDeformationEventMatches() =>
            AssertTwin(typeof(DeformationEventRecord), "EventFields.compute", "DeformationEvent", 76);

        [Test]
        public void ThePathRecordMatches() =>
            AssertTwin(typeof(PathRecord), "PathSet.hlsl", "PathHeader", 32);

        [TestCase("Validate.compute")]
        [TestCase("Icosphere.compute")]
        public void TheGeometryHeaderMatches(string file) =>
            AssertTwin(typeof(GeometryHeader), file, "GeometryHeader", GeometryResource.HeaderStride);

        [Test]
        public void TheValidationResultMatches()
        {
            HlslFields("Validate.compute", "ValidationResult", out int size);
            Assert.That(size, Is.EqualTo(GeometryResource.ValidationResultStride));
        }

        // ---- Constants -----------------------------------------------------------------

        private static uint Constant(string file, string name)
        {
            Match match = Regex.Match(Source(file), $@"static\s+const\s+u?int\s+{name}\s*=\s*(?<value>[^;]+);");
            Assert.That(match.Success, Is.True, $"{file} declares no constant {name}");
            string value = match.Groups["value"].Value.Trim();
            Match mask = Regex.Match(value, @"^\(1u\s*<<\s*(?<bits>\d+)\)\s*-\s*1u$");
            if (mask.Success) return (1u << int.Parse(mask.Groups["bits"].Value)) - 1u;
            value = value.TrimEnd('u');
            return value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? Convert.ToUInt32(value.Substring(2), 16) : uint.Parse(value);
        }

        [Test]
        public void TheContactConstantsMatch()
        {
            Assert.That(Constant("ContactGeometry.hlsl", "PG_CONTACT_TRIANGLE_MASK"), Is.EqualTo((uint)ContactStage.MaximumTriangles - 1u));
            Assert.That(1u << (int)Constant("ContactGeometry.hlsl", "PG_CONTACT_TRIANGLE_BITS"), Is.EqualTo((uint)ContactStage.MaximumTriangles));

            Assert.That(Constant("Contact.compute", "FLAG_IN_CONTACT"), Is.EqualTo(ContactStage.FlagInContact));
            Assert.That(Constant("Contact.compute", "FLAG_SIDE_KNOWN"), Is.EqualTo(ContactStage.FlagSideKnown));
            Assert.That(Constant("Contact.compute", "FLAG_SIDE_NEGATIVE"), Is.EqualTo(ContactStage.FlagSideNegative));
            Assert.That(Constant("Contact.compute", "FLAG_HAS_SURFACE"), Is.EqualTo(ContactStage.FlagHasSurface));
            Assert.That(Constant("Contact.compute", "FLAG_RESTING"), Is.EqualTo(ContactStage.FlagResting));

            Assert.That(Constant("Contact.compute", "KIND_FREE"), Is.EqualTo((uint)ContactSphereKind.Free));
            Assert.That(Constant("Contact.compute", "KIND_DRIVEN"), Is.EqualTo((uint)ContactSphereKind.Driven));

            Assert.That(Constant("Contact.compute", "TOUCH_CLEAR"), Is.EqualTo((uint)ContactTouchState.Clear));
            Assert.That(Constant("Contact.compute", "TOUCH_IN_CONTACT"), Is.EqualTo((uint)ContactTouchState.InContact));
            Assert.That(Constant("Contact.compute", "TOUCH_RESTING"), Is.EqualTo((uint)ContactTouchState.Resting));
            uint mask = Constant("Contact.compute", "TOUCH_TRIANGLE_MASK");
            ContactStage.TouchRecord touch = new() { TriangleState = 0xFFFFFFFFu };
            Assert.That((uint)touch.Triangle, Is.EqualTo(mask));
        }

        /// <summary>The live vertex is a position and a normal: the tests read it as six floats.</summary>
        [Test]
        public void TheVertexStrides()
        {
            Assert.That(Constant("VertexLayout.hlsl", "PG_DYNAMIC_VERTEX_STRIDE"), Is.EqualTo(6u * sizeof(float)));
            Assert.That(Constant("VertexLayout.hlsl", "PG_STATIC_VERTEX_STRIDE"), Is.EqualTo(6u * sizeof(float)));
            Assert.That(Constant("VertexLayout.hlsl", "PG_TRIANGLE_STRIDE"), Is.EqualTo(3u * sizeof(uint)));
        }

        // ---- Metal ---------------------------------------------------------------------

        private const string FunctionPattern =
            @"(?<![\w.])(?<type>(?:float|half|int|uint|bool)(?:[2-4](?:x[2-4])?)?|[A-Z]\w*)\s+(?<name>\w+)\s*\([^;{}]*\)\s*(?::\s*\w+\s*)?\{";

        /// <summary>The functions that return a value and hold other than one <c>return</c>, as "name (count)".</summary>
        private static List<string> SeveralReturns(string source)
        {
            string text = WithoutComments(source);
            List<string> found = new();
            foreach (Match function in Regex.Matches(text, FunctionPattern))
            {
                int depth = 1, at = function.Index + function.Length;
                int start = at;
                while (at < text.Length && depth > 0)
                {
                    if (text[at] == '{') depth++;
                    else if (text[at] == '}') depth--;
                    at++;
                }
                int returns = Regex.Matches(text.Substring(start, at - start), @"\breturn\b").Count;
                if (returns != 1) found.Add($"{function.Groups["name"].Value} ({returns})");
            }
            return found;
        }

        [Test]
        public void TheCheckSeesASecondReturn()
        {
            Assert.That(SeveralReturns("float F(float x)\n{\n    if (x > 0) { return 1; }\n    return 0; // return\n}"), Is.EqualTo(new[] { "F (2)" }));
            Assert.That(SeveralReturns("float F(float x)\n{\n    return x;\n}\nvoid G()\n{\n    if (a) return;\n    return;\n}"), Is.Empty);
        }

        [Test]
        public void AFunctionThatReturnsAValueHasOneReturn()
        {
            string[] files = ShaderFiles();
            Assert.That(files.Length, Is.GreaterThan(30));
            List<string> found = files.SelectMany(f => SeveralReturns(File.ReadAllText(f)).Select(s => $"{Path.GetFileName(f)}: {s}")).ToList();
            Assert.That(found, Is.Empty, string.Join("\n", found));
        }
    }
}
