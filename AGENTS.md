# docs-drift-gates

Monorepo of CI gates that keep docs and changelogs in step with the code. One specification
(`docs/architecture/design.md`), three packages:

- `packages/node`: `docs-drift-gates` on npm (TypeScript, ESM, npm workspace, Nx project `node-gates`).
- `packages/python`: `docs-drift-gates` on PyPI (Python 3.11+, uv, not an npm workspace, Nx project `python-gates`).
- `packages/dotnet`: `DocsDriftGates` on NuGet, a .NET tool (.NET 10 SDK, targets net8.0, not an npm workspace, Nx
  project `dotnet-gates`).

The repo is an Nx workspace: every package has a `project.json` with the same target names (`format-check`, `lint`,
`typecheck`, `build`, `test`, `package`, `docs`), and the root `project.json` (project `workspace`) holds the repo-wide
checks. `npm run affected` runs every check a change reaches; `npx nx run <project>:<target>` runs one. See
CONTRIBUTING.md#nx.

All three packages implement the same rules (DOC001 to DOC009), config file (`docs-gates.json`), CLI and output. A
change to a gate's behavior belongs in all three, with a case in `conformance/` that all three test suites run. Read
`docs/architecture/design.md` before changing a gate.

## Layout

| Path                                          | What                                                                       |
| --------------------------------------------- | -------------------------------------------------------------------------- |
| `docs/architecture/design.md`                 | The shared specification and its decisions                                 |
| `docs/rules/`                                 | One page per rule, headed `# DOC00N <name>`                                |
| `docs/configuration.md`, `docs/ci.md`         | `docs-gates.json` keys, CI recipes                                         |
| `conformance/`                                | Shared cases (`case.json` plus `files/` or `base/` and `head/`)            |
| `packages/node/src/`                          | `cli.ts`, `index.ts` (`runGates`), `gates/`, `surface/typescript.ts`       |
| `packages/python/src/docs_drift_gates/`       | `cli.py`, `runner.py`, `gates/`, `surface/python.py`                       |
| `packages/dotnet/src/DocsDriftGates/`         | `Program.cs`, `Runner.cs`, `Gates/`, `Surface/CSharpSurface.cs`            |
| `packages/*/tests/`                           | Unit tests and the conformance harness of each package                     |
| `scripts/`                                    | Repo gates: changelogs, changelog entries, marketplace, size, licenses, CI |
| `.claude-plugin/marketplace.json`, `plugins/` | Claude Code and Copilot marketplace: one setup skill per package           |

## Rules when editing this repo

- `npm run check` must pass before you finish (format, changelogs, marketplace, docs gates, lint with zero warnings,
  typecheck, build, tests with coverage, package size), plus the Python and .NET checks below when you touch them.
- The repository's Markdown is checked by its own gates (`docs` targets): code samples must compile, `bash test`
  blocks must pass, symbol references must exist. Mark fragments with `<!-- skip -->`.
- Do not hand-edit `conformance/` expectations to make a failing package pass: fix the package, or change the case
  on purpose in all three.
- Keep the three implementations line-for-line equivalent in behavior: same findings, same line and column, same
  message wording where possible.
- Every default stays overridable through `docs-gates.json`.
- The packages have no runtime dependencies (TypeScript is an optional peer, mypy an optional extra; the .NET tool
  ships Roslyn). Keep it that way.
- Add a changeset (`npm run changeset`) for any user-facing change to the npm package; a PR that only touches
  Python or .NET needs an empty changeset and a bullet under `## Unreleased` in that package's CHANGELOG.md. CI
  fails a PR that changes a package's `published` files (project.json) without its entry.
- Do not lower coverage thresholds or the package size budgets to get a change through; raise them only with a
  stated reason.
- TypeScript is pinned to 6.0.x because typescript-eslint does not support TypeScript 7 yet.
- Keep the author fields, LICENSE and NOTICE in sync. Author: David (https://github.com/davidpeled).
- Keep secrets out of this repo.
- A target that reads files outside its package (conformance, docs) lists them in its `inputs` in `project.json`,
  or `nx affected` skips it when only those files change.

## Rules when editing the Python package

- In `packages/python`: `uv run ruff format --check .`, `uv run ruff check .`, `uv run mypy` (strict),
  `uv run coverage run -m pytest && uv run coverage report` (95% branch coverage).
- Releases are tag-driven (`python-v<version>`).

## Rules when editing the .NET tool

- In `packages/dotnet`: `dotnet restore DocsDriftGates.sln --locked-mode`,
  `dotnet format DocsDriftGates.sln --verify-no-changes`, `dotnet build -c Release` (warnings are errors),
  `dotnet test -c Release -p:CollectCoverage=true` (95% line, 90% branch coverage).
- The tool targets net8.0 with `RollForward=Major` so it runs on every supported runtime. Do not raise it without a
  stated reason.
- Releases are tag-driven (`csharp-v<version>`, created by `tag-csharp.yml` when `<Version>` changes on main).

## CI

- `ci.yml`: the `Workspace` job (format, changelogs, marketplace, changeset present, changelog entries) runs
  `scripts/ci-affected.mjs`, which asks `nx affected` which package jobs the change reaches; those jobs run only
  their affected Nx tasks through `.github/actions/nx`: npm on Node 22 and 24, Python on 3.11 and 3.14, .NET on
  .NET 10, each including its `docs` target. The `PR checks` job aggregates them for branch protection.
- `readme-commands.yml`: nightly, and on PRs that touch Markdown or build files: `docs-gates commands` with every
  `bash test` block in a fresh container.
- `security.yml`: npm audit, signatures, license check, pip-audit, NuGet audit, dependency review, CodeQL, OSV.
- `release.yml` (Changesets, npm), `release-python.yml` (PyPI), `tag-csharp.yml` and `release-csharp.yml` (NuGet).

## Rules when editing the AI assistant plugins

- `.claude-plugin/marketplace.json` lists every folder in `plugins/`; each plugin's `.claude-plugin/plugin.json`
  repeats its entry's `name`, `version` and `description`. `npm run check:marketplace` checks this.
- When a package's install steps, config keys or rule codes change, update its
  `plugins/docs-gates-*/skills/*/SKILL.md` in the same PR, and bump the plugin's version in both files.
