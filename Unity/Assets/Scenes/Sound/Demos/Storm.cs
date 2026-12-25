// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.14, M19: the Storm environment).

using System.Collections.Generic;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// <c>Storm</c>, the electrifying environment (phase 5 plan §5.14): a ring of six electrodes of
    /// alternate polarity gathers charge at a rate the energy sets. When the charges of two of
    /// opposite polarity pass the threshold together, an arc joins them for 0.2 to 2 seconds: a
    /// jagged line redrawn every frame, played by one of a pool of four wavetable emitters placed
    /// at its middle (a fifth arc waits for one to be free). Its length gives the pitch, its
    /// jitter the table position and warp, its decaying current the level, insert and feedback.
    /// A hum at the centre opens its filter with the total charge. Each discharge throws twelve
    /// steel balls, which strike three hanging plates and the floor and scrape the floor as they
    /// roll (four resonator emitters, strikes timed from the physics step). Holding an electrode
    /// charges it; letting go discharges it to the nearest of opposite polarity.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public sealed class Storm : MonoBehaviour, IEnvironmentTouch
    {
        public EnvironmentDirector director;
        public StormElectrode[] electrodes = new StormElectrode[0];
        public List<StormArc> arcs = new List<StormArc>();
        public SoundEmitter hum;
        public NoteSynthState humState;
        public List<StormPlate> plates = new List<StormPlate>();
        public List<StormBall> balls = new List<StormBall>();
        public StormMapping mapping = StormMapping.Default;

        [Header("Charge")]
        [Tooltip("Charge gathered per second by a held electrode, whatever the energy.")]
        public float holdRate = 1.5f;
        [Tooltip("How far each electrode's rate wanders round the mood's (0: all equal).")]
        public float rateSpread = 0.6f;
        [Tooltip("Speed of that wander, per second.")]
        public float rateWander = 0.3f;
        [Tooltip("The sum of two charges at a discharge that gives an arc of full current.")]
        public float fullCurrent = 1f;
        [Tooltip("Off: arcs come only from touch and Discharge (tests).")]
        public bool autoDischarge = true;
        [Tooltip("Requests held while every arc emitter is busy; more are refused.")]
        public int maxWaiting = 8;
        [Tooltip("A released electrode with less charge than this does not discharge.")]
        public float minTouchCharge = 0.05f;
        [Tooltip("The charge rate crosses its mood range as energy to this power: the low energies give rare sparks, the top is unchanged.")]
        public float rateCurve = 2f;

        [Header("Arcs")]
        public int arcPoints = 16;
        [Tooltip("How far an arc's path strays from the straight line, as a share of its length, at full current.")]
        public float jag = 0.12f;
        [Tooltip("Velocity of the arcs' notes.")]
        public float velocity = 0.8f;
        [Tooltip("Impulse given to the balls at each end of an arc of full current, in N·s, falling off over the radius along the floor; thrown away from the point under the end, with throwUp as the upward part.")]
        public float throwImpulse = 2f;
        public float throwRadius = 4.5f;
        public float throwUp = 1f;

        [Header("Debris")]
        [Tooltip("Radius of the floor plate, in metres: a contact's position is its distance from the centre over this.")]
        public float floorRadius = 4.4f;
        public float settleSeconds = 0.06f;
        [Tooltip("Shortest time between two strikes of one ball, in seconds: the small bounces after a landing do not strike.")]
        public float strikeGap = 0.1f;
        [Tooltip("Speed under which a rolling ball counts as still, in m/s.")]
        public float stillSpeed = 0.05f;
        [Tooltip("Seconds still before its scrape ends.")]
        public float stillSeconds = 0.3f;
        [Tooltip("Balls that leave the floor come back within this radius of the centre.")]
        public float respawnRadius = 1.5f;
        [Tooltip("Slope of the dished floor at its rim: a ball on the floor is pulled toward the centre by this share of its weight times its distance over the floor's radius, so the debris gathers between the electrodes.")]
        public float dish = 0.12f;

        [Header("Touch")]
        [Tooltip("A press whose ray passes within this distance of an electrode's tip takes it.")]
        public float grabRadius = 0.6f;

        [Header("Visuals")]
        public float arcWidth = 0.02f, arcGain = 0.1f;
        public float electrodeGlowFloor = 0.2f, chargeGlow = 1.2f, bandGlow = 1.2f;
        public float flashSeconds = 0.4f, flashGlow = 3f;
        [Tooltip("Share of the flash the floor shows: it is struck many times a second and fills the view.")]
        public float floorFlash = 0.1f;

        /// <summary>The moods' values this scene reads.</summary>
        public const string ChargeRateValue = "chargeRate", ThresholdValue = "threshold", StepsValue = "steps", TempoValue = "tempo";

        static readonly int EmissionColour = Shader.PropertyToID("_EmissionColor");

        struct Request
        {
            public int a, b;
            public float current;
        }

        readonly StepStrikes _strikes = new StepStrikes();
        readonly List<Request> _waiting = new List<Request>(16);
        MaterialPropertyBlock _block;
        VoiceState[] _voices;
        System.Random _random;
        int[] _scaleNotes = new int[0];
        int _scaleCount;
        int _humVoice;
        float _humNote;

        public StepStrikes Strikes => _strikes;
        /// <summary>Arcs waiting for a free emitter now, and the most that waited at once.</summary>
        public int Waiting => _waiting.Count;
        public int MostWaiting { get; private set; }
        public int RequestsRefused { get; private set; }
        public long ArcsStarted { get; private set; }
        public long ContactsStarted { get; private set; }
        public int HumVoice => _humVoice;
        public float HumNote => _humNote;
        public float HumCutoffSent { get; private set; }
        public float TotalCharge { get; private set; }

        public WavetableSynthGenerator HumSynth => hum != null ? hum.generator as WavetableSynthGenerator : null;
        public StormPlate Floor
        {
            get
            {
                foreach (StormPlate p in plates) if (p != null && p.floor) return p;
                return null;
            }
        }

        void Awake()
        {
            _block = new MaterialPropertyBlock();
            _voices = new VoiceState[WavetableSynth.SlotCount];
            _random = new System.Random(7);
            _scaleNotes = new int[128];
            for (int i = 0; i < electrodes.Length; i++) if (electrodes[i] != null) electrodes[i].index = i;
            for (int i = 0; i < plates.Count; i++) if (plates[i] != null) plates[i].index = i;
            for (int i = 0; i < balls.Count; i++) if (balls[i] != null) { balls[i].scene = this; balls[i].index = i; }
            foreach (StormArc arc in arcs)
            {
                if (arc == null) continue;
                arc.points = new Vector3[arcPoints];
                arc.previous = new Vector3[arcPoints];
                if (arc.line != null) { arc.line.positionCount = arcPoints; arc.line.enabled = false; }
            }
        }

        void OnEnable()
        {
            if (director != null) director.MoodChanged += OnMoodChanged;
        }

        /// <summary>Ends every note and contact, so the scene enabled again starts new ones (the kit's capture restarts the generators).</summary>
        void OnDisable()
        {
            if (director != null) director.MoodChanged -= OnMoodChanged;
            foreach (StormArc arc in arcs)
            {
                if (arc == null || !arc.Active) continue;
                if (arc.VoiceId > 0 && arc.Synth != null) arc.Synth.NoteOff(arc.VoiceId);
                arc.VoiceId = 0;
                arc.Active = false;
                if (arc.line != null) arc.line.enabled = false;
            }
            if (_humVoice > 0 && HumSynth != null) HumSynth.NoteOff(_humVoice);
            _humVoice = 0;
            ResonatorGenerator floor = Floor != null ? Floor.Resonator : null;
            foreach (StormBall b in balls)
            {
                if (b == null || b.ContactId <= 0) continue;
                if (floor != null) floor.ContactOff(b.ContactId);
                b.ContactId = 0;
            }
            _waiting.Clear();
        }

        void Start()
        {
            if (director != null && director.MoodIndex >= 0) OnMoodChanged(director.MoodIndex);
        }

        float Value(string name, float fallback) => director != null ? director.Value(name, fallback) : fallback;

        float MoodConstant(string valueName, float fallback)
        {
            EnvironmentMood mood = director != null ? director.Mood : null;
            return mood != null && mood.TryValue(valueName, 0f, out float v) ? v : fallback;
        }

        /// <summary>A new mood: the scale's notes listed, the tempo set, the hum's note replaced next frame.</summary>
        void OnMoodChanged(int index)
        {
            EnvironmentMood mood = director != null ? director.Mood : null;
            _scaleCount = 0;
            if (mood != null)
            {
                for (int d = -64; d < 64 && _scaleCount < _scaleNotes.Length; d++)
                {
                    int n = mood.Note(d);
                    if (n >= 0 && n < 128) _scaleNotes[_scaleCount++] = n;
                }
            }
            float tempo = MoodConstant(TempoValue, 0f);
            if (tempo > 0f)
            {
                // One tempo for every arc's step modulator, so the storm plays a figure.
                foreach (StormArc arc in arcs)
                {
                    WavetableSynthGenerator synth = arc != null ? arc.Synth : null;
                    if (synth == null) continue;
                    synth.SetParameter(WavetableParam.Tempo, tempo);
                    synth.SetParameter(WavetableParam.Modulator1Sync, 1f);
                    synth.SetParameter(WavetableParam.Modulator1Division, (float)SyncDivision.Sixteenth);
                }
            }
            if (_humVoice > 0 && HumSynth != null) HumSynth.NoteOff(_humVoice);
            _humVoice = 0;
        }

        /// <summary>The note of the scale nearest <paramref name="pitch"/> (the pitch itself with no scale).</summary>
        public float NearestScaleNote(float pitch)
        {
            if (_scaleCount == 0) return pitch;
            float best = _scaleNotes[0];
            for (int i = 1; i < _scaleCount; i++)
                if (Mathf.Abs(_scaleNotes[i] - pitch) < Mathf.Abs(best - pitch)) best = _scaleNotes[i];
            return best;
        }

        // ---- Arcs ----

        bool PairBusy(int a, int b)
        {
            foreach (StormArc arc in arcs)
                if (arc != null && arc.Active && ((arc.A == a && arc.B == b) || (arc.A == b && arc.B == a))) return true;
            foreach (Request r in _waiting)
                if ((r.a == a && r.b == b) || (r.a == b && r.b == a)) return true;
            return false;
        }

        /// <summary>
        /// Asks for an arc between electrodes <paramref name="a"/> and <paramref name="b"/> with a
        /// current from 0 to 1. It starts this frame if an arc emitter is free, otherwise it waits
        /// for one. False if the pair already has an arc or a request, or too many wait.
        /// </summary>
        public bool Discharge(int a, int b, float current)
        {
            if (a == b || a < 0 || b < 0 || a >= electrodes.Length || b >= electrodes.Length) return false;
            if (PairBusy(a, b)) return false;
            if (_waiting.Count >= maxWaiting) { RequestsRefused++; return false; }
            _waiting.Add(new Request { a = a, b = b, current = Mathf.Clamp01(current) });
            MostWaiting = Mathf.Max(MostWaiting, _waiting.Count);
            return true;
        }

        StormArc FreeArc()
        {
            foreach (StormArc arc in arcs)
                if (arc != null && !arc.Active && arc.Synth != null && arc.Synth.StreamFrame >= 0) return arc;
            return null;
        }

        void StartArc(StormArc arc, Request r)
        {
            WavetableSynthGenerator synth = arc.Synth;
            long frame = synth.StreamFrame;
            StormElectrode ea = electrodes[r.a], eb = electrodes[r.b];
            Vector3 pa = ea.Tip, pb = eb.Tip;
            arc.A = r.a;
            arc.B = r.b;
            arc.StartCurrent = r.current;
            arc.Current = r.current;
            arc.Duration = mapping.Duration(r.current);
            arc.Elapsed = 0f;
            arc.Length = Vector3.Distance(pa, pb);
            arc.transform.position = 0.5f * (pa + pb);
            // Each pair has its degree of the scale, from two below the root to four above.
            int degree = (r.a + 2 * r.b) % 7 - 2;
            arc.BaseNote = director != null ? director.Note(degree) : 60 + degree;
            arc.VoiceId = synth.NoteOnAt(arc.BaseNote, velocity, frame);
            arc.StartFrame = frame;
            arc.EndFrame = -1;
            arc.StartRenderedFrame = Time.frameCount;
            arc.Starts++;
            arc.Active = true;
            ArcsStarted++;
            ea.Charge = 0f;
            eb.Charge = 0f;
            ea.Discharges++;
            eb.Discharges++;
            Path(arc, pa, pb, 1f);
            System.Array.Copy(arc.points, arc.previous, arc.points.Length);
            Throw(pa, r.current);
            Throw(pb, r.current);
        }

        void EndArc(StormArc arc)
        {
            WavetableSynthGenerator synth = arc.Synth;
            long frame = synth != null ? synth.StreamFrame : -1;
            if (arc.VoiceId > 0 && synth != null)
            {
                if (frame >= 0) synth.NoteOffAt(arc.VoiceId, frame);
                else synth.NoteOff(arc.VoiceId);
            }
            arc.EndFrame = frame;
            arc.VoiceId = 0;
            arc.Active = false;
            if (arc.line != null) arc.line.enabled = false;
        }

        /// <summary>A jagged path from <paramref name="a"/> to <paramref name="b"/>, part new and part last frame's.</summary>
        void Path(StormArc arc, Vector3 a, Vector3 b, float renew)
        {
            int n = arc.points.Length;
            float amplitude = jag * arc.Length * (0.4f + 0.6f * arc.Current);
            for (int k = 0; k < n; k++)
            {
                float t = n > 1 ? k / (float)(n - 1) : 0f;
                Vector3 straight = Vector3.Lerp(a, b, t);
                float envelope = Mathf.Sin(Mathf.PI * t);
                var offset = new Vector3(Signed(), Signed(), Signed()) * (amplitude * envelope);
                Vector3 fresh = straight + offset;
                arc.points[k] = renew >= 1f ? fresh : Vector3.Lerp(arc.previous[k], fresh, renew);
            }
            arc.points[0] = a;
            arc.points[n - 1] = b;
        }

        float Signed() => (float)(_random.NextDouble() * 2.0 - 1.0);

        void Throw(Vector3 at, float current)
        {
            float impulse = throwImpulse * current;
            if (impulse <= 0f) return;
            // Not AddExplosionForce: the ends are tips above the floor, so an explosion there pushes
            // the balls lying under them down. Each ball is thrown away from the point under the
            // end, with an upward part, falling off with its distance along the floor.
            foreach (StormBall b in balls)
            {
                if (b == null || b.Body == null) continue;
                Vector3 d = b.Body.position - at;
                d.y = 0f;
                float distance = d.magnitude;
                if (distance >= throwRadius) continue;
                Vector3 away = distance > 1e-4f ? d / distance : Vector3.forward;
                Vector3 direction = (away + Vector3.up * throwUp).normalized;
                b.Body.AddForce(direction * (impulse * (1f - distance / throwRadius)), ForceMode.Impulse);
            }
        }

        void UpdateArc(StormArc arc, float dt, float steps)
        {
            arc.Elapsed += dt;
            if (arc.Elapsed >= arc.Duration)
            {
                EndArc(arc);
                return;
            }
            arc.Current = arc.StartCurrent * Mathf.Exp(-3f * arc.Elapsed / Mathf.Max(arc.Duration, 1e-3f));
            Vector3 pa = electrodes[arc.A].Tip, pb = electrodes[arc.B].Tip;
            arc.Length = Vector3.Distance(pa, pb);
            System.Array.Copy(arc.points, arc.previous, arc.points.Length);
            Path(arc, pa, pb, 0.25f + 0.75f * (float)_random.NextDouble());
            float jitter = 0f;
            for (int k = 1; k < arc.points.Length - 1; k++) jitter += Vector3.Distance(arc.points[k], arc.previous[k]);
            arc.Jitter = arc.points.Length > 2 ? jitter / (arc.points.Length - 2) : 0f;

            float free = mapping.Pitch(arc.Length);
            float stepped = NearestScaleNote(arc.BaseNote + free) - arc.BaseNote;
            var sent = new StormArc.Offsets
            {
                pitch = Mathf.Lerp(free, stepped, steps),
                position = mapping.Position(arc.Jitter),
                warp = mapping.Warp(arc.Jitter),
                level = mapping.Level(arc.Current),
                insert = mapping.Insert(arc.Current),
                feedback = mapping.Feedback(arc.Current),
            };
            arc.Sent = sent;
            WavetableSynthGenerator synth = arc.Synth;
            synth.StreamVoiceParameter(arc.VoiceId, WavetableDestination.Pitch, sent.pitch);
            synth.StreamVoiceParameter(arc.VoiceId, WavetableDestination.Position, sent.position);
            synth.StreamVoiceParameter(arc.VoiceId, WavetableDestination.Osc1Warp, sent.warp);
            synth.StreamVoiceParameter(arc.VoiceId, WavetableDestination.Level, sent.level);
            synth.StreamVoiceParameter(arc.VoiceId, WavetableDestination.Insert1Amount, sent.insert);
            synth.StreamVoiceParameter(arc.VoiceId, WavetableDestination.FeedbackAmount, sent.feedback);
            ShowArc(arc, synth);
        }

        void ShowArc(StormArc arc, WavetableSynthGenerator synth)
        {
            int n = synth.ReadVoices(_voices);
            float peak = 0f;
            for (int k = 0; k < n; k++) if (_voices[k].voiceId == arc.VoiceId) peak = _voices[k].outputPeak;
            arc.VoicePeak = peak;
            if (arc.line == null) return;
            arc.line.enabled = true;
            arc.line.SetPositions(arc.points);
            arc.line.widthMultiplier = arcWidth + arcGain * peak;
            Color c = director != null ? Color.Lerp(director.Colour(0), director.Colour(1), arc.Current) : Color.white;
            float alpha = Mathf.Clamp01(0.35f + 0.65f * arc.Current + peak);
            arc.line.startColor = new Color(c.r, c.g, c.b, alpha);
            arc.line.endColor = new Color(c.r, c.g, c.b, alpha);
        }

        // ---- Every frame ----

        void FixedUpdate()
        {
            if (dish <= 0f) return;
            float g = Physics.gravity.magnitude;
            foreach (StormBall b in balls)
            {
                if (b == null || b.Body == null || b.touchingSince < 0) continue;
                Vector3 p = b.Body.position;
                b.Body.AddForce(new Vector3(-p.x, 0f, -p.z) * (b.Body.mass * g * dish / Mathf.Max(0.1f, floorRadius)), ForceMode.Force);
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            // The debris' strikes, found in the physics steps, go first.
            _strikes.Send();

            float rate = Mathf.Max(0f, director != null ? director.ValueAt(ChargeRateValue, Mathf.Pow(director.EffectiveEnergy, Mathf.Max(1f, rateCurve)), 0.1f) : 0.1f);
            float threshold = Mathf.Max(1e-3f, Value(ThresholdValue, 0.5f));
            float time = Time.time;
            float total = 0f;
            for (int i = 0; i < electrodes.Length; i++)
            {
                StormElectrode e = electrodes[i];
                if (e == null) continue;
                // An electrode keeps charging while it arcs, so the four arc emitters can all be busy.
                if (e.Held) e.Charge += holdRate * dt;
                else
                {
                    float wander = 1f - rateSpread + 2f * rateSpread * Mathf.PerlinNoise(time * rateWander, 7.1f * i + 0.5f);
                    e.Charge += rate * wander * dt;
                }
                total += e.Charge;
            }
            TotalCharge = total;

            if (autoDischarge && _waiting.Count == 0)
            {
                int bestA = -1, bestB = -1;
                float bestSum = threshold;
                for (int a = 0; a < electrodes.Length; a++)
                {
                    StormElectrode ea = electrodes[a];
                    if (ea == null || ea.Held) continue;
                    for (int b = a + 1; b < electrodes.Length; b++)
                    {
                        StormElectrode eb = electrodes[b];
                        if (eb == null || eb.Held || eb.polarity == ea.polarity) continue;
                        float sum = ea.Charge + eb.Charge;
                        if (sum < bestSum || PairBusy(a, b)) continue;
                        bestSum = sum;
                        bestA = a;
                        bestB = b;
                    }
                }
                if (bestA >= 0) Discharge(bestA, bestB, fullCurrent > 0f ? bestSum / fullCurrent : 1f);
            }

            while (_waiting.Count > 0)
            {
                StormArc free = FreeArc();
                if (free == null) break;
                Request r = _waiting[0];
                _waiting.RemoveAt(0);
                StartArc(free, r);
            }

            float steps = Mathf.Clamp01(MoodConstant(StepsValue, 0f));
            foreach (StormArc arc in arcs) if (arc != null && arc.Active) UpdateArc(arc, dt, steps);

            UpdateHum(threshold);
            UpdateDebris(dt);
            ShowElectrodes(threshold);
            foreach (StormPlate p in plates) ShowPlate(p, dt);
        }

        void UpdateHum(float threshold)
        {
            WavetableSynthGenerator synth = HumSynth;
            if (synth == null) return;
            long frame = synth.StreamFrame;
            if (frame < 0) return;
            if (_humVoice <= 0)
            {
                EnvironmentMood mood = director != null ? director.Mood : null;
                int octave = mood != null && mood.scale != null && mood.scale.Length > 0 ? mood.scale.Length : 5;
                _humNote = director != null ? director.Note(-octave) : 36f;
                _humVoice = synth.NoteOnAt(_humNote, velocity, frame);
            }
            HumCutoffSent = mapping.HumCutoff(electrodes.Length > 0 ? TotalCharge / (electrodes.Length * threshold) : 0f);
            synth.StreamVoiceParameter(_humVoice, WavetableDestination.Cutoff, HumCutoffSent);
        }

        void ShowElectrodes(float threshold)
        {
            if (director == null) return;
            Color tint = director.Colour(2);
            for (int i = 0; i < electrodes.Length; i++)
            {
                StormElectrode e = electrodes[i];
                if (e == null || e.glow == null) continue;
                // Electrode i glows with the hum's band i + 1 (125 Hz up) and its own charge.
                float band = humState != null ? Mathf.Clamp01((humState.BandDb(i + 1) + 60f) / 50f) : 0f;
                float charge = Mathf.Clamp01(e.Charge / threshold);
                _block.Clear();
                _block.SetColor(EmissionColour, tint * (electrodeGlowFloor + chargeGlow * charge + bandGlow * band + (e.Held ? 1f : 0f)));
                e.glow.SetPropertyBlock(_block);
            }
        }

        void ShowPlate(StormPlate plate, float dt)
        {
            if (plate == null) return;
            plate.flash = Mathf.Max(0f, plate.flash - (flashSeconds > 0f ? dt / flashSeconds : 1f));
            if (plate.glow == null || director == null) return;
            _block.Clear();
            _block.SetColor(EmissionColour, director.Colour(1) * (flashGlow * plate.flash * (plate.floor ? floorFlash : 1f)));
            plate.glow.SetPropertyBlock(_block);
        }

        // ---- Debris ----

        StormPlate PlateOf(Collider c)
        {
            foreach (StormPlate p in plates)
                if (p != null && ReferenceEquals(p.surface, c)) return p;
            return null;
        }

        float PlaceOn(StormPlate plate, Vector3 point)
        {
            if (plate.floor) return Mathf.Clamp01(new Vector2(point.x, point.z).magnitude / Mathf.Max(0.1f, floorRadius));
            Bounds b = plate.surface.bounds;
            return Mathf.Clamp01(b.size.y > 1e-3f ? (point.y - b.min.y) / b.size.y : 0.5f);
        }

        internal void BallEnter(StormBall ball, Collision c)
        {
            StormPlate plate = PlateOf(c.collider);
            if (plate == null) return;
            if (plate.floor) ball.touchingSince = Time.fixedTimeAsDouble;
            ball.awaitingImpact = true;
            TryStrike(ball, plate, c);
        }

        internal void BallStay(StormBall ball, Collision c)
        {
            StormPlate plate = PlateOf(c.collider);
            if (plate == null || c.contactCount == 0) return;
            if (!plate.floor)
            {
                TryStrike(ball, plate, c);
                return;
            }
            if (ball.touchingSince < 0) ball.touchingSince = Time.fixedTimeAsDouble;
            if (Time.fixedTimeAsDouble - ball.touchingSince < settleSeconds)
            {
                TryStrike(ball, plate, c);
                return;
            }
            ball.awaitingImpact = false;
            ContactPoint contact = c.GetContact(0);
            Vector3 normal = contact.normal;
            Vector3 v = ball.Body.linearVelocity;
            Vector3 tangential = v - Vector3.Dot(v, normal) * normal;
            float normalForce = Time.fixedDeltaTime > 0f ? Mathf.Abs(Vector3.Dot(c.impulse, normal)) / Time.fixedDeltaTime : 0f;
            float weight = ball.Body.mass * Physics.gravity.magnitude;
            ball.Slide = mapping.Slide(PlaceOn(plate, contact.point), tangential.magnitude, normalForce, weight);
            ball.Sliding = true;
        }

        internal void BallExit(StormBall ball, Collision c)
        {
            StormPlate plate = PlateOf(c.collider);
            if (plate == null) return;
            ball.awaitingImpact = false;
            if (!plate.floor) return;
            ball.touchingSince = -1;
            ball.Sliding = false;
        }

        /// <summary>
        /// A landing or a hit is the first step of a touch whose impulse strikes: the contact is often
        /// made within the contact offset with no impulse, and the impact comes a step later.
        /// </summary>
        void TryStrike(StormBall ball, StormPlate plate, Collision c)
        {
            if (!ball.awaitingImpact || c.contactCount == 0) return;
            float impulse = c.impulse.magnitude;
            float strength = mapping.StrikeStrength(impulse);
            if (strength <= 0f) return;
            ball.awaitingImpact = false;
            if (Time.fixedTimeAsDouble - ball.lastStrike < strikeGap) return;
            ball.lastStrike = Time.fixedTimeAsDouble;
            ResonatorGenerator resonator = plate.Resonator;
            if (resonator == null) return;
            strength *= ResonatorStrikeBound.Scale(resonator.GetParameterTarget(ResonatorParam.DecaySeconds), resonator.GetParameterTarget(ResonatorParam.MasterGainDb));
            _strikes.Add(resonator, plate.index, PlaceOn(plate, c.GetContact(0).point), strength, impulse);
            plate.Strikes++;
            ball.Hits++;
        }

        int ContactsInUse()
        {
            int n = 0;
            foreach (StormBall b in balls) if (b != null && b.ContactId > 0) n++;
            return n;
        }

        void UpdateDebris(float dt)
        {
            StormPlate floorPlate = Floor;
            ResonatorGenerator floor = floorPlate != null ? floorPlate.Resonator : null;
            long frame = floor != null ? floor.StreamFrame : -1;
            foreach (StormBall b in balls)
            {
                if (b == null) continue;
                Vector3 p = b.transform.position;
                if (p.y < -3f || new Vector2(p.x, p.z).magnitude > floorRadius + 2f)
                {
                    EndContact(b, floor, frame);
                    Respawn(b);
                    continue;
                }
                if (floor == null) continue;
                bool moving = b.Sliding && b.Slide.speed * mapping.slideFullSpeed >= stillSpeed;
                b.stillFor = moving ? 0f : b.stillFor + dt;
                if (moving && b.ContactId <= 0 && frame >= 0 && ContactsInUse() < ScrapedResonator.MaxContacts)
                {
                    b.ContactId = floor.ContactOnAt(b.Slide.position, b.Slide.pressure, frame);
                    if (b.ContactId > 0) ContactsStarted++;
                }
                if (b.ContactId <= 0) continue;
                if (!b.Sliding || b.stillFor >= stillSeconds) EndContact(b, floor, frame);
                else
                {
                    floor.StreamContact(b.ContactId, ContactParam.Speed, b.Slide.speed);
                    floor.StreamContact(b.ContactId, ContactParam.Pressure, b.Slide.pressure);
                    floor.StreamContact(b.ContactId, ContactParam.Position, b.Slide.position);
                }
            }
        }

        static void EndContact(StormBall b, ResonatorGenerator floor, long frame)
        {
            if (b.ContactId <= 0) return;
            if (floor != null)
            {
                if (frame >= 0) floor.ContactOffAt(b.ContactId, frame);
                else floor.ContactOff(b.ContactId);
            }
            b.ContactId = 0;
        }

        void Respawn(StormBall b)
        {
            float angle = (float)(_random.NextDouble() * 2.0 * System.Math.PI);
            float r = respawnRadius * Mathf.Sqrt((float)_random.NextDouble());
            b.Body.position = new Vector3(r * Mathf.Cos(angle), 0.5f, r * Mathf.Sin(angle));
            b.Body.linearVelocity = Vector3.zero;
            b.Body.angularVelocity = Vector3.zero;
            b.Sliding = false;
            b.touchingSince = -1;
        }

        // ---- Touch ----

        /// <summary>A press whose ray passes near an electrode's tip takes it: it charges while held.</summary>
        public bool TouchDown(int pointerId, Ray ray)
        {
            int best = -1;
            float bestDistance = grabRadius;
            for (int i = 0; i < electrodes.Length; i++)
            {
                StormElectrode e = electrodes[i];
                if (e == null || e.Held) continue;
                Vector3 to = e.Tip - ray.origin;
                if (Vector3.Dot(to, ray.direction) <= 0f) continue;
                float d = Vector3.Cross(ray.direction.normalized, to).magnitude;
                if (d < bestDistance) { bestDistance = d; best = i; }
            }
            if (best < 0) return false;
            electrodes[best].Held = true;
            electrodes[best].HeldBy = pointerId;
            return true;
        }

        public void TouchMove(int pointerId, Ray ray) { }

        /// <summary>A held electrode let go discharges to the nearest electrode of opposite polarity.</summary>
        public void TouchUp(int pointerId)
        {
            for (int i = 0; i < electrodes.Length; i++)
            {
                StormElectrode e = electrodes[i];
                if (e == null || e.HeldBy != pointerId) continue;
                e.Held = false;
                e.HeldBy = -1;
                if (e.Charge < minTouchCharge) continue;
                int nearest = NearestOpposite(i);
                if (nearest >= 0) Discharge(i, nearest, fullCurrent > 0f ? e.Charge / fullCurrent : 1f);
            }
        }

        public void Tap(Ray ray) { }

        /// <summary>The electrode of opposite polarity nearest electrode <paramref name="i"/>; -1 for none.</summary>
        public int NearestOpposite(int i)
        {
            int best = -1;
            float bestDistance = float.PositiveInfinity;
            for (int j = 0; j < electrodes.Length; j++)
            {
                if (j == i || electrodes[j] == null || electrodes[j].polarity == electrodes[i].polarity) continue;
                float d = Vector3.Distance(electrodes[i].Tip, electrodes[j].Tip);
                if (d < bestDistance) { bestDistance = d; best = j; }
            }
            return best;
        }
    }
}
