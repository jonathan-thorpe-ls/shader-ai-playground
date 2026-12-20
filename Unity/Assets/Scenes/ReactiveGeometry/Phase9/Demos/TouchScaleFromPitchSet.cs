using System;
using Sonosthesia.Instrument.Pitch;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.ProcGeo.Channels;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Gives a <see cref="SurfaceTouchPitch"/> its scale from a pitch set of the Virtual
    /// Instrument's library (plan §5.6): a tuning and a scale by their ids, a root, and a range of
    /// steps, resolved into note numbers by <see cref="PitchSet.Pitch"/>, when enabled and whenever
    /// a setting changes. In the scenes' assembly because no package may refer to the instrument.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class TouchScaleFromPitchSet : MonoBehaviour
    {
        [Tooltip("The library the tuning and the scale are read from; if none, the instrument's default library.")]
        [SerializeField] private PitchLibrary library;
        [Tooltip("The tuning's id in the library (12-edo, just-12, ...).")]
        [SerializeField] private string tuning = TouchScenes.Tuning;
        [Tooltip("The scale's id in the library (major-pentatonic, ...); empty for every step of the tuning.")]
        [SerializeField] private string scale = TouchScenes.Pentatonic;
        [Tooltip("The note number of step 0 (60 is middle C).")]
        [SerializeField] private float root = 60f;
        [Tooltip("The first step given, 0 at the root; negative steps go below it.")]
        [SerializeField] private int firstStep;
        [Tooltip("How many steps, from the first.")]
        [SerializeField, Min(1)] private int steps = 8;
        [Tooltip("The pitch source given the notes; if none, the one on this object.")]
        [SerializeField] private SurfaceTouchPitch target;

        private float[] _notes = Array.Empty<float>();

        public PitchSet Set { get; private set; }
        public string Problem { get; private set; }
        public ReadOnlySpan<float> Notes => _notes;
        public SurfaceTouchPitch Target => target != null ? target : GetComponent<SurfaceTouchPitch>();

        public void Configure(PitchLibrary pitchLibrary, string tuningId, string scaleId, float rootNote, int first, int count, SurfaceTouchPitch pitch = null)
        {
            library = pitchLibrary;
            tuning = tuningId;
            scale = scaleId;
            root = rootNote;
            firstStep = first;
            steps = Mathf.Max(1, count);
            target = pitch;
            Apply();
        }

        /// <summary>Resolves the pitch set and gives its notes to the pitch source; false, with <see cref="Problem"/>, if it cannot.</summary>
        public bool Apply()
        {
            Set = null;
            PitchLibrary source = library;
#if UNITY_EDITOR
            if (source == null)
                source = UnityEditor.AssetDatabase.LoadAssetAtPath<PitchLibrary>(PitchLibrary.DefaultPath);
#endif
            if (source == null)
                return Fail("No pitch library.");
            if (!source.TryGetTuning(tuning, out Tuning resolvedTuning, out string problem))
                return Fail(problem);
            Scale resolvedScale = null;
            if (!string.IsNullOrWhiteSpace(scale) && !source.TryGetScale(scale, out resolvedScale, out problem))
                return Fail(problem);
            PitchSet set = new(resolvedTuning, resolvedScale, root);
            if (set.Problem != null)
                return Fail(set.Problem);
            Set = set;
            if (_notes.Length != steps) _notes = new float[steps];
            for (int i = 0; i < steps; i++)
                _notes[i] = (float)set.Pitch(firstStep + i);
            Problem = null;
            SurfaceTouchPitch pitch = Target;
            if (pitch != null) pitch.SetScale(_notes);
            return true;
        }

        private bool Fail(string problem)
        {
            Problem = problem;
            Debug.LogWarning($"{name}: {problem}", this);
            return false;
        }

        private void OnEnable() => Apply();

        private void OnValidate()
        {
            steps = Mathf.Max(1, steps);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall += () => { if (this != null && isActiveAndEnabled) Apply(); };
#endif
        }
    }
}
