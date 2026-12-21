namespace DocsDriftGates;

using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>One rule: its stable code, its name and the gate that runs it.</summary>
/// <param name="Code">Stable code, <c>DOC001</c> to <c>DOC009</c>. Codes are never reused.</param>
/// <param name="Name">Kebab-case name, the same in every language.</param>
/// <param name="Gate">The gate that runs the rule.</param>
/// <param name="NeedsBase">Whether the rule needs a base commit (<c>--base</c>).</param>
/// <param name="Description">One line on what the rule checks.</param>
/// <param name="DefaultSeverity">The severity when <c>rules</c> in the config sets none: <c>off</c> for opt-in rules.</param>
internal sealed record Rule(string Code, string Name, string Gate, bool NeedsBase, string Description, string DefaultSeverity = "error");

/// <summary>The rules, shared in code and name with the npm and PyPI packages.</summary>
internal static class Rules
{
    /// <summary>Every rule, in code order.</summary>
    public static readonly IReadOnlyList<Rule> All =
    [
        new("DOC001", "code-sample-compiles", "samples", false, "Fenced code samples in Markdown compile or type-check."),
        new("DOC002", "readme-command-runs", "commands", false, "Shell blocks tagged `test` exit with the expected code and print the expected output."),
        new("DOC003", "public-api-documented", "api", false, "Every exported symbol has a doc comment."),
        new("DOC004", "doc-params-match", "api", false, "Parameter names in a doc comment match the signature."),
        new("DOC005", "signature-change-documented", "drift", true, "A changed public signature comes with a change to its doc comment or to a docs page."),
        new("DOC006", "no-stale-doc-references", "drift", false, "Docs and doc comments do not reference symbols that no longer exist."),
        new("DOC007", "version-bump-has-changelog", "changelog", true, "A package whose version changes also changes its changelog."),
        new("DOC008", "changelog-has-version", "changelog", false, "A package's changelog has a heading for its current version."),
        new("DOC009", "codeowners-coverage", "owners", false, "Every file has an owner in CODEOWNERS (off by default).", "off"),
    ];

    /// <summary>Looks up a rule by code (<c>DOC003</c>) or name (<c>public-api-documented</c>).</summary>
    /// <param name="codeOrName">The code, in any case, or the name.</param>
    public static Rule? Find(string codeOrName)
    {
        var key = codeOrName.Trim();
        return All.FirstOrDefault(r =>
            string.Equals(r.Code, key, StringComparison.OrdinalIgnoreCase) || r.Name == key);
    }
}
