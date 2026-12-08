using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Sonosthesia.ProcGeo.Tests
{
    public sealed class Phase6BranchRenderingTests
    {
        [UnityTest]
        public IEnumerator BranchRendererPublishesTubesAndRunsDeformers()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            GameObject branchObject = new("Phase 6 Branch Rendering");
            ProceduralMeshRenderer renderer =
                branchObject.AddComponent<ProceduralMeshRenderer>();
            BranchGenerationSettings settings =
                BranchGenerationSettings.Default;
            settings.maximumDepth = 2;
            settings.meshCellSize = 0.09f;
            settings.branchesPerNode = 2;
            settings.minimumSamples = 3;
            settings.samplesPerUnitLength = 3;
            settings.maximumSamplesPerBranch = 10;
            settings.maximumBranches = 24;
            settings.maximumPathSamples = 128;
            renderer.SetBranchSettings(settings);

            GameObject turbulenceObject = new("Branch Turbulence");
            turbulenceObject.AddComponent<PathTurbulenceDeformer>().Target =
                renderer;
            GameObject attractorObject = new("Branch Attractor");
            attractorObject.transform.position = new Vector3(2f, 3f, 1f);
            PathAttractorDeformer attractor =
                attractorObject.AddComponent<PathAttractorDeformer>();
            attractor.Target = renderer;
            PathDebugOverlay overlay =
                branchObject.AddComponent<PathDebugOverlay>();
            overlay.Refresh();

            yield return null;
            yield return null;

            Assert.That(renderer.PathDeformation, Is.Not.Null);
            Assert.That(renderer.Resource, Is.Not.Null);
            Assert.That(renderer.Simulation, Is.Null, "Path-bound geometry does not allocate a simulation.");
            Assert.That(renderer.BranchCount, Is.EqualTo(7));
            Assert.That(renderer.PathDeformation.Paths.LivePositions.count,
                Is.EqualTo(renderer.PathSampleCount));
            Assert.That(
                branchObject.GetComponent<MeshFilter>().sharedMesh,
                Is.Not.Null);
            Assert.That(overlay.RestVisible, Is.True);

            Object.Destroy(branchObject);
            Object.Destroy(turbulenceObject);
            Object.Destroy(attractorObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator HostAllocatesStagesFromWhatTheGeneratorNeeds()
        {
            Assume.That(SystemInfo.supportsComputeShaders);
            GameObject hostObject = new("Stage Allocation");
            ProceduralMeshRenderer renderer = hostObject.AddComponent<ProceduralMeshRenderer>();
            Assert.That(renderer.GeneratorSettings, Is.TypeOf<IcosphereGeneratorSettings>());
            Assert.That(renderer.Simulation, Is.Not.Null);
            Assert.That(renderer.PathDeformation, Is.Null);

            renderer.SimulationEnabled = false;
            Assert.That(renderer.Simulation, Is.Null, "Disabled simulation allocates nothing.");

            ParametricGeometrySettings tube = ParametricGeometrySettings.Default;
            tube.uSegments = 32;
            tube.vSegments = 8;
            renderer.SetParametricSettings(ParametricGeometryType.HelixTube, tube);
            Assert.That(renderer.PathDeformation, Is.Not.Null);
            Assert.That(renderer.Simulation, Is.Null);
            Assert.That(renderer.PathSampleCount, Is.GreaterThan(0));
            Assert.That(renderer.BranchCount, Is.Zero);

            renderer.SetParametricSettings(ParametricGeometryType.Torus, tube);
            Assert.That(renderer.PathDeformation, Is.Null);

            BranchGenerationSettings branches = BranchGenerationSettings.Default;
            branches.maximumDepth = 1;
            branches.branchesPerNode = 2;
            renderer.SetBranchSettings(branches);
            Assert.That(renderer.PathDeformation, Is.Not.Null);
            Assert.That(renderer.BranchCount, Is.EqualTo(3));
            Assert.That(renderer.PathDeformation.Settings.maximumDisplacement, Is.EqualTo(1.5f));

            yield return null;
            Object.Destroy(hostObject);
            yield return null;
        }
    }
}
