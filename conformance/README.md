# Conformance cases

The three packages implement the same gates. These cases are how they stay the same: the test suites of the npm,
PyPI and NuGet packages each run every case here and must report exactly the findings the case expects.

```
conformance/<gate>/<case>/
  case.json      description, gates to run, expected findings, optional language
  files/         the project to check, or:
  base/ head/    two snapshots; the harness commits base, then head, and runs with --base HEAD~1
```

`case.json`:

<!-- skip -->

```json
{
  "description": "What the case shows.",
  "language": "python",
  "gates": ["api"],
  "expect": ["src/acme/billing.py:19 DOC003"]
}
```

- `expect` lists `file:line CODE` strings, compared as a sorted list. It can also be an object keyed by language
  (`typescript`, `python`, `csharp`) when the packages differ on purpose.
- A case with a `language` runs only in that package (samples, api and drift cases are per language, since they
  read that language's code). A case without one, such as the commands and changelog cases, runs in all three.

The harnesses are `packages/node/tests/conformance.ts`, `packages/python/tests/conformance.py` and
`packages/dotnet/tests/DocsDriftGates.Tests/Conformance.cs`.

## Adding a case

A change to a gate's behavior gets a case here first: write the input, list the findings it should produce, then
make all three packages pass it. The files in this folder are inputs, not docs: the repository's own docs gates
and Prettier skip it (`docs-gates.json`, `.prettierignore`), because their exact bytes and line numbers are what
the tests assert.
