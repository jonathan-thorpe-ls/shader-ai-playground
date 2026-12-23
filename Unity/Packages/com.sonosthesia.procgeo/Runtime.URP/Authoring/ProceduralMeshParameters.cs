using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// The host's own controllable parameters: the fields' pulse amplitude and directional
    /// strength, the simulation's stiffness and damping, and an impulse event that fires an
    /// <see cref="ImpulseWaveSource"/>. Set values go to the host at run time; on disable (and on
    /// <see cref="ClearOverrides"/>) the host gets back the values it had when this component was
    /// enabled. Until Phase 7 this was <c>ProceduralMeshControlSlots</c>, a Control Signals slot
    /// target; a control graph now reaches it through <c>GeometryControlSlots</c> (package
    /// <c>com.sonosthesia.procgeo.signals</c>).
    /// </summary>
    [DisallowMultipleComponent, NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Procedural Mesh Parameters")]
    public sealed class ProceduralMeshParameters : MonoBehaviour, IGeometryParameterTarget
    {
        public const string PulseAmplitude = "procgeo.field.pulseAmplitude";
        public const string DirectionalStrength = "procgeo.field.directionalStrength";
        public const string Stiffness = "procgeo.simulation.stiffness";
        public const string Damping = "procgeo.simulation.damping";
        public const string ImpulseTrigger = "procgeo.impulse.trigger";

        private const int PulseAmplitudeIndex = 0;
        private const int DirectionalStrengthIndex = 1;
        private const int StiffnessIndex = 2;
        private const int DampingIndex = 3;
        private const int ImpulseTriggerIndex = 4;

        private static readonly GeometryParameter[] ParameterList =
        {
            new(PulseAmplitude, GeometryParameterKind.Float),
            new(DirectionalStrength, GeometryParameterKind.Float),
            new(Stiffness, GeometryParameterKind.Float),
            new(Damping, GeometryParameterKind.Float),
            new(ImpulseTrigger, GeometryParameterKind.Event),
        };

        [SerializeField] private ProceduralMeshRenderer target;
        [SerializeField] private ImpulseWaveSource impulseSource;
        [SerializeField] private bool resetOnDisable = true;

        private SimulationParameters _authoringSimulation;
        private GeometryFieldSettings _authoringFields;
        private bool _hasAuthoringState;

        public IReadOnlyList<GeometryParameter> Parameters => ParameterList;

        public ProceduralMeshRenderer Target => target;
        public ImpulseWaveSource ImpulseSource => impulseSource;

        public void Configure(ProceduralMeshRenderer meshRenderer, ImpulseWaveSource impulse)
        {
            target = meshRenderer;
            impulseSource = impulse;
            _authoringSimulation = target != null ? target.Parameters : SimulationParameters.Nominal;
            _authoringFields = target != null ? target.FieldSettings : GeometryFieldSettings.Default;
            _hasAuthoringState = target != null;
        }

        public void SetFloat(int index, float value)
        {
            if ((uint)index >= ImpulseTriggerIndex)
                throw GeometryParameterTargetExtensions.NoSuchParameter(this, index, GeometryParameterKind.Float);
            if (target == null || float.IsNaN(value) || float.IsInfinity(value))
                return;

            switch (index)
            {
                case PulseAmplitudeIndex:
                    target.SetRuntimeFieldControls(value, target.FieldSettings.directionalStrength);
                    break;
                case DirectionalStrengthIndex:
                    target.SetRuntimeFieldControls(target.FieldSettings.pulseAmplitude, value);
                    break;
                case StiffnessIndex:
                    target.SetRuntimeSimulationControls(value, target.Parameters.damping);
                    break;
                case DampingIndex:
                    target.SetRuntimeSimulationControls(target.Parameters.stiffness, value);
                    break;
            }
        }

        /// <summary>This component has no vector parameter: always throws.</summary>
        public void SetVector3(int index, Vector3 value) =>
            throw GeometryParameterTargetExtensions.NoSuchParameter(this, index, GeometryParameterKind.Vector3);

        /// <summary>Each event with a positive payload triggers one impulse.</summary>
        public void RaiseEvent(int index, float timeOffset, float payload)
        {
            if (index != ImpulseTriggerIndex)
                throw GeometryParameterTargetExtensions.NoSuchParameter(this, index, GeometryParameterKind.Event);
            if (payload > 0f && impulseSource != null)
                impulseSource.TriggerImpulse();
        }

        /// <summary>Gives the host back the values it had when this component was enabled.</summary>
        public void ClearOverrides() => ResetToAuthoringValues();

        public void ResetToAuthoringValues()
        {
            if (!_hasAuthoringState || target == null)
                return;
            target.SetSimulationParameters(_authoringSimulation);
            target.SetFieldSettings(_authoringFields);
        }

        private void OnEnable()
        {
            if (target == null)
                return;
            _authoringSimulation = target.Parameters;
            _authoringFields = target.FieldSettings;
            _hasAuthoringState = true;
        }

        private void OnDisable()
        {
            if (resetOnDisable)
                ResetToAuthoringValues();
        }
    }
}
