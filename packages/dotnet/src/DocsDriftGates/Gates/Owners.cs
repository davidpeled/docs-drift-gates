namespace DocsDriftGates.Gates;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>One line of a CODEOWNERS file: a pattern and the owners it names.</summary>
/// <param name="Pattern">The pattern as written.</param>
/// <param name="Owners">The owners; empty when the line takes the files it matches out of ownership.</param>
/// <param name="Line">1-based line.</param>
internal sealed record OwnersEntry(string Pattern, IReadOnlyList<string> Owners, int Line);

/// <summary>A compiled CODEOWNERS pattern.</summary>
/// <param name="Regex">The expression over a relative path.</param>
/// <param name="DirOnly">A trailing <c>/</c>: the pattern matches folders only, so it covers the files inside them.</param>
internal sealed record OwnersPattern(Regex Regex, bool DirOnly);

/// <summary>DOC009 codeowners-coverage: every file has an owner in CODEOWNERS.</summary>
internal static class OwnersGate
{
    /// <summary>Where GitHub looks for a CODEOWNERS file, in order: the first that exists is used.</summary>
    public static readonly IReadOnlyList<string> Locations = [".github/CODEOWNERS", "CODEOWNERS", "docs/CODEOWNERS"];

    /// <summary>
    /// Parses a CODEOWNERS file: blank lines and <c>#</c> comments are skipped, <c>\#</c> starts a pattern with
    /// <c>#</c>.
    /// </summary>
    /// <param name="text">The file's content.</param>
    public static List<OwnersEntry> Parse(string text)
    {
        var entries = new List<OwnersEntry>();
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }
            var tokens = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var pattern = tokens[0].StartsWith("\\#", StringComparison.Ordinal) ? tokens[0][1..] : tokens[0];
            var owners = tokens.Skip(1).TakeWhile(t => !t.StartsWith('#')).ToList();
            entries.Add(new OwnersEntry(pattern, owners, i + 1));
        }
        return entries;
    }

    /// <summary>
    /// Compiles a CODEOWNERS pattern with gitignore rules: a pattern with a <c>/</c> (other than a trailing one) is
    /// anchored at the root, one without matches at any depth; <c>*</c> and <c>?</c> stay within a segment,
    /// <c>**</c> crosses them.
    /// </summary>
    /// <param name="pattern">The pattern as written.</param>
    public static OwnersPattern Compile(string pattern)
    {
        var p = pattern;
        var dirOnly = p.EndsWith('/');
        if (dirOnly)
        {
            p = p[..^1];
        }
        var anchored = p.Contains('/');
        if (p.StartsWith('/'))
        {
            p = p[1..];
        }
        var source = new StringBuilder();
        for (var i = 0; i < p.Length; i++)
        {
            var c = p[i];
            var segmentStart = i == 0 || p[i - 1] == '/';
            var isDouble = c == '*' && i + 1 < p.Length && p[i + 1] == '*';
            if (isDouble && segmentStart && i + 2 < p.Length && p[i + 2] == '/')
            {
                source.Append("(?:.*/)?");
                i += 2;
            }
            else if (isDouble && segmentStart && i + 2 == p.Length)
            {
                source.Append(".*");
                i += 1;
            }
            else if (c == '*')
            {
                source.Append("[^/]*");
                while (i + 1 < p.Length && p[i + 1] == '*')
                {
                    i++;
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
        var body = source.ToString();
        var regex = new Regex(anchored ? $"^{body}$" : $"^(?:.*/)?{body}$", RegexOptions.CultureInvariant);
        return new OwnersPattern(regex, dirOnly);
    }

    /// <summary>Whether a pattern matches a file itself or, as git does, one of the folders it is in.</summary>
    /// <param name="compiled">The compiled pattern.</param>
    /// <param name="file">Relative, <c>/</c>-separated path.</param>
    public static bool Matches(OwnersPattern compiled, string file)
    {
        var segments = file.Split('/');
        var last = compiled.DirOnly ? segments.Length - 1 : segments.Length;
        for (var k = 1; k <= last; k++)
        {
            if (compiled.Regex.IsMatch(string.Join('/', segments.Take(k))))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Runs DOC009 codeowners-coverage.</summary>
    /// <param name="ctx">The run's context.</param>
    public static List<Finding> Run(GateContext ctx)
    {
        var configured = ctx.Config.OwnersFile;
        var codeowners = configured.Length > 0
            ? configured
            : Locations.FirstOrDefault(f => File.Exists(Path.Combine(ctx.Root, f))) ?? "";
        if (codeowners.Length == 0 || !File.Exists(Path.Combine(ctx.Root, codeowners)))
        {
            var message = codeowners.Length > 0
                ? $"the CODEOWNERS file {codeowners} does not exist"
                : "no CODEOWNERS file; add one at .github/CODEOWNERS, CODEOWNERS or docs/CODEOWNERS";
            return [new Finding(codeowners.Length > 0 ? codeowners : Locations[0], 1, 1, "DOC009", message)];
        }
        var entries = Parse(ctx.Read(codeowners)).Select(e => (Entry: e, Compiled: Compile(e.Pattern))).ToList();
        var excludes = ctx.Config.OwnersExclude.Select(Globs.ToRegex).ToList();
        var files = Git.ListFiles(ctx.Root) ?? Globs.FindFiles(ctx.Root, ["**"]);
        var findings = new List<Finding>();
        foreach (var file in files)
        {
            if (excludes.Any(r => r.IsMatch(file)))
            {
                continue;
            }
            OwnersEntry? owner = null;
            foreach (var (entry, compiled) in entries)
            {
                if (Matches(compiled, file))
                {
                    owner = entry;
                }
            }
            if (owner is { Owners.Count: > 0 })
            {
                continue;
            }
            var message = owner is null
                ? $"no pattern in {codeowners} matches this file; add one with an owner"
                : $"the last CODEOWNERS pattern that matches this file, \"{owner.Pattern}\" on line {owner.Line} of {codeowners}, names no owner";
            findings.Add(new Finding(file, 1, 1, "DOC009", message));
        }
        return findings;
    }
}
