using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR;

namespace Sonosthesia.Channels.XR.Tests
{
    /// <summary>
    /// XR does not start with the application (plan rule 4, D6, M7): after entering Play Mode in a
    /// scene that does not ask for it, no XR display or input subsystem runs, no device is active,
    /// and XR Management neither initialises on start nor has a loader active.
    /// </summary>
    public sealed class XRNotStartedTests
    {
        [UnityTest]
        public IEnumerator XRIsNotRunningAfterEnteringPlayMode()
        {
            Scene scene = SceneManager.CreateScene("XR not asked for");
            SceneManager.SetActiveScene(scene);
            new GameObject("something").AddComponent<ScriptedHandProvider>();
            for (int i = 0; i < 10; i++)
                yield return null;

            Assert.That(Application.isPlaying, Is.True);
            Assert.That(XRSettings.isDeviceActive, Is.False, "no XR device is active");
            List<XRDisplaySubsystem> displays = new();
            SubsystemManager.GetSubsystems(displays);
            Assert.That(displays.TrueForAll(d => !d.running), Is.True, "no XR display runs");
            List<XRInputSubsystem> inputs = new();
            SubsystemManager.GetSubsystems(inputs);
            Assert.That(inputs.TrueForAll(d => !d.running), Is.True, "no XR input subsystem runs");
#if SONOSTHESIA_XR_MANAGEMENT
            UnityEngine.XR.Management.XRGeneralSettings general = UnityEngine.XR.Management.XRGeneralSettings.Instance;
            if (general != null)
            {
                Assert.That(general.InitManagerOnStart, Is.False, "XR Management does not initialise on start");
                Assert.That(general.Manager == null || general.Manager.activeLoader == null, Is.True, "no loader is active");
            }
#endif
            yield return SceneManager.UnloadSceneAsync(scene);
        }
    }
}
