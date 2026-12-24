using UnityEngine.XR.Management;

namespace Sonosthesia.XR.Tests
{
    /// <summary>A headset's runtime that is none: it answers or not, and counts what it is asked.</summary>
    public sealed class StandInLoader : XRLoader
    {
        public bool Answers;
        public int Initialized, Started, Stopped, Deinitialized;

        public override bool Initialize()
        {
            Initialized++;
            return Answers;
        }

        public override bool Start()
        {
            Started++;
            return true;
        }

        public override bool Stop()
        {
            Stopped++;
            return true;
        }

        public override bool Deinitialize()
        {
            Deinitialized++;
            return true;
        }

        public override T GetLoadedSubsystem<T>() => null;
    }
}
