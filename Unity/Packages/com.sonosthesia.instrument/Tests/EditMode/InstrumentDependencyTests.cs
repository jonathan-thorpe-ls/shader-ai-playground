using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Instrument.Tests
{
    /// <summary>
    /// The dependencies of Design §2 (plan rule 3, D3 as corrected at M0): the runtime assembly
    /// refers to the channels core, the interaction package and the sound engine, and to no other
    /// Sonosthesia assembly; the package depends on those three packages; no package of another
    /// section refers to this one.
    /// </summary>
    public sealed class InstrumentDependencyTests
    {
        private const string Package = "Packages/com.sonosthesia.instrument";

        [Serializable]
        private class AssemblyDefinition
        {
            public string name;
            public string[] references = Array.Empty<string>();
            public string[] includePlatforms = Array.Empty<string>();
            public bool noEngineReferences;
        }

        [Serializable]
        private class PackageManifest
        {
            public string name;
            public string version;
        }

        private static AssemblyDefinition Read(string path) => JsonUtility.FromJson<AssemblyDefinition>(File.ReadAllText(path));

        private static IEnumerable<string> Definitions(string folder) =>
            Directory.GetFiles(folder, "*.asmdef", SearchOption.AllDirectories);

        [Test]
        public void TheRuntimeAssemblyRefersToTheChannelsCoreTheInteractionPackageAndTheSoundEngineOnly()
        {
            AssemblyDefinition runtime = Read($"{Package}/Runtime/Sonosthesia.Instrument.asmdef");
            string[] sonosthesia = runtime.references.Where(r => r.StartsWith("Sonosthesia.", StringComparison.Ordinal)).OrderBy(r => r).ToArray();
            Assert.That(sonosthesia, Is.EqualTo(new[]
            {
                "Sonosthesia.Channels.Interaction.Runtime",
                "Sonosthesia.Channels.Runtime",
                "Sonosthesia.Sound.Dsp",
                "Sonosthesia.Sound.Engine",
                "Sonosthesia.Sound.Unity",
            }));
        }

        [Test]
        public void ThePitchAssemblyRefersToNothingNotEvenTheEngine()
        {
            AssemblyDefinition pitch = Read($"{Package}/Runtime/Pitch/Sonosthesia.Instrument.Pitch.asmdef");
            Assert.That(pitch.name, Is.EqualTo("Sonosthesia.Instrument.Pitch"));
            Assert.That(pitch.references, Is.Empty);
            Assert.That(pitch.noEngineReferences, Is.True);
        }

        [Test]
        public void TheLayoutAssemblyRefersToThePitchAssemblyTheChannelsCoreAndTheInteractionPackageOnly()
        {
            AssemblyDefinition layout = Read($"{Package}/Runtime/Layout/Sonosthesia.Instrument.Layout.asmdef");
            string[] sonosthesia = layout.references.Where(r => r.StartsWith("Sonosthesia.", StringComparison.Ordinal)).OrderBy(r => r).ToArray();
            Assert.That(sonosthesia, Is.EqualTo(new[]
            {
                "Sonosthesia.Channels.Interaction.Runtime",
                "Sonosthesia.Channels.Runtime",
                "Sonosthesia.Instrument.Pitch",
            }));
        }

        [Test]
        public void TheGesturesAndTheLayoutDoNotReferToEachOtherAndNoLayoutAssemblyToSoundLinkOrMidi()
        {
            AssemblyDefinition gestures = Read($"{Package}/Runtime/Sonosthesia.Instrument.asmdef");
            Assert.That(gestures.references.Where(r => r.StartsWith("Sonosthesia.Instrument", StringComparison.Ordinal)), Is.Empty);
            foreach (string path in Definitions(Package))
            {
                AssemblyDefinition definition = Read(path);
                if (!definition.name.StartsWith("Sonosthesia.Instrument.Layout", StringComparison.Ordinal) &&
                    !definition.name.StartsWith("Sonosthesia.Instrument.Pitch", StringComparison.Ordinal)) continue;
                foreach (string reference in definition.references)
                {
                    Assert.That(reference, Is.Not.EqualTo("Sonosthesia.Instrument"), $"{path}: the gestures");
                    Assert.That(reference, Does.Not.StartWith("Sonosthesia.Instrument.Tests"), path);
                    Assert.That(reference, Does.Not.StartWith("Sonosthesia.Sound").And.Not.StartWith("Sonosthesia.Link").And.Not.StartWith("Sonosthesia.Midi"), path);
                }
            }
        }

        [Test]
        public void NoPitchOrLayoutLogicIsInAnEditorAssemblyThatARuntimeAssemblyNeeds()
        {
            // Rule 4: the runtime assemblies of the package refer to no Editor assembly.
            foreach (string path in Definitions($"{Package}/Runtime"))
            {
                AssemblyDefinition definition = Read(path);
                Assert.That(definition.includePlatforms, Is.Empty, $"{path} is a runtime assembly");
                Assert.That(definition.references.Where(r => r.EndsWith(".Editor", StringComparison.Ordinal)), Is.Empty, path);
            }
        }

        [Test]
        public void ThePackageDependsOnTheChannelsTheInteractionAndTheSoundPackages()
        {
            string text = File.ReadAllText($"{Package}/package.json");
            PackageManifest manifest = JsonUtility.FromJson<PackageManifest>(text);
            Assert.That(manifest.name, Is.EqualTo("com.sonosthesia.instrument"));
            Assert.That(manifest.version, Is.EqualTo("2.0.0"), "one version for all");
            string dependencies = text.Substring(text.IndexOf("\"dependencies\"", StringComparison.Ordinal));
            string[] named = dependencies.Split('"').Where(s => s.StartsWith("com.sonosthesia.", StringComparison.Ordinal)).OrderBy(s => s).ToArray();
            Assert.That(named, Is.EqualTo(new[] { "com.sonosthesia.channels", "com.sonosthesia.channels.interaction", "com.sonosthesia.sound" }));
            Assert.That(dependencies, Does.Not.Contain("\"1."), "every dependency at 2.0.0");
        }

        [Test]
        public void NoPackageOfAnotherSectionRefersToThisOne()
        {
            foreach (string folder in Directory.GetDirectories("Packages", "com.sonosthesia.*"))
            {
                if (Path.GetFileName(folder) == "com.sonosthesia.instrument") continue;
                foreach (string path in Definitions(folder))
                {
                    AssemblyDefinition definition = Read(path);
                    Assert.That(definition.references.Where(r => r.StartsWith("Sonosthesia.Instrument", StringComparison.Ordinal)), Is.Empty, path);
                }
                string manifest = Path.Combine(folder, "package.json");
                if (File.Exists(manifest))
                    Assert.That(File.ReadAllText(manifest), Does.Not.Contain("com.sonosthesia.instrument"), manifest);
            }
        }

        [Test]
        public void TheEditorAndTestAssembliesReferToNoOtherSection()
        {
            string[] allowed = { "Sonosthesia.Instrument", "Sonosthesia.Channels.", "Sonosthesia.Sound." };
            foreach (string path in Definitions(Package))
            {
                AssemblyDefinition definition = Read(path);
                foreach (string reference in definition.references.Where(r => r.StartsWith("Sonosthesia.", StringComparison.Ordinal)))
                    Assert.That(allowed.Any(a => reference.StartsWith(a, StringComparison.Ordinal)), Is.True, $"{path}: {reference}");
            }
        }
    }
}
