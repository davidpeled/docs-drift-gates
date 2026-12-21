# docs-drift-gates

## Unreleased

- New opt-in rule DOC009 `codeowners-coverage` in a new `owners` gate: every file git lists has an owner in
  CODEOWNERS (`.github/CODEOWNERS`, `CODEOWNERS` or `docs/CODEOWNERS`, or `owners.file`), with GitHub's pattern
  rules and the last matching line winning. It is off by default; turn it on with
  `"rules": { "DOC009": "error" }`, and leave files out with `owners.exclude`. `check` runs it once it is on, and
  `docs-gates owners` runs it alone.

- `samples`, `commands` and `api` ignore `--base` and no longer run `git merge-base`, so they work in a shallow
  checkout of a pull request, where `GITHUB_BASE_REF` sets a base that is not fetched.

## 0.1.0

### Minor Changes

- First release: the `docs-gates` CLI with rules DOC001 to DOC008. Python code samples in Markdown compile (or
  type-check with mypy, or run), `bash test` blocks run on the host or in a clean container, public modules,
  classes and functions have docstrings whose Google, NumPy or Sphinx parameters match, signature changes come
  with doc changes, docs reference no removed symbols, and version bumps come with changelog entries.
