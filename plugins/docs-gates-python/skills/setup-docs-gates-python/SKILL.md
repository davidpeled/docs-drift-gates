---
name: setup-docs-gates-python
description: Add docs-drift-gates from PyPI to a Python project so CI fails when Markdown code samples stop compiling, README commands break, public functions and classes lack docstrings or document the wrong parameters, docs miss a signature change, or a version bump has no changelog entry. Use when the user wants to gate docs, README examples, docstrings or changelogs in a Python project.
argument-hint: "[error|warn]"
---

# Set up docs-drift-gates for Python

[`docs-drift-gates`](https://pypi.org/project/docs-drift-gates/) is a CLI, `docs-gates`, with nine rules
(DOC001 to DOC009) in six gates: `samples`, `commands`, `api`, `drift`, `changelog` and `owners`
(DOC009, off unless turned on). Full docs:
https://github.com/davidpeled/docs-drift-gates/tree/main/packages/python

Work through the steps in order. Every step should leave `docs-gates check` runnable.

## 1. Choose the severity

If the user already named a level (`error` or `warn`), use it. Otherwise ask once, and recommend **error**:

| Level             | What happens                                                    | When to pick it                                      |
| ----------------- | --------------------------------------------------------------- | ---------------------------------------------------- |
| `error` (default) | Any finding fails `docs-gates` with exit code 1, so CI fails.   | Recommended: docs only stay right when enforced.     |
| `warn`            | Findings are printed (and annotated on PRs) but the run passes. | Adopting the gates in a large codebase step by step. |

With **warn**, set every rule in the config (step 4):
`"rules": { "DOC001": "warn", "DOC002": "warn", "DOC003": "warn", "DOC004": "warn", "DOC005": "warn", "DOC006": "warn", "DOC007": "warn", "DOC008": "warn" }`.

## 2. Inspect the project

Before changing anything, find out:

- **Tooling**: `uv.lock` means uv, `poetry.lock` Poetry, `pdm.lock` PDM, otherwise pip with a requirements file.
- **Package layout**: a `src/` layout (`src/<package>/`) or a flat one (`<package>/` at the root). Private modules
  start with `_`; `__all__` decides what a module exports when it defines one.
- **Docstring style**: Google (`Args:`), NumPy (`Parameters`) or Sphinx (`:param x:`). All three are understood;
  keep the project's style.
- **Markdown**: which `.md` files have Python samples (README, `docs/`, MkDocs pages), and which folders hold
  Markdown that is not documentation.
- **Samples**: do they need only to compile (the default), to type-check (mypy) or to run (doctest-style
  READMEs whose blocks are complete programs)?
- **Changelogs**: which packages have a `CHANGELOG.md`, and whether a tool writes it.
- **CI**: GitHub Actions (`.github/workflows/`), or something else.
- **CODEOWNERS**: whether `.github/CODEOWNERS`, `CODEOWNERS` or `docs/CODEOWNERS` exists. DOC009 (every file
  has an owner) is off by default; turn it on with `"DOC009": "error"` in `rules` only if the user wants it.

## 3. Install

```sh
uv add --dev docs-drift-gates            # or: poetry add --group dev / pip install
uv add --dev "docs-drift-gates[mypy]"    # only if samples should type-check
```

Python 3.11 or newer; no runtime dependencies. With uv, run it as `uv run docs-gates`.

## 4. Write the config

Add a `[tool.docs-gates]` table to `pyproject.toml` (or a `docs-gates.json` at the root, which wins and is
shared with the npm and .NET packages in a polyglot repository) with only what differs from the defaults:

```toml
[tool.docs-gates]
exclude = ["**/CHANGELOG.md", "tests/fixtures/**"]

[tool.docs-gates.python]
roots = ["src"]       # folders that hold the importable packages; default src, else the root
samples = "compile"   # or "mypy" (types) or "run" (executes each block)
```

Every key is listed in https://github.com/davidpeled/docs-drift-gates/blob/main/docs/configuration.md.

## 5. Run the fast gates and triage

Run `docs-gates check`. Without `--base`, DOC005 and DOC007 are skipped; that is expected locally.

- **DOC001** (a sample does not type-check): if the sample is meant to be real code, fix it to match the current
  API. If it is a fragment, mark it with `<!-- skip -->` on the line before the fence. If it only lacks imports
  or setup, add a hidden setup block (`<!-- setup python` on one line, the code, then `-->`) before it.
- **DOC004** (documented parameters do not match): fix the docstring; this is always safe.
- **DOC003** (no docstring): list the symbols. Write the docstrings only if the user asks; otherwise rename
  symbols that are not public API with a leading `_`, define `__all__`, or exclude them with `api.exclude`.
- **DOC006** (stale reference): fix the reference, or add it to `drift.ignoreReferences` when it names something
  outside this project.
- **DOC008** (no heading for the current version): add the heading only if the version is unreleased and the
  user agrees; if a release tool writes the changelog, leave it to the release.
- **DOC009** (no owner in CODEOWNERS, only when turned on): list the files. Add owners only with the user's
  names for them; leave out files nobody needs to own with `owners.exclude`.

Then run `docs-gates check --base origin/main` (or the default branch) to see DOC005 and DOC007.

## 6. Tag README commands (optional)

Ask the user which shell commands in the README a new user must be able to run as written (install, build,
quick start). Tag those fences `bash test`, add an `output` block (` ```output contains `) after the ones
whose output matters, and run `docs-gates commands --container python:3.13`. Never tag commands that publish,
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
    - uses: astral-sh/setup-uv@v10
    - run: uv sync
    - run: uv run docs-gates check --format github
```

If step 6 tagged commands, add a separate workflow that runs nightly (`schedule`) and on pull requests that touch
`**/*.md`, `pyproject.toml` or the lock file, with `uv run docs-gates commands --container python:3.13 --format github`.
Recipes: https://github.com/davidpeled/docs-drift-gates/blob/main/docs/ci.md

## 8. Report

Tell the user:

- the level you set, and the files you added or changed;
- the findings left, grouped by rule, with what each needs (a doc to write, a decision to make);
- which README commands are now tested, and the CI jobs you added.
