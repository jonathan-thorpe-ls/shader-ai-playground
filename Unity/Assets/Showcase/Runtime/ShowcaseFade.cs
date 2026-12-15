using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.ControlSignals.Showcase
{
    /// <summary>
    /// The full-screen element of the master scene's panel that hides a change of view, in the
    /// scenes' background colour. It sits under the panel and ignores the pointer, so the panel
    /// stays visible and usable while it is opaque. Runs on unscaled time.
    /// </summary>
    public sealed class ShowcaseFade
    {
        private readonly VisualElement _element;

        public ShowcaseFade(VisualElement element, float opacity)
        {
            _element = element;
            if (_element != null)
                _element.pickingMode = PickingMode.Ignore;
            Set(opacity);
        }

        /// <summary>0 when the view shows through, 1 when it is hidden.</summary>
        public float Opacity { get; private set; }

        public void Set(float opacity)
        {
            Opacity = Mathf.Clamp01(opacity);
            if (_element == null)
                return;
            _element.style.opacity = Opacity;
            _element.style.display = Opacity > 0f ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>Goes from the opacity it has to <paramref name="target"/> in <paramref name="seconds"/>.</summary>
        public IEnumerator To(float target, float seconds)
        {
            float from = Opacity;
            float elapsed = 0f;
            while (seconds > 0f && elapsed < seconds)
            {
                Set(Mathf.Lerp(from, target, elapsed / seconds));
                yield return null;
                elapsed += Time.unscaledDeltaTime;
            }
            Set(target);
        }
    }
}
