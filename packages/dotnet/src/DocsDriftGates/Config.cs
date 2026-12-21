namespace DocsDriftGates;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

/// <summary>A config the gates cannot use; the CLI exits with code 2.</summary>
internal sealed class ConfigException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">What is wrong.</param>
    public ConfigException(string message) : base(message) { }

    /// <summary>Creates the exception.</summary>
    public ConfigException() { }

    /// <summary>Creates the exception.</summary>
    /// <param name="message">What is wrong.</param>
    /// <param name="innerException">The cause.</param>
    public ConfigException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>A package whose version and changelog the changelog gate compares.</summary>
/// <param name="Manifest">The manifest holding the version.</param>
/// <param name="Changelog">The changelog; empty means the nearest one at or above the manifest's folder.</param>
internal sealed record PackageConfig(string Manifest, string Changelog = "");

/// <summary><c>docs-gates.json</c>, shared by the npm, PyPI and NuGet packages.</summary>
internal sealed class GatesConfig
{
    /// <summary>The name of the config file at the root.</summary>
    public const string FileName = "docs-gates.json";

    /// <summary>Markdown files the gates read.</summary>
    public List<string> Docs { get; init; } = ["**/*.md"];

    /// <summary>Files no gate reads; changelogs quote old APIs on purpose.</summary>
    public List<string> Exclude { get; init; } = ["**/CHANGELOG.md"];

    /// <summary>Severity per rule code: <c>error</c>, <c>warn</c> or <c>off</c>.</summary>
    public Dictionary<string, string> Rules { get; init; } = [];

    /// <summary>Seconds a README command block may run.</summary>
    public double CommandsTimeout { get; init; } = 120;

    /// <summary>Shell that runs each block.</summary>
    public string CommandsShell { get; init; } = "bash";

    /// <summary>Docker image to run each block in; empty runs on the host.</summary>
    public string CommandsContainer { get; init; } = "";

    /// <summary>Require every parameter to be documented, even when a doc comment documents none.</summary>
    public bool RequireParams { get; init; }

    /// <summary>Symbol ids (globs over dotted names) the API and drift gates skip.</summary>
    public List<string> ApiExclude { get; init; } = [];

    /// <summary>Names never reported as stale references.</summary>
    public List<string> IgnoreReferences { get; init; } = [];

    /// <summary>
    /// The CODEOWNERS file; empty uses the first of <c>.github/CODEOWNERS</c>, <c>CODEOWNERS</c> and
    /// <c>docs/CODEOWNERS</c>.
    /// </summary>
    public string OwnersFile { get; init; } = "";

    /// <summary>Files (globs) that need no owner in CODEOWNERS.</summary>
    public List<string> OwnersExclude { get; init; } = [];

    /// <summary>Packages for the changelog gate; null discovers every versioned manifest.</summary>
    public List<PackageConfig>? Packages { get; init; }

    /// <summary>C# source files of the public API.</summary>
    public List<string> CSharpSources { get; init; } = ["**/*.cs"];

    /// <summary>C# source files left out of the public API.</summary>
    public List<string> CSharpExclude { get; init; } = [.. DefaultCSharpExclude];

    /// <summary>Assemblies (globs) that C# samples compile against, besides the .NET runtime.</summary>
    public List<string> CSharpReferences { get; init; } = [];

    /// <summary>Whether C# samples get the SDK's implicit <c>global using</c> directives.</summary>
    public bool CSharpImplicitUsings { get; init; } = true;

    /// <summary>The C# files excluded by default: tests, build output and generated code.</summary>
    public static readonly IReadOnlyList<string> DefaultCSharpExclude =
        ["**/*.Tests/**", "**/*.Test/**", "**/tests/**", "**/test/**", "**/*.g.cs", "**/*.Designer.cs"];

    /// <summary>The severity findings of a rule get.</summary>
    /// <param name="code">The rule code.</param>
    public string SeverityOf(string code) =>
        Rules.TryGetValue(code, out var severity) ? severity : DocsDriftGates.Rules.Find(code)?.DefaultSeverity ?? "error";

    /// <summary>Reads <c>docs-gates.json</c> from a folder and fills in the defaults.</summary>
    /// <param name="root">The folder the gates run in.</param>
    public static GatesConfig Load(string root)
    {
        var file = Path.Combine(root, FileName);
        if (!File.Exists(file))
        {
            return Resolve(default, root);
        }
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new ConfigException($"{FileName} must hold a JSON object");
            }
            return Resolve(doc.RootElement.Clone(), root);
        }
        catch (JsonException error)
        {
            throw new ConfigException($"{FileName}: {error.Message}", error);
        }
    }

    private static JsonElement? Get(JsonElement raw, string key) =>
        raw.ValueKind == JsonValueKind.Object && raw.TryGetProperty(key, out var value) ? value : null;

    private static JsonElement Section(JsonElement raw, string key)
    {
        var value = Get(raw, key);
        if (value is null)
        {
            return default;
        }
        if (value.Value.ValueKind != JsonValueKind.Object)
        {
            throw new ConfigException($"{FileName}: \"{key}\" must be an object");
        }
        return value.Value;
    }

    private static List<string> Strings(JsonElement? value, string key, IEnumerable<string> fallback)
    {
        if (value is null)
        {
            return [.. fallback];
        }
        if (value.Value.ValueKind != JsonValueKind.Array || value.Value.EnumerateArray().Any(e => e.ValueKind != JsonValueKind.String))
        {
            throw new ConfigException($"{FileName}: \"{key}\" must be an array of strings");
        }
        return [.. value.Value.EnumerateArray().Select(e => e.GetString()!)];
    }

    private static string String(JsonElement section, string key, string fallback) =>
        Get(section, key) is { ValueKind: JsonValueKind.String } value ? value.GetString()! : fallback;

    /// <summary>Fills in the defaults of a parsed config and checks its types.</summary>
    /// <param name="raw">The parsed file (<c>default</c> for none).</param>
    /// <param name="root">The folder the gates run in.</param>
    public static GatesConfig Resolve(JsonElement raw, string root)
    {
        var rules = new Dictionary<string, string>(StringComparer.Ordinal);
        var ruleSection = Section(raw, "rules");
        if (ruleSection.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in ruleSection.EnumerateObject())
            {
                var rule = DocsDriftGates.Rules.Find(property.Name)
                    ?? throw new ConfigException($"{FileName}: unknown rule \"{property.Name}\" in \"rules\"");
                var value = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : null;
                if (value is not ("error" or "warn" or "off"))
                {
                    throw new ConfigException($"{FileName}: rule \"{property.Name}\" must be \"error\", \"warn\" or \"off\"");
                }
                rules[rule.Code] = value;
            }
        }
        var commands = Section(raw, "commands");
        var api = Section(raw, "api");
        var drift = Section(raw, "drift");
        var owners = Section(raw, "owners");
        var csharp = Section(raw, "csharp");
        var timeout = 120.0;
        if (Get(commands, "timeout") is { } t)
        {
            if (t.ValueKind != JsonValueKind.Number || t.GetDouble() <= 0)
            {
                throw new ConfigException($"{FileName}: \"commands.timeout\" must be a positive number of seconds");
            }
            timeout = t.GetDouble();
        }
        List<PackageConfig>? packages = null;
        if (Get(raw, "packages") is { } list)
        {
            if (list.ValueKind != JsonValueKind.Array)
            {
                throw new ConfigException($"{FileName}: \"packages\" must be an array");
            }
            packages = [];
            foreach (var entry in list.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object || Get(entry, "manifest") is not { ValueKind: JsonValueKind.String } manifest)
                {
                    throw new ConfigException($"{FileName}: each \"packages\" entry needs a \"manifest\" string");
                }
                packages.Add(new PackageConfig(manifest.GetString()!, String(entry, "changelog", "")));
            }
        }
        var defaultSources = Directory.Exists(Path.Combine(root, "src")) ? new[] { "src/**/*.cs" } : ["**/*.cs"];
        return new GatesConfig
        {
            Docs = Strings(Get(raw, "docs"), "docs", ["**/*.md"]),
            Exclude = Strings(Get(raw, "exclude"), "exclude", ["**/CHANGELOG.md"]),
            Rules = rules,
            CommandsTimeout = timeout,
            CommandsShell = String(commands, "shell", "bash"),
            CommandsContainer = String(commands, "container", ""),
            RequireParams = Get(api, "requireParams") is { ValueKind: JsonValueKind.True },
            ApiExclude = Strings(Get(api, "exclude"), "api.exclude", []),
            IgnoreReferences = Strings(Get(drift, "ignoreReferences"), "drift.ignoreReferences", []),
            OwnersFile = String(owners, "file", ""),
            OwnersExclude = Strings(Get(owners, "exclude"), "owners.exclude", []),
            Packages = packages,
            CSharpSources = Strings(Get(csharp, "sources"), "csharp.sources", defaultSources),
            CSharpExclude = Strings(Get(csharp, "exclude"), "csharp.exclude", DefaultCSharpExclude),
            CSharpReferences = Strings(Get(csharp, "references"), "csharp.references", []),
            CSharpImplicitUsings = Get(csharp, "implicitUsings") is not { ValueKind: JsonValueKind.False },
        };
    }
}
