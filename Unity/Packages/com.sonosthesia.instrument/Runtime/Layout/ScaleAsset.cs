using Sonosthesia.Instrument.Pitch;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout
{
    /// <summary>
    /// A scale as an asset (plan §5.5, D8): the text of a <c>.scale</c> file (JSON), made by the
    /// importer of the Editor assembly, read when first asked. Its identifier is its name, the
    /// file's name.
    /// </summary>
    public sealed class ScaleAsset : ScriptableObject
    {
        [SerializeField] [TextArea(4, 20)] private string text = "";
        private Scale _scale;
        [System.NonSerialized] private string _problem;
        [System.NonSerialized] private bool _read;

        public string Text => text;
        public string Id => name;

        public Scale Scale
        {
            get
            {
                Read();
                return _scale;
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

        public void SetText(string json)
        {
            text = json ?? "";
            _read = false;
        }

        private void Read()
        {
            if (_read && _scale?.Id == name) return;
            _read = true;
            _problem = null;
            if (!ScaleReader.TryRead(text, name, out _scale, out string error)) _problem = error;
        }

        private void OnValidate() => _read = false;
    }
}
