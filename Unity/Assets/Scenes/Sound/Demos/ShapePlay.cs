// SPDX-License-Identifier: MIT
// Origin: written for this project (sound phase 6 plan D11, M8: the ShapePlay scene).

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.UI;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// The mappings of the ShapePlay scene (sound phase 6, D11), apart from the scene so that tests
    /// can check them: where a key is touched sets the attack, how fast it is left the release,
    /// and the values of the sweep.
    /// </summary>
    public static class ShapePlayMapping
    {
        /// <summary>The attack at the top of a key (a nail: short) and at its foot (a palm: long), octaves.</summary>
        public const float TopAttack = -3f, FootAttack = 3f;
        /// <summary>The release of a key left still, and of one left at <see cref="FastLift"/> key heights a second or faster, octaves.</summary>
        public const float StillRelease = 1f, FastRelease = -3f;
        public const float FastLift = 4f;
        /// <summary>How long before the lift the pointer's speed is measured, seconds.</summary>
        public const float LiftWindow = 0.06f;

        /// <summary>The attack factor of a touch at <paramref name="height"/>: 0 at the top of the key, 1 at its foot.</summary>
        public static float Attack(float height) => Mathf.Lerp(TopAttack, FootAttack, Mathf.Clamp01(height));

        /// <summary>The release factor of a lift at <paramref name="keyHeightsPerSecond"/>.</summary>
        public static float Release(float keyHeightsPerSecond) =>
            Mathf.Lerp(StillRelease, FastRelease, Mathf.Clamp01(Mathf.Abs(keyHeightsPerSecond) / FastLift));

        /// <summary>The sweep: one note eleven times, one factor from its low end to its high end.</summary>
        public const int SweepNotes = 11;
        public const float SweepPitch = 64f, SweepVelocity = 0.8f;
        /// <summary>A note every <see cref="SweepPeriod"/> seconds, held <see cref="SweepHold"/>.</summary>
        public const float SweepPeriod = 1.2f, SweepHold = 0.5f;

        /// <summary>The sweep's range of a factor: ±3 octaves of time, a whole bend, most of the peak.</summary>
        public static float SweepRange(StageFactor factor) =>
            StageFactors.IsTime(factor) ? 3f : StageFactors.IsCurve(factor) ? 1f : 0.8f;

        public static float SweepValue(StageFactor factor, int note) =>
            Mathf.Lerp(-SweepRange(factor), SweepRange(factor), note / (float)(SweepNotes - 1));

        /// <summary>Whether a factor is sent with the note-off (it shapes the release) rather than with the note-on.</summary>
        public static bool AtRelease(StageFactor factor) => factor == StageFactor.Release || factor == StageFactor.ReleaseCurve;

        /// <summary>The stage of the segment that ends at <paramref name="point"/>, as the engine cuts an envelope (D2).</summary>
        public static EnvelopeSegmentStage StageOf(int point, int sustain, int loopStart, int loopEnd)
        {
            if (point <= 1) return EnvelopeSegmentStage.Attack;
            if (sustain >= 1) return point > sustain ? EnvelopeSegmentStage.Release : EnvelopeSegmentStage.Decay;
            if (loopStart >= 0 && loopEnd > loopStart) return point > loopEnd ? EnvelopeSegmentStage.Release : EnvelopeSegmentStage.Decay;
            return EnvelopeSegmentStage.Decay;
        }
    }

    /// <summary>
    /// The ShapePlay scene (sound phase 6, M8, D11): the wavetable instrument on keys of its own,
    /// where the height of the touch on a key sets the note's attack and the speed at which the
    /// key is left sets its release; a sweep that plays one note eleven times with one stage factor
    /// moving; and envelope 4 of the patch beside the last note's, on one time axis. The keyboard
    /// and MIDI inputs play the patch's route from velocity to the attack. Not in the scene menu.
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    public sealed class ShapePlay : MonoBehaviour
    {
        public WavetableSynthGenerator synth;
        /// <summary>The first and last notes of the keys.</summary>
        public int lowestNote = 60, highestNote = 72;
        /// <summary>The factor the sweep moves.</summary>
        public StageFactor sweepFactor = StageFactor.Attack;
        /// <summary>How a held key dragged sideways streams its bend: ramped (the default) or predicted (phase 6, D10).</summary>
        public StreamMode bendMode = StreamMode.Ramp;
        /// <summary>Semitones of bend per key width dragged.</summary>
        public float semitonesPerKey = 1f;

        /// <summary>The factors of the last note played from this scene, by <see cref="StageFactor"/> (envelope 4).</summary>
        public float[] LastFactors { get; } = new float[WavetableParameters.StageFactors];
        public int LastNote { get; private set; } = -1;
        public bool Sweeping => _sweepNext >= 0;
        /// <summary>The engine frame of the sweep's first note-on, or -1.</summary>
        public long SweepStartFrame { get; private set; } = -1;
        /// <summary>Notes of the sweep sent so far.</summary>
        public int SweepSent { get; private set; }
        /// <summary>The panel's root, as the renderer last gave it.</summary>
        public VisualElement Root { get; private set; }

        const int Envelope = 3;

        PanelRenderer _renderer;
        BreakpointEditor _patchGraph, _noteGraph;
        Label _status;
        DropdownField _factorChoice;
        readonly Dictionary<int, Touch> _touches = new Dictionary<int, Touch>();
        /// <summary>The sweep's note-offs still to send: frame, voice, the note's index in the sweep.</summary>
        readonly List<(long off, int id, int note)> _pendingOffs = new List<(long, int, int)>();
        int _sweepNext = -1;
        bool _graphDirty = true;
        (bool, int, int, float, float) _shown = (false, -1, -2, float.NaN, float.NaN);

        sealed class Touch
        {
            public int voiceId;
            public VisualElement key;
            public float startX, x;
            public readonly List<(float time, float y)> trail = new List<(float, float)>(64);
        }

        void Awake()
        {
            _renderer = GetComponent<PanelRenderer>();
            _renderer.RegisterUIReloadCallback(OnReload);
        }

        void OnDestroy()
        {
            if (_renderer != null) _renderer.UnregisterUIReloadCallback(OnReload);
        }

        void OnDisable()
        {
            // The scene's notes end with it (a capture restarts the source with the scene disabled).
            if (synth != null)
            {
                foreach (Touch t in _touches.Values) synth.NoteOff(t.voiceId);
                foreach (var (_, id, _) in _pendingOffs) synth.NoteOff(id);
            }
            _touches.Clear();
            _pendingOffs.Clear();
            _sweepNext = -1;
        }

        // ------------------------------------------------------------------ the sweep

        /// <summary>Starts the sweep of <see cref="sweepFactor"/>: its first note a tenth of a second from now.</summary>
        public bool StartSweep()
        {
            if (synth == null || synth.StreamFrame < 0 || synth.SampleRate <= 0) return false;
            SweepStartFrame = synth.StreamFrame + synth.SampleRate / 10;
            SweepSent = 0;
            _sweepNext = 0;
            return true;
        }

        public long SweepNoteFrame(int note) => SweepStartFrame + (long)Math.Round(note * ShapePlayMapping.SweepPeriod * synth.SampleRate);

        void Update()
        {
            if (synth == null) return;
            long now = synth.StreamFrame;
            int sr = synth.SampleRate;
            if (now < 0 || sr <= 0) return;
            long ahead = now + sr / 10;

            // The sweep is sent a tenth of a second ahead, at exact engine frames.
            Span<VoiceOffset> one = stackalloc VoiceOffset[1];
            while (_sweepNext >= 0 && SweepNoteFrame(_sweepNext) <= ahead)
            {
                long on = SweepNoteFrame(_sweepNext);
                float v = ShapePlayMapping.SweepValue(sweepFactor, _sweepNext);
                one[0] = WavetableSynthGenerator.Offset(Envelope, sweepFactor, v);
                bool atRelease = ShapePlayMapping.AtRelease(sweepFactor);
                int id = atRelease
                    ? synth.NoteOnAt(ShapePlayMapping.SweepPitch, ShapePlayMapping.SweepVelocity, on)
                    : synth.NoteOnAt(ShapePlayMapping.SweepPitch, ShapePlayMapping.SweepVelocity, on, one);
                long off = on + (long)Math.Round(ShapePlayMapping.SweepHold * sr);
                if (id > 0)
                {
                    _pendingOffs.Add((off, id, _sweepNext));
                    Array.Clear(LastFactors, 0, LastFactors.Length);
                    LastFactors[(int)sweepFactor] = v;
                    LastNote = id;
                    _graphDirty = true;
                }
                SweepSent++;
                _sweepNext = SweepSent < ShapePlayMapping.SweepNotes ? _sweepNext + 1 : -1;
            }
            for (int i = _pendingOffs.Count - 1; i >= 0; i--)
            {
                var (off, id, note) = _pendingOffs[i];
                if (off > ahead) continue;
                if (ShapePlayMapping.AtRelease(sweepFactor))
                {
                    // A release factor goes with the note-off: it shapes that release (M7).
                    one[0] = WavetableSynthGenerator.Offset(Envelope, sweepFactor, ShapePlayMapping.SweepValue(sweepFactor, note));
                    synth.NoteOffAt(id, off, one);
                }
                else synth.NoteOffAt(id, off);
                _pendingOffs.RemoveAt(i);
            }

            // A held key dragged sideways bends its note, streamed once a frame in the mode chosen.
            foreach (Touch t in _touches.Values)
            {
                float width = Mathf.Max(1f, t.key.layout.width);
                synth.StreamVoiceParameter(t.voiceId, WavetableDestination.Pitch, (t.x - t.startX) / width * semitonesPerKey, bendMode);
            }

            if (_graphDirty) RefreshGraphs();
            var shown = (Sweeping, SweepSent, LastNote, LastFactors[(int)StageFactor.Attack], LastFactors[(int)StageFactor.Release]);
            if (_status != null && !shown.Equals(_shown))
            {
                _shown = shown;
                _status.text = Sweeping
                    ? $"Sweep of {sweepFactor}: note {SweepSent} of {ShapePlayMapping.SweepNotes}"
                    : LastNote > 0 ? $"Last note: attack {shown.Item4:+0.0;-0.0} oct, release {shown.Item5:+0.0;-0.0} oct"
                    : "Touch a key high for a short attack, low for a long one; leave it fast for a short release; drag it sideways to bend it.";
            }
        }

        // ------------------------------------------------------------------ the keys

        void PressKey(VisualElement key, int pitch, PointerDownEvent e)
        {
            if (synth == null || _touches.ContainsKey(e.pointerId)) return;
            float height = key.layout.height > 0 ? e.localPosition.y / key.layout.height : 0.5f;
            float attack = ShapePlayMapping.Attack(height);
            Span<VoiceOffset> shape = stackalloc VoiceOffset[1];
            shape[0] = WavetableSynthGenerator.Offset(Envelope, StageFactor.Attack, attack);
            int id = synth.NoteOn(pitch, 0.8f, shape);
            if (id <= 0) return;
            var touch = new Touch { voiceId = id, key = key, startX = e.position.x, x = e.position.x };
            touch.trail.Add((Time.unscaledTime, e.position.y));
            _touches[e.pointerId] = touch;
            key.CapturePointer(e.pointerId);
            key.AddToClassList("shape-play__key--down");
            Array.Clear(LastFactors, 0, LastFactors.Length);
            LastFactors[(int)StageFactor.Attack] = attack;
            LastNote = id;
            _graphDirty = true;
        }

        void MoveKey(PointerMoveEvent e)
        {
            if (!_touches.TryGetValue(e.pointerId, out Touch t)) return;
            t.x = e.position.x;
            t.trail.Add((Time.unscaledTime, e.position.y));
            float cut = Time.unscaledTime - 4f * ShapePlayMapping.LiftWindow;
            while (t.trail.Count > 2 && t.trail[0].time < cut) t.trail.RemoveAt(0);
        }

        void LiftKey(int pointerId, Vector2 position)
        {
            if (!_touches.TryGetValue(pointerId, out Touch t)) return;
            _touches.Remove(pointerId);
            t.key.ReleasePointer(pointerId);
            t.key.RemoveFromClassList("shape-play__key--down");
            float now = Time.unscaledTime;
            t.trail.Add((now, position.y));
            int first = t.trail.Count - 1;
            while (first > 0 && now - t.trail[first - 1].time <= ShapePlayMapping.LiftWindow) first--;
            float dt = now - t.trail[first].time;
            float keyHeight = Mathf.Max(1f, t.key.layout.height);
            float speed = dt > 1e-3f ? (position.y - t.trail[first].y) / keyHeight / dt : 0f;
            float release = ShapePlayMapping.Release(speed);
            Span<VoiceOffset> shape = stackalloc VoiceOffset[1];
            shape[0] = WavetableSynthGenerator.Offset(Envelope, StageFactor.Release, release);
            synth.NoteOff(t.voiceId, shape);
            if (t.voiceId == LastNote)
            {
                LastFactors[(int)StageFactor.Release] = release;
                _graphDirty = true;
            }
        }

        // ------------------------------------------------------------------ the panel

        void OnReload(PanelRenderer renderer, VisualElement root, int version)
        {
            _touches.Clear();
            Root = root;
            VisualElement host = root.Q("shapePlay") ?? root;
            host.Clear();

            var bar = new VisualElement { name = "bar" };
            bar.AddToClassList("shape-play__bar");
            var title = new Label("ShapePlay") { name = "sceneName" };
            title.AddToClassList("shape-play__title");
            bar.Add(title);
            var names = new List<string>(Enum.GetNames(typeof(StageFactor)));
            _factorChoice = new DropdownField("Sweep", names, (int)sweepFactor) { name = "sweepFactor" };
            _factorChoice.RegisterValueChangedCallback(e =>
            {
                if (Enum.TryParse(e.newValue, out StageFactor f)) sweepFactor = f;
            });
            bar.Add(_factorChoice);
            var sweep = new Button(() => StartSweep()) { name = "sweep", text = "Play sweep" };
            sweep.AddToClassList("shape-play__button");
            bar.Add(sweep);
            var predict = new Toggle("Predict streams") { name = "predict", value = bendMode == StreamMode.Predict };
            predict.RegisterValueChangedCallback(e => bendMode = e.newValue ? StreamMode.Predict : StreamMode.Ramp);
            bar.Add(predict);
            _status = new Label { name = "status" };
            _status.AddToClassList("shape-play__status");
            bar.Add(_status);
            host.Add(bar);

            var graphs = new VisualElement { name = "graphs" };
            graphs.AddToClassList("shape-play__graphs");
            _patchGraph = Graph(graphs, "patchGraph", "The patch's amplitude envelope");
            _noteGraph = Graph(graphs, "noteGraph", "The last note's");
            host.Add(graphs);

            var keys = new VisualElement { name = "keys" };
            keys.AddToClassList("shape-play__keys");
            for (int pitch = lowestNote; pitch <= highestNote; pitch++)
            {
                int p = pitch;
                var key = new VisualElement { name = "key" + pitch };
                key.AddToClassList("shape-play__key");
                bool black = Array.IndexOf(new[] { 1, 3, 6, 8, 10 }, pitch % 12) >= 0;
                if (black) key.AddToClassList("shape-play__key--black");
                key.Add(new Label(NoteName(pitch)) { pickingMode = PickingMode.Ignore });
                key.RegisterCallback<PointerDownEvent>(e => PressKey(key, p, e));
                key.RegisterCallback<PointerMoveEvent>(MoveKey);
                key.RegisterCallback<PointerUpEvent>(e => LiftKey(e.pointerId, e.position));
                key.RegisterCallback<PointerCancelEvent>(e => LiftKey(e.pointerId, e.position));
                keys.Add(key);
            }
            host.Add(keys);
            _graphDirty = true;
        }

        static BreakpointEditor Graph(VisualElement parent, string name, string caption)
        {
            var column = new VisualElement();
            column.AddToClassList("shape-play__graph");
            column.Add(new Label(caption));
            var graph = new BreakpointEditor { name = name, pickingMode = PickingMode.Ignore };
            graph.AddToClassList("shape-play__envelope");
            column.Add(graph);
            parent.Add(column);
            return graph;
        }

        static string NoteName(int pitch) =>
            new[] { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" }[pitch % 12] + (pitch / 12 - 1);

        /// <summary>
        /// Envelope 4 of the patch, and the same through the last note's factors as the engine reads
        /// it (<see cref="BreakpointEnvelope.EffectiveTime"/> and <see cref="BreakpointEnvelope.EffectiveCurve"/>),
        /// its levels times its peak gain; both on the longer one's span.
        /// </summary>
        public void EffectiveEnvelope(float[] times, float[] levels, float[] curves, out int count, out int sustain, out int loopStart, out int loopEnd)
        {
            var e = new BreakpointEnvelope();
            e.Init(1500f);
            count = Mathf.Clamp((int)synth.GetParameterTarget(WavetableParameters.EnvelopeBase(Envelope)), 2, BreakpointEnvelope.MaxPoints);
            sustain = (int)synth.GetParameterTarget(WavetableParam.Env4Sustain) - 1;
            loopStart = (int)synth.GetParameterTarget(WavetableParam.Env4LoopStart) - 1;
            loopEnd = (int)synth.GetParameterTarget(WavetableParam.Env4LoopEnd) - 1;
            e.SetCount(count);
            for (int p = 0; p < count; p++)
            {
                WavetableParam t = WavetableParameters.PointTime(Envelope, p);
                e.SetPoint(p, synth.GetParameterTarget(t), synth.GetParameterTarget(t + 1), synth.GetParameterTarget(t + 2));
            }
            e.SetStageFactors(LastFactors[(int)StageFactor.Attack], LastFactors[(int)StageFactor.Decay], LastFactors[(int)StageFactor.Release],
                LastFactors[(int)StageFactor.AttackCurve], LastFactors[(int)StageFactor.ReleaseCurve]);
            float peak = StageFactors.PeakGain(LastFactors[(int)StageFactor.Peak]);
            for (int p = 0; p < count; p++)
            {
                EnvelopeSegmentStage stage = ShapePlayMapping.StageOf(p, sustain, loopStart, loopEnd);
                times[p] = p == 0 ? e.TimeOf(0) : e.EffectiveTime(p, stage);
                levels[p] = Mathf.Clamp01(e.LevelOf(p) * peak);
                curves[p] = p == 0 ? 0f : e.EffectiveCurve(p, stage);
            }
        }

        void RefreshGraphs()
        {
            if (_patchGraph == null || synth == null) return;
            _graphDirty = false;
            var times = new float[BreakpointEnvelope.MaxPoints];
            var levels = new float[BreakpointEnvelope.MaxPoints];
            var curves = new float[BreakpointEnvelope.MaxPoints];
            float[] saved = (float[])LastFactors.Clone();
            Array.Clear(LastFactors, 0, LastFactors.Length);
            EffectiveEnvelope(times, levels, curves, out int count, out int sustain, out int loopStart, out int loopEnd);
            Fill(_patchGraph, times, levels, curves, count, sustain, loopStart, loopEnd);
            Array.Copy(saved, LastFactors, saved.Length);
            EffectiveEnvelope(times, levels, curves, out count, out sustain, out loopStart, out loopEnd);
            Fill(_noteGraph, times, levels, curves, count, sustain, loopStart, loopEnd);
            float span = Mathf.Max(_patchGraph.Model.NaturalSpan, _noteGraph.Model.NaturalSpan);
            _patchGraph.fixedSpan = span;
            _noteGraph.fixedSpan = span;
        }

        static void Fill(BreakpointEditor graph, float[] times, float[] levels, float[] curves, int count, int sustain, int loopStart, int loopEnd)
        {
            graph.SetStructureWithoutNotify(count, sustain, loopStart, loopEnd);
            for (int p = 0; p < count; p++)
            {
                graph.SetPointWithoutNotify(BreakpointField.Time, p, times[p]);
                graph.SetPointWithoutNotify(BreakpointField.Level, p, levels[p]);
                graph.SetPointWithoutNotify(BreakpointField.Curve, p, curves[p]);
            }
        }
    }
}
