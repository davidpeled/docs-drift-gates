namespace DocsDriftGates.Gates;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>A version read from a manifest.</summary>
/// <param name="Version">The version, such as <c>1.2.0</c>.</param>
/// <param name="Line">1-based line of the version.</param>
internal sealed record ManifestVersion(string Version, int Line);

/// <summary>DOC007 version-bump-has-changelog and DOC008 changelog-has-version.</summary>
internal static partial class ChangelogGate
{
    private static int LineOf(string text, int index) => text.AsSpan(0, index).Count('\n') + 1;

    [GeneratedRegex(@"^\[([^\]]+)\]")]
    private static partial Regex TomlTable();

    [GeneratedRegex("""^version\s*=\s*["']([^"']+)["']""")]
    private static partial Regex TomlVersion();

    [GeneratedRegex("\"version\"\\s*:")]
    private static partial Regex JsonVersion();

    [GeneratedRegex(@"^#{1,6}\s")]
    private static partial Regex Heading();

    /// <summary>
    /// Reads the version of a <c>package.json</c>, <c>pyproject.toml</c> (<c>[project]</c> or
    /// <c>[tool.poetry]</c>), <c>.csproj</c> or <c>.props</c> file.
    /// </summary>
    /// <param name="file">The manifest's file name; its extension picks the format.</param>
    /// <param name="text">The manifest's content.</param>
    public static ManifestVersion? ReadManifestVersion(string file, string text)
    {
        var name = Path.GetFileName(file).ToLowerInvariant();
        if (name == "package.json")
        {
            try
            {
                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.ValueKind != JsonValueKind.Object
                    || !doc.RootElement.TryGetProperty("version", out var version)
                    || version.ValueKind != JsonValueKind.String)
                {
                    return null;
                }
                var match = JsonVersion().Match(text);
                return new ManifestVersion(version.GetString()!, match.Success ? LineOf(text, match.Index) : 1);
            }
            catch (JsonException)
            {
                return null;
            }
        }
        if (name.EndsWith(".toml", StringComparison.Ordinal))
        {
            var table = "";
            var lines = text.Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i].Trim();
                var header = TomlTable().Match(line);
                if (header.Success)
                {
                    table = header.Groups[1].Value.Trim();
                }
                else if (table is "project" or "tool.poetry" && TomlVersion().Match(line) is { Success: true } match)
                {
                    return new ManifestVersion(match.Groups[1].Value, i + 1);
                }
            }
            return null;
        }
        Match? Tag(string element)
        {
            var match = Regex.Match(text, $@"<{element}>\s*([^<]*?)\s*</{element}>");
            return match.Success ? match : null;
        }
        var found = Tag("Version") ?? Tag("VersionPrefix") ?? Tag("PackageVersion");
        if (found is null || found.Groups[1].Value.Contains("$(", StringComparison.Ordinal))
        {
            return null;
        }
        var value = found.Groups[1].Value;
        var suffix = Tag("VersionSuffix");
        if (Tag("Version") is null && Tag("VersionPrefix") is not null && suffix is not null
            && !suffix.Groups[1].Value.Contains("$(", StringComparison.Ordinal))
        {
            value = $"{value}-{suffix.Groups[1].Value}";
        }
        return new ManifestVersion(value, LineOf(text, found.Index));
    }

    private static readonly string[] ChangelogNames = ["changelog.md", "changes.md", "history.md"];

    /// <summary>The nearest changelog at or above a folder, relative to the root, or null.</summary>
    /// <param name="root">The folder the gates run in.</param>
    /// <param name="dir">The folder to start in, relative to the root (empty for the root).</param>
    public static string? FindChangelog(string root, string dir)
    {
        var current = dir;
        while (true)
        {
            var absolute = Path.Combine(root, current);
            if (Directory.Exists(absolute))
            {
                var hit = Directory.EnumerateFileSystemEntries(absolute)
                    .Select(Path.GetFileName)
                    .Order(StringComparer.Ordinal)
                    .FirstOrDefault(e => ChangelogNames.Contains(e!.ToLowerInvariant()));
                if (hit is not null)
                {
                    return current.Length > 0 ? $"{current}/{hit}" : hit;
                }
            }
            if (current.Length == 0)
            {
                return null;
            }
            var slash = current.LastIndexOf('/');
            current = slash < 0 ? "" : current[..slash];
        }
    }

    /// <summary>The packages to check: the configured ones, or every manifest with a version.</summary>
    /// <param name="ctx">The run's context.</param>
    public static List<PackageConfig> DiscoverPackages(GateContext ctx)
    {
        var configured = ctx.Config.Packages;
        var manifests = configured?.Select(p => p.Manifest).ToList()
            ?? [.. Globs.FindFiles(ctx.Root, ["**/package.json", "**/pyproject.toml", "**/*.csproj", "**/Directory.Build.props"], ctx.Config.Exclude)
                .Where(f => ReadManifestVersion(f, ctx.Read(f)) is not null)];
        return [.. manifests.Select((manifest, i) =>
        {
            var slash = manifest.LastIndexOf('/');
            var dir = slash < 0 ? "" : manifest[..slash];
            var changelog = configured?[i].Changelog is { Length: > 0 } set ? set : FindChangelog(ctx.Root, dir) ?? "";
            return new PackageConfig(manifest, changelog);
        })];
    }

    private static bool HeadingHasVersion(string line, string version) =>
        Regex.IsMatch(line, $@"(^|[^\w.])v?{Regex.Escape(version)}(?![\w-]|\.\d)");

    /// <summary>Runs DOC007 and DOC008.</summary>
    /// <param name="ctx">The run's context.</param>
    public static List<Finding> Run(GateContext ctx)
    {
        var findings = new List<Finding>();
        foreach (var pkg in DiscoverPackages(ctx))
        {
            if (!File.Exists(Path.Combine(ctx.Root, pkg.Manifest)))
            {
                findings.Add(new Finding(pkg.Manifest, 1, 1, "DOC007", $"configured manifest {pkg.Manifest} does not exist"));
                continue;
            }
            var head = ReadManifestVersion(pkg.Manifest, ctx.Read(pkg.Manifest));
            if (head is null)
            {
                continue;
            }
            var hasChangelog = pkg.Changelog.Length > 0 && File.Exists(Path.Combine(ctx.Root, pkg.Changelog));
            if (ctx.Base is not null)
            {
                var old = Git.ShowAtBase(ctx.Root, ctx.Base, pkg.Manifest);
                var before = old is null ? null : ReadManifestVersion(pkg.Manifest, old);
                if (before is not null && before.Version != head.Version && !ctx.Base.Changed.Contains(pkg.Changelog))
                {
                    var change = $"version changed from {before.Version} to {head.Version}";
                    findings.Add(new Finding(pkg.Manifest, head.Line, 1, "DOC007", hasChangelog
                        ? $"{change} but {pkg.Changelog} did not change; add an entry for {head.Version}"
                        : $"{change} but the package has no changelog; add a CHANGELOG.md with an entry for {head.Version}"));
                }
            }
            if (hasChangelog)
            {
                var lines = ctx.Read(pkg.Changelog).Split('\n');
                if (!lines.Any(l => Heading().IsMatch(l) && HeadingHasVersion(l, head.Version)))
                {
                    findings.Add(new Finding(pkg.Changelog, 1, 1, "DOC008",
                        $"no heading for version {head.Version} of {pkg.Manifest}; add one (for example \"## {head.Version}\")"));
                }
            }
        }
        return findings;
    }
}
