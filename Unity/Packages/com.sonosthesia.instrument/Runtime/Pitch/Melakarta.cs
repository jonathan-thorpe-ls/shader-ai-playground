using System;

namespace Sonosthesia.Instrument.Pitch
{
    /// <summary>
    /// The 72 melakarta of Carnatic music, made by rule (plan §5.5): Sa is 0 and Pa 7; Ma is 5
    /// for numbers up to 36 and 6 above; with k the remainder of (m − 1) by 36, the pair Ri and
    /// Ga is the (k / 6)-th of (1,2), (1,3), (1,4), (2,3), (2,4), (3,4), and the pair Dha and Ni
    /// the (k mod 6)-th of (8,9), (8,10), (8,11), (9,10), (9,11), (10,11). Written for 12 and
    /// played on 12 equal steps by default. Their degrees are named Sa, Ri1, Ri2, Ri3, Ga1, Ga2,
    /// Ga3, Ma1, Ma2, Pa, Dha1, Dha2, Dha3, Ni1, Ni2, Ni3, as they are taught.
    /// </summary>
    public static class Melakarta
    {
        public const int Count = 72;
        public const string IdPrefix = "melakarta-";
        public const string Family = "Carnatic melakarta";
        public const string DefaultTuning = "12-edo";
        public const string Source = "Rule: the melakarta system of Venkatamakhin as completed by Govindacharya (the numbering and names of the katapayadi scheme); the rule as written in the Virtual Instrument Phase 2 plan, §5.5.";

        private static readonly (int, int)[] Lower = { (1, 2), (1, 3), (1, 4), (2, 3), (2, 4), (3, 4) };
        private static readonly (int, int)[] Upper = { (8, 9), (8, 10), (8, 11), (9, 10), (9, 11), (10, 11) };

        public static readonly string[] Names =
        {
            "Kanakangi", "Ratnangi", "Ganamurti", "Vanaspati", "Manavati", "Tanarupi", "Senavati", "Hanumatodi",
            "Dhenuka", "Natakapriya", "Kokilapriya", "Rupavati", "Gayakapriya", "Vakulabharanam", "Mayamalavagowla",
            "Chakravakam", "Suryakantam", "Hatakambari", "Jhankaradhwani", "Natabhairavi", "Keeravani",
            "Kharaharapriya", "Gourimanohari", "Varunapriya", "Mararanjani", "Charukesi", "Sarasangi", "Harikambhoji",
            "Dheerasankarabharanam", "Naganandini", "Yagapriya", "Ragavardhini", "Gangeyabhushani", "Vagadheeswari",
            "Shulini", "Chalanata", "Salagam", "Jalarnavam", "Jhalavarali", "Navaneetam", "Pavani", "Raghupriya",
            "Gavambhodi", "Bhavapriya", "Shubhapantuvarali", "Shadvidamargini", "Suvarnangi", "Divyamani",
            "Dhavalambari", "Namanarayani", "Kamavardhini", "Ramapriya", "Gamanashrama", "Vishwambari", "Shamalangi",
            "Shanmukhapriya", "Simhendramadhyamam", "Hemavati", "Dharmavati", "Neetimati", "Kantamani",
            "Rishabhapriya", "Latangi", "Vachaspati", "Mechakalyani", "Chitrambari", "Sucharitra", "Jyotiswarupini",
            "Dhatuvardhani", "Nasikabhushani", "Kosalam", "Rasikapriya",
        };

        /// <summary>The seven degrees of melakarta number m (1 to 72), as indexes of 12.</summary>
        public static int[] Degrees(int m)
        {
            if (m < 1 || m > Count) throw new ArgumentOutOfRangeException(nameof(m), m, "a melakarta is numbered from 1 to 72");
            int k = (m - 1) % 36;
            var (ri, ga) = Lower[k / 6];
            var (dha, ni) = Upper[k % 6];
            return new[] { 0, ri, ga, m <= 36 ? 5 : 6, 7, dha, ni };
        }

        /// <summary>The names of the seven degrees of melakarta number m.</summary>
        public static string[] DegreeNames(int m)
        {
            int[] d = Degrees(m);
            return new[]
            {
                "Sa",
                "Ri" + d[1],
                "Ga" + (d[2] - 1),
                "Ma" + (d[3] - 4),
                "Pa",
                "Dha" + (d[5] - 7),
                "Ni" + (d[6] - 8),
            };
        }

        public static string Id(int m) => IdPrefix + m.ToString("00");

        public static bool TryParseId(string id, out int m)
        {
            m = 0;
            return id != null && id.StartsWith(IdPrefix, StringComparison.Ordinal) &&
                   int.TryParse(id.Substring(IdPrefix.Length), out m) && m >= 1 && m <= Count;
        }

        /// <summary>Melakarta number m as a scale: "29 Dheerasankarabharanam".</summary>
        public static Scale Make(int m)
        {
            Scale.TryCreate(Id(m), $"{m} {Names[m - 1]}", Family, $"Melakarta {m}, made by rule.", Source, 12, DefaultTuning,
                Degrees(m), DegreeNames(m), out Scale scale, out string error);
            if (scale == null) throw new InvalidOperationException(error);
            return scale;
        }
    }
}
