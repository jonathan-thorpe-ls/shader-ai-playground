using System.Collections.Generic;
using Sonosthesia.Xas;
using UnityEngine;

namespace Sonosthesia.Signals.Xas
{
    /// <summary>
    /// Text from the records of an event stream of the playing file: the
    /// name of the current section, the chord, the next section, a drum
    /// pattern, a line of lyrics. The text is set only when the record
    /// changes.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Signals/XAS Label Text")]
    public sealed class Xas2LabelText : Xas2TextBehaviour
    {
        [SerializeField, Tooltip("The event stream to read, such as structure.sections, harmony.chords or drums.patterns. The track's file lists its streams in its Inspector.")]
        private string stream = "structure.sections";

        [SerializeField, Tooltip("Only records on these channels, names separated by commas. Empty for all.")]
        private string channel = string.Empty;

        [SerializeField, Tooltip("Only records with these labels, names separated by commas. Empty for all.")]
        private string label = string.Empty;

        [SerializeField, Tooltip("Only records at or above these attribute values: 'velocity=0.5, weight=0.2'. Empty for all.")]
        private string minimums = string.Empty;

        [SerializeField, Tooltip("Current: the record the playhead is in (a section, a note still sounding). Latest: the last one started, ended or not (the hit that just happened). Next: the first one after the playhead. Previous: the one before Latest.")]
        private Xas2TextWhich which = Xas2TextWhich.Current;

        [SerializeField, Tooltip("Read the stream this much ahead of the playhead, so that a line appears a little before it is sung: '0.5 s', '1 beat'. Empty for none.")]
        private string lead = string.Empty;

        [SerializeField, Tooltip("The text. Tokens: {label}, {channel}, {number} (from 1), {count}, {start} and {duration} (seconds), and any attribute of the stream ({bars}, {intensity}). A number takes a format after a colon: {bars:0}, {duration:0.0}.")]
        private string format = "{label}";

        private Xas2TextQuery _query;

        public string Stream { get => stream; set { stream = value; Invalidate(); } }
        public string Channel { get => channel; set { channel = value; Invalidate(); } }
        public string Label { get => label; set { label = value; Invalidate(); } }
        public string Minimums { get => minimums; set { minimums = value; Invalidate(); } }
        public Xas2TextWhich Which { get => which; set { which = value; Invalidate(); } }
        public string Lead { get => lead; set { lead = value; Invalidate(); } }
        public string Format { get => format; set { format = value; Invalidate(); } }

        /// <summary>The query built for the file followed, or null.</summary>
        public Xas2TextQuery Query => _query;

        protected override string Kind => "XAS Label Text";

        /// <summary>Sets every field at once, for builders.</summary>
        public void Configure(ControlSignalTarget signalTarget, string streamName, string textFormat,
            Xas2TextWhich textWhich = Xas2TextWhich.Current, string channels = "", string labels = "",
            string attributeMinimums = "", string leadText = "")
        {
            Target = signalTarget;
            stream = streamName;
            format = textFormat;
            which = textWhich;
            channel = channels;
            label = labels;
            minimums = attributeMinimums;
            lead = leadText;
            Invalidate();
        }

        protected override bool Prepare(Xas2File file, Xas2ClipRange range, out string problem)
        {
            _query = null;
            problem = null;
            KeyValuePair<string, float>[] parsedMinimums = null;
            if (!string.IsNullOrWhiteSpace(minimums))
            {
                string error = null;
                if (!Xas2FilterText.TryMinimums(minimums, out parsedMinimums, ref error))
                {
                    problem = error;
                    return false;
                }
            }
            Xas2Duration leadDuration = default;
            if (!string.IsNullOrWhiteSpace(lead) && !Xas2Duration.TryParse(lead, out leadDuration))
            {
                problem = $"Lead '{lead}' is not a duration (for example 0.5 s, 250 ms or 1 beat).";
                return false;
            }
            _query = Xas2TextQuery.Create(file, range, stream?.Trim(), Xas2FilterText.List(channel),
                Xas2FilterText.List(label), parsedMinimums, which, leadDuration, format, out problem);
            return _query != null;
        }

        protected override int KeyAt(in Xas2Playhead playhead) => _query.PositionAt(playhead.SourceTime);

        protected override string TextFor(int key) => _query.TextAt(key);
    }
}
