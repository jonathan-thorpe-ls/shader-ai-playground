using System;
using System.Collections.Generic;
using Sonosthesia.Channels.Interaction;
using UnityEngine;

namespace Sonosthesia.Visuals.Demos
{
    /// <summary>
    /// Drops a ball where a pointer presses, or with a speed throws it from the camera at what the pointer is over,
    /// and another at an interval while it is held. The balls are the children with a rigidbody, taken in turn; one
    /// that has left the floor or lain on it is put away.
    /// </summary>
    public sealed class StageBalls : MonoBehaviour
    {
        [SerializeField] private MonoBehaviour pointers;
        [SerializeField] private Camera view;
        [SerializeField, Tooltip("The height balls fall from.")] private float height = 3f;
        [SerializeField] private float interval = 0.35f;
        [SerializeField, Tooltip("Seconds a ball stays.")] private float life = 5f;
        [SerializeField, Tooltip("Above 0, balls are thrown from the camera at this speed, in m/s, instead of dropped.")] private float speed;

        [SerializeField, Tooltip("A ball that has struck the floor falls through it, as into water.")] private bool sinks;

        /// <summary>Whether a ball falls through the floor once it has struck it.</summary>
        public bool Sinks { get => sinks; set => sinks = value; }

        private readonly PointerSample[] _samples = new PointerSample[8];
        private readonly List<Rigidbody> _balls = new();
        private readonly Dictionary<int, float> _next = new();
        [NonSerialized] private float[] _until;
        [NonSerialized] private int _index;

        /// <summary>Balls dropped since the start.</summary>
        public int Dropped { get; private set; }

        public void Configure(MonoBehaviour provider, Camera camera, float from, float every, float thrown = 0f, float stay = 5f)
        {
            speed = thrown;
            life = stay;
            pointers = provider;
            view = camera;
            height = from;
            interval = every;
        }

        private void Awake()
        {
            GetComponentsInChildren(true, _balls);
            _until = new float[_balls.Count];
        }

        private void OnEnable()
        {
            foreach (Rigidbody ball in _balls) ball.gameObject.SetActive(false);
        }

        private void Update()
        {
            for (int i = 0; i < _balls.Count; i++)
                if (_balls[i].gameObject.activeSelf && (Time.time > _until[i] || _balls[i].position.y < -1f))
                    _balls[i].gameObject.SetActive(false);
            int count = pointers is IPointerProvider provider ? provider.Fill(_samples, Time.timeAsDouble) : 0;
            if (count == 0)
            {
                _next.Clear();
                return;
            }
            for (int i = 0; i < count; i++)
            {
                if (!_samples[i].Pressed || _next.TryGetValue(_samples[i].Id, out float next) && Time.time < next) continue;
                Ray ray = view.ScreenPointToRay(_samples[i].ScreenPosition);
                if (speed > 0f) Drop(ray.origin + ray.direction, ray.direction * speed + Vector3.up * 0.6f);
                else if (ray.direction.y >= -1e-3f) continue;
                else
                {
                    // A small push, by turns in each direction, so that a ball travels over several tiles.
                    float angle = Dropped * 2.4f;
                    Drop(ray.origin - ray.direction * (ray.origin.y / ray.direction.y) + Vector3.up * height, new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 0.8f);
                }
                _next[_samples[i].Id] = Time.time + interval;
            }
        }

        // The contact lasts a step or two, for the channel to have it, and then the ball goes on down.
        private void FixedUpdate()
        {
            if (!sinks) return;
            foreach (Rigidbody ball in _balls)
                if (ball.gameObject.activeSelf && ball.position.y < ball.transform.localScale.x * 0.55f && ball.linearVelocity.y > -0.5f && ball.detectCollisions)
                    ball.detectCollisions = false;
        }

        private void Drop(Vector3 place, Vector3 velocity)
        {
            if (_balls.Count == 0) return;
            Rigidbody ball = _balls[_index];
            _until[_index] = Time.time + life;
            _index = (_index + 1) % _balls.Count;
            // Put away first, so that a ball used again ends the contact it was in.
            ball.gameObject.SetActive(false);
            ball.transform.SetPositionAndRotation(place, Quaternion.identity);
            ball.gameObject.SetActive(true);
            ball.detectCollisions = true;
            ball.linearVelocity = velocity;
            ball.angularVelocity = Vector3.zero;
            Dropped++;
        }
    }
}
