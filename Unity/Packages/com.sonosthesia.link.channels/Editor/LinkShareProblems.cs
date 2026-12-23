using System.Collections.Generic;
using Sonosthesia.Channels;

namespace Sonosthesia.Link.Channels.Editor
{
    /// <summary>
    /// What is wrong with a scene's shares as they are written, with the scene not playing: the
    /// component itself finds out only once its connection runs.
    /// </summary>
    public static class LinkShareProblems
    {
        /// <summary>Each problem with the index of its row, or -1 for the component.</summary>
        public static List<(string text, int row)> Of(LinkChannelShares shares)
        {
            List<(string, int)> found = new();
            if (shares.Connection == null) found.Add(("No Link connection: name one, or put one on this object or above it.", -1));
            for (int i = 0; i < shares.Rows.Count; i++)
            {
                LinkChannelShares.Row r = shares.Rows[i];
                string name = r.channel?.Trim();
                string label = string.IsNullOrEmpty(name) ? $"Row {i + 1}" : $"'{name}'";
                if (string.IsNullOrEmpty(name)) found.Add(($"{label}: no channel name.", i));
                else if (!ControlChannelHub.TryFind(shares.transform, name, out _, out ControlChannelHub hub))
                    found.Add((hub == null
                        ? $"{label}: no channel hub on this object or above it, and no scene default hub."
                        : $"{label} is not declared by '{hub.name}' (declared: {hub.DeclaredNames()}).", i));
                if (r.access == 0) found.Add(($"{label} has no access: readable, writable or both.", i));
                string shared = SharedName(r);
                if (shared.Contains("/")) found.Add(($"{label}: '{shared}' is not one segment: a shared name has no '/'.", i));
                for (int j = 0; j < i; j++)
                    if (shared.Length > 0 && SharedName(shares.Rows[j]) == shared)
                        found.Add(($"{label} is shared twice under the name '{shared}'.", i));
                // What only the running share knows: a declaration the hub refused.
                if (shares.ShareAt(i) is { } share && !string.IsNullOrEmpty(share.Problem)) found.Add(($"{label}: {share.Problem}", i));
            }
            return found;
        }

        /// <summary>The name a row is shared under.</summary>
        public static string SharedName(LinkChannelShares.Row r) => string.IsNullOrEmpty(r.sharedAs) ? r.channel?.Trim() ?? "" : r.sharedAs;
    }
}
