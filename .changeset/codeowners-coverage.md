---
"docs-drift-gates": minor
---

New opt-in rule DOC009 `codeowners-coverage` in a new `owners` gate: every file git lists has an owner in
CODEOWNERS (`.github/CODEOWNERS`, `CODEOWNERS` or `docs/CODEOWNERS`, or `owners.file`), with GitHub's pattern
rules and the last matching line winning. It is off by default; turn it on with `"rules": { "DOC009": "error" }`,
and leave files out with `owners.exclude`. `check` runs it once it is on, and `docs-gates owners` runs it alone.
