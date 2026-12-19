using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.ControlChannels.PlayModeTests
{
    /// <summary>
    /// Measures the gaps of the bodies that touch its collider (Control Channels Phase 6, M4):
    /// for each parting followed by a new contact with the same collider, how long the bodies
    /// stayed apart and how high the other body rose above where it parted.
    /// </summary>
    public sealed class ContactGapMeter : MonoBehaviour
    {
        public readonly List<(float Duration, float Rise)> Gaps = new();
        private readonly Dictionary<Collider, (float Time, float Height, float Highest, Rigidbody Body)> _open = new();
        private readonly List<Collider> _keys = new();

        private void OnCollisionExit(Collision collision)
        {
            Rigidbody body = collision.rigidbody;
            if (body == null) return;
            float y = body.position.y;
            _open[collision.collider] = (Time.fixedTime, y, y, body);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!_open.TryGetValue(collision.collider, out var gap)) return;
            _open.Remove(collision.collider);
            Gaps.Add((Time.fixedTime - gap.Time, gap.Highest - gap.Height));
        }

        private void FixedUpdate()
        {
            _keys.Clear();
            _keys.AddRange(_open.Keys);
            foreach (Collider key in _keys)
            {
                var gap = _open[key];
                if (gap.Body == null || !gap.Body.gameObject.activeInHierarchy)
                {
                    _open.Remove(key);
                    continue;
                }
                gap.Highest = Mathf.Max(gap.Highest, gap.Body.position.y);
                _open[key] = gap;
            }
        }
    }
}
