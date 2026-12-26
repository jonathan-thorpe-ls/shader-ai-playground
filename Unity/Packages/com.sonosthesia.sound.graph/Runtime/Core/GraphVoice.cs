// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.5, M3).

using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Graph
{
    /// <summary>What every note of a graph reads: its program in native memory, and where the shared values are.</summary>
    unsafe struct GraphShared
    {
        /// <summary>What the notes' operations are run with; each note fills in its own part.</summary>
        public GraphRun run;
        public NativeOp* ops;
        public int opCount, soundCount;
        public int* updates;
        public int updateCount;
        /// <summary>How each destination moves; the note's own parameters after the fixed ones.</summary>
        public DestinationSpec* destinations;
        public int destinationCount;
        public int glide;
        public float tailSeconds;
        public bool gated, rings;
        /// <summary>The operations of the envelopes that end a note.</summary>
        public int* endings;
        public int endingCount;
    }

    /// <summary>
    /// One note of a graph: the life of a note as the fixed instruments have it (<see cref="NoteSlot"/>),
    /// around a list of operations. Updated every control block from its own start.
    /// </summary>
    /// <remarks>
    /// The note ends when the envelopes that shape its loudness have ended. When something may still
    /// ring then, it lasts until that is quiet, and once released at most the time its Voice Mix
    /// gives it. With no such envelope the gate itself opens and closes it.
    /// </remarks>
    unsafe struct GraphVoice : INoteVoice
    {
        const int Block = EngineLimits.ControlBlockFrames;
        const float QuietSeconds = 0.06f, Quiet = 3.2e-5f;
        /// <summary>Updates in which a gate with no envelope opens and closes: 5.3 ms at 48 kHz.</summary>
        const float GateStep = 1f / 8f;

        GraphShared* _shared;
        GraphRun _run;
        NoteSlot _note;
        LinearSmoother _glide;
        GateWriter _gateValue;
        fixed float _offsetValue[AbsoluteValues.Capacity];
        fixed float _offsetTarget[AbsoluteValues.Capacity];
        fixed float _offsetStep[AbsoluteValues.Capacity];
        fixed int _offsetLeft[AbsoluteValues.Capacity];
        fixed float _pendingOffsets[AbsoluteValues.Capacity];
        bool _offsetsOn, _pendingHasOffsets;
        bool _gate, _again, _fresh, _tail;
        int _untilUpdate, _tailLeft, _quietLeft;
        float _opening, _blockPeak, _basePitch;
        uint _random;

        public bool IsActive => _note.active;
        public bool IsFading => _note.fading;
        public bool HasPending => _note.hasPending;
        public long Age => _note.age;
        public long PendingAge => _note.pendingAge;
        public int SlotNoteId => _note.NoteId;
        public int Id => _note.SoundingId;
        public bool IsReleased => !_gate;
        public bool IsTail => _tail;
        internal int PendingId => _note.PendingId;
        internal float PendingPitch => _note.pendingPitch;
        internal float PendingVelocity => _note.pendingVelocity;
        internal float PendingOffset(int destination) => _pendingHasOffsets ? _pendingOffsets[destination] : 0f;
        public float TargetPitch => _glide.Target;
        public float Velocity => _note.velocity;
        public float ExpressionX => _note.expressionX.Target;
        public float ExpressionY => _note.expressionY.Target;
        /// <summary>A value of the note's, by its place: one of <see cref="GraphLayout"/>'s, a parameter's, or an operation's.</summary>
        public float Value(int control) => _run.note[control];

        internal void Init(GraphShared* shared, byte* states, float* lines, float* values, uint seed, VoiceEventSink* sink, int index)
        {
            _shared = shared;
            _run = shared->run;
            _run.note = _run.outputs = values;
            _run.states = states;
            _run.lines = lines;
            _note.Init(_run.sampleRate, _run.updateRate, sink, index);
            _glide.Init(_run.updateRate, 0f, 60f);
            uint noise = 0;
            for (int k = 0; k < shared->opCount; k++)
            {
                // Each noise of a note has a seed of its own, the first the note's.
                bool noisy = shared->ops[k].op.code == GraphOp.Noise;
                GraphOps.Create(ref _run, shared->ops[k], seed ^ (0x9E3779B9u * noise));
                if (noisy) noise++;
            }
            _random = seed * 747796405u + 2891336453u;
            if (_random == 0) _random = 1;
            Reset();
        }

        internal void SetBank(in GraphRun shared)
        {
            _run.tables = shared.tables;
            _run.tableCount = shared.tableCount;
            _run.samples = shared.samples;
            _run.sampleCount = shared.sampleCount;
        }

        internal void SetLevels(float* levels) => _run.levels = levels;

        internal VoiceState State
        {
            get
            {
                EnvelopeStage stage = !_note.active ? EnvelopeStage.Idle : !_gate ? EnvelopeStage.Release : EnvelopeStage.Sustain;
                float level = _note.active ? _note.velocity : 0f;
                if (_note.active && _shared->endingCount > 0)
                {
                    ref NativeOp first = ref _shared->ops[_shared->endings[0]];
                    if (_gate) stage = GraphOps.Stage(ref _run, first);
                    level *= _run.note[first.op.control];
                }
                return new VoiceState
                {
                    voiceId = _note.active ? _note.id : -1, stage = stage, level = level, pitch = _glide.Value, flags = _note.Flags(!_gate),
                    soundingPitch = _run.note[GraphLayout.NotePitch], pan = _run.pan, velocity = _note.velocity, startFrame = _note.startFrame, outputPeak = _note.peak, steps = -1,
                };
            }
        }

        internal float TakePeak() => _note.TakePeak();
        void INoteVoice.Emit(VoiceEventKind kind, long frame, int id, float value0, float value1, int other) => _note.Emit(kind, frame, id, value0, value1, other);
        internal void Emit(VoiceEventKind kind, long frame, int id) => _note.Emit(kind, frame, id);
        void INoteVoice.MarkStart(long frame) => _note.startFrame = frame;

        internal void Reset()
        {
            _note.Reset();
            ResetOffsets(null);
            _gate = _tail = false;
        }

        uint Draw()
        {
            // xorshift32 (G. Marsaglia, 2003).
            uint x = _random;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            return _random = x;
        }

        // ------------------------------------------------------------------ the note

        public void Start(int id, float pitch, float velocity, long age, float glideFrom)
        {
            _note.Begin(id, velocity, age);
            _glide.Init(_run.updateRate, Glide, glideFrom);
            _glide.SetTarget(pitch);
            for (int k = 0; k < _shared->opCount; k++) GraphOps.Start(ref _run, _shared->ops[k], Draw());
            ResetOffsets(null);
            _run.note[GraphLayout.NoteRandom] = Draw() * (2f / 4294967296f) - 1f;
            _run.levelTo = 0f;
            _run.factorsOn = false;
            _run.factorsChanged = true;
            _gateValue.Reset();
            _gate = true;
            _again = _tail = false;
            _opening = 0f;
            _fresh = true;
            _untilUpdate = 0;
        }

        float Glide => GraphLayout.IsOfNote(_shared->glide) ? 0f : _run.shared[_shared->glide];

        public void Retarget(int id, float pitch, float velocity, long age, bool restart)
        {
            if (id != _note.id)
            {
                ResetOffsets(null);
                _note.ClearControls();
                _run.note[GraphLayout.NoteRandom] = Draw() * (2f / 4294967296f) - 1f;
            }
            _note.id = id;
            _note.age = age;
            _note.velocity = math.saturate(velocity);
            _glide.SetTime(Glide);
            _glide.SetTarget(pitch);
            if (!restart) return;
            _again = _gate;
            _gate = true;
            _tail = false;
        }

        public void Fade() => _note.Fade();

        public void SetPending(int id, float pitch, float velocity, long age, float glideFrom)
        {
            _note.SetPending(id, pitch, velocity, age, glideFrom);
            for (int d = 0; d < AbsoluteValues.Capacity; d++) _pendingOffsets[d] = 0f;
            _pendingHasOffsets = false;
        }

        public bool NoteOff(int id) => _note.TakeNoteOff(id) && Release();
        public bool AllNotesOff() => _note.TakeAllNotesOff() && Release();

        bool Release()
        {
            if (!_gate) return false;
            _gate = false;
            return true;
        }

        internal void SetExpression(int id, int expression, float value) => _note.SetExpression(id, expression, value);

        /// <summary>The note goes on in another engine: its expressions are in force at once.</summary>
        internal void TakeOver(long startFrame, float x, float y)
        {
            _note.startFrame = startFrame;
            _note.expressionX.Reset(x);
            _note.expressionY.Reset(y);
        }

        // ------------------------------------------------------------------ what the note was sent

        void ResetOffsets(float* values)
        {
            _offsetsOn = false;
            for (int d = 0; d < AbsoluteValues.Capacity; d++)
            {
                float v = values != null && d > 0 ? values[d] : 0f;
                _offsetValue[d] = _offsetTarget[d] = v;
                _offsetLeft[d] = 0;
                _offsetsOn |= v != 0f;
            }
        }

        internal bool SetOffset(int id, int destination, float value, int updates)
        {
            if (destination <= 0 || destination >= _shared->destinationCount || !math.isfinite(value)) return false;
            float limit = _shared->destinations[destination].limit;
            value = math.clamp(value, -limit, limit);
            bool matched = false;
            if (_note.Sounds(id))
            {
                int n = math.max(1, updates);
                _offsetTarget[destination] = value;
                _offsetStep[destination] = (value - _offsetValue[destination]) / n;
                _offsetLeft[destination] = n;
                _offsetsOn = matched = true;
            }
            if (_note.Waits(id))
            {
                _pendingOffsets[destination] = value;
                _pendingHasOffsets = matched = true;
            }
            return matched;
        }

        /// <summary>The note's own base value of a destination; NaN returns it to the patch.</summary>
        internal bool SetValue(int id, int destination, float value, int updates)
        {
            if (destination <= 0 || destination >= _shared->destinationCount || math.isinf(value)) return false;
            DestinationSpec spec = _shared->destinations[destination];
            if (!math.isnan(value)) value = math.clamp(value, spec.min, spec.max);
            return _note.SetAbsolute(id, destination, value, updates, Base(destination, spec));
        }

        internal bool TryGetAbsolute(int destination, out float value) => _note.absolute.TryGet(destination, out value);
        internal float OffsetTarget(int destination) => _offsetTarget[destination];

        float Base(int destination, in DestinationSpec spec) =>
            spec.parameter >= 0 ? _run.shared[spec.parameter] : destination == GraphLayout.PitchDestination ? _glide.Value : destination == GraphLayout.LevelDestination ? 1f : 0f;

        void AdvanceOffsets()
        {
            if (!_offsetsOn) return;
            bool any = false;
            for (int d = 1; d < _shared->destinationCount; d++)
            {
                if (_offsetLeft[d] > 0)
                {
                    _offsetValue[d] += _offsetStep[d];
                    if (--_offsetLeft[d] == 0) _offsetValue[d] = _offsetTarget[d];
                    any = true;
                }
                else any |= _offsetValue[d] != 0f;
            }
            _offsetsOn = any;
        }

        float Destination(int d)
        {
            ref DestinationSpec spec = ref _shared->destinations[d];
            float value = _note.absolute.Has(d) ? _note.absolute.value[d] : Base(d, spec);
            return _offsetsOn ? spec.Moved(value, _offsetValue[d]) : value;
        }

        // ------------------------------------------------------------------ the control update

        /// <summary>True when the note is over.</summary>
        bool Finished()
        {
            if (_shared->gated) return !_gate && _opening <= 0f && _run.levelTo == 0f;
            for (int k = 0; k < _shared->endingCount; k++)
                if (GraphOps.IsRunning(ref _run, _shared->ops[_shared->endings[k]])) return false;
            if (_note.fading) return false;
            if (!_shared->rings) return true;
            int updates = (int)(QuietSeconds * _run.updateRate);
            if (!_tail)
            {
                _tail = true;
                _tailLeft = (int)(_shared->tailSeconds * _run.updateRate);
                _quietLeft = updates;
                return false;
            }
            _quietLeft = _blockPeak > Quiet ? updates : _quietLeft - 1;
            if (_quietLeft <= 0) return true;
            // A key that is held lets the sound ring; once it is not, what has not ended in time goes as a stolen note does.
            if (!_gate && --_tailLeft <= 0) _note.Fade();
            return false;
        }

        void Factors()
        {
            bool any = false;
            for (int k = 0; k < GraphLayout.Factors; k++)
            {
                float v = Destination(GraphLayout.FirstFactor + k);
                _run.factorsChanged |= v != _run.factors[k];
                _run.factors[k] = v;
                any |= v != 0f;
            }
            _run.factorsOn = any;
            _run.peakFactor = any ? StageFactors.PeakGain(_run.factors[(int)StageFactor.Peak]) : 1f;
        }

        void Update()
        {
            bool fresh = _fresh;
            _fresh = false;
            if (!fresh && Finished())
            {
                _note.active = false;
                return;
            }
            _blockPeak = 0f;
            _run.beatSeconds = _shared->run.beatSeconds;
            _run.tempo = _shared->run.tempo;
            _run.fresh = fresh;
            _note.absolute.Advance();
            AdvanceOffsets();
            float glided = _glide.Next();
            if (_note.absolute.Has(GraphLayout.PitchDestination)) glided = _note.absolute.value[GraphLayout.PitchDestination];
            float* values = _run.note;
            values[GraphLayout.NotePitch] = glided + _run.shared[GraphLayout.Bend] + (_offsetsOn ? _offsetValue[GraphLayout.PitchDestination] : 0f);
            values[GraphLayout.NoteVelocity] = _note.velocity;
            values[GraphLayout.NoteGate] = _gateValue.Next(_gate, _again);
            _again = false;
            values[GraphLayout.NoteX] = _note.expressionX.Next();
            values[GraphLayout.NoteY] = _note.expressionY.Next();
            for (int d = GraphLayout.ReservedDestinations; d < _shared->destinationCount; d++) values[GraphLayout.NoteValues + d - GraphLayout.ReservedDestinations] = Destination(d);
            if (_offsetsOn || _run.factorsOn || _run.factorsChanged || _note.absolute.mask != 0) Factors();
            _run.levelFrom = _run.levelTo;
            _run.levelTo = Destination(GraphLayout.LevelDestination);
            if (_shared->gated)
            {
                _opening = math.saturate(_opening + (_gate ? GateStep : -GateStep));
                _run.levelTo *= _opening;
            }
            else if (fresh) _run.levelFrom = _run.levelTo;

            for (int k = 0; k < _shared->updateCount; k++) GraphOps.Update(ref _run, _shared->ops[_shared->updates[k]]);
            _run.factorsChanged = false;
        }

        // ------------------------------------------------------------------ the sound

        /// <summary>Adds <paramref name="count"/> frames to what the notes are added into.</summary>
        internal void Render(int count, long frame)
        {
            _note.renderFrame = frame;
            _run.peak = 0f;
            for (int i = 0; i < count && _note.active;)
            {
                if (_untilUpdate == 0)
                {
                    Update();
                    if (!_note.active)
                    {
                        // This frame is the first silent one.
                        _note.Emit(VoiceEventKind.Ended, frame + i, _note.id);
                        break;
                    }
                    _untilUpdate = Block;
                }
                int step = Block - _untilUpdate, n = math.min(count - i, _untilUpdate);
                _run.fading = _note.fading;
                if (_note.fading)
                {
                    n = math.min(n, _note.fadeRemaining);
                    _run.fadeRemaining = _note.fadeRemaining;
                    _run.inverseFade = 1f / _note.fadeFrames;
                }
                Sound(_shared->ops, _shared->soundCount, ref _run, step, n, i);
                _blockPeak = math.max(_blockPeak, _run.peak);
                _note.peak = math.max(_note.peak, _run.peak);
                _run.peak = 0f;
                _untilUpdate -= n;
                i += n;
                if (!_note.fading || (_note.fadeRemaining -= n) > 0) continue;
                if (_note.EndFade(frame + i)) StartPending(frame + i);
            }
        }

        /// <summary>The operations of one side that make sound, in their order.</summary>
        internal static void Sound(NativeOp* ops, int count, ref GraphRun run, int step, int n, int offset)
        {
            for (int k = 0; k < count; k++)
            {
                ref NativeOp op = ref ops[k];
                if (op.op.code == GraphOp.FeedbackWrite) GraphOps.WriteFeedback(ref run, ops[op.op.data], run.Buffer(op.op.in0), step, n);
                else GraphOps.Process(ref run, op, step, n, offset);
                if (run.levels != null) TakeLevels(run.levels + 2 * k, ref run, op.op, n, offset);
            }
        }

        static void TakeLevels(float* levels, ref GraphRun run, in SoundOp op, int n, int offset)
        {
            // What the notes are added into is among the shared buffers: with the last note it is their sum.
            float* from = op.code == GraphOp.VoiceMix ? run.mixes + offset : run.buffers;
            if (op.out0 >= 0) levels[0] = math.max(levels[0], Peak(from + op.out0 * GraphRun.Block, n));
            if (op.out1 >= 0) levels[1] = math.max(levels[1], Peak(from + op.out1 * GraphRun.Block, n));
        }

        static float Peak(float* x, int n)
        {
            float peak = 0f;
            for (int i = 0; i < n; i++) peak = math.max(peak, math.abs(x[i]));
            return peak;
        }

        void StartPending(long frame)
        {
            Start(_note.pendingId, _note.pendingPitch, _note.pendingVelocity, _note.pendingAge, _note.pendingGlideFrom);
            if (_pendingHasOffsets) fixed (float* pending = _pendingOffsets) ResetOffsets(pending);
            _pendingHasOffsets = false;
            _note.BeginPending(frame);
        }
    }
}
