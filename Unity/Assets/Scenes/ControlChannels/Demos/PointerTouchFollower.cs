using System;
using Sonosthesia.Channels.Interaction;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    /// <summary>
    /// Moves its object (a touch actor) to where a pointer is pressed, on a horizontal plane seen
    /// by a camera (Control Channels Phase 3, scene 1: the actor that follows the mouse). While
    /// nothing is pressed, the object is parked below the plane, so it touches nothing. The
    /// pointer comes from an <see cref="IPointerProvider"/>, the Input System's in the scene.
    /// </summary>
    public sealed class PointerTouchFollower : MonoBehaviour
    {
        [SerializeField] private MonoBehaviour provider;
        [SerializeField] private Camera view;
        [Tooltip("The height of the plane the pointer is projected on.")]
        [SerializeField] private float height = 0.05f;
        [SerializeField] private Vector3 parked = new(0f, -10f, 0f);

        public bool Following { get; private set; }

        public void Configure(MonoBehaviour pointerProvider, Camera camera, float planeHeight)
        {
            provider = pointerProvider;
            view = camera;
            height = planeHeight;
        }

        private void Update()
        {
            Following = false;
            if (provider is IPointerProvider pointers && view != null)
            {
                Span<PointerSample> samples = stackalloc PointerSample[8];
                int count = pointers.Fill(samples, Time.timeAsDouble);
                for (int i = 0; i < count; i++)
                {
                    if (!samples[i].Pressed) continue;
                    Ray ray = view.ScreenPointToRay(samples[i].ScreenPosition);
                    if (!new Plane(Vector3.up, new Vector3(0f, height, 0f)).Raycast(ray, out float distance)) continue;
                    transform.position = ray.GetPoint(distance);
                    Following = true;
                    break;
                }
            }
            if (!Following)
                transform.position = parked;
        }
    }
}
