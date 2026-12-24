using System;
using Sonosthesia.Channels.Interaction;
using UnityEngine;

namespace Sonosthesia.Visuals.Demos
{
    /// <summary>
    /// A finger on a sphere, or with a radius of 0 on the plane through the centre that faces the camera: while a
    /// pointer is pressed it lies where the pointer meets it, and otherwise it waits out of reach. The object carries a <see cref="TouchActor"/>, so the sphere's touch
    /// source sees it as it would a tracked fingertip.
    /// </summary>
    public sealed class StageFinger : MonoBehaviour
    {
        [SerializeField] private MonoBehaviour pointers;
        [SerializeField] private Camera view;
        [SerializeField] private Transform centre;
        [SerializeField] private float radius = 1f;
        [SerializeField, Tooltip("How fast the finger follows, in 1/s.")] private float follow = 20f;

        private readonly PointerSample[] _samples = new PointerSample[4];
        [NonSerialized] private bool _pressed;

        public bool Pressed => _pressed;

        public void Configure(MonoBehaviour provider, Camera camera, Transform sphere, float sphereRadius)
        {
            pointers = provider;
            view = camera;
            centre = sphere;
            radius = sphereRadius;
        }

        private void OnDisable()
        {
            _pressed = false;
            if (centre != null) transform.position = Away();
        }

        private void Update()
        {
            bool was = _pressed;
            int count = pointers is IPointerProvider provider ? provider.Fill(_samples, Time.timeAsDouble) : 0;
            _pressed = false;
            for (int i = 0; i < count && !_pressed; i++)
            {
                if (!_samples[i].Pressed) continue;
                _pressed = true;
                Vector3 place = On(view.ScreenPointToRay(_samples[i].ScreenPosition));
                transform.position = was ? Vector3.Lerp(transform.position, place, 1f - Mathf.Exp(-follow * Time.deltaTime)) : place;
            }
            if (!_pressed) transform.position = Away();
        }

        // Where the ray meets the sphere, or the point of its outline nearest to the ray.
        private Vector3 On(Ray ray)
        {
            Vector3 toCentre = centre.position - ray.origin;
            if (radius <= 0f)
            {
                Vector3 facing = view.transform.forward;
                return ray.origin + ray.direction * (Vector3.Dot(toCentre, facing) / Vector3.Dot(ray.direction, facing));
            }
            float along = Vector3.Dot(toCentre, ray.direction);
            Vector3 nearest = ray.origin + ray.direction * along;
            Vector3 offset = nearest - centre.position;
            float off = offset.magnitude;
            return off < radius
                ? nearest - ray.direction * Mathf.Sqrt(radius * radius - off * off)
                : centre.position + offset / off * radius;
        }

        private Vector3 Away() => centre.position - view.transform.forward * (Mathf.Max(radius, 1f) * 3f) + Vector3.up * (Mathf.Max(radius, 1f) * 3f);
    }
}
