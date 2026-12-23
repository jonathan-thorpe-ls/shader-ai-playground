using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// The single geometry host. What it generates comes from serialized
    /// <see cref="GeometryGeneratorSettings"/>; the host knows only that contract, so
    /// procedural generators and imported models plug in from their own assemblies.
    /// Stages are allocated from what the generated geometry needs: path-bound geometry
    /// (tubes, branch trees, skinned imports) gets the path deformation pipeline;
    /// region-bound geometry (fractured shells, panels) gets the region deformation
    /// pipeline; other geometry gets the neighbour simulation and fields when simulation
    /// is enabled.
    /// Nothing is generated until settings are assigned.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Procedural Mesh Renderer")]
    public sealed class ProceduralMeshRenderer : MonoBehaviour, IGeometryHost
    {
        [SerializeReference] private GeometryGeneratorSettings generator;
        [SerializeField] private bool autoGenerate;
        [SerializeField] private Color color = new(0.2f, 0.6f, 1f, 1f);
        [SerializeField, Tooltip("Material to render with. Leave empty for a URP Lit material in the colour above.")]
        private Material material;
        [SerializeField, Tooltip("Per-vertex values that channel effects write every frame and the material reads " +
            "from a vertex attribute (Shader Graph's Vertex Color and UV nodes).")]
        private List<VertexChannelDeclaration> dynamicChannels = new();
        [SerializeField, Tooltip("Run the neighbour simulation on geometry that is neither path-bound nor region-bound.")]
        private bool simulationEnabled = true;
        [SerializeField] private SimulationParameters simulationParameters = SimulationParameters.Nominal;
        [SerializeField] private GeometryFieldSettings fieldSettings = GeometryFieldSettings.Default;
        [SerializeField, FormerlySerializedAs("deformationEnabled"),
         Tooltip("Run path and vertex deformers on path-bound geometry (tubes, branch trees).")]
        private bool pathDeformationEnabled = true;
        [SerializeField, FormerlySerializedAs("drawRestGraph"),
         Tooltip("Draw the rest paths as gizmos when selected.")]
        private bool drawRestPaths;
        [SerializeField, Tooltip("Keep running deformers, the simulation and channel effects while no camera " +
            "sees the mesh. Turn off to skip that work for a mesh out of view: its clocks still advance, so " +
            "deformers and clips are where they would have been when it is seen again, but the simulation " +
            "and dynamic path motion stand still meanwhile.")]
        private bool updateWhenOffscreen = true;

        private GeometryResource _resource;
        private IGeometryGenerator _generator;
        private GeometryGeneratorSettings _generatedSettings;
        // What moves the geometry: one of the four, or null when nothing does.
        private IMotionStage _motion;
        private Material _material;
        private Material _debugMaterial;
        private MeshFilter _filter;
        private MeshRenderer _renderer;
        private bool _pendingRegeneration;
        private string _parameterWarning;
        private SimulationParameters _validatedParameters;
        private Bounds _restBounds;
        private readonly List<IGeometryField> _externalFields = new();
        private readonly GeometryHostItems _items = new();
        private readonly List<string> _channelProblems = new();
        private ChannelPipeline _channels;
        private float _channelTime;
        private string _generationError;
        private bool _skippedSinceSeen;
        private int _skippedUpdates;

        public int VertexCount => _resource?.Layout.VertexCount ?? 0;
        public int TriangleCount => _resource?.Layout.PrimitiveCount ?? 0;
        /// <summary>
        /// The serialized generator settings, or <c>null</c> when none are assigned.
        /// Change them through <see cref="SetGeneratorSettings"/>.
        /// </summary>
        public GeometryGeneratorSettings GeneratorSettings => generator;
        /// <summary>The generator of the current geometry, or <c>null</c> before generation.</summary>
        public IGeometryGenerator Generator => _generator;
        /// <summary>Rest path set of path-bound geometry, or <c>null</c>.</summary>
        public PathSetData PathData => PathDeformation?.Paths.Data;
        public int PathSampleCount => PathData?.SampleCount ?? 0;
        /// <summary>Number of paths (one per tube, one per branch); zero when not path-bound.</summary>
        public int PathCount => PathData?.PathCount ?? 0;
        public bool PathDeformationEnabled
        {
            get => pathDeformationEnabled;
            set => pathDeformationEnabled = value;
        }
        public GeometryResource Resource => _resource;
        public NeighbourSimulation Simulation => SimulationStage?.Simulation;
        public SimulationParameters Parameters => _validatedParameters;
        public string ParameterWarning => _parameterWarning;
        public GeometryFieldSettings FieldSettings => fieldSettings;
        public int LastSimulationStepCount => SimulationStage?.LastStepCount ?? 0;
        public float LastDroppedSimulationTime => SimulationStage?.LastDroppedTime ?? 0f;
        public float SimulationTime => SimulationStage?.Time ?? 0f;
        /// <summary>What moves the generated geometry, or null: its paths, its regions, the surface stage or the simulation.</summary>
        public IMotionStage Motion => _motion;
        /// <summary>
        /// Clock passed to path and vertex deformers: advanced by the host, reset with the
        /// path base pose and on regeneration. Deformers never read <c>Time.*</c>.
        /// </summary>
        public float PathDeformationTime => (_motion as PathMotionStage)?.Time ?? 0f;
        public bool SimulationEnabled
        {
            get => simulationEnabled;
            set
            {
                if (simulationEnabled == value) return;
                simulationEnabled = value;
                if (isActiveAndEnabled)
                    Generate();
            }
        }
        public bool IsGenerated => _resource != null && _resource.Version > 0;
        /// <summary>Why the last generation failed, or <c>null</c> after a successful one.</summary>
        public string GenerationError => _generationError;
        public PathDeformationPipeline PathDeformation => (_motion as PathMotionStage)?.Pipeline;
        /// <summary>The region pipeline of region-bound geometry, or <c>null</c>.</summary>
        public RegionDeformationPipeline RegionDeformation => (_motion as RegionMotionStage)?.Pipeline;
        /// <summary>Number of regions the region pipeline moves; zero when not region-bound.</summary>
        public int RegionCount => RegionDeformation?.Regions.RegionCount ?? 0;
        /// <summary>Clock passed to region deformers; advanced by the host and reset on regeneration.</summary>
        public float RegionDeformationTime => (_motion as RegionMotionStage)?.Time ?? 0f;
        /// <summary>
        /// The surface stage of geometry with neither paths nor regions whose settings ask for it
        /// (vertex deformers on the rest surface), or <c>null</c>.
        /// </summary>
        public SurfaceDeformationPipeline SurfaceDeformation => (_motion as SurfaceMotionStage)?.Pipeline;
        /// <summary>Clock passed to vertex deformers on the surface stage; advanced by the host and reset on regeneration.</summary>
        public float SurfaceDeformationTime => (_motion as SurfaceMotionStage)?.Time ?? 0f;
        /// <summary>The channel pipeline, or <c>null</c> when no dynamic channel is declared.</summary>
        public ChannelPipeline Channels => _channels;
        /// <summary>The channels of the current geometry: the generator's static ones and the host's dynamic ones.</summary>
        public ChannelLayout ChannelLayout => _resource?.Layout.Channels ?? ChannelLayout.Empty;
        /// <summary>Clock passed to channel effects; advances in Play mode and resets on regeneration.</summary>
        public float ChannelTime => _channelTime;

        /// <summary>
        /// Whether deformers, the simulation and channel effects run while no camera sees the
        /// mesh. Off skips that work; clocks still advance.
        /// </summary>
        public bool UpdateWhenOffscreen
        {
            get => updateWhenOffscreen;
            set => updateWhenOffscreen = value;
        }

        /// <summary>Updates skipped so far because the mesh was out of view.</summary>
        public int SkippedUpdateCount => _skippedUpdates;
        /// <summary>
        /// Registered channel effects that cannot run on the current geometry, and why.
        /// Refreshed when geometry is generated and when an effect registers; call
        /// <see cref="RefreshChannelProblems"/> after renaming an effect's channel.
        /// </summary>
        public IReadOnlyList<string> ChannelProblems => _channelProblems;
        /// <summary>
        /// The material to render with, or <c>null</c> for the host's own URP Lit material.
        /// The host never modifies or destroys an assigned material.
        /// </summary>
        public Material Material
        {
            get => material;
            set
            {
                material = value;
                ApplyMaterial();
            }
        }

        /// <summary>Replaces the dynamic channel declarations and regenerates when enabled.</summary>
        public void SetDynamicChannels(IEnumerable<VertexChannelDeclaration> channels)
        {
            if (channels == null) throw new ArgumentNullException(nameof(channels));
            dynamicChannels = new List<VertexChannelDeclaration>(channels);
            if (isActiveAndEnabled)
                Generate();
        }

        /// <summary>Replaces the generator settings and regenerates when enabled.</summary>
        public void SetGeneratorSettings(GeometryGeneratorSettings value)
        {
            generator = value ?? throw new ArgumentNullException(nameof(value));
            generator.Validate();
            if (isActiveAndEnabled)
                Generate();
        }

        public void SetColor(Color value)
        {
            color = value;
            if (_material != null && _material.HasProperty("_BaseColor"))
                _material.SetColor("_BaseColor", value);
        }

        private void Awake()
        {
            _filter = GetComponent<MeshFilter>();
            _renderer = GetComponent<MeshRenderer>();
            if (SimulationParameters.IsUninitialized(simulationParameters))
                simulationParameters = SimulationParameters.Nominal;
            ValidateSimulationParameters();
        }

        private void OnEnable()
        {
            Generate();
        }

        private void OnValidate()
        {
            generator?.Validate();
            bool geometryChanged = _resource != null && generator != null &&
                (!generator.SameAs(_generatedSettings) || DynamicChannelsChanged());
            ValidateSimulationParameters();
            if (isActiveAndEnabled)
                _pendingRegeneration = autoGenerate && geometryChanged;
            if (_material != null && _material.HasProperty("_BaseColor"))
                _material.SetColor("_BaseColor", color);
            if (_resource != null && _renderer != null && !ShowingDebugMaterial())
                ApplyMaterial();
        }

        private void Update()
        {
            if (_pendingRegeneration)
            {
                _pendingRegeneration = false;
                Generate();
                return;
            }

            if (!Application.isPlaying || _resource == null)
                return;

            if (!updateWhenOffscreen && _renderer != null && !_renderer.isVisible)
            {
                SkipUpdate(Time.deltaTime);
                return;
            }
            _skippedSinceSeen = false;
            if (MotionEnabled)
                StepMotion(Time.deltaTime);
            // After this frame's deformation, so effects read the pose that is drawn.
            if (_channels != null)
                StepChannels(Time.deltaTime);
        }

        /// <summary>
        /// An update for a mesh nobody sees: the clocks advance and nothing is dispatched.
        /// The simulation has no clock to advance; it resumes from where it stopped.
        /// </summary>
        private void SkipUpdate(float deltaTime)
        {
            deltaTime = Mathf.Max(0f, deltaTime);
            _skippedSinceSeen = true;
            _skippedUpdates++;
            if (MotionEnabled)
                _motion.Skip(deltaTime);
            if (_channels != null)
                _channelTime += deltaTime;
        }

        // Unity calls this while it culls, before the frame is drawn. A mesh that skipped
        // updates is brought to the present here, so it is not seen in the pose it had
        // when it left view.
        private void OnBecameVisible()
        {
            if (!_skippedSinceSeen || !Application.isPlaying || _resource == null)
                return;
            _skippedSinceSeen = false;
            if (MotionEnabled && _motion.CatchUp())
                PublishMotion();
            if (_channels != null)
                StepChannels(0f);
        }

        // Paths and the simulation can be switched off without a new geometry.
        private bool MotionEnabled => _motion switch
        {
            null => false,
            PathMotionStage => pathDeformationEnabled,
            SimulationMotionStage => simulationEnabled,
            _ => true
        };

        /// <summary>The simulation when it is what moves the geometry, with the settings as they are now; or null.</summary>
        private SimulationMotionStage SimulationStage
        {
            get
            {
                if (_motion is not SimulationMotionStage stage) return null;
                stage.Parameters = _validatedParameters;
                stage.SetFieldSettings(in fieldSettings);
                return stage;
            }
        }

        private void StepMotion(float deltaTime)
        {
            IMotionStage motion = SimulationStage ?? _motion;
            if (motion.Step(Mathf.Max(0f, deltaTime)))
                PublishMotion();
        }

        private void PublishMotion() => _resource.MarkUpdated(ExpandedBounds());

        /// <summary>The motion when it is of the kind a caller asks for; throws when the geometry has another.</summary>
        private T Require<T>(string problem) where T : class, IMotionStage =>
            _motion as T ?? throw new InvalidOperationException(problem);

        public void Generate()
        {
            if (!SystemInfo.supportsComputeShaders)
            {
                Debug.LogError("ProceduralMeshRenderer requires compute shader support.", this);
                return;
            }

            Release();
            _generationError = null;
            if (generator == null)
            {
                _generationError = "No generator is assigned.";
                return;
            }
            try
            {
                GeometryGeneratorSettings generatorSettings = generator;
                generatorSettings.Validate();
                _generator = generatorSettings.CreateGenerator();
                _resource = new GeometryResource(WithDynamicChannels(_generator.Plan()));
                ValidationResult validation = GeometryBuild.Run($"ProcGeo Generate {name}", _generator, _resource);
                if (validation.ErrorCount != 0)
                {
                    throw new GeometryGenerationException(
                        $"GPU validation failed with {validation.ErrorCount} error(s); first element {validation.FirstElement}.");
                }

                ValidateSimulationParameters();
                _generatedSettings = generatorSettings.Clone();
                _restBounds = _resource.Mesh.bounds;
                RefreshDeformers();
                _motion = CreateMotion(generatorSettings);
                if (_motion != null)
                    PublishMotion();
                // After the simulation: a wave, contact.
                SimulationStage?.ReattachFrom(0);

                if (_resource.Layout.Channels.HasDynamic)
                    _channels = new ChannelPipeline(_resource);
                RefreshChannelProblems();

                _filter.sharedMesh = _resource.Mesh;
                ApplyMaterial();
            }
            catch (Exception exception)
            {
                _generationError = exception.Message;
                Release();
                throw;
            }
        }

        // What the geometry is bound to decides: paths, then regions, then the surface stage; the
        // simulation moves what nothing else does.
        private IMotionStage CreateMotion(GeometryGeneratorSettings settings)
        {
            ShapeSetData shapes = settings.CreateShapes(_generator);
            PathSkinningData pathBinding = settings.CreatePathBinding(_generator);
            if (pathBinding != null)
            {
                if (shapes != null)
                    pathBinding.WithShapes(shapes);
                PathDeformationPipeline pipeline = new(_resource, pathBinding, settings.PathDeformationSettings);
                if (pathBinding.Clips != null)
                    _restBounds.Encapsulate(PosedBounds(pathBinding, _restBounds));
                return new PathMotionStage(pipeline, _items);
            }
            if (settings.CreateRegionBinding(_generator) is { } regionBinding)
                return new RegionMotionStage(
                    new RegionDeformationPipeline(_resource, regionBinding, settings.RegionDeformationSettings), _items);
            if (settings.UsesSurfaceStage)
                return new SurfaceMotionStage(
                    new SurfaceDeformationPipeline(_resource, settings.SurfaceDeformationSettings, shapes), _items);
            if (!simulationEnabled)
                return null;
            SimulationMotionStage simulation = new(_resource, _items, transform, _externalFields)
            {
                Parameters = _validatedParameters
            };
            RebuildFields(simulation);
            return simulation;
        }

        public void SetSimulationParameters(SimulationParameters parameters)
        {
            simulationParameters = parameters;
            ValidateSimulationParameters();
        }

        public void SetRuntimeSimulationControls(float newStiffness, float newDamping)
        {
            simulationParameters.stiffness = Mathf.Clamp(newStiffness, 0f, 240f);
            simulationParameters.damping = Mathf.Clamp(newDamping, 0f, 16f);
            _validatedParameters.stiffness = simulationParameters.stiffness;
            _validatedParameters.damping = simulationParameters.damping;
        }

        public void SetFieldSettings(GeometryFieldSettings settings)
        {
            fieldSettings = settings;
            RebuildFields(SimulationStage);
        }

        public void SetRuntimeFieldControls(float pulseAmplitude, float directionalStrength)
        {
            fieldSettings.pulseAmplitude = Mathf.Clamp(
                SpatialDeformationValidation.Finite(pulseAmplitude, 0f),
                0f,
                240f);
            fieldSettings.directionalStrength = Mathf.Clamp(
                SpatialDeformationValidation.Finite(directionalStrength, 0f),
                0f,
                240f);
        }

        public void RegisterField(IGeometryField field)
        {
            if (field == null) throw new ArgumentNullException(nameof(field));
            if (_externalFields.Contains(field)) return;
            _externalFields.Add(field);
            RebuildFields(SimulationStage);
        }

        public void UnregisterField(IGeometryField field)
        {
            if (!_externalFields.Remove(field)) return;
            RebuildFields(SimulationStage);
        }

        /// <summary>
        /// Shows a vertex scalar over the range its descriptor declares, or over 0 to 1
        /// when it declares none.
        /// </summary>
        public void SetDebugAttribute(AttributeId attribute)
        {
            if (_resource == null)
                throw new InvalidOperationException("Geometry has not been generated.");
            AttributeMetadata metadata = _resource.Attributes.Require(attribute).Descriptor.Metadata;
            if (metadata != null && metadata.HasRange)
                SetDebugAttribute(attribute, metadata.Minimum, metadata.Maximum);
            else
                SetDebugAttribute(attribute, 0f, 1f);
        }

        public void SetDebugAttribute(AttributeId attribute, float minimum, float maximum)
        {
            if (_resource == null)
                throw new InvalidOperationException("Geometry has not been generated.");
            AttributeSet.Entry entry = _resource.Attributes.Require(attribute);
            if (entry.Descriptor.Domain != AttributeDomain.Vertex ||
                entry.Descriptor.Format != AttributeFormat.Float)
            {
                throw new InvalidOperationException(
                    $"Debug attribute '{attribute}' must be a vertex scalar.");
            }
            if (_debugMaterial == null)
            {
                Shader shader = Shader.Find("Sonosthesia/ProcGeo/AttributeDebug")
                    ?? throw new InvalidOperationException(
                        "Sonosthesia/ProcGeo/AttributeDebug shader was not found.");
                _debugMaterial = new Material(shader)
                {
                    name = $"{name} Attribute Debug",
                    hideFlags = HideFlags.DontSave
                };
            }
            _debugMaterial.SetBuffer("_DebugAttribute", entry.Buffer);
            _debugMaterial.SetFloat("_DebugMinimum", minimum);
            _debugMaterial.SetFloat(
                "_DebugRange", Mathf.Max(maximum - minimum, 0.0001f));
            _renderer.sharedMaterial = _debugMaterial;
        }

        /// <summary>Returns from the attribute debug view to the assigned or built-in material.</summary>
        public void ShowLitMaterial() => ApplyMaterial();

        private bool ShowingDebugMaterial() =>
            _debugMaterial != null && _renderer != null && _renderer.sharedMaterial == _debugMaterial;

        // The assigned material is used as it is. Without one the host owns a URP Lit
        // material in its colour, created on first need.
        private void ApplyMaterial()
        {
            if (_renderer == null || _resource == null)
                return;
            if (material != null)
            {
                _renderer.sharedMaterial = material;
                return;
            }
            if (_material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                _material = new Material(shader)
                {
                    name = $"{name} Procedural Lit",
                    hideFlags = HideFlags.DontSave
                };
            }
            if (_material.HasProperty("_BaseColor"))
                _material.SetColor("_BaseColor", color);
            _renderer.sharedMaterial = _material;
        }

        private GeometryLayout WithDynamicChannels(GeometryLayout layout)
        {
            if (dynamicChannels == null || dynamicChannels.Count == 0)
                return layout;
            List<ChannelDescriptor> added = new(dynamicChannels.Count);
            try
            {
                foreach (VertexChannelDeclaration declaration in dynamicChannels)
                    added.Add(declaration.ToDescriptor(ChannelRate.Dynamic));
                return layout.WithChannels(layout.Channels.With(added));
            }
            catch (ArgumentException exception)
            {
                throw new GeometryGenerationException($"Dynamic channels: {exception.Message}");
            }
        }

        // True when the declared dynamic channels differ from those of the generated mesh.
        private bool DynamicChannelsChanged()
        {
            ChannelLayout layout = _resource.Layout.Channels;
            int declared = dynamicChannels?.Count ?? 0;
            int generated = 0;
            foreach (ChannelDescriptor channel in layout.Channels)
            {
                if (channel.Rate == ChannelRate.Dynamic)
                    generated++;
            }
            if (declared != generated)
                return true;
            for (int i = 0; i < declared; i++)
            {
                VertexChannelDeclaration declaration = dynamicChannels[i];
                if (!layout.TryFind(declaration.name, out ChannelDescriptor channel) ||
                    channel.Rate != ChannelRate.Dynamic || channel.Slot != declaration.slot ||
                    channel.Component != declaration.component ||
                    channel.Width != Mathf.Max(1, declaration.width))
                    return true;
            }
            return false;
        }

        /// <summary>Advances the channel clock and runs the channel effects once.</summary>
        public void StepChannels(float deltaTime)
        {
            if (_channels == null)
                throw new InvalidOperationException("The generated geometry has no dynamic channel.");
            deltaTime = Mathf.Max(0f, deltaTime);
            _channelTime += deltaTime;
            _channels.Execute(_items.ChannelEffects, PathDeformation, deltaTime, _channelTime, RegionDeformation);
        }

        public void Register(IGeometryHostItem item)
        {
            _items.Add(item, out int stageIndex, out bool channel);
            // A source registered while the simulation exists attaches at once; otherwise when the
            // geometry is generated with a simulation.
            if (stageIndex >= 0)
                SimulationStage?.ReattachFrom(stageIndex);
            if (channel)
                RefreshChannelProblems();
        }

        public void Unregister(IGeometryHostItem item)
        {
            if (item == null) return;
            _items.Remove(item, out int stageIndex, out bool channel);
            if (stageIndex >= 0)
            {
                SimulationMotionStage.Detach((ISimulationStageSource)item);
                SimulationStage?.ReattachFrom(stageIndex);
            }
            if (channel)
                RefreshChannelProblems();
        }

        /// <summary>Rebuilds <see cref="ChannelProblems"/> from the registered effects.</summary>
        public void RefreshChannelProblems()
        {
            _channelProblems.Clear();
            if (_resource == null)
                return;
            foreach (IChannelEffect effect in _items.ChannelEffects)
            {
                if (effect == null || (effect is UnityEngine.Object unityObject && unityObject == null))
                    continue;
                string problem = ChannelPipeline.Problem(
                    _resource.Layout.Channels, effect, _motion is PathMotionStage, _motion is RegionMotionStage);
                if (problem != null)
                    _channelProblems.Add(problem);
            }
        }

        public void ApplyImpulse(int vertex, Vector3 direction, float magnitude)
        {
            NeighbourSimulation simulation = Require<SimulationMotionStage>("Simulation is not enabled.").Simulation;
            simulation.ApplyImpulse(vertex, direction, magnitude);
            simulation.Publish();
        }

        public void ResetSimulation()
        {
            if (SimulationStage is not { } stage) return;
            stage.Reset();
            PublishMotion();
        }

        public void SingleStepSimulation()
        {
            _ = Require<SimulationMotionStage>("Simulation is not enabled.");
            SimulationStage.SingleStep();
            PublishMotion();
        }

        public void SetSimulationPaused(bool paused)
        {
            simulationParameters.paused = paused;
            ValidateSimulationParameters();
        }

        public SimulationStatus ReadSimulationStatus() =>
            _motion is SimulationMotionStage
                ? SimulationDiagnostics.ReadStatus(_resource)
                : default;

        private void OnDisable()
        {
            Release();
        }

        private void OnDestroy()
        {
            Release();
        }

        private void Release()
        {
            if (_filter != null)
                _filter.sharedMesh = null;
            if (_renderer != null)
                _renderer.sharedMaterial = null;
            if (_material != null)
            {
                DestroyOwned(_material);
                _material = null;
            }
            _motion?.Dispose();
            _motion = null;
            _channels?.Dispose();
            _channels = null;
            _channelTime = 0f;
            _channelProblems.Clear();
            _generator?.Dispose();
            _generator = null;
            _generatedSettings = null;
            _resource?.Dispose();
            _resource = null;
            if (_debugMaterial != null)
            {
                DestroyOwned(_debugMaterial);
                _debugMaterial = null;
            }
        }

        private void RebuildFields(SimulationMotionStage stage)
        {
            if (stage == null || !simulationEnabled) return;
            if (fieldSettings.fieldsEnabled)
                fieldSettings.graphSourceVertex = Mathf.Clamp(
                    fieldSettings.graphSourceVertex, 0, _resource.Layout.VertexCount - 1);
            stage.SetFieldSettings(in fieldSettings);
            stage.RebuildFields();
        }

        private static void DestroyOwned(UnityEngine.Object target)
        {
            if (Application.isPlaying)
                Destroy(target);
            else
                DestroyImmediate(target);
        }

        private void ValidateSimulationParameters()
        {
            if (SimulationParameters.IsUninitialized(simulationParameters))
                simulationParameters = SimulationParameters.Nominal;
            _validatedParameters = SimulationParameters.Validate(
                simulationParameters, out var issues);
            string warning = issues.Count == 0
                ? string.Empty
                : string.Join(" ", issues);
            if (warning != _parameterWarning)
            {
                _parameterWarning = warning;
                if (!string.IsNullOrEmpty(warning) && Application.isPlaying)
                    Debug.LogWarning($"Using clamped simulation parameters: {warning}", this);
            }
        }

        /// <summary>
        /// The bounds of the generated mesh at rest, in object space (with a path's clips, of
        /// every pose they reach), before the margin for motion that the drawn bounds add.
        /// </summary>
        public Bounds RestBounds => _restBounds;

        private Bounds ExpandedBounds()
        {
            Bounds bounds = _restBounds;
            float reach = _motion?.MaximumReach ?? 0f;
            // Nothing bounds what a path's vertex deformers add to its samples' motion: the
            // simulation's margin stands in for it, as it always has.
            if (_motion is PathMotionStage && Shapes == null && simulationEnabled)
                reach += _validatedParameters.maximumDisplacement;
            bounds.Expand(reach * 2f);
            return bounds;
        }

        /// <summary>Advances the path clock and runs path and vertex deformers once.</summary>
        public void StepPathDeformation(float deltaTime)
        {
            _ = Require<PathMotionStage>("The generated geometry is not path-bound.");
            StepMotion(deltaTime);
        }

        public void ResetPathDeformation()
        {
            Require<PathMotionStage>("The generated geometry is not path-bound.").Reset();
            PublishMotion();
        }

        /// <summary>Live path sample positions, read back synchronously (debugging only).</summary>
        public Vector3[] CaptureLivePathPositions()
        {
            return Require<PathMotionStage>("The generated geometry is not path-bound.").Pipeline.Paths.ReadLivePositionsOnce();
        }

        /// <summary>
        /// Registers enabled deformer components on this object and its children that
        /// target this host. Deformers elsewhere register themselves when enabled.
        /// </summary>
        public void RefreshDeformers()
        {
            foreach (HostBoundComponent component in
                     GetComponentsInChildren<HostBoundComponent>())
            {
                if (!ReferenceEquals(component.Target, this))
                    continue;
                Register(component);
            }
        }

        /// <summary>Advances the region clock and runs the region deformers once.</summary>
        public void StepRegionDeformation(float deltaTime)
        {
            _ = Require<RegionMotionStage>("The generated geometry is not region-bound.");
            StepMotion(deltaTime);
        }

        /// <summary>Advances the surface clock and runs the vertex deformers on the rest surface once.</summary>
        public void StepSurfaceDeformation(float deltaTime)
        {
            _ = Require<SurfaceMotionStage>("The generated geometry does not run the surface stage.");
            StepMotion(deltaTime);
        }

        /// <summary>Publishes the rest surface and returns the surface clock to zero.</summary>
        public void ResetSurfaceDeformation()
        {
            Require<SurfaceMotionStage>("The generated geometry does not run the surface stage.").Reset();
            PublishMotion();
        }

        /// <summary>Returns every region to rest and the region clock to zero.</summary>
        public void ResetRegionDeformation()
        {
            Require<RegionMotionStage>("The generated geometry is not region-bound.").Reset();
            PublishMotion();
        }

        /// <summary>
        /// The components that add stages to the simulation (Phase 8: the surface wave, contact).
        /// A source registered while the simulation exists attaches at once; otherwise when the
        /// geometry is generated with a simulation.
        /// </summary>
        public IReadOnlyList<ISimulationStageSource> StageSources => _items.StageSources;

        /// <summary>
        /// The shape pass of the generated geometry, or null when it has no shapes or runs neither
        /// the path pipeline nor the surface stage.
        /// </summary>
        public ShapeStage Shapes => PathDeformation?.Shapes ?? SurfaceDeformation?.Shapes;

        /// <summary>The clips the generated geometry can play, or null when it has none.</summary>
        public PathClipSetData Clips => PathDeformation?.Pose?.Clips;

        // Clips move the path samples. The surface keeps, round the posed samples,
        // the margin it has round them at rest.
        private static Bounds PosedBounds(PathSkinningData binding, Bounds restSurface)
        {
            Vector3 minimum = Vector3.positiveInfinity;
            Vector3 maximum = Vector3.negativeInfinity;
            foreach (Vector3 sample in binding.Paths.Positions)
            {
                minimum = Vector3.Min(minimum, sample);
                maximum = Vector3.Max(maximum, sample);
            }
            Vector3 margins = Vector3.Max(
                Vector3.zero, Vector3.Max(restSurface.max - maximum, minimum - restSurface.min));
            // A pose turns the surface with its path, so the widest margin applies every way.
            Vector3 margin = Vector3.one * Mathf.Max(margins.x, Mathf.Max(margins.y, margins.z));
            Bounds posed = binding.Clips.SampleBounds;
            posed.SetMinMax(posed.min - margin, posed.max + margin);
            return posed;
        }

        private void OnDrawGizmosSelected()
        {
            PathSetData paths = PathData;
            if (!drawRestPaths || paths == null)
                return;
            Gizmos.color = new Color(0.2f, 0.95f, 0.72f, 0.9f);
            foreach (PathRecord path in paths.Paths)
            {
                int start = (int)path.SampleOffset;
                int end = start + (int)path.SampleCount - 1;
                for (int i = start; i < end; i++)
                {
                    Gizmos.DrawLine(
                        transform.TransformPoint(paths.Positions[i]),
                        transform.TransformPoint(paths.Positions[i + 1]));
                }
            }
        }
    }
}
