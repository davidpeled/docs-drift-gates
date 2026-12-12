# DOC008 changelog-has-version

Gate: `changelog`. Runs in `docs-gates check`.

A package's changelog has a heading for the package's current version, such as `## 1.4.0`, `## [1.4.0] - 2026-12-01`
or `## v1.4.0`. This catches a release that bumped the version but forgot the notes, even without a base to
compare with, and a changelog written for the wrong version (`1.4.0` does not match `1.4.0-beta.1` or `1.4.01`).

A package with no changelog at all is reported only when its version changes (DOC007), so a repository can adopt
the gate one package at a time.
