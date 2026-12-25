import { execFileSync, spawnSync } from "node:child_process";
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import path from "node:path";
import { afterEach, describe, expect, it } from "vitest";
import { ConfigError, loadConfig, resolveConfig } from "../src/config.ts";
import { formatFindings, sortFindings, type Finding } from "../src/findings.ts";
import { normalizeOutput, outputMatches } from "../src/gates/commands.ts";
import { findChangelog, readManifestVersion } from "../src/gates/changelog.ts";
import {
  compileOwnersPattern,
  ownersPatternMatches,
  parseCodeowners,
} from "../src/gates/owners.ts";
import { findFiles, globToRegExp, matchesAny } from "../src/glob.ts";
import { RULES, extractSurface, findRule, parseMarkdown, runGates } from "../src/index.ts";
import { samplesOf } from "../src/markdown.ts";
import { diffSnapshots, serializeSnapshot, toSnapshot } from "../src/snapshot.ts";
import {
  excludeIds,
  indexNames,
  normalizeSignature,
  staleReason,
  toReference,
} from "../src/surface/model.ts";

const dirs: string[] = [];
const project = (files: Record<string, string>): string => {
  const root = mkdtempSync(path.join(tmpdir(), "docs-gates-unit-"));
  dirs.push(root);
  for (const [file, text] of Object.entries(files)) {
    mkdirSync(path.dirname(path.join(root, file)), { recursive: true });
    writeFileSync(path.join(root, file), text);
  }
  return root;
};
afterEach(() => {
  for (const dir of dirs.splice(0)) rmSync(dir, { recursive: true, force: true });
});

describe("rules", () => {
  it("lists nine rules with stable codes", () => {
    expect(RULES.map((r) => r.code)).toEqual([
      "DOC001",
      "DOC002",
      "DOC003",
      "DOC004",
      "DOC005",
      "DOC006",
      "DOC007",
      "DOC008",
      "DOC009",
    ]);
    expect(RULES.filter((r) => r.defaultSeverity === "off").map((r) => r.code)).toEqual(["DOC009"]);
    expect(findRule("doc-params-match")?.code).toBe("DOC004");
    expect(findRule("doc004")?.name).toBe("doc-params-match");
    expect(findRule("nope")).toBeUndefined();
  });
});

describe("glob", () => {
  it("matches ** across segments and * within one", () => {
    expect(globToRegExp("**/*.md").test("README.md")).toBe(true);
    expect(globToRegExp("**/*.md").test("docs/a/b.md")).toBe(true);
    expect(globToRegExp("docs/*.md").test("docs/a/b.md")).toBe(false);
    expect(globToRegExp("src/**").test("src/a/b.ts")).toBe(true);
    expect(globToRegExp("./a?.txt").test("ab.txt")).toBe(true);
    expect(matchesAny("x.cs", ["**/*.py", "*.cs"])).toBe(true);
  });
  it("skips dependency and build folders", () => {
    const root = project({
      "a.md": "",
      "node_modules/b.md": "",
      "docs/c.md": "",
      "docs/CHANGELOG.md": "",
    });
    expect(findFiles(root, ["**/*.md"], ["**/CHANGELOG.md"])).toEqual(["a.md", "docs/c.md"]);
  });
});

describe("config", () => {
  it("fills in defaults", () => {
    const config = loadConfig(project({}));
    expect(config.docs).toEqual(["**/*.md"]);
    expect(config.commands.timeout).toBe(120);
    expect(config.typescript.entry).toEqual([]);
  });
  it("reads docs-gates.json and package.json#docsGates", () => {
    const fromFile = loadConfig(
      project({
        "docs-gates.json": JSON.stringify({
          rules: { "doc-params-match": "warn" },
          commands: { timeout: 5, container: "node:24", shell: "sh" },
          api: { requireParams: true, exclude: ["internal.*"] },
          drift: { ignoreReferences: ["foo"] },
          packages: [
            { manifest: "package.json" },
            { manifest: "x/package.json", changelog: "x/HISTORY.md" },
          ],
          typescript: {
            entry: ["lib/index.ts"],
            tsconfig: "tsconfig.build.json",
            compilerOptions: { strict: true },
          },
        }),
        "src/index.ts": "",
        "tsconfig.json": "{}",
      }),
    );
    expect(fromFile.rules).toEqual({ DOC004: "warn" });
    expect(fromFile.commands).toEqual({ timeout: 5, shell: "sh", container: "node:24" });
    expect(fromFile.packages?.[1]?.changelog).toBe("x/HISTORY.md");
    expect(fromFile.typescript.tsconfig).toBe("tsconfig.build.json");
    const fromPackage = loadConfig(
      project({
        "package.json": JSON.stringify({ docsGates: { docs: ["README.md"] } }),
        "src/index.ts": "",
      }),
    );
    expect(fromPackage.docs).toEqual(["README.md"]);
    expect(fromPackage.typescript.entry).toEqual(["src/index.ts"]);
    expect(loadConfig(project({ "package.json": "{oops" })).docs).toEqual(["**/*.md"]);
  });
  it("rejects bad configs", () => {
    expect(() => loadConfig(project({ "docs-gates.json": "{oops" }))).toThrow(ConfigError);
    expect(() => loadConfig(project({ "docs-gates.json": "[]" }))).toThrow(/JSON object/);
    const bad: Record<string, unknown>[] = [
      { rules: { nope: "error" } },
      { rules: { DOC001: "loud" } },
      { docs: "README.md" },
      { commands: [] },
      { commands: { timeout: -1 } },
      { packages: {} },
      { packages: [{}] },
      { owners: [] },
      { owners: { exclude: "vendor/**" } },
    ];
    for (const raw of bad) expect(() => resolveConfig(raw, "/nowhere")).toThrow(ConfigError);
  });
});

describe("markdown", () => {
  it("parses fences, info strings, markers and spans", () => {
    const doc = parseMarkdown(
      [
        "Text with `inline` and ``double `tick` code`` and `unclosed",
        "<!-- a comment with `code` -->",
        "<!--",
        "multi-line comment `hidden`",
        "-->",
        "~~~{.python linenums=1 test}",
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
        "trailing",
      ].join("\r\n"),
    );
    expect(doc.spans.map((s) => s.text)).toEqual(["inline", "double `tick` code"]);
    expect(doc.blocks.map((b) => b.lang)).toEqual(["python", "", "ts", "ts", "ts"]);
    expect(doc.blocks[0]!.attrs.get("linenums")).toBe("1");
    expect(doc.blocks[0]!.flags.has("test")).toBe(true);
    expect(doc.blocks[2]!.skip).toBe(true);
    expect(doc.blocks[3]!.hidden).toBe(true);
    expect(doc.blocks[4]!.code).toBe("a;");
    const samples = samplesOf(doc, new Set(["ts"]));
    expect(samples).toHaveLength(1);
    expect(samples[0]!.setup).toBe("const a = 1;\n");
    expect(samples[0]!.setupLines).toBe(1);
  });
});

describe("commands output", () => {
  it("normalizes and matches", () => {
    expect(normalizeOutput("\u001b[31mred\u001b[0m  \r\n\n")).toBe("red");
    expect(outputMatches("a\nb\nc", "a\n...\nc", false)).toBe(true);
    expect(outputMatches("a\nc", "a\n...\nc", false)).toBe(true);
    expect(outputMatches("a\nb", "a\n...\nc", false)).toBe(false);
    expect(outputMatches("a\nb", "a", false)).toBe(false);
    expect(outputMatches("x a y", "a", true)).toBe(true);
    expect(outputMatches("start\na\nb\nc\nend", "a\n...\nc", true)).toBe(true);
    expect(outputMatches("start\na\nb\nend", "a\n...\nc", true)).toBe(false);
  });
  it("reports timeouts and missing shells", () => {
    const root = project({
      "README.md": "```bash test timeout=1\nsleep 5\n```\n",
      "docs-gates.json": "{}",
    });
    const timedOut = runGates({ root, gates: ["commands"] });
    expect(timedOut.findings[0]?.message).toMatch(/did not finish within 1s/);
    const noShell = project({
      "README.md": "```bash test\ntrue\n```\n",
      "docs-gates.json": '{"commands":{"shell":"no-such-shell"}}',
    });
    expect(runGates({ root: noShell, gates: ["commands"] }).findings[0]?.message).toMatch(
      /cannot run no-such-shell/,
    );
  });
});

describe("changelog helpers", () => {
  it("reads versions from every manifest format", () => {
    expect(readManifestVersion("package.json", '{"version":"1.0.0"}')).toEqual({
      version: "1.0.0",
      line: 1,
    });
    expect(readManifestVersion("package.json", "{}")).toBeUndefined();
    expect(readManifestVersion("package.json", "nope")).toBeUndefined();
    expect(readManifestVersion("pyproject.toml", '[tool.poetry]\nversion = "2.0.0"\n')).toEqual({
      version: "2.0.0",
      line: 2,
    });
    expect(
      readManifestVersion("pyproject.toml", '[tool.other]\nversion = "2.0.0"\n'),
    ).toBeUndefined();
    expect(
      readManifestVersion(
        "A.csproj",
        "<VersionPrefix>1.0.0</VersionPrefix><VersionSuffix>rc.1</VersionSuffix>",
      )?.version,
    ).toBe("1.0.0-rc.1");
    expect(readManifestVersion("A.csproj", "<PackageVersion>3.0.0</PackageVersion>")?.version).toBe(
      "3.0.0",
    );
    expect(readManifestVersion("A.csproj", "<Project/>")).toBeUndefined();
  });
  it("finds the nearest changelog", () => {
    const root = project({ "CHANGES.md": "", "a/b/x.txt": "" });
    expect(findChangelog(root, "a/b")).toBe("CHANGES.md");
    expect(findChangelog(project({}), "")).toBeUndefined();
  });
  it("reports a configured manifest that does not exist", () => {
    const root = project({
      "docs-gates.json": '{"packages":[{"manifest":"missing/package.json"}]}',
    });
    expect(runGates({ root, gates: ["changelog"] }).findings[0]?.message).toMatch(/does not exist/);
  });
});

describe("findings", () => {
  const findings: Finding[] = [
    { file: "b.md", line: 1, column: 1, code: "DOC001", message: "x", severity: "error" },
    {
      file: "a.md",
      line: 2,
      column: 1,
      code: "DOC004",
      message: "50% done\nnext",
      severity: "warn",
    },
    { file: "a.md", line: 2, column: 1, code: "DOC003", message: "y" },
  ];
  it("sorts and formats", () => {
    const sorted = sortFindings([...findings]);
    expect(sorted.map((f) => f.code)).toEqual(["DOC003", "DOC004", "DOC001"]);
    expect(formatFindings(sorted, "text")).toContain(
      "a.md:2:1: warning DOC004 doc-params-match: 50% done",
    );
    expect(formatFindings(sorted, "github")).toContain(
      "::warning file=a.md,line=2,col=1,title=DOC004 doc-params-match::50%25 done%0Anext",
    );
    const parsed = JSON.parse(formatFindings(sorted, "json")) as { rule: string }[];
    expect(parsed[0]?.rule).toBe("public-api-documented");
  });
});

describe("surface model", () => {
  it("normalizes signatures and references", () => {
    expect(normalizeSignature("f(\n  a: number,\n  b: string,\n): void;")).toBe(
      "f(a: number, b: string): void",
    );
    expect(toReference("new Client()")).toBe("Client");
    expect(toReference("Client#connect")).toBe("Client.connect");
    expect(toReference("M:Acme.Client.Connect(System.String)")).toBe("Acme.Client.Connect");
    expect(toReference("List<T>.add")).toBe("List.add");
    expect(toReference("npm install")).toBeUndefined();
  });
  it("finds stale references", () => {
    const surface = {
      declarations: [{ id: "Client.connect" }, { id: "add" }].map((d) => ({
        ...d,
        kind: "x",
        signature: "",
        file: "",
        line: 1,
        column: 1,
        requiresDoc: true,
        docParams: [],
        inheritsDoc: false,
        references: [],
      })),
      containers: ["acme.billing"],
      aliases: ["acme.add"],
    };
    const head = indexNames(surface);
    expect(toReference("README.md")).toBeUndefined();
    expect(toReference("App.csproj")).toBeUndefined();
    expect(staleReason("Client.connect", head)).toBeUndefined();
    expect(staleReason("Client.nope", head)).toMatch(/has no member/);
    expect(staleReason("acme.billing.nope", head)).toMatch(/has no member/);
    // A module only counts as a container by its full name, so prose such as `billing.nope` is left alone.
    expect(staleReason("billing.nope", head)).toBeUndefined();
    expect(staleReason("acme.add", head)).toBeUndefined();
    expect(staleReason("old", head, indexNames({ ...surface, aliases: ["old"] }))).toMatch(
      /removed/,
    );
    expect(staleReason("unknown", head)).toBeUndefined();
    expect(excludeIds(surface, ["Client.*"]).declarations.map((d) => d.id)).toEqual(["add"]);
    expect(excludeIds(surface, [])).toBe(surface);
  });
});

describe("surface snapshot", () => {
  it("serializes and diffs", () => {
    const root = project({
      "src/index.ts":
        "/** A. */\nexport const a = 1;\nexport type B = string;\n/** N. */\nexport namespace N { export const x = 1; }\n/** F. */\nexport const f = (x: number): number => x;\n/** D. */\nexport default class Thing {}\n",
      "package.json": '{"type":"module"}',
    });
    const snapshot = toSnapshot(extractSurface(root));
    expect(snapshot.map((e) => `${e.kind} ${e.id}`)).toEqual([
      "type B",
      "namespace N",
      "class Thing",
      "variable a",
      "function f",
    ]);
    expect(serializeSnapshot(snapshot).endsWith("]\n")).toBe(true);
    expect(diffSnapshots(snapshot, snapshot)).toEqual([]);
    expect(diffSnapshots([], snapshot.slice(0, 1))[0]).toMatch(/^\+ /);
    expect(snapshot.find((e) => e.id === "Thing")?.kind).toBe("class");
    expect(snapshot.find((e) => e.id === "f")?.signature).toBe("const f = (x: number): number =>");
    expect(snapshot.find((e) => e.id === "B")?.documented).toBe(false);
  });
  it("is empty without entry points", () => {
    expect(extractSurface(project({})).declarations).toEqual([]);
  });
});

describe("owners", () => {
  const owns = (pattern: string, file: string): boolean =>
    ownersPatternMatches(compileOwnersPattern(pattern), file);
  it("parses CODEOWNERS lines", () => {
    expect(parseCodeowners("# c\n\n*.md @a @b # docs\r\n\\#x.txt @c\n/gen/\n")).toEqual([
      { pattern: "*.md", owners: ["@a", "@b"], line: 3 },
      { pattern: "#x.txt", owners: ["@c"], line: 4 },
      { pattern: "/gen/", owners: [], line: 5 },
    ]);
  });
  it("matches patterns like gitignore", () => {
    expect(owns("*", "a/b/c.ts")).toBe(true);
    expect(owns("*.js", "src/a.js")).toBe(true);
    expect(owns("/*.js", "src/a.js")).toBe(false);
    expect(owns("/*.js", "a.js")).toBe(true);
    expect(owns("docs", "src/docs/a.md")).toBe(true);
    expect(owns("docs/", "docs")).toBe(false);
    expect(owns("docs/", "x/docs/a.md")).toBe(true);
    expect(owns("/docs/", "x/docs/a.md")).toBe(false);
    expect(owns("src/docs", "x/src/docs/a.md")).toBe(false);
    expect(owns("apps/*", "apps/web/a.ts")).toBe(true);
    expect(owns("apps/*.ts", "apps/web/a.ts")).toBe(false);
    expect(owns("**/logs", "a/b/logs/x")).toBe(true);
    expect(owns("a/**/b.ts", "a/b.ts")).toBe(true);
    expect(owns("a/**/b.ts", "a/x/y/b.ts")).toBe(true);
    expect(owns("a/**", "a/x/y.ts")).toBe(true);
    expect(owns("a/**", "a")).toBe(false);
    expect(owns("**", "x/y")).toBe(true);
    expect(owns("x***.ts", "x1.ts")).toBe(true);
    expect(owns("?.ts", "ab.ts")).toBe(false);
    expect(owns("f(1).txt", "f(1).txt")).toBe(true);
    expect(owns("/", "a")).toBe(false);
  });
  it("is off unless the config turns it on", () => {
    expect(runGates({ root: project({ "a.txt": "" }), gates: ["owners"] }).findings).toEqual([]);
  });
  it("reports a configured CODEOWNERS file that does not exist", () => {
    const root = project({
      "docs-gates.json": JSON.stringify({
        rules: { DOC009: "error" },
        owners: { file: "OWNERS" },
      }),
    });
    const { findings, errors } = runGates({ root, gates: ["owners"] });
    expect(findings.map((f) => `${f.file} ${f.message}`)).toEqual([
      "OWNERS the CODEOWNERS file OWNERS does not exist",
    ]);
    expect(errors).toBe(1);
  });
  it("lists the files git sees, from a sub-folder too", () => {
    const root = project({
      ".gitignore": "*.log\n",
      "pkg/CODEOWNERS": "*.ts @a\n",
      "pkg/a.ts": "",
      "pkg/b.txt": "",
      "pkg/c.log": "",
      "docs-gates.json": "{}",
    });
    writeFileSync(
      path.join(root, "pkg/docs-gates.json"),
      JSON.stringify({ rules: { DOC009: "warn" }, owners: { exclude: ["docs-gates.json"] } }),
    );
    execFileSync("git", ["init", "-q"], { cwd: root });
    const { findings, errors } = runGates({ root: path.join(root, "pkg"), gates: ["owners"] });
    expect(findings.map((f) => `${f.file} ${f.severity}`)).toEqual([
      "CODEOWNERS warn",
      "b.txt warn",
    ]);
    expect(errors).toBe(0);
  });
});

describe("base handling", () => {
  it("fails clearly for an unknown base ref", () => {
    const root = project({ "README.md": "" });
    execFileSync("git", ["init", "-q"], { cwd: root });
    expect(() => runGates({ root, base: "no-such-ref", gates: ["changelog"] })).toThrow(
      /merge base/,
    );
  });
  it("resolves the base only for the gates that use it", () => {
    const root = project({ "README.md": "" });
    execFileSync("git", ["init", "-q"], { cwd: root });
    expect(runGates({ root, base: "no-such-ref", gates: ["samples", "api"] }).findings).toEqual([]);
  });
  it("notes the rules a missing base skips", () => {
    expect(runGates({ root: project({}), gates: ["changelog"] }).notes[0]).toMatch(
      /DOC007 need --base/,
    );
  });
});

describe("cli", () => {
  const cli = path.resolve(import.meta.dirname, "../dist/cli.js");
  // Without a base, whatever CI sets (GITHUB_BASE_REF on a pull request) does not leak into the runs.
  const run = (args: string[], cwd: string) =>
    spawnSync(process.execPath, [cli, ...args], {
      cwd,
      encoding: "utf8",
      env: { ...process.env, GITHUB_BASE_REF: "", DOCS_GATES_BASE: "" },
    });
  it("runs commands and sets the exit code", () => {
    const root = project({
      "README.md": "```ts\nconst x: string = 1;\n```\n",
      "package.json": "{}",
    });
    expect(run(["--help"], root).stdout).toContain("Usage: docs-gates");
    expect(run(["--version"], root).stdout).toMatch(/^\d+\.\d+\.\d+/);
    expect(run(["list-rules"], root).stdout).toContain("DOC009");
    expect(run(["owners"], root).stderr).toContain("DOC009 is off");
    expect(run(["bogus"], root).status).toBe(2);
    expect(run(["check", "--format", "xml"], root).status).toBe(2);
    const failing = run(["samples", "--format", "github"], root);
    expect(failing.status).toBe(1);
    expect(failing.stdout).toContain("::error file=README.md,line=2");
    expect(run(["changelog", "--format", "json"], root).stdout.trim()).toBe("[]");
    expect(run(["surface", "--out", "api.json"], root).status).toBe(0);
    expect(run(["surface", "--check", "api.json"], root).status).toBe(0);
    expect(run(["surface"], root).stdout.trim()).toBe("[]");
    writeFileSync(path.join(root, "docs-gates.json"), "{bad");
    expect(run(["check"], root).status).toBe(2);
  });
  it("treats an empty base as unset", () => {
    const root = project({ "README.md": "" });
    const runWith = (args: string[], base: string) =>
      spawnSync(process.execPath, [cli, ...args], {
        cwd: root,
        encoding: "utf8",
        env: { ...process.env, GITHUB_BASE_REF: "", DOCS_GATES_BASE: base },
      });
    expect(runWith(["changelog"], "").status).toBe(0);
    expect(runWith(["changelog", "--base", ""], "no-such-ref").status).toBe(2);
  });
});
