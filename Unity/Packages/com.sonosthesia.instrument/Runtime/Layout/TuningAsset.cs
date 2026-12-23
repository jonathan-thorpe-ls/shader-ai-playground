using Sonosthesia.Instrument.Pitch;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout
{
    /// <summary>
    /// A tuning as an asset (plan §5.5, D8): the text of a Scala file, made by the importer of
    /// <c>.scl</c> files of the Editor assembly, read when first asked. Its identifier is its
    /// name, the file's name.
    /// </summary>
    public sealed class TuningAsset : ScriptableObject
    {
        [SerializeField] [TextArea(4, 20)] private string text = "";
        private Tuning _tuning;
        [System.NonSerialized] private string _problem;
        [System.NonSerialized] private bool _read;

        public string Text => text;
        public string Id => name;

        /// <summary>The tuning, or null if the text does not read (then <see cref="Problem"/> says why).</summary>
        public Tuning Tuning
        {
            get
            {
                Read();
                return _tuning;
            }
        }

        public string Problem
        {
            get
            {
                Read();
                return _problem;
            }
        }

        /// <summary>For the importer and tests.</summary>
        public void SetText(string scala)
        {
            text = scala ?? "";
            _read = false;
        }

        private void Read()
        {
            if (_read && _tuning?.Id == name) return;
            _read = true;
            _problem = null;
            if (!ScalaReader.TryRead(text, name, out _tuning, out string error)) _problem = error;
        }

        private void OnValidate() => _read = false;
    }
}
