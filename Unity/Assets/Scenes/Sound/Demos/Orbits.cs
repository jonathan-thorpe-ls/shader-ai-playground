// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.14, M18: the Orbits environment).

using System.Collections.Generic;
using Sonosthesia.Sound.Dsp;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// <c>Orbits</c>, the flowing environment (phase 5 plan §5.14): eight bodies with no gravity
    /// pulled by two attractors that move slowly round the centre, in a horizontal plane. Each
    /// body circles a home attractor (the bodies take the two in turn) on a ring of its own, drawn
    /// to it by a spring and to a circular motion by a governor, while the other attractor's
    /// weaker pull bends its path; a stiff core keeps it out of an attractor. Each holds a note on
    /// its own wavetable emitter and streams seven offsets every frame from its motion
    /// (<see cref="OrbitsMapping"/>); a mood value blends the pitch between a free glissando and
    /// the scale's steps. When two bodies collide, the next of two plate resonators moves to the
    /// contact and is struck, timed from the physics step. Energy raises the attraction and
    /// narrows the rings, so the orbits tighten, quicken and pass close. A drag moves an
    /// attractor, and its bodies follow it.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public sealed class Orbits : MonoBehaviour, IEnvironmentTouch
    {
        public EnvironmentDirector director;
        public List<OrbitBody> bodies = new List<OrbitBody>();
        public Transform[] attractors = new Transform[0];
        public List<OrbitImpact> impacts = new List<OrbitImpact>();
        public OrbitsMapping mapping = OrbitsMapping.Default;

        [Header("Plane and attractors")]
        [Tooltip("Height of the orbital plane, in metres.")]
        public float planeHeight = 1f;
        [Tooltip("Radius of the attractors' circle round the centre, in metres.")]
        public float attractorRadius = 1.6f;
        [Tooltip("Seconds for an attractor to go once round its circle.")]
        public float attractorPeriod = 90f;
        [Tooltip("Softening of the attraction, in metres: the pull never exceeds what it is at this distance.")]
        public float softening = 0.35f;

        [Header("Bodies")]
        [Tooltip("How fast a body's velocity is drawn to a circular motion round its home attractor, per second.")]
        public float speedGovernor = 1.2f;
        [Tooltip("Stiffness pulling a body to its ring round its home attractor, per second squared.")]
        public float radiusStiffness = 1.5f;
        [Tooltip("Within this distance of an attractor a body is pushed out, so that none comes to rest inside one.")]
        public float coreRadius = 0.5f;
        [Tooltip("Stiffness of that push per unit of attraction, per metre: it outweighs the softened pull inside the core.")]
        public float coreStiffness = 100f;
        [Tooltip("The most of an attractor's speed its bodies are drawn to follow, in metres per second (a fast drag does not fling them).")]
        public float maxCarried = 3f;
        [Tooltip("The pull of an attractor that is not a body's home, as a share of its home's.")]
        public float crossPull = 0.3f;
        [Tooltip("Beyond this distance from the centre a body is pushed back in.")]
        public float bound = 7f;
        public float boundStiffness = 3f;
        [Tooltip("The bodies' speed round the centre when the scene starts, in metres per second, times the mood's speed.")]
        public float initialSpeed = 1f;
        [Tooltip("Velocity of the bodies' notes.")]
        public float velocity = 0.7f;

        [Header("Touch")]
        [Tooltip("A press within this distance of an attractor, in the plane, takes it.")]
        public float grabRadius = 1.2f;
        [Tooltip("Seconds for a released attractor to return to its circle.")]
        public float returnSeconds = 3f;
        public float pressStrike = 0.6f;

        [Header("Visuals")]
        public float trailWidth = 0.035f, trailGain = 0.08f;
        public float bodyGlowFloor = 0.5f, bodyGlowGain = 1f;
        public float flashSeconds = 0.5f, flashGlow = 4f, attractorGlow = 1f;

        /// <summary>The moods' values this scene reads.</summary>
        public const string AttractionValue = "attraction", RadiusValue = "orbitRadius", SpeedValue = "orbitSpeed",
            StepsValue = "steps", TempoValue = "tempo", DegreeValue = "firstDegree";

        static readonly int EmissionColour = Shader.PropertyToID("_EmissionColor");

        readonly StepStrikes _strikes = new StepStrikes();
        MaterialPropertyBlock _block;
        VoiceState[] _voices;
        Vector3[] _attractorOffsets = new Vector3[0];
        int[] _grabbedBy = new int[0];
        Vector3[] _held = new Vector3[0];
        Vector3[] _attractorLast = new Vector3[0], _attractorVelocities = new Vector3[0];
        bool _attractorStarted;
        int _nextImpact;
        int[] _scaleNotes = new int[0];
        int _scaleCount;

        public StepStrikes Strikes => _strikes;
        public int Impacts { get; private set; }
        public int PressStrikes { get; private set; }

        void Awake()
        {
            _block = new MaterialPropertyBlock();
            _voices = new VoiceState[WavetableSynth.SlotCount];
            _attractorOffsets = new Vector3[attractors.Length];
            _grabbedBy = new int[attractors.Length];
            _held = new Vector3[attractors.Length];
            _attractorLast = new Vector3[attractors.Length];
            _attractorVelocities = new Vector3[attractors.Length];
            for (int i = 0; i < _grabbedBy.Length; i++) _grabbedBy[i] = -1;
            _scaleNotes = new int[128];
            for (int i = 0; i < bodies.Count; i++)
                if (bodies[i] != null) { bodies[i].scene = this; bodies[i].index = i; }
        }

        void OnEnable()
        {
            if (director != null) director.MoodChanged += OnMoodChanged;
        }

        /// <summary>Ends the bodies' notes, so the scene enabled again starts new ones (the kit's capture restarts the generators).</summary>
        void OnDisable()
        {
            if (director != null) director.MoodChanged -= OnMoodChanged;
            foreach (OrbitBody b in bodies)
            {
                if (b == null || b.VoiceId <= 0) continue;
                WavetableSynthGenerator synth = b.Synth;
                if (synth != null) synth.NoteOff(b.VoiceId);
                b.VoiceId = 0;
            }
        }

        void Start()
        {
            // Each body starts moving round its home attractor, at about a metre a second; the
            // governor then draws it to its ring and its speed.
            float speed = initialSpeed * Value(SpeedValue, 1f);
            for (int i = 0; i < bodies.Count; i++)
            {
                OrbitBody b = bodies[i];
                int home = HomeOf(i);
                if (b == null || b.Body == null || home < 0 || attractors[home] == null) continue;
                Vector3 p = b.Body.position - attractors[home].position;
                p.y = 0f;
                Vector3 r = p.sqrMagnitude > 1e-6f ? p.normalized : Vector3.right;
                b.Body.linearVelocity = Vector3.Cross(Vector3.up, r) * speed * (i % 2 == 0 ? 1f : 0.85f);
            }
            if (director != null && director.MoodIndex >= 0) OnMoodChanged(director.MoodIndex);
        }

        /// <summary>Body <paramref name="i"/>'s home attractor: the bodies take the attractors in turn, so a dragged attractor takes its own with it.</summary>
        public int HomeOf(int i) => attractors.Length > 0 ? i % attractors.Length : -1;

        /// <summary>Body <paramref name="i"/>'s ring as a share of the mood's radius: 0.6 to 1.4 across the bodies of one home.</summary>
        public float Spread(int i)
        {
            int homes = Mathf.Max(1, attractors.Length);
            int perHome = (bodies.Count + homes - 1) / homes;
            return perHome > 1 ? 0.6f + 0.8f * (i / homes) / (perHome - 1) : 1f;
        }

        float Value(string name, float fallback) => director != null ? director.Value(name, fallback) : fallback;

        float MoodConstant(string valueName, float fallback)
        {
            EnvironmentMood mood = director != null ? director.Mood : null;
            return mood != null && mood.TryValue(valueName, 0f, out float v) ? v : fallback;
        }

        /// <summary>A new mood: the scale's notes listed, the tempo set, every body's note replaced next frame.</summary>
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
            foreach (OrbitBody b in bodies)
            {
                WavetableSynthGenerator synth = b != null ? b.Synth : null;
                if (synth == null) continue;
                if (tempo > 0f)
                {
                    // One tempo for every body's step modulator, so the orbits tick together.
                    synth.SetParameter(WavetableParam.Tempo, tempo);
                    synth.SetParameter(WavetableParam.Modulator1Sync, 1f);
                    synth.SetParameter(WavetableParam.Modulator1Division, (float)SyncDivision.Sixteenth);
                }
                if (b.VoiceId > 0) synth.NoteOff(b.VoiceId);
                b.VoiceId = 0;
            }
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

        /// <summary>The place of attractor <paramref name="i"/> on its circle at a time, before any drag.</summary>
        public Vector3 AttractorPath(int i, double time)
        {
            float a = (float)(2.0 * System.Math.PI * ((time / Mathf.Max(1f, attractorPeriod)) % 1.0)) + Mathf.PI * i;
            return new Vector3(attractorRadius * Mathf.Cos(a), planeHeight, attractorRadius * 0.7f * Mathf.Sin(a));
        }

        // ---- Physics ----

        void FixedUpdate()
        {
            double t = Time.fixedTimeAsDouble;
            float dt = Time.fixedDeltaTime;
            for (int i = 0; i < attractors.Length; i++)
            {
                if (attractors[i] == null) continue;
                if (_grabbedBy[i] < 0) _attractorOffsets[i] *= Mathf.Exp(-dt / Mathf.Max(0.1f, returnSeconds));
                else _attractorOffsets[i] = _held[i] - AttractorPath(i, t);
                Vector3 next = AttractorPath(i, t) + _attractorOffsets[i];
                Vector3 moved = next - _attractorLast[i];
                _attractorVelocities[i] = _attractorStarted ? Vector3.ClampMagnitude(new Vector3(moved.x, 0f, moved.z) / Mathf.Max(dt, 1e-4f), maxCarried) : Vector3.zero;
                _attractorLast[i] = next;
                attractors[i].position = next;
            }
            _attractorStarted = true;

            float g = Value(AttractionValue, 2f), radius = Value(RadiusValue, 1.5f), speedFactor = Value(SpeedValue, 1f);
            var centre = new Vector3(0f, planeHeight, 0f);
            float soft2 = softening * softening;
            for (int i = 0; i < bodies.Count; i++)
            {
                OrbitBody b = bodies[i];
                if (b == null || b.Body == null) continue;
                Rigidbody body = b.Body;
                Vector3 p = body.position, v = body.linearVelocity;
                p.y = planeHeight;
                v.y = 0f;
                // The body circles its home attractor; the others pull it less, enough to bend its orbit
                // and not to hold it (with their full pull, bodies whose rings reach another attractor
                // came to rest in clumps at its core, M18).
                Vector3 pull = Vector3.zero, toNearest = Vector3.zero;
                float nearest = float.PositiveInfinity;
                int home = HomeOf(i);
                Vector3 core = Vector3.zero;
                for (int k = 0; k < attractors.Length; k++)
                {
                    Transform a = attractors[k];
                    if (a == null) continue;
                    Vector3 d = a.position - p;
                    d.y = 0f;
                    float r2 = d.sqrMagnitude, r = Mathf.Sqrt(r2);
                    if (k == home) { nearest = r; toNearest = d; }
                    pull += (k == home ? g : g * crossPull) * d / ((r2 + soft2) * Mathf.Sqrt(r2 + soft2));
                    // No body comes to rest inside an attractor.
                    if (r > 1e-4f && r < coreRadius) core -= d / r * (coreStiffness * g * (coreRadius - r));
                }
                b.Distance = nearest;
                b.Acceleration = pull.magnitude;
                Vector3 acc = pull + core;
                if (nearest > 1e-4f && nearest < float.PositiveInfinity)
                {
                    Vector3 inward = toNearest / nearest;
                    // Each body keeps to its own ring round its home attractor: the mood's radius
                    // times a spread from 0.6 to 1.4, so the bodies of one home keep apart.
                    float ring = radius * Spread(i);
                    acc += inward * (radiusStiffness * (nearest - ring));
                    // The velocity is drawn to a circular motion round the home attractor, as the
                    // attractor moves, at the speed its own pull gives there times the mood's factor,
                    // in the body's own direction round it.
                    float r2 = nearest * nearest;
                    float homePull = g * nearest / ((r2 + soft2) * Mathf.Sqrt(r2 + soft2));
                    float circular = Mathf.Sqrt(homePull * nearest) * speedFactor;
                    Vector3 carried = _attractorVelocities[home];
                    // One direction for every body, the one it starts with: a direction taken from
                    // the velocity flips at every step when a body is nearly still, and the two cancel.
                    Vector3 tangent = Vector3.Cross(inward, Vector3.up);
                    acc += speedGovernor * (carried + tangent * circular - v);
                }
                // The bound.
                Vector3 fromCentre = p - centre;
                float rc = fromCentre.magnitude;
                if (rc > bound) acc -= fromCentre / rc * (boundStiffness * (rc - bound));
                body.AddForce(new Vector3(acc.x, 0f, acc.z), ForceMode.Acceleration);
            }
        }

        /// <summary>A collision of two bodies, from inside its physics step: the next impact emitter is moved to it and struck.</summary>
        internal void BodyImpact(OrbitBody a, OrbitBody b, Vector3 point, float impulse)
        {
            float strength = mapping.StrikeStrength(impulse);
            if (strength <= 0f || impacts.Count == 0) return;
            int k = _nextImpact;
            _nextImpact = (_nextImpact + 1) % impacts.Count;
            OrbitImpact impact = impacts[k];
            ResonatorGenerator resonator = impact != null ? impact.Resonator : null;
            if (resonator == null) return;
            strength *= ResonatorStrikeBound.Scale(resonator.GetParameterTarget(ResonatorParam.DecaySeconds), resonator.GetParameterTarget(ResonatorParam.MasterGainDb));
            impact.Pending = point;
            impact.HasPending = true;
            // A place on the plate that differs from pair to pair.
            float place = 0.2f + 0.6f * ((a.index * 3 + b.index * 5) % 8) / 7f;
            _strikes.Add(resonator, k, place, strength, impulse);
            Impacts++;
        }

        /// <summary>Strikes impact emitter <paramref name="k"/> at <paramref name="point"/> now (tests, and a press on an attractor's flash).</summary>
        public bool StrikeImpact(int k, Vector3 point, float strength)
        {
            if (k < 0 || k >= impacts.Count || impacts[k] == null) return false;
            ResonatorGenerator resonator = impacts[k].Resonator;
            if (resonator == null || resonator.StreamFrame < 0) return false;
            impacts[k].transform.position = point;
            strength *= ResonatorStrikeBound.Scale(resonator.GetParameterTarget(ResonatorParam.DecaySeconds), resonator.GetParameterTarget(ResonatorParam.MasterGainDb));
            resonator.Strike(0.5f, strength);
            PressStrikes++;
            return true;
        }

        // ---- Every frame ----

        void Update()
        {
            // The impact emitters go to their contacts before the strikes are sent.
            foreach (OrbitImpact impact in impacts)
            {
                if (impact == null || !impact.HasPending) continue;
                impact.transform.position = impact.Pending;
                impact.HasPending = false;
            }
            _strikes.Send();

            float steps = Mathf.Clamp01(MoodConstant(StepsValue, 0f));
            int firstDegree = Mathf.RoundToInt(MoodConstant(DegreeValue, 0f));
            for (int i = 0; i < bodies.Count; i++)
            {
                OrbitBody b = bodies[i];
                WavetableSynthGenerator synth = b != null ? b.Synth : null;
                if (synth == null) continue;
                long frame = synth.StreamFrame;
                if (frame < 0) continue;
                if (b.VoiceId <= 0)
                {
                    b.BaseNote = director != null ? director.Note(firstDegree + i) : 60 + i;
                    b.VoiceId = synth.NoteOnAt(b.BaseNote, velocity, frame);
                }
            }
            for (int i = 0; i < bodies.Count; i++)
            {
                OrbitBody b = bodies[i];
                WavetableSynthGenerator synth = b != null ? b.Synth : null;
                if (synth == null || b.VoiceId <= 0) continue;
                StreamBody(i, b, synth, steps);
                ShowBody(b, synth);
            }
            float dt = Time.deltaTime;
            foreach (OrbitImpact impact in impacts) ShowImpact(impact, dt);
            ShowAttractors();
        }

        void StreamBody(int index, OrbitBody b, WavetableSynthGenerator synth, float steps)
        {
            Vector3 p = b.transform.position;
            Vector3 v = b.Body != null ? b.Body.linearVelocity : Vector3.zero;
            b.Speed = new Vector2(v.x, v.z).magnitude;
            float nearest = float.PositiveInfinity;
            int nearestIndex = -1;
            for (int j = 0; j < bodies.Count; j++)
            {
                if (j == index || bodies[j] == null) continue;
                Vector3 q = bodies[j].transform.position;
                float d = new Vector2(q.x - p.x, q.z - p.z).magnitude;
                if (d < nearest) { nearest = d; nearestIndex = j; }
            }
            b.Nearest = nearest;
            b.NearestIndex = nearestIndex;
            float free = mapping.Pitch(b.Distance);
            b.FreePitch = free;
            float stepped = NearestScaleNote(b.BaseNote + free) - b.BaseNote;
            float pitch = Mathf.Lerp(free, stepped, steps);
            // The modulation oscillator follows the nearest body's pitch, as last sent.
            float modPitch = 0f;
            if (nearestIndex >= 0)
            {
                OrbitBody o = bodies[nearestIndex];
                modPitch = Mathf.Clamp(o.BaseNote + o.Sent.pitch - (b.BaseNote + pitch), -48f, 48f);
            }
            var sent = new OrbitBody.Offsets
            {
                pitch = pitch,
                position = mapping.Position(b.Speed),
                cutoff = mapping.Cutoff(b.Speed),
                level = mapping.Level(b.Acceleration),
                warp = mapping.Warp(b.Acceleration),
                phase = mapping.Phase(nearest),
                modPitch = modPitch,
            };
            b.Sent = sent;
            synth.StreamVoiceParameter(b.VoiceId, WavetableDestination.Pitch, sent.pitch);
            synth.StreamVoiceParameter(b.VoiceId, WavetableDestination.Position, sent.position);
            synth.StreamVoiceParameter(b.VoiceId, WavetableDestination.Cutoff, sent.cutoff);
            synth.StreamVoiceParameter(b.VoiceId, WavetableDestination.Level, sent.level);
            synth.StreamVoiceParameter(b.VoiceId, WavetableDestination.Osc1Warp, sent.warp);
            synth.StreamVoiceParameter(b.VoiceId, WavetableDestination.PhaseAmount, sent.phase);
            synth.StreamVoiceParameter(b.VoiceId, WavetableDestination.ModOscPitch, sent.modPitch);
        }

        void ShowBody(OrbitBody b, WavetableSynthGenerator synth)
        {
            int n = synth.ReadVoices(_voices);
            float peak = 0f, position = b.VoicePosition;
            for (int k = 0; k < n; k++)
            {
                if (_voices[k].voiceId != b.VoiceId) continue;
                peak = _voices[k].outputPeak;
                position = _voices[k].position;
            }
            b.VoicePeak = peak;
            b.VoicePosition = position;
            if (director == null) return;
            Color c = Color.Lerp(director.Colour(0), director.Colour(1), Mathf.Clamp01(position));
            if (b.trail != null)
            {
                b.trail.widthMultiplier = trailWidth + trailGain * peak;
                b.trail.startColor = c;
                b.trail.endColor = new Color(c.r, c.g, c.b, 0f);
            }
            if (b.glow != null)
            {
                _block.Clear();
                _block.SetColor(EmissionColour, c * (bodyGlowFloor + bodyGlowGain * peak));
                b.glow.SetPropertyBlock(_block);
            }
        }

        void ShowImpact(OrbitImpact impact, float dt)
        {
            if (impact == null) return;
            impact.flash = Mathf.Max(0f, impact.flash - (flashSeconds > 0f ? dt / flashSeconds : 1f));
            if (impact.glow == null) return;
            _block.Clear();
            Color tint = director != null ? director.Colour(2) : Color.white;
            _block.SetColor(EmissionColour, tint * (flashGlow * impact.flash));
            impact.glow.SetPropertyBlock(_block);
            impact.glow.enabled = impact.flash > 0.01f;
        }

        void ShowAttractors()
        {
            if (director == null) return;
            Color tint = director.Colour(2);
            foreach (Transform a in attractors)
            {
                if (a == null || !a.TryGetComponent(out Renderer r)) continue;
                _block.Clear();
                _block.SetColor(EmissionColour, tint * attractorGlow);
                r.SetPropertyBlock(_block);
            }
        }

        // ---- Touch ----

        bool PlanePoint(Ray ray, out Vector3 point)
        {
            point = default;
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return false;
            float s = (planeHeight - ray.origin.y) / ray.direction.y;
            if (s <= 0f) return false;
            point = ray.origin + s * ray.direction;
            return true;
        }

        /// <summary>A press near an attractor takes it; the drag then moves it in the plane.</summary>
        public bool TouchDown(int pointerId, Ray ray)
        {
            if (!PlanePoint(ray, out Vector3 point)) return false;
            int best = -1;
            float bestDistance = grabRadius;
            for (int i = 0; i < attractors.Length; i++)
            {
                if (attractors[i] == null || _grabbedBy[i] >= 0) continue;
                Vector3 d = attractors[i].position - point;
                d.y = 0f;
                if (d.magnitude < bestDistance) { bestDistance = d.magnitude; best = i; }
            }
            if (best < 0) return false;
            _grabbedBy[best] = pointerId;
            Drag(best, point);
            return true;
        }

        public void TouchMove(int pointerId, Ray ray)
        {
            if (!PlanePoint(ray, out Vector3 point)) return;
            for (int i = 0; i < _grabbedBy.Length; i++)
                if (_grabbedBy[i] == pointerId) Drag(i, point);
        }

        public void TouchUp(int pointerId)
        {
            for (int i = 0; i < _grabbedBy.Length; i++)
                if (_grabbedBy[i] == pointerId) _grabbedBy[i] = -1;
        }

        public void Tap(Ray ray) { }

        /// <summary>Holds attractor <paramref name="i"/> at <paramref name="point"/> (within the bound), off its circle.</summary>
        public void Drag(int i, Vector3 point)
        {
            Vector3 flat = new Vector3(point.x, 0f, point.z);
            if (flat.magnitude > bound) flat = flat.normalized * bound;
            Vector3 target = new Vector3(flat.x, planeHeight, flat.z);
            _held[i] = target;
            _attractorOffsets[i] = target - AttractorPath(i, Time.fixedTimeAsDouble);
            if (attractors[i] != null) attractors[i].position = target;
        }

        public bool IsGrabbed(int i) => i >= 0 && i < _grabbedBy.Length && _grabbedBy[i] >= 0;
    }
}
