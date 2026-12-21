# DOC009 codeowners-coverage

Gate: `owners`. Off by default: `docs-gates check` runs it only when the config turns it on.

Every file in the repository has an owner in CODEOWNERS, so every pull request gets a reviewer who is responsible
for what it touches, and a new folder cannot land without one. Turn it on in `docs-gates.json`:

<!-- skip -->

```json
{ "rules": { "DOC009": "error" } }
```

`"warn"` reports the files without failing the run, which helps while the CODEOWNERS file catches up.

## What counts

- **The CODEOWNERS file** is the first of `.github/CODEOWNERS`, `CODEOWNERS` and `docs/CODEOWNERS` that exists,
  the order GitHub uses, or `owners.file`. Without one, DOC009 reports a single finding at `.github/CODEOWNERS`.
  Paths in it, and the paths the gate reports, are relative to `--root`, so run the gate from the repository's
  top.
- **The files** are the ones git lists: tracked files and untracked files that are not ignored. Outside a git
  repository, every file under the root, without dependency and build folders. `owners.exclude` (globs) leaves
  files out; the top-level `exclude` does not, since it is about the files the gates read.
- **Patterns** follow GitHub's rules, which are gitignore's: a pattern with a `/` at its start or in the middle is
  anchored at the root (`/build/`, `docs/*.md`), one without matches at any depth (`*.ts`, `logs/`); `*` and `?`
  stay within a folder, `**` crosses folders; a trailing `/` matches folders only; a pattern that matches a
  folder matches everything in it. Comments start with `#`, and `\#` starts a pattern with `#`.
- **The last matching line wins.** A line with a pattern and no owners takes its files out of ownership, as it
  does on GitHub, so DOC009 reports them.

The CODEOWNERS file is a file too and needs an owner, which `*` gives it.

Each finding is on line 1 of the file without an owner, so `--format github` annotates the file in the pull
request that adds it.
