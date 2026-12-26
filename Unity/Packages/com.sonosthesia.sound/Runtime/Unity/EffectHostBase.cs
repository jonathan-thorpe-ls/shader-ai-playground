// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.3, M5), on the shared host of SynthHostBase and SynthHostCore.

using System;
using System.Collections.Generic;
using Sonosthesia.Sound.Engine;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Audio;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// A chain of four effects as a component: what <see cref="SoundEffects"/>, beside one source,
    /// and <see cref="SoundBus"/>, shared by several, have in common (phase 8 plan §5.3). A slot
    /// holds one of the modules of <see cref="ModuleType"/>, with a switch, a mix, a level and up to
    /// eight cells of the module's own; the chain ends in the engine's limiter.
    /// <para>
    /// Everything can be changed while it sounds: values ramp, and a change of module, of a choice or
    /// of a switch fades over 5 ms. A slot given a new module starts at that module's defaults.
    /// Patches, presets, the capture and the monitor are those of <see cref="SynthHostBase"/>.
    /// Main thread only.
    /// </para>
    /// </summary>
    public abstract class EffectHostBase : SynthHostBase
    {
        [Tooltip("The modules and values the effects start with. SetModule, SetParameter and ApplyPatch write it.")]
        public SynthPatch initialPatch = new SynthPatch { instrument = SynthPatch.EffectsInstrument };

        /// <summary>The ramp of a stream's first value, and the longest it takes over from the last.</summary>
        public const float FirstRampSeconds = 0.01f, MaxStreamRampSeconds = 0.05f;

        [NonSerialized] float[] _targets;
        readonly long[] _sends = new long[EffectChainParameters.Count];

        /// <summary>A parameter (its number in <see cref="EffectChainParameters"/>) was set to a value.</summary>
        public event Action<int, float> ParameterChanged;
        /// <summary>A slot was given another module, and its values that module's defaults.</summary>
        public event Action<int> ModuleChanged;

        static SynthPatch CreateDefault() => new SynthPatch { instrument = SynthPatch.EffectsInstrument };

        public override string PatchInstrument => SynthPatch.EffectsInstrument;
        public override string UserPatchFolderName => "EffectPatches";
        public override SynthPatch CurrentPatch => initialPatch;
        public override SynthPatch CreateDefaultPatch() => CreateDefault();

        // The targets start from the patch, and are what a new instance starts with.
        float[] Targets => _targets ??= Resolve();

        float[] Resolve()
        {
            if (initialPatch == null || !initialPatch.IsEffects) initialPatch = CreateDefault();
            return EffectPatches.Resolve(initialPatch, out _);
        }

        /// <summary>The control part of a new instance, which starts with what is set now.</summary>
        private protected unsafe EffectControlCore BeginChain()
        {
            float[] targets = Targets;
            var control = new EffectControlCore { core = BeginInstance() };
            for (int p = 0; p < targets.Length; p++)
            {
                control.initial[p] = targets[p];
                _sends[p] = -1;
            }
            ContributeTo(control.initial);
            return control;
        }

        public override int SharedParameterCount => EffectChainParameters.Count;
        /// <summary>A cell is what the module in its slot says it is; none has a name in an empty slot.</summary>
        public override bool TryGetSharedParameter(int parameter, out ParamInfo info)
        {
            bool known = (uint)parameter < EffectChainParameters.Count;
            info = known ? Info(parameter) : default;
            return known;
        }
        public override float GetRest(int parameter) => GetParameterTarget(parameter);

        /// <summary>What pulled on the cells of a slot was meant for the module that is gone.</summary>
        void DropCells(int slot) => DropContributions(EffectChainParameters.Cell(slot, 0), EffectChainParameters.PerSlot - EffectChainParameters.Cell1);

        /// <summary>The mix a module starts with here.</summary>
        protected virtual float StartMix(ModuleType module) => ModuleCatalogue.DefaultMix(module);

        // Parameters.

        /// <summary>The module in a slot, 0 to 3.</summary>
        public ModuleType ModuleIn(int slot) => EffectPatches.ModuleIn(Targets, CheckedSlot(slot));

        static int CheckedSlot(int slot) => (uint)slot < EffectChainParameters.Slots ? slot : throw new ArgumentOutOfRangeException(nameof(slot));

        /// <summary>Puts a module in a slot, at the module's defaults and switched on. Nothing changes when it is there already.</summary>
        public void SetModule(int slot, ModuleType module)
        {
            if (module < ModuleType.Off || module > ModuleCatalogue.LastEffect) throw new ArgumentOutOfRangeException(nameof(module));
            if (ModuleIn(slot) == module) return;
            float[] targets = Targets;
            EffectPatches.SetModule(targets, slot, module);
            targets[EffectChainParameters.Of(slot, EffectChainParameters.Mix)] = StartMix(module);
            EffectPatches.CaptureSlot(targets, slot, initialPatch);
            DropCells(slot);
            RaiseNamesChanged();
            if (HasInstance)
            {
                long frame = ScheduleFrame();
                SendValue(EffectChainParameters.Of(slot, EffectChainParameters.Type), frame);
                SendValue(EffectChainParameters.Of(slot, EffectChainParameters.On), frame);
                SendValue(EffectChainParameters.Of(slot, EffectChainParameters.Mix), frame);
                SendValue(EffectChainParameters.Of(slot, EffectChainParameters.LevelDb), frame);
            }
            ModuleChanged?.Invoke(slot);
            RaiseStoredParameterChanged();
        }

        void SendValue(int parameter, long frame) =>
            Send(new SynthEvent { time = frame, kind = SynthEventKind.SetParameter, parameter = (ushort)parameter, value0 = WithContribution(parameter, Targets[parameter]) });

        /// <summary>A parameter as a panel shows it, with the module its slot holds now.</summary>
        public ref readonly ParamInfo Info(int parameter) => ref EffectPatches.Info(parameter, EffectPatches.ModuleOf(Targets, parameter));

        /// <summary>What a parameter is set to.</summary>
        public float GetParameterTarget(int parameter) => (uint)parameter < EffectChainParameters.Count ? Targets[parameter] : -1f;

        float Store(int parameter, float value)
        {
            float[] targets = Targets;
            ref readonly ParamInfo info = ref Info(parameter);
            float v = info.spec.Clamp(value);
            targets[parameter] = v;
            if (info.persist) initialPatch.SetEntry(info.id, v);
            return v;
        }

        /// <summary>Sets a parameter by its number in <see cref="EffectChainParameters"/>, clamped to its range; it moves there over its own smoothing time.</summary>
        public void SetParameter(int parameter, float value)
        {
            if ((uint)parameter >= EffectChainParameters.Count) return;
            int slot = EffectChainParameters.SlotOf(parameter);
            if (slot >= 0 && parameter % EffectChainParameters.PerSlot == EffectChainParameters.Type)
            {
                SetModule(slot, (ModuleType)(int)math.clamp(math.round(value), 0f, (float)ModuleCatalogue.LastEffect));
                return;
            }
            float v = Store(parameter, value);
            if (HasInstance) SendValue(parameter, ScheduleFrame());
            Changed(parameter, v);
        }

        void Changed(int parameter, float value)
        {
            ParameterChanged?.Invoke(parameter, value);
            if (Info(parameter).persist) RaiseStoredParameterChanged();
        }

        /// <summary>
        /// For a value that is set every rendered frame: it ramps over the time since this parameter's
        /// last stream, so that successive values join end to end.
        /// </summary>
        public void StreamParameter(int parameter, float value)
        {
            if ((uint)parameter >= EffectChainParameters.Count) return;
            long frame = StreamFrame;
            if (frame < 0 || parameter % EffectChainParameters.PerSlot == EffectChainParameters.Type && parameter < EffectChainParameters.InputGainDb)
            {
                SetParameter(parameter, value);
                return;
            }
            float v = Store(parameter, value);
            int rate = StreamSampleRate > 0 ? StreamSampleRate : 48000;
            int ramp = _sends[parameter] < 0 ? (int)(FirstRampSeconds * rate)
                : (int)math.clamp(frame - _sends[parameter], EngineLimits.ControlBlockFrames, (long)(MaxStreamRampSeconds * rate));
            _sends[parameter] = frame;
            Send(new SynthEvent { time = frame, kind = SynthEventKind.RampParameter, parameter = (ushort)parameter, value0 = WithContribution(parameter, v), value1 = ramp });
            Changed(parameter, v);
        }

        /// <summary>A cell of a slot's module, 0 to 7, by <see cref="SetParameter"/>.</summary>
        public void SetCell(int slot, int cell, float value) => SetParameter(EffectChainParameters.Cell(CheckedSlot(slot), cell), value);
        public void SetSlotOn(int slot, bool on) => SetParameter(EffectChainParameters.Of(CheckedSlot(slot), EffectChainParameters.On), on ? 1f : 0f);
        public void SetMix(int slot, float mix) => SetParameter(EffectChainParameters.Of(CheckedSlot(slot), EffectChainParameters.Mix), mix);

        /// <summary>The tempo that times counted in beats follow. The music's, not the patch's: it is not stored.</summary>
        public float TempoBpm
        {
            get => Targets[EffectChainParameters.TempoBpm];
            set => SetParameter(EffectChainParameters.TempoBpm, value);
        }

        // Patches.

        /// <summary>
        /// Takes a patch while the sound goes on: a slot whose module stays ramps to its new values, the
        /// others fade out and in. False for a patch of another instrument.
        /// </summary>
        public override bool ApplyPatch(SynthPatch patch)
        {
            if (!AcceptsPatch(patch)) return false;
            float[] values = EffectPatches.Resolve(patch, out _);
            values[EffectChainParameters.TempoBpm] = TempoBpm;
            Take(values, patch.name, patch.tags);
            return true;
        }

        void Take(float[] values, string patchName, List<string> tags)
        {
            tags = tags != null ? new List<string>(tags) : new List<string>();
            float[] before = Targets;
            _targets = values;
            initialPatch = EffectPatches.Capture(values, patchName);
            initialPatch.tags = tags;
            for (int slot = 0; slot < EffectChainParameters.Slots; slot++)
                if (EffectPatches.ModuleIn(before, slot) != EffectPatches.ModuleIn(values, slot)) DropCells(slot);
            RaiseNamesChanged();
            if (HasInstance)
            {
                long frame = ScheduleFrame();
                // The type first: what follows waits for a module that is on its way in.
                for (int p = 0; p < values.Length; p++)
                {
                    bool swapped = EffectPatches.ModuleOf(before, p) != EffectPatches.ModuleOf(values, p);
                    if (swapped || before[p] != values[p]) SendValue(p, frame);
                }
            }
            for (int slot = 0; slot < EffectChainParameters.Slots; slot++) ModuleChanged?.Invoke(slot);
            for (int p = 0; p < values.Length; p++) ParameterChanged?.Invoke(p, values[p]);
            RaiseStoredParameterChanged();
        }

        public override SynthPatch CapturePatch(string patchName)
        {
            SynthPatch patch = EffectPatches.Capture(Targets, patchName);
            if (initialPatch.tags != null) patch.tags = new List<string>(initialPatch.tags);
            return patch;
        }

        /// <summary>An edit in the Inspector, or an undo, reaches the sound.</summary>
        protected virtual void OnValidate()
        {
            if (_targets == null || initialPatch == null || !initialPatch.IsEffects) return;
            float[] values = EffectPatches.Resolve(initialPatch, out _);
            values[EffectChainParameters.TempoBpm] = _targets[EffectChainParameters.TempoBpm];
            for (int p = 0; p < values.Length; p++)
                if (values[p] != _targets[p])
                {
                    Take(values, initialPatch.name, initialPatch.tags);
                    return;
                }
        }
    }
}
