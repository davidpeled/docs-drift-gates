# DOC003 public-api-documented

Gate: `api`. Runs in `docs-gates check`.

Every symbol in the public surface has a doc comment. The public surface is built from the code itself, the same
way the snapshot that `docs-gates surface` prints is.

| Package | Public surface                                                                                                                                                                                                                             | Doc comment                 |
| ------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ | --------------------------- |
| npm     | What the entry points (`typescript.entry`, default `src/index.ts`) export, followed through re-exports, with the public members of exported classes, interfaces and enums. `@internal`, `@hidden`, `@ignore` and `@private` hide a symbol. | TSDoc or JSDoc `/** ... */` |
| PyPI    | Modules under `python.roots` that are not private (`_name`), their `__all__` when they define one, otherwise every public top-level function, class and constant, with public methods and properties.                                      | Docstring                   |
| NuGet   | `public` types and their `public` and `protected` members in `csharp.sources`, nested inside public types only.                                                                                                                            | XML doc comment (`///`)     |

Some symbols need no doc of their own:

- Constructors: the class doc covers them (`__init__` in Python, a primary constructor in C#).
- `override` members in TypeScript and C#, which inherit the base member's doc.

Exclude symbols with `api.exclude`, globs over the dotted id that `docs-gates surface` prints:

<!-- skip -->

```json
{ "api": { "exclude": ["Generated.**", "*.toJSON"] } }
```
