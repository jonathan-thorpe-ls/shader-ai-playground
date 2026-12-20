using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// A small seeded generator (xorshift32) for the start and properties of a sphere set: the same
    /// seed gives the same spheres on every machine and in every session (rule 6), which
    /// <c>UnityEngine.Random</c>, a shared state, does not promise.
    /// </summary>
    public struct ContactRandom
    {
        private uint _state;

        public ContactRandom(uint seed)
        {
            _state = seed * 747796405u + 2891336453u;
            if (_state == 0) _state = 0x9E3779B9u;
            Next();
        }

        public uint Next()
        {
            uint x = _state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _state = x;
            return x;
        }

        /// <summary>In [0, 1).</summary>
        public float Value() => (Next() >> 8) * (1f / 16777216f);

        public float Range(Vector2 range) => Mathf.Lerp(range.x, range.y, Value());

        /// <summary>A direction spread evenly over the sphere.</summary>
        public Vector3 Direction()
        {
            float z = Value() * 2f - 1f;
            float angle = Value() * Mathf.PI * 2f;
            float r = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
            return new Vector3(r * Mathf.Cos(angle), r * Mathf.Sin(angle), z);
        }
    }
}
