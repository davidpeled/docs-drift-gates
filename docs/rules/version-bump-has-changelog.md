# DOC007 version-bump-has-changelog

Gate: `changelog`. Runs in `docs-gates check` when there is a base to compare with.

When a pull request changes the version of a package, it must change that package's changelog too.

The gates find every versioned manifest under the root, or only the `packages` listed in the config:

| Manifest                            | Version                                                                      |
| ----------------------------------- | ---------------------------------------------------------------------------- |
| `package.json`                      | `version`                                                                    |
| `pyproject.toml`                    | `[project] version`, or `[tool.poetry] version`                              |
| `*.csproj`, `Directory.Build.props` | `<Version>`, `<VersionPrefix>` with `<VersionSuffix>`, or `<PackageVersion>` |

A manifest with no literal version (a dynamic Python version, an MSBuild `$(Property)`) is skipped. The changelog
is the nearest `CHANGELOG.md`, `CHANGES.md` or `HISTORY.md` at or above the manifest's folder, so one root
changelog can cover a whole repository.

<!-- skip -->

```json
{ "packages": [{ "manifest": "src/App/App.csproj", "changelog": "docs/releases.md" }] }
```
