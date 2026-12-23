using NUnit.Framework;
using Sonosthesia.Testing;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>The hosts several fixtures start from.</summary>
    internal static class TestHosts
    {
        /// <summary>A generated icosphere of radius 1, with a dynamic colour channel <c>Glow</c> unless its width is 0.</summary>
        public static ProceduralMeshRenderer Sphere(OwnedObjects owned, string name, int frequency = 16, int glowWidth = 3, bool simulation = true)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            ProceduralMeshRenderer host = owned.Add(new GameObject(name)).AddComponent<ProceduralMeshRenderer>();
            host.SimulationEnabled = simulation;
            if (glowWidth > 0)
                host.SetDynamicChannels(new[] { new VertexChannelDeclaration("Glow", ChannelSlot.Color, 0, glowWidth) });
            host.SetGeneratorSettings(new IcosphereGeneratorSettings(frequency, 1f));
            Assert.That(host.IsGenerated, Is.True, host.GenerationError);
            return host;
        }
    }
}
