using System;
using TMPro;
using UnityEngine;

namespace Sonosthesia.XR.Toolkit
{
    /// <summary>
    /// A few words beside a handle, turned to the head, and larger when it is further away than an
    /// arm, so that they can be read from where a person stands.
    /// </summary>
    [AddComponentMenu("Sonosthesia/XR/Facing Label")]
    public sealed class FacingLabel : MonoBehaviour
    {
        /// <summary>The height of a capital at arm's length, in metres.</summary>
        public const float Height = 0.012f;

        private const float ArmsLength = 0.7f, Largest = 4f;

        [SerializeField] private TextMeshPro text;

        [NonSerialized] private Transform _head;

        public string Text => text != null ? text.text : "";

        public static FacingLabel Make(Transform parent, string name = "Label")
        {
            GameObject made = new(name);
            made.transform.SetParent(parent, false);
            GameObject words = new("Words");
            words.transform.SetParent(made.transform, false);
            TextMeshPro text = words.AddComponent<TextMeshPro>();
            text.rectTransform.sizeDelta = new Vector2(0.4f, 0.03f);
            // Above the point it is about, whatever its size.
            words.transform.localPosition = new Vector3(0f, 0.028f, 0f);
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.fontSize = Height * 14f;
            text.fontStyle = FontStyles.Bold;
            FacingLabel label = made.AddComponent<FacingLabel>();
            label.text = text;
            return label;
        }

        public void Say(string words, Color color)
        {
            if (text == null) return;
            text.text = words;
            text.color = color;
        }

        private void LateUpdate()
        {
            if (_head == null)
            {
                Camera camera = Camera.main;
                if (camera == null) return;
                _head = camera.transform;
            }
            Vector3 way = transform.position - _head.position;
            if (way.sqrMagnitude < 1e-6f) return;
            transform.rotation = Quaternion.LookRotation(way, Vector3.up);
            float scale = Mathf.Clamp(way.magnitude / ArmsLength, 1f, Largest);
            Vector3 parent = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
            transform.localScale = new Vector3(scale / Safe(parent.x), scale / Safe(parent.y), scale / Safe(parent.z));
        }

        private static float Safe(float v) => Mathf.Abs(v) < 1e-5f ? 1e-5f : v;
    }
}
