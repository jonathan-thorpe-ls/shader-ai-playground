using System;
using System.Text;
using Sonosthesia.Instrument.Layout;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Sonosthesia.VirtualInstrument.Demos
{
    /// <summary>
    /// Scene 4 of Virtual Instrument Phase 2, <c>4 Dome And Grid</c> (plan §5.11, M12): changes a
    /// layout while the scene plays, through <see cref="PitchedLayout.Change"/>, the same call a
    /// run-time tool would make. Each run of the player ends on another arrangement (dome, spiral,
    /// ring, grid), and each turn through them on another pitch set and another range. Space
    /// changes the arrangement, S the pitch set, W the range, A turns the changes by themselves
    /// on or off.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Virtual Instrument/Demos/Layout Switcher")]
    public sealed class LayoutSwitcher : MonoBehaviour, IDemoStatus
    {
        [Serializable]
        public sealed class PitchChoice
        {
            public string title = "";
            public string tuning = "12-edo";
            public string scale = "";
        }

        [SerializeField] private PitchedLayout layout;
        [SerializeField] private LayoutPlayer player;
        [SerializeField] private ArrangementKind[] arrangements = { ArrangementKind.Dome, ArrangementKind.Spiral, ArrangementKind.Ring, ArrangementKind.Grid };
        [SerializeField] private PitchChoice[] pitches = Array.Empty<PitchChoice>();
        [Tooltip("The ranges turned through, as a number of steps from the first.")]
        [SerializeField] private int[] ranges = { 15, 20, 10 };
        [Tooltip("Change the arrangement at the end of each run of the player.")]
        [SerializeField] private bool automatic = true;

        private int _arrangement, _pitch, _range;
        private bool _wasResting;

        public int Changes { get; private set; }
        public ArrangementKind Arrangement => arrangements.Length > 0 ? arrangements[_arrangement] : ArrangementKind.Dome;
        public PitchChoice Pitches => pitches.Length > 0 ? pitches[_pitch] : null;
        public int Range => ranges.Length > 0 ? ranges[_range] : 0;
        public PitchedLayout Layout => layout;
        public bool Automatic
        {
            get => automatic;
            set => automatic = value;
        }

        public void Configure(PitchedLayout changed, LayoutPlayer playing, ArrangementKind[] kinds, PitchChoice[] choices, int[] stepCounts = null)
        {
            if (stepCounts != null) ranges = stepCounts;
            layout = changed;
            player = playing;
            arrangements = kinds ?? Array.Empty<ArrangementKind>();
            pitches = choices ?? Array.Empty<PitchChoice>();
        }

        private void OnEnable()
        {
            _arrangement = 0;
            _pitch = 0;
            _range = 0;
            _wasResting = false;
            if (layout == null) return;
            // Where the scene was saved: the first of each.
            for (int i = 0; i < arrangements.Length; i++)
                if (arrangements[i] == layout.Definition.arrangement) _arrangement = i;
            for (int i = 0; i < pitches.Length; i++)
                if (pitches[i].tuning == layout.Definition.pitches.tuning && pitches[i].scale == layout.Definition.pitches.scale) _pitch = i;
            for (int i = 0; i < ranges.Length; i++)
                if (ranges[i] == layout.Definition.pitches.stepCount) _range = i;
        }

        public void NextArrangement() => SetArrangement((_arrangement + 1) % Math.Max(1, arrangements.Length));

        public void SetArrangement(int index)
        {
            if (layout == null || arrangements.Length == 0) return;
            _arrangement = (index % arrangements.Length + arrangements.Length) % arrangements.Length;
            ArrangementKind kind = arrangements[_arrangement];
            layout.Change(d => d.arrangement = kind);
            Changes++;
        }

        public void NextPitches() => SetPitches((_pitch + 1) % Math.Max(1, pitches.Length));

        public void SetPitches(int index)
        {
            if (layout == null || pitches.Length == 0) return;
            _pitch = (index % pitches.Length + pitches.Length) % pitches.Length;
            PitchChoice choice = pitches[_pitch];
            layout.Change(d =>
            {
                d.pitches.tuning = choice.tuning;
                d.pitches.scale = choice.scale;
            });
            Changes++;
        }

        public void NextRange() => SetRange((_range + 1) % Math.Max(1, ranges.Length));

        public void SetRange(int index)
        {
            if (layout == null || ranges.Length == 0) return;
            _range = (index % ranges.Length + ranges.Length) % ranges.Length;
            int count = ranges[_range];
            layout.Change(d => d.pitches.stepCount = count);
            Changes++;
        }

        private void FixedUpdate()
        {
            if (!automatic || player == null) return;
            bool resting = player.Resting;
            if (resting && !_wasResting)
            {
                bool wrapped = _arrangement + 1 >= arrangements.Length;
                NextArrangement();
                if (wrapped)
                {
                    NextPitches();
                    NextRange();
                }
            }
            _wasResting = resting;
        }

#if ENABLE_INPUT_SYSTEM
        private void Update()
        {
            Keyboard keys = Keyboard.current;
            if (keys == null) return;
            if (keys.spaceKey.wasPressedThisFrame) NextArrangement();
            if (keys.sKey.wasPressedThisFrame) NextPitches();
            if (keys.wKey.wasPressedThisFrame) NextRange();
            if (keys.aKey.wasPressedThisFrame) automatic = !automatic;
        }
#endif

        public string Status
        {
            get
            {
                StringBuilder s = new();
                s.Append("Arrangement: ").Append(Arrangement).Append(" (Space)   Pitches: ").Append(Pitches?.title ?? "?").Append(" (S)   Range: ").Append(Range).Append(" steps (W)   ")
                    .Append(automatic ? "changing by itself (A to stop)" : "still (A to change by itself)").AppendLine();
                if (layout != null) s.Append(layout.transform.childCount).Append(" elements, ").Append(Changes).Append(" changes so far").AppendLine();
                if (player != null) s.Append(player.Status);
                return s.ToString();
            }
        }
    }
}
