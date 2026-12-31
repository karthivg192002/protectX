using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace protectZ.domain.Modules.FileIntegrity;

/// <summary>Patterns for paths. The agent's project compiles this file too, so both sides read a pattern the same way.</summary>
#if AGENT
internal
#else
public
#endif
static class PathPattern
{
    /// <summary>True if one of the patterns matches: * within a name, ** across folders, ? for one character.</summary>
    public static bool MatchesAny(IEnumerable<string> patterns, string path) => patterns.Any(p => ToRegex(p).IsMatch(path));

    private static readonly ConcurrentDictionary<string, Regex> Patterns = new();

    private static Regex ToRegex(string pattern)
    {
        if (Patterns.Count > 10_000) Patterns.Clear();
        return Patterns.GetOrAdd(pattern, static p =>
        {
            var text = new StringBuilder("^");
            for (var i = 0; i < p.Length; i++)
            {
                if (p[i] == '*' && i + 1 < p.Length && p[i + 1] == '*')
                {
                    i++;
                    // "**/" also matches no folder at all.
                    if (i + 1 < p.Length && p[i + 1] == '/') { i++; text.Append("(?:.*/)?"); }
                    else text.Append(".*");
                }
                else if (p[i] == '*') text.Append("[^/]*");
                else if (p[i] == '?') text.Append("[^/]");
                else text.Append(Regex.Escape(p[i].ToString(CultureInfo.InvariantCulture)));
            }
            // Without backtracking, so that a pattern cannot make the match slow.
            return new Regex(text.Append('$').ToString(), RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);
        });
    }
}
