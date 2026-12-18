// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.14, M17: the Drift environment).

using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;

namespace Sonosthesia.Sound.Demos
{
    /// <summary>
    /// <c>Drift</c>, the soothing environment (phase 5 plan §5.14): a still pool at night.
    /// <para>
    /// <b>Lanterns</b> float on water that swells slowly (a height from three slow sines). Each
    /// is pulled to the swell by a spring with heavy damping, carried round the pool by a weak
    /// current and held inside it. Each holds one long note of the mood's scale on its own
    /// wavetable instrument, released and replaced every 20 to 40 s, and every frame streams on
    /// its own voice: its height to <c>Position</c>, its horizontal speed to <c>Cutoff</c>, the
    /// nearness of another lantern to <c>PhaseAmount</c>, the depth of a trough under it to
    /// <c>Level</c> (<see cref="DriftMapping"/>).
    /// </para>
    /// <para>
    /// <b>A chime</b> of six rods hangs over the pool round a clapper, on joints, pushed by wind
    /// with gusts. Each rod is a resonator tuned to the mood's scale; an impact on a rod is a
    /// strike at its place along the rod, its strength from the impulse (scaled by
    /// <see cref="ResonatorStrikeBound"/>), timed from its physics step (<see cref="StepStrikes"/>).
    /// </para>
    /// <para>
    /// <b>Energy</b> (the director's values <c>swell</c>, <c>wind</c>, <c>current</c>, and the
    /// moods' macros) raises the swell and the wind. <b>Touch</b>: a tap on the water sends a
    /// ring that lifts the lanterns it passes; a press on a rod strikes it. <b>Back from the
    /// sound</b>: a lantern glows with its voice's peak in the palette's colour at its published
    /// table position; a rod flashes at its <c>Struck</c> event and glows with its modes' levels.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public sealed class Drift : MonoBehaviour, IEnvironmentTouch
    {
        public EnvironmentDirector director;
        public List<DriftLantern> lanterns = new List<DriftLantern>();
        public List<ChimeRod> rods = new List<ChimeRod>();
        public Rigidbody clapper;
        public DriftMapping mapping = DriftMapping.Default;

        [Header("Water")]
        public float waterLevel;
        [Tooltip("How far above the water a lantern's centre rides, in metres.")]
        public float rideHeight = 0.1f;
        [Tooltip("Radius of the pool, in metres, from the scene's origin.")]
        public float poolRadius = 4.5f;
        [Tooltip("Stiffness pulling a lantern to the swell's height, per second squared.")]
        public float buoyancy = 6f;
        [Tooltip("Damping of a lantern's vertical speed, per second.")]
        public float verticalDamping = 2f;
        [Tooltip("How fast a lantern takes the current's speed, per second.")]
        public float horizontalDrag = 0.6f;
        [Tooltip("Stiffness of the pool's edge, per second squared.")]
        public float edgeStiffness = 2f;

        [Header("Notes")]
        public float noteSecondsMin = 20f, noteSecondsMax = 40f;
        public float velocity = 0.7f;
        public int seed = 17;

        [Header("Wind")]
        [Tooltip("Force on the clapper, in newtons, at wind 1 before gusts.")]
        public float windScale = 4f;
        [Tooltip("The force on a rod as a share of the clapper's.")]
        public float rodSail = 0.08f;
        [Tooltip("Gusts per second (the rate of the noise they follow).")]
        public float gustRate = 0.3f;

        [Header("Touch")]
        public float ringSpeed = 1.6f;
        public float ringReach = 5f;
        [Tooltip("Upward speed, in m/s, a ring gives a lantern it passes.")]
        public float ringLift = 0.9f;
        public LineRenderer[] rings = new LineRenderer[0];
        [Tooltip("A press on a rod strikes it this hard, before the bound.")]
        public float pressStrike = 0.8f;

        [Header("Visuals")]
        public float lanternGlowFloor = 0.25f, lanternGlowGain = 1.5f;
        [Tooltip("The rods' glow at rest, so the chime shows in the dark.")]
        public float rodGlowFloor = 0.3f;
        public float rodGlowGain = 40f, flashSeconds = 0.4f, flashGlow = 4f;
        public Color rodColour = new Color(1f, 0.75f, 0.45f);

        /// <summary>The moods' values this scene reads.</summary>
        public const string SwellValue = "swell", WindValue = "wind", CurrentValue = "current",
            LanternLowValue = "lanternLow", LanternHighValue = "lanternHigh", ChimeDegreeValue = "chimeDegree";

        struct Ring
        {
            public bool active;
            public Vector3 centre;
            public float radius;
        }

        public const int RingPoints = 64;
        readonly StepStrikes _strikes = new StepStrikes();
        Ring[] _rings = new Ring[0];
        Vector3[] _ringPositions;
        VoiceState[] _voices;
        float[] _modeLevels, _modeFrequencies;
        MaterialPropertyBlock _block;
        System.Random _random;
        static readonly int EmissionColour = Shader.PropertyToID("_EmissionColor");

        /// <summary>Strikes timed from physics steps (the chime), and those sent by a press.</summary>
        public StepStrikes Strikes => _strikes;
        public int PressStrikes { get; private set; }
        public int RingsStarted { get; private set; }
        public int RingLifts { get; private set; }
        /// <summary>The wind's force on the clapper this physics step, in newtons.</summary>
        public float WindForce { get; private set; }

        void Awake()
        {
            _random = new System.Random(seed);
            _block = new MaterialPropertyBlock();
            _voices = new VoiceState[WavetableSynth.SlotCount];
            _modeLevels = new float[ResonatorParameters.MaxModes];
            _modeFrequencies = new float[ResonatorParameters.MaxModes];
            _rings = new Ring[rings.Length];
            _ringPositions = new Vector3[RingPoints];
            for (int i = 0; i < rods.Count; i++)
                if (rods[i] != null) { rods[i].scene = this; rods[i].index = i; }
            // The first notes are released at staggered times, so the lanterns do not change together.
            for (int i = 0; i < lanterns.Count; i++)
                if (lanterns[i] != null) lanterns[i].ReleaseAt = (float)(noteSecondsMin * (0.25 + 0.75 * _random.NextDouble()));
        }

        void OnEnable()
        {
            if (director != null) director.MoodChanged += OnMoodChanged;
        }

        /// <summary>
        /// Ends the lanterns' notes, so that the scene enabled again starts new ones (on a restarted
        /// generator too: the environments' checks restart them, phase 5 plan §5.13).
        /// </summary>
        void OnDisable()
        {
            if (director != null) director.MoodChanged -= OnMoodChanged;
            foreach (DriftLantern l in lanterns)
            {
                if (l == null || l.VoiceId <= 0) continue;
                WavetableSynthGenerator synth = l.Synth;
                if (synth != null) synth.NoteOff(l.VoiceId);
                l.VoiceId = 0;
            }
        }

        void Start()
        {
            if (director != null && director.MoodIndex >= 0) OnMoodChanged(director.MoodIndex);
        }

        float MoodConstant(string valueName, float fallback)
        {
            EnvironmentMood mood = director != null ? director.Mood : null;
            return mood != null && mood.TryValue(valueName, 0f, out float v) ? v : fallback;
        }

        /// <summary>A new mood: the rods tuned to its scale, the lanterns' notes replaced over the next few seconds.</summary>
        void OnMoodChanged(int index)
        {
            int chimeDegree = Mathf.RoundToInt(MoodConstant(ChimeDegreeValue, 5f));
            for (int i = 0; i < rods.Count; i++)
            {
                ResonatorGenerator r = rods[i] != null && rods[i].emitter != null ? rods[i].emitter.generator as ResonatorGenerator : null;
                if (r != null) r.SetParameter(ResonatorParam.Tune, director.Note(chimeDegree + i));
            }
            for (int i = 0; i < lanterns.Count; i++)
            {
                DriftLantern l = lanterns[i];
                if (l == null || l.VoiceId <= 0) continue;
                float at = Time.time + 1f + 1.5f * i + (float)_random.NextDouble();
                if (at < l.ReleaseAt) l.ReleaseAt = at;
            }
        }

        // ---- The water ----

        /// <summary>The swell's height above the rest level at a place and time: three slow sines, <paramref name="amplitude"/> metres at most.</summary>
        public static float Swell(float x, float z, double time, float amplitude)
        {
            float t = (float)(time % 10000.0);
            float h = 0.5f * Mathf.Sin(0.55f * x + 0.33f * t)
                      + 0.3f * Mathf.Sin(0.8f * z - 0.47f * t + 1.3f)
                      + 0.2f * Mathf.Sin(0.4f * (x + z) + 0.23f * t + 2.1f);
            return amplitude * h;
        }

        public float SwellAmplitude => director != null ? director.Value(SwellValue, 0.15f) : 0.15f;

        // ---- Physics ----

        void FixedUpdate()
        {
            double t = Time.fixedTimeAsDouble;
            float dt = Time.fixedDeltaTime;
            float amplitude = SwellAmplitude;
            float current = director != null ? director.Value(CurrentValue, 0.1f) : 0.1f;
            float wind = director != null ? director.Value(WindValue, 0.3f) : 0.3f;
            Vector3 g = Physics.gravity;

            foreach (DriftLantern l in lanterns)
            {
                if (l == null || l.Body == null) continue;
                Rigidbody b = l.Body;
                Vector3 p = b.position, v = b.linearVelocity;
                float h = waterLevel + rideHeight + Swell(p.x, p.z, t, amplitude);
                // Weight held up, plus a damped spring to the swell.
                float up = -g.y + buoyancy * (h - p.y) - verticalDamping * v.y;
                // The current turns round the pool; drag towards it; the edge pushes back in.
                var r = new Vector2(p.x, p.z);
                float d = r.magnitude;
                Vector2 dir = d > 1e-4f ? r / d : Vector2.right;
                Vector2 flow = new Vector2(-dir.y, dir.x) * current;
                Vector2 horizontal = horizontalDrag * (flow - new Vector2(v.x, v.z));
                if (d > poolRadius) horizontal -= dir * (edgeStiffness * (d - poolRadius));
                b.AddForce(new Vector3(horizontal.x, up, horizontal.y), ForceMode.Acceleration);
            }

            for (int i = 0; i < _rings.Length; i++)
            {
                ref Ring ring = ref _rings[i];
                if (!ring.active) continue;
                float before = ring.radius;
                ring.radius += ringSpeed * dt;
                foreach (DriftLantern l in lanterns)
                {
                    if (l == null || l.Body == null) continue;
                    Vector3 p = l.Body.position;
                    float d = new Vector2(p.x - ring.centre.x, p.z - ring.centre.z).magnitude;
                    if (d >= before && d < ring.radius)
                    {
                        l.Body.AddForce(Vector3.up * ringLift, ForceMode.VelocityChange);
                        RingLifts++;
                    }
                }
                if (ring.radius > ringReach) ring.active = false;
            }

            // The wind: a direction that wanders slowly and gusts from smooth noise.
            float gust = Mathf.PerlinNoise((float)(t * gustRate % 1000.0), seed * 0.137f);
            float angle = 0.6f * Mathf.Sin((float)(t * 0.031 % 1000.0)) + 4f * (Mathf.PerlinNoise((float)(t * 0.02 % 1000.0), seed * 0.311f + 7f) - 0.5f);
            var windDirection = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            WindForce = wind * windScale * (0.3f + 1.4f * gust * gust);
            if (clapper != null) clapper.AddForce(windDirection * WindForce, ForceMode.Force);
            foreach (ChimeRod rod in rods)
                if (rod != null && rod.Body != null) rod.Body.AddForce(windDirection * (WindForce * rodSail), ForceMode.Force);
        }

        /// <summary>An impact on a rod, from inside its physics step (<see cref="ChimeRod"/>).</summary>
        internal void RodImpact(ChimeRod rod, float along, float impulse)
        {
            float strength = mapping.StrikeStrength(impulse);
            if (strength <= 0f) return;
            var resonator = rod.emitter != null ? rod.emitter.generator as ResonatorGenerator : null;
            if (resonator == null) return;
            strength *= ResonatorStrikeBound.Scale(resonator.GetParameterTarget(ResonatorParam.DecaySeconds), resonator.GetParameterTarget(ResonatorParam.MasterGainDb));
            _strikes.Add(resonator, rod.index, along, strength, impulse);
        }

        // ---- Every frame ----

        void Update()
        {
            _strikes.Send();
            float dt = Time.deltaTime;
            float amplitude = SwellAmplitude;
            int low = Mathf.RoundToInt(MoodConstant(LanternLowValue, 3f));
            int high = Mathf.Max(low, Mathf.RoundToInt(MoodConstant(LanternHighValue, 9f)));
            for (int i = 0; i < lanterns.Count; i++)
            {
                DriftLantern l = lanterns[i];
                WavetableSynthGenerator synth = l != null ? l.Synth : null;
                if (synth == null) continue;
                long frame = synth.StreamFrame;
                if (frame < 0) continue;
                if (l.VoiceId <= 0 || Time.time >= l.ReleaseAt)
                {
                    if (l.VoiceId > 0) synth.NoteOffAt(l.VoiceId, frame);
                    int degree = low + _random.Next(high - low + 1);
                    l.Pitch = director != null ? director.Note(degree) : 60 + degree;
                    l.VoiceId = synth.NoteOnAt(l.Pitch, velocity, frame);
                    l.ReleaseAt = Time.time + noteSecondsMin + (float)_random.NextDouble() * (noteSecondsMax - noteSecondsMin);
                    l.Notes++;
                }
                StreamLantern(i, l, synth, amplitude);
                ShowLantern(l, synth);
            }
            for (int i = 0; i < rods.Count; i++) ShowRod(rods[i], dt);
            ShowRings();
        }

        void StreamLantern(int index, DriftLantern l, WavetableSynthGenerator synth, float amplitude)
        {
            Vector3 p = l.transform.position;
            Vector3 v = l.Body != null ? l.Body.linearVelocity : Vector3.zero;
            float nearest = float.PositiveInfinity;
            for (int j = 0; j < lanterns.Count; j++)
            {
                if (j == index || lanterns[j] == null) continue;
                Vector3 q = lanterns[j].transform.position;
                nearest = Mathf.Min(nearest, new Vector2(q.x - p.x, q.z - p.z).magnitude);
            }
            l.Height = p.y - waterLevel - rideHeight;
            l.WaterHeight = Swell(p.x, p.z, Time.timeAsDouble, amplitude);
            l.Speed = new Vector2(v.x, v.z).magnitude;
            l.Nearest = nearest;
            var sent = new DriftLantern.Offsets
            {
                position = mapping.Position(l.Height),
                cutoff = mapping.Cutoff(l.Speed),
                phase = mapping.Phase(nearest),
                level = mapping.Level(l.WaterHeight),
            };
            l.Sent = sent;
            synth.StreamVoiceParameter(l.VoiceId, WavetableDestination.Position, sent.position);
            synth.StreamVoiceParameter(l.VoiceId, WavetableDestination.Cutoff, sent.cutoff);
            synth.StreamVoiceParameter(l.VoiceId, WavetableDestination.PhaseAmount, sent.phase);
            synth.StreamVoiceParameter(l.VoiceId, WavetableDestination.Level, sent.level);
        }

        void ShowLantern(DriftLantern l, WavetableSynthGenerator synth)
        {
            int n = synth.ReadVoices(_voices);
            float peak = 0f, position = l.VoicePosition;
            for (int k = 0; k < n; k++)
            {
                if (_voices[k].voiceId != l.VoiceId) continue;
                peak = _voices[k].outputPeak;
                position = _voices[k].position;
            }
            l.VoicePeak = peak;
            l.VoicePosition = position;
            if (l.glow == null || director == null) return;
            Color c = Color.Lerp(director.Colour(0), director.Colour(1), Mathf.Clamp01(position));
            _block.Clear();
            _block.SetColor(EmissionColour, c * (lanternGlowFloor + lanternGlowGain * peak));
            l.glow.SetPropertyBlock(_block);
        }

        void ShowRod(ChimeRod rod, float dt)
        {
            if (rod == null) return;
            rod.flash = Mathf.Max(0f, rod.flash - (flashSeconds > 0f ? dt / flashSeconds : 1f));
            var resonator = rod.emitter != null ? rod.emitter.generator as ResonatorGenerator : null;
            float sum = 0f;
            if (resonator != null)
            {
                int n = resonator.ReadModes(_modeLevels, _modeFrequencies, out _);
                for (int k = 0; k < n; k++) sum += _modeLevels[k];
            }
            Renderer r = rod.Visual;
            if (r == null) return;
            _block.Clear();
            Color tint = director != null ? director.Colour(2) : rodColour;
            _block.SetColor(EmissionColour, tint * (rodGlowFloor + rodGlowGain * sum + flashGlow * rod.flash));
            r.SetPropertyBlock(_block);
        }

        void ShowRings()
        {
            for (int i = 0; i < _rings.Length && i < rings.Length; i++)
            {
                LineRenderer line = rings[i];
                if (line == null) continue;
                Ring ring = _rings[i];
                line.enabled = ring.active;
                if (!ring.active) continue;
                for (int k = 0; k < RingPoints; k++)
                {
                    float a = 2f * Mathf.PI * k / RingPoints;
                    float x = ring.centre.x + ring.radius * Mathf.Cos(a), z = ring.centre.z + ring.radius * Mathf.Sin(a);
                    _ringPositions[k] = new Vector3(x, waterLevel + Swell(x, z, Time.timeAsDouble, SwellAmplitude) + 0.02f, z);
                }
                line.positionCount = RingPoints;
                line.SetPositions(_ringPositions);
                float fade = 1f - ring.radius / ringReach;
                line.startColor = line.endColor = new Color(0.6f, 0.8f, 1f, fade);
            }
        }

        // ---- Touch ----

        /// <summary>Starts a ring on the water at a point (a tap, or a test).</summary>
        public void StartRing(Vector3 point)
        {
            if (_rings.Length == 0) return;
            int slot = 0;
            for (int i = 0; i < _rings.Length; i++)
            {
                if (!_rings[i].active) { slot = i; break; }
                if (_rings[i].radius > _rings[slot].radius) slot = i;
            }
            _rings[slot] = new Ring { active = true, centre = new Vector3(point.x, waterLevel, point.z), radius = 0f };
            RingsStarted++;
        }

        /// <summary>Strikes a rod at a place along it now (a press, or a test).</summary>
        public bool PressRod(ChimeRod rod, float along)
        {
            var resonator = rod != null && rod.emitter != null ? rod.emitter.generator as ResonatorGenerator : null;
            if (resonator == null) return false;
            long frame = resonator.StreamFrame;
            if (frame < 0) return false;
            float strength = pressStrike * ResonatorStrikeBound.Scale(resonator.GetParameterTarget(ResonatorParam.DecaySeconds), resonator.GetParameterTarget(ResonatorParam.MasterGainDb));
            resonator.StrikeAt(along, strength, frame);
            PressStrikes++;
            return true;
        }

        public bool TouchDown(int pointerId, Ray ray)
        {
            foreach (ChimeRod rod in rods)
            {
                if (rod == null || rod.Capsule == null) continue;
                if (rod.Capsule.Raycast(ray, out RaycastHit hit, 100f))
                    return PressRod(rod, rod.Along(hit.point));
            }
            return false;
        }

        public void TouchMove(int pointerId, Ray ray) { }
        public void TouchUp(int pointerId) { }

        /// <summary>A tap on the water starts a ring where the ray meets the water's rest level, inside the pool.</summary>
        public void Tap(Ray ray)
        {
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return;
            float s = (waterLevel - ray.origin.y) / ray.direction.y;
            if (s <= 0f) return;
            Vector3 point = ray.origin + s * ray.direction;
            if (new Vector2(point.x, point.z).magnitude > poolRadius + 1f) return;
            StartRing(point);
        }
    }
}
