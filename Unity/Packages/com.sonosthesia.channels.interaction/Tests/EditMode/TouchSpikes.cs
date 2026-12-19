using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.Channels.Interaction.Tests
{
    /// <summary>
    /// Spike S3 of Control Channels Phase 6 (plan §5.1): are the direction and the depth that
    /// <see cref="Physics.ComputePenetration(Collider, Vector3, Quaternion, Collider, Vector3, Quaternion, out Vector3, out float)"/>
    /// returns steady for a sphere, a capsule and a box entering a box at a grazing angle?
    /// Explicit: it reports to <c>Temp/ChannelsSpikes</c>.
    /// </summary>
    [Explicit]
    public sealed class TouchSpikes
    {
        private readonly List<Object> _made = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _made)
                if (made != null) Object.DestroyImmediate(made);
            _made.Clear();
        }

        private Collider Shape(PrimitiveType type, Vector3 scale, Quaternion rotation)
        {
            GameObject shape = GameObject.CreatePrimitive(type);
            _made.Add(shape);
            shape.transform.localScale = scale;
            shape.transform.rotation = rotation;
            return shape.GetComponent<Collider>();
        }

        [TestCase(PrimitiveType.Sphere, 15f)]
        [TestCase(PrimitiveType.Capsule, 15f)]
        [TestCase(PrimitiveType.Cube, 15f)]
        [TestCase(PrimitiveType.Sphere, 60f)]
        [TestCase(PrimitiveType.Cube, 60f)]
        public void S3_EnteringAPadAtAnAngle(PrimitiveType type, float elevation)
        {
            // A pad 1 m square, 10 cm high, its top at y = 0.05.
            Collider pad = Shape(PrimitiveType.Cube, new Vector3(1f, 0.1f, 1f), Quaternion.identity);
            Vector3 scale = type == PrimitiveType.Capsule ? new Vector3(0.06f, 0.06f, 0.06f) : Vector3.one * 0.06f;
            // The capsule lies along x, the box is turned 30 degrees about y: neither is aligned with the pad.
            Quaternion turn = type == PrimitiveType.Capsule ? Quaternion.Euler(0f, 0f, 90f)
                : type == PrimitiveType.Cube ? Quaternion.Euler(0f, 30f, 0f) : Quaternion.identity;
            Collider actor = Shape(type, scale, turn);
            Physics.SyncTransforms(); // the shapes take the scales set after their colliders were made

            // Moving along +x and down at the elevation, 0.5 m/s, sampled every 10 ms; it starts
            // 2 cm above the top and travels 10 cm.
            Vector3 direction = new(Mathf.Cos(elevation * Mathf.Deg2Rad), -Mathf.Sin(elevation * Mathf.Deg2Rad), 0f);
            Vector3 entry = new(-0.2f, 0.05f, 0.1f);
            Vector3 start = entry - direction * (0.02f / Mathf.Sin(elevation * Mathf.Deg2Rad));
            StringBuilder text = new($"--- {type} at {elevation} degrees\n");
            Vector3 lastDirection = Vector3.zero;
            int flips = 0;
            float lastDepth = 0f;
            int decreases = 0;
            for (int i = 0; i < 40; i++)
            {
                Vector3 position = start + direction * (0.005f * i);
                actor.transform.position = position;
                bool overlaps = Physics.ComputePenetration(pad, pad.transform.position, pad.transform.rotation,
                    actor, position, actor.transform.rotation, out Vector3 separation, out float depth);
                if (!overlaps) continue;
                if (lastDirection != Vector3.zero && Vector3.Angle(lastDirection, separation) > 1f) flips++;
                if (depth < lastDepth - 1e-5f) decreases++;
                text.Append($"{i}: y {position.y:F4} direction {separation:F4} depth {depth:F5} (actor's lowest point under the top: {0.05f - (position.y - actor.bounds.extents.y):F5})\n");
                lastDirection = separation;
                lastDepth = depth;
            }
            text.Append($"direction changes over 1 degree: {flips}; depth decreases: {decreases}\n");
            Directory.CreateDirectory("Temp/ChannelsSpikes");
            File.AppendAllText("Temp/ChannelsSpikes/S3.txt", text.ToString());
            TestContext.WriteLine(text.ToString());
        }
    }
}
