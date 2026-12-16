// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 4 plan §5.6, M12). Mode ratios derived here: a string's
// are whole multiples; a free-free bar's are (βk / β1)², βk the roots of cos β cosh β = 1 of the
// Euler-Bernoulli beam (4.7300408, 7.8532046, 10.9956078, 14.1371655, 17.2787597, then
// (2k + 1) π / 2 to within 1e-7); a plate's are those of a thin rectangular plate simply supported
// on its edges, f ∝ (m / a)² + (n / b)², with sides 1 and 1.3 so that no two modes coincide, sorted.
// Position weights sin(π k x) are a string's mode shapes, used for all three bodies.

using Sonosthesia.Sound.Dsp;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Engine
{
    /// <summary>One contact's state for display (phase 4 plan §5.6).</summary>
    public struct ContactState
    {
        /// <summary>The contact's identifier; -1 for a free slot.</summary>
        public int contactId;
        /// <summary>True while the contact touches; false once released (its excitation fading) or free.</summary>
        public bool touching;
        public float speed;
        public float pressure;
        public float position;
        /// <summary>The largest |excitation| since the state was last taken.</summary>
        public float excitationPeak;
    }

    /// <summary>Named event factories for the resonator, over <see cref="SynthEvent"/> (phase 4 plan §5.6).</summary>
    public static class ResonatorEvents
    {
        public static SynthEvent ContactOn(long time, int contactId, float position, float pressure) =>
            new SynthEvent { time = time, kind = SynthEventKind.NoteOn, voiceId = contactId, value0 = position, value1 = pressure };

        public static SynthEvent ContactOff(long time, int contactId) => SynthEvent.NoteOff(time, contactId);

        public static SynthEvent AllContactsOff(long time) => SynthEvent.AllNotesOff(time);

        /// <summary>A contact's speed, pressure or position ramps to <paramref name="value"/> over <paramref name="rampFrames"/>.</summary>
        public static SynthEvent Contact(long time, int contactId, ContactParam parameter, float value, int rampFrames) =>
            new SynthEvent { time = time, kind = SynthEventKind.VoiceParameter, voiceId = contactId, parameter = (int)parameter, value0 = value, value1 = rampFrames };

        public static SynthEvent Strike(long time, float position, float strength) =>
            new SynthEvent { time = time, kind = SynthEventKind.Strike, voiceId = -1, value0 = position, value1 = strength };

        public static SynthEvent Set(long time, ResonatorParam parameter, float value) =>
            new SynthEvent { time = time, kind = SynthEventKind.SetParameter, parameter = (int)parameter, value0 = value };

        public static SynthEvent Ramp(long time, ResonatorParam parameter, float value, int rampFrames) =>
            new SynthEvent { time = time, kind = SynthEventKind.RampParameter, parameter = (int)parameter, value0 = value, value1 = rampFrames };
    }

    /// <summary>
    /// An instrument with no notes (phase 4 plan §5.6): a body of up to 32 modes, excited by up to
    /// four contacts that scrape it and by strikes. A contact begins with a <c>NoteOn</c> (its
    /// position and pressure), moves by <c>VoiceParameter</c> events (speed, pressure, position,
    /// each with a ramp) and ends with a <c>NoteOff</c>, after which its excitation fades over
    /// 5 ms while the body rings on. A strike is a short pulse at its exact frame. The same shape
    /// as <see cref="SubtractiveSynth"/>: native memory (<see cref="Create"/>,
    /// <see cref="Destroy"/>), <see cref="Enqueue"/> and <see cref="Render"/> real-time safe,
    /// 32-frame control blocks at multiples of 32 engine frames, rendering cut at control
    /// boundaries and event times, so the output does not depend on the host's block size.
    /// </summary>
    /// <remarks>
    /// Signal path: each contact's <see cref="ScrapeExciter"/> and each strike's pulse feed the
    /// <see cref="ModalBank"/> with weights sin(π k x) for mode k (1-based) at their position x;
    /// a contact's weights also carry √(1 − r²) of each mode (r its per-sample decay), so that a
    /// steady scrape sounds as loud whatever the decay time. The modes' gains are the brightness
    /// tilt, normalised so their squares sum to one (the sum of the modes is then divided by the
    /// square root of the mode count, as the plan asks), and they are panned alternately by
    /// <c>Width</c>. Then the reverb, the master gain and, when on, the limiter.
    /// </remarks>
    public unsafe struct ScrapedResonator
    {
        public const int ControlBlockFrames = SubtractiveSynth.ControlBlockFrames;
        /// <summary>Contacts that touch at once.</summary>
        public const int MaxContacts = 4;
        /// <summary>Contact slots: one more than <see cref="MaxContacts"/>, for a contact fading while the one that replaced it starts.</summary>
        public const int ContactSlots = MaxContacts + 1;
        /// <summary>Strikes that can overlap (each lasts at most 5 ms).</summary>
        public const int StrikeSlots = 3;
        public const int Inputs = ContactSlots + StrikeSlots;
        public const float FadeSeconds = 0.005f;
        /// <summary>The weight a contact's excitation drives the modes with, before √(1 − r²). With the strike's, set so that the bound of rule 8 holds: four contacts at full speed and pressure and strikes every 10 ms peak at 0.80 at the default master gain, at the worst of Shape, DecaySeconds and Brightness (M12; twice these gave 1.59).</summary>
        public const float ScrapeDrive = 1f;
        /// <summary>The weight a strike's pulse (of unit area) drives the modes with.</summary>
        public const float StrikeDrive = 0.25f;
        /// <summary>The shortest decay a mode is given, however high and damped.</summary>
        public const float MinModeDecaySeconds = 0.005f;
        const float InvControlBlock = 1f / ControlBlockFrames;
        const int MaxModes = ModalBank.MaxModes;
        const int Shapes = 3;
        /// <summary>The plate's sides, 1 and this: not a simple ratio, so no two of its modes coincide.</summary>
        const float PlateAspect = 1.3f;

        struct Contact
        {
            public ScrapeExciter exciter;
            public LinearSmoother speed, pressure, position;
            public int id;
            public bool active, touching;
            public long age;
            /// <summary>Control updates left in the release fade; the excitation's pressure is scaled by fade / FadeUpdates.</summary>
            public int fade;
            public float peak;
            public float weightPosition;
        }

        struct Strike
        {
            public int remaining, length;
            public float amplitude;
            public long age;
            public bool active;
        }

        float _sampleRate;
        float _updateRate;
        long _frame;
        long _lastGlobalUpdate;

        LinearSmoother* _smoothers;
        float* _values;
        SynthEvent* _queueStorage;
        EventQueue _queue;
        VoiceEventSink* _sink;

        Contact* _contacts;
        Strike* _strikes;
        float* _scratch;
        float4* _bankMemory;
        ModalBank _bank;
        /// <summary>log2 of each mode's ratio to the lowest, per shape: [shape * 32 + k].</summary>
        float* _logRatios;
        float* _frequencies;
        float* _contactNorm;
        float* _reverbMemory;
        FdnReverb _reverb;
        bool _reverbActive;
        PeakLimiter _limiter;
        /// <summary>The output limiter, after the master gain. The host turns it on; offline renders choose.</summary>
        public bool limiterOn;
        /// <summary>
        /// True (the default): a contact's weights move linearly across the control block when its
        /// position moves, sample by sample; false: they step at the block's start. Phase 4, M12: the
        /// steps measured on signal Z6 (Design §10.13).
        /// </summary>
        public bool interpolateWeights;

        float _masterFrom, _masterTo;
        int _fadeUpdates;
        long _ageCounter;
        long _resets, _steals, _unmatched;
        int _modes;
        // The body as last computed, to recompute only when it moves.
        float _bodyTune, _bodyShape, _bodyModes, _bodyDecay, _bodyDamping, _bodyBrightness, _bodyWidth;
        bool _bodyValid;

        public float SampleRate => _sampleRate;
        public long Frame => _frame;
        public long EventsDropped => _queue.Dropped;
        public int QueuedEvents => _queue.Count;
        public long Resets => _resets;
        /// <summary>Contacts that began with four touching, taking the oldest one's place.</summary>
        public long Steals => _steals;
        /// <summary>Contact events for an identifier that is not touching or fading: ignored and counted.</summary>
        public long VoiceEventsUnmatched => _unmatched;
        public long VoiceEventsDropped => _sink->dropped;
        public int PendingVoiceEvents => _sink->count;
        public long LimitedFrames => _limiter.LimitedFrames;
        public float LowestLimiterGain => _limiter.LowestGain;
        /// <summary>Modes sounding (the <c>Modes</c> parameter as last applied).</summary>
        public int ModeCount => _modes;

        public int SortReadyVoiceEvents() => _sink->SortReady(_frame);
        public VoiceEvent ReadyVoiceEvent(int index) => _sink->items[index];
        public void ConsumeVoiceEvents(int count) => _sink->Consume(count);

        public float Value(ResonatorParam parameter) => _values[(int)parameter];
        public float Target(ResonatorParam parameter) => _smoothers[(int)parameter].Target;

        /// <summary>The frequency of mode <paramref name="k"/> (0-based) as last applied; 0 beyond the mode count.</summary>
        public float ModeFrequency(int k) => (uint)k < (uint)_modes ? _frequencies[k] : 0f;

        /// <summary>The peak of mode <paramref name="k"/> since the peaks were last taken, before the pan.</summary>
        public float ModePeak(int k) => _bank.Peak(k);

        /// <summary>Clears every mode's peak (the host calls it after reading them, once per block).</summary>
        public void TakeModePeaks() => _bank.ClearPeaks();

        /// <summary>The weight of input <paramref name="input"/> (a contact slot, then the strike slots) on mode <paramref name="k"/>, for tests.</summary>
        public float Weight(int input, int k) => _bank.Weight(input, k);

        public int ActiveContacts
        {
            get
            {
                int n = 0;
                for (int c = 0; c < ContactSlots; c++) if (_contacts[c].active) n++;
                return n;
            }
        }

        public ContactState ContactStateAt(int slot)
        {
            ref Contact c = ref _contacts[slot];
            return new ContactState
            {
                contactId = c.active ? c.id : -1, touching = c.active && c.touching,
                speed = c.speed.Value, pressure = c.pressure.Value, position = c.position.Value, excitationPeak = c.peak,
            };
        }

        /// <summary>A slot's state, then clears its excitation peak (the host calls it for every slot once per block).</summary>
        public ContactState TakeContactState(int slot)
        {
            ContactState s = ContactStateAt(slot);
            _contacts[slot].peak = 0f;
            return s;
        }

        static T* Alloc<T>(int count) where T : unmanaged
        {
            long bytes = sizeof(T) * (long)count;
            var p = (T*)UnsafeUtility.Malloc(bytes, 16, Allocator.Persistent);
            UnsafeUtility.MemClear(p, bytes);
            return p;
        }

        /// <summary>A free-free bar's k-th root of cos β cosh β = 1 (0-based).</summary>
        static double BarBeta(int k)
        {
            switch (k)
            {
                case 0: return 4.7300408;
                case 1: return 7.8532046;
                case 2: return 10.9956078;
                case 3: return 14.1371655;
                case 4: return 17.2787597;
                default: return (2 * k + 3) * math.PI_DBL / 2;
            }
        }

        /// <summary>The ratio of mode <paramref name="k"/> (0-based) to the lowest, for a whole shape 0 (string), 1 (bar) or 2 (plate). Managed; not for the audio thread.</summary>
        public static double ModeRatio(int shape, int k)
        {
            if (shape <= 0) return k + 1;
            if (shape == 1)
            {
                double b = BarBeta(k) / BarBeta(0);
                return b * b;
            }
            var plate = new System.Collections.Generic.List<double>();
            for (int m = 1; m <= 16; m++)
                for (int n = 1; n <= 16; n++)
                    plate.Add(m * m + n * n / (PlateAspect * PlateAspect));
            plate.Sort();
            return plate[k] / plate[0];
        }

        /// <summary>Allocates and initialises a resonator. Not real-time safe.</summary>
        public static ScrapedResonator* Create(float sampleRate, uint seed = 1)
        {
            ScrapedResonator* s = Alloc<ScrapedResonator>(1);
            s->_sampleRate = sampleRate;
            s->_updateRate = sampleRate / ControlBlockFrames;
            s->_lastGlobalUpdate = -1;
            s->_smoothers = Alloc<LinearSmoother>(ResonatorParameters.Count);
            s->_values = Alloc<float>(ResonatorParameters.Count);
            s->_queueStorage = Alloc<SynthEvent>(EventQueue.Capacity);
            s->_queue.Init(s->_queueStorage);
            s->_sink = Alloc<VoiceEventSink>(1);
            s->_sink->items = Alloc<VoiceEvent>(VoiceEventSink.Capacity);
            s->_contacts = Alloc<Contact>(ContactSlots);
            s->_strikes = Alloc<Strike>(StrikeSlots);
            s->_scratch = Alloc<float>(Inputs * ControlBlockFrames);
            s->_bankMemory = Alloc<float4>(ModalBank.Float4sFor(MaxModes, Inputs));
            s->_bank.Init(s->_bankMemory, MaxModes, Inputs, sampleRate);
            s->_logRatios = Alloc<float>(Shapes * MaxModes);
            for (int shape = 0; shape < Shapes; shape++)
                for (int k = 0; k < MaxModes; k++)
                    s->_logRatios[shape * MaxModes + k] = (float)math.log2(ModeRatio(shape, k));
            s->_frequencies = Alloc<float>(MaxModes);
            s->_contactNorm = Alloc<float>(MaxModes);
            s->_reverbMemory = Alloc<float>(FdnReverb.RequiredFloats(sampleRate));
            s->_reverb.Init(s->_reverbMemory, sampleRate);
            s->_limiter.Init(sampleRate);
            s->_fadeUpdates = math.max(1, (int)math.ceil(FadeSeconds * sampleRate * InvControlBlock));
            for (int p = 0; p < ResonatorParameters.Count; p++)
            {
                ParamSpec spec = ResonatorParameters.Spec((ResonatorParam)p);
                s->_smoothers[p].Init(s->_updateRate, spec.smoothingSeconds, spec.defaultValue);
                s->_values[p] = spec.defaultValue;
            }
            for (int c = 0; c < ContactSlots; c++)
            {
                s->_contacts[c].exciter.Init(sampleRate, seed * 16 + (uint)c);
                s->_contacts[c].speed.Init(s->_updateRate, 0f, 0f);
                s->_contacts[c].pressure.Init(s->_updateRate, 0f, 0f);
                s->_contacts[c].position.Init(s->_updateRate, 0f, 0.5f);
                s->_contacts[c].id = -1;
            }
            s->interpolateWeights = true;
            s->_masterFrom = s->_masterTo = SubtractiveSynth.DbToGain(s->_values[(int)ResonatorParam.MasterGainDb]);
            s->UpdateBody();
            return s;
        }

        public static void Destroy(ScrapedResonator* s)
        {
            if (s == null) return;
            UnsafeUtility.Free(s->_smoothers, Allocator.Persistent);
            UnsafeUtility.Free(s->_values, Allocator.Persistent);
            UnsafeUtility.Free(s->_queueStorage, Allocator.Persistent);
            UnsafeUtility.Free(s->_sink->items, Allocator.Persistent);
            UnsafeUtility.Free(s->_sink, Allocator.Persistent);
            UnsafeUtility.Free(s->_contacts, Allocator.Persistent);
            UnsafeUtility.Free(s->_strikes, Allocator.Persistent);
            UnsafeUtility.Free(s->_scratch, Allocator.Persistent);
            UnsafeUtility.Free(s->_bankMemory, Allocator.Persistent);
            UnsafeUtility.Free(s->_logRatios, Allocator.Persistent);
            UnsafeUtility.Free(s->_frequencies, Allocator.Persistent);
            UnsafeUtility.Free(s->_contactNorm, Allocator.Persistent);
            UnsafeUtility.Free(s->_reverbMemory, Allocator.Persistent);
            UnsafeUtility.Free(s, Allocator.Persistent);
        }

        /// <summary>Sets a parameter's value and target at once, clamped, without smoothing. Control side, before rendering.</summary>
        public void Initialise(ResonatorParam parameter, float value)
        {
            int p = (int)parameter;
            if (p < 0 || p >= ResonatorParameters.Count) return;
            float v = ResonatorParameters.Spec(parameter).Clamp(value);
            _smoothers[p].Reset(v);
            _values[p] = v;
            if (parameter == ResonatorParam.MasterGainDb) _masterFrom = _masterTo = SubtractiveSynth.DbToGain(v);
            _bodyValid = false;
            UpdateBody();
        }

        public bool Enqueue(in SynthEvent e) => _queue.Push(e);

        /// <summary>For tests of a host's safety stage: the body's state becomes NaN until <see cref="Reset"/>.</summary>
        public void PoisonForTest() => _bank.PoisonForTest();

        /// <summary>Silences the body, ends every contact and strike, clears the reverb (the host's safety stage). Parameters, queue and clock are kept.</summary>
        public void Reset()
        {
            for (int c = 0; c < ContactSlots; c++)
            {
                if (_contacts[c].active) Emit(VoiceEventKind.Ended, _contacts[c].id, c);
                EndContact(c);
            }
            for (int k = 0; k < StrikeSlots; k++) EndStrike(k);
            _bank.Reset();
            _reverb.Clear();
            _reverbActive = false;
            _limiter.Reset();
            _resets++;
        }

        void Emit(VoiceEventKind kind, int id, int slot, float value0 = 0f, float value1 = 0f, int other = -1) =>
            _sink->Add(VoiceEvent.Make(kind, _frame, id, slot, value0, value1, other));

        /// <summary>Renders <paramref name="frames"/> frames of both channels, overwriting them.</summary>
        public void Render(float* left, float* right, int frames)
        {
            int done = 0;
            while (done < frames)
            {
                while (_queue.TryPopDue(_frame, out SynthEvent e)) Apply(e);

                int phase = (int)(_frame & (ControlBlockFrames - 1));
                if (phase == 0 && _lastGlobalUpdate != _frame)
                {
                    GlobalUpdate();
                    _lastGlobalUpdate = _frame;
                }

                int n = math.min(frames - done, ControlBlockFrames - phase);
                long next = _queue.NextTime;
                if (next > _frame && next - _frame < n) n = (int)(next - _frame);

                float* l = left + done;
                float* r = right + done;
                RenderInputs(n);
                _bank.Process(_scratch, ControlBlockFrames, l, r, n);
                ProcessReverb(l, r, n);
                float from = _masterFrom, delta = _masterTo - _masterFrom;
                for (int i = 0; i < n; i++)
                {
                    float gain = from + delta * ((phase + i + 1) * InvControlBlock);
                    l[i] *= gain;
                    r[i] *= gain;
                }
                if (limiterOn) _limiter.Process(l, r, n);

                _frame += n;
                done += n;
                EndFinishedStrikes();
            }
        }

        /// <summary>The contacts' excitations and the strikes' pulses for the next <paramref name="n"/> frames, into their scratch rows.</summary>
        void RenderInputs(int n)
        {
            for (int c = 0; c < ContactSlots; c++)
            {
                ref Contact contact = ref _contacts[c];
                if (!contact.active) continue;
                float* row = _scratch + c * ControlBlockFrames;
                contact.exciter.Render(row, n);
                float peak = contact.peak;
                for (int i = 0; i < n; i++) peak = math.max(peak, math.abs(row[i]));
                contact.peak = peak;
            }
            for (int k = 0; k < StrikeSlots; k++)
            {
                ref Strike strike = ref _strikes[k];
                if (!strike.active) continue;
                float* row = _scratch + (ContactSlots + k) * ControlBlockFrames;
                float w = 2f * math.PI / strike.length;
                for (int i = 0; i < n; i++)
                {
                    int j = strike.length - strike.remaining;
                    row[i] = strike.remaining > 0 ? strike.amplitude * 0.5f * (1f - math.cos(w * (j + 0.5f))) : 0f;
                    if (strike.remaining > 0) strike.remaining--;
                }
            }
        }

        /// <summary>A strike whose pulse is over stops driving the modes.</summary>
        void EndFinishedStrikes()
        {
            for (int k = 0; k < StrikeSlots; k++)
                if (_strikes[k].active && _strikes[k].remaining <= 0) EndStrike(k);
        }

        void EndStrike(int k)
        {
            _strikes[k].active = false;
            _strikes[k].remaining = 0;
            for (int m = 0; m < MaxModes; m++) _bank.SetWeight(ContactSlots + k, m, 0f);
        }

        void EndContact(int c)
        {
            ref Contact contact = ref _contacts[c];
            contact.active = false;
            contact.touching = false;
            contact.id = -1;
            contact.peak = 0f;
            contact.exciter.Reset();
            for (int m = 0; m < MaxModes; m++) _bank.SetWeight(c, m, 0f);
        }

        void GlobalUpdate()
        {
            for (int p = 0; p < ResonatorParameters.Count; p++) _values[p] = _smoothers[p].Next();
            _masterFrom = _masterTo;
            _masterTo = SubtractiveSynth.DbToGain(_values[(int)ResonatorParam.MasterGainDb]);
            _reverb.SetDecay(_values[(int)ResonatorParam.ReverbDecaySeconds]);
            bool bodyChanged = UpdateBody();
            _bank.StartRamps(ControlBlockFrames);
            float roughness = _values[(int)ResonatorParam.Roughness];
            for (int c = 0; c < ContactSlots; c++)
            {
                ref Contact contact = ref _contacts[c];
                if (!contact.active) continue;
                if (!contact.touching)
                {
                    if (contact.fade <= 0)
                    {
                        // The fade's last block has been rendered: the contact ends.
                        Emit(VoiceEventKind.Ended, contact.id, c);
                        EndContact(c);
                        continue;
                    }
                    contact.fade--;
                }
                float speed = contact.speed.Next();
                float pressure = contact.pressure.Next();
                float position = contact.position.Next();
                float fade = contact.touching ? 1f : contact.fade / (float)_fadeUpdates;
                contact.exciter.Begin(speed, pressure * fade, roughness, ControlBlockFrames);
                if (bodyChanged || position != contact.weightPosition) SetContactWeights(c, position, interpolateWeights);
            }
        }

        /// <summary>
        /// Recomputes the modes from the body's parameters when one of them moved (and the pans
        /// when <c>Width</c> did). True when the modes changed, so the contacts' weights follow.
        /// </summary>
        bool UpdateBody()
        {
            float tune = _values[(int)ResonatorParam.Tune], shape = _values[(int)ResonatorParam.Shape];
            float modes = math.round(_values[(int)ResonatorParam.Modes]), decay = _values[(int)ResonatorParam.DecaySeconds];
            float damping = _values[(int)ResonatorParam.Damping], brightness = _values[(int)ResonatorParam.Brightness];
            float width = _values[(int)ResonatorParam.Width];
            if (!_bodyValid || width != _bodyWidth)
            {
                for (int k = 0; k < MaxModes; k++)
                {
                    bool even = (k & 1) == 0;
                    _bank.SetPan(k, even ? 1f : 1f - width, even ? 1f - width : 1f);
                }
                _bodyWidth = width;
            }
            if (_bodyValid && tune == _bodyTune && shape == _bodyShape && modes == _bodyModes && decay == _bodyDecay &&
                damping == _bodyDamping && brightness == _bodyBrightness)
                return false;
            _bodyValid = true;
            _bodyTune = tune;
            _bodyShape = shape;
            _bodyModes = modes;
            _bodyDecay = decay;
            _bodyDamping = damping;
            _bodyBrightness = brightness;

            _modes = math.clamp((int)modes, ResonatorParameters.MinModes, MaxModes);
            float f0 = 440f * math.exp2((tune - 69f) / 12f);
            int lower = math.clamp((int)math.floor(shape), 0, Shapes - 2);
            float t = math.saturate(shape - lower);
            float* a = _logRatios + lower * MaxModes, b = a + MaxModes;
            // Gains: the tilt, normalised so their squares sum to one over the sounding modes.
            float sumSquares = 0f;
            for (int k = 0; k < _modes; k++)
            {
                float logRatio = a[k] + (b[k] - a[k]) * t;
                float g = math.exp2(brightness * logRatio);
                _contactNorm[k] = g; // the gain for now; the norm below
                sumSquares += g * g;
            }
            float normalise = math.rsqrt(math.max(sumSquares, 1e-30f));
            for (int k = 0; k < MaxModes; k++)
            {
                float logRatio = a[k] + (b[k] - a[k]) * t;
                float t60 = math.max(MinModeDecaySeconds, decay * math.exp2(-2f * damping * logRatio));
                float f = f0 * math.exp2(logRatio);
                _frequencies[k] = f;
                if (k >= _modes)
                {
                    // A mode beyond the count keeps its frequency and decay but is no longer
                    // driven (gain 0, no weights), so it rings out rather than stopping.
                    _bank.SetMode(k, f, t60, 0f);
                    _contactNorm[k] = 0f;
                    continue;
                }
                _bank.SetMode(k, f, t60, _contactNorm[k] * normalise);
                // √(1 − r²) of the mode, r = 10^(−3 / (T60 fs)).
                float r = math.pow(10f, -3f / math.max(1f, t60 * _sampleRate));
                _contactNorm[k] = math.sqrt(math.max(0f, 1f - r * r));
            }
            return true;
        }

        /// <summary>A contact's weights for its position: at once, or over the control block that starts now (<paramref name="ramp"/>).</summary>
        void SetContactWeights(int c, float position, bool ramp = false)
        {
            _contacts[c].weightPosition = position;
            float x = math.PI * math.saturate(position);
            for (int k = 0; k < MaxModes; k++)
            {
                float w = k < _modes ? ScrapeDrive * _contactNorm[k] * math.sin(x * (k + 1)) : 0f;
                if (ramp) _bank.RampWeight(c, k, w);
                else _bank.SetWeight(c, k, w);
            }
        }

        void SetStrikeWeights(int slot, float position)
        {
            float x = math.PI * math.saturate(position);
            for (int k = 0; k < MaxModes; k++)
                _bank.SetWeight(ContactSlots + slot, k, k < _modes ? StrikeDrive * math.sin(x * (k + 1)) : 0f);
        }

        void ProcessReverb(float* l, float* r, int n)
        {
            float mix = _values[(int)ResonatorParam.ReverbMix];
            if (mix <= 0f)
            {
                if (_reverbActive)
                {
                    _reverb.Clear();
                    _reverbActive = false;
                }
                return;
            }
            _reverbActive = true;
            for (int i = 0; i < n; i++)
            {
                _reverb.Next(0.5f * (l[i] + r[i]), out float wl, out float wr);
                l[i] = l[i] * (1f - mix) + wl * mix;
                r[i] = r[i] * (1f - mix) + wr * mix;
            }
        }

        void Apply(in SynthEvent e)
        {
            switch (e.kind)
            {
                case SynthEventKind.NoteOn:
                    ContactOn(e.voiceId, e.value0, e.value1);
                    break;
                case SynthEventKind.NoteOff:
                {
                    bool matched = false;
                    for (int c = 0; c < ContactSlots; c++)
                    {
                        if (!_contacts[c].active || !_contacts[c].touching || _contacts[c].id != e.voiceId) continue;
                        Release(c);
                        matched = true;
                    }
                    if (!matched) _unmatched++;
                    break;
                }
                case SynthEventKind.AllNotesOff:
                    for (int c = 0; c < ContactSlots; c++)
                        if (_contacts[c].active && _contacts[c].touching) Release(c);
                    break;
                case SynthEventKind.SetParameter:
                    if (e.parameter >= 0 && e.parameter < ResonatorParameters.Count)
                    {
                        float value = ResonatorParameters.Spec((ResonatorParam)e.parameter).Clamp(e.value0);
                        _smoothers[e.parameter].SetTarget(value);
                        _values[e.parameter] = _smoothers[e.parameter].Value;
                    }
                    break;
                case SynthEventKind.RampParameter:
                    if (e.parameter >= 0 && e.parameter < ResonatorParameters.Count)
                    {
                        ParamSpec spec = ResonatorParameters.Spec((ResonatorParam)e.parameter);
                        float value = spec.Clamp(e.value0);
                        if (spec.smoothingSeconds <= 0f) _smoothers[e.parameter].SetTarget(value);
                        else _smoothers[e.parameter].SetTargetOver(value, SubtractiveSynth.RampUpdates(e.value1));
                        _values[e.parameter] = _smoothers[e.parameter].Value;
                    }
                    break;
                case SynthEventKind.VoiceParameter:
                {
                    bool matched = false;
                    int updates = SubtractiveSynth.RampUpdates(e.value1);
                    float value = math.saturate(e.value0);
                    for (int c = 0; c < ContactSlots; c++)
                    {
                        ref Contact contact = ref _contacts[c];
                        if (!contact.active || contact.id != e.voiceId) continue;
                        matched = true;
                        switch ((ContactParam)e.parameter)
                        {
                            case ContactParam.Speed: contact.speed.SetTargetOver(value, updates); break;
                            case ContactParam.Pressure: contact.pressure.SetTargetOver(value, updates); break;
                            case ContactParam.Position: contact.position.SetTargetOver(value, updates); break;
                        }
                    }
                    if (!matched) _unmatched++;
                    break;
                }
                case SynthEventKind.Strike:
                    StrikeNow(math.saturate(e.value0), math.saturate(e.value1));
                    break;
            }
        }

        void Release(int c)
        {
            _contacts[c].touching = false;
            _contacts[c].fade = _fadeUpdates;
            Emit(VoiceEventKind.Released, _contacts[c].id, c);
        }

        /// <summary>
        /// A contact begins: in a free slot, or, with four touching, in place of the oldest, which
        /// fades over 5 ms in its own slot (a contact already fading in the only other slot is cut).
        /// </summary>
        void ContactOn(int id, float position, float pressure)
        {
            int touching = 0, free = -1;
            for (int c = 0; c < ContactSlots; c++)
            {
                if (!_contacts[c].active)
                {
                    if (free < 0) free = c;
                }
                else if (_contacts[c].touching) touching++;
            }
            if (touching >= MaxContacts)
            {
                int oldest = -1;
                for (int c = 0; c < ContactSlots; c++)
                    if (_contacts[c].active && _contacts[c].touching && (oldest < 0 || _contacts[c].age < _contacts[oldest].age)) oldest = c;
                _steals++;
                Emit(VoiceEventKind.Stolen, _contacts[oldest].id, oldest, other: id);
                _contacts[oldest].touching = false;
                _contacts[oldest].fade = _fadeUpdates;
            }
            if (free < 0)
            {
                // Every slot busy: the oldest fading contact is cut.
                for (int c = 0; c < ContactSlots; c++)
                    if (_contacts[c].active && !_contacts[c].touching && (free < 0 || _contacts[c].age < _contacts[free].age)) free = c;
                Emit(VoiceEventKind.Ended, _contacts[free].id, free);
                EndContact(free);
            }
            ref Contact contact = ref _contacts[free];
            position = math.saturate(position);
            pressure = math.saturate(pressure);
            contact.active = true;
            contact.touching = true;
            contact.id = id;
            contact.age = ++_ageCounter;
            contact.fade = 0;
            contact.peak = 0f;
            contact.speed.Reset(0f);
            contact.pressure.Reset(pressure);
            contact.position.Reset(position);
            contact.exciter.Reset();
            // The rest of this control block: speed 0, the pressure rising from 0.
            int remaining = ControlBlockFrames - (int)(_frame & (ControlBlockFrames - 1));
            contact.exciter.Begin(0f, pressure, _values[(int)ResonatorParam.Roughness], remaining);
            SetContactWeights(free, position);
            Emit(VoiceEventKind.Started, id, free, position, pressure);
        }

        void StrikeNow(float position, float strength)
        {
            int slot = -1;
            for (int k = 0; k < StrikeSlots; k++)
                if (!_strikes[k].active) { slot = k; break; }
            if (slot < 0)
            {
                slot = 0;
                for (int k = 1; k < StrikeSlots; k++)
                    if (_strikes[k].age < _strikes[slot].age) slot = k;
            }
            float hardness = _values[(int)ResonatorParam.Hardness];
            float seconds = ResonatorParameters.LongestPulseSeconds *
                            math.pow(ResonatorParameters.ShortestPulseSeconds / ResonatorParameters.LongestPulseSeconds, hardness);
            int length = math.max(1, (int)math.round(seconds * _sampleRate));
            ref Strike strike = ref _strikes[slot];
            strike.active = true;
            strike.length = length;
            strike.remaining = length;
            // A Hann pulse of L samples sums to L / 2: unit area.
            strike.amplitude = strength * 2f / length;
            strike.age = ++_ageCounter;
            SetStrikeWeights(slot, position);
            Emit(VoiceEventKind.Struck, -1, ContactSlots + slot, position, strength);
        }
    }

    /// <summary>Burst-compiled entry point of the resonator, so offline renders run the code the audio thread will.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public static unsafe class ScrapedResonatorBurst
    {
        [BurstCompile(CompileSynchronously = true)]
        public static void RenderStereo(ScrapedResonator* resonator, float* left, float* right, int frames) =>
            resonator->Render(left, right, frames);
    }
}
