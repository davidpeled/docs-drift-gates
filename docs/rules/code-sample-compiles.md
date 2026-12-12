# DOC001 code-sample-compiles

Gate: `samples`. Runs in `docs-gates check`.

Every fenced code block in a Markdown file whose language the package knows must compile. A sample that no longer
compiles is the most common way docs go stale: an API was renamed, a parameter was added, an import moved.

| Package | Languages it checks                                                              | How                                                                                                                                                                                                   |
| ------- | -------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| npm     | `ts`, `typescript`, `tsx`, `js`, `javascript`, `jsx`, `mts`, `cts`, `mjs`, `cjs` | Type-checked with the project's TypeScript and `tsconfig.json`, as a module next to the Markdown file, so relative imports and `paths` resolve. JavaScript blocks are checked for syntax errors only. |
| PyPI    | `python`, `py`, `python3`                                                        | `compile` (default): byte-compiled, which catches syntax errors. `mypy`: type-checked with mypy (install the `mypy` extra). `run`: executed with the current interpreter.                             |
| NuGet   | `cs`, `csharp`, `c#`                                                             | Compiled in memory with Roslyn against the running .NET's framework assemblies, implicit usings and the assemblies in `csharp.references`.                                                            |

Each package checks only its own languages, so a polyglot repository runs all three on the same Markdown files.

## Marking blocks

````markdown
<!-- skip -->

```ts
// Not checked: a fragment, or code that is wrong on purpose.
```

```ts skip
// Not checked either: `skip` or `ignore` in the info string.
```

<!-- setup ts
import { createClient } from "./src/index.js";
const client = createClient();
-->

```ts
// Checked with the hidden setup above prepended, so the sample can stay short.
await client.get("/orders");
```
````

- `<!-- skip -->` (or `<!-- docs-gates: skip -->`) skips the next code block.
- `<!-- setup <lang>` ... `-->` is hidden setup code. It is prepended to every later block of the same language
  family in the file (`ts` setup applies to `tsx` too, and `py` to `python`). Several setup blocks accumulate.
- A visible block with the `setup` flag (` ```ts setup `) is setup code too: it is checked and shown, and
  later blocks build on it.

The finding points at the line inside the Markdown file, not at a generated file.

## Configuration

<!-- skip -->

```json
{
  "typescript": {
    "tsconfig": "tsconfig.json",
    "compilerOptions": { "paths": { "my-lib": ["./src/index.ts"] } }
  },
  "python": { "samples": "mypy" },
  "csharp": { "references": ["src/MyLib/bin/Release/net8.0/MyLib.dll"], "implicitUsings": true }
}
```

Map your own package name to its source (`paths`, `python.roots`, `csharp.references`) so samples import it the way
users do.
