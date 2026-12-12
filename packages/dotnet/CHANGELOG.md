# DocsDriftGates

## Unreleased

## 0.1.0

### Minor Changes

- First release: the `docs-gates` .NET tool with rules DOC001 to DOC008. C# code samples in Markdown compile with
  Roslyn, `bash test` blocks run on the host or in a clean container, public types and members have XML doc
  comments whose `<param>` tags match, signature changes come with doc changes, docs reference no removed
  symbols, and version bumps come with changelog entries.
