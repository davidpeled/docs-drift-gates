# Design

docs-drift-gates is one set of CI gates, implemented three times: as an npm package for TypeScript and JavaScript,
a PyPI package for Python and a .NET tool for C#. Each package checks its own language, and all three agree on
everything else: the rule codes, the config file, the CLI, the Markdown conventions and the output. A polyglot
repository runs all three on the same Markdown and gets one consistent set of findings.

This page is the shared specification. A change to a gate's behavior belongs in all three packages and in the
[conformance cases](../../conformance/README.md), which every package's tests run.

## Gates and rules

| Gate        | Rules          | In `check` | Needs a base           |
| ----------- | -------------- | ---------- | ---------------------- |
| `samples`   | DOC001         | Yes        | No                     |
| `commands`  | DOC002         | No (slow)  | No                     |
| `api`       | DOC003, DOC004 | Yes        | No                     |
| `drift`     | DOC005, DOC006 | Yes        | DOC005, part of DOC006 |
| `changelog` | DOC007, DOC008 | Yes        | DOC007                 |
| `owners`    | DOC009         | When on    | No                     |

Codes are never reused. A rule's name and code are interchangeable in the config.

Every rule is on by default (`error`) except DOC009, which is opt-in: it holds a repository to a policy, every file
owned in CODEOWNERS, rather than keeping docs true, so a repository turns it on with `"rules": { "DOC009": "error" }`.
`check` skips the `owners` gate while DOC009 is off, and `docs-gates owners` says so on stderr.

## CLI

`docs-gates [command] [options]`, the same in all three packages.

| Command      | Does                                                                         |
| ------------ | ---------------------------------------------------------------------------- |
| `check`      | The default: `samples`, `api`, `drift`, `changelog` and `owners`             |
| `samples`    | DOC001                                                                       |
| `commands`   | DOC002                                                                       |
| `api`        | DOC003, DOC004                                                               |
| `drift`      | DOC005, DOC006                                                               |
| `changelog`  | DOC007, DOC008                                                               |
| `owners`     | DOC009                                                                       |
| `surface`    | Prints the public API as JSON; `--out` writes a snapshot, `--check` compares |
| `list-rules` | Lists the rules                                                              |

Options: `--root <dir>`, `--base <ref>`, `--format text|json|github`, `--container <image>`, `--out <file>`,
`--check <file>`, `-v`, `-h`.

Exit codes: 0 when there are no errors, 1 when there are, 2 for a usage or config problem. Warnings never fail a
run.

The base defaults to `$DOCS_GATES_BASE`, then to `origin/$GITHUB_BASE_REF` on a GitHub pull request. Without one,
the rules that need it are skipped with a note on stderr, so `docs-gates check` works the same locally and in CI.

Output formats:

- `text`: `file:line:column: severity CODE name: message`, one per line.
- `json`: an array of `{ file, line, column, code, rule, severity, message }`.
- `github`: workflow commands (`::error file=...,line=...`), which GitHub shows as annotations on the diff.

## Config

`docs-gates.json` at the root, read by all three packages. The npm package also reads a `docsGates` key in
`package.json`, and the PyPI package a `[tool.docs-gates]` table in `pyproject.toml`. Every key is optional; see
[configuration](../configuration.md).

## Markdown

All three packages parse Markdown the same way, with a small line-based parser instead of a Markdown library, so
they agree on every line number and have no runtime dependencies.

- A fence is three or more backticks or tildes, at any indentation (the indentation is stripped from the code).
  It closes with a fence of the same character, at least as long.
- The info string is a language word, then flags (`test`, `skip`, `setup`, `output`, `contains`) and
  `key=value` attributes (`exit=1`, `timeout=30`, `cwd=dir`).
- `<!-- skip -->` or `<!-- docs-gates: skip -->` on its own line skips the next block.
- `<!-- setup <lang>` ... `-->` is hidden setup code; a block with the `setup` flag is visible setup code. Setup
  accumulates per language family and is prepended to every later block of that family in the file.
- Inline code spans are collected outside fences and HTML comments, for DOC006.

## Public surface

Each package builds a surface: a list of declarations, each with a dotted `id`, a `kind`, a normalized
`signature`, its `doc`, its location, whether it `requiresDoc`, its parameter names, the parameter names its doc
documents, whether it `inheritsDoc`, and the symbol references in its doc. A surface also lists `containers`
(modules, namespaces) and `aliases` (re-exports).

- TypeScript: the compiler's checker, from the exports of the entry points.
- Python: the standard library `ast` module, from the modules under `python.roots`.
- C#: Roslyn syntax trees only (no compilation), from `csharp.sources`.

Signatures are compared after a purely syntactic normalization: whitespace collapsed, spaces inside brackets and
trailing commas removed. A reformatted signature is not a change; a renamed parameter or a new type is.

`docs-gates surface --out api.json` writes the surface as a snapshot, and `--check api.json` fails when the
public API differs from it. Commit the snapshot to review API changes in pull requests the way api-extractor
reports are reviewed.

## Comparing with the base

DOC005 and DOC007 compare the head with the merge base of `--base` and `HEAD`. Only the `drift` and `changelog`
gates resolve it: `samples`, `commands` and `api` ignore `--base`, so they run in a shallow checkout even when
`GITHUB_BASE_REF` is set.

1. `git merge-base <base> HEAD`.
2. Changed files: `git diff --name-only <merge-base>`, plus untracked files, so the gates also work before a
   commit.
3. For DOC005 and DOC006, the base's surface is built from `git archive <merge-base>` extracted to a temporary
   folder, with the same config, so nothing in the working tree is touched.

## Changelogs

Every `package.json`, `pyproject.toml`, `*.csproj` and `Directory.Build.props` with a literal version is a package,
unless the config lists `packages`. Its changelog is the nearest `CHANGELOG.md`, `CHANGES.md` or `HISTORY.md` (any
case) at or above the manifest's folder. A version heading matches when the version appears in a heading as a
whole token: `1.4.0` matches `## [1.4.0] - 2026-12-01` and `## v1.4.0`, but not `## 1.4.0-beta.1`.

## Code owners

DOC009 reads the first of `.github/CODEOWNERS`, `CODEOWNERS` and `docs/CODEOWNERS` under the root (GitHub's
order), or `owners.file`. The files it checks are `git ls-files --cached --others --exclude-standard` that exist
as files, so ignored files need no owner; outside a git repository it walks the root like the other gates.

Patterns are matched with gitignore rules, as GitHub does: a pattern with a `/` other than a trailing one is
anchored at the root, one without matches at any depth; `*` and `?` stay within a segment; `**/`, `/**/` and a
trailing `/**` cross segments, and any other `**` is a `*`; a trailing `/` matches folders only; a pattern matches
a file when it matches the file's path or the path of a folder the file is in. The last matching line wins, and a
line without owners leaves its files unowned. Each file without an owner is one finding at line 1, column 1.

## Decisions

- **Three native packages, not one tool.** Each ecosystem installs its own tools: `npm`, `pip`/`uv` and
  `dotnet tool`. A native package also uses the language's own compiler for samples, which no cross-language tool
  can do faithfully.
- **No runtime dependencies.** TypeScript is an optional peer dependency of the npm package (the project's own
  copy is used), mypy an optional extra of the PyPI package, and the .NET tool carries Roslyn.
- **`commands` is not in `check`.** Running README commands is slow and can need network and Docker, so it runs
  on its own: nightly, and on pull requests that touch docs or build files.
- **Syntax-only surfaces for Python and C#.** Building the surface without importing modules or compiling
  projects keeps the gates fast and safe on untrusted pull requests, and lets the base surface come from
  `git archive` without a build.
- **DOC009 is opt-in.** Code ownership is a team policy, not a property of the docs, and many repositories have
  no CODEOWNERS file at all. Turning it on by default would fail them on upgrade.
- **Names over symbols for DOC006.** References are resolved by name against the surface, not by a compiler, so
  the same rule works on Markdown pages, which no compiler sees.
