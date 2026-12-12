---
"docs-drift-gates": patch
---

`samples`, `commands` and `api` ignore `--base` and no longer run `git merge-base`, so they work in a shallow
checkout of a pull request, where `GITHUB_BASE_REF` sets a base that is not fetched.
