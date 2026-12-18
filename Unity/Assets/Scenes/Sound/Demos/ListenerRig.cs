// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.13, M16, D18).

using UnityEngine;
using UnityEngine.InputSystem;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// The camera and the <see cref="AudioListener"/> of an environment (phase 5 plan §5.13, D18):
    /// they travel a slow closed path round <see cref="centre"/> by themselves, looking at it. A
    /// drag looks around (<see cref="Look"/>, from the band's stage: the mouse or one finger); W,
    /// A, S, D or the arrow keys, or a second finger, move across the ground (<see cref="Move"/>).
    /// Both are offsets from the path, which keeps going; after <see cref="idleSeconds"/> without
    /// either, they ease back to 0, so the rig rejoins its path. Put it on the camera that carries
    /// the listener.
    /// </summary>
    public sealed class ListenerRig : MonoBehaviour
    {
        [Tooltip("The point the path goes round and the rig looks at.")]
        public Vector3 centre;
        [Tooltip("Half-widths of the path's ellipse, in metres, along x and z.")]
        public Vector2 radii = new Vector2(7f, 5f);
        [Tooltip("Height of the path above the centre, in metres.")]
        public float height = 2f;
        [Tooltip("Height above the centre of the point looked at, in metres.")]
        public float lookHeight = 0.3f;
        [Tooltip("Seconds for one turn of the path.")]
        public float periodSeconds = 150f;
        [Tooltip("Seconds without a look or a move before the rig eases back to its path.")]
        public float idleSeconds = 10f;
        [Tooltip("Time constant, in seconds, of the ease back to the path.")]
        public float returnSeconds = 1.5f;
        [Tooltip("Speed of the keys, in metres per second.")]
        public float keySpeed = 2.5f;
        [Tooltip("Furthest the rig may move from its path, in metres.")]
        public float moveLimit = 15f;
        [Tooltip("Lowest and highest pitch offset, in degrees (up is positive).")]
        public Vector2 pitchLimits = new Vector2(-50f, 50f);

        double _time;
        Vector2 _look;
        Vector3 _move;
        float _idle = float.MaxValue;

        /// <summary>Seconds along the path.</summary>
        public double PathTime { get => _time; set => _time = value; }
        /// <summary>The look offset: yaw (right positive) and pitch (up positive), in degrees.</summary>
        public Vector2 LookOffset => _look;
        /// <summary>The move offset from the path, in metres, in world space (on the ground).</summary>
        public Vector3 MoveOffset => _move;
        /// <summary>Seconds since the last look or move.</summary>
        public float IdleFor => _idle;
        /// <summary>Metres between the rig and its path's point.</summary>
        public float DistanceFromPath => _move.magnitude;

        /// <summary>The path's pose at <paramref name="seconds"/>: on the ellipse, looking at the centre.</summary>
        public void PathPose(double seconds, out Vector3 position, out Quaternion rotation)
        {
            double a = periodSeconds > 0f ? 2.0 * System.Math.PI * seconds / periodSeconds : 0.0;
            position = centre + new Vector3(radii.x * (float)System.Math.Cos(a), height, radii.y * (float)System.Math.Sin(a));
            Vector3 view = centre + Vector3.up * lookHeight - position;
            rotation = view.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(view, Vector3.up) : Quaternion.identity;
        }

        /// <summary>Degrees between the rig's view and its path's view.</summary>
        public float AngleFromPath
        {
            get
            {
                PathPose(_time, out _, out Quaternion r);
                return Quaternion.Angle(transform.rotation, r);
            }
        }

        /// <summary>Turns the view by yaw (x, right positive) and pitch (y, up positive) degrees.</summary>
        public void Look(Vector2 degrees)
        {
            _look.x = Mathf.Repeat(_look.x + degrees.x + 180f, 360f) - 180f;
            _look.y = Mathf.Clamp(_look.y + degrees.y, pitchLimits.x, pitchLimits.y);
            _idle = 0f;
        }

        /// <summary>Moves across the ground: x metres to the view's right, y metres forward.</summary>
        public void Move(Vector2 metres)
        {
            Vector3 forward = transform.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 1e-8f ? forward.normalized : Vector3.forward;
            Vector3 right = new Vector3(forward.z, 0f, -forward.x);
            _move += right * metres.x + forward * metres.y;
            if (_move.magnitude > moveLimit) _move = _move.normalized * moveLimit;
            _idle = 0f;
        }

        void OnEnable() => Apply();

        void Update()
        {
            float dt = Time.deltaTime;
            _time += dt;
            if (_idle < float.MaxValue) _idle += dt;
            Keyboard keys = Keyboard.current;
            if (keys != null)
            {
                var input = new Vector2(
                    (keys.dKey.isPressed || keys.rightArrowKey.isPressed ? 1f : 0f) - (keys.aKey.isPressed || keys.leftArrowKey.isPressed ? 1f : 0f),
                    (keys.wKey.isPressed || keys.upArrowKey.isPressed ? 1f : 0f) - (keys.sKey.isPressed || keys.downArrowKey.isPressed ? 1f : 0f));
                if (input != Vector2.zero) Move(input.normalized * (keySpeed * dt));
            }
            if (_idle > idleSeconds)
            {
                float k = returnSeconds > 0f ? 1f - Mathf.Exp(-dt / returnSeconds) : 1f;
                _look -= _look * k;
                _move -= _move * k;
            }
            Apply();
        }

        /// <summary>Puts the rig at its path's pose plus the offsets.</summary>
        public void Apply()
        {
            PathPose(_time, out Vector3 position, out Quaternion rotation);
            transform.position = position + _move;
            transform.rotation = Quaternion.AngleAxis(_look.x, Vector3.up) * rotation * Quaternion.AngleAxis(-_look.y, Vector3.right);
        }
    }
}
