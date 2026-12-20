using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// A wave over the surface of a simulated host (Reactive Geometry Phase 8, plan §5.2): a
    /// deformation layer that pushes the membrane, and a glow layer that a
    /// <see cref="SurfaceWaveChannelEffect"/> carries to the material. It travels over the
    /// neighbour graph, so it goes round a fold and never jumps a gap. Struck by contact
    /// (<c>ContactSurface</c>), from code (<see cref="Strike(int, float, Color, float)"/>) or by its
    /// event parameter. Owns the wave stage while the host's simulation exists.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class SurfaceWave : HostBoundComponent, ISimulationStageSource, ISurfaceWaveSettingsSource
    {
        [SerializeField] private SurfaceWaveSettings settings = SurfaceWaveSettings.Default;
        [Header("Strike event")]
        [SerializeField, Min(0), Tooltip("The vertex the strike event and Strike() without a vertex strike.")]
        private int strikeVertex;
        [SerializeField, Tooltip("The glow a strike from the event puts into the glow layer, per unit of impulse.")]
        private Color strikeColour = Color.white;
        [SerializeField, Min(0.001f), Tooltip("Seconds over which a strike from the event enters the wave. Never sharper than the mesh can carry.")]
        private float strikeContactTime = 0.15f;

        private const int SpeedSlot = 0;
        private const int DampingSlot = 1;
        private const int ForceSlot = 2;
        private const int GlowSpeedSlot = 3;
        private const int GlowFadeSlot = 4;
        private const int StrikeSlot = 5;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("surfaceWave", "speed"),
            FloatParameter("surfaceWave", "damping"),
            FloatParameter("surfaceWave", "force"),
            FloatParameter("surfaceWave", "glowSpeed"),
            FloatParameter("surfaceWave", "glowFade"),
            EventParameter("surfaceWave", "strike"),
        };

        private SurfaceWaveStage _stage;
        private NeighbourSimulation _simulation;
        private string _problem;
        private string _reported;

        protected override GeometryParameter[] ParameterTable => ParameterList;

        /// <summary>The serialized settings; parameters set from outside override some of them.</summary>
        public SurfaceWaveSettings Settings
        {
            get => settings;
            set => settings = value;
        }

        public int StrikeVertex
        {
            get => strikeVertex;
            set => strikeVertex = Mathf.Max(0, value);
        }

        public Color StrikeColour
        {
            get => strikeColour;
            set => strikeColour = value;
        }

        public float StrikeContactTime
        {
            get => strikeContactTime;
            set => strikeContactTime = Mathf.Max(0.001f, value);
        }

        /// <summary>The wave, while the host's simulation exists; otherwise null.</summary>
        public SurfaceWaveStage Stage => _stage;

        /// <summary>Why the wave does not run, or does not run as asked; null when it does.</summary>
        public string Problem => _problem;

        /// <summary>The settings the stage runs with: the serialized ones and any parameter set from outside.</summary>
        public SurfaceWaveSettings CurrentSettings
        {
            get
            {
                SurfaceWaveSettings current = settings;
                current.deformation.speed = Controlled(SpeedSlot, settings.deformation.speed);
                current.deformation.damping = Controlled(DampingSlot, settings.deformation.damping);
                current.forceGain = Controlled(ForceSlot, settings.forceGain);
                current.glow.speed = Controlled(GlowSpeedSlot, settings.glow.speed);
                current.glow.damping = Controlled(GlowFadeSlot, settings.glow.damping);
                return current;
            }
        }

        /// <summary>
        /// The fastest speed no vertex lowers at the host's step and these sub-steps, or 0 before
        /// the wave exists.
        /// </summary>
        public float StableSpeed
        {
            get
            {
                if (_stage == null || Target is not ProceduralMeshRenderer host) return 0f;
                return _stage.StableSpeed(host.Parameters.fixedDeltaTime, settings.subSteps);
            }
        }

        /// <summary>
        /// A strike from code (D14) at <paramref name="vertex"/>: <paramref name="impulse"/> into the
        /// deformation layer (negative pushes inward), <paramref name="glow"/> times its magnitude into
        /// the glow layer, over <paramref name="contactTime"/> seconds from the next step. Returns
        /// false, and does nothing, while the wave does not exist or the vertex is not on the surface.
        /// </summary>
        public bool Strike(int vertex, float impulse, Color glow, float contactTime)
        {
            if (_stage == null || _simulation == null || (uint)vertex >= (uint)_stage.VertexCount)
                return false;
            float magnitude = Mathf.Abs(impulse);
            Color scaled = new(glow.r * magnitude, glow.g * magnitude, glow.b * magnitude);
            _stage.Strike(vertex, impulse, scaled, contactTime, _simulation.StepSequence);
            return true;
        }

        /// <summary>A strike at <see cref="StrikeVertex"/> with <see cref="StrikeColour"/>.</summary>
        public bool Strike(float impulse) => Strike(strikeVertex, impulse, strikeColour, strikeContactTime);

        protected override void OnEvent(int index, float timeOffset, float payload)
        {
            // The strike enters at the next step: a step is the finest time the wave has.
            if (index == StrikeSlot)
                Strike(payload);
        }

        public int AttachOrder => 0;

        public void AttachStages(GeometryResource geometry, NeighbourSimulation simulation)
        {
            DetachStages();
            _problem = ProblemFor(geometry) ?? DuplicateProblem();
            if (_problem != null)
            {
                Report();
                return;
            }
            _simulation = simulation;
            _stage = new SurfaceWaveStage(geometry, CurrentSettings) { SettingsSource = this };
            simulation.AddStage(_stage);
            RefreshProblem();
        }

        public void DetachStages()
        {
            if (_stage == null) return;
            _simulation?.RemoveStage(_stage);
            _stage.Dispose();
            _stage = null;
            _simulation = null;
        }

        /// <summary>
        /// Rebuilds <see cref="Problem"/>: what keeps the wave from running, or a speed above the
        /// stable one. Reported to the console once per change.
        /// </summary>
        public void RefreshProblem()
        {
            ProceduralMeshRenderer host = Target as ProceduralMeshRenderer;
            if (host == null)
                _problem = "No host found. Put the Surface Wave on a Procedural Mesh Renderer or one of its children.";
            else if (!host.SimulationEnabled)
                _problem = "The host has no simulation: the surface wave runs inside its steps. Turn Simulation on.";
            else if (DuplicateProblem() is { } duplicate)
                _problem = duplicate;
            else if (_stage == null)
                _problem = host.IsGenerated ? ProblemFor(host.Resource) : null;
            else
                _problem = SpeedProblem(host);
            Report();
        }

        private string DuplicateProblem()
        {
            SurfaceWave first = Find(Target as ProceduralMeshRenderer);
            return first != null && first != this
                ? $"The host already has a Surface Wave, on '{first.name}': a host has one wave."
                : null;
        }

        private static string ProblemFor(GeometryResource geometry)
        {
            if (geometry == null) return null;
            if (geometry.Layout.Topology != PrimitiveTopology.Triangles)
                return "The surface wave needs a triangle mesh.";
            return null;
        }

        private string SpeedProblem(ProceduralMeshRenderer host)
        {
            SurfaceWaveSettings current = CurrentSettings;
            float stable = _stage.StableSpeed(host.Parameters.fixedDeltaTime, current.subSteps);
            float fastest = Mathf.Max(current.deformation.speed, current.glow.speed);
            if (fastest <= stable) return null;
            string remedy = current.subSteps < SurfaceWaveSettings.MaximumSubSteps
                ? "Raise Sub Steps, or lower the speed"
                : "Lower the speed, or the mesh's resolution";
            return $"A speed of {fastest:0.###} is above the stable {stable:0.###} at this mesh and step: " +
                   $"the wave runs slower where it would be unstable. {remedy}.";
        }

        private void Report()
        {
            if (_problem == _reported) return;
            _reported = _problem;
            if (_problem != null)
                Debug.LogWarning($"{name}: {_problem}", this);
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (_stage == null)
                RefreshProblem();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            DetachStages();
            _reported = null;
        }

        protected override void OnValidate()
        {
            base.OnValidate();
            strikeVertex = Mathf.Max(0, strikeVertex);
            strikeContactTime = Mathf.Max(0.001f, strikeContactTime);
            settings.subSteps = Mathf.Clamp(settings.subSteps, 1, SurfaceWaveSettings.MaximumSubSteps);
            if (_stage != null && Target is ProceduralMeshRenderer)
                RefreshProblem();
        }

        protected override void RegisterWith(IPathDeformerHost host) =>
            (host as ISimulationStageHost)?.RegisterStageSource(this);

        protected override void UnregisterWith(IPathDeformerHost host) =>
            (host as ISimulationStageHost)?.UnregisterStageSource(this);

        /// <summary>The one surface wave of a host, or null (one per host).</summary>
        public static SurfaceWave Find(ProceduralMeshRenderer host)
        {
            if (host == null) return null;
            IReadOnlyList<ISimulationStageSource> sources = host.StageSources;
            for (int i = 0; i < sources.Count; i++)
                if (sources[i] is SurfaceWave wave && wave != null)
                    return wave;
            return null;
        }
    }
}
