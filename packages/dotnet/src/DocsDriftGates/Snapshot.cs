namespace DocsDriftGates;

using System.Collections.Generic;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using DocsDriftGates.Surface;

/// <summary>One snapshot entry.</summary>
/// <param name="Id">Dotted id.</param>
/// <param name="Kind">Declaration kind.</param>
/// <param name="Signature">Normalized signature.</param>
/// <param name="Documented">Whether it has a doc comment.</param>
internal sealed record SnapshotEntry(string Id, string Kind, string Signature, bool Documented);

/// <summary>API snapshot files, in the same format as the npm and PyPI packages.</summary>
internal static class Snapshot
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>The snapshot of a surface: one entry per declaration, without file positions.</summary>
    /// <param name="surface">The surface.</param>
    public static List<SnapshotEntry> From(ApiSurface surface) =>
        [.. surface.Declarations.Select(d => new SnapshotEntry(d.Id, d.Kind, d.Signature, d.Doc is not null))];

    /// <summary>Serializes a snapshot as two-space JSON with a final newline.</summary>
    /// <param name="entries">The snapshot.</param>
    public static string Serialize(List<SnapshotEntry> entries) =>
        JsonSerializer.Serialize(entries, Options).Replace("\r\n", "\n", System.StringComparison.Ordinal) + "\n";

    /// <summary>Reads a snapshot file's content.</summary>
    /// <param name="json">The file content.</param>
    public static List<SnapshotEntry> Parse(string json) => JsonSerializer.Deserialize<List<SnapshotEntry>>(json, Options) ?? [];

    /// <summary>The lines that differ between two snapshots, as <c>- old</c> and <c>+ new</c> lines.</summary>
    /// <param name="expected">The committed snapshot.</param>
    /// <param name="actual">The snapshot now.</param>
    public static List<string> Diff(List<SnapshotEntry> expected, List<SnapshotEntry> actual)
    {
        static string Key(SnapshotEntry e) => $"{e.Kind} {e.Id}: {e.Signature}{(e.Documented ? "" : " (undocumented)")}";
        var before = expected.Select(Key).ToList();
        var after = actual.Select(Key).ToList();
        return [.. before.Where(k => !after.Contains(k)).Select(k => $"- {k}"), .. after.Where(k => !before.Contains(k)).Select(k => $"+ {k}")];
    }
}
