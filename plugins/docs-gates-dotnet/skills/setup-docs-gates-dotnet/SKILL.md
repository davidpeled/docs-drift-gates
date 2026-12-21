---
name: setup-docs-gates-dotnet
description: Add the DocsDriftGates .NET tool to a C# repository so CI fails when C# code samples in Markdown stop compiling, README commands break, public types and members lack XML doc comments or have stale param tags, docs miss a signature change, or a version bump in a .csproj has no changelog entry. Use when the user wants to gate docs, README examples, XML docs or changelogs in a .NET solution.
argument-hint: "[error|warn]"
---

# Set up DocsDriftGates for C#

[`DocsDriftGates`](https://www.nuget.org/packages/DocsDriftGates) is a .NET tool, `docs-gates`, with nine rules
(DOC001 to DOC009) in six gates: `samples`, `commands`, `api`, `drift`, `changelog` and `owners`
(DOC009, off unless turned on). Full docs:
https://github.com/davidpeled/docs-drift-gates/tree/main/packages/dotnet

Work through the steps in order. Every step should leave `dotnet docs-gates check` runnable.

## 1. Choose the severity

If the user already named a level (`error` or `warn`), use it. Otherwise ask once, and recommend **error**:

| Level             | What happens                                                    | When to pick it                                      |
| ----------------- | --------------------------------------------------------------- | ---------------------------------------------------- |
| `error` (default) | Any finding fails `docs-gates` with exit code 1, so CI fails.   | Recommended: docs only stay right when enforced.     |
| `warn`            | Findings are printed (and annotated on PRs) but the run passes. | Adopting the gates in a large codebase step by step. |

With **warn**, set every rule in `docs-gates.json`:
`"rules": { "DOC001": "warn", "DOC002": "warn", "DOC003": "warn", "DOC004": "warn", "DOC005": "warn", "DOC006": "warn", "DOC007": "warn", "DOC008": "warn" }`.

## 2. Inspect the project

Before changing anything, find out:

- **Solution layout**: where the library projects are (usually `src/`), and which projects are tests, samples or
  tools that are not public API.
- **Versions**: `<Version>` (or `<VersionPrefix>`) in each packable `.csproj`, or once in `Directory.Build.props`.
- **XML docs**: whether `<GenerateDocumentationFile>` is on. The gates read `///` comments from the source, so it
  is not required, but CS1591 warnings may already cover part of DOC003.
- **Markdown**: which `.md` files have C# samples (README, `docs/`), and which assemblies those samples use. Samples
  that call the project's own API need its built assembly in `csharp.references`.
- **Changelogs**: which packages have a `CHANGELOG.md`.
- **CI**: GitHub Actions (`.github/workflows/`), Azure Pipelines, or something else.
- **CODEOWNERS**: whether `.github/CODEOWNERS`, `CODEOWNERS` or `docs/CODEOWNERS` exists. DOC009 (every file
  has an owner) is off by default; turn it on with `"DOC009": "error"` in `rules` only if the user wants it.

## 3. Install

Install the tool in the repository's tool manifest so CI and every developer run the same version:

```sh
dotnet new tool-manifest   # only if .config/dotnet-tools.json does not exist yet
dotnet tool install DocsDriftGates
```

It targets .NET 8 and rolls forward to newer runtimes, and ships its own Roslyn: no build is needed for the
`api`, `drift` and `changelog` gates.

## 4. Write docs-gates.json

Create `docs-gates.json` at the root with only what differs from the defaults:

<!-- skip -->

```json
{
  "exclude": ["**/CHANGELOG.md", "samples/**"],
  "csharp": {
    "sources": ["src/**/*.cs"],
    "references": ["src/Acme.Billing/bin/Release/net8.0/Acme.Billing.dll"]
  }
}
```

- `csharp.sources`: the C# files whose public API is checked (default `src/**/*.cs`, without tests and generated
  code; `csharp.exclude` changes that list).
- `csharp.references`: assemblies (globs) that samples compile against besides the framework. Build the solution
  before `docs-gates samples` when you set this.
- `csharp.implicitUsings`: set `false` if the projects turn implicit usings off.

Every key is listed in https://github.com/davidpeled/docs-drift-gates/blob/main/docs/configuration.md.

## 5. Run the fast gates and triage

Run `dotnet docs-gates check`. Without `--base`, DOC005 and DOC007 are skipped; that is expected locally.

- **DOC001** (a sample does not type-check): if the sample is meant to be real code, fix it to match the current
  API. If it is a fragment, mark it with `<!-- skip -->` on the line before the fence. If it only lacks imports
  or setup, add a hidden setup block (`<!-- setup csharp` on one line, the code, then `-->`) before it.
- **DOC004** (`<param>` tags do not match): fix the doc comment; this is always safe.
- **DOC003** (no XML doc comment): list the symbols. Write the docs only if the user asks; otherwise make
  symbols that are not public API `internal`, or exclude them with `api.exclude`.
- **DOC006** (stale reference): fix the reference, or add it to `drift.ignoreReferences` when it names something
  outside this project.
- **DOC008** (no heading for the current version): add the heading only if the version is unreleased and the
  user agrees.
- **DOC009** (no owner in CODEOWNERS, only when turned on): list the files. Add owners only with the user's
  names for them; leave out files nobody needs to own with `owners.exclude`.

Then run `dotnet docs-gates check --base origin/main` (or the default branch) to see DOC005 and DOC007.

## 6. Tag README commands (optional)

Ask the user which shell commands in the README a new user must be able to run as written (install, build,
quick start). Tag those fences `bash test`, add an `output` block (` ```output contains `) after the ones
whose output matters, and run `dotnet docs-gates commands --container mcr.microsoft.com/dotnet/sdk:10.0`. Never tag commands that publish,
deploy, delete or need secrets.

## 7. Add CI

For GitHub Actions, add a job to the pull request workflow, with full history so DOC005 and DOC007 can find the
base:

<!-- skip -->

```yaml
docs:
  runs-on: ubuntu-latest
  steps:
    - uses: actions/checkout@v7
      with:
        fetch-depth: 0
    - uses: actions/setup-dotnet@v6
      with:
        dotnet-version: "10.0.x"
    - run: dotnet tool restore
    - run: dotnet docs-gates check --format github
```

If step 6 tagged commands, add a separate workflow that runs nightly (`schedule`) and on pull requests that touch
`**/*.md`, `*.csproj` or `Directory.Build.props`, with
`dotnet docs-gates commands --container mcr.microsoft.com/dotnet/sdk:10.0 --format github`.
Recipes: https://github.com/davidpeled/docs-drift-gates/blob/main/docs/ci.md

## 8. Report

Tell the user:

- the level you set, and the files you added or changed;
- the findings left, grouped by rule, with what each needs (a doc to write, a decision to make);
- which README commands are now tested, and the CI jobs you added.
