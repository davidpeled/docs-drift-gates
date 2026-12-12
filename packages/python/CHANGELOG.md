# docs-drift-gates

## Unreleased

- `samples`, `commands` and `api` ignore `--base` and no longer run `git merge-base`, so they work in a shallow
  checkout of a pull request, where `GITHUB_BASE_REF` sets a base that is not fetched.

## 0.1.0

### Minor Changes

- First release: the `docs-gates` CLI with rules DOC001 to DOC008. Python code samples in Markdown compile (or
  type-check with mypy, or run), `bash test` blocks run on the host or in a clean container, public modules,
  classes and functions have docstrings whose Google, NumPy or Sphinx parameters match, signature changes come
  with doc changes, docs reference no removed symbols, and version bumps come with changelog entries.
