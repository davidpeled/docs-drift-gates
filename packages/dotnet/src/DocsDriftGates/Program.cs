namespace DocsDriftGates;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

/// <summary>The <c>docs-gates</c> command.</summary>
internal static class Program
{
    private const string Help = """
        Usage: docs-gates <command> [options]

        Commands:
          check        Run the samples, api, drift, changelog and owners gates (the default)
          samples      DOC001: C# code blocks in Markdown compile
          commands     DOC002: shell blocks tagged `test` run and print what they should (slow)
          api          DOC003, DOC004: public types and members have XML docs whose <param> tags match
          drift        DOC005, DOC006: docs follow signature changes, no stale references
          changelog    DOC007, DOC008: a version bump changes the changelog, which lists the version
          owners       DOC009: every file has an owner in CODEOWNERS (off unless the config turns it on)
          surface      Print the public API as JSON; --out writes a snapshot, --check compares with one
          list-rules   List the rules

        Options:
          --root <dir>       Folder to check (default: current directory)
          --base <ref>       Compare with this ref, e.g. origin/main (default: $DOCS_GATES_BASE, or
                             origin/$GITHUB_BASE_REF on a GitHub pull request)
          --format <format>  text (default), json or github (workflow annotations)
          --container <img>  commands: run each block in a fresh Docker container of this image
          --out <file>       surface: write the snapshot to this file
          --check <file>     surface: fail when the API differs from this snapshot
          -v, --version      Print the version
          -h, --help         Print this help

        """;

    private static readonly HashSet<string> Commands = new(StringComparer.Ordinal)
    {
        "check", "samples", "commands", "api", "drift", "changelog", "owners", "surface", "list-rules",
    };

    /// <summary>Runs the CLI.</summary>
    /// <param name="args">The arguments.</param>
    /// <returns>0 when no error was found, 1 when one was, 2 for a usage or config problem.</returns>
    public static int Main(string[] args) => Run(args, Console.Out, Console.Error);

    /// <summary>Runs the CLI with the given output streams.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="stdout">Where findings go.</param>
    /// <param name="stderr">Where notes and the summary go.</param>
    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        var positionals = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg is "-h" or "--help")
            {
                stdout.Write(Help);
                return 0;
            }
            if (arg is "-v" or "--version")
            {
                var version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
                stdout.WriteLine(version.Split('+')[0]);
                return 0;
            }
            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                if (i + 1 >= args.Length)
                {
                    stderr.WriteLine($"docs-gates: {arg} needs a value");
                    return 2;
                }
                options[arg[2..]] = args[++i];
            }
            else
            {
                positionals.Add(arg);
            }
        }
        var command = positionals.Count > 0 ? positionals[0] : "check";
        var known = new[] { "root", "base", "format", "container", "out", "check" };
        if (!Commands.Contains(command) || positionals.Count > 1 || options.Keys.Any(k => !known.Contains(k)))
        {
            stderr.Write($"docs-gates: unknown command or option \"{string.Join(' ', args)}\"\n\n{Help}");
            return 2;
        }
        var format = options.GetValueOrDefault("format", "text");
        if (format is not ("text" or "json" or "github"))
        {
            stderr.WriteLine("docs-gates: --format must be text, json or github");
            return 2;
        }
        var root = Path.GetFullPath(options.GetValueOrDefault("root", "."));
        try
        {
            if (command == "list-rules")
            {
                foreach (var rule in Rules.All)
                {
                    stdout.WriteLine($"{rule.Code}  {rule.Name,-28} {rule.Gate,-10} {rule.Description}");
                }
                return 0;
            }
            if (command == "surface")
            {
                return Surface(root, options.GetValueOrDefault("out"), options.GetValueOrDefault("check"), stdout, stderr);
            }
            // An empty value counts as unset: CI sets DOCS_GATES_BASE="" when there is no base commit.
            var baseRef = NonEmpty(options.GetValueOrDefault("base"))
                ?? NonEmpty(Environment.GetEnvironmentVariable("DOCS_GATES_BASE"))
                ?? (NonEmpty(Environment.GetEnvironmentVariable("GITHUB_BASE_REF")) is { } pr ? $"origin/{pr}" : null);
            IReadOnlyList<string> gates = command == "check" ? Runner.DefaultGates : [command];
            var result = Runner.Run(root, baseRef, [.. gates], options.GetValueOrDefault("container", ""));
            if (command == "owners" && GatesConfig.Load(root).SeverityOf("DOC009") == "off")
            {
                result.Notes.Add("DOC009 is off; turn it on with \"rules\": { \"DOC009\": \"error\" } in docs-gates.json");
            }
            if (result.Findings.Count > 0)
            {
                stdout.WriteLine(Findings.Format(result.Findings, format));
            }
            else if (format == "json")
            {
                stdout.WriteLine("[]");
            }
            foreach (var note in result.Notes)
            {
                stderr.WriteLine($"docs-gates: {note}");
            }
            stderr.WriteLine($"docs-gates: {string.Join(", ", gates)}: {result.Errors} error(s), {result.Findings.Count - result.Errors} warning(s)");
            return result.Errors > 0 ? 1 : 0;
        }
        catch (Exception error) when (error is ConfigException or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            stderr.WriteLine($"docs-gates: {error.Message}");
            return 2;
        }
    }

    private static int Surface(string root, string? outFile, string? checkFile, TextWriter stdout, TextWriter stderr)
    {
        var snapshot = DocsDriftGates.Snapshot.From(Runner.ExtractSurface(root, GatesConfig.Load(root)));
        if (checkFile is not null)
        {
            var file = Path.Combine(root, checkFile);
            var expected = File.Exists(file) ? DocsDriftGates.Snapshot.Parse(File.ReadAllText(file)) : [];
            var diff = DocsDriftGates.Snapshot.Diff(expected, snapshot);
            if (diff.Count > 0)
            {
                stderr.WriteLine($"docs-gates: the public API differs from {checkFile}:\n{string.Join("\n", diff)}\nRun `docs-gates surface --out {checkFile}` and commit it.");
                return 1;
            }
            stderr.WriteLine($"docs-gates: the public API matches {checkFile}");
            return 0;
        }
        var text = DocsDriftGates.Snapshot.Serialize(snapshot);
        if (outFile is not null)
        {
            File.WriteAllText(Path.Combine(root, outFile), text);
        }
        else
        {
            stdout.Write(text);
        }
        return 0;
    }

    private static string? NonEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
