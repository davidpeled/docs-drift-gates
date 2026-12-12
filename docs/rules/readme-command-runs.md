# DOC002 readme-command-runs

Gate: `commands`. Not part of `docs-gates check`: it is slow, so run it nightly and on pull requests that touch docs
or build files (see [CI recipes](../ci.md)).

Shell blocks (`bash`, `sh`, `shell`, `zsh`) tagged `test` are executed, and each must exit with the expected code
and, when the docs show it, print the expected output. Untagged blocks are never run.

````markdown
```bash test
echo "hello"
```

```output
hello
```

```bash test exit=2 timeout=30 cwd=examples/app
./configure --unknown-flag
```
````

| In the info string | Meaning                                                                      |
| ------------------ | ---------------------------------------------------------------------------- |
| `test`             | Run this block.                                                              |
| `exit=N`           | The expected exit code. Default 0.                                           |
| `timeout=S`        | Seconds before the block is killed and reported. Default `commands.timeout`. |
| `cwd=dir`          | Folder to run in, relative to the root. Default the root.                    |

Each block runs as its own script with `set -e`, so the first failing command fails the block.

## Expected output

The block right after a `test` block is its expected output when its language is `output` (or it has the `output`
flag, as in ` ```text output `).

- By default the whole output (stdout and stderr, trailing whitespace trimmed) must equal it.
- With the `contains` flag (` ```output contains `) the output must contain it.
- A line holding only `...` matches any number of lines, for output that varies (timings, paths).

## A clean container

`--container <image>` (or `commands.container` in the config) runs each block in a fresh `docker run --rm`
container of that image, with the root mounted at `/work`. Nothing a block installs or writes outside the mount
leaks into the next one, so the README is tested the way a new user would follow it.

```bash
docs-gates commands --container node:24
```
