using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// The single procedural geometry host. What it generates comes from serialized
    /// <see cref="GeometryGeneratorSettings"/> (icosphere, parametric surface or tube,
    /// branch tree). Stages are allocated from what the generated geometry needs:
    /// path-bound geometry (tubes, branch trees) gets the path deformation pipeline;
    /// other geometry gets the neighbour simulation and fields when simulation is enabled.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class ProceduralMeshRenderer : MonoBehaviour, IPathDeformerHost
    {
        [SerializeReference] private GeometryGeneratorSettings generator = new IcosphereGeneratorSettings();
        [SerializeField] private bool autoGenerate;
        [SerializeField] private Color color = new(0.2f, 0.6f, 1f, 1f);
        [SerializeField, Tooltip("Run the neighbour simulation on geometry that is not path-bound.")]
        private bool simulationEnabled = true;
        [SerializeField] private SimulationParameters simulationParameters = SimulationParameters.Nominal;
        [SerializeField] private GeometryFieldSettings fieldSettings = GeometryFieldSettings.Default;
        [SerializeField, FormerlySerializedAs("deformationEnabled"),
         Tooltip("Run path and vertex deformers on path-bound geometry (tubes, branch trees).")]
        private bool pathDeformationEnabled = true;
        [SerializeField, FormerlySerializedAs("drawRestGraph"),
         Tooltip("Draw the rest paths as gizmos when selected.")]
        private bool drawRestPaths;

        private GeometryResource _resource;
        private IGeometryGenerator _generator;
        private GeometryGeneratorSettings _generatedSettings;
        private GeometryCommandScheduler _scheduler;
        private NeighbourSimulation _simulation;
        private FieldAccumulator _fields;
        private GraphDistanceOperator _graphDistance;
        private SimulationScheduler _simulationScheduler;
        private PathDeformationPipeline _pathDeformation;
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
        private float _simulationTime;
        private float _pathTime;
        private string _generationError;

        public int VertexCount => _resource?.Layout.VertexCount ?? 0;
        public int TriangleCount => _resource?.Layout.PrimitiveCount ?? 0;
        /// <summary>The serialized generator settings. Change them through <see cref="SetGeneratorSettings"/>.</summary>
        public GeometryGeneratorSettings GeneratorSettings => generator ??= new IcosphereGeneratorSettings();
        /// <summary>The generator of the current geometry, or <c>null</c> before generation.</summary>
        public IGeometryGenerator Generator => _generator;
        public int Frequency => (generator as IcosphereGeneratorSettings)?.frequency ?? 0;
        public float Radius => (generator as IcosphereGeneratorSettings)?.radius ?? 0f;
        public BranchGraphPlan BranchPlan => (_generator as BranchGeometryGenerator)?.GraphPlan;
        public int BranchCount => BranchPlan?.BranchCount ?? 0;
        /// <summary>Rest path set of path-bound geometry, or <c>null</c>.</summary>
        public PathSetData PathData => _pathDeformation?.Paths.Data;
        public int PathSampleCount => PathData?.SampleCount ?? 0;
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

        /// <summary>Replaces the generator settings and regenerates when enabled.</summary>
        public void SetGeneratorSettings(GeometryGeneratorSettings value)
        {
            generator = value ?? throw new ArgumentNullException(nameof(value));
            generator.Validate();
            if (isActiveAndEnabled)
                Generate();
        }

        public void SetIcosphereSettings(int newFrequency, float newRadius) =>
            SetGeneratorSettings(new IcosphereGeneratorSettings(newFrequency, newRadius));

        public void SetParametricSettings(
            ParametricGeometryType type,
            ParametricGeometrySettings parametric) =>
            SetGeneratorSettings(new ParametricGeneratorSettings(type, parametric));

        public void SetBranchSettings(
            BranchGenerationSettings branch,
            bool preserveLength = true) =>
            SetGeneratorSettings(new BranchTreeGeneratorSettings(branch, preserveLength));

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
            GeneratorSettings.Validate();
            bool geometryChanged = _resource != null &&
                !GeneratorSettings.SameAs(_generatedSettings);
            ValidateSimulationParameters();
            if (isActiveAndEnabled)
                _pendingRegeneration = autoGenerate && geometryChanged;
            if (_material != null && _material.HasProperty("_BaseColor"))
                _material.SetColor("_BaseColor", color);
        }

        private void Update()
        {
            if (_pendingRegeneration)
            {
                _pendingRegeneration = false;
                Generate();
                return;
            }

            if (!Application.isPlaying)
                return;

            if (_pathDeformation != null)
            {
                if (pathDeformationEnabled)
                    StepPathDeformation(Time.deltaTime);
                return;
            }

            if (!simulationEnabled || _simulation == null)
                return;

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

            int steps = _simulationScheduler.Accumulate(Time.deltaTime, _validatedParameters);
            if (steps == 0) return;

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
            try
            {
                GeometryGeneratorSettings generatorSettings = GeneratorSettings;
                generatorSettings.Validate();
                _generator = generatorSettings.CreateGenerator();
                _resource = new GeometryResource(_generator.Plan());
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
                PathSkinningData pathBinding = generatorSettings.CreatePathBinding(_generator);
                if (pathBinding != null)
                {
                    _pathDeformation = new PathDeformationPipeline(
                        _resource, pathBinding, generatorSettings.PathDeformationSettings);
                    _resource.MarkUpdated(ExpandedBounds());
                }
                else if (simulationEnabled)
                {
                    _simulation = new NeighbourSimulation(_resource);
                    _simulationScheduler = new SimulationScheduler();
                    RebuildFields();
                    _resource.MarkUpdated(ExpandedBounds());
                }

                _filter.sharedMesh = _resource.Mesh;
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                _material = new Material(shader)
                {
                    name = $"{name} Procedural Lit",
                    hideFlags = HideFlags.DontSave
                };
                if (_material.HasProperty("_BaseColor"))
                    _material.SetColor("_BaseColor", color);
                _renderer.sharedMaterial = _material;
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

        public void ShowLitMaterial()
        {
            if (_renderer != null && _material != null)
                _renderer.sharedMaterial = _material;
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
            _simulation?.Dispose();
            _simulation = null;
            _simulationScheduler = null;
            _pathDeformation?.Dispose();
            _pathDeformation = null;
            _pathTime = 0f;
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

        private Bounds ExpandedBounds()
        {
            Bounds bounds = _restBounds;
            if (_pathDeformation != null)
                bounds.Expand(_pathDeformation.Settings.maximumDisplacement * 2f);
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
            _pathDeformation.Execute(_pathDeformers, _vertexDeformers, deltaTime, _pathTime);
            _resource.MarkUpdated(ExpandedBounds());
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
            foreach (SpatialDeformerComponent component in
                     GetComponentsInChildren<SpatialDeformerComponent>())
            {
                if (!ReferenceEquals(component.Target, this))
                    continue;
                if (component is IPathDeformer path)
                    RegisterPathDeformer(path);
                if (component is IVertexDeformer vertex)
                    RegisterVertexDeformer(vertex);
            }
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
