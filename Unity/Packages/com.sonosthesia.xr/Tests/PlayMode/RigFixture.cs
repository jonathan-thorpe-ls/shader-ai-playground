using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Sonosthesia.XR.Simulation;
using Sonosthesia.XR.Toolkit;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.TestTools;

namespace Sonosthesia.XR.Tests
{
    /// <summary>
    /// A scene with a rig, a workspace and simulated devices, for tests that hold things
    /// (Phase 1 §6.7). <b>They stand for a rig whose devices a script moves, not for a headset.</b>
    /// Each frame is 1/72 s of the scene's time, however long it took, so a run is the same each time.
    /// </summary>
    public abstract class RigFixture
    {
        protected const float Frame = 1f / 72f;

        protected ScriptedDevices Devices { get; private set; }
        protected XROrigin Rig { get; private set; }
        protected XRWorkspace Workspace { get; private set; }

        private readonly List<Object> _made = new();
        private InputActionAsset _actions;

        [UnitySetUp]
        public IEnumerator SetUpRig()
        {
            Time.captureDeltaTime = Frame;
            Workspace = Made(new GameObject("Workspace")).AddComponent<XRWorkspace>();
            _actions = Made(MakeActions());
            Rig = XRRigFactory.Make(new XRRigFactory.Parts { Actions = _actions, Reference = Reference });
            _made.Add(Rig.gameObject);
            Devices = Made(new GameObject("Scripted Devices")).AddComponent<ScriptedDevices>();
            Devices.Origin = Rig;
            Devices.PlaceAtRest();
            yield return Frames(3);
        }

        [UnityTearDown]
        public IEnumerator TearDownRig()
        {
            for (int i = _made.Count - 1; i >= 0; i--)
                if (_made[i] != null) Object.Destroy(_made[i]);
            _made.Clear();
            Time.captureDeltaTime = 0f;
            yield return null;
        }

        protected T Made<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }

        /// <summary>A cube that can be held and selected.</summary>
        protected Movable Cube(Vector3 position, float size = 0.1f, Quaternion? rotation = null)
        {
            GameObject cube = Made(GameObject.CreatePrimitive(PrimitiveType.Cube));
            cube.transform.SetPositionAndRotation(position, rotation ?? Quaternion.identity);
            cube.transform.localScale = Vector3.one * size;
            cube.AddComponent<Selectable>().Configure("Cube");
            return cube.AddComponent<Movable>();
        }

        protected static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        /// <summary>Waits until the devices have arrived, and for what follows a hand a little later.</summary>
        protected IEnumerator Arrive(int settle = 4)
        {
            int frames = 0;
            while (Devices.IsMoving)
            {
                Assert.Less(++frames, 2000, "The devices never arrived.");
                yield return null;
            }
            yield return Frames(settle);
        }

        protected IEnumerator Grip(XRSide side, bool pressed)
        {
            Devices.Grip(side, pressed);
            yield return Frames(3);
        }

        /// <summary>Queues the event by which Unity tells of its focus: an input event with one flag after it.</summary>
        protected static unsafe void TellFocus(bool focused)
        {
            int size = sizeof(InputEvent) + 4;
            byte* data = stackalloc byte[size];
            for (int i = 0; i < size; i++) data[i] = 0;
            InputEvent* message = (InputEvent*)data;
            *message = new InputEvent(new FourCC('F', 'O', 'C', 'U'), size, InputDevice.InvalidDeviceId, Time.realtimeSinceStartupAsDouble);
            *(ushort*)(data + sizeof(InputEvent)) = (ushort)(focused ? 1 : 0);
            InputSystem.QueueEvent(new InputEventPtr(message));
        }

        private InputActionReference Reference(string map, string action)
        {
            InputActionReference reference = InputActionReference.Create(_actions.FindActionMap(map, true).FindAction(action, true));
            _made.Add(reference);
            return reference;
        }

        /// <summary>The actions a rig reads, bound as in the Toolkit's starter asset to the general XR controller.</summary>
        private static InputActionAsset MakeActions()
        {
            InputActionAsset asset = ScriptableObject.CreateInstance<InputActionAsset>();
            Track(asset, "XRI Head", "<XRHMD>/centerEyePosition", "<XRHMD>/centerEyeRotation", "<XRHMD>");
            foreach (string hand in new[] { "Left", "Right" })
            {
                string device = $"<XRController>{{{hand}Hand}}";
                Track(asset, "XRI " + hand, device + "/devicePosition", device + "/deviceRotation", device);
                InputActionMap map = asset.AddActionMap($"XRI {hand} Interaction");
                Press(map, "Select", device + "/{GripButton}", device + "/{Grip}");
                Press(map, "Activate", device + "/{TriggerButton}", device + "/{Trigger}");
                Press(map, "UI Press", device + "/{TriggerButton}", device + "/{Trigger}");
                Value(map, "UI Scroll", "Vector2", device + "/{Primary2DAxis}");
            }
            return asset;
        }

        private static void Track(InputActionAsset asset, string name, string position, string rotation, string device)
        {
            InputActionMap map = asset.AddActionMap(name);
            Value(map, "Position", "Vector3", position);
            Value(map, "Rotation", "Quaternion", rotation);
            Value(map, "Tracking State", "Integer", device + "/trackingState");
            map.AddAction("Is Tracked", InputActionType.Button, device + "/isTracked").wantsInitialStateCheck = true;
        }

        private static void Press(InputActionMap map, string name, string button, string value)
        {
            map.AddAction(name, InputActionType.Button, button);
            Value(map, name + " Value", "Axis", value);
        }

        private static void Value(InputActionMap map, string name, string type, string binding) =>
            map.AddAction(name, InputActionType.Value, binding, expectedControlLayout: type).wantsInitialStateCheck = true;

        protected static void Same(Pose expected, Pose now, float metres = 0.001f, float degrees = 0.5f, string what = "")
        {
            Assert.LessOrEqual(Vector3.Distance(expected.position, now.position), metres, $"{what} position: expected {expected.position:F4}, was {now.position:F4}");
            Assert.LessOrEqual(Quaternion.Angle(expected.rotation, now.rotation), degrees, $"{what} rotation: expected {expected.rotation.eulerAngles:F2}, was {now.rotation.eulerAngles:F2}");
        }

        protected static Pose PoseOf(Component c) => new(c.transform.position, c.transform.rotation);

        /// <summary>Where an object is after a hand that carries it went from one pose to another.</summary>
        protected static Pose Carried(Pose thing, Pose handBefore, Pose handAfter)
        {
            Quaternion turn = handAfter.rotation * Quaternion.Inverse(handBefore.rotation);
            return new Pose(handAfter.position + turn * (thing.position - handBefore.position), turn * thing.rotation);
        }
    }
}
