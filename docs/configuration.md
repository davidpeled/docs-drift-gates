# Configuration

`docs-gates.json` at the root of the repository, shared by the npm, PyPI and NuGet packages. Every key is optional.
The npm package also reads it from a `docsGates` key in `package.json`, the PyPI package from a `[tool.docs-gates]`
table in `pyproject.toml`.

<!-- skip -->

```json
{
  "docs": ["**/*.md"],
  "exclude": ["**/CHANGELOG.md", "vendor/**"],
  "rules": { "DOC006": "warn", "doc-params-match": "off" },
  "commands": { "timeout": 120, "shell": "bash", "container": "node:24" },
  "api": { "requireParams": false, "exclude": ["internal.**"] },
  "drift": { "ignoreReferences": ["window.fetch"] },
  "owners": { "file": ".github/CODEOWNERS", "exclude": ["vendor/**"] },
  "packages": [{ "manifest": "package.json", "changelog": "CHANGELOG.md" }],
  "typescript": {
    "entry": ["src/index.ts"],
    "tsconfig": "tsconfig.json",
    "compilerOptions": { "paths": { "my-lib": ["./src/index.ts"] } }
  },
  "python": { "roots": ["src"], "samples": "compile" },
  "csharp": {
    "sources": ["src/**/*.cs"],
    "exclude": ["**/*.g.cs", "tests/**"],
    "references": ["src/MyLib/bin/Release/net8.0/MyLib.dll"],
    "implicitUsings": true
  }
}
```

| Key                          | Default                                                 | Meaning                                                                                   |
| ---------------------------- | ------------------------------------------------------- | ----------------------------------------------------------------------------------------- |
| `docs`                       | `["**/*.md"]`                                           | Markdown files the gates read                                                             |
| `exclude`                    | `["**/CHANGELOG.md"]`                                   | Files no gate reads; changelogs quote old APIs on purpose                                 |
| `rules`                      | every rule `error`, DOC009 `off`                        | `error`, `warn` or `off` per rule, by code or name                                        |
| `commands.timeout`           | `120`                                                   | Seconds a `test` block may run                                                            |
| `commands.shell`             | `bash`                                                  | Shell that runs each block                                                                |
| `commands.container`         | none                                                    | Docker image to run each block in a fresh container                                       |
| `api.requireParams`          | `false`                                                 | Require parameter docs even in doc comments that document none                            |
| `api.exclude`                | `[]`                                                    | Globs over dotted symbol ids that `api` and `drift` skip                                  |
| `drift.ignoreReferences`     | `[]`                                                    | References DOC006 never reports, as written                                               |
| `owners.file`                | the first of `.github/`, the root and `docs/`           | The CODEOWNERS file DOC009 reads                                                          |
| `owners.exclude`             | `[]`                                                    | Files (globs) DOC009 does not require an owner for                                        |
| `packages`                   | every versioned manifest                                | Packages for the changelog gate, each a `manifest` and an optional `changelog`            |
| `typescript.entry`           | `["src/index.ts"]` when it exists                       | Entry points whose exports are the public API                                             |
| `typescript.tsconfig`        | `tsconfig.json` when it exists                          | The tsconfig samples compile with                                                         |
| `typescript.compilerOptions` | `{}`                                                    | Options laid over the tsconfig for samples                                                |
| `python.roots`               | `["src"]` when it exists, else `["."]`                  | Folders holding the importable packages                                                   |
| `python.samples`             | `compile`                                               | `compile` (syntax), `mypy` (types, needs the `mypy` extra) or `run` (executes each block) |
| `csharp.sources`             | `["src/**/*.cs"]` when `src` exists, else `["**/*.cs"]` | C# files whose public API is checked                                                      |
| `csharp.exclude`             | test folders, `*.g.cs`, `*.Designer.cs`                 | C# files left out, such as generated code and tests                                       |
| `csharp.references`          | `[]`                                                    | Assemblies (globs) samples compile against, besides the framework                         |
| `csharp.implicitUsings`      | `true`                                                  | Compile samples with the SDK's implicit `global using` directives                         |

Each package reads only the language sections it needs and ignores the others, so one file serves a polyglot
repository.
