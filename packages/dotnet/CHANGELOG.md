# DocsDriftGates

## Unreleased

- New opt-in rule DOC009 `codeowners-coverage` in a new `owners` gate: every file git lists has an owner in
  CODEOWNERS (`.github/CODEOWNERS`, `CODEOWNERS` or `docs/CODEOWNERS`, or `owners.file`), with GitHub's pattern
  rules and the last matching line winning. It is off by default; turn it on with
  `"rules": { "DOC009": "error" }`, and leave files out with `owners.exclude`. `check` runs it once it is on, and
  `docs-gates owners` runs it alone.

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
