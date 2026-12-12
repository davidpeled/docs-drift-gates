# DOC005 signature-change-documented

Gate: `drift`. Runs in `docs-gates check` when there is a base to compare with.

When a pull request changes the signature of a public symbol, it must also change that symbol's doc comment, or a
Markdown page in `docs` that mentions the symbol. A changed signature with untouched docs usually means the docs
now describe the old behavior.

The base is `--base <ref>`, `$DOCS_GATES_BASE`, or `origin/$GITHUB_BASE_REF` on a GitHub pull request. The gates
build the base's public surface from `git archive <merge-base>` in a temporary folder and compare signatures
after normalizing whitespace, so reformatting a signature is not a change.

Without a base the rule is skipped with a note, so `docs-gates check` stays usable locally.

| The pull request changes                    | DOC005                         |
| ------------------------------------------- | ------------------------------ |
| The signature only                          | Error                          |
| The signature and its doc                   | Passes                         |
| The signature and a docs page that names it | Passes                         |
| A new symbol                                | Passes (DOC003 covers its doc) |
