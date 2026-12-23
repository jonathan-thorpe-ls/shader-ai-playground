using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Link.Graph.Tests
{
    /// <summary>
    /// Plan §5.10: <c>com.sonosthesia.link.graph</c> depends on no package, and its core assembly
    /// refers to nothing, no Unity type either, so that it runs a graph anywhere.
    /// </summary>
    public sealed class LinkGraphDependencyTests
    {
        [Serializable]
        private class AssemblyDefinition
        {
            public string name;
            public string[] references;
            public bool noEngineReferences;
        }

        [Test]
        public void ThePackageListsTheChannelsCoreOnly()
        {
            string json = File.ReadAllText(Path.Combine(LinkGraphTestFiles.Package, "package.json"));
            Assert.That(Regex.IsMatch(json, "\"version\"\\s*:\\s*\"2\\.0\\.0\""), Is.True);
            Match body = Regex.Match(json, "\"dependencies\"\\s*:\\s*\\{(?<body>[^}]*)\\}");
            Assert.That(body.Success, Is.True);
            string[] listed = Regex.Matches(body.Groups["body"].Value, "\"(?<name>[^\"]+)\"\\s*:\\s*\"(?<version>[^\"]+)\"").Cast<Match>()
                .Select(m => $"{m.Groups["name"].Value} {m.Groups["version"].Value}").ToArray();
            Assert.That(listed, Is.EqualTo(new[] { "com.sonosthesia.channels 2.0.0" }));
        }

        [Test]
        public void TheChannelsAssemblyRefersToTheCoreAndTheChannelsCoreOnly()
        {
            AssemblyDefinition d = JsonUtility.FromJson<AssemblyDefinition>(File.ReadAllText(Path.Combine(LinkGraphTestFiles.Package, "Runtime", "Channels", "Sonosthesia.Link.Graph.Channels.asmdef")));
            Assert.That(d.references, Is.EquivalentTo(new[] { "Sonosthesia.Link.Graph", "Sonosthesia.Channels.Runtime" }));
            string[] referenced = typeof(LinkGraphMap).Assembly.GetReferencedAssemblies().Select(a => a.Name).Where(n => n.StartsWith("Sonosthesia", StringComparison.Ordinal)).ToArray();
            Assert.That(referenced, Is.SubsetOf(new[] { "Sonosthesia.Link.Graph", "Sonosthesia.Channels.Runtime" }), "no Link client: a scene runs a graph without one");
        }

        [Test]
        public void TheCoreAssemblyRefersToNothing()
        {
            AssemblyDefinition d = JsonUtility.FromJson<AssemblyDefinition>(File.ReadAllText(Path.Combine(LinkGraphTestFiles.Package, "Runtime", "Core", "Sonosthesia.Link.Graph.asmdef")));
            Assert.That(d.name, Is.EqualTo("Sonosthesia.Link.Graph"));
            Assert.That(d.references ?? Array.Empty<string>(), Is.Empty);
            Assert.That(d.noEngineReferences, Is.True);
            string[] referenced = typeof(LinkCompiledGraph).Assembly.GetReferencedAssemblies().Select(a => a.Name).ToArray();
            Assert.That(referenced.Where(r => r.StartsWith("Unity", StringComparison.Ordinal) || r.StartsWith("Sonosthesia", StringComparison.Ordinal)), Is.Empty,
                string.Join(", ", referenced));
        }
    }
}
