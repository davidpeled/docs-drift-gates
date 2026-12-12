# DOC004 doc-params-match

Gate: `api`. Runs in `docs-gates check`.

When a doc comment documents parameters, the names must be the signature's names, with none missing and none
extra. A parameter that was renamed or removed while its doc stayed is stale documentation.

| Package | Parameter docs                                                                                                                          |
| ------- | --------------------------------------------------------------------------------------------------------------------------------------- |
| npm     | `@param name` (TSDoc `name -` and JSDoc `{type} name`, `[name]` and `[name=default]` forms)                                             |
| PyPI    | Google `Args:`, NumPy `Parameters` sections and Sphinx `:param name:`. `self`, `cls`, `*args` and `**kwargs` count by their bare names. |
| NuGet   | `<param name="...">`. Records check their primary-constructor parameters on the record's doc.                                           |

A doc comment that documents no parameters at all passes, unless `api.requireParams` is `true`. A destructured
TypeScript parameter has no name of its own, so any one `@param` name covers it. Members that inherit their
docs (`{@inheritDoc}` in TSDoc, `<inheritdoc/>` in C#) are not checked.
