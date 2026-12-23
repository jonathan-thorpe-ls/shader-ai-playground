using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Sonosthesia.Link.Graph.Tests
{
    /// <summary>The files of <c>Link/</c> the tests read: the specification's fixtures and catalogue, the hub's code, the graphs.</summary>
    public static class LinkGraphTestFiles
    {
        public static string Repository => Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
        public static string Link => Path.Combine(Repository, "Link");
        public static string Fixtures => Path.Combine(Link, "Specs", "Fixtures");
        public static string Catalogue => Path.Combine(Link, "Specs", "GraphNodes.json");
        public static string Templates => Path.Combine(Link, "Graphs", "Templates");
        public static string Package => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Packages", "com.sonosthesia.link.graph"));

        /// <summary>The names of the fixtures of a folder (<c>graph</c>), sorted, without their extension.</summary>
        public static IEnumerable<string> FixtureNames(string folder)
        {
            string dir = Path.Combine(Fixtures, folder);
            if (!Directory.Exists(dir)) return Enumerable.Empty<string>();
            return Directory.GetFiles(dir, "*.json").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n, System.StringComparer.Ordinal);
        }

        public static LinkJsonObject Fixture(string folder, string name) => (LinkJsonObject)LinkJson.Parse(File.ReadAllText(Path.Combine(Fixtures, folder, name + ".json")));
    }
}
