using System;

namespace Sonosthesia.Link
{
    /// <summary>
    /// Names, paths and patterns (Protocol §8, §11): segments separated by <c>/</c>, <c>*</c> for
    /// one segment, <c>**</c> for any number of segments, none included. Matching allocates
    /// nothing.
    /// </summary>
    public static class LinkPatterns
    {
        public static bool IsPattern(string s) => s != null && s.IndexOf('*') >= 0;

        /// <summary>True when <paramref name="name"/> matches <paramref name="pattern"/>.</summary>
        public static bool Matches(string pattern, string name) => Match(pattern.AsSpan(), name.AsSpan(), false);

        /// <summary>True when some path under <paramref name="name"/> could match: the ancestors of what matches.</summary>
        public static bool MatchesPrefix(string pattern, string name) => Match(pattern.AsSpan(), name.AsSpan(), true);

        private static ReadOnlySpan<char> Head(ReadOnlySpan<char> s, out ReadOnlySpan<char> rest, out bool more)
        {
            int i = s.IndexOf('/');
            if (i < 0)
            {
                rest = ReadOnlySpan<char>.Empty;
                more = false;
                return s;
            }
            rest = s.Slice(i + 1);
            more = true;
            return s.Slice(0, i);
        }

        private static bool Match(ReadOnlySpan<char> p, ReadOnlySpan<char> n, bool prefix)
        {
            // Segments: p and n are "a/b/c"; an empty n means no segment left (when hasN is false).
            return MatchSegments(p, true, n, n.Length > 0, prefix);
        }

        private static bool MatchSegments(ReadOnlySpan<char> p, bool hasP, ReadOnlySpan<char> n, bool hasN, bool prefix)
        {
            if (prefix && !hasN) return true;
            if (!hasP) return !hasN;
            ReadOnlySpan<char> seg = Head(p, out ReadOnlySpan<char> pRest, out bool pMore);
            if (seg.SequenceEqual("**".AsSpan()))
            {
                if (prefix) return true;
                // Zero segments, then one more each time.
                ReadOnlySpan<char> rest = n;
                bool has = hasN;
                while (true)
                {
                    if (MatchSegments(pRest, pMore, rest, has, false)) return true;
                    if (!has) return false;
                    Head(rest, out rest, out has);
                }
            }
            if (!hasN) return false;
            ReadOnlySpan<char> name = Head(n, out ReadOnlySpan<char> nRest, out bool nMore);
            if (!(seg.SequenceEqual("*".AsSpan()) || seg.SequenceEqual(name))) return false;
            return MatchSegments(pRest, pMore, nRest, nMore, prefix);
        }
    }
}
