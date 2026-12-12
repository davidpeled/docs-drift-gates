# DOC006 no-stale-doc-references

Gate: `drift`. Runs in `docs-gates check`.

Docs must not reference symbols that no longer exist. The gate reads:

- Inline code spans in Markdown that look like a symbol (`Client.connect`, `parse_config()`, `Orders.Submit`).
- Links inside doc comments: TSDoc `{@link Name}`, Sphinx roles (`:func:`, `:class:`, `:meth:` and the rest),
  mkdocstrings cross-references (`[text][name]`) and XML `cref` attributes (`<see cref="Name"/>`).

A reference is reported when its owner is a known public type but the member is missing (`Client.conect`), or when
the name was public at the base and is gone now (a removed or renamed function). A type counts as an owner by any
dotted suffix of its id (`Client`, `payments.Client`), a module or namespace only by its full name
(`acme.payments`), so prose such as `config.timeout` is not read as a member of some module named `config`. A name the gates have never seen
is left alone, so prose that mentions other libraries does not fail.

Silence a false positive with `drift.ignoreReferences`:

<!-- skip -->

```json
{ "drift": { "ignoreReferences": ["window.fetch", "Legacy.Client"] } }
```
