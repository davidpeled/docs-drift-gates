namespace DocsDriftGates;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

/// <summary>One problem a gate found. Paths are relative to the root, with <c>/</c> separators.</summary>
/// <param name="File">The file the problem is in.</param>
/// <param name="Line">1-based line.</param>
/// <param name="Column">1-based column.</param>
/// <param name="Code">Rule code, such as <c>DOC003</c>.</param>
/// <param name="Message">What is wrong and how to fix it.</param>
internal sealed record Finding(string File, int Line, int Column, string Code, string Message)
{
    /// <summary><c>error</c> or <c>warn</c>, set when the findings are resolved against the config.</summary>
    public string Severity { get; init; } = "error";
}

/// <summary>Sorting and output formats.</summary>
internal static class Findings
{
    /// <summary>Sorts by file, line, column and code, the same order as the other packages.</summary>
    /// <param name="findings">The findings to sort.</param>
    public static List<Finding> Sort(IEnumerable<Finding> findings) =>
        [.. findings
            .OrderBy(f => f.File, StringComparer.Ordinal)
            .ThenBy(f => f.Line)
            .ThenBy(f => f.Column)
            .ThenBy(f => f.Code, StringComparer.Ordinal)];

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>Formats findings as <c>text</c>, <c>json</c> or <c>github</c> (workflow annotations).</summary>
    /// <param name="findings">The findings.</param>
    /// <param name="format">The output format.</param>
    public static string Format(IReadOnlyList<Finding> findings, string format)
    {
        string RuleName(string code) => Rules.Find(code)?.Name ?? "";
        if (format == "json")
        {
            var rows = findings.Select(f => new Dictionary<string, object>
            {
                ["file"] = f.File,
                ["line"] = f.Line,
                ["column"] = f.Column,
                ["code"] = f.Code,
                ["message"] = f.Message,
                ["severity"] = f.Severity,
                ["rule"] = RuleName(f.Code) is { Length: > 0 } name ? name : f.Code,
            });
            return JsonSerializer.Serialize(rows, JsonOptions);
        }
        return string.Join("\n", findings.Select(f =>
        {
            var severity = f.Severity == "warn" ? "warning" : "error";
            if (format == "github")
            {
                var message = f.Message.Replace("%", "%25", StringComparison.Ordinal)
                    .Replace("\r", "%0D", StringComparison.Ordinal)
                    .Replace("\n", "%0A", StringComparison.Ordinal);
                return $"::{severity} file={f.File},line={f.Line},col={f.Column},title={f.Code} {RuleName(f.Code)}::{message}";
            }
            return $"{f.File}:{f.Line}:{f.Column}: {severity} {f.Code} {RuleName(f.Code)}: {f.Message}";
        }));
    }
}
