using System;
using System.IO;
using UnityEngine;

namespace Sonosthesia.Testing
{
    /// <summary>Folders of the repository that holds the Unity project, as full paths.</summary>
    public static class RepositoryPaths
    {
        /// <summary>The Unity project: the folder that holds <c>Assets</c>.</summary>
        public static string Project => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        /// <summary>The repository: the folder that holds <c>Unity</c>, <c>Link</c> and <c>Docs</c>.</summary>
        public static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));

        public static string Packages => Path.Combine(Project, "Packages");

        /// <summary>A package's folder, from its full name.</summary>
        public static string Package(string name) => Path.Combine(Packages, name);

        /// <summary>A path under the repository, for example <c>InRepository("Link", "Specs")</c>.</summary>
        public static string InRepository(params string[] parts) => Path.Combine(Root, Path.Combine(parts));

        /// <summary>A path under the project's <c>Temp</c>, which Unity empties when it closes.</summary>
        public static string InTemp(params string[] parts) => Path.Combine(Project, "Temp", Path.Combine(parts));

        /// <summary>The checked-out commit, seven characters, read without git; "unknown" where it cannot be.</summary>
        public static string Commit()
        {
            try
            {
                string git = Path.Combine(Root, ".git");
                string head = File.ReadAllText(Path.Combine(git, "HEAD")).Trim();
                if (!head.StartsWith("ref: ", StringComparison.Ordinal)) return head.Substring(0, 7);
                string reference = head.Substring(5);
                string loose = Path.Combine(git, reference);
                if (File.Exists(loose)) return File.ReadAllText(loose).Trim().Substring(0, 7);
                string packed = Path.Combine(git, "packed-refs");
                if (File.Exists(packed))
                    foreach (string row in File.ReadAllLines(packed))
                        if (row.EndsWith(" " + reference, StringComparison.Ordinal))
                            return row.Substring(0, 7);
            }
            catch (Exception)
            {
                // Unknown below.
            }
            return "unknown";
        }
    }
}
