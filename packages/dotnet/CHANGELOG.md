# DocsDriftGates

## Unreleased

- `samples`, `commands` and `api` ignore `--base` and no longer run `git merge-base`, so they work in a shallow
  checkout of a pull request, where `GITHUB_BASE_REF` sets a base that is not fetched.
- An empty `--base`, `DOCS_GATES_BASE` or `GITHUB_BASE_REF` now counts as unset, so the base-dependent rules
  are skipped with a note instead of failing with `cannot find a merge base of ""`. CI sets `DOCS_GATES_BASE` to
  an empty value when a push has no base commit.

## 0.1.0

### Minor Changes

- First release: the `docs-gates` .NET tool with rules DOC001 to DOC008. C# code samples in Markdown compile with
  Roslyn, `bash test` blocks run on the host or in a clean container, public types and members have XML doc
  comments whose `<param>` tags match, signature changes come with doc changes, docs reference no removed
  symbols, and version bumps come with changelog entries.
