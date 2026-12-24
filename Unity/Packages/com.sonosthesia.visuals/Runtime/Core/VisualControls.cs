using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.VFX;

namespace Sonosthesia.Visuals
{
    /// <summary>The type of a control: those a signal target can write.</summary>
    public enum VisualControlType
    {
        Float = 0,
        Color = 1,
        Vector3 = 2
    }

    /// <summary>What is written for a value (Design §3).</summary>
    public enum VisualControlMode
    {
        /// <summary>The value itself.</summary>
        Absolute = 0,
        /// <summary>The value times the rest value: 1 is the effect as shipped.</summary>
        TimesRest = 1,
        /// <summary>The running total of value × time: the property is a phase, the value and the rest are its speed.</summary>
        Rate = 2
    }

    /// <summary>A named value of an effect: a property exposed by a <c>.vfx</c> graph, or one of a material.</summary>
    [Serializable]
    public sealed class VisualControl
    {
        [Tooltip("The control's name. Its slot is visual.<name>.")]
        public string name = "control";

        [Tooltip("The property the graph exposes, or the material's, such as _Phase.")]
        public string property = "";

        [Tooltip("Float, Color or Vector3.")]
        public VisualControlType type;

        [Tooltip("Absolute writes the value. Times Rest writes value × rest: 1 is the effect as shipped. " +
                 "Rate adds up value × time, for anything that moves: the property is a phase, and Rest its shipped speed.")]
        public VisualControlMode mode;

        [Tooltip("The value of the effect as shipped (x for a float; for Rate, the speed). The control returns to it when nothing drives it.")]
        public Vector4 rest;

        [Tooltip("For a material property that is an array of floats: which element. −1 for a property of its own.")]
        public int element = -1;

        public VisualControl()
        {
        }

        public VisualControl(string name, string property, VisualControlMode mode, float rest, int element = -1)
        {
            this.name = name;
            this.property = property;
            this.mode = mode;
            this.rest = new Vector4(rest, 0f, 0f, 0f);
            this.element = element;
        }

        public VisualControl(string name, string property, Color rest, VisualControlMode mode = VisualControlMode.Absolute)
        {
            this.name = name;
            this.property = property;
            this.mode = mode;
            type = VisualControlType.Color;
            this.rest = rest;
        }

        public VisualControl(string name, string property, Vector3 rest, VisualControlMode mode = VisualControlMode.Absolute)
        {
            this.name = name;
            this.property = property;
            this.mode = mode;
            type = VisualControlType.Vector3;
            this.rest = rest;
        }
    }

    /// <summary>
    /// The controls of one effect (Design §3): properties of a <see cref="VisualEffect"/>, or of a
    /// renderer's material through a property block, so that the asset is untouched. Names resolve at
    /// setup; a write allocates nothing. What an effect lacks is in <see cref="Problems"/>, and leaves
    /// the other controls working. A control nobody has written is left as the effect has it.
    /// </summary>
    [DisallowMultipleComponent]
    [ExecuteAlways]
    [DefaultExecutionOrder(ExecutionOrder)]
    [AddComponentMenu("Sonosthesia/Visuals/Visual Controls")]
    public sealed class VisualControls : MonoBehaviour
    {
        /// <summary>After the channel hubs (900) and the signal targets (1000).</summary>
        public const int ExecutionOrder = 1100;

        [SerializeField, Tooltip("The effect. Leave empty for a material.")]
        private VisualEffect effect;

        [SerializeField, Tooltip("The renderer whose material has the properties. Leave empty for an effect.")]
        private Renderer targetRenderer;

        [SerializeField, Min(0f), Tooltip("Seconds a control takes to go back to rest when nothing drives it any more.")]
        private float returnTime = 0.5f;

        [SerializeField, Tooltip("One entry per control.")]
        private VisualControl[] controls = Array.Empty<VisualControl>();

        private struct State
        {
            public int Property;
            public bool Supported;
            public bool Driven;
            /// <summary>Written at least once, or stepped as a Rate: only then does the control touch the effect.</summary>
            public bool Active;
            public Vector4 Value;
            public Vector4 From;
            public float Returning;
            public Vector4 Phase;
            public int Array;
        }

        [NonSerialized] private State[] _states;
        [NonSerialized] private float[][] _arrays;
        [NonSerialized] private int[] _arrayIds;
        [NonSerialized] private MaterialPropertyBlock _block;
        private readonly List<string> _problems = new();

        public VisualEffect Effect => effect;
        public Renderer Renderer => targetRenderer;
        public IReadOnlyList<VisualControl> Controls => controls;
        public float ReturnTime { get => returnTime; set => returnTime = Mathf.Max(0f, value); }

        /// <summary>What the effect or the material lacks, found at setup.</summary>
        public IReadOnlyList<string> Problems
        {
            get
            {
                EnsureBuilt();
                return _problems;
            }
        }

        public void Configure(VisualEffect target, params VisualControl[] values)
        {
            effect = target;
            targetRenderer = null;
            controls = values ?? Array.Empty<VisualControl>();
            Rebuild();
        }

        public void Configure(Renderer target, params VisualControl[] values)
        {
            effect = null;
            targetRenderer = target;
            controls = values ?? Array.Empty<VisualControl>();
            Rebuild();
        }

        /// <summary>The handle of a control, for <see cref="Write(int, float)"/>. Resolve it once.</summary>
        public bool TryFind(string controlName, out int handle)
        {
            for (int i = 0; i < controls.Length; i++)
                if (controls[i] != null && string.Equals(controls[i].name, controlName, StringComparison.Ordinal))
                {
                    handle = i;
                    return true;
                }
            handle = -1;
            return false;
        }

        public void Write(int handle, float value) => Write(handle, VisualControlType.Float, new Vector4(value, 0f, 0f, 0f));

        public void Write(int handle, Color value) => Write(handle, VisualControlType.Color, value);

        public void Write(int handle, Vector3 value) => Write(handle, VisualControlType.Vector3, value);

        /// <summary>Lets every control go back to rest over <see cref="ReturnTime"/>. The next write takes a control up again.</summary>
        public void ReturnToRest()
        {
            EnsureBuilt();
            for (int i = 0; i < _states.Length; i++)
            {
                ref State state = ref _states[i];
                if (!state.Driven) continue;
                state.Driven = false;
                state.From = state.Value;
                state.Returning = 0f;
            }
            if (!Application.isPlaying) Step(returnTime);
        }

        /// <summary>The value last given to a control, or the one it has reached on its way to rest.</summary>
        public Vector4 ValueOf(int handle)
        {
            EnsureBuilt();
            return _states[handle].Value;
        }

        /// <summary>What was last written to the effect for a control: for <see cref="VisualControlMode.Rate"/>, the phase.</summary>
        public Vector4 OutputOf(int handle)
        {
            EnsureBuilt();
            return Output(controls[handle], _states[handle]);
        }

        /// <summary>Advances the phases and the returns to rest. Called each frame in Play Mode; tests call it.</summary>
        public void Step(float deltaTime)
        {
            EnsureBuilt();
            for (int i = 0; i < _states.Length; i++)
            {
                ref State state = ref _states[i];
                if (!state.Supported) continue;
                VisualControl control = controls[i];
                bool moving = control.mode == VisualControlMode.Rate;
                if (state.Active && !state.Driven && state.Returning < 1f)
                {
                    state.Returning = returnTime > 0f ? Mathf.Min(1f, state.Returning + deltaTime / returnTime) : 1f;
                    state.Value = state.Returning < 1f ? Vector4.Lerp(state.From, RestValue(control), state.Returning) : RestValue(control);
                    moving = true;
                }
                if (control.mode == VisualControlMode.Rate)
                {
                    state.Phase += state.Value * deltaTime;
                    state.Active = true;
                }
                if (moving) Apply(control, state);
            }
            ApplyArrays();
        }

        private void Write(int handle, VisualControlType type, Vector4 value)
        {
            EnsureBuilt();
            if ((uint)handle >= (uint)_states.Length || controls[handle].type != type || !IsFinite(value)) return;
            ref State state = ref _states[handle];
            if (!state.Supported) return;
            state.Value = value;
            state.Driven = true;
            state.Active = true;
            if (controls[handle].mode == VisualControlMode.Rate) return;
            Apply(controls[handle], state);
            if (state.Array >= 0 && !Application.isPlaying) ApplyArrays();
        }

        // A value of 1 is the rest of a Times Rest control.
        private static Vector4 RestValue(VisualControl control) =>
            control.mode == VisualControlMode.TimesRest ? Vector4.one : control.rest;

        private static Vector4 Output(VisualControl control, in State state) => control.mode switch
        {
            VisualControlMode.TimesRest => Vector4.Scale(state.Value, control.rest),
            VisualControlMode.Rate => state.Phase,
            _ => state.Value
        };

        private void Apply(VisualControl control, in State state)
        {
            Vector4 output = Output(control, state);
            if (state.Array >= 0)
            {
                _arrays[state.Array][control.element] = output.x;
                return;
            }
            if (effect != null)
            {
                switch (control.type)
                {
                    case VisualControlType.Float: effect.SetFloat(state.Property, output.x); break;
                    case VisualControlType.Color: effect.SetVector4(state.Property, output); break;
                    case VisualControlType.Vector3: effect.SetVector3(state.Property, output); break;
                }
            }
            else if (targetRenderer != null)
            {
                targetRenderer.GetPropertyBlock(_block);
                switch (control.type)
                {
                    case VisualControlType.Float: _block.SetFloat(state.Property, output.x); break;
                    case VisualControlType.Color: _block.SetColor(state.Property, output); break;
                    case VisualControlType.Vector3: _block.SetVector(state.Property, output); break;
                }
                targetRenderer.SetPropertyBlock(_block);
            }
        }

        private void ApplyArrays()
        {
            if (_arrays.Length == 0 || targetRenderer == null) return;
            targetRenderer.GetPropertyBlock(_block);
            for (int i = 0; i < _arrays.Length; i++)
                _block.SetFloatArray(_arrayIds[i], _arrays[i]);
            targetRenderer.SetPropertyBlock(_block);
        }

        private void OnEnable() => Rebuild();

        private void OnValidate() => _states = null;

        private void LateUpdate()
        {
            if (Application.isPlaying) Step(Time.deltaTime);
        }

        private void EnsureBuilt()
        {
            if (_states == null || _block == null) Rebuild();
        }

        // Setup: names hashed, properties looked up, what is missing reported. Allocates.
        private void Rebuild()
        {
            _block ??= new MaterialPropertyBlock();
            controls ??= Array.Empty<VisualControl>();
            _problems.Clear();
            _states = new State[controls.Length];
            var arrayIds = new List<int>();
            var arraySizes = new List<int>();
            Material material = targetRenderer != null ? targetRenderer.sharedMaterial : null;
            if (effect == null && targetRenderer == null)
                _problems.Add("No effect and no renderer.");
            else if (effect != null && targetRenderer != null)
                _problems.Add("An effect and a renderer: the renderer is not driven. Use one component for each.");
            for (int i = 0; i < controls.Length; i++)
            {
                VisualControl control = controls[i] ??= new VisualControl();
                ref State state = ref _states[i];
                state.Property = Shader.PropertyToID(control.property ?? string.Empty);
                state.Value = RestValue(control);
                state.Returning = 1f;
                state.Array = -1;
                string problem = null;
                if (effect != null)
                    problem = EffectProblem(control, state.Property);
                else if (control.element >= 0)
                {
                    // A shader does not say which arrays it has: an array nobody reads is no error.
                    if (control.type != VisualControlType.Float)
                        problem = "an array holds floats only";
                    else
                    {
                        state.Array = arrayIds.IndexOf(state.Property);
                        if (state.Array < 0)
                        {
                            state.Array = arrayIds.Count;
                            arrayIds.Add(state.Property);
                            arraySizes.Add(0);
                        }
                        arraySizes[state.Array] = Mathf.Max(arraySizes[state.Array], control.element + 1);
                    }
                }
                else if (material == null)
                    problem = "the renderer has no material";
                else if (!material.HasProperty(state.Property))
                    problem = $"'{material.name}' has no property '{control.property}'";
                if (problem == null && control.mode == VisualControlMode.TimesRest && control.rest == Vector4.zero)
                    problem = "Times Rest with a rest of 0 is always 0; use Absolute";
                state.Supported = problem == null;
                if (problem != null) _problems.Add($"{control.name}: {problem}.");
            }
            _arrayIds = arrayIds.ToArray();
            _arrays = new float[_arrayIds.Length][];
            for (int a = 0; a < _arrays.Length; a++)
                _arrays[a] = new float[arraySizes[a]];
            for (int i = 0; i < controls.Length; i++)
                if (_states[i].Array >= 0) _arrays[_states[i].Array][controls[i].element] = Output(controls[i], _states[i]).x;
        }

        private string EffectProblem(VisualControl control, int property)
        {
            if (effect.visualEffectAsset == null) return "the effect has no asset";
            if (control.element >= 0) return "an effect has no arrays; use a property for each";
            bool has = control.type switch
            {
                VisualControlType.Float => effect.HasFloat(property),
                VisualControlType.Color => effect.HasVector4(property),
                _ => effect.HasVector3(property)
            };
            return has ? null : $"'{effect.visualEffectAsset.name}' exposes no {control.type} '{control.property}'";
        }

        private static bool IsFinite(Vector4 v) =>
            float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z) && float.IsFinite(v.w);
    }
}
