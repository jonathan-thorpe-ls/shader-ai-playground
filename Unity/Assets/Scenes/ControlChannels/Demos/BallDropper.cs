using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// Drops its balls (its children with a <see cref="Rigidbody"/>) one by one over an area, at
    /// places drawn from a fixed seed, then, if <see cref="Repeat"/> is set, lifts them again in turn
    /// after a pause, so the scene goes on. For scene <c>3 Collisions</c>.
    /// </summary>
    public sealed class BallDropper : MonoBehaviour
    {
        [SerializeField] private Vector2 area = new(6f, 4f);
        [SerializeField] private Vector2 height = new(2f, 4f);
        [SerializeField] private float interval = 0.35f;
        [SerializeField] private float pause = 4f;
        [SerializeField] private bool repeat = true;
        [SerializeField] private int seed = 7;

        private readonly List<Rigidbody> _balls = new();
        private System.Random _random;
        private float _next;
        private int _index;

        public bool Repeat
        {
            get => repeat;
            set => repeat = value;
        }

        /// <summary>Balls dropped since the start.</summary>
        public int Dropped { get; private set; }
        public int BallCount => _balls.Count;
        /// <summary>True once every ball was dropped and <see cref="Repeat"/> is off.</summary>
        public bool Finished => !repeat && _balls.Count > 0 && _index >= _balls.Count;

        public void Configure(Vector2 dropArea, Vector2 dropHeight, float every, float rest, bool again, int randomSeed)
        {
            area = dropArea;
            height = dropHeight;
            interval = every;
            pause = rest;
            repeat = again;
            seed = randomSeed;
        }

        private void Start()
        {
            _balls.Clear();
            foreach (Rigidbody body in GetComponentsInChildren<Rigidbody>(true))
            {
                _balls.Add(body);
                body.gameObject.SetActive(false);
            }
            _random = new System.Random(seed);
            _next = Time.time + interval;
            _index = 0;
        }

        private void Update()
        {
            // A ball that rolled off the floor is put away until its next drop.
            for (int i = 0; i < _balls.Count; i++)
                if (_balls[i].gameObject.activeSelf && _balls[i].position.y < -10f)
                    _balls[i].gameObject.SetActive(false);
            if (_balls.Count == 0 || Time.time < _next) return;
            if (_index >= _balls.Count)
            {
                if (!repeat) return;
                _index = 0;
            }
            Drop(_balls[_index++]);
            _next = Time.time + (_index >= _balls.Count ? pause : interval);
        }

        private void Drop(Rigidbody body)
        {
            Vector3 place = transform.position + new Vector3(
                ((float)_random.NextDouble() - 0.5f) * area.x,
                Mathf.Lerp(height.x, height.y, (float)_random.NextDouble()),
                ((float)_random.NextDouble() - 0.5f) * area.y);
            body.gameObject.SetActive(true);
            body.position = place;
            body.transform.position = place;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.WakeUp();
            Dropped++;
        }
    }
}
