namespace DocsDriftGates;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>Globs over <c>/</c>-separated relative paths, with the same meaning in every package.</summary>
internal static class Globs
{
    /// <summary>Folders never walked: dependencies, build output, caches and VCS metadata.</summary>
    public static readonly IReadOnlySet<string> SkippedDirs = new HashSet<string>(StringComparer.Ordinal)
    {
        ".git", "node_modules", "dist", "bin", "obj", ".venv", "venv", "__pycache__", ".nx", ".tox",
        ".mypy_cache", ".pytest_cache", ".ruff_cache", "coverage",
    };

    /// <summary>
    /// Turns a glob into a regular expression over a whole relative path: <c>**</c> matches any number of
    /// segments (zero included), <c>*</c> anything within a segment and <c>?</c> one character.
    /// </summary>
    /// <param name="glob">The glob, such as <c>docs/**/*.md</c>.</param>
    public static Regex ToRegex(string glob)
    {
        var pattern = glob.StartsWith("./", StringComparison.Ordinal) ? glob[2..] : glob;
        var source = new StringBuilder("^");
        for (var i = 0; i < pattern.Length; i++)
        {
            var c = pattern[i];
            if (c == '*')
            {
                if (i + 1 < pattern.Length && pattern[i + 1] == '*')
                {
                    var slash = i + 2 < pattern.Length && pattern[i + 2] == '/';
                    source.Append(slash ? "(?:.*/)?" : ".*");
                    i += slash ? 2 : 1;
                }
                else
                {
                    source.Append("[^/]*");
                }
            }
            else if (c == '?')
            {
                source.Append("[^/]");
            }
            else
            {
                source.Append(Regex.Escape(c.ToString()));
            }
        }
        return new Regex(source.Append('$').ToString(), RegexOptions.CultureInvariant);
    }

    /// <summary>Whether a relative path matches any of the globs.</summary>
    /// <param name="file">Relative, <c>/</c>-separated path.</param>
    /// <param name="globs">The globs.</param>
    public static bool MatchesAny(string file, IEnumerable<string> globs) => globs.Any(g => ToRegex(g).IsMatch(file));

    /// <summary>Every file under a folder that matches <paramref name="include"/> and not <paramref name="exclude"/>.</summary>
    /// <param name="root">The folder to walk.</param>
    /// <param name="include">Globs a file must match.</param>
    /// <param name="exclude">Globs a file must not match.</param>
    public static List<string> FindFiles(string root, IEnumerable<string> include, IEnumerable<string>? exclude = null)
    {
        var includes = include.Select(ToRegex).ToList();
        var excludes = (exclude ?? []).Select(ToRegex).ToList();
        var found = new List<string>();
        void Walk(string dir, string prefix)
        {
            foreach (var entry in new DirectoryInfo(dir).EnumerateFileSystemInfos())
            {
                var rel = prefix.Length > 0 ? $"{prefix}/{entry.Name}" : entry.Name;
                if (entry is DirectoryInfo)
                {
                    if (!SkippedDirs.Contains(entry.Name) && (entry.Attributes & FileAttributes.ReparsePoint) == 0)
                    {
                        Walk(entry.FullName, rel);
                    }
                }
                else if (includes.Any(r => r.IsMatch(rel)) && !excludes.Any(r => r.IsMatch(rel)))
                {
                    found.Add(rel);
                }
            }
        }
        if (Directory.Exists(root))
        {
            Walk(root, "");
        }
        found.Sort(StringComparer.Ordinal);
        return found;
    }
}
