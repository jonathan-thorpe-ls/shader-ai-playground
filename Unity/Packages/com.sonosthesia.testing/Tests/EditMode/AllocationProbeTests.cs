using System;
using System.IO;
using NUnit.Framework;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Testing.Tests
{
    /// <summary>The meter counts: without this, a zero-allocation test could pass on a broken counter.</summary>
    [NoAutoStaticsCleanup]
    public sealed class AllocationProbeTests
    {
        private static object s_kept;

        [Test]
        public void ADeliberateAllocationIsCounted()
        {
            Action allocate = () => s_kept = new int[1000];
            Assert.That(AllocationProbe.AllocatedBytes(allocate), Is.GreaterThanOrEqualTo(4000));
            Assert.That(AllocationProbe.SteadyAllocation(allocate), Is.GreaterThanOrEqualTo(4000), "code that allocates every time shows in every run");
            Assert.That(s_kept, Is.Not.Null);
        }

        [Test]
        public void NothingIsCountedWithoutAllocation()
        {
            int sum = 0;
            Action add = () => { for (int i = 0; i < 1000; i++) sum += i; };
            Assert.That(AllocationProbe.SteadyAllocation(add), Is.Zero);
            Assert.That(sum, Is.Positive);
        }

        [Test]
        public void ThePathsOfTheRepositoryExist()
        {
            Assert.That(Directory.Exists(Path.Combine(RepositoryPaths.Project, "Assets")), Is.True);
            Assert.That(File.Exists(Path.Combine(RepositoryPaths.Package("com.sonosthesia.testing"), "package.json")), Is.True);
            Assert.That(Directory.Exists(RepositoryPaths.InRepository("Link", "Specs")), Is.True);
        }
    }
}
