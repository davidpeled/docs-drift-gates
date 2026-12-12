namespace DocsDriftGates.Gates;

using System.Collections.Generic;
using System.Linq;
using DocsDriftGates.Surface;

/// <summary>DOC003 public-api-documented and DOC004 doc-params-match.</summary>
internal static class ApiGate
{
    private static IEnumerable<Finding> CheckParams(ApiDeclaration decl, bool requireParams)
    {
        if (decl.Params is null || decl.InheritsDoc || (decl.DocParams.Count == 0 && (!requireParams || decl.Doc is null)))
        {
            yield break;
        }
        var named = decl.Params.OfType<string>().ToList();
        var slack = decl.Params.Count - named.Count;
        var documented = new HashSet<string>();
        foreach (var param in decl.DocParams)
        {
            if (!documented.Add(param.Name) || named.Contains(param.Name))
            {
                continue;
            }
            if (slack > 0)
            {
                slack--;
                continue;
            }
            var list = named.Count > 0 ? string.Join(", ", named) : "none";
            yield return new Finding(decl.File, param.Line, 1, "DOC004",
                $"the doc comment of `{decl.Id}` documents parameter `{param.Name}`, which the signature does not have (parameters: {list})");
        }
        foreach (var name in named.Where(n => !documented.Contains(n)))
        {
            yield return new Finding(decl.File, decl.Line, decl.Column, "DOC004",
                $"parameter `{name}` of `{decl.Id}` is not documented in its doc comment");
        }
    }

    /// <summary>Runs DOC003 and DOC004 over a surface.</summary>
    /// <param name="ctx">The run's context.</param>
    /// <param name="surface">The public API.</param>
    public static List<Finding> Check(GateContext ctx, ApiSurface surface)
    {
        var findings = new List<Finding>();
        var documentedIds = surface.Declarations.Where(d => d.Doc is not null).Select(d => d.Id).ToHashSet();
        foreach (var decl in surface.Declarations)
        {
            if (decl.RequiresDoc && decl.Doc is null && !documentedIds.Contains(decl.Id))
            {
                findings.Add(new Finding(decl.File, decl.Line, decl.Column, "DOC003",
                    $"exported {decl.Kind} `{decl.Id}` has no doc comment; document it, or make it internal if it is not public API"));
            }
            findings.AddRange(CheckParams(decl, ctx.Config.RequireParams));
        }
        return findings;
    }
}
