namespace DocsDriftGates;

using System.Collections.Generic;
using System.IO;
using System.Linq;
using DocsDriftGates.Gates;
using DocsDriftGates.Surface;

/// <summary>What a run found.</summary>
/// <param name="Findings">Every finding that is not turned off, sorted, each with its severity.</param>
/// <param name="Notes">Notes about checks that did not run.</param>
internal sealed record RunResult(List<Finding> Findings, List<string> Notes)
{
    /// <summary>How many findings are errors. A run passes when this is 0.</summary>
    public int Errors => Findings.Count(f => f.Severity == "error");
}

/// <summary>Runs the gates.</summary>
internal static class Runner
{
    /// <summary>
    /// The gates <c>docs-gates check</c> runs: all but <c>commands</c>, which is slow. <c>owners</c> runs only when
    /// DOC009 is turned on in the config.
    /// </summary>
    public static readonly IReadOnlyList<string> DefaultGates = ["samples", "api", "drift", "changelog", "owners"];

    /// <summary>Extracts the C# public API of a project, as the API and drift gates see it.</summary>
    /// <param name="root">The project folder.</param>
    /// <param name="config">The config.</param>
    public static ApiSurface ExtractSurface(string root, GatesConfig config) =>
        SurfaceModel.ExcludeIds(CSharpSurface.Extract(root, config), config.ApiExclude);

    /// <summary>Runs the gates and returns their findings.</summary>
    /// <param name="root">The folder to check.</param>
    /// <param name="baseRef">A ref to compare with, or null.</param>
    /// <param name="gates">The gates to run.</param>
    /// <param name="container">Docker image for the commands gate; empty uses the config.</param>
    /// <param name="config">A config to use instead of reading <c>docs-gates.json</c>.</param>
    public static RunResult Run(string root, string? baseRef, IReadOnlyCollection<string> gates, string container = "", GatesConfig? config = null)
    {
        root = Path.GetFullPath(root);
        config ??= GatesConfig.Load(root);
        // Only drift and changelog compare with the base: the other gates run without its history.
        var usesBase = gates.Contains("drift") || gates.Contains("changelog");
        var baseInfo = baseRef is null || !usesBase ? null : Git.ResolveBase(root, baseRef);
        var ctx = new GateContext(root, config, baseInfo);
        var findings = new List<Finding>();
        ApiSurface? head = null;
        ApiSurface HeadSurface() => head ??= ExtractSurface(root, config);
        if (gates.Contains("samples"))
        {
            findings.AddRange(SamplesGate.Run(ctx));
        }
        if (gates.Contains("commands"))
        {
            findings.AddRange(CommandsGate.Run(ctx, container));
        }
        if (gates.Contains("api"))
        {
            findings.AddRange(ApiGate.Check(ctx, HeadSurface()));
        }
        if (gates.Contains("drift"))
        {
            var baseSurface = baseInfo is null ? null : Git.WithBaseTree(baseInfo, dir => ExtractSurface(dir, config));
            if (baseSurface is not null)
            {
                findings.AddRange(DriftGate.CheckSignatureChanges(ctx, HeadSurface(), baseSurface));
            }
            findings.AddRange(DriftGate.CheckStaleReferences(ctx, HeadSurface(), baseSurface));
        }
        if (gates.Contains("changelog"))
        {
            findings.AddRange(ChangelogGate.Run(ctx));
        }
        if (gates.Contains("owners") && config.SeverityOf("DOC009") != "off")
        {
            findings.AddRange(OwnersGate.Run(ctx));
        }
        var notes = new List<string>();
        if (baseInfo is null)
        {
            var need = Rules.All.Where(r => r.NeedsBase && gates.Contains(r.Gate)).Select(r => r.Code).ToList();
            if (need.Count > 0)
            {
                notes.Add($"{string.Join(" and ", need)} need --base <ref>; skipped");
            }
        }
        var kept = findings
            .Select(f => f with { Severity = config.SeverityOf(f.Code) })
            .Where(f => f.Severity != "off");
        return new RunResult(Findings.Sort(kept), notes);
    }
}
