namespace DocsDriftGates.Surface;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

/// <summary>A name a doc comment links to (<c>&lt;see cref="..."/&gt;</c>).</summary>
/// <param name="Name">The dotted name, without parameters or generics.</param>
/// <param name="Line">1-based line.</param>
/// <param name="Column">1-based column.</param>
internal sealed record DocReference(string Name, int Line, int Column);

/// <summary>A parameter name a doc comment documents (<c>&lt;param name="..."&gt;</c>).</summary>
/// <param name="Name">The documented name.</param>
/// <param name="Line">1-based line of the tag.</param>
internal sealed record DocParam(string Name, int Line);

/// <summary>One declaration of the public API. Overloads and partial parts share an id.</summary>
internal sealed class ApiDeclaration
{
    /// <summary>Dotted name, such as <c>Acme.Billing.Invoice.Total</c>.</summary>
    public required string Id { get; init; }

    /// <summary><c>class</c>, <c>method</c>, <c>property</c>, <c>constructor</c>, ...</summary>
    public required string Kind { get; init; }

    /// <summary>The signature without body, attributes or doc comment, normalized.</summary>
    public required string Signature { get; init; }

    /// <summary>The doc comment, whitespace collapsed; null when there is none.</summary>
    public string? Doc { get; init; }

    /// <summary>File relative to the root.</summary>
    public required string File { get; init; }

    /// <summary>1-based line of the declaration's name.</summary>
    public required int Line { get; init; }

    /// <summary>1-based column of the declaration's name.</summary>
    public required int Column { get; init; }

    /// <summary>Whether DOC003 requires a doc comment.</summary>
    public bool RequiresDoc { get; init; } = true;

    /// <summary>Parameter names of the signature; null for non-callables.</summary>
    public IReadOnlyList<string?>? Params { get; init; }

    /// <summary>Parameter names the doc comment documents.</summary>
    public IReadOnlyList<DocParam> DocParams { get; init; } = [];

    /// <summary>True for <c>&lt;inheritdoc/&gt;</c>: parameters are not checked.</summary>
    public bool InheritsDoc { get; init; }

    /// <summary>Names the doc comment links to.</summary>
    public IReadOnlyList<DocReference> References { get; init; } = [];
}

/// <summary>The public API of a codebase.</summary>
/// <param name="Declarations">Every declaration, sorted by id.</param>
/// <param name="Containers">Ids of namespaces, which hold members but are not declarations.</param>
/// <param name="Aliases">Extra ids that name a declaration under another path.</param>
internal sealed record ApiSurface(List<ApiDeclaration> Declarations, List<string> Containers, List<string> Aliases);

/// <summary>The names a surface defines, and the names that hold members.</summary>
/// <param name="Names">Every dot-suffix of every id and alias.</param>
/// <param name="Containers">
/// Names that hold members: every dot-suffix of a parent that is itself a declaration or alias (a type), and the
/// full id of any other parent or container (a namespace). Namespaces only count by their full name, so prose such
/// as <c>config.timeout</c> is not read as a member of a namespace ending in <c>config</c>.
/// </param>
internal sealed record NameIndex(HashSet<string> Names, HashSet<string> Containers);

/// <summary>Language-neutral helpers over a surface, the same as in the npm and PyPI packages.</summary>
internal static partial class SurfaceModel
{
    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    /// <summary>A file name such as <c>README.md</c> or <c>App.csproj</c>, which looks like a dotted name but is not a symbol.</summary>
    [GeneratedRegex(@"\.(md|markdown|json|jsonc|ts|tsx|mts|cts|js|jsx|mjs|cjs|py|pyi|toml|cfg|ini|cs|csproj|fsproj|vbproj|props|targets|sln|slnx|yml|yaml|xml|html|css|txt|lock|sh|ps1|dll|exe|nupkg|whl)$", RegexOptions.IgnoreCase)]
    private static partial Regex FileName();

    [GeneratedRegex(@"([(\[<{]) ")]
    private static partial Regex AfterOpen();

    [GeneratedRegex(@" ([)\]>},])")]
    private static partial Regex BeforeClose();

    [GeneratedRegex(@",([)\]>}])")]
    private static partial Regex TrailingComma();

    [GeneratedRegex(@"[;,]\s*$")]
    private static partial Regex TrailingPunctuation();

    [GeneratedRegex(@"^[A-Za-z_$][\w$]*(\.[A-Za-z_$][\w$]*)*$")]
    private static partial Regex DottedName();

    /// <summary>Normalizes a signature so formatting changes do not count as changes.</summary>
    /// <param name="text">The declaration's text without body and doc comment.</param>
    public static string NormalizeSignature(string text)
    {
        var result = Whitespace().Replace(text, " ");
        result = AfterOpen().Replace(result, "$1");
        result = BeforeClose().Replace(result, "$1");
        result = TrailingComma().Replace(result, "$1");
        result = TrailingPunctuation().Replace(result, "");
        return result.Trim();
    }

    /// <summary>Collapses the whitespace of a doc comment.</summary>
    /// <param name="text">The doc comment.</param>
    public static string NormalizeDoc(string text) => Whitespace().Replace(text, " ").Trim();

    /// <summary>Every dot-suffix of a dotted name: <c>a.b.c</c> gives <c>a.b.c</c>, <c>b.c</c> and <c>c</c>.</summary>
    /// <param name="dotted">The name.</param>
    public static IEnumerable<string> Suffixes(string dotted)
    {
        var parts = dotted.Split('.');
        return Enumerable.Range(0, parts.Length).Select(i => string.Join('.', parts[i..]));
    }

    /// <summary>Builds the name index of a surface.</summary>
    /// <param name="surface">The surface.</param>
    public static NameIndex IndexNames(ApiSurface surface)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var containers = new HashSet<string>(StringComparer.Ordinal);
        var declared = new HashSet<string>(surface.Declarations.Select(d => d.Id).Concat(surface.Aliases), StringComparer.Ordinal);
        foreach (var id in declared.Concat(surface.Containers))
        {
            names.UnionWith(Suffixes(id));
            var parts = id.Split('.');
            for (var i = 1; i < parts.Length; i++)
            {
                var parent = string.Join('.', parts[..i]);
                if (declared.Contains(parent))
                {
                    containers.UnionWith(Suffixes(parent));
                }
                else
                {
                    containers.Add(parent);
                }
            }
        }
        containers.UnionWith(surface.Containers);
        return new NameIndex(names, containers);
    }

    /// <summary>
    /// Turns inline code or a doc link into a dotted reference: <c>Client.Connect()</c>, <c>new Client()</c>,
    /// <c>M:Acme.Client.Connect(System.String)</c> and <c>List{T}.Add</c> give <c>Client.Connect</c>,
    /// <c>Client</c>, <c>Acme.Client.Connect</c> and <c>List.Add</c>.
    /// </summary>
    /// <param name="text">The span or link text.</param>
    /// <returns>The reference, or null when the text is not a plain name, or is a file name (<c>App.csproj</c>).</returns>
    public static string? ToReference(string text)
    {
        if (FileName().IsMatch(text.Trim()))
        {
            return null;
        }
        var cleaned = Regex.Replace(text.Trim(), @"^new\s+", "");
        cleaned = Regex.Replace(cleaned, "^[TMPFEN]:", "").Replace('#', '.');
        cleaned = Regex.Replace(cleaned, @"(\{[^{}]*\}|<[^<>]*>)", "");
        cleaned = Regex.Replace(cleaned, @"\([^()]*\)$", "");
        cleaned = Regex.Replace(cleaned, ";$", "");
        return DottedName().IsMatch(cleaned) ? cleaned : null;
    }

    /// <summary>Why a reference is stale, or null when it is fine.</summary>
    /// <param name="reference">The dotted reference.</param>
    /// <param name="head">Names now.</param>
    /// <param name="baseIndex">Names at the base, when there is one.</param>
    public static string? StaleReason(string reference, NameIndex head, NameIndex? baseIndex)
    {
        if (head.Names.Contains(reference))
        {
            return null;
        }
        var dot = reference.LastIndexOf('.');
        if (dot > 0 && head.Containers.Contains(reference[..dot]))
        {
            return $"`{reference}`: `{reference[..dot]}` has no member `{reference[(dot + 1)..]}`";
        }
        return baseIndex is not null && baseIndex.Names.Contains(reference)
            ? $"`{reference}` was removed or renamed in this change"
            : null;
    }

    /// <summary>Drops declarations whose id matches one of the globs (over dotted ids).</summary>
    /// <param name="surface">The surface.</param>
    /// <param name="exclude">Globs such as <c>Acme.Internal.*</c>.</param>
    public static ApiSurface ExcludeIds(ApiSurface surface, IReadOnlyList<string> exclude)
    {
        if (exclude.Count == 0)
        {
            return surface;
        }
        var globs = exclude.Select(g => g.Replace('.', '/')).ToList();
        bool Keep(string id) => !Globs.MatchesAny(id.Replace('.', '/'), globs);
        return new ApiSurface(
            [.. surface.Declarations.Where(d => Keep(d.Id))],
            [.. surface.Containers.Where(Keep)],
            [.. surface.Aliases.Where(Keep)]);
    }
}
