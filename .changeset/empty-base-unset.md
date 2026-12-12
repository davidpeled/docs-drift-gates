---
"docs-drift-gates": patch
---

An empty `--base` or `DOCS_GATES_BASE` now counts as unset, so the next source (`DOCS_GATES_BASE`, then
`GITHUB_BASE_REF`) is used, as in the Python and .NET packages.
