# Security policy

## Reporting a vulnerability

Please report vulnerabilities privately through GitHub's
[private vulnerability reporting](https://docs.github.com/code-security/security-advisories/guidance-on-reporting-and-writing-information-about-vulnerabilities/privately-reporting-a-security-vulnerability)
on this repository, not in a public issue.

## Supported versions

Only the latest published version of each package receives security fixes.

## What the gates execute

Most gates only read files: `api`, `drift` and `changelog` parse code and never import or build it, and `samples`
compiles code without running it, except with `python.samples` set to `run`. The `commands` gate **runs shell
commands from Markdown files**, and `python.samples: run` runs Python samples. Only run those on code you trust,
or in a container (`--container <image>`). In CI, run them on `pull_request` (which has no secrets for pull
requests from forks), never on `pull_request_target`.

## Security scanning

`.github/workflows/security.yml` runs on every pull request, on `main` and weekly:

| Scan                                                                      | Fails when                                                                                                |
| ------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------- |
| `npm audit --omit=dev`                                                    | A runtime dependency has a moderate or worse advisory                                                     |
| `npm audit`                                                               | Any dependency has a high or critical advisory                                                            |
| `npm audit signatures`                                                    | A package's registry signature or provenance does not verify                                              |
| License check (`npm run check:licenses`)                                  | A runtime dependency is not permissive, or any dependency is strong copyleft or unlicensed                |
| Dependency review (pull requests)                                         | A PR adds a dependency or action with a high or critical advisory                                         |
| CodeQL (`javascript-typescript`, `python`, `csharp`, `actions`, extended) | Code or workflow findings, shown under Security > Code scanning                                           |
| `pip-audit` (Python package)                                              | A package locked in `packages/python/uv.lock` has a known advisory                                        |
| NuGet audit (.NET tool)                                                   | A NuGet package, direct or transitive, has a known advisory of any severity                               |
| OSV-Scanner                                                               | A package in `package-lock.json`, `uv.lock` or a `packages.lock.json` has an advisory in the OSV database |

Dependabot opens weekly update PRs for npm packages, the Python package's uv lock file, the .NET tool's NuGet
packages and SDK, and GitHub Actions (`.github/dependabot.yml`). The npm package has no runtime dependencies
(TypeScript is an optional peer dependency), the PyPI package has none (mypy is an optional extra), and the .NET
tool ships Roslyn (`Microsoft.CodeAnalysis.CSharp`, MIT).

Run the local checks with `npm run audit` and `npm run check:licenses`.
