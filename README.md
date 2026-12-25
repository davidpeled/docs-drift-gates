# docs-drift-gates

[![CI](https://github.com/davidpeled/docs-drift-gates/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/davidpeled/docs-drift-gates/actions/workflows/ci.yml)
[![README commands](https://github.com/davidpeled/docs-drift-gates/actions/workflows/readme-commands.yml/badge.svg?branch=main)](https://github.com/davidpeled/docs-drift-gates/actions/workflows/readme-commands.yml)
[![Security](https://github.com/davidpeled/docs-drift-gates/actions/workflows/security.yml/badge.svg?branch=main)](https://github.com/davidpeled/docs-drift-gates/actions/workflows/security.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

CI gates that keep **documentation and changelogs in step with the code**, for TypeScript and JavaScript, Python
and C#. Docs rot quietly: a sample stops compiling, a README command changes, a parameter is renamed but its doc
is not, a version ships without release notes. These gates turn each of those into a failed check on the pull
request that caused it.

| Package                               | Language               | Version                                                                                                  | Changelog                                 | Install                                   |
| ------------------------------------- | ---------------------- | -------------------------------------------------------------------------------------------------------- | ----------------------------------------- | ----------------------------------------- |
| [`docs-drift-gates`](packages/node)   | TypeScript, JavaScript | [![npm](https://img.shields.io/npm/v/docs-drift-gates)](https://www.npmjs.com/package/docs-drift-gates)  | [CHANGELOG](packages/node/CHANGELOG.md)   | `npm install --save-dev docs-drift-gates` |
| [`docs-drift-gates`](packages/python) | Python                 | [![PyPI](https://img.shields.io/pypi/v/docs-drift-gates)](https://pypi.org/project/docs-drift-gates/)    | [CHANGELOG](packages/python/CHANGELOG.md) | `uv add --dev docs-drift-gates`           |
| [`DocsDriftGates`](packages/dotnet)   | C#                     | [![NuGet](https://img.shields.io/nuget/v/DocsDriftGates)](https://www.nuget.org/packages/DocsDriftGates) | [CHANGELOG](packages/dotnet/CHANGELOG.md) | `dotnet tool install DocsDriftGates`      |

All three implement the same rules with the same config file (`docs-gates.json`) and the same `docs-gates` CLI,
and they pass the same [conformance cases](conformance/README.md). A polyglot repository runs each one on the
same Markdown; each checks the code blocks and the public API of its own language. All three are **pre-1.0**:
see [CONTRIBUTING.md](CONTRIBUTING.md#versioning).

## The gates

| Gate        | Rule                                                                            | Fails when                                                                       |
| ----------- | ------------------------------------------------------------------------------- | -------------------------------------------------------------------------------- |
| `samples`   | [DOC001 code-sample-compiles](docs/rules/code-sample-compiles.md)               | A fenced code sample in Markdown does not compile or type-check                  |
| `commands`  | [DOC002 readme-command-runs](docs/rules/readme-command-runs.md)                 | A shell block tagged `test` exits with the wrong code or prints the wrong output |
| `api`       | [DOC003 public-api-documented](docs/rules/public-api-documented.md)             | An exported symbol has no doc comment                                            |
| `api`       | [DOC004 doc-params-match](docs/rules/doc-params-match.md)                       | The parameter names in a doc comment do not match the signature                  |
| `drift`     | [DOC005 signature-change-documented](docs/rules/signature-change-documented.md) | A pull request changes a public signature but not its doc comment or a docs page |
| `drift`     | [DOC006 no-stale-doc-references](docs/rules/no-stale-doc-references.md)         | Docs or doc comments reference a symbol that no longer exists                    |
| `changelog` | [DOC007 version-bump-has-changelog](docs/rules/version-bump-has-changelog.md)   | A package's version changes and its changelog does not                           |
| `changelog` | [DOC008 changelog-has-version](docs/rules/changelog-has-version.md)             | A package's changelog has no heading for its current version                     |
| `owners`    | [DOC009 codeowners-coverage](docs/rules/codeowners-coverage.md)                 | Opt-in: a file has no owner in CODEOWNERS                                        |

`docs-gates check` runs every gate except `commands`, which is slow, and `owners`, which runs once
`docs-gates.json` turns DOC009 on (`"rules": { "DOC009": "error" }`). Run `commands` nightly and on pull
requests that touch docs or build files, in a clean container (`--container <image>`). See [CI recipes](docs/ci.md).

## Quick look

Mark up Markdown once and every package understands it:

````markdown
<!-- setup ts
import { createClient } from "my-lib";
const client = createClient();
-->

```ts
const order = await client.orders.get("o-1"); // type-checked, with the hidden setup above
```

<!-- skip -->

```ts
// not checked
```

```bash test exit=0
my-lib --version
```

```output contains
1.4.0
```
````

Then gate the pull request:

```sh
npx docs-gates check --base origin/main --format github       # TypeScript
uv run docs-gates check --base origin/main --format github    # Python
dotnet docs-gates check --base origin/main --format github    # C#
```

This repository runs its own gates on its docs (`npx nx run-many -t docs`), and its README commands nightly:

```bash test
npx docs-gates list-rules
```

```output contains
DOC001  code-sample-compiles         samples    Fenced code samples in Markdown compile or type-check.
...
DOC009  codeowners-coverage          owners     Every file has an owner in CODEOWNERS (off by default).
```

## AI assistant plugins

This repository is also a plugin marketplace for [Claude Code](https://code.claude.com/docs/en/discover-plugins)
and [GitHub Copilot](https://docs.github.com/en/copilot/how-tos/copilot-cli/customize-copilot/plugins-finding-installing).
Each plugin has a skill that adds the gates to your project: it installs the package, writes `docs-gates.json`
for your layout, marks up existing samples that cannot compile, adds the CI jobs (`check` on every pull request,
`commands` nightly in a container) and fixes or reports the first findings.

| Plugin              | Skill                     | Sets up                                                   |
| ------------------- | ------------------------- | --------------------------------------------------------- |
| `docs-gates-node`   | `setup-docs-gates-node`   | `docs-drift-gates` from npm for TypeScript and JavaScript |
| `docs-gates-python` | `setup-docs-gates-python` | `docs-drift-gates` from PyPI for Python                   |
| `docs-gates-dotnet` | `setup-docs-gates-dotnet` | the `DocsDriftGates` .NET tool for C#                     |

**Claude Code.** Add the marketplace once, then install the plugins you need:

```sh
/plugin marketplace add davidpeled/docs-drift-gates
/plugin install docs-gates-node@docs-drift-gates
/plugin install docs-gates-python@docs-drift-gates
/plugin install docs-gates-dotnet@docs-drift-gates
```

The same works from a shell with `claude plugin marketplace add ...` and `claude plugin install ...`. Then ask
"add the docs gates to this project", or run the skill directly: `/docs-gates-node:setup-docs-gates-node`.

To offer the marketplace to everyone working in a repository, add it to that repository's
`.claude/settings.json`:

<!-- skip -->

```json
{
  "extraKnownMarketplaces": {
    "docs-drift-gates": { "source": { "source": "github", "repo": "davidpeled/docs-drift-gates" } }
  },
  "enabledPlugins": { "docs-gates-node@docs-drift-gates": true }
}
```

**GitHub Copilot CLI.** Copilot reads the same marketplace file:

```sh
copilot plugin marketplace add davidpeled/docs-drift-gates
copilot plugin install docs-gates-node@docs-drift-gates
```

**GitHub Copilot in VS Code.** Run **Chat: Manage Plugin Marketplaces** from the Command Palette, choose
**Add Marketplace...** and enter `davidpeled/docs-drift-gates`, then install the plugin you need from the chat
customizations.

The marketplace is `.claude-plugin/marketplace.json` and the plugins are in [`plugins/`](plugins);
`npm run check:marketplace` checks that they agree.

## Requirements (to work on this repository)

- Node.js 22.18+ and npm 10+ (`.nvmrc` points nvm/fnm at the current LTS)
- For the Python package: Python 3.11+ and [uv](https://docs.astral.sh/uv/)
- For the .NET tool: the [.NET 10 SDK](https://dotnet.microsoft.com/download) (`packages/dotnet/global.json`)

## Getting started

```sh
npm install
npm run check   # format, changelogs, marketplace, docs gates, lint, typecheck, build, tests + coverage, package size
```

The repo is an [Nx](https://nx.dev) workspace: each package is an Nx project (`project.json`) with the same
targets (`format-check`, `lint`, `typecheck`, `build`, `test`, `package`, `docs`), whatever its language.
`npm run affected` runs only what a change reaches, `npx nx run python-gates:test` runs one package's tests, and
results are cached locally. See [CONTRIBUTING.md](CONTRIBUTING.md#nx).

## Scripts

| Command                     | What it does                                             |
| --------------------------- | -------------------------------------------------------- |
| `npm run check`             | Every check of the workspace and the npm package         |
| `npm run check:all`         | Every check of every package (needs uv and the .NET SDK) |
| `npm run affected`          | The checks of every package a change reaches (Nx)        |
| `npm run build`             | Build the npm package to `dist/`                         |
| `npm run test`              | The npm package's tests with coverage (Vitest)           |
| `npm run gates -- <cmd>`    | Run the repository's own build of `docs-gates`           |
| `npm run lint` / `lint:fix` | Lint the TypeScript and scripts                          |
| `npm run format`            | Format with Prettier                                     |
| `npm run graph`             | Show the Nx project graph                                |
| `npm run audit`             | Check npm dependencies for known vulnerabilities         |
| `npm run check:licenses`    | Check dependency licenses against the allow-lists        |
| `npm run check:size`        | Check the npm package size budget (after a build)        |
| `npm run check:changelogs`  | Check every package's CHANGELOG.md against its version   |
| `npm run check:marketplace` | Check the AI assistant plugin marketplace and its skills |
| `npm run changeset`         | Record a release note for a change to the npm package    |

## Layout

```
conformance/         Shared test cases (Markdown, code, git history) every package must pass
docs/
  architecture/      The shared design and specification (design.md)
  rules/             One page per rule, DOC001 to DOC009
  configuration.md   docs-gates.json
  ci.md              GitHub Actions and Nx recipes
packages/
  node/              docs-drift-gates on npm (TypeScript, npm workspace)
  python/            docs-drift-gates on PyPI (Python, uv; not an npm workspace)
  dotnet/            DocsDriftGates on NuGet, a .NET tool (C#; not an npm workspace)
plugins/             Claude Code and GitHub Copilot plugins (one setup skill per package), listed in .claude-plugin/
scripts/             Repo gates: changelogs, changelog entries, marketplace, package size, licenses, CI job selection
.changeset/          Versioning and changelogs of the npm package (Changesets)
.github/workflows/   CI (Nx affected), README commands (nightly, in a container), Security, and one release workflow per registry
```

## Releasing

Each package is versioned and released on its own ([CONTRIBUTING.md](CONTRIBUTING.md#versioning)):

| Package                   | Version in                             | Changelog entry                       | Released by                                     |
| ------------------------- | -------------------------------------- | ------------------------------------- | ----------------------------------------------- |
| `docs-drift-gates` (npm)  | `packages/node/package.json`           | a changeset (`npm run changeset`)     | merging the "chore: version packages" PR (npm)  |
| `docs-drift-gates` (PyPI) | `packages/python/pyproject.toml`       | `## Unreleased` in its `CHANGELOG.md` | a `python-v<version>` tag (PyPI)                |
| `DocsDriftGates` (NuGet)  | `<Version>` in `DocsDriftGates.csproj` | `## Unreleased` in its `CHANGELOG.md` | a merge that bumps it (`csharp-v<version>` tag) |

## Architecture

The shared specification and the decisions behind it are in
[docs/architecture/design.md](docs/architecture/design.md).

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). By taking part you agree to follow the [Code of Conduct](CODE_OF_CONDUCT.md).
Report vulnerabilities as described in [SECURITY.md](SECURITY.md).

## Author

David ([@davidpeled](https://github.com/davidpeled)). See [AUTHORS.md](AUTHORS.md).

## License

[MIT](LICENSE). See [NOTICE](NOTICE).
