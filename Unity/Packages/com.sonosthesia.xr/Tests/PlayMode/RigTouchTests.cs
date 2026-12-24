using System.Collections;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.XR.Channels;
using UnityEngine;
using UnityEngine.TestTools;

namespace Sonosthesia.XR.Tests
{
    /// <summary>
    /// The rig as touch actors: a controller moved by a script touches a pad in <i>Perform</i>, and
    /// going to <i>Edit</i> ends the touch and lets nothing else begin.
    /// </summary>
    public sealed class RigTouchTests : RigFixture
    {
        private ControlChannelHub _hub;

        private IEnumerator SetUpPad()
        {
            _hub = Made(new GameObject("Hub")).AddComponent<ControlChannelHub>();
            _hub.Configure(ChannelClockMode.Game, true, new ChannelDeclaration("touch", ChannelSchemas.TouchName));
            GameObject pad = new("Pad");
            pad.transform.SetParent(_hub.transform, false);
            pad.transform.position = new Vector3(0.2f, 1.2f, 0.7f);
            BoxCollider box = pad.AddComponent<BoxCollider>();
            box.size = Vector3.one * 0.2f;
            box.isTrigger = true;
            pad.AddComponent<TouchSource>().Configure("touch", box, TouchDistanceMode.FromCentre);
            RigTouch.Add(Rig);
            yield return Frames(5);
        }

        private int Alive => _hub.TryGetChannel("touch", out ControlChannel channel) ? channel.LiveCount : -1;

        private IEnumerator MoveTipTo(Vector3 place)
        {
            Devices.MoveTo(XRSide.Right, new Pose(place - Vector3.forward * 0.05f, Quaternion.identity), 0.3f);
            yield return Arrive(8);
        }

        [UnityTest]
        public IEnumerator AControllerTouchesInPerformAndNotInEdit()
        {
            yield return SetUpPad();
            Vector3 inside = new(0.2f, 1.2f, 0.7f), outside = new(0.2f, 1.2f, 0.45f);
            Assert.AreEqual(0, Alive);
            yield return MoveTipTo(inside);
            Assert.AreEqual(1, Alive, "The controller's tip is in the pad.");
            Assert.IsTrue(Workspace.SetMode(XRMode.Edit));
            yield return Frames(8);
            Assert.AreEqual(0, Alive, "Going to Edit ends the touch.");
            yield return MoveTipTo(outside);
            yield return MoveTipTo(inside);
            Assert.AreEqual(0, Alive, "Nothing sounds in Edit.");
            Workspace.SetMode(XRMode.Perform);
            yield return MoveTipTo(outside);
            yield return MoveTipTo(inside);
            Assert.AreEqual(1, Alive);
            Devices.Track(XRSide.Right, false);
            yield return Frames(30);
            Assert.AreEqual(0, Alive, "A lost hand ends its touch.");
        }
    }
}
