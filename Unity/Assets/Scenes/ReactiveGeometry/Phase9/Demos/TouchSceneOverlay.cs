using System.Text;
using Sonosthesia.Instrument;
using Sonosthesia.ProcGeo.Channels;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// The keys and the overlay of a Phase 9 scene that sounds: the pitch rule, the stride, the
    /// time rule and, in <c>04_ProbePad</c>, the beat or the mouse; and what was heard: touches, notes,
    /// the age of the last touch and the delay to its note.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TouchSceneOverlay : MonoBehaviour
    {
        [SerializeField] private string title;
        [SerializeField] private SurfaceTouchSource[] sources = new SurfaceTouchSource[0];
        [SerializeField] private SurfaceTouchPitch[] pitches = new SurfaceTouchPitch[0];
        [SerializeField] private GestureVoices[] voices = new GestureVoices[0];
        [Tooltip("R: the pitch rule switches between this and the second.")]
        [SerializeField] private SurfaceTouchPitchRule firstRule = SurfaceTouchPitchRule.Random;
        [SerializeField] private SurfaceTouchPitchRule secondRule = SurfaceTouchPitchRule.ByPlace;
        [Tooltip("The beat of 04_ProbePad; M switches it to the mouse.")]
        [SerializeField] private ProbePadBeat beat;

        private readonly StringBuilder _text = new();
        private GUIStyle _style;

        public void Configure(string heading, SurfaceTouchSource[] touchSources, SurfaceTouchPitch[] pitchSources, GestureVoices[] gestureVoices,
            SurfaceTouchPitchRule first, SurfaceTouchPitchRule second, ProbePadBeat padBeat = null)
        {
            title = heading;
            sources = touchSources;
            pitches = pitchSources;
            voices = gestureVoices;
            firstRule = first;
            secondRule = second;
            beat = padBeat;
        }

        private void Update()
        {
            Keyboard keys = Keyboard.current;
            if (keys == null) return;
            if (keys.rKey.wasPressedThisFrame)
                foreach (SurfaceTouchPitch pitch in pitches)
                    pitch.Rule = pitch.Rule == firstRule ? secondRule : firstRule;
            if (keys.dKey.wasPressedThisFrame)
                foreach (SurfaceTouchPitch pitch in pitches)
                    pitch.Rule = pitch.Rule == SurfaceTouchPitchRule.Ascending ? SurfaceTouchPitchRule.Descending : SurfaceTouchPitchRule.Ascending;
            if (keys.sKey.wasPressedThisFrame)
                foreach (SurfaceTouchPitch pitch in pitches)
                    pitch.Stride = pitch.Stride % 3 + 1;
            if (keys.tKey.wasPressedThisFrame)
                foreach (SurfaceTouchSource source in sources)
                    source.Timing = source.Timing == SurfaceTouchTiming.Aligned ? SurfaceTouchTiming.Soonest : SurfaceTouchTiming.Aligned;
            if (keys.mKey.wasPressedThisFrame && beat != null)
            {
                beat.Beat = !beat.Beat;
                // With the mouse, the note comes from where the probe lands; on the beat, it climbs.
                foreach (SurfaceTouchPitch pitch in pitches)
                    pitch.Rule = beat.Beat ? firstRule : SurfaceTouchPitchRule.ByPlace;
            }
        }

        private void OnGUI()
        {
            _style ??= new GUIStyle(GUI.skin.label) { fontSize = 14, normal = { textColor = new Color(0.9f, 0.92f, 0.95f) } };
            _text.Clear();
            _text.AppendLine(title);
            _text.Append("Keys: R the pitch rule");
            if (beat != null) _text.Append(", D up or down, S the stride, M the beat or the mouse");
            _text.AppendLine(", T the time rule");
            if (pitches.Length > 0 && pitches[0] != null)
            {
                SurfaceTouchPitch pitch = pitches[0];
                _text.Append("Pitch: ").Append(pitch.Rule);
                if (pitch.Rule is SurfaceTouchPitchRule.Ascending or SurfaceTouchPitchRule.Descending)
                    _text.Append(", stride ").Append(pitch.Stride);
                if (!float.IsNaN(pitch.LastPitch)) _text.Append(", last note ").Append(pitch.LastPitch.ToString("0.##"));
                _text.AppendLine();
            }
            long begun = 0, late = 0, notes = 0;
            foreach (SurfaceTouchSource source in sources)
            {
                if (source == null) continue;
                begun += source.Begun;
                late += source.Late;
            }
            foreach (GestureVoices voice in voices)
                if (voice != null) notes += voice.NotesBegun;
            if (sources.Length > 0 && sources[0] != null)
            {
                SurfaceTouchSource source = sources[0];
                ContactTouchCounters counters = source.Surface != null ? source.Surface.TouchCounters : default;
                double age = counters.LastAgeMilliseconds;
                double delay = source.Timing == SurfaceTouchTiming.Aligned ? source.Delay * 1000.0 : age;
                _text.Append("Time: ").Append(source.Timing).Append(". Last touch read ").Append(age.ToString("0.0"))
                    .Append(" ms (").Append(counters.LastAgeFrames).Append(" frames) after its frame; its note ")
                    .Append(delay.ToString("0")).AppendLine(" ms after its strike");
            }
            _text.Append("Touches ").Append(begun).Append(", notes ").Append(notes).Append(", late ").Append(late);
            if (beat != null) _text.Append(beat.Beat ? ", on the beat" : ", with the mouse");
            GUI.Label(new Rect(12f, 10f, 900f, 140f), _text.ToString(), _style);
        }
    }
}
