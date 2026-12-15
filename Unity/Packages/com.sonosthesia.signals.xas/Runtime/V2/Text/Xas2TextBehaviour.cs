using Sonosthesia.Xas;
using TMPro;
using UnityEngine;

namespace Sonosthesia.Signals.Xas
{
    /// <summary>
    /// Shows text read from the file an XAS 2 track is playing for a
    /// <see cref="ControlSignalTarget"/>, outside the graph: the graph carries
    /// numbers, the file also has names. Each update finds the track's mixer
    /// through the target, takes its playhead, prepares again when the file,
    /// the clip range or the fields changed (setup, allocates), and sets the
    /// text only when the subclass's key changes. Runs after the target.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(1100)]
    public abstract class Xas2TextBehaviour : MonoBehaviour
    {
        private const int NoKey = int.MinValue;

        [SerializeField, Tooltip("The target an XAS 2 track is bound to. The text follows that track's leading clip.")]
        private ControlSignalTarget target;

        [SerializeField, Tooltip("The namespace of the XAS 2 track to follow: 'xas' unless the track was given another.")]
        private string source = Xas2Request.DefaultNamespace;

        [SerializeField, Tooltip("Where the text goes. Default: the TextMesh Pro text on this GameObject.")]
        private TMP_Text text;

        [SerializeField, Tooltip("Shown when no clip is playing, when nothing matches (before the first record, for example), or when the file cannot answer.")]
        private string emptyText = string.Empty;

        private Xas2File _file;
        private Xas2ClipRange _range;
        private bool _stale = true;
        private bool _prepared;
        private int _key = NoKey;
        private bool _hasShown;
        private string _reported;

        public ControlSignalTarget Target
        {
            get => target;
            set { target = value; Invalidate(); }
        }

        public string Source
        {
            get => string.IsNullOrEmpty(source) ? Xas2Request.DefaultNamespace : source;
            set { source = value; Invalidate(); }
        }

        public TMP_Text Text
        {
            get => text;
            set { text = value; Invalidate(); }
        }

        public string EmptyText
        {
            get => emptyText;
            set { emptyText = value ?? string.Empty; Invalidate(); }
        }

        /// <summary>Why the file cannot answer, or null.</summary>
        public string Problem { get; private set; }

        /// <summary>The text set last; null before the first update.</summary>
        public string Shown { get; private set; }

        /// <summary>How many times the text was set: once per change of record.</summary>
        public int SetCount { get; private set; }

        /// <summary>The file followed on the last update, or null.</summary>
        public Xas2File File => _file;

        /// <summary>Prepare again on the next update: call after changing a field from code.</summary>
        public void Invalidate()
        {
            _stale = true;
            _hasShown = false;
#if UNITY_EDITOR
            if (!Application.isPlaying)
                UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
#endif
        }

        /// <summary>
        /// Setup for a file and clip range: build what <see cref="KeyAt"/>
        /// needs. Return false and say why when the file cannot answer.
        /// </summary>
        protected abstract bool Prepare(Xas2File file, Xas2ClipRange range, out string problem);

        /// <summary>The record or value to show at the playhead, below 0 for none. Must not allocate.</summary>
        protected abstract int KeyAt(in Xas2Playhead playhead);

        /// <summary>The text for a key of 0 or more. Called when the key changes.</summary>
        protected abstract string TextFor(int key);

        /// <summary>A name for problems, such as "XAS Label Text".</summary>
        protected abstract string Kind { get; }

        protected virtual void OnEnable()
        {
            if (text == null)
                text = GetComponent<TMP_Text>();
            Invalidate();
        }

        protected virtual void OnValidate() => Invalidate();

        private void LateUpdate() => Refresh();

        /// <summary>Brings the text up to date with the playhead now. Called every frame; for tests and custom drivers.</summary>
        public void Refresh()
        {
            Xas2TrackMixerBehaviour mixer = Xas2TrackMixerBehaviour.Find(target, Source);
            if (mixer == null || !mixer.TryGetPlayhead(out Xas2Playhead playhead) || playhead.File == null)
            {
                Show(NoKey);
                return;
            }
            if (_stale || playhead.File != _file || !SameRange(playhead.Range, _range))
            {
                _stale = false;
                _file = playhead.File;
                _range = playhead.Range;
                _key = NoKey;
                _hasShown = false;
                _prepared = Prepare(_file, _range, out string problem);
                Problem = _prepared ? null : problem;
                if (Problem != null && Problem != _reported && target != null)
                {
                    _reported = Problem;
                    target.ReportProblem($"{Kind} '{name}': {Problem}");
                }
            }
            Show(_prepared ? KeyAt(playhead) : NoKey);
        }

        private void Show(int key)
        {
            if (key < 0)
                key = NoKey;
            if (_hasShown && key == _key)
                return;
            _key = key;
            _hasShown = true;
            string value = key == NoKey ? emptyText ?? string.Empty : TextFor(key) ?? string.Empty;
            if (text == null)
                text = GetComponent<TMP_Text>();
            Shown = value;
            if (text != null && text.text != value)
            {
                text.text = value;
                SetCount++;
            }
        }

        private static bool SameRange(in Xas2ClipRange a, in Xas2ClipRange b) =>
            a.Start == b.Start && a.End == b.End && a.Speed == b.Speed;
    }
}
