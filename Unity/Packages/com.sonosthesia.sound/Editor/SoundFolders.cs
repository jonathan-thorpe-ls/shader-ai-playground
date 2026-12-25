// SPDX-License-Identifier: MIT
// Origin: written for this project.

namespace Sonosthesia.Sound.Editor
{
    /// <summary>
    /// Where this project keeps what the sound section makes and what is not in the package: its
    /// scenes, factory patches and wavetable recipes. The builders and the tests take the folders
    /// from here.
    /// </summary>
    public static class SoundFolders
    {
        public const string Scenes = "Assets/Scenes/Sound";
        public const string Patches = "Packages/com.sonosthesia.sound/Factory/Patches";
        public const string WavetablePatches = Patches + "/Wavetable";
        public const string Wavetables = "Packages/com.sonosthesia.sound/Factory/Wavetables";
    }
}
