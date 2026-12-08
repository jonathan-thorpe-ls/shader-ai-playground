using System.Collections.Generic;
using Sonosthesia.ModelImporter;
using Sonosthesia.ProcGeo;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.ReactiveGeometry.TestScenes
{
    /// <summary>
    /// Demo controls for an imported model: colour the mesh by any of its per-point
    /// scalar attributes and, when the model is simulated and not path-bound, poke
    /// the simulation at regular intervals.
    /// </summary>
    [RequireComponent(typeof(ProceduralMeshRenderer), typeof(UIDocument))]
    public sealed class ImportedModelDemoController : MonoBehaviour
    {
        [SerializeField, Min(0f), Tooltip("Seconds between automatic impulses; 0 turns them off.")]
        private float impulseInterval = 1.2f;
        [SerializeField, Min(0f)] private float impulseMagnitude = 1.5f;

        private ProceduralMeshRenderer _host;
        private ReactiveModelAsset _model;
        private Label _status;
        private float _nextImpulse;
        private int _impulseCount;
        private string _shown = "Lit";

        public IReadOnlyList<string> AttributeChoices => _choices;
        private readonly List<string> _choices = new();

        private void Start()
        {
            _host = GetComponent<ProceduralMeshRenderer>();
            _model = (_host.GeneratorSettings as ImportedModelGeneratorSettings)?.model;
            BuildUi(GetComponent<UIDocument>().rootVisualElement);
            _nextImpulse = impulseInterval;
        }

        private void Update()
        {
            if (impulseInterval <= 0f || _host.Simulation == null || _model == null)
                return;
            _nextImpulse -= Time.deltaTime;
            if (_nextImpulse > 0f)
                return;
            _nextImpulse = impulseInterval;
            Impulse();
        }

        /// <summary>Pushes one point along its normal.</summary>
        public void Impulse()
        {
            if (_host.Simulation == null || _model == null)
                return;
            ReactiveModelContent content = _model.Content;
            // A fixed stride visits points all over the surface without a random source.
            int point = (int)((_impulseCount++ * 2654435761u) % (uint)content.PointCount);
            _host.ApplyImpulse(point, content.normals[point], impulseMagnitude);
            UpdateStatus();
        }

        /// <summary>Colours the mesh by a per-point scalar, or restores the lit material.</summary>
        public void Show(string attribute)
        {
            if (!_host.IsGenerated)
                return;
            _shown = attribute;
            if (attribute == "Lit")
                _host.ShowLitMaterial();
            else if (attribute == AttributeIds.Mass.Value && _model != null && _model.Content.masses.Length > 0)
            {
                // Mass is a standard stream without a declared range: use its extent.
                float minimum = float.MaxValue;
                float maximum = float.MinValue;
                foreach (float mass in _model.Content.masses)
                {
                    minimum = Mathf.Min(minimum, mass);
                    maximum = Mathf.Max(maximum, mass);
                }
                _host.SetDebugAttribute(AttributeIds.Mass, minimum, maximum);
            }
            else
                _host.SetDebugAttribute(new AttributeId(attribute));
            UpdateStatus();
        }

        private void BuildUi(VisualElement root)
        {
            VisualElement panel = new();
            panel.style.position = Position.Absolute;
            panel.style.left = 16;
            panel.style.top = 16;
            panel.style.width = 300;
            panel.style.paddingLeft = panel.style.paddingRight = 12;
            panel.style.paddingTop = panel.style.paddingBottom = 10;
            panel.style.backgroundColor = new Color(0.06f, 0.07f, 0.09f, 0.85f);
            panel.style.borderTopLeftRadius = panel.style.borderTopRightRadius =
                panel.style.borderBottomLeftRadius = panel.style.borderBottomRightRadius = 6;
            root.Add(panel);

            Label title = new(_model != null ? $"Imported model: {_model.Content.modelName}" : "No imported model");
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = Color.white;
            title.style.marginBottom = 6;
            panel.Add(title);

            _status = new Label();
            _status.style.color = new Color(0.8f, 0.85f, 0.9f);
            _status.style.whiteSpace = WhiteSpace.Normal;
            _status.style.marginBottom = 8;
            panel.Add(_status);

            _choices.Clear();
            _choices.Add("Lit");
            if (_host.IsGenerated)
            {
                foreach (KeyValuePair<AttributeId, AttributeSet.Entry> entry in _host.Resource.Attributes.Entries)
                {
                    AttributeDescriptor descriptor = entry.Value.Descriptor;
                    if (descriptor.Domain != AttributeDomain.Vertex || descriptor.Format != AttributeFormat.Float)
                        continue;
                    // Imported attributes carry metadata; of the standard ones, show
                    // those the model supplied.
                    bool imported = descriptor.Metadata != null;
                    bool supplied = _model != null &&
                        (descriptor.Id.Equals(AttributeIds.Mass) && _model.Content.masses.Length > 0 ||
                         descriptor.Id.Equals(AttributeIds.DeformationWeight) &&
                         _model.Content.deformationWeights.Length > 0);
                    if (imported || supplied)
                        _choices.Add(descriptor.Id.Value);
                }
            }
            foreach (string choice in _choices)
            {
                string captured = choice;
                Button button = new(() => Show(captured)) { text = choice };
                button.style.marginTop = 2;
                panel.Add(button);
            }
            if (_host.Simulation != null)
            {
                Button impulse = new(Impulse) { text = "Impulse" };
                impulse.style.marginTop = 10;
                panel.Add(impulse);
            }
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            if (_status == null)
                return;
            if (!_host.IsGenerated)
            {
                _status.text = $"Not generated: {_host.GenerationError}";
                return;
            }
            string motion = _host.PathDeformation != null
                ? $"Paths: {_host.PathCount} with {_host.PathData.SampleCount} samples"
                : $"Impulses: {_impulseCount}";
            _status.text =
                $"{_host.VertexCount} points, {_host.TriangleCount} triangles\n" +
                $"Showing: {_shown}\n{motion}";
        }
    }
}
