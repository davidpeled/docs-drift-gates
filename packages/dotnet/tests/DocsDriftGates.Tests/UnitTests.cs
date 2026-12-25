namespace DocsDriftGates.Tests;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using DocsDriftGates.Gates;
using DocsDriftGates.Surface;
using Xunit;

public sealed class UnitTests : IDisposable
{
    private readonly List<string> dirs = [];

    public void Dispose()
    {
        foreach (var dir in dirs)
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private string Project(Dictionary<string, string> files)
    {
        var root = Directory.CreateTempSubdirectory("docs-gates-unit-").FullName;
        dirs.Add(root);
        foreach (var (name, text) in files)
        {
            var path = Path.Combine(root, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
        return root;
    }

    private static GatesConfig Config(string json, string root) => GatesConfig.Resolve(JsonDocument.Parse(json).RootElement, root);

    [Fact]
    public void Rules_have_stable_codes_and_match_the_typescript_package()
    {
        Assert.Equal(Enumerable.Range(1, 9).Select(i => $"DOC00{i}"), Rules.All.Select(r => r.Code));
        Assert.Equal(["DOC009"], Rules.All.Where(r => r.DefaultSeverity == "off").Select(r => r.Code));
        Assert.Equal("DOC004", Rules.Find("doc-params-match")?.Code);
        Assert.Equal("doc-params-match", Rules.Find("doc004")?.Name);
        Assert.Null(Rules.Find("nope"));
        var source = File.ReadAllText(Path.Combine(Conformance.Root, "../packages/node/src/rules.ts"));
        foreach (var rule in Rules.All)
        {
            Assert.Contains($"code: \"{rule.Code}\",\n    name: \"{rule.Name}\",\n    gate: \"{rule.Gate}\"", source, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Globs_match_and_walks_skip_build_folders()
    {
        Assert.Matches(Globs.ToRegex("**/*.md"), "README.md");
        Assert.Matches(Globs.ToRegex("**/*.md"), "docs/a/b.md");
        Assert.DoesNotMatch(Globs.ToRegex("docs/*.md"), "docs/a/b.md");
        Assert.Matches(Globs.ToRegex("src/**"), "src/a/b.cs");
        Assert.Matches(Globs.ToRegex("./a?.txt"), "ab.txt");
        Assert.True(Globs.MatchesAny("x.cs", ["**/*.py", "*.cs"]));
        var root = Project(new() { ["a.md"] = "", ["bin/b.md"] = "", ["docs/c.md"] = "", ["docs/CHANGELOG.md"] = "" });
        Assert.Equal(["a.md", "docs/c.md"], Globs.FindFiles(root, ["**/*.md"], ["**/CHANGELOG.md"]));
        Assert.Empty(Globs.FindFiles(Path.Combine(root, "missing"), ["**"]));
    }

    [Fact]
    public void Config_fills_defaults_and_reads_every_key()
    {
        var empty = GatesConfig.Load(Project([]));
        Assert.Equal(["**/*.md"], empty.Docs);
        Assert.Equal(["**/*.cs"], empty.CSharpSources);
        var root = Project(new()
        {
            ["src/x.cs"] = "",
            ["docs-gates.json"] = """
                {
                  "rules": { "doc-params-match": "warn" },
                  "commands": { "timeout": 5, "container": "mcr.microsoft.com/dotnet/sdk:10.0", "shell": "sh" },
                  "api": { "requireParams": true, "exclude": ["Acme.Internal.*"] },
                  "drift": { "ignoreReferences": ["Foo"] },
                  "packages": [{ "manifest": "a.csproj" }, { "manifest": "b/b.csproj", "changelog": "b/H.md" }],
                  "csharp": { "references": ["**/bin/**/Acme.dll"], "implicitUsings": false }
                }
                """,
        });
        var config = GatesConfig.Load(root);
        Assert.Equal("warn", config.SeverityOf("DOC004"));
        Assert.Equal("error", config.SeverityOf("DOC001"));
        Assert.Equal((5.0, "sh", "mcr.microsoft.com/dotnet/sdk:10.0"), (config.CommandsTimeout, config.CommandsShell, config.CommandsContainer));
        Assert.True(config.RequireParams);
        Assert.Equal("b/H.md", config.Packages![1].Changelog);
        Assert.Equal(["src/**/*.cs"], config.CSharpSources);
        Assert.False(config.CSharpImplicitUsings);
    }

    [Theory]
    [InlineData("""{ "rules": { "nope": "error" } }""")]
    [InlineData("""{ "rules": { "DOC001": "loud" } }""")]
    [InlineData("""{ "docs": "README.md" }""")]
    [InlineData("""{ "docs": [1] }""")]
    [InlineData("""{ "commands": [] }""")]
    [InlineData("""{ "commands": { "timeout": -1 } }""")]
    [InlineData("""{ "packages": {} }""")]
    [InlineData("""{ "packages": [{}] }""")]
    [InlineData("""{ "owners": [] }""")]
    [InlineData("""{ "owners": { "exclude": "vendor/**" } }""")]
    public void Config_rejects_bad_values(string json) =>
        Assert.Throws<ConfigException>(() => Config(json, "/nowhere"));

    [Fact]
    public void Config_rejects_bad_files()
    {
        Assert.Throws<ConfigException>(() => GatesConfig.Load(Project(new() { ["docs-gates.json"] = "{oops" })));
        Assert.Throws<ConfigException>(() => GatesConfig.Load(Project(new() { ["docs-gates.json"] = "[]" })));
        Assert.NotNull(new ConfigException());
        Assert.NotNull(new ConfigException("x", new InvalidOperationException()));
    }

    [Fact]
    public void Markdown_parses_fences_markers_and_spans()
    {
        var doc = Markdown.Parse(string.Join("\r\n",
            "Text with `inline` and ``double `tick` code`` and `unclosed",
            "<!-- a comment with `code` -->",
            "<!--",
            "multi-line comment `hidden`",
            "-->",
            "~~~{.python linenums=1 title=\"x\" test}",
            "print(1)",
            "~~~",
            "```",
            "no language",
            "```",
            "<!-- docs-gates: skip -->",
            "",
            "```ts ignore",
            "x",
            "```",
            "<!-- setup ts",
            "const a = 1;",
            "-->",
            "```ts",
            "a;",
            "````",
            "trailing"));
        Assert.Equal(["inline", "double `tick` code"], doc.Spans.Select(s => s.Text));
        Assert.Equal(["python", "", "ts", "ts", "ts"], doc.Blocks.Select(b => b.Lang));
        Assert.Equal("1", doc.Blocks[0].Attrs["linenums"]);
        Assert.Equal("x", doc.Blocks[0].Attrs["title"]);
        Assert.Contains("test", doc.Blocks[0].Flags);
        Assert.True(doc.Blocks[2].Skip);
        Assert.True(doc.Blocks[3].Hidden);
        Assert.Equal("a;", doc.Blocks[4].Code);
        var samples = Markdown.SamplesOf(doc, new HashSet<string> { "ts" });
        Assert.Single(samples);
        Assert.Equal("const a = 1;\n", samples[0].SetupCode);
        Assert.Equal(1, samples[0].SetupLines);
    }

    [Fact]
    public void Command_output_is_normalized_and_matched()
    {
        Assert.Equal("red", CommandsGate.NormalizeOutput("\u001b[31mred\u001b[0m  \r\n\n"));
        Assert.True(CommandsGate.OutputMatches("a\nb\nc", "a\n...\nc", false));
        Assert.True(CommandsGate.OutputMatches("a\nc", "a\n...\nc", false));
        Assert.False(CommandsGate.OutputMatches("a\nb", "a\n...\nc", false));
        Assert.True(CommandsGate.OutputMatches("start\na\nb\nc\nend", "a\n...\nc", true));
        Assert.False(CommandsGate.OutputMatches("start\na\nb\nend", "a\n...\nc", true));
        Assert.False(CommandsGate.OutputMatches("a\nb", "a", false));
        Assert.True(CommandsGate.OutputMatches("x a y", "a", true));
    }

    [Fact]
    public void Commands_report_timeouts_and_missing_shells()
    {
        var root = Project(new() { ["README.md"] = "```bash test timeout=1\nsleep 5\n```\n" });
        Assert.Contains("did not finish within 1s", Runner.Run(root, null, ["commands"]).Findings[0].Message, StringComparison.Ordinal);
        var noShell = Project(new() { ["README.md"] = "```bash test\ntrue\n```\n", ["docs-gates.json"] = """{ "commands": { "shell": "no-such-shell" } }""" });
        Assert.Contains("cannot run no-such-shell", Runner.Run(noShell, null, ["commands"]).Findings[0].Message, StringComparison.Ordinal);
        var noDocker = Runner.Run(noShell, null, ["commands"], "image", Config("""{ "commands": { "shell": "sh" } }""", noShell));
        Assert.Single(noDocker.Findings);
    }

    [Fact]
    public void Manifests_give_their_versions()
    {
        Assert.Equal(new ManifestVersion("1.0.0", 1), ChangelogGate.ReadManifestVersion("package.json", """{"version":"1.0.0"}"""));
        Assert.Null(ChangelogGate.ReadManifestVersion("package.json", "{}"));
        Assert.Null(ChangelogGate.ReadManifestVersion("package.json", "nope"));
        Assert.Equal(new ManifestVersion("2.0.0", 2), ChangelogGate.ReadManifestVersion("pyproject.toml", "[tool.poetry]\nversion = \"2.0.0\"\n"));
        Assert.Null(ChangelogGate.ReadManifestVersion("pyproject.toml", "[tool.other]\nversion = \"2.0.0\"\n"));
        Assert.Equal("1.0.0-rc.1", ChangelogGate.ReadManifestVersion("A.csproj", "<VersionPrefix>1.0.0</VersionPrefix><VersionSuffix>rc.1</VersionSuffix>")?.Version);
        Assert.Equal("3.0.0", ChangelogGate.ReadManifestVersion("A.csproj", "<PackageVersion>3.0.0</PackageVersion>")?.Version);
        Assert.Null(ChangelogGate.ReadManifestVersion("A.csproj", "<Project/>"));
        var root = Project(new() { ["CHANGES.md"] = "", ["a/b/x.txt"] = "" });
        Assert.Equal("CHANGES.md", ChangelogGate.FindChangelog(root, "a/b"));
        Assert.Null(ChangelogGate.FindChangelog(Path.Combine(root, "a"), ""));
        var missing = Project(new() { ["docs-gates.json"] = """{ "packages": [{ "manifest": "missing/A.csproj" }] }""" });
        Assert.Contains("does not exist", Runner.Run(missing, null, ["changelog"]).Findings[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Findings_sort_and_format()
    {
        var findings = Findings.Sort(
        [
            new Finding("b.md", 1, 1, "DOC001", "x"),
            new Finding("a.md", 2, 1, "DOC004", "50% done\nnext") { Severity = "warn" },
            new Finding("a.md", 2, 1, "DOC003", "y"),
        ]);
        Assert.Equal(["DOC003", "DOC004", "DOC001"], findings.Select(f => f.Code));
        Assert.Contains("a.md:2:1: warning DOC004 doc-params-match: 50% done", Findings.Format(findings, "text"), StringComparison.Ordinal);
        Assert.Contains("::warning file=a.md,line=2,col=1,title=DOC004 doc-params-match::50%25 done%0Anext", Findings.Format(findings, "github"), StringComparison.Ordinal);
        using var json = JsonDocument.Parse(Findings.Format(findings, "json"));
        Assert.Equal("public-api-documented", json.RootElement[0].GetProperty("rule").GetString());
    }

    private static ApiDeclaration Decl(string id) => new() { Id = id, Kind = "x", Signature = "", File = "", Line = 1, Column = 1 };

    [Fact]
    public void Surface_model_normalizes_and_resolves()
    {
        Assert.Equal("F(int a, string b)", SurfaceModel.NormalizeSignature("F(\n  int a,\n  string b,\n);"));
        Assert.Equal("Client", SurfaceModel.ToReference("new Client()"));
        Assert.Equal("Client.Connect", SurfaceModel.ToReference("Client#Connect"));
        Assert.Equal("Acme.Client.Connect", SurfaceModel.ToReference("M:Acme.Client.Connect(System.String)"));
        Assert.Equal("List.Add", SurfaceModel.ToReference("List{T}.Add"));
        Assert.Null(SurfaceModel.ToReference("dotnet build"));
        Assert.Null(SurfaceModel.ToReference("README.md"));
        Assert.Null(SurfaceModel.ToReference("App.csproj"));
        var surface = new ApiSurface([Decl("Client.Connect"), Decl("Add")], ["Acme.Billing"], ["Acme.Add"]);
        var head = SurfaceModel.IndexNames(surface);
        Assert.Null(SurfaceModel.StaleReason("Client.Connect", head, null));
        Assert.Contains("has no member", SurfaceModel.StaleReason("Client.Nope", head, null), StringComparison.Ordinal);
        Assert.Contains("has no member", SurfaceModel.StaleReason("Acme.Billing.Nope", head, null), StringComparison.Ordinal);
        // A namespace only counts as a container by its full name; a type counts by every suffix.
        Assert.Null(SurfaceModel.StaleReason("Billing.Nope", head, null));
        var typed = SurfaceModel.IndexNames(new ApiSurface([Decl("Acme.Billing.Invoice"), Decl("Acme.Billing.Invoice.Total")], [], []));
        Assert.Contains("has no member", SurfaceModel.StaleReason("Invoice.Nope", typed, null), StringComparison.Ordinal);
        Assert.Null(SurfaceModel.StaleReason("Billing.Nope", typed, null));
        Assert.Null(SurfaceModel.StaleReason("Acme.Add", head, null));
        Assert.Contains("removed", SurfaceModel.StaleReason("Old", head, SurfaceModel.IndexNames(new ApiSurface([], [], ["Old"]))), StringComparison.Ordinal);
        Assert.Null(SurfaceModel.StaleReason("Unknown", head, null));
        Assert.Equal(["Add"], SurfaceModel.ExcludeIds(surface, ["Client.*"]).Declarations.Select(d => d.Id));
        Assert.Same(surface, SurfaceModel.ExcludeIds(surface, []));
    }

    [Fact]
    public void CSharp_surface_covers_every_member_kind()
    {
        var root = Project(new()
        {
            ["Lib.cs"] = """
                namespace Acme
                {
                    /// <summary>D.</summary>
                    public delegate void Handler(int code);

                    /// <summary>S.</summary>
                    /// <typeparam name="T">T.</typeparam>
                    public partial struct Box<T> where T : struct
                    {
                        /// <summary>E.</summary>
                        public event System.EventHandler? Changed;

                        /// <summary>E2.</summary>
                        public event System.EventHandler Other { add { } remove { } }

                        /// <summary>I.</summary>
                        public int this[int index] => index;

                        /// <summary>C.</summary>
                        public const int Size = 4;

                        /// <summary>F.</summary>
                        public static readonly int Field = 1;

                        /// <summary>P.</summary>
                        public int Value { get; private set; }

                        /// <summary>Op.</summary>
                        public static Box<T> operator +(Box<T> a, Box<T> b) => a;

                        /// <summary>N.</summary>
                        public sealed class Nested { }

                        /// <summary>ND.</summary>
                        public delegate void Inner();

                        /// <summary>Ctor.</summary>
                        /// <param name="value">V.</param>
                        public Box(int value) { Value = value; }

                        /// <summary>Gen.</summary>
                        public U Map<U>(System.Func<T, U> f) where U : class => f(default);
                    }

                    /// <summary>R.</summary>
                    public record struct Pair(int A, int B);
                }
                """,
        });
        var surface = Runner.ExtractSurface(root, GatesConfig.Load(root));
        var kinds = surface.Declarations.ToDictionary(d => d.Id, d => d.Kind);
        Assert.Equal("delegate", kinds["Acme.Handler"]);
        Assert.Equal("struct", kinds["Acme.Box"]);
        Assert.Equal("event", kinds["Acme.Box.Changed"]);
        Assert.Equal("event", kinds["Acme.Box.Other"]);
        Assert.Equal("indexer", kinds["Acme.Box.this[]"]);
        Assert.Equal("field", kinds["Acme.Box.Size"]);
        Assert.Equal("operator", kinds["Acme.Box.operator +"]);
        Assert.Equal("class", kinds["Acme.Box.Nested"]);
        Assert.Equal("delegate", kinds["Acme.Box.Inner"]);
        Assert.Equal("constructor", kinds["Acme.Box.#ctor"]);
        Assert.Equal("record struct", kinds["Acme.Pair"]);
        Assert.Equal("public int Value {get; private set;}", surface.Declarations.Single(d => d.Id == "Acme.Box.Value").Signature);
        Assert.Equal("public const int Size = 4", surface.Declarations.Single(d => d.Id == "Acme.Box.Size").Signature);
        Assert.Equal(["Acme"], surface.Containers);
        Assert.DoesNotContain(ApiGate.Check(new GateContext(root, GatesConfig.Load(root), null), surface), f => f.Code == "DOC003");
        var snapshot = Snapshot.From(surface);
        var text = Snapshot.Serialize(snapshot);
        Assert.EndsWith("]\n", text, StringComparison.Ordinal);
        Assert.Empty(Snapshot.Diff(Snapshot.Parse(text), snapshot));
        Assert.StartsWith("+ ", Snapshot.Diff([], snapshot[..1])[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Require_params_needs_every_parameter_documented()
    {
        var root = Project(new()
        {
            ["Lib.cs"] = "/// <summary>L.</summary>\npublic static class L\n{\n    /// <summary>F.</summary>\n    public static void F(int a) { }\n}\n",
        });
        var config = Config("""{ "api": { "requireParams": true } }""", root);
        Assert.Equal(["DOC004"], Runner.Run(root, null, ["api"], "", config).Findings.Select(f => f.Code));
    }

    [Fact]
    public void Samples_use_configured_references_and_report_setup_errors()
    {
        var root = Project(new()
        {
            ["README.md"] = "<!-- setup csharp\nint broken = \"x\";\n-->\n\n```csharp\nConsole.WriteLine(1);\n```\n",
            ["docs-gates.json"] = """{ "csharp": { "references": ["**/bin/**/DocsDriftGates.dll"], "implicitUsings": false } }""",
        });
        var bin = Path.Combine(root, "bin", "Release");
        Directory.CreateDirectory(bin);
        File.Copy(typeof(Runner).Assembly.Location, Path.Combine(bin, "DocsDriftGates.dll"));
        var messages = Runner.Run(root, null, ["samples"]).Findings.Select(f => f.Message).ToList();
        Assert.Contains(messages, m => m.Contains("(in its setup)", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.Contains("CS0103", StringComparison.Ordinal));
    }

    [Fact]
    public void Codeowners_lines_parse()
    {
        var entries = OwnersGate.Parse("# c\n\n*.md @a @b # docs\r\n\\#x.txt @c\n/gen/\n");
        Assert.Equal(
            ["*.md [@a,@b] 3", "#x.txt [@c] 4", "/gen/ [] 5"],
            entries.Select(e => $"{e.Pattern} [{string.Join(',', e.Owners)}] {e.Line}"));
    }

    [Theory]
    [InlineData("*", "a/b/c.ts", true)]
    [InlineData("*.js", "src/a.js", true)]
    [InlineData("/*.js", "src/a.js", false)]
    [InlineData("/*.js", "a.js", true)]
    [InlineData("docs", "src/docs/a.md", true)]
    [InlineData("docs/", "docs", false)]
    [InlineData("docs/", "x/docs/a.md", true)]
    [InlineData("/docs/", "x/docs/a.md", false)]
    [InlineData("src/docs", "x/src/docs/a.md", false)]
    [InlineData("apps/*", "apps/web/a.ts", true)]
    [InlineData("apps/*.ts", "apps/web/a.ts", false)]
    [InlineData("**/logs", "a/b/logs/x", true)]
    [InlineData("a/**/b.ts", "a/b.ts", true)]
    [InlineData("a/**/b.ts", "a/x/y/b.ts", true)]
    [InlineData("a/**", "a/x/y.ts", true)]
    [InlineData("a/**", "a", false)]
    [InlineData("**", "x/y", true)]
    [InlineData("x***.ts", "x1.ts", true)]
    [InlineData("?.ts", "ab.ts", false)]
    [InlineData("f(1).txt", "f(1).txt", true)]
    [InlineData("/", "a", false)]
    public void Codeowners_patterns_match_like_gitignore(string pattern, string file, bool matches) =>
        Assert.Equal(matches, OwnersGate.Matches(OwnersGate.Compile(pattern), file));

    [Fact]
    public void Owners_gate_is_opt_in_and_lists_the_files_git_sees()
    {
        Assert.Empty(Runner.Run(Project(new() { ["a.txt"] = "" }), null, ["owners"]).Findings);
        var missing = Project(new() { ["docs-gates.json"] = """{ "rules": { "DOC009": "error" }, "owners": { "file": "OWNERS" } }""" });
        var result = Runner.Run(missing, null, ["owners"]);
        Assert.Equal(["OWNERS the CODEOWNERS file OWNERS does not exist"], result.Findings.Select(f => $"{f.File} {f.Message}"));
        Assert.Equal(1, result.Errors);
        var repo = Project(new()
        {
            [".gitignore"] = "*.log\n",
            ["pkg/CODEOWNERS"] = "*.cs @a\n",
            ["pkg/A.cs"] = "",
            ["pkg/b.txt"] = "",
            ["pkg/c.log"] = "",
            ["docs-gates.json"] = "{}",
            ["pkg/docs-gates.json"] = """{ "rules": { "DOC009": "warn" }, "owners": { "exclude": ["docs-gates.json"] } }""",
        });
        Process.Start(new ProcessStartInfo("git", "init -q") { WorkingDirectory = repo })!.WaitForExit();
        result = Runner.Run(Path.Combine(repo, "pkg"), null, ["owners"]);
        Assert.Equal(["CODEOWNERS warn", "b.txt warn"], result.Findings.Select(f => $"{f.File} {f.Severity}"));
        Assert.Equal(0, result.Errors);
    }

    [Fact]
    public void Base_handling_fails_clearly_and_notes_skipped_rules()
    {
        var root = Project([]);
        Process.Start(new ProcessStartInfo("git", "init -q") { WorkingDirectory = root })!.WaitForExit();
        Assert.Throws<ConfigException>(() => Runner.Run(root, "no-such-ref", ["changelog"]));
        Assert.Empty(Runner.Run(root, "no-such-ref", ["samples", "api"]).Findings);
        Assert.Contains("DOC007 need --base", Runner.Run(root, null, ["changelog"]).Notes[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Cli_runs_commands_and_sets_the_exit_code()
    {
        var root = Project(new() { ["README.md"] = "```csharp\nint x = \"no\";\n```\n" });
        int Run(params string[] args)
        {
            using var stdout = new StringWriter();
            using var stderr = new StringWriter();
            LastOut = "";
            var code = Program.Run(args, stdout, stderr);
            LastOut = stdout.ToString();
            LastErr = stderr.ToString();
            return code;
        }
        Environment.SetEnvironmentVariable("GITHUB_BASE_REF", null);
        Environment.SetEnvironmentVariable("DOCS_GATES_BASE", null);
        Assert.Equal(0, Run("--help"));
        Assert.Contains("Usage: docs-gates", LastOut, StringComparison.Ordinal);
        Assert.Equal(0, Run("--version"));
        Assert.Equal(0, Run("list-rules"));
        Assert.Contains("DOC009", LastOut, StringComparison.Ordinal);
        Assert.Equal(0, Run("owners", "--root", root));
        Assert.Contains("DOC009 is off", LastErr, StringComparison.Ordinal);
        Assert.Equal(2, Run("bogus"));
        Assert.Equal(2, Run("check", "--nope", "x"));
        Assert.Equal(2, Run("check", "--root"));
        Assert.Equal(2, Run("check", "--format", "xml"));
        Assert.Equal(1, Run("samples", "--root", root, "--format", "github"));
        Assert.Contains("::error file=README.md,line=2", LastOut, StringComparison.Ordinal);
        Assert.Equal(0, Run("changelog", "--root", root, "--format", "json"));
        Assert.Equal("[]", LastOut.Trim());
        Assert.Equal(0, Run("surface", "--root", root, "--out", "api.json"));
        Assert.Equal(0, Run("surface", "--root", root, "--check", "api.json"));
        File.WriteAllText(Path.Combine(root, "A.cs"), "public class A { }\n");
        Assert.Equal(1, Run("surface", "--root", root, "--check", "api.json"));
        Assert.Equal(0, Run("surface", "--root", root));
        Assert.Contains("\"id\": \"A\"", LastOut, StringComparison.Ordinal);
        Assert.Equal(2, Run("check", "--root", root, "--base", "no-such-ref"));
        Assert.Equal(0, Run("changelog", "--root", root, "--base", ""));
        Environment.SetEnvironmentVariable("DOCS_GATES_BASE", "");
        try
        {
            Assert.Equal(0, Run("changelog", "--root", root));
        }
        finally
        {
            Environment.SetEnvironmentVariable("DOCS_GATES_BASE", null);
        }
    }

    private static string LastOut { get; set; } = "";

    private static string LastErr { get; set; } = "";
}
