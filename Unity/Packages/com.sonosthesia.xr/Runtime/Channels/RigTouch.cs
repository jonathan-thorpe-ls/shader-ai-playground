using Sonosthesia.Channels.Interaction;
using Sonosthesia.Channels.XR;
using Sonosthesia.XR.Toolkit;
using Unity.XR.CoreUtils;
using UnityEngine;

namespace Sonosthesia.XR.Channels
{
    /// <summary>
    /// Makes the rig's controllers touch (Design §8): a sphere at each tip, moved by Control
    /// Channels' own <see cref="ControllerTouchActor"/>, on in <i>Perform</i> only.
    /// </summary>
    public static class RigTouch
    {
        /// <summary>The radius of what touches, in metres.</summary>
        public const float Radius = 0.01f;

        /// <summary>
        /// What a controller is to what it touches: those of the fingers in Virtual Instrument's
        /// scenes. The mass, in kilograms, gives a touch its momentum: with none it plays as softly as can be.
        /// </summary>
        public const float Sharpness = 0.5f, Hardness = 0.4f, Mass = 0.2f;

        public static GameObject Add(XROrigin rig)
        {
            GameObject root = new("Touch");
            root.transform.SetParent(rig.transform, false);
            GameObject actors = new("Actors");
            actors.transform.SetParent(root.transform, false);
            RigControllers controllers = root.AddComponent<RigControllers>();
            XRRigHand left = null, right = null;
            foreach (XRRigHand hand in rig.GetComponentsInChildren<XRRigHand>(true))
            {
                if (hand.Side == XRSide.Left) left = hand;
                else right = hand;
            }
            controllers.Configure(left, right);
            Actor(actors, controllers, HandSide.Left);
            Actor(actors, controllers, HandSide.Right);
            root.AddComponent<PerformOnly>().Configure(actors);
            return root;
        }

        private static void Actor(GameObject parent, RigControllers controllers, HandSide side)
        {
            GameObject o = new(side + " Touch");
            o.transform.SetParent(parent.transform, false);
            SphereCollider sphere = o.AddComponent<SphereCollider>();
            // A trigger: it moves nothing, and the rig's own rays pass through it.
            sphere.isTrigger = true;
            sphere.radius = Radius;
            TouchActor actor = o.AddComponent<TouchActor>();
            actor.Configure(sphere);
            o.AddComponent<ContactProfile>().Configure(Sharpness, Hardness, Mass);
            // Off until its controller is seen: it would touch at the origin.
            actor.enabled = false;
            o.AddComponent<ControllerTouchActor>().Configure(controllers, side);
        }
    }
}
