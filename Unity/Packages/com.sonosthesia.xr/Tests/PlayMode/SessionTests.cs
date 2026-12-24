using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Sonosthesia.XR.Toolkit;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.TestTools;
using UnityEngine.XR.Management;

namespace Sonosthesia.XR.Tests
{
    /// <summary>
    /// The session starts a headset only when asked, and stops what it started.
    /// <b>A stand-in answers for the runtime</b>: this says nothing about a real headset.
    /// </summary>
    public sealed class SessionTests
    {
        private StandInLoader _loader;
        private XRManagerSettings _manager;
        private GameObject _simulated;
        private XRSession _session;

        [SetUp]
        public void SetUp()
        {
            _loader = ScriptableObject.CreateInstance<StandInLoader>();
            _loader.Answers = true;
            _manager = ScriptableObject.CreateInstance<XRManagerSettings>();
            _manager.automaticLoading = false;
            _manager.automaticRunning = false;
            _simulated = new GameObject("Simulated");
            _session = new GameObject("XR Session").AddComponent<XRSession>();
            _session.Configure(_simulated);
            _session.Manager = _manager;
        }

        [TearDown]
        public void TearDown()
        {
            if (_session != null) Object.DestroyImmediate(_session.gameObject);
            Object.DestroyImmediate(_simulated);
            Object.DestroyImmediate(_manager);
            Object.DestroyImmediate(_loader);
        }

        /// <summary>Put in by its field: XR Management takes no new loader while a scene plays.</summary>
        private void GiveTheLoader()
        {
            FieldInfo loaders = typeof(XRManagerSettings).GetField("m_Loaders", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(loaders, "the field of XR Management that holds the loaders");
            loaders.SetValue(_manager, new List<XRLoader> { _loader });
            Assert.AreEqual(1, _manager.activeLoaders.Count, "the stand-in is taken");
        }

        [UnityTest]
        public IEnumerator NothingStartsUntilItIsAsked()
        {
            GiveTheLoader();
            for (int i = 0; i < 5; i++) yield return null;
            Assert.AreEqual(0, _loader.Initialized);
            Assert.AreEqual(XRSessionState.Simulated, _session.State);
        }

        [UnityTest]
        public IEnumerator AHeadsetTakesThePlaceOfTheSimulationAndGivesItBack()
        {
            GiveTheLoader();
            _session.StartHeadset();
            for (int i = 0; i < 3; i++) yield return null;
            Assert.AreEqual(XRSessionState.Headset, _session.State);
            Assert.AreEqual(1, _loader.Started);
            Assert.IsFalse(_simulated.activeSelf);

            _session.StopHeadset();
            Assert.AreEqual(XRSessionState.Simulated, _session.State);
            Assert.AreEqual(1, _loader.Deinitialized);
            Assert.IsNull(_manager.activeLoader);
            Assert.IsTrue(_simulated.activeSelf);
        }

        /// <summary>
        /// The Toolkit's origin asks for its floor when a scene starts, which is before the headset is
        /// started here, and a runtime that has none makes it give up asking. What is asked again is
        /// all that shows without a runtime: that the head is then at its height is for a headset to say.
        /// </summary>
        [UnityTest]
        public IEnumerator TheFloorIsAskedForAtEachStart()
        {
            GiveTheLoader();
            GameObject rig = new("Rig");
            rig.SetActive(false);
            GameObject offset = new("Offset");
            offset.transform.SetParent(rig.transform, false);
            Camera head = new GameObject("Head").AddComponent<Camera>();
            head.transform.SetParent(offset.transform, false);
            head.gameObject.AddComponent<TrackedPoseDriver>();
            XROrigin origin = rig.AddComponent<XROrigin>();
            origin.Origin = rig;
            origin.CameraFloorOffsetObject = offset;
            origin.Camera = head;
            origin.CameraYOffset = 1.6f;
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
            rig.SetActive(true);
            try
            {
                for (int start = 0; start < 2; start++)
                {
                    _session.StartHeadset();
                    for (int i = 0; i < 3; i++) yield return null;
                    Assert.AreEqual(XRSessionState.Headset, _session.State);
                    Assert.AreEqual(XROrigin.TrackingOriginMode.Floor, origin.RequestedTrackingOriginMode, $"start {start + 1}");
                    // As the origin does itself when the runtime has no floor.
                    origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.NotSpecified;
                    offset.transform.localPosition = Vector3.zero;
                    _session.StopHeadset();
                    Assert.AreEqual(1.6f, offset.transform.localPosition.y, 1e-5f, "The simulated head has its height again.");
                }
            }
            finally
            {
                Object.DestroyImmediate(rig);
            }
        }

        [UnityTest]
        public IEnumerator ASceneThatEndsStopsTheHeadset([Values(0, 1, 3)] int frames)
        {
            GiveTheLoader();
            _session.StartHeadset();
            for (int i = 0; i < frames; i++) yield return null;
            Object.DestroyImmediate(_session.gameObject);
            yield return null;
            Assert.AreEqual(1, _loader.Initialized);
            Assert.AreEqual(1, _loader.Deinitialized, "what was begun is stopped");
            Assert.IsNull(_manager.activeLoader);
        }

        [UnityTest]
        public IEnumerator AHeadsetThatDoesNotAnswerLeavesTheSimulationAndSaysWhy()
        {
            _loader.Answers = false;
            GiveTheLoader();
            LogAssert.Expect(LogType.Warning, new Regex("No headset answered"));
            _session.StartHeadset();
            for (int i = 0; i < 4; i++) yield return null;
            Assert.AreEqual(XRSessionState.Simulated, _session.State);
            StringAssert.Contains("No headset answered", _session.Problem);
            Assert.IsTrue(_simulated.activeSelf);
            Object.DestroyImmediate(_session.gameObject);
            Assert.AreEqual(0, _loader.Deinitialized, "nothing had been started");
        }

        [UnityTest]
        public IEnumerator WhatSomethingElseStartedIsLeftToIt()
        {
            GiveTheLoader();
            yield return _manager.InitializeLoader();
            LogAssert.Expect(LogType.Warning, new Regex("started by something else"));
            _session.StartHeadset();
            yield return null;
            Object.DestroyImmediate(_session.gameObject);
            Assert.AreEqual(0, _loader.Deinitialized);
            Assert.AreSame(_loader, _manager.activeLoader);
            _manager.DeinitializeLoader();
        }
    }
}
