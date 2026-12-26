using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// The names and numbers of the Phase 9 scenes that sound (plan §5.7, §5.9), shared by their
    /// builder and their tests.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class TouchScenes
    {
        public const string SwarmChimes = "Phase9/02_SwarmChimes";
        public const string TouchPropertiesHeard = "Phase9/03_TouchPropertiesHeard";
        public const string ProbePad = "Phase9/04_ProbePad";
        public const string DenseSwarm = "Phase9/05_DenseSwarm";

        /// <summary>The channel of the bridge's streams; a scene with several surfaces adds the surface's letter.</summary>
        public const string Touches = "surfaceTouches";
        /// <summary>The channel of gestures; a scene with several surfaces adds the surface's letter.</summary>
        public const string Gestures = "gestures";
        public const string Voices = "voices";
        /// <summary>The surface touches followed at once; a begin beyond it steals the oldest.</summary>
        public const int TouchStreams = 32;
        /// <summary>The wavetable instrument plays eight notes: the gesture channel gives up the oldest at the same point (§5.7).</summary>
        public const int GestureStreams = 8;
        public const string FactoryTables = "Packages/com.sonosthesia.sound/Factory/Wavetables/FactoryWavetables.asset";

        public const string Tuning = "12-edo";
        public const string Pentatonic = "major-pentatonic";
        public const string Major = "ionian";

        /// <summary>02: a major pentatonic on C5 over two octaves (eleven notes), drawn at random.</summary>
        public const float ChimeRoot = 72f;
        public const int ChimeSteps = 11;
        public const uint ChimeSeed = 9;

        /// <summary>03: the note of each kind of sphere, the small, hard and light one first (By set).</summary>
        public static readonly float[] KindNotes = { 76f, 69f, 64f };

        /// <summary>04: a major scale on C4 over two octaves (fifteen notes), climbed by a stride of two.</summary>
        public const float PadRoot = 60f;
        public const int PadSteps = 15;
        public const int PadStride = 2;
        /// <summary>04: the beat's points along the membrane and its period, in seconds per touch.</summary>
        public const int PadPoints = 8;
        /// <summary>The row's half length along the pad's x: inside its 1 m width with the probe's radius to spare.</summary>
        public const float PadHalfRow = 0.4f;
        public const float PadPeriod = 0.5f;

        /// <summary>05: a minor pentatonic on A3 over two octaves, falling by three; only strikes above the impulse sound.</summary>
        public const string DenseScale = "minor-pentatonic";
        public const float DenseRoot = 57f;
        public const int DenseSteps = 11;
        public const int DenseStride = 3;
        /// <summary>The sweep's finest icosphere (64,002 vertices, 128,000 triangles).</summary>
        public const int DenseFrequency = 80;
        /// <summary>The frontier there at M12 (424 spheres within 5 ms, with the remedies and the touches read) less a fifth, to the nearest 8 below.</summary>
        public const int DenseSpheres = 336;
        /// <summary>
        /// The smallest impulse that gives a note: only the strongest strikes sound. The swarm gives
        /// about 530 touches a second, their impulses (as sizes) a median of 0.043, 90 % under 0.076,
        /// 99 % under 0.11 (M12): this keeps about two in a hundred, some ten notes a second.
        /// </summary>
        public const float DenseImpulse = 0.1f;
    }
}
