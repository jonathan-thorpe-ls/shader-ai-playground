// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.6, M1 S2 and M6).

using System.Threading;
using Sonosthesia.Sound.Engine;
using Unity.Burst;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Graph
{
    /// <summary>
    /// Runs one graph, and passes to another without a gap: the other's engine is made on the main
    /// thread and offered; the audio thread takes it at the start of a block, gives it the notes
    /// that are held, and fades from the one to the other; then the main thread takes the old one
    /// back and frees it. Two engines at most are alive. Nothing is allocated on the audio thread.
    /// </summary>
    public unsafe struct GraphPlayer : IRenderedEngine
    {
        public const float FadeSeconds = 0.02f;
        const int Chunk = 256;
        /// <summary>An event that only this player knows: from here on, what is sent is for the engine that was offered.</summary>
        const SynthEventKind ChangeKind = (SynthEventKind)200;

        /// <summary>Sent after <see cref="Offer"/>, among the other events, so that each reaches the program it was meant for.</summary>
        public static SynthEvent Change => new SynthEvent { kind = ChangeKind };

        /// <summary>What passes from the main thread to the audio thread with an engine.</summary>
        struct Handover
        {
            public GraphEngine* engine;
            public int serial;
            public fixed int destinations[AbsoluteValues.Capacity];
        }

        GraphEngine* _engine, _old;
        Handover* _handover;
        // An engine waits for the audio thread; an engine waits for the main thread.
        long _offered, _retired;
        /// <summary>The main thread's: an engine was offered and the one it replaces has not come back.</summary>
        bool _changing;
        int _serial, _fadeLeft, _fadeFrames;
        float* _left, _right;
        // What the engines before this one counted.
        long _dropped, _unmatched, _voiceDropped, _limited, _swaps;

        public GraphEngine* Engine => _engine;
        /// <summary>Which program plays: the number it was offered with.</summary>
        public int Serial => _serial;
        public bool IsFading => _old != null;
        public long Swaps => _swaps;

        public VoiceEventSink* VoiceEvents => _engine->VoiceEvents;
        public long Frame => _engine->Frame;
        public int ActiveVoices => _engine->ActiveVoices;
        public int QueuedEvents => _engine->QueuedEvents;
        public long EventsDropped => _dropped + _engine->EventsDropped;
        public long VoiceEventsUnmatched => _unmatched + _engine->VoiceEventsUnmatched;
        public long VoiceEventsDropped => _voiceDropped + _engine->VoiceEventsDropped;
        public long LimitedFrames => _limited + _engine->LimitedFrames;
        /// <summary>The shapes taken by the engine that plays.</summary>
        public long ShapesTaken => _engine->ShapesTaken;
        public int SortReadyVoiceEvents() => _engine->SortReadyVoiceEvents();
        public VoiceEvent ReadyVoiceEvent(int index) => _engine->ReadyVoiceEvent(index);
        public void ConsumeVoiceEvents(int count) => _engine->ConsumeVoiceEvents(count);

        /// <summary>Takes an engine over. Not real-time safe.</summary>
        public static GraphPlayer* Create(GraphEngine* engine, int serial = 1)
        {
            var p = EngineMemory.Alloc<GraphPlayer>(1);
            p->_engine = engine;
            p->_serial = serial;
            p->_fadeFrames = math.max(1, (int)(FadeSeconds * engine->SampleRate));
            p->_handover = EngineMemory.Alloc<Handover>(1);
            p->_left = EngineMemory.Alloc<float>(Chunk);
            p->_right = EngineMemory.Alloc<float>(Chunk);
            return p;
        }

        /// <summary>Frees the player and every engine it has, once the audio thread is done with it.</summary>
        public static void Destroy(GraphPlayer* p)
        {
            if (p == null) return;
            if (p->_offered != 0) GraphEngine.Destroy(p->_handover->engine);
            GraphEngine.Destroy((GraphEngine*)p->_retired);
            GraphEngine.Destroy(p->_old);
            GraphEngine.Destroy(p->_engine);
            EngineMemory.Free(p->_handover);
            EngineMemory.Free(p->_left);
            EngineMemory.Free(p->_right);
            EngineMemory.Free(p);
        }

        // ------------------------------------------------------------------ the main thread

        /// <summary>
        /// Offers an engine for another program, of the same sample rate and with its values set. False,
        /// and nothing is taken, while the last change is not over (<see cref="TryCollect"/>).
        /// <paramref name="destinations"/> says, for each destination of the program that plays, which
        /// of the new one's it is; 0 for none (<see cref="DestinationMap"/>).
        /// </summary>
        public bool Offer(GraphEngine* engine, int serial, int[] destinations)
        {
            if (_changing) return false;
            _changing = true;
            _handover->engine = engine;
            _handover->serial = serial;
            for (int d = 0; d < AbsoluteValues.Capacity; d++) _handover->destinations[d] = destinations != null && d < destinations.Length ? destinations[d] : 0;
            Volatile.Write(ref _offered, 1);
            return true;
        }

        public bool IsChanging => _changing;

        /// <summary>The engine that was replaced, once it has faded; the caller destroys it, and may then offer another.</summary>
        public bool TryCollect(out GraphEngine* engine)
        {
            engine = (GraphEngine*)Volatile.Read(ref _retired);
            if (engine == null) return false;
            Volatile.Write(ref _retired, 0);
            _changing = false;
            return true;
        }

        /// <summary>For each destination of one program, the same of another: the fixed ones, and the parameters by their names.</summary>
        public static int[] DestinationMap(SoundProgram from, SoundProgram to)
        {
            var map = new int[AbsoluteValues.Capacity];
            for (int d = 1; d < GraphLayout.ReservedDestinations; d++) map[d] = d;
            foreach (SoundParameter p in from.parameters)
            {
                int at = p.PerNote ? to.FindParameter(p.name) : -1;
                if (at >= 0) map[p.destination] = to.parameters[at].destination;
            }
            return map;
        }

        // ------------------------------------------------------------------ the audio thread

        /// <summary>Takes an engine that was offered: at the start of a block, or at a <see cref="Change"/> among its events.</summary>
        public void Begin()
        {
            if (_old != null || Volatile.Read(ref _offered) == 0) return;
            _old = _engine;
            _engine = _handover->engine;
            _serial = _handover->serial;
            _engine->limiterOn = _old->limiterOn;
            _dropped += _old->EventsDropped;
            _unmatched += _old->VoiceEventsUnmatched;
            _voiceDropped += _old->VoiceEventsDropped;
            _limited += _old->LimitedFrames;
            _engine->TakeOver(_old, _handover->destinations);
            _fadeLeft = _fadeFrames;
            _swaps++;
            Volatile.Write(ref _offered, 0);
        }

        /// <summary>
        /// Queues an event. A value or a shape names a cell of one program, which its
        /// <c>voiceId</c> says (0 for whichever plays): one for a program that is gone is not needed,
        /// since the engine that replaced it was made with every value set until then.
        /// </summary>
        public bool Enqueue(in SynthEvent e)
        {
            if (e.kind == ChangeKind)
            {
                Begin();
                return true;
            }
            bool ofProgram = e.kind == SynthEventKind.SetParameter || e.kind == SynthEventKind.RampParameter || e.kind == SynthEventKind.EnvelopeShape;
            return (ofProgram && e.voiceId > 0 && e.voiceId != _serial) || _engine->Enqueue(e);
        }

        public void Reset()
        {
            _engine->Reset();
            if (_old != null) _fadeLeft = 0;
        }

        public void Skip(long frames)
        {
            _engine->Skip(frames);
            if (_old != null) _fadeLeft = 0;
        }

        public VoiceState TakeVoiceState(int slot) => _engine->TakeVoiceState(slot);

        public void PoisonForTest() => _engine->PoisonForTest();

        /// <summary>Renders both channels, overwriting them; an effect's hold the sound it is applied to.</summary>
        public void Render(float* left, float* right, int frames)
        {
            for (int done = 0; done < frames;)
            {
                if (_old == null)
                {
                    _engine->Render(left + done, right + done, frames - done);
                    return;
                }
                int n = math.min(Chunk, math.min(frames - done, _fadeLeft));
                float* l = left + done;
                float* r = right + done;
                if (_engine->Kind == SoundGraphKind.Effect || _old->Kind == SoundGraphKind.Effect)
                    for (int i = 0; i < n; i++)
                    {
                        _left[i] = l[i];
                        _right[i] = r[i];
                    }
                if (n > 0)
                {
                    _engine->Render(l, r, n);
                    _old->Render(_left, _right, n);
                }
                float step = 1f / _fadeFrames;
                for (int i = 0; i < n; i++)
                {
                    float old = (_fadeLeft - i - 1) * step;
                    // One that went wrong is not let through.
                    float a = _left[i], b = _right[i];
                    l[i] = l[i] * (1f - old) + (math.isfinite(a) ? a : 0f) * old;
                    r[i] = r[i] * (1f - old) + (math.isfinite(b) ? b : 0f) * old;
                }
                _fadeLeft -= n;
                done += n;
                // What the notes of the old engine still say was said when they were taken over.
                _old->ConsumeVoiceEvents(int.MaxValue);
                if (_fadeLeft > 0) continue;
                long finished = (long)_old;
                _old = null;
                Volatile.Write(ref _retired, finished);
            }
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    public static unsafe class GraphPlayerBurst
    {
        /// <summary>A host block: what was offered is taken, then the sound.</summary>
        [BurstCompile(CompileSynchronously = true)]
        public static void Render(GraphPlayer* player, float* left, float* right, int frames)
        {
            player->Begin();
            player->Render(left, right, frames);
        }
    }
}
