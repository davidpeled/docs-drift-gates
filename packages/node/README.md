# docs-drift-gates

CI gates that keep TypeScript and JavaScript docs honest. They fail a build when:

- a code sample in a Markdown file no longer type-checks (DOC001),
- a README command tagged `test` fails or prints something else (DOC002),
- an exported symbol has no doc comment (DOC003), or its `@param` names do not match the signature (DOC004),
- a pull request changes a public signature but not its docs (DOC005), or the docs reference a symbol that no
  longer exists (DOC006),
- a version bump comes without a changelog entry (DOC007), or the changelog has no heading for the current version
  (DOC008),
- a file has no owner in CODEOWNERS (DOC009), once you turn that rule on.

The same rules, config file and CLI are available for [Python](../python/README.md) and
[C#](../dotnet/README.md), so a polyglot repository gets one set of gates.

## Install

```bash
npm install --save-dev docs-drift-gates
```

It uses your project's own `typescript` (an optional peer dependency, 5.4 or newer) to type-check samples and read
the public API. Node.js 22.18 or newer.

## Use

```bash
npx docs-gates check                     # samples, api, drift, changelog
npx docs-gates check --base origin/main  # also DOC005 and DOC007, which compare with a base
npx docs-gates commands --container node:24
```

On a GitHub pull request the base defaults to `origin/$GITHUB_BASE_REF`, and `--format github` turns findings
into annotations on the diff. See [CI recipes](../../docs/ci.md).

Try it on the API fixture in this repository (it has ten documented mistakes):

```bash test exit=1
npx docs-gates api --root conformance/api/typescript/files
```

```output contains
src/index.ts:20:1: error DOC004 doc-params-match: the doc comment of `Client.send` documents parameter `invoiceId`, which the signature does not have (parameters: id, retries)
...
docs-gates: api: 10 error(s), 0 warning(s)
```

## What the gates read

**Samples.** Every `ts`, `tsx`, `js` (and similar) fenced block is type-checked with your `tsconfig.json`, as a
module next to the Markdown file. Map your package name to its source so samples import it as users do:

<!-- skip -->

```json
{ "typescript": { "compilerOptions": { "paths": { "my-lib": ["./src/index.ts"] } } } }
```

Skip a block with `<!-- skip -->` before it, and keep samples short with hidden setup:

````markdown
<!-- setup ts
import { createClient } from "my-lib";
const client = createClient();
-->

```ts
await client.get("/orders");
```
````

**Public API.** The exports of `typescript.entry` (default `src/index.ts`), followed through re-exports, with the
public members of exported classes, interfaces and enums. `@internal`, `@hidden`, `@ignore` and `@private` hide a
symbol, an `override` inherits its base member's doc, and `{@inheritDoc}` skips the `@param` check.

## API

The CLI is a thin wrapper over `runGates`:

```ts
import { formatFindings, runGates } from "docs-drift-gates";

const result = runGates({ root: ".", base: "origin/main", gates: ["api", "drift"] });
console.log(formatFindings(result.findings, "text"));
process.exitCode = result.errors > 0 ? 1 : 0;
```

`extractSurface(root)` returns the public API that the `api` and `drift` gates check, the same JSON that
`docs-gates surface` prints.

## Docs

- [Rules](../../docs/rules/), one page each
- [Configuration](../../docs/configuration.md): `docs-gates.json`, or a `docsGates` key in `package.json`
- [Design](../../docs/architecture/design.md)

MIT licensed. See [LICENSE](LICENSE) and [NOTICE](NOTICE).
