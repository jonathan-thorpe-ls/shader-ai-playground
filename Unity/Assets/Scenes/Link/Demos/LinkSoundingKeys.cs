using System.Text;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// Phase 3 scenes 5 and 6: lights each target whose key a note output of the hub sounds, as
    /// the hub says in <c>hub/state</c> (<c>notes/&lt;name&gt;/keys</c>, Channels.md §4), and
    /// writes what the output is and does under the targets. The scene has no MIDI component:
    /// what lights is what the hub plays on its port. Changes only when the directory does.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Sounding Keys")]
    public sealed class LinkSoundingKeys : MonoBehaviour
    {
        [SerializeField] private LinkHubDirectory directory;
        [Tooltip("The note output of the hub session whose keys light the targets.")]
        [SerializeField] private string output = "notes";
        [Tooltip("The key of each target, rounded from its pitch.")]
        [SerializeField] private int[] keys = new int[0];
        [SerializeField] private Renderer[] targets = new Renderer[0];
        [Tooltip("Each target's material while its key is silent.")]
        [SerializeField] private Material[] idle = new Material[0];
        [SerializeField] private Material lit;
        [SerializeField] private TextMesh text;

        private readonly StringBuilder _builder = new();
        private LinkHubDirectory _subscribed;
        private int _revision = -1;

        public string Output => output;
        public string Text => text != null ? text.text : string.Empty;
        /// <summary>How many targets are lit now.</summary>
        public int LitCount { get; private set; }

        public void Configure(LinkHubDirectory hubDirectory, string noteOutput, int[] targetKeys, Renderer[] targetRenderers, Material[] idleMaterials,
            Material litMaterial, TextMesh label)
        {
            directory = hubDirectory;
            output = noteOutput;
            keys = targetKeys;
            targets = targetRenderers;
            idle = idleMaterials;
            lit = litMaterial;
            text = label;
            _revision = -1;
        }

        /// <summary>Whether the target at an index is lit.</summary>
        public bool IsLit(int index) => index >= 0 && index < targets.Length && targets[index] != null && targets[index].sharedMaterial == lit && lit != null;

        private void OnEnable()
        {
            _revision = -1;
            Subscribe();
            Refresh();
        }

        private void OnDisable()
        {
            if (_subscribed != null) _subscribed.Changed -= OnChanged;
            _subscribed = null;
        }

        private void Subscribe()
        {
            if (_subscribed == directory) return;
            if (_subscribed != null) _subscribed.Changed -= OnChanged;
            _subscribed = directory;
            if (_subscribed != null) _subscribed.Changed += OnChanged;
        }

        private void OnChanged(LinkHubDirectory _) => Refresh();

        /// <summary>Lights the targets and writes the text from the directory now (tests call it).</summary>
        public void Refresh()
        {
            Subscribe();
            int revision = directory != null ? directory.Revision : 0;
            if (revision == _revision && revision != 0) return;
            _revision = revision;
            LinkNoteOutputInfo found = null;
            if (directory != null)
                foreach (LinkNoteOutputInfo o in directory.NoteOutputs)
                    if (o.Name == output) { found = o; break; }

            int count = 0;
            for (int i = 0; i < targets.Length && i < keys.Length; i++)
            {
                bool on = found != null && found.Sounds(keys[i]);
                if (on) count++;
                Renderer r = targets[i];
                Material m = on ? lit : i < idle.Length ? idle[i] : null;
                if (r != null && m != null && r.sharedMaterial != m) r.sharedMaterial = m;
            }
            LitCount = count;
            if (text == null) return;

            _builder.Clear();
            if (directory == null || !directory.IsCurrent)
                _builder.Append("hub: not connected");
            else if (found == null)
                _builder.Append("hub: no note output '").Append(output).Append("': load the session beside this scene");
            else
            {
                _builder.Append("hub: '").Append(found.Name).Append("' plays ").Append(found.Mode == "mpe" ? "MPE" : "MIDI").Append(" on ")
                    .Append(string.IsNullOrEmpty(found.Port) ? "no port" : found.Port).Append(", ").Append(found.Sounding).Append(" sounding");
                if (found.Keys.Length > 0)
                {
                    _builder.Append(':');
                    foreach (int k in found.Keys) _builder.Append(' ').Append(LinkNoteOutputInfo.KeyName(k));
                }
                if (!string.IsNullOrEmpty(found.Errors)) _builder.Append('\n').Append(found.Errors);
            }
            string s = _builder.ToString();
            if (text.text != s) text.text = s;
        }
    }
}
