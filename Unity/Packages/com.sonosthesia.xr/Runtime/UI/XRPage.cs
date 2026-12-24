using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.XR.UI
{
    /// <summary>
    /// What the panel shows of a selected object (Design §7). A page is a component beside the
    /// panel, which asks each in turn and knows none, so that a section can bring pages of its own.
    /// It fills an element it is given, whichever component draws it: a test gives it a bare one.
    /// </summary>
    public abstract class XRPage : MonoBehaviour
    {
        /// <summary>Of the pages that apply to an object, the one with the highest is shown.</summary>
        public virtual int Priority => 0;

        public abstract bool AppliesTo(Selectable selected);

        /// <summary>Makes its controls in an empty element, for an object it applies to.</summary>
        public abstract void Fill(VisualElement root, Selectable selected, XRWorkspace workspace);

        /// <summary>It is no longer shown: it follows its object no more. Its elements are removed by the caller.</summary>
        public abstract void Leave();
    }
}
