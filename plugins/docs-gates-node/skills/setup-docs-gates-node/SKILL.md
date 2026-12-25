---
name: setup-docs-gates-node
description: Add docs-drift-gates from npm to a TypeScript or JavaScript project so CI fails when Markdown code samples stop type-checking, README commands break, exported symbols lack TSDoc or have stale @param names, docs miss a signature change, or a version bump has no changelog entry. Use when the user wants to gate docs, README examples, API docs or changelogs in a Node.js project.
argument-hint: "[error|warn]"
---

# Set up docs-drift-gates for TypeScript and JavaScript

[`docs-drift-gates`](https://www.npmjs.com/package/docs-drift-gates) is a CLI, `docs-gates`, with nine rules
(DOC001 to DOC009) in six gates: `samples`, `commands`, `api`, `drift`, `changelog` and `owners`
(DOC009, off unless turned on). Full docs:
https://github.com/davidpeled/docs-drift-gates/tree/main/packages/node

Work through the steps in order. Every step should leave `npx docs-gates check` runnable.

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

- **Package manager**: `pnpm-lock.yaml` means pnpm, `yarn.lock` yarn, `bun.lockb`/`bun.lock` bun, otherwise npm.
  In a monorepo, install at the root and run the gates from there.
- **TypeScript**: the gates use the project's own `typescript` (5.4 or newer) and its `tsconfig.json`. If there is
  none (plain JavaScript), samples are still checked for syntax.
- **Public entry points**: the `exports`, `main` or `types` of `package.json`, usually `src/index.ts`. In a
  monorepo, one entry per published package.
- **Markdown**: which `.md` files have code samples (README, `docs/`), and which folders hold Markdown that is
  not documentation (vendored code, fixtures, generated reports).
- **Changelogs**: which packages have a `CHANGELOG.md`, and whether a tool (Changesets, release-please) writes it.
- **CI**: GitHub Actions (`.github/workflows/`), or something else.
- **CODEOWNERS**: whether `.github/CODEOWNERS`, `CODEOWNERS` or `docs/CODEOWNERS` exists. DOC009 (every file
  has an owner) is off by default; turn it on with `"DOC009": "error"` in `rules` only if the user wants it.

## 3. Install

```sh
npm install --save-dev docs-drift-gates   # or: pnpm add -D / yarn add -D / bun add -d
```

Node.js 22.18 or newer. Add a script so people run the same thing as CI:

<!-- skip -->

```json
{ "scripts": { "docs:check": "docs-gates check", "docs:commands": "docs-gates commands" } }
```

## 4. Write docs-gates.json

Create `docs-gates.json` at the root with only what differs from the defaults:

<!-- skip -->

```json
{
  "exclude": ["**/CHANGELOG.md", "vendor/**", "test/fixtures/**"],
  "typescript": {
    "entry": ["src/index.ts"],
    "compilerOptions": { "paths": { "my-package": ["./src/index.ts"] } }
  }
}
```

- `typescript.entry`: the entry points whose exports are the public API (default `src/index.ts`). In a monorepo,
  list each package's entry (`packages/*/src/index.ts`).
- `typescript.compilerOptions.paths`: map the package's own name to its source, so samples that
  `import ... from "my-package"` type-check against the current code without a build.
- `exclude`: Markdown and code the gates must not read.

Every key is listed in https://github.com/davidpeled/docs-drift-gates/blob/main/docs/configuration.md.

## 5. Run the fast gates and triage

Run `npx docs-gates check`. Without `--base`, DOC005 and DOC007 are skipped; that is expected locally.

- **DOC001** (a sample does not type-check): if the sample is meant to be real code, fix it to match the current
  API. If it is a fragment, mark it with `<!-- skip -->` on the line before the fence. If it only lacks imports
  or setup, add a hidden setup block (`<!-- setup ts` on one line, the code, then `-->`) before it.
- **DOC004** (`@param` names do not match): fix the doc comment; this is always safe.
- **DOC003** (no doc comment): list the symbols. Write the docs only if the user asks; otherwise mark symbols
  that are not public API `@internal`, or exclude them with `api.exclude`.
- **DOC006** (stale reference): fix the reference, or add it to `drift.ignoreReferences` when it names something
  outside this project.
- **DOC008** (no heading for the current version): add the heading only if the version is unreleased and the
  user agrees; with Changesets, leave it to the release.
- **DOC009** (no owner in CODEOWNERS, only when turned on): list the files. Add owners only with the user's
  names for them; leave out files nobody needs to own with `owners.exclude`.

Then run `npx docs-gates check --base origin/main` (or the default branch) to see DOC005 and DOC007.

## 6. Tag README commands (optional)

Ask the user which shell commands in the README a new user must be able to run as written (install, build,
quick start). Tag those fences `bash test`, add an `output` block (` ```output contains `) after the ones
whose output matters, and run `npx docs-gates commands --container node:24`. Never tag commands that publish,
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
    - uses: actions/setup-node@v7
      with:
        node-version: 24
    - run: npm ci
    - run: npx docs-gates check --format github
```

If step 6 tagged commands, add a separate workflow that runs nightly (`schedule`) and on pull requests that touch
`**/*.md`, `package.json` or the lock file, with `npx docs-gates commands --container node:24 --format github`.
Recipes: https://github.com/davidpeled/docs-drift-gates/blob/main/docs/ci.md

## 8. Report

Tell the user:

- the level you set, and the files you added or changed;
- the findings left, grouped by rule, with what each needs (a doc to write, a decision to make);
- which README commands are now tested, and the CI jobs you added.
