using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Link.Tests
{
    /// <summary>
    /// Plan rule 3: <c>com.sonosthesia.link</c> refers only to <c>com.sonosthesia.midi</c>, and its
    /// core assembly to the MIDI core and no Unity type.
    /// </summary>
    public sealed class LinkDependencyTests
    {
        private const string Package = "com.sonosthesia.link";

        [Serializable]
        private class AssemblyDefinition
        {
            public string name;
            public string[] references;
            public bool noEngineReferences;
        }

        private static string Folder => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Packages", Package));

        private static bool IsAllowed(string assembly) =>
            assembly.StartsWith("Sonosthesia.Link", StringComparison.Ordinal) ||
            assembly == "Sonosthesia.Midi" || assembly == "Sonosthesia.Midi.Unity" ||
            !assembly.StartsWith("Sonosthesia", StringComparison.Ordinal) && !assembly.StartsWith("GUID:", StringComparison.Ordinal);

        private static string Resolve(string reference)
        {
            if (!reference.StartsWith("GUID:", StringComparison.Ordinal)) return reference;
            string path = AssetDatabase.GUIDToAssetPath(reference.Substring(5));
            return string.IsNullOrEmpty(path) || !File.Exists(path) ? reference : JsonUtility.FromJson<AssemblyDefinition>(File.ReadAllText(path)).name ?? reference;
        }

        [Test]
        public void ThePackageListsOnlyTheMidiCore()
        {
            string json = File.ReadAllText(Path.Combine(Folder, "package.json"));
            Match body = Regex.Match(json, "\"dependencies\"\\s*:\\s*\\{(?<body>[^}]*)\\}");
            string[] listed = body.Success
                ? Regex.Matches(body.Groups["body"].Value, "\"(?<name>[^\"]+)\"\\s*:").Cast<Match>().Select(m => m.Groups["name"].Value).ToArray()
                : Array.Empty<string>();
            Assert.That(listed, Is.EqualTo(new[] { "com.sonosthesia.midi" }));
        }

        [Test]
        public void EachAssemblyDefinitionRefersOnlyToLinkAndMidi()
        {
            int files = 0;
            foreach (string file in Directory.GetFiles(Folder, "*.asmdef", SearchOption.AllDirectories))
            {
                AssemblyDefinition d = JsonUtility.FromJson<AssemblyDefinition>(File.ReadAllText(file));
                string[] forbidden = (d.references ?? Array.Empty<string>()).Select(Resolve).Where(r => !IsAllowed(r)).ToArray();
                Assert.That(forbidden, Is.Empty, $"{file} refers to {string.Join(", ", forbidden)}.");
                files++;
            }
            Assert.That(files, Is.GreaterThanOrEqualTo(3));
        }

        [Test]
        public void TheCoreAssemblyRefersToTheMidiCoreAndNoUnityType()
        {
            AssemblyDefinition d = JsonUtility.FromJson<AssemblyDefinition>(File.ReadAllText(Path.Combine(Folder, "Runtime", "Core", "Sonosthesia.Link.asmdef")));
            Assert.That(d.references, Is.EqualTo(new[] { "Sonosthesia.Midi" }));
            Assert.That(d.noEngineReferences, Is.True);
            string[] referenced = typeof(LinkClient).Assembly.GetReferencedAssemblies().Select(a => a.Name).ToArray();
            Assert.That(referenced.Where(r => r.StartsWith("Unity", StringComparison.Ordinal)), Is.Empty);
            Assert.That(referenced.Where(r => r.StartsWith("Sonosthesia", StringComparison.Ordinal)), Is.SubsetOf(new[] { "Sonosthesia.Midi" }));
        }

        [Test]
        public void NoCompiledLinkAssemblyReferencesAnotherSection()
        {
            foreach (System.Reflection.Assembly a in new[] { typeof(LinkClient).Assembly, typeof(LinkConnection).Assembly, typeof(Sonosthesia.Link.UI.LinkHubPanel).Assembly })
            {
                string[] forbidden = a.GetReferencedAssemblies().Select(r => r.Name).Where(r => !IsAllowed(r)).ToArray();
                Assert.That(forbidden, Is.Empty, $"{a.GetName().Name} references {string.Join(", ", forbidden)}.");
            }
        }
    }
}
