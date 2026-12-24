using System;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;
using Object = UnityEngine.Object;

namespace Sonosthesia.XR.Toolkit
{
    /// <summary>
    /// Makes the rig: a head and two controllers, each with the Toolkit's near-and-far interactor
    /// and its poke interactor in one interaction group (Phase 1 §6.1). A scene uses the prefab a
    /// builder saves from it, and a test makes one with actions of its own, so both have the same.
    /// It names no headset and no controller: the actions are bound to the Input System's general
    /// XR controller, left and right.
    /// </summary>
    public static class XRRigFactory
    {
        /// <summary>Where the ray starts and the fingertip is, before the pose the controller reports, in metres.</summary>
        public const float TipAhead = 0.05f;

        /// <summary>The height of the eyes when no headset gives it, in metres.</summary>
        public const float EyeHeight = 1.6f;

        /// <summary>How far the ray reaches, in metres.</summary>
        public const float Reach = 10f;

        /// <summary>What the rig is made with. The materials may be null in a test.</summary>
        public struct Parts
        {
            /// <summary>The actions, enabled by the rig, with the maps of the Toolkit's starter asset.</summary>
            public InputActionAsset Actions;
            /// <summary>A reference to the action of a map: an asset's own in the Editor, so that a prefab keeps it.</summary>
            public Func<string, string, InputActionReference> Reference;
            public Material Body, Tip, Ray;
        }

        public static XROrigin Make(Parts parts)
        {
            // Off until it is whole: the interactors read their settings when they are switched on.
            GameObject root = new("XR Rig");
            root.SetActive(false);
            root.AddComponent<XRInteractionManager>();
            root.AddComponent<InputActionManager>().actionAssets = new List<InputActionAsset> { parts.Actions };
            root.AddComponent<XRTrackingGuard>().Configure(
                parts.Reference("XRI Head", "Position"), parts.Reference("XRI Head", "Rotation"), parts.Reference("XRI Head", "Tracking State"),
                parts.Reference("XRI Left", "Position"), parts.Reference("XRI Left", "Rotation"), parts.Reference("XRI Left", "Tracking State"), parts.Reference("XRI Left", "Is Tracked"),
                parts.Reference("XRI Right", "Position"), parts.Reference("XRI Right", "Rotation"), parts.Reference("XRI Right", "Tracking State"), parts.Reference("XRI Right", "Is Tracked"));
            XROrigin origin = root.AddComponent<XROrigin>();
            // Without a headset nothing sets the height of the offset, and the Toolkit's simulator puts
            // the head at its origin: so it stands at eye height, and a headset that knows its floor
            // brings it down to it.
            GameObject offset = Child(root, "Camera Offset");
            offset.transform.localPosition = new Vector3(0f, EyeHeight, 0f);

            GameObject head = Child(offset, "Head");
            head.tag = "MainCamera";
            Camera camera = head.AddComponent<Camera>();
            camera.nearClipPlane = 0.02f;
            head.AddComponent<AudioListener>();
            Track(head, parts, "XRI Head");

            origin.Origin = root;
            origin.CameraFloorOffsetObject = offset;
            origin.Camera = camera;
            origin.CameraYOffset = EyeHeight;
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
            Controller(offset, XRSide.Left, parts);
            Controller(offset, XRSide.Right, parts);
            root.SetActive(true);
            return origin;
        }

        private static void Controller(GameObject offset, XRSide side, Parts parts)
        {
            string map = side == XRSide.Left ? "XRI Left" : "XRI Right";
            InteractorHandedness handedness = side == XRSide.Left ? InteractorHandedness.Left : InteractorHandedness.Right;
            GameObject controller = Child(offset, side + " Controller");
            controller.transform.localPosition = new Vector3(side == XRSide.Left ? -0.2f : 0.2f, -0.4f, 0.25f);
            Track(controller, parts, map);

            GameObject present = Child(controller, "Present");
            XRInteractionGroup group = present.AddComponent<XRInteractionGroup>();

            GameObject tip = Child(present, "Tip");
            tip.transform.localPosition = new Vector3(0f, 0f, TipAhead);

            XRPokeInteractor poke = tip.AddComponent<XRPokeInteractor>();
            poke.handedness = handedness;
            poke.attachTransform = tip.transform;

            NearFarInteractor nearFar = NearFar(present, tip.transform, handedness, map, parts);
            group.startingGroupMembers = new List<Object> { poke, nearFar };

            Shape(present, "Body", PrimitiveType.Capsule, new Vector3(0f, 0f, -0.03f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.035f, 0.055f, 0.035f), parts.Body);
            Shape(tip, "Fingertip", PrimitiveType.Sphere, Vector3.zero, Quaternion.identity, Vector3.one * 0.014f, parts.Tip);

            controller.AddComponent<XRRigHand>().Configure(side, present, parts.Reference(map, "Is Tracked"),
                parts.Reference(map + " Interaction", "Select Value"), parts.Reference(map + " Interaction", "Activate Value"));
        }

        private static NearFarInteractor NearFar(GameObject present, Transform tip, InteractorHandedness handedness, string map, Parts parts)
        {
            GameObject o = Child(present, "Near Far");
            o.transform.localPosition = tip.localPosition;
            SphereInteractionCaster near = o.AddComponent<SphereInteractionCaster>();
            near.castOrigin = o.transform;
            near.castRadius = 0.06f;
            CurveInteractionCaster far = o.AddComponent<CurveInteractionCaster>();
            far.castOrigin = o.transform;
            far.castDistance = Reach;
            far.hitDetectionType = CurveInteractionCaster.HitDetectionType.ConeCast;
            far.coneCastAngle = 2f;
            far.targetNumCurveSegments = 1;
            InteractionAttachController attach = o.AddComponent<InteractionAttachController>();
            attach.transformToFollow = o.transform;
            // What is held far away follows the ray exactly. The Toolkit would smooth it, so strongly
            // that it settles centimetres off and creeps after the hand has stopped (Design §9).
            attach.motionStabilizationMode = MotionStabilizationMode.Never;
            // A pull towards the hand brings what is held nearer than the hand moves, so that a thing
            // can be fetched with the grip alone. It stops with the hand: no momentum.
            attach.useDistanceBasedVelocityScaling = true;
            attach.useMomentum = false;
            attach.useManipulationInput = false;

            NearFarInteractor interactor = o.AddComponent<NearFarInteractor>();
            interactor.handedness = handedness;
            interactor.nearInteractionCaster = near;
            interactor.farInteractionCaster = far;
            interactor.interactionAttachController = attach;
            interactor.enableNearCasting = interactor.enableFarCasting = true;
            interactor.farAttachMode = InteractorFarAttachMode.Far;
            // Each thing says how near it is (XRHold), so that a handle comes before the object it stands at.
            interactor.nearCasterSortingStrategy = NearFarInteractor.NearCasterSortingStrategy.InteractableBased;
            interactor.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.StateChange;
            // A press that holds nothing still reaches what is pointed at: that is how it is selected.
            interactor.allowHoveredActivate = true;
            interactor.enableUIInteraction = true;
            interactor.blockUIOnInteractableSelection = true;
            Read(interactor.selectInput, parts, map, "Select", "Select Value");
            Read(interactor.activateInput, parts, map, "Activate", "Activate Value");
            Read(interactor.uiPressInput, parts, map, "UI Press", "UI Press Value");
            interactor.uiScrollInput.inputSourceMode = XRInputValueReader.InputSourceMode.InputActionReference;
            interactor.uiScrollInput.inputActionReference = parts.Reference(map + " Interaction", "UI Scroll");

            LineRenderer line = o.AddComponent<LineRenderer>();
            line.sharedMaterial = parts.Ray;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.widthMultiplier = 0.004f;
            line.numCapVertices = 2;
            CurveVisualController visual = o.AddComponent<CurveVisualController>();
            visual.lineRenderer = line;
            visual.curveInteractionDataProvider = interactor;
            visual.overrideLineOrigin = true;
            visual.lineOriginTransform = o.transform;
            visual.restingVisualLineLength = 0.25f;
            return interactor;
        }

        private static void Read(XRInputButtonReader reader, Parts parts, string map, string action, string value)
        {
            reader.inputSourceMode = XRInputButtonReader.InputSourceMode.InputActionReference;
            reader.inputActionReferencePerformed = parts.Reference(map + " Interaction", action);
            reader.inputActionReferenceValue = parts.Reference(map + " Interaction", value);
        }

        private static void Track(GameObject o, Parts parts, string map)
        {
            TrackedPoseDriver driver = o.AddComponent<TrackedPoseDriver>();
            driver.positionInput = new InputActionProperty(parts.Reference(map, "Position"));
            driver.rotationInput = new InputActionProperty(parts.Reference(map, "Rotation"));
            driver.trackingStateInput = new InputActionProperty(parts.Reference(map, "Tracking State"));
        }

        private static GameObject Child(GameObject parent, string name)
        {
            GameObject o = new(name);
            o.transform.SetParent(parent.transform, false);
            return o;
        }

        private static void Shape(GameObject parent, string name, PrimitiveType type, Vector3 position, Quaternion rotation, Vector3 scale, Material material)
        {
            GameObject o = GameObject.CreatePrimitive(type);
            o.name = name;
            // Only drawn: a collider here would be in the way of the hand's own ray.
            if (Application.isPlaying) o.GetComponent<Collider>().enabled = false;
            Object.DestroyImmediate(o.GetComponent<Collider>());
            o.transform.SetParent(parent.transform, false);
            o.transform.SetLocalPositionAndRotation(position, rotation);
            o.transform.localScale = scale;
            if (material != null) o.GetComponent<MeshRenderer>().sharedMaterial = material;
        }
    }
}
