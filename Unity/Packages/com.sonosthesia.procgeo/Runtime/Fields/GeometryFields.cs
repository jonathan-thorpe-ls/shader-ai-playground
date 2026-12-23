using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    public enum GeometryFieldContribution
    {
        Force,
        Acceleration,
        VisualOffset,
        DynamicAttribute
    }

    public interface IGeometryField
    {
        string Name { get; }
        GeometryFieldContribution Contribution { get; }
        IReadOnlyList<AttributeDependency> RequiredAttributes { get; }
        void Validate(GeometryResource resource);
        void Record(
            CommandBuffer command,
            GeometryResource resource,
            GraphicsBuffer contribution,
            FieldParameters parameters);
    }

    [Serializable]
    public struct FieldParameters
    {
        public float phase;
        public float pulseAmplitude;
        public float pulseWidth;
        public float directionalStrength;
        public Vector3 direction;
        public float pulseWeight;
        public float directionalWeight;
        public float simulationTime;
    }

    [Serializable]
    public struct GeometryFieldSettings
    {
        public bool fieldsEnabled;
        public bool pulseEnabled;
        public bool directionalEnabled;
        public int graphSourceVertex;
        public float pulseAmplitude;
        public float pulseWidth;
        public float pulseFrequency;
        public float directionalStrength;
        public Vector3 directionalDirection;
        public float pulseWeight;
        public float directionalWeight;

        public static GeometryFieldSettings Default => new()
        {
            fieldsEnabled = false,
            pulseEnabled = true,
            directionalEnabled = false,
            graphSourceVertex = 0,
            pulseAmplitude = 24f,
            pulseWidth = 0.16f,
            pulseFrequency = 0.65f,
            directionalStrength = 0f,
            directionalDirection = Vector3.up,
            pulseWeight = 1f,
            directionalWeight = 1f
        };
    }

    public sealed class FieldAccumulator : IDisposable
    {
        private readonly GeometryResource _resource;
        private readonly ComputeShader _shader;
        private readonly GeometryCommandScheduler _scheduler;
        private readonly List<IGeometryField> _fields = new();
        private readonly int _clearKernel;
        private readonly int _addKernel;
        private readonly string[] _sampleNames;
        private GraphicsBuffer _contribution;
        private bool _disposed;

        public FieldAccumulator(
            GeometryResource resource,
            IEnumerable<IGeometryField> fields,
            ComputeShader shader = null)
        {
            _resource = resource ?? throw new ArgumentNullException(nameof(resource));
            if (fields == null) throw new ArgumentNullException(nameof(fields));
            _fields.AddRange(fields);
            _shader = GeometryCompute.Load(shader, "ProcGeo/FieldOps");
            _clearKernel = _shader.FindKernel("ClearForces");
            _addKernel = _shader.FindKernel("AddContribution");
            _contribution = new GraphicsBuffer(
                GraphicsBuffer.Target.Structured,
                resource.Layout.VertexCount,
                3 * sizeof(float));
            GpuBufferRegistry.Register(
                _contribution, $"{resource.Layout.Name}.FieldContribution", this);
            foreach (IGeometryField field in _fields)
                field.Validate(resource);
            _sampleNames = new string[_fields.Count];
            for (int i = 0; i < _fields.Count; i++)
                _sampleNames[i] = $"ProcGeo.Fields.{_fields[i].Name}";
            _scheduler = new GeometryCommandScheduler($"{resource.Layout.Name} Fields");
        }

        /// <summary>
        /// Compute dispatches recorded since construction: per <see cref="Record"/>, one clear of
        /// the external forces, then per field a clear, the field and an add. Each field of this
        /// package records one dispatch; a field that records more is counted as one
        /// (Phase 7 M4, a structural budget).
        /// </summary>
        public long DispatchCount { get; private set; }

        /// <summary>Dispatches one <see cref="Record"/> makes: <c>1 + 3 × fields</c>.</summary>
        public int DispatchesPerRecord => 1 + 3 * _fields.Count;

        /// <summary>
        /// Records and executes every field into the external forces. Called every frame by the
        /// host: allocates nothing (Phase 7 M4), so the profiler sample names are made once.
        /// </summary>
        public void Record(FieldParameters parameters)
        {
            ThrowIfDisposed();
            int groups = GeometryCompute.Groups(_resource.Layout.VertexCount);
            CommandBuffer command = _scheduler.BeginRecording();
            command.SetComputeIntParam(
                _shader, GeometryFieldsIds.VertexCount, _resource.Layout.VertexCount);
            command.SetComputeBufferParam(
                _shader, _clearKernel, GeometryFieldsIds.ForceBuffer,
                _resource.Live.Simulation.ExternalForces);
            command.DispatchCompute(_shader, _clearKernel, groups, 1, 1);
            for (int i = 0; i < _fields.Count; i++)
            {
                command.BeginSample(_sampleNames[i]);
                command.SetComputeBufferParam(
                    _shader, _clearKernel, GeometryFieldsIds.ForceBuffer, _contribution);
                command.DispatchCompute(_shader, _clearKernel, groups, 1, 1);
                _fields[i].Record(command, _resource, _contribution, parameters);
                command.SetComputeBufferParam(
                    _shader, _addKernel, GeometryFieldsIds.Contribution, _contribution);
                command.SetComputeBufferParam(
                    _shader, _addKernel, GeometryFieldsIds.Combined,
                    _resource.Live.Simulation.ExternalForces);
                command.DispatchCompute(_shader, _addKernel, groups, 1, 1);
                command.EndSample(_sampleNames[i]);
            }
            DispatchCount += DispatchesPerRecord;
            _scheduler.ExecuteOnce();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _scheduler.Dispose();
            GpuBufferRegistry.Release(ref _contribution);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(FieldAccumulator));
        }
    }

    public sealed class GraphPulseField : IGeometryField
    {
        private readonly ComputeShader _shader;
        private readonly int _kernel;

        public GraphPulseField(ComputeShader shader = null)
        {
            _shader = GeometryCompute.Load(shader, "ProcGeo/FieldOps");
            _kernel = _shader.FindKernel("GraphPulse");
        }

        public string Name => "GraphPulse";
        public GeometryFieldContribution Contribution =>
            GeometryFieldContribution.Force;
        public IReadOnlyList<AttributeDependency> RequiredAttributes { get; } =
            new[]
            {
                new AttributeDependency(
                    AttributeIds.GraphDistance01,
                    AttributeDomain.Vertex,
                    AttributeFormat.Float),
                new AttributeDependency(
                    AttributeIds.RestNormal,
                    AttributeDomain.Vertex,
                    AttributeFormat.Float3)
            };

        public void Validate(GeometryResource resource)
        {
            foreach (AttributeDependency dependency in RequiredAttributes)
            {
                AttributeDescriptor descriptor =
                    resource.Attributes.Require(dependency.Id).Descriptor;
                if (descriptor.Domain != dependency.Domain ||
                    descriptor.Format != dependency.Format)
                    throw new InvalidOperationException(
                        $"Field '{Name}' requires '{dependency.Id}' as " +
                        $"{dependency.Domain}/{dependency.Format}.");
            }
        }

        public void Record(
            CommandBuffer command,
            GeometryResource resource,
            GraphicsBuffer contribution,
            FieldParameters parameters)
        {
            command.SetComputeIntParam(
                _shader, GeometryFieldsIds.VertexCount, resource.Layout.VertexCount);
            command.SetComputeFloatParam(_shader, GeometryFieldsIds.PulsePhase, parameters.phase);
            command.SetComputeFloatParam(
                _shader, GeometryFieldsIds.PulseAmplitude, parameters.pulseAmplitude);
            command.SetComputeFloatParam(
                _shader, GeometryFieldsIds.PulseWidth, Mathf.Max(parameters.pulseWidth, 0.001f));
            command.SetComputeFloatParam(
                _shader, GeometryFieldsIds.FieldWeight, parameters.pulseWeight);
            command.SetComputeBufferParam(
                _shader, _kernel, GeometryFieldsIds.GraphDistance01,
                resource.Attributes.Require(AttributeIds.GraphDistance01).Buffer);
            command.SetComputeBufferParam(
                _shader, _kernel, GeometryFieldsIds.RestNormals,
                resource.Attributes.Require(AttributeIds.RestNormal).Buffer);
            command.SetComputeBufferParam(
                _shader, _kernel, GeometryFieldsIds.ForceBuffer, contribution);
            command.DispatchCompute(
                _shader, _kernel,
                GeometryCompute.Groups(resource.Layout.VertexCount), 1, 1);
        }
    }

    public sealed class DirectionalField : IGeometryField
    {
        private readonly ComputeShader _shader;
        private readonly int _kernel;

        public DirectionalField(ComputeShader shader = null)
        {
            _shader = GeometryCompute.Load(shader, "ProcGeo/FieldOps");
            _kernel = _shader.FindKernel("DirectionalForce");
        }

        public string Name => "Directional";
        public GeometryFieldContribution Contribution =>
            GeometryFieldContribution.Force;
        public IReadOnlyList<AttributeDependency> RequiredAttributes { get; } =
            Array.Empty<AttributeDependency>();

        public void Validate(GeometryResource resource)
        {
        }

        public void Record(
            CommandBuffer command,
            GeometryResource resource,
            GraphicsBuffer contribution,
            FieldParameters parameters)
        {
            Vector3 direction = parameters.direction.sqrMagnitude > 1e-8f
                ? parameters.direction.normalized
                : Vector3.up;
            command.SetComputeIntParam(
                _shader, GeometryFieldsIds.VertexCount, resource.Layout.VertexCount);
            command.SetComputeFloatParam(
                _shader, GeometryFieldsIds.DirectionalStrength, parameters.directionalStrength);
            command.SetComputeFloatParam(
                _shader, GeometryFieldsIds.FieldWeight, parameters.directionalWeight);
            command.SetComputeVectorParam(_shader, GeometryFieldsIds.FieldDirection, direction);
            command.SetComputeBufferParam(
                _shader, _kernel, GeometryFieldsIds.ForceBuffer, contribution);
            command.DispatchCompute(
                _shader, _kernel,
                GeometryCompute.Groups(resource.Layout.VertexCount), 1, 1);
        }
    }

    [NoAutoStaticsCleanup]
    internal static class GeometryFieldsIds
    {
        public static readonly int Combined = Shader.PropertyToID("_Combined");
        public static readonly int Contribution = Shader.PropertyToID("_Contribution");
        public static readonly int DirectionalStrength = Shader.PropertyToID("_DirectionalStrength");
        public static readonly int FieldDirection = Shader.PropertyToID("_FieldDirection");
        public static readonly int FieldWeight = Shader.PropertyToID("_FieldWeight");
        public static readonly int ForceBuffer = Shader.PropertyToID("_ForceBuffer");
        public static readonly int GraphDistance01 = Shader.PropertyToID("_GraphDistance01");
        public static readonly int PulseAmplitude = Shader.PropertyToID("_PulseAmplitude");
        public static readonly int PulsePhase = Shader.PropertyToID("_PulsePhase");
        public static readonly int PulseWidth = Shader.PropertyToID("_PulseWidth");
        public static readonly int RestNormals = Shader.PropertyToID("_RestNormals");
        public static readonly int VertexCount = Shader.PropertyToID("_VertexCount");
    }
}
