// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 8 plan §5.1, M2).

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// The modules a slot can hold (phase 8 plan §5.1): the effects from 1, the sources from 100, the inserts from 200.
    /// New modules are appended to their kind, and none is renumbered. Every one is in <see cref="ModuleCatalogue"/> and in
    /// <see cref="ModuleInfo"/>, and passes the common tests of <c>ModuleTests</c>.
    /// </summary>
    public enum ModuleType
    {
        Off = 0,
        Chorus = 1,
        Delay = 2,
        Reverb = 3,
        Equaliser = 4,
        Compressor = 5,
        Plate = 6,
        Phaser = 7,
        Flanger = 8,
        Echoes = 9,
        CombBank = 10,
        Tube = 11,
        Bodies = 12,
        GrainDelay = 13,

        // Sources (M8): what a channel of the semi-modular instrument starts from. Mono.
        Wave = 100,
        Double = 101,
        Fm = 102,
        Ring = 103,
        Cascade = 104,
        CycleGrains = 105,
        Noise = 106,
        Sample = 107,
        Grains = 108,

        // Inserts (M9): what a channel passes through. Mono.
        Filter = 200,
        Ladder = 201,
        Drive = 202,
        Comb = 203,
        LoopFilter = 204,
        RingMod = 205,
        FreqShift = 206,
        Shaper = 207,
        TableShaper = 208,
        InsertPhaser = 209,
    }
}
