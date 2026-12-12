namespace DocsDriftGates.Gates;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using DocsDriftGates.Surface;

/// <summary>DOC005 signature-change-documented and DOC006 no-stale-doc-references.</summary>
internal static class DriftGate
{
    private sealed class Grouped(string signature, string doc, ApiDeclaration decl)
    {
        public string Signature { get; set; } = signature;

        public string Doc { get; set; } = doc;

        public ApiDeclaration Decl { get; } = decl;
    }

    private static Dictionary<string, Grouped> ById(ApiSurface surface)
    {
        var map = new Dictionary<string, Grouped>(StringComparer.Ordinal);
        foreach (var decl in surface.Declarations)
        {
            if (map.TryGetValue(decl.Id, out var entry))
            {
                entry.Signature += $"\n{decl.Signature}";
                entry.Doc += $"\n{decl.Doc}";
            }
            else
            {
                map[decl.Id] = new Grouped(decl.Signature, decl.Doc ?? "", decl);
            }
        }
        return map;
    }

    private static bool Mentions(string text, string name) =>
        Regex.IsMatch(text, $@"(^|[^\w$]){Regex.Escape(name)}([^\w$]|$)", RegexOptions.Multiline);

    /// <summary>DOC005: a changed signature needs a changed doc comment or a changed docs page naming it.</summary>
    /// <param name="ctx">The run's context.</param>
    /// <param name="head">The surface now.</param>
    /// <param name="baseSurface">The surface at the base.</param>
    public static List<Finding> CheckSignatureChanges(GateContext ctx, ApiSurface head, ApiSurface baseSurface)
    {
        if (ctx.Base is null)
        {
            return [];
        }
        var changedDocs = ctx.Docs.Where(ctx.Base.Changed.Contains).Select(ctx.Read).ToList();
        var before = ById(baseSurface);
        var findings = new List<Finding>();
        foreach (var (id, now) in ById(head))
        {
            if (!before.TryGetValue(id, out var old) || old.Signature == now.Signature || old.Doc != now.Doc)
            {
                continue;
            }
            var name = id[(id.LastIndexOf('.') + 1)..];
            if (changedDocs.Any(text => Mentions(text, name)))
            {
                continue;
            }
            findings.Add(new Finding(now.Decl.File, now.Decl.Line, now.Decl.Column, "DOC005",
                $"the signature of `{id}` changed (was `{old.Signature.Replace("\n", " | ", StringComparison.Ordinal)}`) but neither its doc comment nor a docs page that mentions `{name}` changed"));
        }
        return findings;
    }

    /// <summary>DOC006 over the Markdown files' inline code and the doc comments' links.</summary>
    /// <param name="ctx">The run's context.</param>
    /// <param name="head">The surface now.</param>
    /// <param name="baseSurface">The surface at the base, or null.</param>
    public static List<Finding> CheckStaleReferences(GateContext ctx, ApiSurface head, ApiSurface? baseSurface)
    {
        var headIndex = SurfaceModel.IndexNames(head);
        var baseIndex = baseSurface is null ? null : SurfaceModel.IndexNames(baseSurface);
        var ignored = ctx.Config.IgnoreReferences.ToHashSet(StringComparer.Ordinal);
        var findings = new List<Finding>();
        void Check(string text, string file, int line, int column, string where)
        {
            var reference = SurfaceModel.ToReference(text);
            if (reference is null || ignored.Contains(reference))
            {
                return;
            }
            if (SurfaceModel.StaleReason(reference, headIndex, baseIndex) is { } reason)
            {
                findings.Add(new Finding(file, line, column, "DOC006", $"{where} references {reason}"));
            }
        }
        if (head.Declarations.Count > 0 || head.Containers.Count > 0)
        {
            foreach (var file in ctx.Docs)
            {
                foreach (var span in ctx.Markdown(file).Spans)
                {
                    Check(span.Text, file, span.Line, span.Column, "this page");
                }
            }
        }
        foreach (var decl in head.Declarations)
        {
            foreach (var reference in decl.References)
            {
                Check(reference.Name, decl.File, reference.Line, reference.Column, $"the doc comment of `{decl.Id}`");
            }
        }
        return findings;
    }
}
