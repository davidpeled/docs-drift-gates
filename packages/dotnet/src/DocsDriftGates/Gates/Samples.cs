namespace DocsDriftGates.Gates;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>DOC001 code-sample-compiles for C# blocks, compiled in memory with Roslyn.</summary>
internal static partial class SamplesGate
{
    /// <summary>Block languages this package compiles.</summary>
    public static readonly IReadOnlySet<string> Languages = new HashSet<string>(StringComparer.Ordinal) { "cs", "csharp", "c#" };

    /// <summary>The SDK's implicit usings for console apps and libraries.</summary>
    public static readonly IReadOnlyList<string> ImplicitUsings =
        ["System", "System.Collections.Generic", "System.IO", "System.Linq", "System.Net.Http", "System.Threading", "System.Threading.Tasks"];

    [GeneratedRegex(@"^\s*(global\s+)?using\s+(static\s+)?[\w.]+(\s*=\s*[\w.<>, ]+)?\s*;\s*$")]
    private static partial Regex UsingDirective();

    private static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.Preview);

    /// <summary>The .NET runtime's managed assemblies, the references every sample compiles against.</summary>
    private static List<MetadataReference> RuntimeReferences()
    {
        var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        var trusted = (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? "").Split(Path.PathSeparator);
        return [.. trusted
            .Where(p => p.Length > 0 && string.Equals(Path.GetDirectoryName(p), runtimeDir, StringComparison.Ordinal))
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))];
    }

    /// <summary>
    /// Moves <c>using</c> directives to a first line, so setup code and the block can both have them,
    /// and blanks them where they were so line numbers stay put.
    /// </summary>
    /// <param name="source">Setup code and block.</param>
    public static string HoistUsings(string source)
    {
        var lines = source.Split('\n');
        var usings = new List<string>();
        for (var i = 0; i < lines.Length; i++)
        {
            if (UsingDirective().IsMatch(lines[i]))
            {
                usings.Add(lines[i].Trim());
                lines[i] = "";
            }
        }
        return string.Join(" ", usings) + "\n" + string.Join("\n", lines);
    }

    /// <summary>Runs DOC001 for <c>cs</c>, <c>csharp</c> and <c>c#</c> blocks.</summary>
    /// <param name="ctx">The run's context.</param>
    public static List<Finding> Run(GateContext ctx)
    {
        var samples = ctx.Docs.SelectMany(file => Markdown.SamplesOf(ctx.Markdown(file), Languages).Select(s => (file, s))).ToList();
        if (samples.Count == 0)
        {
            return [];
        }
        var references = RuntimeReferences();
        foreach (var dll in ctx.Config.CSharpReferences.SelectMany(g => FindReferences(ctx.Root, g)).Distinct(StringComparer.Ordinal))
        {
            references.Add(MetadataReference.CreateFromFile(dll));
        }
        var globalUsings = ctx.Config.CSharpImplicitUsings
            ? CSharpSyntaxTree.ParseText(string.Concat(ImplicitUsings.Select(u => $"global using {u};\n")), ParseOptions)
            : null;
        var findings = new List<Finding>();
        foreach (var (file, sample) in samples)
        {
            var tree = CSharpSyntaxTree.ParseText(HoistUsings(sample.SetupCode + sample.Block.Code), ParseOptions, "sample.cs");
            var hasStatements = tree.GetCompilationUnitRoot().Members.OfType<GlobalStatementSyntax>().Any();
            var options = new CSharpCompilationOptions(hasStatements ? OutputKind.ConsoleApplication : OutputKind.DynamicallyLinkedLibrary)
                .WithNullableContextOptions(NullableContextOptions.Enable);
            var trees = globalUsings is null ? new[] { tree } : [globalUsings, tree];
            var compilation = CSharpCompilation.Create("DocsGatesSample", trees, references, options);
            foreach (var diagnostic in compilation.GetDiagnostics())
            {
                if (diagnostic.Severity != DiagnosticSeverity.Error || diagnostic.Location.SourceTree != tree)
                {
                    continue;
                }
                var position = diagnostic.Location.GetLineSpan().StartLinePosition;
                var inBlock = position.Line - 1 - sample.SetupLines;
                findings.Add(new Finding(
                    file,
                    sample.Block.Line + Math.Max(0, inBlock),
                    inBlock >= 0 ? position.Character + 1 : 1,
                    "DOC001",
                    $"{sample.Block.Lang} sample does not compile{(inBlock < 0 ? " (in its setup)" : "")}: {diagnostic.Id} {diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture)}"));
            }
        }
        return findings;
    }

    /// <summary>The assemblies matching a <c>csharp.references</c> glob, build output folders included.</summary>
    private static IEnumerable<string> FindReferences(string root, string glob)
    {
        var regex = Globs.ToRegex(glob);
        return Directory.EnumerateFiles(root, "*.dll", SearchOption.AllDirectories)
            .Where(path => regex.IsMatch(Path.GetRelativePath(root, path).Replace('\\', '/')))
            .Order(StringComparer.Ordinal);
    }
}
