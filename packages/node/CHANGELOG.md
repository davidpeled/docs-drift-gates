# docs-drift-gates

## 0.1.1

### Patch Changes

- f89ff6c: `samples`, `commands` and `api` ignore `--base` and no longer run `git merge-base`, so they work in a shallow
  checkout of a pull request, where `GITHUB_BASE_REF` sets a base that is not fetched.
- da14ded: An empty `--base` or `DOCS_GATES_BASE` now counts as unset, so the next source (`DOCS_GATES_BASE`, then
  `GITHUB_BASE_REF`) is used, as in the Python and .NET packages.
- fdfc24a: Escape every regular expression metacharacter in versions (DOC007, DOC008) and symbol names (DOC005), as the Python and .NET packages already do.

## 0.1.0

### Minor Changes

- First release: the `docs-gates` CLI and `runGates` API with rules DOC001 to DOC008. Markdown code samples
  type-check with the project's TypeScript, `bash test` blocks run on the host or in a clean container, the
  exports of the entry points are documented with matching `@param` names, signature changes come with doc
  changes, docs reference no removed symbols, and version bumps come with changelog entries.
