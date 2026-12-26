// SPDX-License-Identifier: MIT
// Origin: written for this project (Virtual Instrument phase 4 plan §5.2, M2).

using System;
using Sonosthesia.Sound.Engine;
using Unity.Mathematics;

namespace Sonosthesia.Sound.Unity
{
    /// <summary>
    /// What pulls on a host's shared parameters for a while (Virtual Instrument phase 4 plan §5.2).
    /// Every shared parameter rests at the value the loaded patch gives it, and has a contribution
    /// beside it, 0 unless something pulls: the engine is sent <c>clamp(rest + contribution)</c>. The
    /// setters, the panels and the patches know the rest only, so a contribution is never stored,
    /// never shown as the patch's value and never left behind.
    /// <para>
    /// Everything here is virtual with an answer that means "not offered": a host that names no
    /// parameters takes no contribution.
    /// </para>
    /// </summary>
    public abstract partial class SynthHostBase
    {
        [NonSerialized] float[] _contributions;
        [NonSerialized] long[] _contributionSends;
        /// <summary>How many of <see cref="_contributions"/> are not 0: the setters ask nothing more while it is 0.</summary>
        [NonSerialized] int _contributed;

        // What the host names.

        /// <summary>The numbers of the parameters all voices share, from 0; 0 when the host does not offer them.</summary>
        public virtual int SharedParameterCount => 0;

        /// <summary>What a shared parameter is now (a slot's cells are what its module says they are).</summary>
        public virtual bool TryGetSharedParameter(int parameter, out ParamInfo info)
        {
            info = default;
            return false;
        }

        /// <summary>The value a shared parameter rests at: the patch's, or what was last set for one that no patch stores.</summary>
        public virtual float GetRest(int parameter) => 0f;

        /// <summary>
        /// The parameter that bends the pitch of every voice, and how much of it is a semitone with
        /// the patch of now. False when the host has none, or a patch whose bend has no range.
        /// </summary>
        public virtual bool TryGetSharedBend(out int parameter, out float perSemitone)
        {
            parameter = -1;
            perSemitone = 0f;
            return false;
        }

        /// <summary>The macros of the instrument; 0 when it has none.</summary>
        public virtual int MacroCount => 0;
        /// <summary>The shared parameter that is macro <paramref name="macro"/> (0-based), or -1.</summary>
        public virtual int MacroParameter(int macro) => -1;
        /// <summary>Macro <paramref name="macro"/>'s (0-based) name in the current patch, or null.</summary>
        public virtual string GetMacroName(int macro) => null;

        /// <summary>
        /// Goes up whenever a name may mean something else: another patch, another module in a slot,
        /// another name for a macro, a new instance. Whoever resolved names does it again then.
        /// </summary>
        public int NamesVersion { get; private set; }

        protected void RaiseNamesChanged() => NamesVersion++;

        /// <summary>The number of the shared parameter with this id now; -1 when there is none. It compares strings: once, at setup.</summary>
        public int FindSharedParameter(string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;
            for (int p = 0; p < SharedParameterCount; p++)
                if (TryGetSharedParameter(p, out ParamInfo info) && string.Equals(info.id, id, StringComparison.Ordinal)) return p;
            return -1;
        }

        /// <summary>Whether something can pull on a parameter: it moves without steps. A switch, a choice, a table and a count do not.</summary>
        public bool CanContribute(int parameter) =>
            TryGetSharedParameter(parameter, out ParamInfo info) && info.kind == ParamKind.Continuous && info.steps == 0 && info.spec.max > info.spec.min;

        /// <summary>
        /// Whether a contribution to this parameter is in its own unit: a macro, a gain in decibels, and
        /// what no patch stores (the bend, the wheel, the tempo). Every other parameter moves by
        /// fractions of its control's travel, so that a frequency moves by octaves.
        /// </summary>
        public bool ContributesInOwnUnit(int parameter) => TryGetSharedParameter(parameter, out ParamInfo info) && InOwnUnit(parameter, info);

        bool InOwnUnit(int parameter, in ParamInfo info)
        {
            if (info.unit == ParamUnit.Decibels || !info.persist) return true;
            for (int m = 0; m < MacroCount; m++)
                if (MacroParameter(m) == parameter) return true;
            return false;
        }

        /// <summary>The value of a parameter that rests at <paramref name="rest"/> under a contribution. With none it is the rest, to the bit.</summary>
        public static float Contribute(in ParamInfo info, bool ownUnit, float rest, float amount)
        {
            if (amount == 0f) return rest;
            return ownUnit ? info.spec.Clamp(rest + amount) : info.FromNormalised(info.ToNormalised(rest) + amount);
        }

        /// <summary>The contribution on a parameter now, in the unit of <see cref="ContributesInOwnUnit"/>.</summary>
        public float GetContribution(int parameter) =>
            _contributed > 0 && (uint)parameter < (uint)_contributions.Length ? _contributions[parameter] : 0f;

        /// <summary>What the engine was last given for a parameter: its rest and its contribution together.</summary>
        public float GetSoundingValue(int parameter) => WithContribution(parameter, GetRest(parameter));

        /// <summary>
        /// Sets what pulls on a shared parameter: call it once per frame while it moves. The sum of
        /// the rest and the contribution ramps over the time since the last call that moved it, as a
        /// stream does; 0 returns the parameter to its rest exactly. It raises no event and writes no
        /// patch. False when the parameter takes no contribution (<see cref="CanContribute"/>).
        /// </summary>
        public bool StreamContribution(int parameter, float amount)
        {
            if (!CanContribute(parameter)) return false;
            if (!math.isfinite(amount)) amount = 0f;
            if (_contributions == null)
            {
                if (amount == 0f) return true;
                _contributions = new float[SharedParameterCount];
                _contributionSends = new long[SharedParameterCount];
                for (int p = 0; p < _contributionSends.Length; p++) _contributionSends[p] = -1;
            }
            float before = _contributions[parameter];
            if (before == amount) return true;
            _contributed += (amount != 0f ? 1 : 0) - (before != 0f ? 1 : 0);
            _contributions[parameter] = amount;
            // Without an instance it waits: the next one starts with it.
            if (!HasInstance) return true;
            float value = WithContribution(parameter, GetRest(parameter));
            long frame = StreamFrame;
            if (frame < 0)
            {
                Send(new SynthEvent { time = ScheduleFrame(), kind = SynthEventKind.SetParameter, parameter = parameter, value0 = value });
                return true;
            }
            int ramp = SynthStreams.StreamRamp(frame, _contributionSends[parameter], StreamSampleRate, false);
            _contributionSends[parameter] = frame;
            Send(new SynthEvent { time = frame, kind = SynthEventKind.RampParameter, parameter = parameter, value0 = value, value1 = ramp });
            return true;
        }

        /// <summary>Nothing pulls any more: every shared parameter returns to its rest.</summary>
        public void ClearContributions()
        {
            for (int p = 0; _contributed > 0 && p < _contributions.Length; p++)
                if (_contributions[p] != 0f && !StreamContribution(p, 0f)) DropContributions(p, 1);
        }

        // For the hosts: whatever they send of a parameter goes through these.

        /// <summary>What the engine is sent for a parameter whose rest is <paramref name="rest"/>.</summary>
        protected float WithContribution(int parameter, float rest)
        {
            float amount = GetContribution(parameter);
            return amount == 0f || !TryGetSharedParameter(parameter, out ParamInfo info) ? rest : Contribute(info, InOwnUnit(parameter, info), rest, amount);
        }

        /// <summary>The values a new instance starts with take the contributions held.</summary>
        protected unsafe void ContributeTo(float* values)
        {
            for (int p = 0; _contributed > 0 && p < _contributions.Length; p++)
                if (_contributions[p] != 0f) values[p] = WithContribution(p, values[p]);
        }

        /// <summary>Contributions to parameters that mean something else from now on (another module) are forgotten, nothing sent.</summary>
        protected void DropContributions(int first, int count)
        {
            for (int p = first; _contributed > 0 && p < first + count && p < _contributions.Length; p++)
            {
                if (_contributions[p] == 0f) continue;
                _contributions[p] = 0f;
                _contributed--;
            }
        }

        /// <summary>Another thread sent the engine a parameter's rest: what pulls on it is sent again on top.</summary>
        protected void ContributeAgain(int parameter)
        {
            if (GetContribution(parameter) == 0f || !HasInstance) return;
            Send(new SynthEvent { time = ScheduleFrame(), kind = SynthEventKind.SetParameter, parameter = parameter, value0 = GetSoundingValue(parameter) });
        }

        void BeginContributions()
        {
            for (int p = 0; _contributionSends != null && p < _contributionSends.Length; p++) _contributionSends[p] = -1;
            RaiseNamesChanged();
        }
    }
}
