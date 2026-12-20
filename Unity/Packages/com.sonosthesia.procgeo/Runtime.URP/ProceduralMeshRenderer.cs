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
    public sealed class ProceduralMeshRenderer : MonoBehaviour,
        IPathDeformerHost, IChannelEffectHost, IPathPoseHost, IRegionDeformerHost, IShapeHost, ISimulationStageHost
    {
        [SerializeReference] private GeometryGeneratorSettings generator;
        [SerializeField] private bool autoGenerate;
        [SerializeField] private Color color = new(0.2f, 0.6f, 1f, 1f);
        [SerializeField, Tooltip("Material to render with. Leave empty for a URP Lit material in the colour above.")]
        private Material material;
        [SerializeField, Tooltip("Per-vertex values that channel effects write every frame and the material reads " +
            "from a vertex attribute (Shader Graph's Vertex Color and UV nodes).")]
        private List<ChannelDeclaration> dynamicChannels = new();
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
        private GeometryCommandScheduler _scheduler;
        private NeighbourSimulation _simulation;
        private FieldAccumulator _fields;
        private GraphDistanceOperator _graphDistance;
        private SimulationScheduler _simulationScheduler;
        private PathDeformationPipeline _pathDeformation;
        private RegionDeformationPipeline _regionDeformation;
        private SurfaceDeformationPipeline _surfaceDeformation;
        private Material _material;
        private Material _debugMaterial;
        private MeshFilter _filter;
        private MeshRenderer _renderer;
        private bool _pendingRegeneration;
        private string _parameterWarning;
        private SimulationParameters _validatedParameters;
        private Bounds _restBounds;
        private readonly List<IGeometryField> _externalFields = new();
        private readonly List<IPathDeformer> _pathDeformers = new();
        private readonly List<IVertexDeformer> _vertexDeformers = new();
        private readonly List<IChannelEffect> _channelEffects = new();
        private readonly List<IPathPoseDriver> _poseDrivers = new();
        private readonly List<IRegionDeformer> _regionDeformers = new();
        private readonly List<IShapeDriver> _shapeDrivers = new();
        private readonly List<ISimulationStageSource> _stageSources = new();
        private readonly List<string> _channelProblems = new();
        private ChannelPipeline _channels;
        private float _channelTime;
        private float _simulationTime;
        private float _pathTime;
        private float _regionTime;
        private float _surfaceTime;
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
        public PathSetData PathData => _pathDeformation?.Paths.Data;
        public int PathSampleCount => PathData?.SampleCount ?? 0;
        /// <summary>Number of paths (one per tube, one per branch); zero when not path-bound.</summary>
        public int PathCount => PathData?.PathCount ?? 0;
        public bool PathDeformationEnabled
        {
            get => pathDeformationEnabled;
            set => pathDeformationEnabled = value;
        }
        public GeometryResource Resource => _resource;
        public NeighbourSimulation Simulation => _simulation;
        public SimulationParameters Parameters => _validatedParameters;
        public string ParameterWarning => _parameterWarning;
        public GeometryFieldSettings FieldSettings => fieldSettings;
        public int LastSimulationStepCount => _simulationScheduler?.LastStepCount ?? 0;
        public float LastDroppedSimulationTime => _simulationScheduler?.LastDroppedTime ?? 0f;
        public float SimulationTime => _simulationTime;
        /// <summary>
        /// Clock passed to path and vertex deformers: advanced by the host, reset with the
        /// path base pose and on regeneration. Deformers never read <c>Time.*</c>.
        /// </summary>
        public float PathDeformationTime => _pathTime;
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
        public PathDeformationPipeline PathDeformation => _pathDeformation;
        /// <summary>The region pipeline of region-bound geometry, or <c>null</c>.</summary>
        public RegionDeformationPipeline RegionDeformation => _regionDeformation;
        /// <summary>Number of regions the region pipeline moves; zero when not region-bound.</summary>
        public int RegionCount => _regionDeformation?.Regions.RegionCount ?? 0;
        /// <summary>Clock passed to region deformers; advanced by the host and reset on regeneration.</summary>
        public float RegionDeformationTime => _regionTime;
        /// <summary>
        /// The surface stage of geometry with neither paths nor regions whose settings ask for it
        /// (vertex deformers on the rest surface), or <c>null</c>.
        /// </summary>
        public SurfaceDeformationPipeline SurfaceDeformation => _surfaceDeformation;
        /// <summary>Clock passed to vertex deformers on the surface stage; advanced by the host and reset on regeneration.</summary>
        public float SurfaceDeformationTime => _surfaceTime;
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
        public void SetDynamicChannels(IEnumerable<ChannelDeclaration> channels)
        {
            if (channels == null) throw new ArgumentNullException(nameof(channels));
            dynamicChannels = new List<ChannelDeclaration>(channels);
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
            if (_pathDeformation != null)
            {
                if (pathDeformationEnabled)
                    StepPathDeformation(Time.deltaTime);
            }
            else if (_regionDeformation != null)
            {
                StepRegionDeformation(Time.deltaTime);
            }
            else if (_surfaceDeformation != null)
            {
                StepSurfaceDeformation(Time.deltaTime);
            }
            else
            {
                StepSimulation();
            }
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
            if (_pathDeformation != null)
            {
                if (pathDeformationEnabled)
                {
                    _pathTime += deltaTime;
                    DrivePose(deltaTime);
                }
            }
            else if (_regionDeformation != null)
            {
                _regionTime += deltaTime;
            }
            else if (_surfaceDeformation != null)
            {
                _surfaceTime += deltaTime;
            }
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
            if (_pathDeformation != null)
            {
                if (pathDeformationEnabled)
                    StepPathDeformation(0f);
            }
            else if (_regionDeformation != null)
            {
                StepRegionDeformation(0f);
            }
            else if (_surfaceDeformation != null)
            {
                StepSurfaceDeformation(0f);
            }
            if (_channels != null)
                StepChannels(0f);
        }

        private void StepSimulation()
        {
            if (!simulationEnabled || _simulation == null)
                return;

            // The fields are recorded only on a frame that steps: their forces act during the
            // steps of that frame, and an impulse is consumed when it is recorded, so one
            // recorded on a frame without a step was lost (Phase 7 M6).
            int steps = _simulationScheduler.Accumulate(Time.deltaTime, _validatedParameters);
            if (steps == 0) return;

            if (_fields != null)
            {
                _fields.Record(new FieldParameters
                {
                    phase = Mathf.Repeat(
                        _simulationTime * fieldSettings.pulseFrequency, 1f),
                    pulseAmplitude = fieldSettings.pulseAmplitude,
                    pulseWidth = fieldSettings.pulseWidth,
                    directionalStrength = fieldSettings.directionalStrength,
                    direction = transform.InverseTransformDirection(
                        fieldSettings.directionalDirection.normalized),
                    pulseWeight = fieldSettings.pulseWeight,
                    directionalWeight = fieldSettings.directionalWeight,
                    simulationTime = _simulationTime
                });
            }

            _simulation.RecordFixedSteps(steps, _validatedParameters);
            _simulationTime += steps * _validatedParameters.fixedDeltaTime;
            _resource.MarkUpdated(ExpandedBounds());
        }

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
                _scheduler = new GeometryCommandScheduler($"ProcGeo Generate {name}");
                TopologyBuilder topology = new();
                AttributeProcessor attributes = new();
                GeometryValidator validator = new();
                _scheduler.Record(command =>
                {
                    _generator.Record(command, _resource);
                    topology.Record(command, _resource);
                    attributes.Record(command, _resource);
                    validator.Record(command, _resource);
                });
                _scheduler.ExecuteOnce();

                uint[] failure = new uint[1];
                _resource.Topology.Scratch.Failure.GetData(failure);
                if (failure[0] != 0)
                    throw new GeometryGenerationException("The topology builder reported a generation failure.");
                ValidationResult[] validation = new ValidationResult[1];
                _resource.ValidationResult.GetData(validation);
                if (validation[0].ErrorCount != 0)
                {
                    throw new GeometryGenerationException(
                        $"GPU validation failed with {validation[0].ErrorCount} error(s); first element {validation[0].FirstElement}.");
                }

                ValidateSimulationParameters();
                _generatedSettings = generatorSettings.Clone();
                _restBounds = _resource.Mesh.bounds;
                RefreshDeformers();
                ShapeSetData shapes = generatorSettings.CreateShapes(_generator);
                PathSkinningData pathBinding = generatorSettings.CreatePathBinding(_generator);
                if (pathBinding != null)
                {
                    if (shapes != null)
                        pathBinding.WithShapes(shapes);
                    _pathDeformation = new PathDeformationPipeline(
                        _resource, pathBinding, generatorSettings.PathDeformationSettings);
                    if (pathBinding.Clips != null)
                        _restBounds.Encapsulate(PosedBounds(pathBinding, _restBounds));
                    _resource.MarkUpdated(ExpandedBounds());
                }
                else if (generatorSettings.CreateRegionBinding(_generator) is { } regionBinding)
                {
                    _regionDeformation = new RegionDeformationPipeline(
                        _resource, regionBinding, generatorSettings.RegionDeformationSettings);
                    _resource.MarkUpdated(ExpandedBounds());
                }
                else if (generatorSettings.UsesSurfaceStage)
                {
                    _surfaceDeformation = new SurfaceDeformationPipeline(
                        _resource, generatorSettings.SurfaceDeformationSettings, shapes);
                    _resource.MarkUpdated(ExpandedBounds());
                }
                else if (simulationEnabled)
                {
                    _simulation = new NeighbourSimulation(_resource);
                    _simulationScheduler = new SimulationScheduler();
                    RebuildFields();
                    _resource.MarkUpdated(ExpandedBounds());
                    // Stages (Phase 8) after the simulation: a wave, contact.
                    for (int i = 0; i < _stageSources.Count; i++)
                        AttachStages(_stageSources[i]);
                }

                if (_resource.Layout.Channels.HasDynamic)
                    _channels = new ChannelPipeline(_resource);
                RefreshChannelProblems();

                _filter.sharedMesh = _resource.Mesh;
                ApplyMaterial();
                Debug.Log(
                    $"Generated {generatorSettings.Describe(_generator, _resource.Layout)} for {name}.",
                    this);
            }
            catch (Exception exception)
            {
                _generationError = exception.Message;
                Release();
                throw;
            }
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
            if (_resource != null && simulationEnabled)
                RebuildFields();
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
            RebuildFields();
        }

        public void UnregisterField(IGeometryField field)
        {
            if (!_externalFields.Remove(field)) return;
            RebuildFields();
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
                foreach (ChannelDeclaration declaration in dynamicChannels)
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
                ChannelDeclaration declaration = dynamicChannels[i];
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
            _channels.Execute(_channelEffects, _pathDeformation, deltaTime, _channelTime, _regionDeformation);
        }

        public void RegisterChannelEffect(IChannelEffect effect)
        {
            if (effect == null) throw new ArgumentNullException(nameof(effect));
            if (_channelEffects.Contains(effect))
                return;
            _channelEffects.Add(effect);
            RefreshChannelProblems();
        }

        public void UnregisterChannelEffect(IChannelEffect effect)
        {
            if (effect != null && _channelEffects.Remove(effect))
                RefreshChannelProblems();
        }

        /// <summary>Rebuilds <see cref="ChannelProblems"/> from the registered effects.</summary>
        public void RefreshChannelProblems()
        {
            _channelProblems.Clear();
            if (_resource == null)
                return;
            foreach (IChannelEffect effect in _channelEffects)
            {
                if (effect == null || (effect is UnityEngine.Object unityObject && unityObject == null))
                    continue;
                string problem = ChannelPipeline.Problem(
                    _resource.Layout.Channels, effect, _pathDeformation != null, _regionDeformation != null);
                if (problem != null)
                    _channelProblems.Add(problem);
            }
        }

        public void ApplyImpulse(int vertex, Vector3 direction, float magnitude)
        {
            if (_simulation == null)
                throw new InvalidOperationException("Simulation is not enabled.");
            _simulation.ApplyImpulse(vertex, direction, magnitude);
            _simulation.Publish();
        }

        public void ResetSimulation()
        {
            _simulation?.Reset();
            _simulationScheduler?.Reset();
            _simulationTime = 0f;
            if (_resource != null && _simulation != null)
                _resource.MarkUpdated(ExpandedBounds());
        }

        public void SingleStepSimulation()
        {
            if (_simulation == null)
                throw new InvalidOperationException("Simulation is not enabled.");
            SimulationParameters single = _validatedParameters;
            single.paused = false;
            _simulation.RecordFixedSteps(1, single);
            _simulationTime += _validatedParameters.fixedDeltaTime;
            _resource.MarkUpdated(ExpandedBounds());
        }

        public void SetSimulationPaused(bool paused)
        {
            simulationParameters.paused = paused;
            ValidateSimulationParameters();
        }

        public SimulationStatus ReadSimulationStatus() =>
            _simulation != null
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
            _scheduler?.Dispose();
            _scheduler = null;
            for (int i = _stageSources.Count - 1; i >= 0; i--)
                DetachStages(_stageSources[i]);
            _simulation?.Dispose();
            _simulation = null;
            _simulationScheduler = null;
            _pathDeformation?.Dispose();
            _pathDeformation = null;
            _pathTime = 0f;
            _regionDeformation?.Dispose();
            _regionDeformation = null;
            _regionTime = 0f;
            _surfaceDeformation?.Dispose();
            _surfaceDeformation = null;
            _surfaceTime = 0f;
            _channels?.Dispose();
            _channels = null;
            _channelTime = 0f;
            _channelProblems.Clear();
            _fields?.Dispose();
            _fields = null;
            _graphDistance?.Dispose();
            _graphDistance = null;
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

        private void RebuildFields()
        {
            _fields?.Dispose();
            _fields = null;
            _graphDistance?.Dispose();
            _graphDistance = null;
            if ((!fieldSettings.fieldsEnabled && _externalFields.Count == 0) ||
                !simulationEnabled || _resource == null)
            {
                return;
            }

            List<IGeometryField> fields = new();
            if (fieldSettings.fieldsEnabled)
            {
                fieldSettings.graphSourceVertex = Mathf.Clamp(
                    fieldSettings.graphSourceVertex,
                    0, _resource.Layout.VertexCount - 1);
                _graphDistance = new GraphDistanceOperator(
                    new[] { fieldSettings.graphSourceVertex },
                    Mathf.Max(8, _resource.Layout.MaxSortDegree *
                        Mathf.CeilToInt(Mathf.Sqrt(_resource.Layout.VertexCount))));
                _graphDistance.Execute(_resource);
                if (fieldSettings.pulseEnabled)
                    fields.Add(new GraphPulseField());
                if (fieldSettings.directionalEnabled)
                    fields.Add(new DirectionalField());
            }
            fields.AddRange(_externalFields);
            if (fields.Count == 0) return;
            _fields = new FieldAccumulator(_resource, fields);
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
            if (_pathDeformation != null)
                bounds.Expand(_pathDeformation.Settings.maximumDisplacement * 2f);
            if (Shapes != null)
                bounds.Expand(Shapes.Reach * 2f);
            else if (_regionDeformation != null)
                bounds.Expand(_regionDeformation.MaximumReach * 2f);
            else if (_surfaceDeformation != null)
                bounds.Expand(_surfaceDeformation.MaximumReach * 2f);
            else if (simulationEnabled)
                bounds.Expand(_validatedParameters.maximumDisplacement * 2f);
            return bounds;
        }

        /// <summary>Advances the path clock and runs path and vertex deformers once.</summary>
        public void StepPathDeformation(float deltaTime)
        {
            if (_pathDeformation == null)
                throw new InvalidOperationException("The generated geometry is not path-bound.");
            deltaTime = Mathf.Max(0f, deltaTime);
            _pathTime += deltaTime;
            DrivePose(deltaTime);
            DriveShapes(_pathTime);
            _pathDeformation.Execute(_pathDeformers, _vertexDeformers, deltaTime, _pathTime);
            _resource.MarkUpdated(ExpandedBounds());
        }

        // Drivers say which clips show this update, and advance their own clocks; none
        // leaves the paths at rest.
        private void DrivePose(float deltaTime)
        {
            PathPoseStage pose = _pathDeformation.Pose;
            if (pose == null)
                return;
            pose.ClearLayers();
            for (int index = 0; index < _poseDrivers.Count; index++)
            {
                IPathPoseDriver driver = _poseDrivers[index];
                if (driver != null && driver.Enabled)
                    driver.Drive(pose, deltaTime);
            }
        }

        // Drivers say which shapes show this update; none leaves the rest shape.
        private void DriveShapes(float time)
        {
            ShapeStage shapes = Shapes;
            if (shapes == null)
                return;
            shapes.ClearLayers();
            for (int index = 0; index < _shapeDrivers.Count; index++)
            {
                IShapeDriver driver = _shapeDrivers[index];
                if (driver != null && driver.Enabled)
                    driver.Drive(shapes, time);
            }
        }

        public void ResetPathDeformation()
        {
            if (_pathDeformation == null)
                throw new InvalidOperationException("The generated geometry is not path-bound.");
            _pathTime = 0f;
            _pathDeformation.Reset();
            _resource.MarkUpdated(ExpandedBounds());
        }

        /// <summary>Live path sample positions, read back synchronously (debugging only).</summary>
        public Vector3[] CaptureLivePathPositions()
        {
            if (_pathDeformation == null)
                throw new InvalidOperationException("The generated geometry is not path-bound.");
            return _pathDeformation.Paths.ReadLivePositionsOnce();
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
                if (component is IPathDeformer path)
                    RegisterPathDeformer(path);
                if (component is IVertexDeformer vertex)
                    RegisterVertexDeformer(vertex);
                if (component is IChannelEffect channel)
                    RegisterChannelEffect(channel);
                if (component is IPathPoseDriver poseDriver)
                    RegisterPoseDriver(poseDriver);
                if (component is IRegionDeformer region)
                    RegisterRegionDeformer(region);
                if (component is IShapeDriver shape)
                    RegisterShapeDriver(shape);
                if (component is ISimulationStageSource stages)
                    RegisterStageSource(stages);
            }
        }

        /// <summary>Advances the region clock and runs the region deformers once.</summary>
        public void StepRegionDeformation(float deltaTime)
        {
            if (_regionDeformation == null)
                throw new InvalidOperationException("The generated geometry is not region-bound.");
            deltaTime = Mathf.Max(0f, deltaTime);
            _regionTime += deltaTime;
            _regionDeformation.Execute(_regionDeformers, deltaTime, _regionTime);
            _resource.MarkUpdated(ExpandedBounds());
        }

        /// <summary>Advances the surface clock and runs the vertex deformers on the rest surface once.</summary>
        public void StepSurfaceDeformation(float deltaTime)
        {
            if (_surfaceDeformation == null)
                throw new InvalidOperationException("The generated geometry does not run the surface stage.");
            deltaTime = Mathf.Max(0f, deltaTime);
            _surfaceTime += deltaTime;
            DriveShapes(_surfaceTime);
            _surfaceDeformation.Execute(_vertexDeformers, deltaTime, _surfaceTime);
            _resource.MarkUpdated(ExpandedBounds());
        }

        /// <summary>Publishes the rest surface and returns the surface clock to zero.</summary>
        public void ResetSurfaceDeformation()
        {
            if (_surfaceDeformation == null)
                throw new InvalidOperationException("The generated geometry does not run the surface stage.");
            _surfaceTime = 0f;
            _surfaceDeformation.Reset();
            _resource.MarkUpdated(ExpandedBounds());
        }

        /// <summary>Returns every region to rest and the region clock to zero.</summary>
        public void ResetRegionDeformation()
        {
            if (_regionDeformation == null)
                throw new InvalidOperationException("The generated geometry is not region-bound.");
            _regionTime = 0f;
            _regionDeformation.Reset();
            _resource.MarkUpdated(ExpandedBounds());
        }

        /// <summary>
        /// The components that add stages to the simulation (Phase 8: the surface wave, contact).
        /// A source registered while the simulation exists attaches at once; otherwise when the
        /// geometry is generated with a simulation.
        /// </summary>
        public IReadOnlyList<ISimulationStageSource> StageSources => _stageSources;

        public void RegisterStageSource(ISimulationStageSource source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (_stageSources.Contains(source)) return;
            // Sorted by attach order, stable: a source that needs another's stages comes after it.
            int index = _stageSources.Count;
            while (index > 0 && _stageSources[index - 1].AttachOrder > source.AttachOrder)
                index--;
            _stageSources.Insert(index, source);
            if (_simulation != null)
                ReattachFrom(index);
        }

        public void UnregisterStageSource(ISimulationStageSource source)
        {
            int index = source == null ? -1 : _stageSources.IndexOf(source);
            if (index < 0) return;
            _stageSources.RemoveAt(index);
            DetachStages(source);
            if (_simulation != null && index < _stageSources.Count)
                ReattachFrom(index);
        }

        /// <summary>
        /// Detaches the sources from <paramref name="index"/> on, then attaches them again in order:
        /// a later source may depend on the one that changed (contact on the wave).
        /// </summary>
        private void ReattachFrom(int index)
        {
            for (int i = _stageSources.Count - 1; i >= index; i--)
                DetachStages(_stageSources[i]);
            for (int i = index; i < _stageSources.Count; i++)
                AttachStages(_stageSources[i]);
        }

        private void AttachStages(ISimulationStageSource source)
        {
            if (source is UnityEngine.Object unityObject && unityObject == null) return;
            source.AttachStages(_resource, _simulation);
        }

        private static void DetachStages(ISimulationStageSource source)
        {
            if (source is UnityEngine.Object unityObject && unityObject == null) return;
            source.DetachStages();
        }

        public void RegisterRegionDeformer(IRegionDeformer deformer)
        {
            if (deformer == null) throw new ArgumentNullException(nameof(deformer));
            if (!_regionDeformers.Contains(deformer))
                _regionDeformers.Add(deformer);
        }

        public void UnregisterRegionDeformer(IRegionDeformer deformer)
        {
            if (deformer != null)
                _regionDeformers.Remove(deformer);
        }

        /// <summary>
        /// The shape pass of the generated geometry, or null when it has no shapes or runs neither
        /// the path pipeline nor the surface stage.
        /// </summary>
        public ShapeStage Shapes => _pathDeformation?.Shapes ?? _surfaceDeformation?.Shapes;

        public void RegisterShapeDriver(IShapeDriver driver)
        {
            if (driver == null) throw new ArgumentNullException(nameof(driver));
            if (!_shapeDrivers.Contains(driver))
                _shapeDrivers.Add(driver);
        }

        public void UnregisterShapeDriver(IShapeDriver driver)
        {
            if (driver != null)
                _shapeDrivers.Remove(driver);
        }

        /// <summary>The clips the generated geometry can play, or null when it has none.</summary>
        public PathClipSetData Clips => _pathDeformation?.Pose?.Clips;

        public void RegisterPoseDriver(IPathPoseDriver driver)
        {
            if (driver == null) throw new ArgumentNullException(nameof(driver));
            if (!_poseDrivers.Contains(driver))
                _poseDrivers.Add(driver);
        }

        public void UnregisterPoseDriver(IPathPoseDriver driver)
        {
            if (driver != null)
                _poseDrivers.Remove(driver);
        }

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

        public void RegisterPathDeformer(IPathDeformer deformer)
        {
            if (deformer == null) throw new ArgumentNullException(nameof(deformer));
            if (!_pathDeformers.Contains(deformer))
                _pathDeformers.Add(deformer);
        }

        public void UnregisterPathDeformer(IPathDeformer deformer)
        {
            if (deformer != null)
                _pathDeformers.Remove(deformer);
        }

        public void RegisterVertexDeformer(IVertexDeformer deformer)
        {
            if (deformer == null) throw new ArgumentNullException(nameof(deformer));
            if (!_vertexDeformers.Contains(deformer))
                _vertexDeformers.Add(deformer);
        }

        public void UnregisterVertexDeformer(IVertexDeformer deformer)
        {
            if (deformer != null)
                _vertexDeformers.Remove(deformer);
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
