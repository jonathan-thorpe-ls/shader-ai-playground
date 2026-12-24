using UnityEngine;

namespace Sonosthesia.Visuals
{
    /// <summary>What an event carries to an effect (Design §4). Positions and velocities are in the world.</summary>
    public struct VisualPayload
    {
        public Vector3 Position;
        public Vector3 Velocity;
        public Color Color;
        /// <summary>0 to 1.</summary>
        public float Strength;
        /// <summary>Multiplies the event's count.</summary>
        public float Count;

        public VisualPayload(Vector3 position, float strength = 1f)
        {
            Position = position;
            Velocity = Vector3.zero;
            Color = Color.white;
            Strength = strength;
            Count = 1f;
        }
    }
}
