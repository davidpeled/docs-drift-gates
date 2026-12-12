# Contributing

Thanks for helping. By taking part you agree to follow the [Code of Conduct](CODE_OF_CONDUCT.md).

## Setup

Node.js 22.18+ and npm 10+.

```sh
npm install
npm run check   # format, changelogs, marketplace, docs gates, lint (zero warnings), typecheck, build, tests + coverage, package size
```

The Python package (`packages/python`) is not an npm workspace. It needs [uv](https://docs.astral.sh/uv/) and
Python 3.11+:

```sh
cd packages/python
uv sync
uv run ruff format --check . && uv run ruff check . && uv run mypy
uv run coverage run -m pytest && uv run coverage report   # fails under 95% branch coverage
```

The .NET tool (`packages/dotnet`) is not an npm workspace either. It needs the
[.NET 10 SDK](https://dotnet.microsoft.com/download) (`global.json`):

```sh
cd packages/dotnet
dotnet restore DocsDriftGates.sln --locked-mode
dotnet format DocsDriftGates.sln --verify-no-changes
dotnet build DocsDriftGates.sln -c Release                                # warnings are errors
dotnet test DocsDriftGates.sln -c Release -p:CollectCoverage=true         # fails under 95% line or 90% branch
```

After changing a package version in `Directory.Packages.props`, run `dotnet restore --force-evaluate` to update the
`packages.lock.json` files.

## Nx

The repo is an [Nx](https://nx.dev) workspace. Each package is an Nx project with a `project.json`, and the root
`project.json` (project `workspace`) holds the repo-wide checks. The targets have the same names in every
language:

| Target         | `workspace`             | `node-gates`               | `python-gates`             | `dotnet-gates`                 |
| -------------- | ----------------------- | -------------------------- | -------------------------- | ------------------------------ |
| `format-check` | Prettier, whole repo    |                            | `ruff format --check`      | `dotnet format`                |
| `lint`         | ESLint on `scripts/`    | ESLint (zero warnings)     | `ruff check`               |                                |
| `typecheck`    |                         | `tsc`                      | `mypy` (strict)            |                                |
| `build`        |                         | `tsc` to `dist/`           |                            | `dotnet build` (warnings fail) |
| `test`         |                         | Vitest + coverage          | pytest + coverage          | xunit + coverage               |
| `package`      |                         | npm pack size budget       | `uv build`, size           | `dotnet pack`, size            |
| `docs`         |                         | `docs-gates check` on repo | `docs-gates check` on repo | `docs-gates check` on repo     |
| `commands`     |                         | `docs-gates commands`      |                            |                                |
| `changelogs`   | `check-changelogs.mjs`  |                            |                            |                                |
| `marketplace`  | `check-marketplace.mjs` |                            |                            |                                |

```sh
npx nx run python-gates:test                     # one target of one package
npx nx run-many -t format-check test -p dotnet-gates
npm run affected                                 # every check a change (vs main) reaches
npx nx affected -t test --base=HEAD~1            # against another base
npx nx run-many -t docs                          # the repo's docs, checked by all three packages
npx nx graph                                     # the project graph in a browser
```

`nx affected` works per task: each target lists its `inputs` in `project.json`. The tests of every package read
`conformance/`, so a new case runs all three test suites; the `docs` targets read every Markdown file. A change
to `nx.json`, `.github/workflows/ci.yml` or `.github/actions/nx` runs everything. Results are cached in `.nx/`
(not committed); the .NET build, test and pack targets are not cached, MSBuild has its own incremental build. A
new target that reads files outside its package must list them in its `inputs`, or `nx affected` skips it when
only those files change.

## Changing a gate

The three packages implement one specification, [docs/architecture/design.md](docs/architecture/design.md):

1. Add or change a [conformance case](conformance/README.md) that shows the new behavior.
2. Make all three packages pass it, with unit tests for the details.
3. Update the rule's page in `docs/rules/` and, if the install or config steps change, the setup skills in
   `plugins/` (and bump each plugin's version).
4. Add a changelog entry for each package (see [Changelogs](#changelogs)).

A new rule gets the next free `DOC` code (codes are never reused), an entry in the rules list of each package
(`src/rules.ts`, `rules.py`, `Rules.cs`), a page `docs/rules/<name>.md` headed `# DOC00N <name>` and a row in the
README's gates table.

## Pull requests

1. Branch from `main`.
2. Add a changeset for a change to the npm package: `npm run changeset` (pick `patch`, `minor` or `major`). For
   changes that need no npm release, use `npx changeset add --empty`.
3. Open a PR. CI (`.github/workflows/ci.yml`) must pass. Its `Workspace` job checks formatting, the changelogs,
   the marketplace and that a changeset is present, then asks `nx affected` which packages the change reaches;
   only their jobs run, and only the affected tasks within them ([Nx](#nx)). The npm package's checks run on
   Node 22 and 24, the Python package's on Python 3.11 and 3.14 and the .NET tool's on .NET 10. A PR that
   touches Markdown or build files also runs the README commands in a clean container
   (`.github/workflows/readme-commands.yml`), which runs nightly too. The Security workflow
   (`.github/workflows/security.yml`, see [SECURITY.md](SECURITY.md)) runs on every PR.
4. Review: [@davidpeled](https://github.com/davidpeled) is the code owner for the whole repo
   (`.github/CODEOWNERS`) and is requested for review automatically. The `main` ruleset requires that approval
   and every required check.

## Versioning

Every package follows [Semantic Versioning](https://semver.org/) and is versioned on its own. All three started
at **0.1.0** and stay **pre-1.0** while the rules and config settle:

| Change                                                             | Before 1.0 | From 1.0 |
| ------------------------------------------------------------------ | ---------- | -------- |
| A rule reports more or different findings, a config key is renamed | minor      | major    |
| A new rule, a new config key, a new CLI option                     | minor      | minor    |
| A bug fix, a false positive removed, a doc fix                     | patch      | patch    |

A breaking change before 1.0 starts its changelog line with **Breaking:** and says how to migrate. Rule names and
codes (`DOC001` to `DOC008`) are stable.

### Changelogs

Each package has a `CHANGELOG.md` in the same shape: `# <package name>`, then one `## x.y.z` per release, newest
first, each with `### Major Changes`, `### Minor Changes` or `### Patch Changes` and one bullet per change.
`npm run check:changelogs` fails when a changelog is out of shape or its newest version is not the package's
version. The gates check this repository too: DOC007 fails a version bump without a changelog change.

- **npm** (`packages/node`): do not edit the changelog. Add a changeset (`npm run changeset`); the version PR
  writes the entry.
- **Python and .NET** (`packages/python`, `packages/dotnet`): add your bullet under `## Unreleased`, in the
  section for its bump, in the same PR as the change. A release renames `## Unreleased` to the new version and
  adds an empty `## Unreleased` above it. These PRs still need an empty changeset (`npx changeset add --empty`).

A PR that changes what a package publishes needs that entry; CI's `Check changelog entries` step
(`scripts/check-changelog-entries.mjs`) fails without it. What a package publishes is the `published` input in its
`project.json`. Tests, docs, conformance cases and lock files never need one. For a change that ships but changes
nothing for users, add the `no-changelog` label to the PR instead.

## Release process

### npm

Releases are automated with [Changesets](https://github.com/changesets/changesets) and the `Release` workflow
(`.github/workflows/release.yml`):

1. PRs with changesets merge to `main`.
2. The workflow opens (or updates) a **"chore: version packages"** PR that bumps the version and writes the
   `CHANGELOG.md` entry.
3. Merging that PR publishes the new version to npm with provenance and pushes the git tag.

One-time setup: publish the first version with an `NPM_TOKEN` secret in the `npm` environment, then switch to
trusted publishing on npmjs.com (owner `davidpeled`, repository `docs-drift-gates`, workflow `release.yml`,
environment `npm`) and delete the token. Optionally add a `RELEASE_PR_TOKEN` secret so the version PR triggers
CI.

### PyPI

1. In a PR, bump `version` in `packages/python/pyproject.toml` (`uv version --bump minor` in that folder) and
   rename `## Unreleased` in `packages/python/CHANGELOG.md` to the new version, with an empty `## Unreleased`
   above it.
2. After it merges, tag the merge commit: `git tag python-v<version> && git push origin python-v<version>`.
3. `.github/workflows/release-python.yml` checks the tag against the version and the changelog, runs the checks,
   builds, and publishes to PyPI with trusted publishing and attestations.

One-time setup: on pypi.org, add a pending trusted publisher for project `docs-drift-gates` with owner
`davidpeled`, repository `docs-drift-gates`, workflow `release-python.yml` and environment `pypi`.

### NuGet

1. In a PR, bump `<Version>` in `packages/dotnet/src/DocsDriftGates/DocsDriftGates.csproj` and rename
   `## Unreleased` in `packages/dotnet/CHANGELOG.md` the same way.
2. When it merges, `.github/workflows/tag-csharp.yml` tags the merge commit `csharp-v<version>` and starts
   `.github/workflows/release-csharp.yml`, which checks, packs and pushes to nuget.org with trusted publishing.

One-time setup: on nuget.org, add a trusted publishing policy with owner `davidpeled`, repository
`docs-drift-gates`, workflow `release-csharp.yml`, environment `nuget` and package `DocsDriftGates`, and create the
`nuget` environment with a `NUGET_USER` secret holding your nuget.org profile name.

### Repository setup (maintainers)

1. **Workflow permissions**: Settings > Actions > General > "Read and write permissions" and "Allow GitHub Actions
   to create and approve pull requests".
2. **Protect `main`**: `gh api -X POST repos/davidpeled/docs-drift-gates/rulesets --input .github/rulesets/main.json`.
