# CI recipes

`docs-gates check` is fast enough for every pull request. `docs-gates commands` runs your README's commands, which
is slow, so run it nightly and on pull requests that touch docs or build files.

Fetch enough history for the merge base (`fetch-depth: 0`), or DOC005 and DOC007 cannot compare with the base.

## GitHub Actions: every pull request

<!-- skip -->

```yaml
name: Docs
on:
  pull_request:
permissions:
  contents: read
jobs:
  docs:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v7
        with:
          fetch-depth: 0
      - uses: actions/setup-node@v7
        with:
          node-version: 24
      - run: npm ci
      # The base defaults to origin/$GITHUB_BASE_REF on a pull request.
      - run: npx docs-gates check --format github
```

For Python, swap the last two steps for `uv sync` and `uv run docs-gates check --format github`. For .NET, install
the tool with `dotnet tool install --global DocsDriftGates` (or from a tool manifest with `dotnet tool restore`)
and run `docs-gates check --format github`.

## GitHub Actions: README commands

<!-- skip -->

```yaml
name: README commands
on:
  schedule:
    - cron: "0 3 * * *"
  pull_request:
    paths:
      - "**/*.md"
      - "package.json"
      - "pyproject.toml"
      - "**/*.csproj"
      - "Dockerfile"
  workflow_dispatch:
permissions:
  contents: read
jobs:
  commands:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v7
      - uses: actions/setup-node@v7
        with:
          node-version: 24
      - run: npm ci
      # Each `test` block runs in a fresh container of this image, with the repository mounted at /work.
      - run: npx docs-gates commands --container node:24 --format github
```

Pick an image that matches what your README assumes a user has, such as `python:3.13` or
`mcr.microsoft.com/dotnet/sdk:10.0`, or build one in the workflow.

## Other CI systems

Set `DOCS_GATES_BASE` to the target branch (`origin/main`) and run the same command. `--format json` gives
machine-readable findings for other tools.

## Nx

In an Nx workspace, make the gates a target whose inputs include the Markdown and the manifests, so
`nx affected` runs it when docs change:

<!-- skip -->

```json
{
  "targets": {
    "docs": {
      "command": "docs-gates check",
      "inputs": ["{projectRoot}/**/*.md", "{projectRoot}/src/**/*", "{projectRoot}/package.json"]
    }
  }
}
```
